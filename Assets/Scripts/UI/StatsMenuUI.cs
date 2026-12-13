using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Full-page High Scores & Career Statistics overlay opened from the Main Menu.
/// Reads persisted run records, best/last run stats, and per-move selection/usage data from SaveSystem.
/// </summary>
public class StatsMenuUI : MonoBehaviour
{
    public event Action CloseRequested;

    private TMP_FontAsset uiFont;
    private GameObject panelRoot;

    // Header & Hero
    private TextMeshProUGUI headerTitle;
    private TextMeshProUGUI favoriteMoveTitle;
    private TextMeshProUGUI favoriteMoveDetail;
    private TextMeshProUGUI careerSummaryText;

    // Best & Last Run
    private TextMeshProUGUI bestRunBody;
    private TextMeshProUGUI lastRunBody;

    // Move Breakdown rows
    private readonly List<MoveRowUI> moveRows = new List<MoveRowUI>();

    // Controls
    private UnityEngine.UI.Button resetButton;
    private TextMeshProUGUI resetButtonLabel;
    private UnityEngine.UI.Button modeSwitchButton;
    private TextMeshProUGUI modeSwitchLabel;
    private Image modeSwitchBg;
    private UnityEngine.UI.Button backButton;
    private bool awaitingResetConfirm;
    private float resetConfirmDeadline;
    private bool viewingWednesdayStats;

    private struct MoveRowUI
    {
        public string moveId;
        public TextMeshProUGUI nameLabel;
        public TextMeshProUGUI selectedLabel;
        public TextMeshProUGUI usedLabel;
        public Image fillBar;
    }

    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

    public static StatsMenuUI CreateOrFind(Transform canvasRoot, TMP_FontAsset font = null)
    {
        if (canvasRoot == null) return null;
        StatsMenuUI existing = canvasRoot.GetComponentInChildren<StatsMenuUI>(true);
        if (existing != null) return existing;

        GameObject host = new GameObject("StatsMenuOverlay", typeof(RectTransform));
        host.transform.SetParent(canvasRoot, false);
        RectTransform rt = host.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        host.transform.SetAsLastSibling();

        StatsMenuUI ui = host.AddComponent<StatsMenuUI>();
        ui.uiFont = font;
        ui.BuildUI();
        ui.Close(instant: true);
        return ui;
    }

    public void Open()
    {
        if (panelRoot == null) BuildUI();
        awaitingResetConfirm = false;
        UpdateResetLabel();
        UpdateModeSwitchVisuals();

        transform.SetAsLastSibling();
        panelRoot.SetActive(true);
        Refresh();
        UIControllerNavigation.SelectFirstSelectable(panelRoot, backButton);
    }

    public void Close(bool instant = false)
    {
        awaitingResetConfirm = false;
        UpdateResetLabel();
        if (panelRoot != null) panelRoot.SetActive(false);
        if (!instant)
        {
            CloseRequested?.Invoke();
        }
    }

    private void Update()
    {
        if (!IsOpen) return;

        if (awaitingResetConfirm && Time.unscaledTime > resetConfirmDeadline)
        {
            awaitingResetConfirm = false;
            UpdateResetLabel();
        }

        if (GameInput.WasUICancelPressedThisFrame())
        {
            if (awaitingResetConfirm)
            {
                awaitingResetConfirm = false;
                UpdateResetLabel();
            }
            else
            {
                Close();
            }
            return;
        }

        UIControllerNavigation.EnsureSelectionOnNavigate(panelRoot, backButton);
    }

