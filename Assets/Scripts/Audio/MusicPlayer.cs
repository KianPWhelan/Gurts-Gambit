using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Persistent looping level music. Lives next to <see cref="AudioSettingsManager"/> on the manager object
/// (<c>Assets/Resources/AudioSettingsManager.prefab</c>), so it survives <c>LoadScene("Main")</c> reloads.
/// <para>
/// Plays in the scenes listed in <see cref="playInScenes"/> and fades out in <see cref="stopInScenes"/>.
/// Asking for the clip that is already playing does nothing, so level reloads never restart the track.
/// Routed to the Music mixer group (the Volume/Master slider controls it) and unaffected by pausing.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public class MusicPlayer : MonoBehaviour
{
    public static MusicPlayer Instance { get; private set; }

    [Header("Track")]
    [Tooltip("Looping level track. Import as Streaming and cut it to loop cleanly.")]
    public AudioClip levelMusic;
    [Tooltip("Optional track for IntroCutscene. Empty = reuse Level Music (continues into Main without restarting).")]
    public AudioClip introCutsceneMusic;
    [Tooltip("Optional track for OutroCutscene. Empty = reuse Level Music.")]
    public AudioClip outroCutsceneMusic;
    [Range(0f, 1f)] public float trackVolume = 1f;

    [Header("Scenes")]
    [Tooltip("Scene names where the level music plays.")]
    public string[] playInScenes = { "Main" };
    [Tooltip("Scene name of the intro cutscene.")]
    public string introCutsceneScene = "IntroCutscene";
    [Tooltip("Scene name of the outro cutscene.")]
    public string outroCutsceneScene = "OutroCutscene";
    [Tooltip("Scene name of the credits. Uses the outro track (or Level Music if that is empty).")]
    public string creditsScene = "Credits";
    [Tooltip("Scene names where music fades out and stops. Other scenes leave the music alone.")]
    public string[] stopInScenes = { "MainMenu" };

    [Header("Fades (real time, so they work while paused)")]
    public float fadeInSeconds = 1.5f;
    public float fadeOutSeconds = 1f;

    [Header("Wednesday Mode Pitch")]
    [Tooltip("Pitch of the level music normally.")]
    public float normalPitch = 1f;
    [Tooltip("Pitch of the level music in Main while Wednesday Mode is on (1.33 = 33% faster).")]
    public float wednesdayPitch = 1.33f;
    [Tooltip("Real-time seconds to ramp between pitches.")]
    public float pitchTransitionSeconds = 0.35f;

    private AudioSource source;
    private float fade;
    private bool wanted;
    private bool warnedMissingClip;
    private string currentScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Start()
    {
        // A duplicate manager destroys itself; its music player must not become the active one.
        AudioSettingsManager manager = AudioSettingsManager.Instance;
        if (manager == null || manager.gameObject != gameObject)
        {
            Destroy(this);
            return;
        }

        Instance = this;

        GameObject child = new GameObject("MusicSource");
        child.transform.SetParent(transform, false);
        source = child.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.ignoreListenerPause = true;
        source.outputAudioMixerGroup = manager.musicGroup;
        source.pitch = normalPitch;

        SceneManager.sceneLoaded += OnSceneLoaded;
        HandleScene(SceneManager.GetActiveScene().name);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private AudioClip pendingClip;

    private void Update()
    {
        if (source == null) return;

        UpdatePitch();

        // A different clip was requested: fade the current one out, then start the new one.
        if (pendingClip != null && source.isPlaying && source.clip != pendingClip && fade > 0f)
        {
            fade = fadeOutSeconds <= 0f ? 0f : Mathf.MoveTowards(fade, 0f, Time.unscaledDeltaTime / fadeOutSeconds);
            source.volume = fade * trackVolume;
            return;
        }
        if (pendingClip != null)
        {
            source.clip = pendingClip;
            pendingClip = null;
            fade = 0f;
            source.volume = 0f;
            source.Play();
        }

        float target = wanted ? 1f : 0f;
        float seconds = wanted ? fadeInSeconds : fadeOutSeconds;
        fade = seconds <= 0f ? target : Mathf.MoveTowards(fade, target, Time.unscaledDeltaTime / seconds);
        source.volume = fade * trackVolume;

        if (!wanted && fade <= 0f && source.isPlaying) source.Stop();
    }

    /// <summary>Starts (or keeps playing) the level music. Does nothing if it is already playing.</summary>
    public static void PlayLevelMusic()
    {
        if (Instance != null) Instance.Play(Instance.levelMusic);
    }

    /// <summary>Fades the music out and stops it.</summary>
    public static void StopMusic()
    {
        if (Instance != null) Instance.wanted = false;
    }

    /// <summary>Plays a clip on loop. Does nothing if that clip is already playing (a fading-out clip fades back in).</summary>
    public void Play(AudioClip clip)
    {
        if (source == null) return;
        if (clip == null)
        {
            if (!warnedMissingClip)
            {
                warnedMissingClip = true;
                Debug.LogWarning("[MusicPlayer] No music clip assigned. Drag it into 'Level Music' on " +
                                 "Assets/Resources/AudioSettingsManager.prefab.", this);
            }
            return;
        }

        wanted = true;
        if (source.clip == clip && source.isPlaying) { pendingClip = null; return; }

        if (source.isPlaying && fade > 0f)
        {
            pendingClip = clip;
            return;
        }

        pendingClip = null;
        source.clip = clip;
        fade = 0f;
        source.volume = 0f;
        source.Play();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) HandleScene(scene.name);
    }

    private void UpdatePitch()
    {
        bool sped = GameManager.WednesdayMode && Contains(playInScenes, currentScene);
        float target = sped ? wednesdayPitch : normalPitch;
        source.pitch = pitchTransitionSeconds <= 0f
            ? target
            : Mathf.MoveTowards(source.pitch, target, Time.unscaledDeltaTime / pitchTransitionSeconds * Mathf.Abs(wednesdayPitch - normalPitch));
    }

    private void HandleScene(string sceneName)
    {
        currentScene = sceneName;
        if (sceneName == introCutsceneScene)
            Play(introCutsceneMusic != null ? introCutsceneMusic : levelMusic);
        else if (sceneName == outroCutsceneScene || sceneName == creditsScene)
            Play(outroCutsceneMusic != null ? outroCutsceneMusic : levelMusic);
        else if (Contains(playInScenes, sceneName)) Play(levelMusic);
        else if (Contains(stopInScenes, sceneName)) { wanted = false; pendingClip = null; }
    }

    private static bool Contains(string[] names, string sceneName)
    {
        if (names == null) return false;
        for (int i = 0; i < names.Length; i++)
            if (names[i] == sceneName) return true;
        return false;
    }
}
