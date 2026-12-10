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
public class GameSaveData
{
    public int version = 2;
    public bool hasCompletedGame = false;
    public List<ActionBindingEntry> controlBindings = new List<ActionBindingEntry>();

    // Career & High-Score Statistics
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

    public GameSaveData Clone()
    {
        GameSaveData copy = new GameSaveData
        {
            version = version,
            hasCompletedGame = hasCompletedGame,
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
        "Sprint",
        "Dash",
        "Dive",
        "Crouch",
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

    public static void MarkGameCompleted()
    {
        GameSaveData data = Load();
        if (data.hasCompletedGame) return;
        data.hasCompletedGame = true;
        Save(data);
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
        if (runSummary == null) return;

        GameSaveData data = Load();
        EnsureCollectionsInitialized(data);

        data.totalRunsPlayed++;
        if (runSummary.wonRun)
        {
            data.totalWins++;
            data.hasCompletedGame = true;
        }
        else if (!runSummary.quitEarly)
        {
            data.totalDeaths++;
        }

        // Accumulate session move counts into career moveStats
        if (sessionSelected != null)
        {
            foreach (KeyValuePair<string, int> kv in sessionSelected)
            {
                if (kv.Value <= 0) continue;
                MoveStatEntry entry = FindOrCreateMoveStat(data, kv.Key);
                entry.timesSelected += kv.Value;
            }
        }

        if (sessionUsed != null)
        {
            foreach (KeyValuePair<string, int> kv in sessionUsed)
            {
                if (kv.Value <= 0) continue;
                MoveStatEntry entry = FindOrCreateMoveStat(data, kv.Key);
                entry.timesUsed += kv.Value;
            }
        }

        // Compute session favorite move for the snapshot
        runSummary.favoriteMove = ComputeFavoriteMoveFromSession(sessionSelected, sessionUsed);
        runSummary.hasData = true;
        data.lastRun = runSummary.Clone();

        // Update Career High Records
        if (runSummary.score > data.highestScore) data.highestScore = runSummary.score;
        if (runSummary.floorsCompleted > data.mostFloorsCompleted) data.mostFloorsCompleted = runSummary.floorsCompleted;
        if (runSummary.collectiblesFound > data.mostCollectiblesInRun) data.mostCollectiblesInRun = runSummary.collectiblesFound;
        if (runSummary.wonRun && runSummary.runTimeSeconds > 0.01f &&
            (data.fastestWinTimeSeconds <= 0.01f || runSummary.runTimeSeconds < data.fastestWinTimeSeconds))
        {
            data.fastestWinTimeSeconds = runSummary.runTimeSeconds;
        }

        if (IsBetterRun(runSummary, data.bestRun))
        {
            data.bestRun = runSummary.Clone();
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
            if (e == null) continue;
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
    /// automatically beat specialty and card-selected abilities.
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
            case "DoubleJump":
                return timesSelected * 15 + timesUsed * 3;
            case "Dive":
                return timesSelected * 15 + timesUsed * 4;
            case "Dash":
                return timesSelected * 16 + timesUsed * 5;
            case "WallRun":
                return timesSelected * 16 + timesUsed * 5;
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
            case "Sprint": return "Sprint";
            case "Dash": return "Dash";
            case "Dive": return "Dive";
            case "Crouch": return "Crouch/Slide";
            case "WallRun": return "Wall Run";
            default: return string.IsNullOrEmpty(moveId) ? "None Yet" : moveId;
        }
    }

    public static void ResetStatsOnly()
    {
        GameSaveData data = Load();
        data.totalRunsPlayed = 0;
        data.totalWins = 0;
        data.totalDeaths = 0;
        data.highestScore = 0;
        data.mostFloorsCompleted = 0;
        data.fastestWinTimeSeconds = 0f;
        data.mostCollectiblesInRun = 0;
        data.lastRun = new RunStatsSnapshot();
        data.bestRun = new RunStatsSnapshot();
        data.moveStats.Clear();
        EnsureCollectionsInitialized(data);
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

        for (int i = 0; i < TrackedMoveOrder.Length; i++)
        {
            FindOrCreateMoveStat(data, TrackedMoveOrder[i]);
        }
    }
}