    public void Refresh()
    {
        GameSaveData data = SaveSystem.Load(forceReload: true);
        ModeCareerStats stats = SaveSystem.GetCareerStats(data, viewingWednesdayStats);
        UpdateModeSwitchVisuals();

        // Favorite Move Banner
        string favName = SaveSystem.ComputeFavoriteMove(stats.moveStats, out int favSel, out int favUsed);
        if (favoriteMoveTitle != null)
        {
            string favColor = viewingWednesdayStats ? "#FF5C5C" : "#FFD859";
            favoriteMoveTitle.text = $"FAVORITE MOVE:  <color={favColor}>{favName.ToUpperInvariant()}</color>";
        }
        if (favoriteMoveDetail != null)
        {
            if (favSel + favUsed > 0)
            {
                string favId = FindMoveIdByDisplayName(favName);
                int weighted = SaveSystem.CalculateMoveMasteryScore(favId, favSel, favUsed);
                string selLabel = SaveSystem.GetSelectedColumnLabelForMove(favId, favSel);
                string sourcePrefix = favSel > 0 ? $"Selected {favSel}x" : selLabel;
                favoriteMoveDetail.text = $"{sourcePrefix}  |  Used {favUsed}x  |  Weighted Affinity: {weighted}";
            }
            else
            {
                favoriteMoveDetail.text = viewingWednesdayStats
                    ? "Play Wednesday Mode runs to discover your signature move!"
                    : "Play runs and pick cards to discover your signature move!";
            }
        }

        if (careerSummaryText != null)
        {
            string fastestStr = stats.fastestWinTimeSeconds > 0.01f
                ? GameManager.FormatTime(stats.fastestWinTimeSeconds)
                : "--:--.--";
            careerSummaryText.text =
                $"Total Runs: <b>{stats.totalRunsPlayed}</b>    " +
                $"Wins: <color=#6BFF8B><b>{stats.totalWins}</b></color>    " +
                $"Best Score: <color=#FFD859><b>{stats.highestScore}</b></color>    " +
                $"Most Floors: <color=#7BE0FF><b>{stats.mostFloorsCompleted}</b></color>    " +
                $"Fastest Win: <color=#FFD859><b>{fastestStr}</b></color>";
        }

        if (bestRunBody != null)
        {
            bestRunBody.text = FormatRunSnapshot(stats.bestRun, isBestCard: true);
        }

        if (lastRunBody != null)
        {
            lastRunBody.text = FormatRunSnapshot(stats.lastRun, isBestCard: false);
        }

        // Move rows & bar normalization
        int maxActivity = 1;
        for (int i = 0; i < stats.moveStats.Count; i++)
        {
            MoveStatEntry e = stats.moveStats[i];
            if (e != null)
            {
                int activity = SaveSystem.CalculateMoveMasteryScore(e.moveId, e.timesSelected, e.timesUsed);
                if (activity > maxActivity) maxActivity = activity;
            }
        }

        for (int i = 0; i < moveRows.Count; i++)
        {
            MoveRowUI row = moveRows[i];
            MoveStatEntry entry = stats.FindOrCreateMoveStat(row.moveId);
            int sel = entry != null ? entry.timesSelected : 0;
            int used = entry != null ? entry.timesUsed : 0;

            row.selectedLabel.text = SaveSystem.GetSelectedColumnLabelForMove(row.moveId, sel);
            row.usedLabel.text = $"{used}";

            float fill = Mathf.Clamp01(SaveSystem.CalculateMoveMasteryScore(row.moveId, sel, used) / (float)maxActivity);
            row.fillBar.fillAmount = fill;
            bool isNonCardSubMove = row.moveId == "Jump" || row.moveId == "Slide" || row.moveId == "Backflip" || row.moveId == "LongJump" || row.moveId == "JumpChain" || row.moveId == "WallJump";
            row.fillBar.color = viewingWednesdayStats
                ? Color.Lerp(new Color(0.68f, 0.14f, 0.18f, 0.88f), new Color(1f, 0.38f, 0.24f, 0.96f), fill)
                : (isNonCardSubMove
                    ? Color.Lerp(new Color(0.32f, 0.65f, 0.96f, 0.88f), new Color(1f, 0.78f, 0.25f, 0.95f), fill)
                    : Color.Lerp(new Color(0.24f, 0.56f, 0.95f, 0.85f), new Color(1f, 0.78f, 0.25f, 0.95f), fill));
        }
    }

