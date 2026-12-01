using System;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    private static GameManager _instance;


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
    public float baseJumpForce { get; private set; } = 12f;
    public float bonusJumpForce { get; private set; } = 0f;
    public float baseSprintSpeed { get; private set; } = 12f;
    public float bonusSprintSpeed { get; private set; } = 0f;
    public float baseDiveSpeed { get; private set; } = 12f;
    public float bonusDiveSpeed { get; private set; } = 0f;


    public bool unlockAllAbilities = true;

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
            if (unlockAllAbilities)
            {
                UnlockAll();
            }
            
        }
    }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        //SetTotalCollectibles();
    }

    public void SetTotalCollectibles()
    {
        collectibleTotal = FindObjectsByType<Collectible>().Length;
        Debug.Log($"Total Collectibles: {collectibleTotal}");
    }
    public void UnlockAll()
    {
        Unlock(Ability.Crouch);
        Unlock(Ability.Sprint);
        Unlock(Ability.WallRun);
        Unlock(Ability.DoubleJump);
        Unlock(Ability.Dash);
        Unlock(Ability.Dive);
    }
    public void Unlock(Ability a) { unlockedAbilities |= a;}
    public bool HasAbility(Ability a) => (unlockedAbilities & a) == a;

    public void IncreaseJump(float increaseAmount)
    {
        bonusJumpForce += increaseAmount;
    }

    public void IncreaseSprint(float increaseAmount) 
    {
        bonusSprintSpeed += increaseAmount;
    }

    public void IncreaseDive(float increaseAmount) 
    {
        bonusDiveSpeed += increaseAmount;
    }

    public void ResetGameManager()
    {
        collectibleTotal = 0;
        collectiblesFound = 0;
        score = 0;
        bonusJumpForce = 0;
        bonusSprintSpeed = 0;
        bonusDiveSpeed = 0;
    }
}
