using System;
using System.Collections.Generic;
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

    // Run Move & High-Score Tracking
    private readonly Dictionary<string, int> sessionMoveSelected = new Dictionary<string, int>();
    private readonly Dictionary<string, int> sessionMoveUsed = new Dictionary<string, int>();
    private float bestFloorTimeThisRun;
    private bool runStatsRecorded;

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

    // Sandbox practice mode (single Gurt-less stage with all abilities unlocked).
    private static bool pendingSandboxMode;
    public static bool PendingSandboxMode => pendingSandboxMode;
    public bool sandboxMode { get; private set; }

    public static void SetPendingSandboxMode(bool enabled)
    {
        pendingSandboxMode = enabled;
        if (enabled)
        {
            SetStaticWednesdayMode(false);
        }
    }

    /// <summary>
    /// Sets Wednesday Mode globally (safe to call even before a GameManager instance exists).
    /// Requires game completion to enable unless overriding via existing save progression.
    /// </summary>
    public static void SetStaticWednesdayMode(bool on)
    {
        if (on && !SaveSystem.HasCompletedGame)
        {
            on = false;
        }

        if (_instance != null)
        {
            _instance.SetWednesdayMode(on);
        }
        else
        {
            wednesdayMode = on;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticModes()
    {
        wednesdayMode = false;
        pendingSandboxMode = false;
    }
    public GurtAbility gurtUnlockedAbilities { get; private set; } = GurtAbility.None;
    public float gurtBonusSpeed { get; private set; } = 0f;
    public float gurtBonusJump {  get; private set; } = 0f;
    public float gurtBonusSpit { get; private set; } = 0f;
    public int gurtBonusClones { get; private set; } = 0;


    [Header("Discord Rich Presence")]
    [Tooltip("Your Discord Developer Portal Application Client ID (or place inside Assets/Resources/DiscordConfig.txt).")]
    [SerializeField] private string discordApplicationId = "";
    private DiscordRichPresence discordPresence;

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
            if (!TryGetComponent<DiscordRichPresence>(out discordPresence))
            {
                discordPresence = gameObject.AddComponent<DiscordRichPresence>();
            }
            discordPresence.Configure(discordApplicationId);
            if (unlockAllAbilities || pendingSandboxMode)
            {
                if (pendingSandboxMode)
                {
                    BeginSandboxMode();
                }
                else
                {
                    UnlockAll();
                }
            }
            if (wednesdayMode && !sandboxMode)
            {
                Unlock(Ability.Sprint);
                UnlockAllGurt();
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
        if (sandboxMode)
        {
            awaitingFloorStartAfterLoad = false;
            FloorTimerRunning = false;
            RunTimerRunning = false;
            return;
        }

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
        if (discordPresence != null) discordPresence.ForceRefreshNow();
    }

    private void InitializeTimersForScene(string sceneName)
    {
        if (sceneName == "Main" && !sandboxMode)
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
            if (sandboxMode)
            {
                FloorElapsedTime = 0f;
                RunElapsedTime = 0f;
            }
        }
    }

    public void StopFloorTimer()
    {
        FloorTimerRunning = false;
        LastCompletedFloorTime = FloorElapsedTime;
        if (FloorElapsedTime > 0.01f && (bestFloorTimeThisRun <= 0.01f || FloorElapsedTime < bestFloorTimeThisRun))
        {
            bestFloorTimeThisRun = FloorElapsedTime;
        }
    }

    public void StopAllTimers()
    {
        awaitingFloorStartAfterLoad = false;
        FloorTimerRunning = false;
        RunTimerRunning = false;
        LastCompletedFloorTime = FloorElapsedTime;
        if (FloorElapsedTime > 0.01f && (bestFloorTimeThisRun <= 0.01f || FloorElapsedTime < bestFloorTimeThisRun))
        {
            bestFloorTimeThisRun = FloorElapsedTime;
        }
    }

    public void RecordMoveSelected(Ability ability)
    {
        if (sandboxMode) return;
        string moveId = AbilityToMoveId(ability);
        if (string.IsNullOrEmpty(moveId)) return;

        sessionMoveSelected.TryGetValue(moveId, out int cur);
        sessionMoveSelected[moveId] = cur + 1;
    }

    public void RecordMoveUsed(string moveId)
    {
        if (sandboxMode || string.IsNullOrEmpty(moveId)) return;

        sessionMoveUsed.TryGetValue(moveId, out int cur);
        sessionMoveUsed[moveId] = cur + 1;
    }

    public void BeginEndlessModeContinuation()
    {
        endlessMode = true;
        pendingEndlessCardSelection = true;
        runStatsRecorded = false;
    }

    public void BeginSandboxMode()
    {
        pendingSandboxMode = false;
        sandboxMode = true;
        endlessMode = false;
        pendingEndlessCardSelection = false;
        awaitingFloorStartAfterLoad = false;
        FloorTimerRunning = false;
        RunTimerRunning = false;
        FloorElapsedTime = 0f;
        RunElapsedTime = 0f;
        sessionMoveSelected.Clear();
        sessionMoveUsed.Clear();
        UnlockAll();
    }

    public void FinalizeAndSaveRunStats(bool wonRun, bool quitEarly = false)
    {
        if (runStatsRecorded || sandboxMode) return;

        bool hasMeaningfulActivity = wonRun || LevelsFinished > 0 || Score > 0 || RunElapsedTime > 0.5f ||
                                     sessionMoveSelected.Count > 0 || sessionMoveUsed.Count > 0;
        if (!hasMeaningfulActivity) return;

        runStatsRecorded = true;
        StopAllTimers();

        RunStatsSnapshot snapshot = new RunStatsSnapshot
        {
            hasData = true,
            wonRun = wonRun,
            quitEarly = quitEarly,
            endlessMode = endlessMode,
            score = Score,
            floorsCompleted = LevelsFinished,
            collectiblesFound = collectiblesFoundTotal,
            collectiblesTotal = collectilbeOverall,
            upgradesCollected = upgradesCollected,
            runTimeSeconds = RunElapsedTime,
            bestFloorTimeSeconds = bestFloorTimeThisRun > 0.01f ? bestFloorTimeThisRun : LastCompletedFloorTime
        };

        SaveSystem.RecordRunOutcome(snapshot, sessionMoveSelected, sessionMoveUsed, wednesdayMode);
    }

    private static string AbilityToMoveId(Ability a)
    {
        switch (a)
        {
            case Ability.DoubleJump: return "DoubleJump";
            case Ability.Sprint: return "Sprint";
            case Ability.Dash: return "Dash";
            case Ability.Dive: return "Dive";
            case Ability.Crouch: return "Crouch";
            case Ability.WallRun: return "WallRun";
            default: return null;
        }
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
        if (sandboxMode) return;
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
    /// resets) and Yo starts with Sprint. Off: Gurt's progression is cleared back to a normal fresh run.
    /// Only call from the main menu.
    /// </summary>
    public void SetWednesdayMode(bool on)
    {
        if (on && !SaveSystem.HasCompletedGame)
        {
            on = false;
        }
        if (wednesdayMode == on) return;
        wednesdayMode = on;
        ResetGurtProgress();
        if (wednesdayMode && !sandboxMode)
        {
            Unlock(Ability.Sprint);
        }
        else if (!wednesdayMode && !sandboxMode && LevelsFinished == 0 && upgradesCollected == 0)
        {
            unlockedAbilities &= ~Ability.Sprint;
            OnUpgradesChanged?.Invoke(upgradesCollected);
        }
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
        sandboxMode = false;
        pendingSandboxMode = false;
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
        sessionMoveSelected.Clear();
        sessionMoveUsed.Clear();
        bestFloorTimeThisRun = 0f;
        runStatsRecorded = false;
        OdysseyCameraRig.ResetPersistedZoom();
        OnUpgradesChanged?.Invoke(upgradesCollected);

        //Gurt (Wednesday Mode keeps every ability unlocked and starts Yo with Sprint)
        ResetGurtProgress();
        if (wednesdayMode)
        {
            Unlock(Ability.Sprint);
        }
        
    }

    

}