    private static string FindMoveIdByDisplayName(string displayName)
    {
        for (int i = 0; i < SaveSystem.TrackedMoveOrder.Length; i++)
        {
            string id = SaveSystem.TrackedMoveOrder[i];
            if (SaveSystem.GetDisplayNameForMove(id) == displayName) return id;
        }
        return displayName;
    }

    private static string FormatRunSnapshot(RunStatsSnapshot s, bool isBestCard)
    {
        if (s == null || !s.hasData)
        {
            return isBestCard
                ? "<color=#94A3B8>No best run recorded yet.\nComplete or finish a run to set your first record!</color>"
                : "<color=#94A3B8>No recent run recorded yet.\nPlay a run to log your latest stats here.</color>";
        }

        string status = s.wonRun
            ? "<color=#6BFF8B>VICTORY</color>"
            : (s.quitEarly ? "<color=#FACC15>ENDED EARLY</color>" : "<color=#FF7878>DEFEATED</color>");

        if (s.endlessMode)
        {
            status += " <color=#7BE0FF>(ENDLESS)</color>";
        }

        string runTime = s.runTimeSeconds > 0.01f ? GameManager.FormatTime(s.runTimeSeconds) : "00:00.00";
        string bestFloor = s.bestFloorTimeSeconds > 0.01f ? GameManager.FormatTime(s.bestFloorTimeSeconds) : "--:--.--";
        string fav = string.IsNullOrEmpty(s.favoriteMove) ? "None" : s.favoriteMove;

        return
            $"Status:  {status}\n" +
            $"Score:  <color=#FFD859><b>{s.score}</b></color>\n" +
            $"Floors Completed:  <b>{s.floorsCompleted}</b>\n" +
            $"Upgrades Collected:  <b>{s.upgradesCollected}</b>\n" +
            $"Collectibles:  <b>{s.collectiblesFound}/{s.collectiblesTotal}</b>\n" +
            $"Run Time:  <b>{runTime}</b>\n" +
            $"Fastest Floor:  <b>{bestFloor}</b>\n" +
            $"Signature Move:  <color=#7BE0FF>{fav}</color>";
    }

    private void OnResetClicked()
    {
        if (!awaitingResetConfirm)
        {
            awaitingResetConfirm = true;
            resetConfirmDeadline = Time.unscaledTime + 4.0f;
            UpdateResetLabel();
            return;
        }

        awaitingResetConfirm = false;
        SaveSystem.ResetStatsOnly(viewingWednesdayStats);
        UpdateResetLabel();
        Refresh();
    }

    private void OnModeSwitchClicked()
    {
        viewingWednesdayStats = !viewingWednesdayStats;
        awaitingResetConfirm = false;
        UpdateResetLabel();
        Refresh();
    }

    private void UpdateModeSwitchVisuals()
    {
        if (headerTitle != null)
        {
            headerTitle.text = viewingWednesdayStats ? "WEDNESDAY MODE — CAREER STATS" : "HIGH SCORES & CAREER STATS";
            headerTitle.color = viewingWednesdayStats ? new Color(1f, 0.30f, 0.30f, 1f) : new Color(1f, 0.85f, 0.35f, 1f);
        }

        if (modeSwitchLabel != null)
        {
            modeSwitchLabel.text = viewingWednesdayStats ? "Stats: Wednesday Mode (Swap)" : "Stats: Normal Mode (Swap)";
            modeSwitchLabel.color = viewingWednesdayStats ? new Color(1f, 0.76f, 0.76f, 1f) : Color.white;
        }

        if (modeSwitchBg != null)
        {
            modeSwitchBg.color = viewingWednesdayStats ? new Color(0.45f, 0.08f, 0.10f, 1f) : new Color(0.16f, 0.24f, 0.38f, 1f);
        }
    }

