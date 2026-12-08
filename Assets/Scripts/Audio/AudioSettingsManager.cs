using System;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Central owner of Gurt's Gambit's audio settings.
/// <para>
/// Holds the <see cref="AudioMixer"/> and its groups, converts linear 0..1 slider values to decibels,
/// applies them to the mixer's exposed parameters and persists them in <see cref="PlayerPrefs"/>.
/// </para>
/// <para>
/// Setup: put this on its own root GameObject in MainMenu (and Main, so it also works when Main is
/// launched directly in the Editor) or make a prefab at <c>Assets/Resources/AudioSettingsManager.prefab</c>,
/// which is auto-instantiated when no instance exists. Duplicates destroy themselves.
/// See <c>Assets/Audio/AUDIO_MIXER_GUIDE.md</c>.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public class AudioSettingsManager : MonoBehaviour
{
    // ------------------------------------------------------------------
    // Exposed AudioMixer parameter names. These MUST match the names typed
    // into the "Exposed Parameters" list of MainAudioMixer.mixer exactly.
    // ------------------------------------------------------------------
    public const string MasterVolume = "MasterVolume";
    public const string MusicVolume = "MusicVolume";
    public const string SFXVolume = "SFXVolume";
    public const string UIVolume = "UIVolume";

    /// <summary>Optional prefab (inside a Resources folder) used when no instance exists in the loaded scene.</summary>
    public const string ResourcesPrefabName = "AudioSettingsManager";

    private const string PrefsPrefix = "audio.";
    private const float MinLinear = 0.0001f;
    private const float MutedDb = -80f;
    private const float DefaultVolume01 = 1f;

    [Header("Mixer")]
    public AudioMixer mainMixer;

    [Header("Mixer Groups")]
    public AudioMixerGroup masterGroup;
    public AudioMixerGroup musicGroup;
    public AudioMixerGroup sfxGroup;
    public AudioMixerGroup uiGroup;

    /// <summary>The active manager, or null if none has been created yet. Always null-check.</summary>
    public static AudioSettingsManager Instance { get; private set; }

    /// <summary>Raised once when a manager becomes the active instance. Use it to route sources created very early.</summary>
    public static event Action<AudioSettingsManager> InstanceReady;

    /// <summary>Raised whenever any volume changes (setters, reset). Handy for UI that mirrors the values.</summary>
    public event Action VolumesChanged;

    private float master = DefaultVolume01;
    private float music = DefaultVolume01;
    private float sfx = DefaultVolume01;
    private float ui = DefaultVolume01;
    private bool started;
    private bool dirty;
    private bool warnedMissingMixer;

    // Domain reload may be disabled in the Editor, so static state is reset explicitly.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        InstanceReady = null;
    }

    // Scene Awakes have already run by this point, so Instance is set if the scene contains a manager.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        AudioSettingsManager prefab = Resources.Load<AudioSettingsManager>(ResourcesPrefabName);
        if (prefab != null) Instantiate(prefab);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (transform.parent != null) transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);

        // Safety net: clips only persist if these components are added to the prefab in the Editor.
        if (GetComponent<MusicPlayer>() == null) gameObject.AddComponent<MusicPlayer>();
        if (GetComponent<VoiceDirector>() == null) gameObject.AddComponent<VoiceDirector>();
        // Read saved values now so UI can sync in its own Awake/OnEnable. They are pushed to the mixer in Start().
        master = LoadVolume(MasterVolume);
        music = LoadVolume(MusicVolume);
        sfx = LoadVolume(SFXVolume);
        ui = LoadVolume(UIVolume);

        InstanceReady?.Invoke(this);
    }

    // AudioMixer.SetFloat is ignored during Awake(), so saved values are applied here.
    private void Start()
    {
        if (Instance != this) return;
        started = true;
        ApplyAll();
    }

    private void OnDisable()
    {
        if (Instance == this) SaveSettings();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused && Instance == this) SaveSettings();
    }

    private void OnApplicationQuit()
    {
        if (Instance == this) SaveSettings();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------
    // Public API
    // ------------------------------------------------------------------

    /// <summary>Sets the master bus volume.</summary>
    /// <param name="value01">Linear volume, 0 (mute) to 1 (full).</param>
    public void SetMasterVolume(float value01) => SetVolume(MasterVolume, ref master, value01);

    /// <summary>Sets the music bus volume.</summary>
    /// <param name="value01">Linear volume, 0 (mute) to 1 (full).</param>
    public void SetMusicVolume(float value01) => SetVolume(MusicVolume, ref music, value01);

    /// <summary>Sets the sound-effects bus volume.</summary>
    /// <param name="value01">Linear volume, 0 (mute) to 1 (full).</param>
    public void SetSfxVolume(float value01) => SetVolume(SFXVolume, ref sfx, value01);

    /// <summary>Sets the UI bus volume.</summary>
    /// <param name="value01">Linear volume, 0 (mute) to 1 (full).</param>
    public void SetUiVolume(float value01) => SetVolume(UIVolume, ref ui, value01);

    /// <summary>Current master volume, linear 0..1.</summary>
    public float GetMasterVolume() => master;

    /// <summary>Current music volume, linear 0..1.</summary>
    public float GetMusicVolume() => music;

    /// <summary>Current sound-effects volume, linear 0..1.</summary>
    public float GetSfxVolume() => sfx;

    /// <summary>Current UI volume, linear 0..1.</summary>
    public float GetUiVolume() => ui;

    /// <summary>Restores all four channels to 1 (100%), applies and saves them.</summary>
    public void ResetAudioDefaults()
    {
        master = music = sfx = ui = DefaultVolume01;
        PlayerPrefs.SetFloat(PrefsPrefix + MasterVolume, master);
        PlayerPrefs.SetFloat(PrefsPrefix + MusicVolume, music);
        PlayerPrefs.SetFloat(PrefsPrefix + SFXVolume, sfx);
        PlayerPrefs.SetFloat(PrefsPrefix + UIVolume, ui);
        dirty = true;
        if (started) ApplyAll();
        SaveSettings();
        VolumesChanged?.Invoke();
    }

    /// <summary>Flushes any changed volumes to disk. Safe to call repeatedly; does nothing if nothing changed.</summary>
    public void SaveSettings()
    {
        if (!dirty) return;
        PlayerPrefs.Save();
        dirty = false;
    }

    /// <summary>Returns the mixer group for a channel, or null if it is not assigned.</summary>
    public AudioMixerGroup GetGroup(AudioMixerRoute.Channel channel)
    {
        switch (channel)
        {
            case AudioMixerRoute.Channel.Master: return masterGroup;
            case AudioMixerRoute.Channel.Music: return musicGroup;
            case AudioMixerRoute.Channel.SFX: return sfxGroup;
            case AudioMixerRoute.Channel.UI: return uiGroup;
            default: return null;
        }
    }

    /// <summary>
    /// Null-safe lookup: the group for a channel, or null when no manager exists
    /// (the source then simply plays unrouted).
    /// </summary>
    public static AudioMixerGroup GetGroupOrNull(AudioMixerRoute.Channel channel)
        => Instance != null ? Instance.GetGroup(channel) : null;

    /// <summary>
    /// Drop-in replacement for <see cref="AudioSource.PlayClipAtPoint(AudioClip, Vector3, float)"/> that
    /// routes through the mixer so the channel's slider affects it (the Unity built-in cannot be routed).
    /// </summary>
    public static void PlayClipAtPoint(AudioClip clip, Vector3 position, float volume = 1f,
        AudioMixerRoute.Channel channel = AudioMixerRoute.Channel.SFX)
    {
        if (clip == null) return;

        GameObject temp = new GameObject("OneShotAudio_" + clip.name);
        temp.transform.position = position;
        AudioSource src = temp.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.spatialBlend = 1f;
        src.playOnAwake = false;
        src.outputAudioMixerGroup = GetGroupOrNull(channel);
        src.Play();
        Destroy(temp, clip.length + 0.1f);
    }

    /// <summary>Converts a linear 0..1 value to decibels. Values at or below 0.0001 return -80 dB (silent).</summary>
    public static float LinearToDecibels(float value01)
    {
        if (value01 <= MinLinear) return MutedDb;
        return Mathf.Log10(Mathf.Clamp(value01, MinLinear, 1f)) * 20f;
    }

    // ------------------------------------------------------------------
    // Internals
    // ------------------------------------------------------------------

    private static float LoadVolume(string param)
        => Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsPrefix + param, DefaultVolume01));

    private void SetVolume(string param, ref float field, float value01)
    {
        value01 = Mathf.Clamp01(value01);
        field = value01;
        PlayerPrefs.SetFloat(PrefsPrefix + param, value01);
        dirty = true;
        if (started) ApplyToMixer(param, value01);
        VolumesChanged?.Invoke();
    }

    private void ApplyAll()
    {
        ApplyToMixer(MasterVolume, master);
        ApplyToMixer(MusicVolume, music);
        ApplyToMixer(SFXVolume, sfx);
        ApplyToMixer(UIVolume, ui);
    }

    private void ApplyToMixer(string param, float value01)
    {
        if (mainMixer == null)
        {
            if (!warnedMissingMixer)
            {
                warnedMissingMixer = true;
                Debug.LogWarning("[AudioSettingsManager] 'mainMixer' is not assigned, volumes are saved but not applied.", this);
            }
            return;
        }

        if (!mainMixer.SetFloat(param, LinearToDecibels(value01)))
            Debug.LogWarning($"[AudioSettingsManager] Mixer has no exposed parameter named '{param}'. " +
                             "Expose the group's Volume and rename it exactly.", this);
    }
}
