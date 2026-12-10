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
    private UnityEngine.UI.Button backButton;
    private bool awaitingResetConfirm;
    private float resetConfirmDeadline;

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

        // Favorite Move Banner
        string favName = SaveSystem.ComputeFavoriteMove(data.moveStats, out int favSel, out int favUsed);
        if (favoriteMoveTitle != null)
        {
            favoriteMoveTitle.text = $"FAVORITE MOVE:  <color=#FFD859>{favName.ToUpperInvariant()}</color>";
        }
        if (favoriteMoveDetail != null)
        {
            if (favSel + favUsed > 0)
            {
                int weighted = SaveSystem.CalculateMoveMasteryScore(FindMoveIdByDisplayName(favName), favSel, favUsed);
                favoriteMoveDetail.text = $"Selected {favSel}x  |  Used {favUsed}x  |  Weighted Affinity: {weighted}";
            }
            else
            {
                favoriteMoveDetail.text = "Play runs and pick cards to discover your signature move!";
            }
        }

        if (careerSummaryText != null)
        {
            string fastestStr = data.fastestWinTimeSeconds > 0.01f
                ? GameManager.FormatTime(data.fastestWinTimeSeconds)
                : "--:--.--";
            careerSummaryText.text =
                $"Total Runs: <b>{data.totalRunsPlayed}</b>    " +
                $"Wins: <color=#6BFF8B><b>{data.totalWins}</b></color>    " +
                $"Best Score: <color=#FFD859><b>{data.highestScore}</b></color>    " +
                $"Most Floors: <color=#7BE0FF><b>{data.mostFloorsCompleted}</b></color>    " +
                $"Fastest Win: <color=#FFD859><b>{fastestStr}</b></color>";
        }

        if (bestRunBody != null)
        {
            bestRunBody.text = FormatRunSnapshot(data.bestRun, isBestCard: true);
        }

        if (lastRunBody != null)
        {
            lastRunBody.text = FormatRunSnapshot(data.lastRun, isBestCard: false);
        }

        // Move rows & bar normalization
        int maxActivity = 1;
        for (int i = 0; i < data.moveStats.Count; i++)
        {
            MoveStatEntry e = data.moveStats[i];
            if (e != null)
            {
                int activity = SaveSystem.CalculateMoveMasteryScore(e.moveId, e.timesSelected, e.timesUsed);
                if (activity > maxActivity) maxActivity = activity;
            }
        }

        for (int i = 0; i < moveRows.Count; i++)
        {
            MoveRowUI row = moveRows[i];
            MoveStatEntry entry = SaveSystem.FindOrCreateMoveStat(data, row.moveId);
            int sel = entry != null ? entry.timesSelected : 0;
            int used = entry != null ? entry.timesUsed : 0;

            row.selectedLabel.text = row.moveId == "Jump" ? "Base" : $"{sel}";
            row.usedLabel.text = $"{used}";

            float fill = Mathf.Clamp01(SaveSystem.CalculateMoveMasteryScore(row.moveId, sel, used) / (float)maxActivity);
            row.fillBar.fillAmount = fill;
            row.fillBar.color = row.moveId == "Jump"
                ? new Color(0.45f, 0.78f, 1f, 0.9f)
                : Color.Lerp(new Color(0.24f, 0.56f, 0.95f, 0.85f), new Color(1f, 0.78f, 0.25f, 0.95f), fill);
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
        SaveSystem.ResetStatsOnly();
        UpdateResetLabel();
        Refresh();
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
        TextMeshProUGUI header = CreateTMP("HeaderTitle", frame.transform, "HIGH SCORES & CAREER STATS", 34f, FontStyles.Bold, new Color(1f, 0.85f, 0.35f, 1f), TextAlignmentOptions.Center);
        StretchRect(header.rectTransform, new Vector2(0.03f, 0.90f), new Vector2(0.97f, 0.98f));

        // Hero Banner: Favorite Move & Career Strip
        GameObject heroCard = CreatePanel("FavoriteHeroCard", frame.transform,
            new Vector2(0.03f, 0.75f), new Vector2(0.97f, 0.89f), Vector2.zero, Vector2.zero,
            new Color(0.12f, 0.15f, 0.23f, 0.96f));

        favoriteMoveTitle = CreateTMP("FavoriteMoveTitle", heroCard.transform, "FAVORITE MOVE: NONE YET", 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchRect(favoriteMoveTitle.rectTransform, new Vector2(0.02f, 0.56f), new Vector2(0.98f, 0.94f));

        favoriteMoveDetail = CreateTMP("FavoriteMoveDetail", heroCard.transform, "", 16f, FontStyles.Normal, new Color(0.76f, 0.86f, 0.98f, 1f), TextAlignmentOptions.Center);
        StretchRect(favoriteMoveDetail.rectTransform, new Vector2(0.02f, 0.30f), new Vector2(0.98f, 0.57f));

        careerSummaryText = CreateTMP("CareerSummary", heroCard.transform, "", 16f, FontStyles.Normal, new Color(0.90f, 0.93f, 0.98f, 1f), TextAlignmentOptions.Center);
        StretchRect(careerSummaryText.rectTransform, new Vector2(0.02f, 0.03f), new Vector2(0.98f, 0.32f));

        // Middle Left: Best Run Card
        GameObject bestCard = CreatePanel("BestRunCard", frame.transform,
            new Vector2(0.03f, 0.41f), new Vector2(0.49f, 0.73f), Vector2.zero, Vector2.zero,
            new Color(0.11f, 0.14f, 0.21f, 0.95f));

        TextMeshProUGUI bestHeader = CreateTMP("BestHeader", bestCard.transform, "BEST RUN", 21f, FontStyles.Bold, new Color(1f, 0.84f, 0.32f, 1f), TextAlignmentOptions.Left);
        StretchRect(bestHeader.rectTransform, new Vector2(0.05f, 0.83f), new Vector2(0.95f, 0.97f));

        bestRunBody = CreateTMP("BestBody", bestCard.transform, "", 16f, FontStyles.Normal, new Color(0.92f, 0.94f, 0.97f, 1f), TextAlignmentOptions.TopLeft);
        bestRunBody.textWrappingMode = TextWrappingModes.Normal;
        StretchRect(bestRunBody.rectTransform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.82f));

        // Middle Right: Last Run Card
        GameObject lastCard = CreatePanel("LastRunCard", frame.transform,
            new Vector2(0.51f, 0.41f), new Vector2(0.97f, 0.73f), Vector2.zero, Vector2.zero,
            new Color(0.11f, 0.14f, 0.21f, 0.95f));

        TextMeshProUGUI lastHeader = CreateTMP("LastHeader", lastCard.transform, "LAST RUN", 21f, FontStyles.Bold, new Color(0.45f, 0.85f, 1f, 1f), TextAlignmentOptions.Left);
        StretchRect(lastHeader.rectTransform, new Vector2(0.05f, 0.83f), new Vector2(0.95f, 0.97f));

        lastRunBody = CreateTMP("LastBody", lastCard.transform, "", 16f, FontStyles.Normal, new Color(0.92f, 0.94f, 0.97f, 1f), TextAlignmentOptions.TopLeft);
        lastRunBody.textWrappingMode = TextWrappingModes.Normal;
        StretchRect(lastRunBody.rectTransform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.82f));

        // Lower Panel: Per-Move Breakdown Table
        GameObject movesPanel = CreatePanel("MoveBreakdownPanel", frame.transform,
            new Vector2(0.03f, 0.11f), new Vector2(0.97f, 0.39f), Vector2.zero, Vector2.zero,
            new Color(0.10f, 0.12f, 0.19f, 0.95f));

        TextMeshProUGUI colMove = CreateTMP("ColMove", movesPanel.transform, "MOVE", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Left);
        StretchRect(colMove.rectTransform, new Vector2(0.03f, 0.84f), new Vector2(0.32f, 0.98f));
        TextMeshProUGUI colSel = CreateTMP("ColSel", movesPanel.transform, "SELECTED", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Center);
        StretchRect(colSel.rectTransform, new Vector2(0.32f, 0.84f), new Vector2(0.47f, 0.98f));
        TextMeshProUGUI colUsed = CreateTMP("ColUsed", movesPanel.transform, "USED", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Center);
        StretchRect(colUsed.rectTransform, new Vector2(0.47f, 0.84f), new Vector2(0.62f, 0.98f));
        TextMeshProUGUI colActivity = CreateTMP("ColActivity", movesPanel.transform, "PREFERENCE METER", 14f, FontStyles.Bold, new Color(0.65f, 0.75f, 0.88f, 1f), TextAlignmentOptions.Left);
        StretchRect(colActivity.rectTransform, new Vector2(0.64f, 0.84f), new Vector2(0.97f, 0.98f));

        moveRows.Clear();
        string[] tracked = SaveSystem.TrackedMoveOrder;
        float topY = 0.82f;
        float rowHeight = 0.78f / tracked.Length;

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

        // Bottom Buttons: Reset Stats & Back
        resetButton = CreateButton("ResetStatsButton", frame.transform, "Reset Stats",
            new Vector2(0.03f, 0.025f), new Vector2(0.31f, 0.095f),
            new Color(0.32f, 0.14f, 0.16f, 1f), out resetButtonLabel);
        resetButton.onClick.AddListener(OnResetClicked);

        backButton = CreateButton("BackButton", frame.transform, "Back",
            new Vector2(0.73f, 0.025f), new Vector2(0.97f, 0.095f),
            new Color(0.18f, 0.29f, 0.48f, 1f), out _);
        backButton.onClick.AddListener(() => Close());

        // Wire horizontal controller navigation between Reset and Back
        Navigation resetNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = backButton };
        Navigation backNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = resetButton };
        resetButton.navigation = resetNav;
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
