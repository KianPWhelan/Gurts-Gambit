using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Binds the settings panel's controls to <see cref="AudioSettingsManager"/>.
/// Every field is optional, so a panel can expose only the sliders it has (e.g. no Music/UI yet).
/// Put it on the SettingsPanel root and drag the controls in. MainMenu and InputsUI find it automatically
/// and close the panel when <see cref="CloseRequested"/> fires.
/// To add a new setting, see Assets/Audio/AUDIO_MIXER_GUIDE.md.
/// </summary>
public class SettingsMenuUI : MonoBehaviour
{
    [Header("Volume Sliders (linear 0..1)")]
    public Slider masterSlider;
    public Slider musicSlider;
    public Slider sfxSlider;
    public Slider uiSlider;

    [Header("Percent Labels (optional, e.g. \"80%\")")]
    public TMP_Text masterLabel;
    public TMP_Text musicLabel;
    public TMP_Text sfxLabel;
    public TMP_Text uiLabel;

    [Header("Buttons (optional)")]
    public UnityEngine.UI.Button resetButton;
    public UnityEngine.UI.Button closeButton;

    /// <summary>Raised when the Close/Back button is pressed. MainMenu / InputsUI subscribe to hide the panel.</summary>
    public event Action CloseRequested;

    private bool listenersAdded;
    private bool warnedNoManager;

    private void Awake()
    {
        // Sliders are always 0..1; the manager converts to decibels.
        foreach (Slider s in new[] { masterSlider, musicSlider, sfxSlider, uiSlider })
        {
            if (s == null) continue;
            s.minValue = 0f;
            s.maxValue = 1f;
            s.wholeNumbers = false;
        }
    }

    private void OnEnable()
    {
        AddListeners();
        AudioSettingsManager.InstanceReady += OnManagerReady;
        Refresh();
    }

    private void OnDisable()
    {
        AudioSettingsManager.InstanceReady -= OnManagerReady;
        RemoveListeners();
        if (AudioSettingsManager.Instance != null) AudioSettingsManager.Instance.SaveSettings();
    }

    private void OnManagerReady(AudioSettingsManager manager) => Refresh();

    /// <summary>
    /// Re-reads the saved values into the sliders and labels without firing change events,
    /// so opening the menu never writes anything.
    /// </summary>
    public void Refresh()
    {
        AudioSettingsManager m = AudioSettingsManager.Instance;
        if (m == null)
        {
            if (!warnedNoManager)
            {
                warnedNoManager = true;
                Debug.LogWarning("[SettingsMenuUI] No AudioSettingsManager in the scene or Resources; sliders won't affect audio.", this);
            }
            return;
        }

        Sync(masterSlider, masterLabel, m.GetMasterVolume());
        Sync(musicSlider, musicLabel, m.GetMusicVolume());
        Sync(sfxSlider, sfxLabel, m.GetSfxVolume());
        Sync(uiSlider, uiLabel, m.GetUiVolume());
    }

    /// <summary>Hook for the Close/Back button (also callable from other scripts or UnityEvents).</summary>
    public void RequestClose()
    {
        if (AudioSettingsManager.Instance != null) AudioSettingsManager.Instance.SaveSettings();
        CloseRequested?.Invoke();
    }

    /// <summary>Hook for the Reset button.</summary>
    public void ResetToDefaults()
    {
        AudioSettingsManager m = AudioSettingsManager.Instance;
        if (m == null) return;
        m.ResetAudioDefaults();
        Refresh();
    }

    private void AddListeners()
    {
        if (listenersAdded) return;
        listenersAdded = true;

        if (masterSlider != null) masterSlider.onValueChanged.AddListener(OnMasterChanged);
        if (musicSlider != null) musicSlider.onValueChanged.AddListener(OnMusicChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(OnSfxChanged);
        if (uiSlider != null) uiSlider.onValueChanged.AddListener(OnUiChanged);
        if (resetButton != null) resetButton.onClick.AddListener(ResetToDefaults);
        if (closeButton != null) closeButton.onClick.AddListener(RequestClose);
    }

    private void RemoveListeners()
    {
        if (!listenersAdded) return;
        listenersAdded = false;

        if (masterSlider != null) masterSlider.onValueChanged.RemoveListener(OnMasterChanged);
        if (musicSlider != null) musicSlider.onValueChanged.RemoveListener(OnMusicChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(OnSfxChanged);
        if (uiSlider != null) uiSlider.onValueChanged.RemoveListener(OnUiChanged);
        if (resetButton != null) resetButton.onClick.RemoveListener(ResetToDefaults);
        if (closeButton != null) closeButton.onClick.RemoveListener(RequestClose);
    }

    private void OnMasterChanged(float v)
    {
        if (AudioSettingsManager.Instance != null) AudioSettingsManager.Instance.SetMasterVolume(v);
        SetLabel(masterLabel, v);
    }

    private void OnMusicChanged(float v)
    {
        if (AudioSettingsManager.Instance != null) AudioSettingsManager.Instance.SetMusicVolume(v);
        SetLabel(musicLabel, v);
    }

    private void OnSfxChanged(float v)
    {
        if (AudioSettingsManager.Instance != null) AudioSettingsManager.Instance.SetSfxVolume(v);
        SetLabel(sfxLabel, v);
    }

    private void OnUiChanged(float v)
    {
        if (AudioSettingsManager.Instance != null) AudioSettingsManager.Instance.SetUiVolume(v);
        SetLabel(uiLabel, v);
    }

    private static void Sync(Slider slider, TMP_Text label, float value)
    {
        if (slider != null) slider.SetValueWithoutNotify(value);
        SetLabel(label, value);
    }

    private static void SetLabel(TMP_Text label, float value)
    {
        if (label != null) label.text = Mathf.RoundToInt(value * 100f) + "%";
    }
}
