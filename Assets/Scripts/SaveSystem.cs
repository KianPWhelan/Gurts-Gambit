using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public class ActionBindingEntry
{
    public string actionId;
    public string gamepadPath;
    public string keyboardMousePath;

    public ActionBindingEntry Clone()
    {
        return new ActionBindingEntry
        {
            actionId = actionId,
            gamepadPath = gamepadPath,
            keyboardMousePath = keyboardMousePath
        };
    }
}

[Serializable]
public class MoveStatEntry
{
    public string moveId;
    public int timesSelected;
    public int timesUsed;

    public MoveStatEntry Clone()
    {
        return new MoveStatEntry
        {
            moveId = moveId,
            timesSelected = timesSelected,
            timesUsed = timesUsed
        };
    }
}

[Serializable]
public class RunStatsSnapshot
{
    public bool hasData;
    public bool wonRun;
    public bool quitEarly;
    public bool endlessMode;
    public int score;
    public int floorsCompleted;
    public int collectiblesFound;
    public int collectiblesTotal;
    public int upgradesCollected;
    public float runTimeSeconds;
    public float bestFloorTimeSeconds;
    public string favoriteMove;

    public RunStatsSnapshot Clone()
    {
        return new RunStatsSnapshot
        {
            hasData = hasData,
            wonRun = wonRun,
            quitEarly = quitEarly,
            endlessMode = endlessMode,
            score = score,
            floorsCompleted = floorsCompleted,
            collectiblesFound = collectiblesFound,
            collectiblesTotal = collectiblesTotal,
            upgradesCollected = upgradesCollected,
            runTimeSeconds = runTimeSeconds,
            bestFloorTimeSeconds = bestFloorTimeSeconds,
            favoriteMove = favoriteMove
        };
    }
}

[Serializable]
public class ModeCareerStats
{
    public int totalRunsPlayed = 0;
    public int totalWins = 0;
    public int totalDeaths = 0;
    public int highestScore = 0;
    public int mostFloorsCompleted = 0;
    public float fastestWinTimeSeconds = 0f;
    public int mostCollectiblesInRun = 0;
    public RunStatsSnapshot lastRun = new RunStatsSnapshot();
    public RunStatsSnapshot bestRun = new RunStatsSnapshot();
    public List<MoveStatEntry> moveStats = new List<MoveStatEntry>();

    public ModeCareerStats Clone()
    {
        ModeCareerStats copy = new ModeCareerStats
        {
            totalRunsPlayed = totalRunsPlayed,
            totalWins = totalWins,
            totalDeaths = totalDeaths,
            highestScore = highestScore,
            mostFloorsCompleted = mostFloorsCompleted,
            fastestWinTimeSeconds = fastestWinTimeSeconds,
            mostCollectiblesInRun = mostCollectiblesInRun,
            lastRun = lastRun != null ? lastRun.Clone() : new RunStatsSnapshot(),
            bestRun = bestRun != null ? bestRun.Clone() : new RunStatsSnapshot()
        };

        if (moveStats != null)
        {
            for (int i = 0; i < moveStats.Count; i++)
            {
                if (moveStats[i] != null) copy.moveStats.Add(moveStats[i].Clone());
            }
        }

        return copy;
    }

    public MoveStatEntry FindOrCreateMoveStat(string moveId)
    {
        if (string.IsNullOrEmpty(moveId)) return null;
        if (moveStats == null) moveStats = new List<MoveStatEntry>();

        for (int i = 0; i < moveStats.Count; i++)
        {
            if (moveStats[i] != null && moveStats[i].moveId == moveId)
            {
                return moveStats[i];
            }
        }

        MoveStatEntry entry = new MoveStatEntry { moveId = moveId };
        moveStats.Add(entry);
        return entry;
    }

    public void EnsureInitialized(string[] trackedMoveOrder)
    {
        if (moveStats == null) moveStats = new List<MoveStatEntry>();
        if (lastRun == null) lastRun = new RunStatsSnapshot();
        if (bestRun == null) bestRun = new RunStatsSnapshot();

        if (trackedMoveOrder == null) return;
        for (int i = 0; i < trackedMoveOrder.Length; i++)
        {
            FindOrCreateMoveStat(trackedMoveOrder[i]);
        }
    }

