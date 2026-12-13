using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class LevelUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI collectibleText;
    [SerializeField] private TextMeshProUGUI scoreText;

    [SerializeField] private TextMeshProUGUI winPanelScore;
    [SerializeField] private TextMeshProUGUI winPanelUpgrades;
    [SerializeField] private TextMeshProUGUI winPanelLevels;
    [SerializeField] private TextMeshProUGUI winPanelCollectibles;

    [SerializeField] private TextMeshProUGUI losePanelScore;
    [SerializeField] private TextMeshProUGUI losePanelUpgrades;
    [SerializeField] private TextMeshProUGUI losePanelLevels;
    [SerializeField] private TextMeshProUGUI losePanelCollectibles;

    private GameManager gm;
    private TextMeshProUGUI winPanelRunTime;
    private TextMeshProUGUI winPanelFloorTime;
    private TextMeshProUGUI losePanelRunTime;
    private TextMeshProUGUI losePanelFloorTime;

    private void Awake()
    {
        gm = GameManager.instance;
        ConfigureEndScreenLayouts();
        EnsureEndScreenTimerLabels();
        if (gm != null)
        {
            gm.OnScoreChanged += UpdateScoreText;
            gm.OnCollectiblesChanged += UpdateCollectibleText;
            gm.OnLevelFinished += UpdateEndScreens;
            gm.OnUpgradesChanged += HandleUpgradesChanged;
        }
    }

    private void OnDestroy()
    {
        if (gm == null) return;
        gm.OnScoreChanged -= UpdateScoreText;
        gm.OnCollectiblesChanged -= UpdateCollectibleText;
        gm.OnLevelFinished -= UpdateEndScreens;
        gm.OnUpgradesChanged -= HandleUpgradesChanged;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        EnsureGameplayHUDs();
        RefreshAll();
    }

    private void LateUpdate()
    {
        UpdateEndScreenTimers();
    }

    private void EnsureGameplayHUDs()
    {
        // Only attach gameplay HUD overlays on the in-game HUD Canvas (not Credits end screen).
        if (scoreText == null && collectibleText == null) return;

        TMPro.TMP_FontAsset hudFont = scoreText != null ? scoreText.font : (collectibleText != null ? collectibleText.font : null);
        if (GetComponent<AbilityStatusHUD>() == null)
        {
            AbilityStatusHUD hud = gameObject.AddComponent<AbilityStatusHUD>();
            hud.Initialize(hudFont);
        }
        if (GetComponent<TimerHUD>() == null)
        {
            TimerHUD timerHud = gameObject.AddComponent<TimerHUD>();
            timerHud.Initialize(hudFont);
        }
        if (GetComponent<GurtOffscreenIndicator>() == null)
        {
            GurtOffscreenIndicator gurtIndicator = gameObject.AddComponent<GurtOffscreenIndicator>();
            gurtIndicator.Initialize(hudFont);
        }
    }

    public void RefreshAll()
    {
        if (gm == null) gm = GameManager.instance;
        if (gm == null) return;
        bool isSandbox = gm.sandboxMode;
        if (scoreText != null) scoreText.gameObject.SetActive(!isSandbox);
        if (collectibleText != null) collectibleText.gameObject.SetActive(!isSandbox);
        UpdateScoreText(gm.Score);
        UpdateCollectibleText(gm.CollectiblesFound);
        UpdateEndScreens(gm.LevelsFinished);
    }

    private void HandleUpgradesChanged(int _)
    {
        if (gm != null) UpdateEndScreens(gm.LevelsFinished);
    }

    private void ConfigureEndScreenLayouts()
    {
        EnsureTextFits(winPanelLevels, 320f, 45f, 16f, 24f);
        EnsureTextFits(losePanelLevels, 320f, 45f, 16f, 24f);
        EnsureTextFits(winPanelUpgrades, 340f, 80f, 13f, 22f);
        EnsureTextFits(losePanelUpgrades, 340f, 80f, 13f, 22f);
    }

    private void EnsureEndScreenTimerLabels()
    {
        if (winPanelScore != null && winPanelRunTime == null)
        {
            winPanelRunTime = CloneStatLabelBelow(winPanelScore, "WinRunTimeText", -36f);
            winPanelFloorTime = CloneStatLabelBelow(winPanelScore, "WinFloorTimeText", -70f);
        }
        if (losePanelScore != null && losePanelRunTime == null)
        {
            losePanelRunTime = CloneStatLabelBelow(losePanelScore, "LoseRunTimeText", -36f);
            losePanelFloorTime = CloneStatLabelBelow(losePanelScore, "LoseFloorTimeText", -70f);
        }
    }

    private static TextMeshProUGUI CloneStatLabelBelow(TextMeshProUGUI template, string objName, float yOffset)
    {
        if (template == null) return null;
        GameObject obj = new GameObject(objName, typeof(RectTransform));
        obj.transform.SetParent(template.transform.parent, false);

        RectTransform srcRt = template.rectTransform;
        RectTransform dstRt = obj.GetComponent<RectTransform>();
        dstRt.anchorMin = srcRt.anchorMin;
        dstRt.anchorMax = srcRt.anchorMax;
        dstRt.pivot = srcRt.pivot;
        dstRt.localScale = srcRt.localScale;
        dstRt.anchoredPosition = srcRt.anchoredPosition + new Vector2(0f, yOffset);
        dstRt.sizeDelta = new Vector2(Mathf.Max(srcRt.sizeDelta.x, 300f), Mathf.Max(srcRt.sizeDelta.y, 32f));

        TextMeshProUGUI clone = obj.AddComponent<TextMeshProUGUI>();
        clone.font = template.font;
        clone.fontSharedMaterial = template.fontSharedMaterial;
        clone.color = template.color;
        clone.fontSize = template.fontSize;
        clone.fontStyle = template.fontStyle;
        clone.alignment = template.alignment;
        clone.textWrappingMode = TextWrappingModes.NoWrap;
        clone.enableAutoSizing = true;
        clone.fontSizeMin = 14f;
        clone.fontSizeMax = Mathf.Max(14f, template.fontSize);
        clone.raycastTarget = false;
        return clone;
    }

    private static void EnsureTextFits(TextMeshProUGUI label, float minWidth, float minHeight, float minFont, float maxFont)
    {
        if (label == null) return;
        RectTransform rt = label.rectTransform;
        if (rt != null)
        {
            Vector2 size = rt.sizeDelta;
            if (size.x < minWidth) size.x = minWidth;
            if (size.y < minHeight) size.y = minHeight;
            rt.sizeDelta = size;
        }
        label.enableAutoSizing = true;
        label.fontSizeMin = minFont;
        label.fontSizeMax = Mathf.Max(minFont, maxFont);
    }

    private void UpdateScoreText(int newScore)
    {
        if (scoreText) scoreText.text = $"Score: {newScore}";
        if (winPanelScore) winPanelScore.text = $"Score: {gm.Score}";
        if (losePanelScore) losePanelScore.text = $"Score: {gm.Score}";
    }

    private void UpdateCollectibleText(int collectiblesFound)
    {
        if (collectibleText) collectibleText.text = $"Collectibles: {collectiblesFound}/{gm.collectibleTotal}";
        if (winPanelCollectibles) winPanelCollectibles.text = $"Collectibles: {gm.collectiblesFoundTotal}/{gm.collectilbeOverall}";
        if (losePanelCollectibles) losePanelCollectibles.text = $"Collectibles: {gm.collectiblesFoundTotal}/{gm.collectilbeOverall}";
    }

    private void UpdateEndScreens(int levelsDone)
    {
        string floorsText = $"Floors Completed: {levelsDone}";
        string upgradesText = BuildUpgradesSummary();

        if (winPanelLevels) winPanelLevels.text = floorsText;
        if (winPanelUpgrades) winPanelUpgrades.text = upgradesText;
        if (losePanelLevels) losePanelLevels.text = floorsText;
        if (losePanelUpgrades) losePanelUpgrades.text = upgradesText;
        UpdateEndScreenTimers();
    }

    private void UpdateEndScreenTimers()
    {
        if (gm == null) gm = GameManager.instance;
        if (gm == null) return;

        string runText = $"Run Time: {GameManager.FormatTime(gm.RunElapsedTime)}";
        float floorVal = gm.FloorElapsedTime > 0f ? gm.FloorElapsedTime : gm.LastCompletedFloorTime;
        string floorText = $"Floor Time: {GameManager.FormatTime(floorVal)}";

        if (winPanelRunTime) winPanelRunTime.text = runText;
        if (winPanelFloorTime) winPanelFloorTime.text = floorText;
        if (losePanelRunTime) losePanelRunTime.text = runText;
        if (losePanelFloorTime) losePanelFloorTime.text = floorText;
    }

    private string BuildUpgradesSummary()
    {
        if (gm == null) return "Upgrades Collected: 0";

        int count = gm.upgradesCollected;
        List<string> details = new List<string>();
        int unlockedCount = 0;

        if (gm.HasAbility(Ability.Crouch)) { unlockedCount++; details.Add(gm.bonusCrouchSpeed > 0f ? $"Crouch Pack (+{gm.bonusCrouchSpeed:0.#})" : "Crouch/Backflip/Long Jump"); }
        if (gm.HasAbility(Ability.Sprint)) { unlockedCount++; details.Add(gm.bonusSprintSpeed > 0f ? $"Sprint (+{gm.bonusSprintSpeed:0.#})" : "Sprint"); }
        if (gm.HasAbility(Ability.DoubleJump)) { unlockedCount++; details.Add(gm.bonusJumpForce > 0f ? $"Double/Triple Jump (+{gm.bonusJumpForce:0.#})" : "Double/Triple Jump"); }
        if (gm.HasAbility(Ability.Dash)) { unlockedCount++; details.Add(gm.bonusDashSpeed > 0f ? $"Dash (+{gm.bonusDashSpeed:0.#})" : "Dash"); }
        if (gm.HasAbility(Ability.WallRun)) { unlockedCount++; details.Add(gm.bonusWallRunSpeed > 0f ? $"Wall Run (+{gm.bonusWallRunSpeed:0.#})" : "Wall Run"); }
        if (gm.HasAbility(Ability.Dive)) { unlockedCount++; details.Add(gm.bonusDiveSpeed > 0f ? $"Dive (+{gm.bonusDiveSpeed:0.#})" : "Dive"); }

        if (count == 0 && unlockedCount > 0)
        {
            count = unlockedCount;
        }

        if (details.Count == 0)
        {
            return $"Upgrades Collected: {count}";
        }

        return $"Upgrades Collected: {count}\n{string.Join(", ", details)}";
    }
}
