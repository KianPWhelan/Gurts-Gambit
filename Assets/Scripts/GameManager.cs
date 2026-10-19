using System;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    public static GameManager instance { get; private set; }
    public event Action<int> OnScoreChanged;
    public event Action<int> OnCollectiblesChanged;

    private int score = 0;
    public int Score
    {
        get => score;
        set
        {
            score = value;
            OnScoreChanged?.Invoke(score);
        }
    }

    private int collectiblesFound = 0;
    public int CollectiblesFound
    {
        get => collectiblesFound;
        set
        {
            collectiblesFound = value;
            OnCollectiblesChanged?.Invoke(collectiblesFound);
        }
    }

    public int collectibleTotal = 0;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
        }
        else
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
    }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        SetTotalCollectibles();
    }

    public void SetTotalCollectibles()
    {
        collectibleTotal = FindObjectsByType<Collectible>().Length;
    }
    
}
