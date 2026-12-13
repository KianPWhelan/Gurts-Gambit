using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Placeholder text-based HUD panel on the right side of the gameplay GUI that lists
/// Coyote Time (with a radial timer dial) plus obtained movement abilities,
/// colored green when currently usable and red otherwise.
/// </summary>
public class AbilityStatusHUD : MonoBehaviour
{
    private static readonly (Ability ability, string displayName)[] TrackedAbilities =
    {
        (Ability.Crouch, "Crouch"),
        (Ability.Sprint, "Sprint"),
        (Ability.DoubleJump, "Double Jump"),
        (Ability.Dash, "Dash"),
        (Ability.WallRun, "Wall Run"),
        (Ability.Dive, "Dive"),
    };

    private static readonly Color UsableColor = new Color(0.25f, 0.95f, 0.35f, 1f);
    private static readonly Color UnusableColor = new Color(0.95f, 0.25f, 0.25f, 1f);
    private static readonly Color HeaderColor = new Color(1f, 1f, 1f, 0.92f);
    private static readonly Color PanelBgColor = new Color(0f, 0f, 0f, 0.45f);
    private static readonly Color DialTrackColor = new Color(0.12f, 0.12f, 0.15f, 0.85f);

    private readonly Dictionary<Ability, TextMeshProUGUI> rows = new Dictionary<Ability, TextMeshProUGUI>();
    private TextMeshProUGUI slideRowLabel;
    private TextMeshProUGUI backflipRowLabel;
    private TextMeshProUGUI longJumpRowLabel;
    private TextMeshProUGUI tripleJumpRowLabel;
    private TextMeshProUGUI wallJumpRowLabel;
    private GameObject panelRoot;
    private TextMeshProUGUI coyoteLabel;
    private Image coyoteDialFill;
    private Image coyoteDialTrack;
    private TextMeshProUGUI groundPoundLabel;
    private TextMeshProUGUI ledgePromptLabel;
    private Texture2D circleTexture;
    private Sprite circleSprite;

    private PlayerMovement player;
    private GameManager gm;
    private TMP_FontAsset referenceFont;

    public void Initialize(TMP_FontAsset font)
    {
        referenceFont = font;
        if (panelRoot == null)
        {
            BuildUI();
        }
        Refresh(forceUpdate: true);
    }

    private void Awake()
    {
        gm = GameManager.instance;
        SettingsMenu.OnShowAbilitiesHudChanged += HandleHudVisibilityChanged;
    }

    private void Start()
    {
        if (panelRoot == null)
        {
            BuildUI();
        }
        Refresh(forceUpdate: true);
    }

    private void Update()
    {
        Refresh(forceUpdate: false);
    }

    private void OnDestroy()
    {
        SettingsMenu.OnShowAbilitiesHudChanged -= HandleHudVisibilityChanged;
        if (circleSprite != null)
        {
            Destroy(circleSprite);
            circleSprite = null;
        }
        if (circleTexture != null)
        {
            Destroy(circleTexture);
            circleTexture = null;
        }
    }

    private void HandleHudVisibilityChanged(bool show)
    {
        Refresh(forceUpdate: true);
    }