    public void Reset(string[] trackedMoveOrder)
    {
        totalRunsPlayed = 0;
        totalWins = 0;
        totalDeaths = 0;
        highestScore = 0;
        mostFloorsCompleted = 0;
        fastestWinTimeSeconds = 0f;
        mostCollectiblesInRun = 0;
        lastRun = new RunStatsSnapshot();
        bestRun = new RunStatsSnapshot();
        if (moveStats == null) moveStats = new List<MoveStatEntry>();
        else moveStats.Clear();
        EnsureInitialized(trackedMoveOrder);
    }
}

[Serializable]
public class GameSaveData
{
    public int version = 2;
    public bool hasCompletedGame = false;
    public bool pendingFirstCompletionPopup = false;
    public List<ActionBindingEntry> controlBindings = new List<ActionBindingEntry>();

    // Normal Mode Career & High-Score Statistics (kept at top level for existing save compatibility)
    public int totalRunsPlayed = 0;
    public int totalWins = 0;
    public int totalDeaths = 0;
    public int highestScore = 0;
    public int mostFloorsCompleted = 0;
    public float fastestWinTimeSeconds = 0f;
    public int mostCollectiblesInRun = 0;
    public RunStatsSnapshot lastRun = new RunStatsSnapshot();
    public RunStatsSnapshot bestRun = new RunStatsSnapshot();
    public List<MoveStatEntry> moveStats = new List<MoveStatEntry>();

    // Wednesday Mode Career & High-Score Statistics
    public ModeCareerStats wednesdayStats = new ModeCareerStats();

    public GameSaveData Clone()
    {
        GameSaveData copy = new GameSaveData
        {
            version = version,
            hasCompletedGame = hasCompletedGame,
            pendingFirstCompletionPopup = pendingFirstCompletionPopup,
            totalRunsPlayed = totalRunsPlayed,
            totalWins = totalWins,
            totalDeaths = totalDeaths,
            highestScore = highestScore,
            mostFloorsCompleted = mostFloorsCompleted,
            fastestWinTimeSeconds = fastestWinTimeSeconds,
            mostCollectiblesInRun = mostCollectiblesInRun,
            lastRun = lastRun != null ? lastRun.Clone() : new RunStatsSnapshot(),
            bestRun = bestRun != null ? bestRun.Clone() : new RunStatsSnapshot(),
            wednesdayStats = wednesdayStats != null ? wednesdayStats.Clone() : new ModeCareerStats()
        };

        if (controlBindings != null)
        {
            for (int i = 0; i < controlBindings.Count; i++)
            {
                if (controlBindings[i] != null)
                {
                    copy.controlBindings.Add(controlBindings[i].Clone());
                }
            }
        }

        if (moveStats != null)
        {
            for (int i = 0; i < moveStats.Count; i++)
            {
                if (moveStats[i] != null)
                {
                    copy.moveStats.Add(moveStats[i].Clone());
                }
            }
        }

        return copy;
    }

    public ModeCareerStats ExtractNormalCareerStats()
    {
        return new ModeCareerStats
        {
            totalRunsPlayed = totalRunsPlayed,
            totalWins = totalWins,
            totalDeaths = totalDeaths,
            highestScore = highestScore,
            mostFloorsCompleted = mostFloorsCompleted,
            fastestWinTimeSeconds = fastestWinTimeSeconds,
            mostCollectiblesInRun = mostCollectiblesInRun,
            lastRun = lastRun ?? new RunStatsSnapshot(),
            bestRun = bestRun ?? new RunStatsSnapshot(),
            moveStats = moveStats ?? new List<MoveStatEntry>()
        };
    }

    public void ApplyNormalCareerStats(ModeCareerStats stats)
    {
        if (stats == null) return;
        totalRunsPlayed = stats.totalRunsPlayed;
        totalWins = stats.totalWins;
        totalDeaths = stats.totalDeaths;
        highestScore = stats.highestScore;
        mostFloorsCompleted = stats.mostFloorsCompleted;
        fastestWinTimeSeconds = stats.fastestWinTimeSeconds;
        mostCollectiblesInRun = stats.mostCollectiblesInRun;
        lastRun = stats.lastRun ?? new RunStatsSnapshot();
        bestRun = stats.bestRun ?? new RunStatsSnapshot();
        moveStats = stats.moveStats ?? new List<MoveStatEntry>();
    }
}

/// <summary>
/// Persistent JSON game save system stored under Application.persistentDataPath.
/// Stores controller/KBM custom bindings, completion unlock state, career high-scores,
/// last/best run records, and per-move selection & usage statistics.
/// </summary>
public static class SaveSystem
{
    private const string SaveFileName = "gurts_gambit_save.json";

