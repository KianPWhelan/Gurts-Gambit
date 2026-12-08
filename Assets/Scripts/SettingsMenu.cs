using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// Hooks up the Volume / Camera / SFX sliders, saves them, and applies them on load.
/// Put this on SettingsPanel next to SlidePanel and drag the references in.
/// Volume (Master) and SFX delegate to <see cref="AudioSettingsManager"/>, which owns the saved values.
/// The mixer fields below are only a fallback for when no manager exists.
/// </summary>
public class SettingsMenu : MonoBehaviour
{
    [Header("Sliders")]
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private Slider cameraSlider;
    [SerializeField] private Slider sfxSlider;

    [Header("Audio")]
    [Tooltip("Fallback only, used when there is no AudioSettingsManager. Otherwise the manager's mixer is used.")]
    [SerializeField] private AudioMixer mixer;
    [SerializeField] private string volumeParam = "MasterVolume";
    [SerializeField] private string sfxParam = "SFXVolume";

    [Header("Camera sensitivity range")]
    [SerializeField] private float minSensitivity = 0.2f;
    [SerializeField] private float maxSensitivity = 3f;

    [Header("Wednesday Mode")]
    [Tooltip("Optional. If left empty, the first Toggle under this panel is used.")]
    [SerializeField] private Toggle wednesdayToggle;
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    private const string VolumeKey = "settings.volume";
    private const string SfxKey = "settings.sfx";
    private const string CameraKey = "settings.camera";

    /// <summary>Read this from your camera controller: SettingsMenu.CameraSensitivity</summary>
    public static float CameraSensitivity { get; private set; } = 1f;

    private void Start()
    {
        // Sliders all run 0..1; we map to real values when applying.
        foreach (var s in new[] { volumeSlider, cameraSlider, sfxSlider })
        {
            s.minValue = 0f;
            s.maxValue = 1f;
        }

        cameraSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(CameraKey, 0.5f));
        ApplyCamera(cameraSlider.value);

        SyncAudioSliders();
        if (wednesdayToggle == null) wednesdayToggle = GetComponentInChildren<Toggle>(true);
        SyncWednesdayToggle();
        started = true;

        volumeSlider.onValueChanged.AddListener(ApplyVolume);
        sfxSlider.onValueChanged.AddListener(ApplySfx);
        cameraSlider.onValueChanged.AddListener(ApplyCamera);
        if (wednesdayToggle != null) wednesdayToggle.onValueChanged.AddListener(ApplyWednesday);
    }

    private void OnEnable()
    {
        // The panel is shown and hidden, so re-read the manager's values (e.g. after a Reset elsewhere).
        if (started)
        {
            SyncAudioSliders();
            SyncWednesdayToggle();
        }
    }

    private void OnDestroy()
    {
        AudioSettingsManager.InstanceReady -= OnManagerReady;
        volumeSlider.onValueChanged.RemoveListener(ApplyVolume);
        sfxSlider.onValueChanged.RemoveListener(ApplySfx);
        cameraSlider.onValueChanged.RemoveListener(ApplyCamera);
        if (wednesdayToggle != null) wednesdayToggle.onValueChanged.RemoveListener(ApplyWednesday);
    }

    private bool started;

    // Shows the run's current Wednesday Mode state; only editable from the main menu.
    private void SyncWednesdayToggle()
    {
        if (wednesdayToggle == null) return;
        wednesdayToggle.SetIsOnWithoutNotify(GameManager.WednesdayMode);
        wednesdayToggle.interactable = SceneManager.GetActiveScene().name == mainMenuSceneName;
    }

    private void ApplyWednesday(bool on)
    {
        if (SceneManager.GetActiveScene().name != mainMenuSceneName)
        {
            wednesdayToggle.SetIsOnWithoutNotify(GameManager.WednesdayMode);
            return;
        }

        GameManager.instance.SetWednesdayMode(on);
    }

    // Loads saved values into the sliders without firing events, from the manager when it exists.
    private void SyncAudioSliders()
    {
        AudioSettingsManager manager = AudioSettingsManager.Instance;
        if (manager != null)
        {
            volumeSlider.SetValueWithoutNotify(manager.GetMasterVolume());
            sfxSlider.SetValueWithoutNotify(manager.GetSfxVolume());
            return;
        }

        // No manager yet: show and apply the legacy values, and switch over once one appears.
        volumeSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(VolumeKey, 0.8f));
        sfxSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(SfxKey, 0.8f));
        if (mixer != null)
        {
            mixer.SetFloat(volumeParam, ToDecibels(volumeSlider.value));
            mixer.SetFloat(sfxParam, ToDecibels(sfxSlider.value));
        }
        AudioSettingsManager.InstanceReady -= OnManagerReady;
        AudioSettingsManager.InstanceReady += OnManagerReady;
    }

    private void OnManagerReady(AudioSettingsManager manager)
    {
        AudioSettingsManager.InstanceReady -= OnManagerReady;
        if (this != null) SyncAudioSliders();
    }

    private void ApplyVolume(float v)
    {
        AudioSettingsManager manager = AudioSettingsManager.Instance;
        if (manager != null)
        {
            manager.SetMasterVolume(v);
            return;
        }

        if (mixer != null) mixer.SetFloat(volumeParam, ToDecibels(v));
        PlayerPrefs.SetFloat(VolumeKey, v);
    }

    private void ApplySfx(float v)
    {
        AudioSettingsManager manager = AudioSettingsManager.Instance;
        if (manager != null)
        {
            manager.SetSfxVolume(v);
            return;
        }

        if (mixer != null) mixer.SetFloat(sfxParam, ToDecibels(v));
        PlayerPrefs.SetFloat(SfxKey, v);
    }

    private void ApplyCamera(float v)
    {
        CameraSensitivity = Mathf.Lerp(minSensitivity, maxSensitivity, v);
        PlayerPrefs.SetFloat(CameraKey, v);
    }

    // Sliders are linear, but the mixer works in decibels (logarithmic).
    private static float ToDecibels(float linear) =>
        Mathf.Log10(Mathf.Max(linear, 0.0001f)) * 20f;

    // Flush to disk when leaving the menu / quitting.
    private void OnDisable() => PlayerPrefs.Save();
}