    private void BuildUI()
    {
        Canvas parentCanvas = GetComponentInParent<Canvas>();
        Transform uiParent = parentCanvas != null ? parentCanvas.transform : transform;

        panelRoot = new GameObject("AbilityStatusHUD", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        panelRoot.transform.SetParent(uiParent, false);

        RectTransform panelRt = panelRoot.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(1f, 0.5f);
        panelRt.anchorMax = new Vector2(1f, 0.5f);
        panelRt.pivot = new Vector2(1f, 0.5f);
        panelRt.anchoredPosition = new Vector2(-28f, 0f);
        panelRt.sizeDelta = Vector2.zero;

        Image bg = panelRoot.GetComponent<Image>();
        bg.color = PanelBgColor;
        bg.raycastTarget = false;

        VerticalLayoutGroup layout = panelRoot.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 10, 10);
        layout.spacing = 6f;
        layout.childAlignment = TextAnchor.UpperRight;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panelRoot.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TextMeshProUGUI header = CreateRowText("Header", panelRoot.transform, "Abilities", 20f, FontStyles.Bold, HeaderColor);
        header.gameObject.AddComponent<LayoutElement>().minHeight = 26f;

        BuildCoyoteTimeRow();

        groundPoundLabel = CreateRowText("Ability_GroundPound", panelRoot.transform, "Ground Pound", 22f, FontStyles.Normal, UnusableColor);
        groundPoundLabel.gameObject.AddComponent<LayoutElement>().minHeight = 26f;

        ledgePromptLabel = CreateRowText("LedgePrompt", panelRoot.transform, "", 18f, FontStyles.Bold, new Color(1f, 0.9f, 0.4f, 1f));
        ledgePromptLabel.textWrappingMode = TextWrappingModes.Normal;
        ledgePromptLabel.gameObject.AddComponent<LayoutElement>().minHeight = 44f;
        ledgePromptLabel.gameObject.SetActive(false);

        rows.Clear();
        foreach (var entry in TrackedAbilities)
        {
            TextMeshProUGUI row = CreateRowText($"Ability_{entry.ability}", panelRoot.transform, entry.displayName, 22f, FontStyles.Normal, UsableColor);
            row.gameObject.AddComponent<LayoutElement>().minHeight = 26f;
            row.gameObject.SetActive(false);
            rows[entry.ability] = row;

            if (entry.ability == Ability.Crouch)
            {
                slideRowLabel = CreateRowText("Ability_Slide", panelRoot.transform, "Slide", 22f, FontStyles.Normal, UsableColor);
                slideRowLabel.gameObject.AddComponent<LayoutElement>().minHeight = 26f;
                slideRowLabel.gameObject.SetActive(false);

                backflipRowLabel = CreateRowText("Ability_Backflip", panelRoot.transform, "Backflip", 22f, FontStyles.Normal, UsableColor);
                backflipRowLabel.gameObject.AddComponent<LayoutElement>().minHeight = 26f;
                backflipRowLabel.gameObject.SetActive(false);

                longJumpRowLabel = CreateRowText("Ability_LongJump", panelRoot.transform, "Long Jump", 22f, FontStyles.Normal, UsableColor);
                longJumpRowLabel.gameObject.AddComponent<LayoutElement>().minHeight = 26f;
                longJumpRowLabel.gameObject.SetActive(false);
            }
            else if (entry.ability == Ability.DoubleJump)
            {
                tripleJumpRowLabel = CreateRowText("Ability_TripleJump", panelRoot.transform, "Triple Jump", 22f, FontStyles.Normal, UsableColor);
                tripleJumpRowLabel.gameObject.AddComponent<LayoutElement>().minHeight = 26f;
                tripleJumpRowLabel.gameObject.SetActive(false);

                wallJumpRowLabel = CreateRowText("Ability_WallJump", panelRoot.transform, "Wall Jump", 22f, FontStyles.Normal, UsableColor);
                wallJumpRowLabel.gameObject.AddComponent<LayoutElement>().minHeight = 26f;
                wallJumpRowLabel.gameObject.SetActive(false);
            }
        }

        panelRoot.SetActive(false);
    }

