using TMPro;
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
    private const string AbilitiesHudKey = "settings.showAbilitiesHud";

    private Toggle abilitiesHudToggle;

    /// <summary>Read this from your camera controller: SettingsMenu.CameraSensitivity</summary>
    public static float CameraSensitivity { get; private set; } = 1.6f;

    /// <summary>Controls whether the in-game 'Abilities' HUD panel is visible.</summary>
    public static bool ShowAbilitiesHud { get; private set; } = true;

    public static event System.Action<bool> OnShowAbilitiesHudChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadSavedSettings()
    {
        float saved = Mathf.Clamp01(PlayerPrefs.GetFloat(CameraKey, 0.5f));
        CameraSensitivity = Mathf.Lerp(0.2f, 3f, saved);
        ShowAbilitiesHud = PlayerPrefs.GetInt(AbilitiesHudKey, 1) != 0;
    }

    public static void SetShowAbilitiesHud(bool show)
    {
        if (ShowAbilitiesHud == show) return;
        ShowAbilitiesHud = show;
        PlayerPrefs.SetInt(AbilitiesHudKey, show ? 1 : 0);
        PlayerPrefs.Save();
        OnShowAbilitiesHudChanged?.Invoke(show);
    }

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
        started = true;

        volumeSlider.onValueChanged.AddListener(ApplyVolume);
        sfxSlider.onValueChanged.AddListener(ApplySfx);
        cameraSlider.onValueChanged.AddListener(ApplyCamera);

        EnsureCameraLabelFit();
        CreateControlsButton();
        CreateAbilitiesHudToggle();
        HideMovedWednesdayToggle();
    }

    private void EnsureCameraLabelFit()
    {
        if (cameraSlider == null) return;
        foreach (TMP_Text tmp in cameraSlider.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp == null) continue;
            string t = tmp.text != null ? tmp.text.Trim() : string.Empty;
            if (string.Equals(t, "Camera", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Camera Sensitivity", System.StringComparison.OrdinalIgnoreCase))
            {
                tmp.text = "Camera Sensitivity";
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 8f;
                tmp.fontSizeMax = Mathf.Max(12f, tmp.fontSize);
                RectTransform rt = tmp.rectTransform;
                if (rt != null && rt.sizeDelta.x < 160f)
                {
                    rt.sizeDelta = new Vector2(160f, rt.sizeDelta.y);
                }
            }
        }
    }

    private void CreateControlsButton()
    {
        if (transform.Find("ControlsButton") != null) return;

        TMP_Text refText = GetComponentInChildren<TMP_Text>(true);
        TMP_FontAsset font = refText != null ? refText.font : null;

        GameObject btnObj = new GameObject("ControlsButton", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
        btnObj.transform.SetParent(transform, false);

        RectTransform rt = btnObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        // Sits cleanly between the Options title (y ~ 397) and VolumeSlider (y ~ 161), avoiding Tutorial/Toggle at y ~ -390.
        rt.anchoredPosition = new Vector2(-10f, 285f);
        rt.sizeDelta = new Vector2(220f, 48f);

        Image img = btnObj.GetComponent<Image>();
        img.color = Color.white;

        UnityEngine.UI.Button btn = btnObj.GetComponent<UnityEngine.UI.Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = new Color(0.18f, 0.20f, 0.26f, 0.96f);
        cb.highlightedColor = new Color(0.28f, 0.32f, 0.42f, 1f);
        cb.selectedColor = new Color(0.95f, 0.72f, 0.20f, 1f);
        cb.pressedColor = new Color(0.14f, 0.15f, 0.20f, 1f);
        cb.colorMultiplier = 1f;
        btn.colors = cb;

        if (volumeSlider != null)
        {
            Navigation controlsNav = btn.navigation;
            controlsNav.mode = Navigation.Mode.Explicit;
            controlsNav.selectOnDown = volumeSlider;
            btn.navigation = controlsNav;

            Navigation volNav = volumeSlider.navigation;
            volNav.mode = Navigation.Mode.Explicit;
            volNav.selectOnUp = btn;
            if (volNav.selectOnDown == null && cameraSlider != null) volNav.selectOnDown = cameraSlider;
            volumeSlider.navigation = volNav;
        }

        GameObject labelObj = new GameObject("Text (TMP)", typeof(RectTransform));
        labelObj.transform.SetParent(btnObj.transform, false);
        RectTransform labelRt = labelObj.GetComponent<RectTransform>();
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.anchoredPosition = Vector2.zero;
        labelRt.sizeDelta = Vector2.zero;

        TextMeshProUGUI tmp = labelObj.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = "Controls";
        tmp.fontSize = 22f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        btn.onClick.AddListener(() => ControllerBindsMenu.Open(gameObject, btn, font));
    }

    private void CreateAbilitiesHudToggle()
    {
        if (transform.Find("AbilitiesHudToggle") != null) return;
        if (wednesdayToggle == null) return;

        GameObject cloneObj = Instantiate(wednesdayToggle.gameObject, wednesdayToggle.transform.parent);
        cloneObj.name = "AbilitiesHudToggle";

        RectTransform rt = cloneObj.GetComponent<RectTransform>();
        RectTransform wedRt = wednesdayToggle.GetComponent<RectTransform>();
        if (rt != null && wedRt != null)
        {
            rt.anchoredPosition = wedRt.anchoredPosition + new Vector2(0f, 36f);
        }

        abilitiesHudToggle = cloneObj.GetComponent<Toggle>();
        if (abilitiesHudToggle != null)
        {
            abilitiesHudToggle.onValueChanged = new Toggle.ToggleEvent();
            abilitiesHudToggle.interactable = true;
            abilitiesHudToggle.SetIsOnWithoutNotify(ShowAbilitiesHud);
            abilitiesHudToggle.onValueChanged.AddListener(ApplyAbilitiesHud);

            Navigation hudNav = abilitiesHudToggle.navigation;
            hudNav.mode = Navigation.Mode.Automatic;
            abilitiesHudToggle.navigation = hudNav;
        }

        foreach (TMP_Text tmp in cloneObj.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp == null) continue;
            tmp.text = "Abilities HUD";
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 8f;
            tmp.fontSizeMax = Mathf.Max(10f, tmp.fontSize);
        }
        foreach (Text legacyText in cloneObj.GetComponentsInChildren<Text>(true))
        {
            if (legacyText != null) legacyText.text = "Abilities HUD";
        }
    }

    private void OnEnable()
    {
        // The panel is shown and hidden, so re-read the manager's values (e.g. after a Reset elsewhere).
        if (started)
        {
            SyncAudioSliders();
            SyncAbilitiesHudToggle();
        }
    }

    private void HideMovedWednesdayToggle()
    {
        if (wednesdayToggle == null) return;
        Navigation disabledNav = wednesdayToggle.navigation;
        disabledNav.mode = Navigation.Mode.None;
        wednesdayToggle.navigation = disabledNav;
        wednesdayToggle.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        AudioSettingsManager.InstanceReady -= OnManagerReady;
        volumeSlider.onValueChanged.RemoveListener(ApplyVolume);
        sfxSlider.onValueChanged.RemoveListener(ApplySfx);
        cameraSlider.onValueChanged.RemoveListener(ApplyCamera);
        if (abilitiesHudToggle != null) abilitiesHudToggle.onValueChanged.RemoveListener(ApplyAbilitiesHud);
    }

    private bool started;

    private void SyncAbilitiesHudToggle()
    {
        if (abilitiesHudToggle == null) return;
        abilitiesHudToggle.SetIsOnWithoutNotify(ShowAbilitiesHud);
        abilitiesHudToggle.interactable = true;
    }

    private void ApplyAbilitiesHud(bool show)
    {
        SetShowAbilitiesHud(show);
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