    public static readonly string[] TrackedMoveOrder =
    {
        "Jump",
        "DoubleJump",
        "JumpChain",
        "WallJump",
        "Sprint",
        "Dash",
        "Dive",
        "Crouch",
        "Slide",
        "Backflip",
        "LongJump",
        "WallRun"
    };

    // Visible stats rows (Slide hidden for now while keeping its persisted MoveStatEntry data intact).
    public static readonly string[] VisibleStatsMoveOrder =
    {
        "Jump",
        "DoubleJump",
        "JumpChain",
        "WallJump",
        "Sprint",
        "Dash",
        "Dive",
        "Crouch",
        "Backflip",
        "LongJump",
        "WallRun"
    };

    private static GameSaveData cachedSave;

    public static string SaveFilePath => Path.Combine(Application.persistentDataPath, SaveFileName);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        cachedSave = null;
    }

    public static GameSaveData Load(bool forceReload = false)
    {
        if (cachedSave != null && !forceReload)
        {
            return cachedSave;
        }

        string path = SaveFilePath;
        if (File.Exists(path))
        {
            try
            {
                string json = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    GameSaveData loaded = JsonUtility.FromJson<GameSaveData>(json);
                    if (loaded != null)
                    {
                        EnsureCollectionsInitialized(loaded);
                        cachedSave = loaded;
                        return cachedSave;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Failed to read save file at '{path}': {ex.Message}");
            }
        }

        cachedSave = new GameSaveData();
        EnsureCollectionsInitialized(cachedSave);
        return cachedSave;
    }

    public static void Save(GameSaveData data)
    {
        GameSaveData toStore = data != null ? data.Clone() : new GameSaveData();
        EnsureCollectionsInitialized(toStore);
        cachedSave = toStore;

        string path = SaveFilePath;
        try
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonUtility.ToJson(toStore, true);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveSystem] Failed to write save file at '{path}': {ex.Message}");
        }
    }

    public static bool HasCompletedGame => Load().hasCompletedGame;
    public static bool HasPendingFirstCompletionPopup => Load().pendingFirstCompletionPopup;

    public static void MarkGameCompleted()
    {
        GameSaveData data = Load();
        if (!MarkCompletionFlag(data)) return;
        Save(data);
    }

    public static void ClearFirstCompletionPopup()
    {
        GameSaveData data = Load();
        if (!data.pendingFirstCompletionPopup) return;
        data.pendingFirstCompletionPopup = false;
        Save(data);
    }

    private static bool MarkCompletionFlag(GameSaveData data)
    {
        if (data == null || data.hasCompletedGame) return false;
        data.hasCompletedGame = true;
        data.pendingFirstCompletionPopup = true;
        return true;
    }

    public static ModeCareerStats GetCareerStats(GameSaveData data, bool wednesdayMode)
    {
        if (data == null) return new ModeCareerStats();
        EnsureCollectionsInitialized(data);
        return wednesdayMode ? data.wednesdayStats : data.ExtractNormalCareerStats();
    }

    public static ActionBindingEntry FindOrCreateBinding(GameSaveData data, string actionId)
    {
        if (data == null) return null;
        if (data.controlBindings == null) data.controlBindings = new List<ActionBindingEntry>();

        for (int i = 0; i < data.controlBindings.Count; i++)
        {
            if (data.controlBindings[i] != null && data.controlBindings[i].actionId == actionId)
            {
                return data.controlBindings[i];
            }
        }

        ActionBindingEntry entry = new ActionBindingEntry { actionId = actionId };
        data.controlBindings.Add(entry);
        return entry;
    }

    public static MoveStatEntry FindOrCreateMoveStat(GameSaveData data, string moveId)
    {
        if (data == null || string.IsNullOrEmpty(moveId)) return null;
        if (data.moveStats == null) data.moveStats = new List<MoveStatEntry>();

        for (int i = 0; i < data.moveStats.Count; i++)
        {
            if (data.moveStats[i] != null && data.moveStats[i].moveId == moveId)
            {
                return data.moveStats[i];
            }
        }

        MoveStatEntry entry = new MoveStatEntry { moveId = moveId };
        data.moveStats.Add(entry);
        return entry;
    }

    public static void RecordRunOutcome(
        RunStatsSnapshot runSummary,
        Dictionary<string, int> sessionSelected,
        Dictionary<string, int> sessionUsed)
    {
        RecordRunOutcome(runSummary, sessionSelected, sessionUsed, GameManager.WednesdayMode);
    }

    public static void RecordRunOutcome(
        RunStatsSnapshot runSummary,
        Dictionary<string, int> sessionSelected,
        Dictionary<string, int> sessionUsed,
        bool isWednesdayMode)
    {
        if (runSummary == null) return;
        if (GameManager.instance != null && GameManager.instance.sandboxMode) return;

        GameSaveData data = Load();
        EnsureCollectionsInitialized(data);
        ModeCareerStats target = isWednesdayMode ? data.wednesdayStats : data.ExtractNormalCareerStats();

        target.totalRunsPlayed++;
        if (runSummary.wonRun)
        {
            target.totalWins++;
            MarkCompletionFlag(data);
        }
        else if (!runSummary.quitEarly)
        {
            target.totalDeaths++;
        }

        // Accumulate session move counts into career moveStats
        if (sessionSelected != null)
        {
            foreach (KeyValuePair<string, int> kv in sessionSelected)
            {
                if (kv.Value <= 0) continue;
                MoveStatEntry entry = target.FindOrCreateMoveStat(kv.Key);
                entry.timesSelected += kv.Value;
            }
        }

        if (sessionUsed != null)
        {
            foreach (KeyValuePair<string, int> kv in sessionUsed)
            {
                if (kv.Value <= 0) continue;
                MoveStatEntry entry = target.FindOrCreateMoveStat(kv.Key);
                entry.timesUsed += kv.Value;
            }
        }

        // Compute session favorite move for the snapshot
        runSummary.favoriteMove = ComputeFavoriteMoveFromSession(sessionSelected, sessionUsed);
        runSummary.hasData = true;
        target.lastRun = runSummary.Clone();

        // Update Career High Records
        if (runSummary.score > target.highestScore) target.highestScore = runSummary.score;
        if (runSummary.floorsCompleted > target.mostFloorsCompleted) target.mostFloorsCompleted = runSummary.floorsCompleted;
        if (runSummary.collectiblesFound > target.mostCollectiblesInRun) target.mostCollectiblesInRun = runSummary.collectiblesFound;
        if (runSummary.wonRun && runSummary.runTimeSeconds > 0.01f &&
            (target.fastestWinTimeSeconds <= 0.01f || runSummary.runTimeSeconds < target.fastestWinTimeSeconds))
        {
            target.fastestWinTimeSeconds = runSummary.runTimeSeconds;
        }

        if (IsBetterRun(runSummary, target.bestRun))
        {
            target.bestRun = runSummary.Clone();
        }

        if (!isWednesdayMode)
        {
            data.ApplyNormalCareerStats(target);
        }

        Save(data);
    }

    public static string ComputeFavoriteMove(IReadOnlyList<MoveStatEntry> entries, out int bestSelected, out int bestUsed)
    {
        bestSelected = 0;
        bestUsed = 0;
        if (entries == null || entries.Count == 0) return "None Yet";

        string bestId = null;
        int bestWeight = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            MoveStatEntry e = entries[i];
            if (e == null || e.moveId == "Slide") continue;
            int weight = CalculateMoveMasteryScore(e.moveId, e.timesSelected, e.timesUsed);
            if (weight <= 0) continue;

            if (weight > bestWeight ||
                (weight == bestWeight && e.timesSelected > bestSelected) ||
                (weight == bestWeight && e.timesSelected == bestSelected && e.timesUsed > bestUsed))
            {
                bestWeight = weight;
                bestId = e.moveId;
                bestSelected = e.timesSelected;
                bestUsed = e.timesUsed;
            }
        }

        return !string.IsNullOrEmpty(bestId) ? GetDisplayNameForMove(bestId) : "None Yet";
    }

    /// <summary>
    /// Computes weighted preference score so base Jump (spammed constantly) doesn't
    /// automatically beat specialty, card-selected, or situational combo moves.
    /// </summary>
    public static int CalculateMoveMasteryScore(string moveId, int timesSelected, int timesUsed)
    {
        if (timesSelected <= 0 && timesUsed <= 0) return 0;

        switch (moveId)
        {
            case "Jump":
                return Mathf.Max(timesUsed > 0 ? 1 : 0, Mathf.RoundToInt(timesUsed * 0.20f));
            case "Sprint":
                return timesSelected * 12 + timesUsed * 2;
            case "Crouch":
                return timesSelected * 14 + timesUsed * 3;
            case "Slide":
                return timesUsed * 4;
            case "DoubleJump":
                return timesSelected * 15 + timesUsed * 3;
            case "Dive":
                return timesSelected * 15 + timesUsed * 4;
            case "Dash":
                return timesSelected * 16 + timesUsed * 5;
            case "WallRun":
                return timesSelected * 16 + timesUsed * 5;
            case "LongJump":
                return timesUsed * 7;
            case "Backflip":
                return timesUsed * 9;
            case "JumpChain":
                return timesUsed * 11;
            case "WallJump":
                return timesUsed * 7;
            default:
                return timesSelected * 12 + timesUsed * 3;
        }
    }

    public static string GetDisplayNameForMove(string moveId)
    {
        switch (moveId)
        {
            case "Jump": return "Jump";
            case "DoubleJump": return "Double Jump";
            case "JumpChain": return "Jump Chain";
            case "WallJump": return "Wall Jump";
            case "Sprint": return "Sprint";
            case "Dash": return "Dash";
            case "Dive": return "Dive";
            case "Crouch": return "Crouch";
            case "Slide": return "Slide";
            case "Backflip": return "Backflip";
            case "LongJump": return "Long Jump";
            case "WallRun": return "Wall Run";
            default: return string.IsNullOrEmpty(moveId) ? "None Yet" : moveId;
        }
    }

    public static string GetSelectedColumnLabelForMove(string moveId, int timesSelected)
    {
        switch (moveId)
        {
            case "Jump": return "Base";
            case "Slide":
            case "Backflip":
            case "LongJump":
                return "Crouch Card";
            case "JumpChain":
            case "WallJump":
                return "2x Jump Card";
            default:
                return $"{timesSelected}";
        }
    }

    public static void ResetStatsOnly() => ResetStatsOnly(wednesdayMode: false);

    public static void ResetStatsOnly(bool wednesdayMode)
    {
        GameSaveData data = Load();
        EnsureCollectionsInitialized(data);
        if (wednesdayMode)
        {
            data.wednesdayStats.Reset(TrackedMoveOrder);
        }
        else
        {
            ModeCareerStats normal = data.ExtractNormalCareerStats();
            normal.Reset(TrackedMoveOrder);
            data.ApplyNormalCareerStats(normal);
        }
        Save(data);
    }

    private static string ComputeFavoriteMoveFromSession(
        Dictionary<string, int> sessionSelected,
        Dictionary<string, int> sessionUsed)
    {
        string bestId = null;
        int bestWeight = 0;
        int bestSel = 0;

        foreach (string moveId in TrackedMoveOrder)
        {
            int sel = sessionSelected != null && sessionSelected.TryGetValue(moveId, out int s) ? s : 0;
            int used = sessionUsed != null && sessionUsed.TryGetValue(moveId, out int u) ? u : 0;
            int weight = CalculateMoveMasteryScore(moveId, sel, used);
            if (weight <= 0) continue;

            if (weight > bestWeight || (weight == bestWeight && sel > bestSel))
            {
                bestWeight = weight;
                bestSel = sel;
                bestId = moveId;
            }
        }

        return !string.IsNullOrEmpty(bestId) ? GetDisplayNameForMove(bestId) : "None Yet";
    }

    private static bool IsBetterRun(RunStatsSnapshot candidate, RunStatsSnapshot currentBest)
    {
        if (candidate == null || !candidate.hasData) return false;
        if (currentBest == null || !currentBest.hasData) return true;

        // Higher score wins; ties break by floors completed, won state, then faster time.
        if (candidate.wonRun != currentBest.wonRun && candidate.floorsCompleted == currentBest.floorsCompleted && candidate.score == currentBest.score)
            return candidate.wonRun;
        if (candidate.floorsCompleted != currentBest.floorsCompleted)
            return candidate.floorsCompleted > currentBest.floorsCompleted;
        if (candidate.score != currentBest.score)
            return candidate.score > currentBest.score;
        return candidate.runTimeSeconds > 0.01f &&
               (currentBest.runTimeSeconds <= 0.01f || candidate.runTimeSeconds < currentBest.runTimeSeconds);
    }

    private static void EnsureCollectionsInitialized(GameSaveData data)
    {
        if (data.controlBindings == null) data.controlBindings = new List<ActionBindingEntry>();
        if (data.moveStats == null) data.moveStats = new List<MoveStatEntry>();
        if (data.lastRun == null) data.lastRun = new RunStatsSnapshot();
        if (data.bestRun == null) data.bestRun = new RunStatsSnapshot();
        if (data.wednesdayStats == null) data.wednesdayStats = new ModeCareerStats();

        for (int i = 0; i < TrackedMoveOrder.Length; i++)
        {
            FindOrCreateMoveStat(data, TrackedMoveOrder[i]);
        }
        data.wednesdayStats.EnsureInitialized(TrackedMoveOrder);
    }
}
