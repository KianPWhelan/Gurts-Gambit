using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Ensures full-screen cutscene and credits canvases scale cleanly from windowed resolutions
/// up to 4K while preserving aspect-ratio-correct full-screen background coverage.
/// Also provides a shared save-gated Skip button for unlocked cutscenes.
/// </summary>
public static class CutsceneResponsiveScaler
{
    private const float DefaultAspect = 16f / 9f;

    public static void Configure(MonoBehaviour owner, Image backgroundImage)
    {
        if (owner == null) return;

        Canvas canvas = owner.GetComponent<Canvas>();
        if (canvas == null) canvas = owner.GetComponentInParent<Canvas>();
        if (canvas != null)
        {
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        ConfigureBackgroundImage(backgroundImage);
    }

    public static void ConfigureBackgroundImage(Image backgroundImage)
    {
        if (backgroundImage == null) return;

        RectTransform parentRt = backgroundImage.transform.parent as RectTransform;
        if (parentRt != null)
        {
            parentRt.anchorMin = Vector2.zero;
            parentRt.anchorMax = Vector2.one;
            parentRt.anchoredPosition = Vector2.zero;
            parentRt.sizeDelta = Vector2.zero;
            parentRt.localScale = Vector3.one;
        }

        RectTransform imgRt = backgroundImage.rectTransform;
        imgRt.localScale = Vector3.one;
        imgRt.anchoredPosition = Vector2.zero;
        backgroundImage.preserveAspect = false;

        AspectRatioFitter fitter = backgroundImage.GetComponent<AspectRatioFitter>();
        if (fitter == null) fitter = backgroundImage.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        UpdateAspectRatio(backgroundImage);
    }

    public static void UpdateAspectRatio(Image backgroundImage)
    {
        if (backgroundImage == null) return;
        AspectRatioFitter fitter = backgroundImage.GetComponent<AspectRatioFitter>();
        if (fitter == null) return;

        Sprite sprite = backgroundImage.sprite;
        if (sprite != null && sprite.rect.height > 0f)
        {
            fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
        }
        else
        {
            fitter.aspectRatio = DefaultAspect;
        }
    }

    public static void AttachSkipOptionIfUnlocked(MonoBehaviour owner, TMP_FontAsset font, Action onSkip)
    {
        if (owner == null || onSkip == null || !SaveSystem.HasCompletedGame) return;

        CutsceneSkipOption skip = owner.GetComponent<CutsceneSkipOption>();
        if (skip == null) skip = owner.gameObject.AddComponent<CutsceneSkipOption>();
        skip.Initialize(font, onSkip);
    }
}

/// <summary>
/// Displays and drives the cutscene Skip button once the player has completed the game at least once.
/// </summary>
public class CutsceneSkipOption : MonoBehaviour
{
    private Action onSkip;
    private GameObject buttonObj;
    private TextMeshProUGUI label;
    private bool? lastGamepad;
    private GamepadBrand lastBrand = GamepadBrand.None;
    private int lastBindingsVersion = -1;

    public void Initialize(TMP_FontAsset font, Action skipCallback)
    {
        onSkip = skipCallback;
        if (buttonObj != null) return;

        if (font == null)
        {
            TMP_Text existing = GetComponentInChildren<TMP_Text>(true);
            if (existing != null) font = existing.font;
        }

        buttonObj = new GameObject("CutsceneSkipButton", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
        buttonObj.transform.SetParent(transform, false);

        RectTransform rt = buttonObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-24f, -72f);
        rt.sizeDelta = new Vector2(240f, 44f);

        UnityEngine.UI.Button btn = buttonObj.GetComponent<UnityEngine.UI.Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = new Color(0.10f, 0.10f, 0.12f, 0.78f);
        cb.highlightedColor = new Color(0.24f, 0.24f, 0.30f, 0.92f);
        cb.selectedColor = new Color(0.85f, 0.65f, 0.18f, 0.95f);
        cb.pressedColor = new Color(0.08f, 0.08f, 0.10f, 0.95f);
        cb.colorMultiplier = 1f;
        btn.colors = cb;
        btn.onClick.AddListener(() => onSkip?.Invoke());

        GameObject txtObj = new GameObject("SkipLabel", typeof(RectTransform));
        txtObj.transform.SetParent(buttonObj.transform, false);
        RectTransform txtRt = txtObj.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.anchoredPosition = Vector2.zero;
        txtRt.sizeDelta = Vector2.zero;

        label = txtObj.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.fontSize = 20f;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;

        RefreshLabel(force: true);
    }

    private void Update()
    {
        RefreshLabel(force: false);

        bool tabPressed = Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
        if (GameInput.WasPausePressedThisFrame() || GameInput.WasUICancelPressedThisFrame() || tabPressed)
        {
            onSkip?.Invoke();
        }
    }

    private void RefreshLabel(bool force)
    {
        if (label == null) return;
        bool usingGamepad = GameInput.LastUsedGamepad;
        GamepadBrand brand = usingGamepad ? GameInput.LastGamepadBrand : GamepadBrand.None;

        if (!force &&
            lastGamepad == usingGamepad &&
            (!usingGamepad || lastBrand == brand) &&
            lastBindingsVersion == GameInput.BindingsVersion)
        {
            return;
        }

        lastGamepad = usingGamepad;
        lastBrand = brand;
        lastBindingsVersion = GameInput.BindingsVersion;

        label.text = usingGamepad
            ? $"Skip ({GameInput.GetPauseLabel()} / {GameInput.GetUICancelLabel()})"
            : "Skip (Esc / Tab)";
    }
}

