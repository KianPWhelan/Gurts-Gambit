using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gameplay HUD overlay displaying Run Time and Floor Time.
/// Sits at top-center during active gameplay and glides cleanly to bottom-left
/// whenever the Pause Menu or Settings Menu is open so it never overlaps them.
/// </summary>
public class TimerHUD : MonoBehaviour
{
    private static readonly Vector2 GameplayAnchor = new Vector2(0.5f, 1f);
    private static readonly Vector2 GameplayPos = new Vector2(0f, -18f);

    private static readonly Vector2 PausedAnchor = new Vector2(0f, 0f);
    private static readonly Vector2 PausedPos = new Vector2(28f, 26f);

    private GameObject timerCanvasObj;
    private RectTransform panelRt;
    private TextMeshProUGUI runTimeText;
    private TextMeshProUGUI floorTimeText;

    private TMP_FontAsset referenceFont;
    private GameManager gm;
    private InputsUI inputsUI;

    private float blendToPausedCorner;

    public void Initialize(TMP_FontAsset font)
    {
        referenceFont = font;
        EnsureBuilt();
        UpdateDisplayAndPosition(instant: true);
    }

    private void Start()
    {
        gm = GameManager.instance;
        inputsUI = FindAnyObjectByType<InputsUI>();
        EnsureBuilt();
        UpdateDisplayAndPosition(instant: true);
    }

    private void Update()
    {
        UpdateDisplayAndPosition(instant: false);
    }

    private void OnDestroy()
    {
        if (timerCanvasObj != null)
        {
            Destroy(timerCanvasObj);
            timerCanvasObj = null;
        }
    }

    private void EnsureBuilt()
    {
        if (timerCanvasObj != null) return;

        timerCanvasObj = new GameObject("TimerHUDCanvas");
        Canvas canvas = timerCanvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 120;

        CanvasScaler scaler = timerCanvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panel = new GameObject("TimerPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        panel.transform.SetParent(timerCanvasObj.transform, false);

        panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = GameplayAnchor;
        panelRt.anchorMax = GameplayAnchor;
        panelRt.pivot = GameplayAnchor;
        panelRt.anchoredPosition = GameplayPos;
        panelRt.sizeDelta = new Vector2(230f, 0f);

        Image bg = panel.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.50f);
        bg.raycastTarget = false;

        VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 8, 8);
        layout.spacing = 3f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panel.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        runTimeText = CreateTimerLabel("RunTimerText", panel.transform, "Run: 00:00.00");
        floorTimeText = CreateTimerLabel("FloorTimerText", panel.transform, "Floor: 00:00.00");
    }

    private TextMeshProUGUI CreateTimerLabel(string objName, Transform parent, string initialText)
    {
        GameObject obj = new GameObject(objName, typeof(RectTransform), typeof(LayoutElement));
        obj.transform.SetParent(parent, false);
        obj.GetComponent<LayoutElement>().minHeight = 26f;

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        if (referenceFont != null) tmp.font = referenceFont;
        tmp.text = initialText;
        tmp.fontSize = 22f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;

        Shadow shadow = obj.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);

        return tmp;
    }

    private void UpdateDisplayAndPosition(bool instant)
    {
        if (timerCanvasObj == null || panelRt == null) return;
        if (gm == null) gm = GameManager.instance;
        if (inputsUI == null) inputsUI = FindAnyObjectByType<InputsUI>();

        bool hideHud = (gm != null && gm.sandboxMode) ||
                       (inputsUI != null &&
                        ((inputsUI.winScreen != null && inputsUI.winScreen.enabled) ||
                         (inputsUI.loseScreen != null && inputsUI.loseScreen.enabled)));
        if (timerCanvasObj.activeSelf == hideHud)
        {
            timerCanvasObj.SetActive(!hideHud);
        }
        if (hideHud) return;

        if (gm != null)
        {
            if (runTimeText != null) runTimeText.text = $"Run: {GameManager.FormatTime(gm.RunElapsedTime)}";
            if (floorTimeText != null) floorTimeText.text = $"Floor: {GameManager.FormatTime(gm.FloorElapsedTime)}";
        }

        bool moveOutOfWay = inputsUI != null && inputsUI.IsPausedOrSettingsOpen;
        float targetBlend = moveOutOfWay ? 1f : 0f;
        blendToPausedCorner = instant
            ? targetBlend
            : Mathf.MoveTowards(blendToPausedCorner, targetBlend, Time.unscaledDeltaTime * 8f);

        Vector2 anchor = Vector2.Lerp(GameplayAnchor, PausedAnchor, blendToPausedCorner);
        panelRt.anchorMin = anchor;
        panelRt.anchorMax = anchor;
        panelRt.pivot = anchor;
        panelRt.anchoredPosition = Vector2.Lerp(GameplayPos, PausedPos, blendToPausedCorner);
    }
}
