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
public class GameSaveData
{
    public int version = 1;
    public bool hasCompletedGame = false;
    public List<ActionBindingEntry> controlBindings = new List<ActionBindingEntry>();

    public GameSaveData Clone()
    {
        GameSaveData copy = new GameSaveData
        {
            version = version,
            hasCompletedGame = hasCompletedGame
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
        return copy;
    }
}

/// <summary>
/// Persistent JSON game save system stored under Application.persistentDataPath.
/// Currently persists customized controller and keyboard/mouse input bindings,
/// and is structured to hold future save state cleanly.
/// </summary>
public static class SaveSystem
{
    private const string SaveFileName = "gurts_gambit_save.json";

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
                        if (loaded.controlBindings == null)
                        {
                            loaded.controlBindings = new List<ActionBindingEntry>();
                        }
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
        return cachedSave;
    }

    public static void Save(GameSaveData data)
    {
        GameSaveData toStore = data != null ? data.Clone() : new GameSaveData();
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
}
