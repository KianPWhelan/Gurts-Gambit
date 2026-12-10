using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    private static GameManager _instance;
    [SerializeField] public bool tutorialFlag = false;
    public bool endlessMode = false;
    public bool pendingEndlessCardSelection = false;
    public bool IsEndlessIntroCardSelectActive => endlessMode && pendingEndlessCardSelection;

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
    public event Action<int> OnUpgradesChanged;

    // Run & Floor Timers
    public float RunElapsedTime { get; private set; }
    public float FloorElapsedTime { get; private set; }
    public float LastCompletedFloorTime { get; private set; }
    public bool RunTimerRunning { get; private set; }
    public bool FloorTimerRunning { get; private set; }
    private bool awaitingFloorStartAfterLoad;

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
    public int upgradesCollected { get; private set; } = 0;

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
            SceneManager.sceneLoaded -= HandleSceneLoadedForTimers;
            SceneManager.sceneLoaded += HandleSceneLoadedForTimers;
            InitializeTimersForScene(SceneManager.GetActiveScene().name);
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

    private void OnDestroy()
    {
        if (_instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoadedForTimers;
        }
    }

    private void Update()
    {
        bool inMain = SceneManager.GetActiveScene().name == "Main";
        if (awaitingFloorStartAfterLoad &&
            inMain &&
            !LoadingScreenManager.IsLoadingActive &&
            !IsEndlessIntroCardSelectActive)
        {
            awaitingFloorStartAfterLoad = false;
            FloorElapsedTime = 0f;
            FloorTimerRunning = true;
            RunTimerRunning = true;
        }

        if (RunTimerRunning && !IsEndlessIntroCardSelectActive && inMain)
        {
            RunElapsedTime += Time.deltaTime;
        }

        if (FloorTimerRunning && !IsEndlessIntroCardSelectActive && inMain)
        {
            FloorElapsedTime += Time.deltaTime;
        }
    }

    private void HandleSceneLoadedForTimers(Scene scene, LoadSceneMode mode)
    {
        InitializeTimersForScene(scene.name);
    }

    private void InitializeTimersForScene(string sceneName)
    {
        if (sceneName == "Main")
        {
            FloorElapsedTime = 0f;
            FloorTimerRunning = false;
            awaitingFloorStartAfterLoad = true;
            if (!IsEndlessIntroCardSelectActive)
            {
                RunTimerRunning = true;
            }
        }
        else
        {
            awaitingFloorStartAfterLoad = false;
            FloorTimerRunning = false;
            RunTimerRunning = false;
        }
    }

    public void StopFloorTimer()
    {
        FloorTimerRunning = false;
        LastCompletedFloorTime = FloorElapsedTime;
    }

    public void StopAllTimers()
    {
        awaitingFloorStartAfterLoad = false;
        FloorTimerRunning = false;
        RunTimerRunning = false;
        LastCompletedFloorTime = FloorElapsedTime;
    }

    public static string FormatTime(float seconds)
    {
        if (seconds < 0f) seconds = 0f;
        int totalMinutes = Mathf.FloorToInt(seconds / 60f);
        float remainder = seconds - totalMinutes * 60f;
        return $"{totalMinutes:00}:{remainder:00.00}";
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
    public void Unlock(Ability a)
    {
        unlockedAbilities |= a;
        OnUpgradesChanged?.Invoke(upgradesCollected);
    }

    public void RecordUpgradeCollected()
    {
        upgradesCollected++;
        OnUpgradesChanged?.Invoke(upgradesCollected);
    }

    public bool HasAbility(Ability a) => (unlockedAbilities & a) == a;

    public void IncreaseJump(float increaseAmount)
    {
        bonusJumpForce += increaseAmount;
        OnUpgradesChanged?.Invoke(upgradesCollected);
    }

    public void IncreaseSprint(float increaseAmount) 
    {
        bonusSprintSpeed += increaseAmount;
        OnUpgradesChanged?.Invoke(upgradesCollected);
    }

    public void IncreaseDive(float increaseAmount) 
    {
        bonusDiveSpeed += increaseAmount;
        OnUpgradesChanged?.Invoke(upgradesCollected);
    }

    public void IncreaseCrouch(float increaseAmount)
    {
        bonusCrouchSpeed += increaseAmount;
        OnUpgradesChanged?.Invoke(upgradesCollected);
    }

    public void IncreaseDash(float increaseAmount)
    {
        bonusDashSpeed += increaseAmount;
        OnUpgradesChanged?.Invoke(upgradesCollected);
    }

    public void IncreaseWallRun(float increaseAmount)
    {
        bonusWallRunSpeed += increaseAmount;
        OnUpgradesChanged?.Invoke(upgradesCollected);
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
        collectiblesFoundTotal = 0;
        LevelsFinished = 0;
        endlessMode = false;
        pendingEndlessCardSelection = false;
        //Player
        collectibleTotal = 0;
        collectiblesFound = 0;
        Score = 0;
        upgradesCollected = 0;
        bonusJumpForce = 0;
        bonusSprintSpeed = 0;
        bonusDiveSpeed = 0;
        bonusCrouchSpeed = 0;
        bonusDashSpeed = 0;
        bonusWallRunSpeed = 0;
        unlockedAbilities = Ability.None;
        RunElapsedTime = 0f;
        FloorElapsedTime = 0f;
        LastCompletedFloorTime = 0f;
        RunTimerRunning = false;
        FloorTimerRunning = false;
        awaitingFloorStartAfterLoad = false;
        OnUpgradesChanged?.Invoke(upgradesCollected);

        //Gurt (Wednesday Mode keeps every ability unlocked)
        ResetGurtProgress();
        
    }

    

}
