using TMPro;
using UnityEngine;

public class LevelUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI collectibleText;
    [SerializeField] private TextMeshProUGUI scoreText;

    private void Awake()
    {
        GameManager.instance.OnScoreChanged += UpdateScoreText;
        GameManager.instance.OnCollectiblesChanged += UpdateCollectibleText;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
        UpdateScoreText(GameManager.instance.Score);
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