    private void UpdateResetLabel()
    {
        if (resetButtonLabel == null) return;
        resetButtonLabel.text = awaitingResetConfirm ? "Click Again to Confirm Reset" : "Reset Stats";
        resetButtonLabel.color = awaitingResetConfirm ? new Color(1f, 0.38f, 0.38f, 1f) : Color.white;
    }

    private void BuildUI()
    {
        if (uiFont == null)
        {
            TextMeshProUGUI existingTmp = transform.root.GetComponentInChildren<TextMeshProUGUI>(true);
            if (existingTmp != null) uiFont = existingTmp.font;
        }

        // Fullscreen dark glass backdrop
        panelRoot = CreatePanel("StatsBackdrop", transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.07f, 0.94f));

        // Centered responsive card frame
        GameObject frame = CreatePanel("StatsFrame", panelRoot.transform,
            new Vector2(0.08f, 0.06f), new Vector2(0.92f, 0.94f), Vector2.zero, Vector2.zero,
            new Color(0.08f, 0.10f, 0.16f, 0.98f));

        // Top Title Header
        headerTitle = CreateTMP("HeaderTitle", frame.transform, "HIGH SCORES & CAREER STATS", 34f, FontStyles.Bold, new Color(1f, 0.85f, 0.35f, 1f), TextAlignmentOptions.Center);
        StretchRect(headerTitle.rectTransform, new Vector2(0.03f, 0.91f), new Vector2(0.97f, 0.985f));

        // Hero Banner: Favorite Move & Career Strip
        GameObject heroCard = CreatePanel("FavoriteHeroCard", frame.transform,
            new Vector2(0.03f, 0.77f), new Vector2(0.97f, 0.90f), Vector2.zero, Vector2.zero,
            new Color(0.12f, 0.15f, 0.23f, 0.96f));

        favoriteMoveTitle = CreateTMP("FavoriteMoveTitle", heroCard.transform, "FAVORITE MOVE: NONE YET", 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchRect(favoriteMoveTitle.rectTransform, new Vector2(0.02f, 0.56f), new Vector2(0.98f, 0.94f));

        favoriteMoveDetail = CreateTMP("FavoriteMoveDetail", heroCard.transform, "", 16f, FontStyles.Normal, new Color(0.76f, 0.86f, 0.98f, 1f), TextAlignmentOptions.Center);
        StretchRect(favoriteMoveDetail.rectTransform, new Vector2(0.02f, 0.30f), new Vector2(0.98f, 0.57f));

        careerSummaryText = CreateTMP("CareerSummary", heroCard.transform, "", 16f, FontStyles.Normal, new Color(0.90f, 0.93f, 0.98f, 1f), TextAlignmentOptions.Center);
        StretchRect(careerSummaryText.rectTransform, new Vector2(0.02f, 0.03f), new Vector2(0.98f, 0.32f));

        // Middle Left: Best Run Card
        GameObject bestCard = CreatePanel("BestRunCard", frame.transform,
            new Vector2(0.03f, 0.48f), new Vector2(0.49f, 0.755f), Vector2.zero, Vector2.zero,
            new Color(0.11f, 0.14f, 0.21f, 0.95f));

        TextMeshProUGUI bestHeader = CreateTMP("BestHeader", bestCard.transform, "BEST RUN", 21f, FontStyles.Bold, new Color(1f, 0.84f, 0.32f, 1f), TextAlignmentOptions.Left);
        StretchRect(bestHeader.rectTransform, new Vector2(0.05f, 0.83f), new Vector2(0.95f, 0.97f));

        bestRunBody = CreateTMP("BestBody", bestCard.transform, "", 16f, FontStyles.Normal, new Color(0.92f, 0.94f, 0.97f, 1f), TextAlignmentOptions.TopLeft);
        bestRunBody.textWrappingMode = TextWrappingModes.Normal;
        StretchRect(bestRunBody.rectTransform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.82f));

