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
    private void Awake()
    {
        gm = GameManager.instance;
        gm.OnScoreChanged += UpdateScoreText;
        gm.OnCollectiblesChanged += UpdateCollectibleText;
        gm.OnLevelFinished += UpdateEndScreens;
    }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
        UpdateScoreText(gm.Score);
        UpdateCollectibleText(gm.CollectiblesFound);
        UpdateEndScreens(gm.LevelsFinished);
    }

    private void UpdateScoreText(int newScore)
    {
        if (scoreText) scoreText.text = $"Score: {newScore}";
        winPanelScore.text = $"Score: {gm.Score}";
        losePanelScore.text = $"Score: {gm.Score}";
    }

    private void UpdateCollectibleText(int collectiblesFound)
    {
        if(collectibleText) collectibleText.text = $"Collectibles: {collectiblesFound}/{gm.collectibleTotal}";
        winPanelCollectibles.text = $"Collectibles: {gm.collectiblesFoundTotal}/{gm.collectilbeOverall}";
        losePanelCollectibles.text = $"Collectibles: {gm.collectiblesFoundTotal}/{gm.collectilbeOverall}";
    }
    private void UpdateEndScreens (int levelsDone)
    {
        winPanelLevels.text = $"Floors Completed: {levelsDone}";
        winPanelUpgrades.text = $"Upgrades: +{gm.bonusSprintSpeed} speed, " +
            $"+{gm.bonusCrouchSpeed} crouch, " +
            $"+{gm.bonusDashSpeed} dash, " +
            $"+{gm.bonusDiveSpeed} dive, " +
            $"+{gm.bonusJumpForce} jump, " +
            $"+{gm.bonusWallRunSpeed} wall run";
        
        

        losePanelLevels.text = $"Floors Completed: {levelsDone}";
        losePanelUpgrades.text = $"Upgrades: +{gm.bonusSprintSpeed} speed, " +
            $"+{gm.bonusCrouchSpeed} crouch, " +
            $"+{gm.bonusDashSpeed} dash, " +
            $"+{gm.bonusDiveSpeed} dive, " +
            $"+{gm.bonusJumpForce} jump, " +
            $"+{gm.bonusWallRunSpeed} wall run";
        
        
    }
}
