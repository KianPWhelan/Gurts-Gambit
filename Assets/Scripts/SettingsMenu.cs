using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

/// <summary>
/// Hooks up the Volume / Camera / SFX sliders, saves them, and applies them on load.
/// Put this on SettingsPanel next to SlidePanel and drag the references in.
/// </summary>
public class SettingsMenu : MonoBehaviour
{
    [Header("Sliders")]
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private Slider cameraSlider;
    [SerializeField] private Slider sfxSlider;

    [Header("Audio")]
    [Tooltip("Mixer with exposed parameters named below.")]
    [SerializeField] private AudioMixer mixer;
    [SerializeField] private string volumeParam = "MasterVolume";
    [SerializeField] private string sfxParam = "SFXVolume";

    [Header("Camera sensitivity range")]
    [SerializeField] private float minSensitivity = 0.2f;
    [SerializeField] private float maxSensitivity = 3f;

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

        // Load saved values (without firing events), then apply once.
        volumeSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(VolumeKey, 0.8f));
        sfxSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(SfxKey, 0.8f));
        cameraSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(CameraKey, 0.5f));

        ApplyVolume(volumeSlider.value);
        ApplySfx(sfxSlider.value);
        ApplyCamera(cameraSlider.value);

        volumeSlider.onValueChanged.AddListener(ApplyVolume);
        sfxSlider.onValueChanged.AddListener(ApplySfx);
        cameraSlider.onValueChanged.AddListener(ApplyCamera);
    }

    private void OnDestroy()
    {
        volumeSlider.onValueChanged.RemoveListener(ApplyVolume);
        sfxSlider.onValueChanged.RemoveListener(ApplySfx);
        cameraSlider.onValueChanged.RemoveListener(ApplyCamera);
    }

    private void ApplyVolume(float v)
    {
        mixer.SetFloat(volumeParam, ToDecibels(v));
        PlayerPrefs.SetFloat(VolumeKey, v);
    }

    private void ApplySfx(float v)
    {
        mixer.SetFloat(sfxParam, ToDecibels(v));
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