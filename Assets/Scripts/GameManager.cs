using System;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    private static GameManager _instance;
    [SerializeField] public bool tutorialFlag = false;
    public bool endlessMode = false;

    public static GameManager instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindAnyObjectByType<GameManager>();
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
    public event Action<int> OnLevelFinished;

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

    private int levelsFinished = 0;
    public int levelsNeededToWin = 5;
    public int LevelsFinished 
    {
        get => levelsFinished;
        set
        {
            levelsFinished = value;
            OnLevelFinished?.Invoke(levelsFinished);
        }
    }
    public int collectiblesFoundTotal = 0;
    public int collectibleTotal = 0;
    public int collectilbeOverall = 0;

    //Player Unlocks
    public Ability unlockedAbilities { get; private set; } = Ability.None;
    public float baseJumpForce { get; private set; } = 12f;
    public float bonusJumpForce { get; private set; } = 0f;
    public float baseSprintSpeed { get; private set; } = 12f;
    public float bonusSprintSpeed { get; private set; } = 0f;
    public float baseDiveSpeed { get; private set; } = 12f;
    public float bonusDiveSpeed { get; private set; } = 0f;
    public float bonusCrouchSpeed {  get; private set; } = 0f;
    public float bonusDashSpeed { get; private set; } = 0f;
    public float bonusWallRunSpeed { get; private set; } = 0f;

    //Gurt Unlocks
    // Session-only flag (never saved): always false when the game launches.
    private static bool wednesdayMode;
    public static bool WednesdayMode => wednesdayMode;
    public bool isWednesday => wednesdayMode;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetWednesdayStatic() => wednesdayMode = false;
    public GurtAbility gurtUnlockedAbilities { get; private set; } = GurtAbility.None;
    public float gurtBonusSpeed { get; private set; } = 0f;
    public float gurtBonusJump {  get; private set; } = 0f;
    public float gurtBonusSpit { get; private set; } = 0f;
    public int gurtBonusClones { get; private set; } = 0;


    public bool unlockAllAbilities = false;
    public bool unlockAllGurtAbilities = false;
    public bool unlockSpecificAbilities = false;
    public bool unlockSpecificGurtAbilities = false;
    public Ability abilitiesForTesting = Ability.None;
    public GurtAbility gurtAbilitiesForTesting = GurtAbility.None;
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
            if (!TryGetComponent<WednesdayAtmosphere>(out _))
            {
                gameObject.AddComponent<WednesdayAtmosphere>();
            }
            if (unlockAllAbilities)
            {
                UnlockAll();
            }
            if (unlockAllGurtAbilities) 
            { 
                UnlockAllGurt();
            }
            if (unlockSpecificAbilities)
            {
                Unlock(abilitiesForTesting);
            }
            if (unlockSpecificGurtAbilities)
            {
                GurtUnlock(gurtAbilitiesForTesting);
            }
            
        }
    }

    public void SetTotalCollectibles()
    {
        collectibleTotal = FindObjectsByType<Collectible>().Length;
        collectilbeOverall += collectibleTotal;
        CollectiblesFound = 0;
    }

    // Player Upgrade Functions
    private void UnlockAll()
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

    public void IncreaseCrouch(float increaseAmount)
    {
        bonusCrouchSpeed += increaseAmount;
    }

    public void IncreaseDash(float increaseAmount)
    {
        bonusDashSpeed += increaseAmount;
    }

    public void IncreaseWallRun(float increaseAmount)
    {
        bonusWallRunSpeed += increaseAmount;
    }

    //Gurt Upgrade Functions
    private void UnlockAllGurt()
    {
        GurtUnlock(GurtAbility.Spit);
        GurtUnlock(GurtAbility.Clone);
        GurtUnlock(GurtAbility.Speed);
        GurtUnlock(GurtAbility.Jump);
    }

    public void GurtUnlock(GurtAbility a) { gurtUnlockedAbilities |= a; }
    public bool GurtHasAbility(GurtAbility a) => (gurtUnlockedAbilities & a) == a;

    public void GurtIncreaseJump(float increaseAmount)
    {
        gurtBonusJump += increaseAmount;
    }
    public void GurtIncreaseSpeed(float increaseAmount)
    {
        gurtBonusSpeed += increaseAmount;
    }
    public void GurtIncreaseSpit(float increaseAmount)
    {
        gurtBonusSpit += increaseAmount;
    }
    public void GurtIncreaseClones(int increaseAmount)
    {
        gurtBonusClones += increaseAmount;
    }


    /// <summary>
    /// Turns Wednesday Mode on/off for the run. On: Gurt owns every ability from level 1 (and keeps them across
    /// resets). Off: Gurt's progression is cleared back to a normal fresh run. Only call from the main menu.
    /// </summary>
    public void SetWednesdayMode(bool on)
    {
        if (wednesdayMode == on) return;
        wednesdayMode = on;
        ResetGurtProgress();
    }

    private void ResetGurtProgress()
    {
        gurtUnlockedAbilities = GurtAbility.None;
        gurtBonusJump = 0;
        gurtBonusClones = 0;
        gurtBonusSpeed = 0;
        gurtBonusSpit = 0;
        if (wednesdayMode) UnlockAllGurt();
    }

    public void ResetGameManager()
    {
        collectilbeOverall = 0;
        LevelsFinished = 0;
        endlessMode = false;
        //Player
        collectibleTotal = 0;
        collectiblesFound = 0;
        score = 0;
        bonusJumpForce = 0;
        bonusSprintSpeed = 0;
        bonusDiveSpeed = 0;
        bonusCrouchSpeed = 0;
        bonusDashSpeed = 0;
        unlockedAbilities = Ability.None;

        //Gurt (Wednesday Mode keeps every ability unlocked)
        ResetGurtProgress();
        
    }

    

}