        // Middle Right: Last Run Card
        GameObject lastCard = CreatePanel("LastRunCard", frame.transform,
            new Vector2(0.51f, 0.48f), new Vector2(0.97f, 0.755f), Vector2.zero, Vector2.zero,
            new Color(0.11f, 0.14f, 0.21f, 0.95f));

        TextMeshProUGUI lastHeader = CreateTMP("LastHeader", lastCard.transform, "LAST RUN", 21f, FontStyles.Bold, new Color(0.45f, 0.85f, 1f, 1f), TextAlignmentOptions.Left);
        StretchRect(lastHeader.rectTransform, new Vector2(0.05f, 0.83f), new Vector2(0.95f, 0.97f));

        lastRunBody = CreateTMP("LastBody", lastCard.transform, "", 16f, FontStyles.Normal, new Color(0.92f, 0.94f, 0.97f, 1f), TextAlignmentOptions.TopLeft);
        lastRunBody.textWrappingMode = TextWrappingModes.Normal;
        StretchRect(lastRunBody.rectTransform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.82f));

        // Lower Panel: Per-Move Breakdown Table
        GameObject movesPanel = CreatePanel("MoveBreakdownPanel", frame.transform,
            new Vector2(0.03f, 0.105f), new Vector2(0.97f, 0.465f), Vector2.zero, Vector2.zero,
            new Color(0.10f, 0.12f, 0.19f, 0.95f));

        TextMeshProUGUI colMove = CreateTMP("ColMove", movesPanel.transform, "MOVE", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Left);
        StretchRect(colMove.rectTransform, new Vector2(0.03f, 0.87f), new Vector2(0.32f, 0.985f));
        TextMeshProUGUI colSel = CreateTMP("ColSel", movesPanel.transform, "SELECTED", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Center);
        StretchRect(colSel.rectTransform, new Vector2(0.32f, 0.87f), new Vector2(0.47f, 0.985f));
        TextMeshProUGUI colUsed = CreateTMP("ColUsed", movesPanel.transform, "USED", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Center);
        StretchRect(colUsed.rectTransform, new Vector2(0.47f, 0.87f), new Vector2(0.62f, 0.985f));
        TextMeshProUGUI colActivity = CreateTMP("ColActivity", movesPanel.transform, "PREFERENCE METER", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Left);
        StretchRect(colActivity.rectTransform, new Vector2(0.64f, 0.87f), new Vector2(0.97f, 0.985f));

        moveRows.Clear();
        string[] tracked = SaveSystem.VisibleStatsMoveOrder;
        float topY = 0.855f;
        float rowHeight = 0.825f / tracked.Length;

        for (int i = 0; i < tracked.Length; i++)
        {
            string moveId = tracked[i];
            float yMax = topY - i * rowHeight;
            float yMin = yMax - rowHeight + 0.008f;

            GameObject rowBg = CreatePanel($"MoveRow_{moveId}", movesPanel.transform,
                new Vector2(0.02f, yMin), new Vector2(0.98f, yMax), Vector2.zero, Vector2.zero,
                i % 2 == 0 ? new Color(0.14f, 0.17f, 0.25f, 0.70f) : new Color(0.11f, 0.14f, 0.21f, 0.50f));

            TextMeshProUGUI nameLbl = CreateTMP("Name", rowBg.transform, SaveSystem.GetDisplayNameForMove(moveId), 15f, FontStyles.Bold, Color.white, TextAlignmentOptions.Left);
            StretchRect(nameLbl.rectTransform, new Vector2(0.015f, 0.05f), new Vector2(0.31f, 0.95f));

            TextMeshProUGUI selLbl = CreateTMP("Selected", rowBg.transform, "0", 15f, FontStyles.Normal, new Color(1f, 0.86f, 0.45f, 1f), TextAlignmentOptions.Center);
            StretchRect(selLbl.rectTransform, new Vector2(0.31f, 0.05f), new Vector2(0.46f, 0.95f));

            TextMeshProUGUI usedLbl = CreateTMP("Used", rowBg.transform, "0", 15f, FontStyles.Normal, new Color(0.55f, 0.90f, 1f, 1f), TextAlignmentOptions.Center);
            StretchRect(usedLbl.rectTransform, new Vector2(0.46f, 0.05f), new Vector2(0.61f, 0.95f));

            GameObject barTrack = CreatePanel("BarTrack", rowBg.transform,
                new Vector2(0.63f, 0.24f), new Vector2(0.98f, 0.76f), Vector2.zero, Vector2.zero,
                new Color(0.05f, 0.06f, 0.10f, 0.9f));

            GameObject barFillObj = CreatePanel("BarFill", barTrack.transform,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.24f, 0.56f, 0.95f, 0.9f));
            Image barImg = barFillObj.GetComponent<Image>();
            barImg.type = Image.Type.Filled;
            barImg.fillMethod = Image.FillMethod.Horizontal;
            barImg.fillAmount = 0f;

            moveRows.Add(new MoveRowUI
            {
                moveId = moveId,
                nameLabel = nameLbl,
                selectedLabel = selLbl,
                usedLabel = usedLbl,
                fillBar = barImg
            });
        }

        // Bottom Buttons: Reset Stats, Mode Swap, & Back
        resetButton = CreateButton("ResetStatsButton", frame.transform, "Reset Stats",
            new Vector2(0.03f, 0.025f), new Vector2(0.29f, 0.095f),
            new Color(0.32f, 0.14f, 0.16f, 1f), out resetButtonLabel);
        resetButton.onClick.AddListener(OnResetClicked);

        modeSwitchButton = CreateButton("WednesdayModeSwitchButton", frame.transform, "Stats: Normal Mode (Swap)",
            new Vector2(0.32f, 0.025f), new Vector2(0.70f, 0.095f),
            new Color(0.16f, 0.24f, 0.38f, 1f), out modeSwitchLabel);
        modeSwitchBg = modeSwitchButton.GetComponent<Image>();
        modeSwitchButton.onClick.AddListener(OnModeSwitchClicked);
        UpdateModeSwitchVisuals();

        backButton = CreateButton("BackButton", frame.transform, "Back",
            new Vector2(0.73f, 0.025f), new Vector2(0.97f, 0.095f),
            new Color(0.18f, 0.29f, 0.48f, 1f), out _);
        backButton.onClick.AddListener(() => Close());

        // Wire horizontal controller navigation across Reset <-> Mode Switch <-> Back
        Navigation resetNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = modeSwitchButton };
        Navigation modeNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = resetButton, selectOnRight = backButton };
        Navigation backNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = modeSwitchButton };
        resetButton.navigation = resetNav;
        modeSwitchButton.navigation = modeNav;
        backButton.navigation = backNav;

        UIControllerNavigation.EnsureSelectedVisuals(panelRoot);
    }

    private GameObject CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        Image img = obj.GetComponent<Image>();
        img.color = color;
        return obj;
    }

    private TextMeshProUGUI CreateTMP(string name, Transform parent, string text, float size, FontStyles style, Color color, TextAlignmentOptions align)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
        if (uiFont != null) tmp.font = uiFont;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 11f;
        tmp.fontSizeMax = size;
        tmp.raycastTarget = false;
        return tmp;
    }

    private UnityEngine.UI.Button CreateButton(string name, Transform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Color bgColor, out TextMeshProUGUI tmpLabel)
    {
        GameObject obj = CreatePanel(name, parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero, bgColor);
        UnityEngine.UI.Button btn = obj.AddComponent<UnityEngine.UI.Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        cb.selectedColor = new Color(1f, 0.85f, 0.35f, 1f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        btn.colors = cb;

        tmpLabel = CreateTMP("Label", obj.transform, label, 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchRect(tmpLabel.rectTransform, new Vector2(0.05f, 0.1f), new Vector2(0.95f, 0.9f));
        return btn;
    }

    private static void StretchRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