    private void BuildCoyoteTimeRow()
    {
        circleSprite = CreateCircleSprite(64);

        GameObject coyoteRow = new GameObject("Ability_CoyoteTime", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        coyoteRow.transform.SetParent(panelRoot.transform, false);
        coyoteRow.GetComponent<LayoutElement>().minHeight = 28f;

        HorizontalLayoutGroup rowLayout = coyoteRow.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 8f;
        rowLayout.childAlignment = TextAnchor.MiddleRight;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        coyoteLabel = CreateRowText("CoyoteLabel", coyoteRow.transform, "Coyote Time", 22f, FontStyles.Normal, UsableColor);
        coyoteLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        GameObject dialHolder = new GameObject("CoyoteDial", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        dialHolder.transform.SetParent(coyoteRow.transform, false);
        LayoutElement dialLayout = dialHolder.GetComponent<LayoutElement>();
        dialLayout.minWidth = 22f;
        dialLayout.minHeight = 22f;
        dialLayout.preferredWidth = 22f;
        dialLayout.preferredHeight = 22f;

        coyoteDialTrack = dialHolder.GetComponent<Image>();
        coyoteDialTrack.sprite = circleSprite;
        coyoteDialTrack.color = DialTrackColor;
        coyoteDialTrack.raycastTarget = false;

        GameObject fillObj = new GameObject("CoyoteDialFill", typeof(RectTransform), typeof(Image));
        fillObj.transform.SetParent(dialHolder.transform, false);
        RectTransform fillRt = fillObj.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.anchoredPosition = Vector2.zero;
        fillRt.sizeDelta = Vector2.zero;

        coyoteDialFill = fillObj.GetComponent<Image>();
        coyoteDialFill.sprite = circleSprite;
        coyoteDialFill.type = Image.Type.Filled;
        coyoteDialFill.fillMethod = Image.FillMethod.Radial360;
        coyoteDialFill.fillOrigin = (int)Image.Origin360.Top;
        coyoteDialFill.fillClockwise = true;
        coyoteDialFill.fillAmount = 1f;
        coyoteDialFill.color = UsableColor;
        coyoteDialFill.raycastTarget = false;
    }

    private Sprite CreateCircleSprite(int size)
    {
        circleTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float radius = size * 0.45f;
        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center);
                float alpha = Mathf.Clamp01((radius - d) * 1.4f + 0.5f);
                circleTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        circleTexture.Apply();
        return Sprite.Create(circleTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private TextMeshProUGUI CreateRowText(string objName, Transform parent, string text, float fontSize, FontStyles style, Color color)
    {
        GameObject rowObj = new GameObject(objName, typeof(RectTransform));
        rowObj.transform.SetParent(parent, false);

        TextMeshProUGUI tmp = rowObj.AddComponent<TextMeshProUGUI>();
        if (referenceFont != null) tmp.font = referenceFont;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Right;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;

        Shadow shadow = rowObj.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);

        return tmp;
    }

    private void Refresh(bool forceUpdate)
    {
        if (panelRoot == null) return;
        if (!SettingsMenu.ShowAbilitiesHud)
        {
            if (panelRoot.activeSelf) panelRoot.SetActive(false);
            return;
        }
        if (gm == null) gm = GameManager.instance;
        if (player == null) player = FindAnyObjectByType<PlayerMovement>();

        if (player == null)
        {
            if (panelRoot.activeSelf) panelRoot.SetActive(false);
            return;
        }

        if (!panelRoot.activeSelf)
        {
            panelRoot.SetActive(true);
        }

        bool layoutDirty = forceUpdate;

        bool coyoteReady = player.IsCoyoteJumpReady;
        Color coyoteColor = coyoteReady ? UsableColor : UnusableColor;
        if (coyoteLabel != null)
        {
            string coyoteText = $"Coyote Time [{GameInput.GetJumpLabel()}]";
            if (coyoteLabel.text != coyoteText)
            {
                coyoteLabel.text = coyoteText;
                layoutDirty = true;
            }
            if (forceUpdate || coyoteLabel.color != coyoteColor) coyoteLabel.color = coyoteColor;
        }
        if (coyoteDialFill != null)
        {
            coyoteDialFill.fillAmount = player.CoyoteTimeRemainingFraction;
            if (forceUpdate || coyoteDialFill.color != coyoteColor) coyoteDialFill.color = coyoteColor;
        }
        if (coyoteDialTrack != null)
        {
            coyoteDialTrack.color = coyoteReady ? DialTrackColor : new Color(0.35f, 0.08f, 0.08f, 0.85f);
        }

        if (groundPoundLabel != null)
        {
            bool gpUsable = player.CanGroundPound || player.IsGroundPounding;
            Color gpColor = gpUsable ? UsableColor : UnusableColor;
            string gpText = $"Ground Pound [{GameInput.GetCrouchLabel()}]";
            if (groundPoundLabel.text != gpText)
            {
                groundPoundLabel.text = gpText;
                layoutDirty = true;
            }
            if (forceUpdate || groundPoundLabel.color != gpColor) groundPoundLabel.color = gpColor;
        }

        if (ledgePromptLabel != null)
        {
            bool onLedge = player.IsLedgeGrabbing;
            if (ledgePromptLabel.gameObject.activeSelf != onLedge)
            {
                ledgePromptLabel.gameObject.SetActive(onLedge);
                layoutDirty = true;
            }
            if (onLedge)
            {
                string prompt = $"Ledge: Forward = Mantle\n{GameInput.GetJumpLabel()} = Wall Jump | {GameInput.GetCrouchLabel()} = Drop";
                if (ledgePromptLabel.text != prompt)
                {
                    ledgePromptLabel.text = prompt;
                    layoutDirty = true;
                }
            }
        }

        foreach (var entry in TrackedAbilities)
        {
            if (!rows.TryGetValue(entry.ability, out TextMeshProUGUI label) || label == null) continue;

            bool obtained = player.IsAbilityUnlocked(entry.ability) || (gm != null && gm.HasAbility(entry.ability));
            if (label.gameObject.activeSelf != obtained)
            {
                label.gameObject.SetActive(obtained);
                layoutDirty = true;
            }

            if (!obtained) continue;

            bool usable = player.IsAbilityUsable(entry.ability);
            Color targetColor = usable ? UsableColor : UnusableColor;
            if (forceUpdate || label.color != targetColor)
            {
                label.color = targetColor;
            }

            string formatted = FormatAbilityRowText(entry.ability, entry.displayName);
            if (label.text != formatted)
            {
                label.text = formatted;
                layoutDirty = true;
            }
        }

        if (RefreshCrouchLinkedAbilityRows(forceUpdate)) layoutDirty = true;
        if (RefreshDoubleJumpLinkedAbilityRows(forceUpdate)) layoutDirty = true;

        if (layoutDirty && panelRoot != null)
        {
            RectTransform panelRt = panelRoot.GetComponent<RectTransform>();
            if (panelRt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            }
        }
    }

    private bool RefreshDoubleJumpLinkedAbilityRows(bool forceUpdate)
    {
        bool doubleJumpObtained = player.IsAbilityUnlocked(Ability.DoubleJump) || (gm != null && gm.HasAbility(Ability.DoubleJump));
        string jumpBtn = GameInput.GetJumpLabel();
        int step = player.TripleJumpChainStep;
        string labelText = step > 0
            ? $"Triple Jump ({step}/3) [{jumpBtn}]"
            : $"Triple Jump [3x {jumpBtn}]";

        bool changed = false;
        changed |= UpdateLinkedRow(tripleJumpRowLabel, doubleJumpObtained, player.IsTripleJumpUsableForHUD, labelText, forceUpdate);
        changed |= UpdateLinkedRow(wallJumpRowLabel, doubleJumpObtained, player.IsWallJumpUsableForHUD, $"Wall Jump [{jumpBtn} near Wall]", forceUpdate);
        return changed;
    }

    private bool RefreshCrouchLinkedAbilityRows(bool forceUpdate)
    {
        bool crouchObtained = player.IsAbilityUnlocked(Ability.Crouch) || (gm != null && gm.HasAbility(Ability.Crouch));
        string crouchBtn = GameInput.GetCrouchLabel();
        string jumpBtn = GameInput.GetJumpLabel();

        bool changed = false;
        bool slideObtained = crouchObtained && player.IsSlideMoveEnabled;
        changed |= UpdateLinkedRow(slideRowLabel, slideObtained, player.IsSlideUsableForHUD,
            $"Slide [{crouchBtn} + Move/Slope]", forceUpdate);
        changed |= UpdateLinkedRow(backflipRowLabel, crouchObtained, player.IsBackflipUsableForHUD,
            $"Backflip [Hold {crouchBtn} -> {jumpBtn}]", forceUpdate);
        changed |= UpdateLinkedRow(longJumpRowLabel, crouchObtained, player.IsLongJumpUsableForHUD,
            $"Long Jump [Move + {crouchBtn} + {jumpBtn}]", forceUpdate);
        return changed;
    }

    private static bool UpdateLinkedRow(TextMeshProUGUI label, bool obtained, bool usable, string text, bool forceUpdate)
    {
        if (label == null) return false;
        bool changed = false;
        if (label.gameObject.activeSelf != obtained)
        {
            label.gameObject.SetActive(obtained);
            changed = true;
        }
        if (!obtained) return changed;

        Color targetColor = usable ? UsableColor : UnusableColor;
        if (forceUpdate || label.color != targetColor) label.color = targetColor;
        if (label.text != text)
        {
            label.text = text;
            changed = true;
        }
        return changed;
    }

    private static string FormatAbilityRowText(Ability ability, string baseName)
    {
        switch (ability)
        {
            case Ability.Crouch: return $"{baseName} [{GameInput.GetCrouchLabel()}]";
            case Ability.Sprint: return $"{baseName} [{GameInput.GetSprintLabel()}]";
            case Ability.DoubleJump: return $"{baseName} [{GameInput.GetJumpLabel()}]";
            case Ability.Dash: return $"{baseName} [2x {GameInput.GetSprintLabel()}]";
            case Ability.WallRun: return $"{baseName} [Hold {GameInput.GetSprintLabel()} + Wall]";
            case Ability.Dive: return $"{baseName} [{GameInput.GetDiveLabel()}]";
            default: return baseName;
        }
    }
}
