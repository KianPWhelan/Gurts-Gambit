using System;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    private static GameManager _instance;

    // Lazily finds or creates the manager so scenes without a GameManager object (1stScene, 2ndScene)
    // or scripts that run before it exists never see null.
    public static GameManager instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindFirstObjectByType<GameManager>();
                if (_instance == null)
                {
                    _instance = new GameObject("GameManager").AddComponent<GameManager>();
                }
            }
            return _instance;
        }
        private set => _instance = value;
    }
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

    public Ability unlockedAbilities { get; private set; } = Ability.None;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
        }
        else
        {
            _instance = this;
            DontDestroyOnLoad(gameObject);
            UnlockAll();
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
    public void UnlockAll()
    {
        Unlock(Ability.Crouch);
        Unlock(Ability.Sprint);
        Unlock(Ability.WallRun);
        Unlock(Ability.Slide);
        Unlock(Ability.Dash);
        Unlock(Ability.Dive);
    }
    public void Unlock(Ability a) { unlockedAbilities |= a;}
    public bool HasAbility(Ability a) => (unlockedAbilities & a) == a;
}
