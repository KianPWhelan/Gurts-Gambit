using TMPro;
using UnityEngine;

public class LevelUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI collectibleText;
    [SerializeField] private TextMeshProUGUI scoreText;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        GameManager.instance.OnScoreChanged += UpdateScoreText;
        GameManager.instance.OnCollectiblesChanged += UpdateCollectibleText;
        UpdateScoreText(GameManager.instance.Score);

        GameManager.instance.SetTotalCollectibles();
        UpdateCollectibleText(GameManager.instance.CollectiblesFound);
    }

    private void UpdateScoreText(int newScore)
    {
        scoreText.text = $"Score: {newScore}";
    }

    private void UpdateCollectibleText(int collectiblesFound)
    {
        collectibleText.text = $"Collectibles: {collectiblesFound}/{GameManager.instance.collectibleTotal}";
    }
}
