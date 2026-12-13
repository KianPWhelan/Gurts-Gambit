using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum DevicePromptContext
{
    PauseMenu,
    SettingsMenu,
    GuideMenu,
    MenuButtons,
    Cutscene,
    CreditsRolling
}

public enum DevicePromptCorner
{
    BottomCenter,
    TopRight,
    BottomRight
}

/// <summary>
/// Dynamic UI prompt bar that automatically adapts its button labels and hints
/// between Keyboard/Mouse, Xbox, PlayStation DualSense, and Nintendo Switch Pro.
/// </summary>
public class DevicePromptBar : MonoBehaviour
{
    private DevicePromptContext context = DevicePromptContext.MenuButtons;
    private DevicePromptCorner corner = DevicePromptCorner.BottomCenter;
    private TextMeshProUGUI label;
    private GameObject barObject;

    private bool? lastUsingGamepad;
    private GamepadBrand lastBrand = GamepadBrand.None;
    private DevicePromptContext? lastContext;
    private int lastBindingsVersion = -1;

    public static DevicePromptBar Attach(
        GameObject host,
        DevicePromptContext initialContext,
        DevicePromptCorner placement = DevicePromptCorner.BottomCenter)
    {
        if (host == null) return null;

        DevicePromptBar existing = host.GetComponent<DevicePromptBar>();
        if (existing != null)
        {
            existing.SetContext(initialContext);
            return existing;
        }

        DevicePromptBar bar = host.AddComponent<DevicePromptBar>();
        bar.context = initialContext;
        bar.corner = placement;
        bar.EnsureBuilt();
        bar.Refresh(force: true);
        return bar;
    }

    public void SetContext(DevicePromptContext newContext)
    {
        if (context == newContext && lastContext == newContext) return;
        context = newContext;
        Refresh(force: true);
    }

    public void SetVisible(bool visible)
    {
        if (barObject != null && barObject.activeSelf != visible)
        {
            barObject.SetActive(visible);
        }
    }

    private void Awake()
    {
        EnsureBuilt();
    }

    private void OnEnable()
    {
        EnsureBuilt();
        Refresh(force: true);
    }

    private void Update()
    {
        Refresh(force: false);
    }

    private void EnsureBuilt()
    {
        if (barObject != null) return;

        TMP_FontAsset font = FindReferenceFont();

        barObject = new GameObject("DevicePromptBar", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        barObject.transform.SetParent(transform, false);

        RectTransform rt = barObject.GetComponent<RectTransform>();
        switch (corner)
        {
            case DevicePromptCorner.TopRight:
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(-24f, -20f);
                break;
            case DevicePromptCorner.BottomRight:
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(1f, 0f);
                rt.anchoredPosition = new Vector2(-24f, 20f);
                break;
            default:
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 22f);
                break;
        }

        Image bg = barObject.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.58f);
        bg.raycastTarget = false;

        HorizontalLayoutGroup layout = barObject.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(18, 18, 8, 8);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = barObject.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        GameObject textObj = new GameObject("PromptText", typeof(RectTransform));
        textObj.transform.SetParent(barObject.transform, false);

        label = textObj.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.fontSize = 20f;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
    }

    private TMP_FontAsset FindReferenceFont()
    {
        TMP_Text existing = GetComponentInChildren<TMP_Text>(true);
        return existing != null ? existing.font : null;
    }

    private void Refresh(bool force)
    {
        if (label == null) return;

        bool usingGamepad = GameInput.LastUsedGamepad;
        GamepadBrand brand = usingGamepad ? GameInput.LastGamepadBrand : GamepadBrand.None;

        if (!force &&
            lastUsingGamepad.HasValue &&
            lastUsingGamepad.Value == usingGamepad &&
            (!usingGamepad || lastBrand == brand) &&
            lastContext == context &&
            lastBindingsVersion == GameInput.BindingsVersion)
        {
            return;
        }

        lastUsingGamepad = usingGamepad;
        lastBrand = brand;
        lastContext = context;
        lastBindingsVersion = GameInput.BindingsVersion;

        label.text = BuildHintText(context, usingGamepad, brand);
    }

    private static string BuildHintText(DevicePromptContext ctx, bool usingGamepad, GamepadBrand brand)
    {
        if (!usingGamepad)
        {
            switch (ctx)
            {
                case DevicePromptContext.PauseMenu:
                    return "Click: Select   |   Esc: Resume";
                case DevicePromptContext.SettingsMenu:
                    return "Click / Drag: Adjust   |   Esc: Back";
                case DevicePromptContext.GuideMenu:
                    return "Click: View Move   |   Esc: Back";
                case DevicePromptContext.Cutscene:
                    return "Space / Click: Continue";
                case DevicePromptContext.CreditsRolling:
                    return "Hold Space / Click: Fast Forward   |   Esc: Skip";
                default:
                    return "Click: Select";
            }
        }

        string submit = GameInput.GetUISubmitLabel();
        string cancel = GameInput.GetUICancelLabel();
        string pause = GameInput.GetPauseLabel();
        string navControl = brand == GamepadBrand.Steam ? "Stick / L-Pad" : "Stick / D-Pad";

        switch (ctx)
        {
            case DevicePromptContext.PauseMenu:
                return $"{submit}: Select   |   {cancel} / {pause}: Resume";
            case DevicePromptContext.SettingsMenu:
                return $"{navControl}: Adjust   |   {submit}: Toggle   |   {cancel}: Back";
            case DevicePromptContext.GuideMenu:
                return $"{navControl}: Navigate   |   {submit}: View Move   |   {cancel}: Back";
            case DevicePromptContext.Cutscene:
                return $"{submit}: Continue";
            case DevicePromptContext.CreditsRolling:
                return $"Hold {submit}: Fast Forward   |   {cancel} / {pause}: Skip";
            default:
                return $"{navControl}: Navigate   |   {submit}: Select";
        }
    }
}
