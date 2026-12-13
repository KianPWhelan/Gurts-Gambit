using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

/// <summary>
/// Dependency-free native Discord IPC Rich Presence integration for Windows builds & Unity Editor.
/// Reports live Main Menu, In-Run, Endless Mode, Wednesday Mode, and Sandbox Mode states.
/// Set your Discord Application Client ID on GameManager or in Assets/Resources/DiscordConfig.txt.
/// </summary>
public class DiscordRichPresence : MonoBehaviour
{
    [SerializeField] private string applicationId = string.Empty;
    [Tooltip("Discord Art Asset key (or HTTPS image URL) for Assets/Art/UI/logo.png used in Main Menu & Credits.")]
    [SerializeField] private string largeImageKey = "logo";
    [SerializeField] private string largeImageText = "Gurt's Gambit";
    [SerializeField] private float presenceRefreshInterval = 1.5f;

    private string pendingPayloadJson;
    private readonly object payloadLock = new object();
    private volatile bool running;
    private volatile bool forceSendImmediately;
    private Thread ipcThread;
    private float nextUpdateTime;
    private string lastSentStateSignature;
    private int nonceCounter;
    private bool loggedMissingId;

    public void Configure(string appId)
    {
        if (!string.IsNullOrWhiteSpace(appId))
        {
            applicationId = appId.Trim();
        }
    }

    private void Awake()
    {
        LoadConfigFromResources();
    }

    private void LoadConfigFromResources()
    {
        TextAsset cfg = Resources.Load<TextAsset>("DiscordConfig");
        if (cfg == null || string.IsNullOrWhiteSpace(cfg.text)) return;

        // Line 1: Discord Application Client ID; optional Line 2: Art Asset Key or direct HTTPS URL to logo.png
        string[] lines = cfg.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length >= 1 && string.IsNullOrWhiteSpace(applicationId))
        {
            applicationId = lines[0].Trim();
        }
        if (lines.Length >= 2 && !string.IsNullOrWhiteSpace(lines[1]))
        {
            largeImageKey = lines[1].Trim();
        }
    }

    private void OnEnable()
    {
        StartWorkerIfConfigured();
    }

    private void OnDisable()
    {
        StopWorker();
    }

    private void OnDestroy()
    {
        StopWorker();
    }

    private void OnApplicationQuit()
    {
        StopWorker();
    }

    private void Update()
    {
        if (string.IsNullOrWhiteSpace(applicationId))
        {
            if (!loggedMissingId)
            {
                loggedMissingId = true;
                Debug.Log("[DiscordRichPresence] No Discord Application ID configured yet (set GameManager.discordApplicationId or Assets/Resources/DiscordConfig.txt).");
            }
            return;
        }

        if (!running)
        {
            StartWorkerIfConfigured();
        }

        if (Time.unscaledTime < nextUpdateTime) return;
        nextUpdateTime = Time.unscaledTime + Mathf.Max(0.5f, presenceRefreshInterval);
        PushCurrentGamePresence();
    }

    public void ForceRefreshNow()
    {
        nextUpdateTime = 0f;
        PushCurrentGamePresence(force: true);
    }

    private void PushCurrentGamePresence(bool force = false)
    {
        if (string.IsNullOrWhiteSpace(applicationId)) return;

        string sceneName = SceneManager.GetActiveScene().name;
        GameManager gm = GameManager.instance;
        bool paused = Time.timeScale <= 0f;

        string details;
        string state;
        long? startTimestamp = null;

        if (sceneName == "Main" && gm != null)
        {
            int currentFloor = gm.LevelsFinished + 1;
            string floorTimer = FormatClockShort(gm.FloorElapsedTime);
            string runTimer = FormatClockShort(gm.RunElapsedTime);
            bool wednesday = GameManager.WednesdayMode && !gm.sandboxMode;
            string pausedSuffix = paused ? " (Paused)" : string.Empty;

            if (gm.sandboxMode)
            {
                details = $"Sandbox Mode{pausedSuffix}";
                state = "Practicing with All Abilities";
            }
            else if (gm.endlessMode)
            {
                string modeLabel = wednesday ? "Wednesday Endless" : "Endless Mode";
                details = $"{modeLabel} - Floor {currentFloor}{pausedSuffix}";
                state = gm.IsEndlessIntroCardSelectActive
                    ? $"Selecting Upgrade | Run: {runTimer} | Score: {gm.Score}"
                    : $"Floor: {floorTimer} | Run: {runTimer} | Score: {gm.Score}";
            }
            else
            {
                string modeLabel = wednesday ? "Wednesday Mode" : "In a Run";
                details = $"{modeLabel} - Floor {currentFloor}/{gm.levelsNeededToWin}{pausedSuffix}";
                state = $"Floor Time: {floorTimer} | Run Time: {runTimer}";
            }

            if (!paused && gm.RunTimerRunning && !gm.IsEndlessIntroCardSelectActive && !LoadingScreenManager.IsLoadingActive)
            {
                startTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Mathf.Max(0, Mathf.FloorToInt(gm.RunElapsedTime));
            }
        }
        else if (sceneName == "MainMenu")
        {
            details = "Main Menu";
            GameSaveData save = SaveSystem.Load(forceReload: false);
            if (save != null && save.highestScore > 0)
            {
                state = $"Best: {save.highestScore} pts ({save.mostFloorsCompleted} Floors)";
            }
            else
            {
                state = "Ready to Outrun Gurt";
            }
        }
        else if (sceneName == "Credits")
        {
            bool wednesday = GameManager.WednesdayMode && (gm == null || !gm.sandboxMode);
            details = wednesday ? "Credits (Wednesday Mode)" : "Credits";
            state = gm != null
                ? $"Run Complete! Final Score: {gm.Score} ({FormatClockShort(gm.RunElapsedTime)})"
                : "Game Completed";
        }
        else if (sceneName.IndexOf("Cutscene", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            bool wednesday = GameManager.WednesdayMode;
            details = wednesday ? "Watching Cutscene (Wednesday Mode)" : "Watching Cutscene";
            state = sceneName == "OutroCutscene" ? "Victory!" : "Story Intro";
        }
        else
        {
            details = string.IsNullOrEmpty(sceneName) ? "Playing Gurt's Gambit" : sceneName;
            state = "Gurt's Gambit";
        }

        // Avoid redundant IPC writes if exact snapshot didn't materially change
        string signature = $"{details}|{state}|{(startTimestamp.HasValue ? (startTimestamp.Value / 5).ToString() : "none")}";
        if (!force && signature == lastSentStateSignature) return;
        lastSentStateSignature = signature;

        int pid = 0;
        try { pid = Process.GetCurrentProcess().Id; } catch { }

        string json = BuildSetActivityJson(pid, details, state, startTimestamp);
        lock (payloadLock)
        {
            pendingPayloadJson = json;
            forceSendImmediately = true;
        }
    }

    private string BuildSetActivityJson(int pid, string details, string state, long? startTimestamp)
    {
        nonceCounter++;
        StringBuilder sb = new StringBuilder(512);
        sb.Append("{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":");
        sb.Append(pid);
        sb.Append(",\"activity\":{\"details\":\"");
        AppendEscaped(sb, details);
        sb.Append("\",\"state\":\"");
        AppendEscaped(sb, state);
        sb.Append('"');

        if (startTimestamp.HasValue)
        {
            sb.Append(",\"timestamps\":{\"start\":");
            sb.Append(startTimestamp.Value);
            sb.Append('}');
        }

        if (!string.IsNullOrEmpty(largeImageKey))
        {
            sb.Append(",\"assets\":{\"large_image\":\"");
            AppendEscaped(sb, largeImageKey);
            sb.Append("\",\"large_text\":\"");
            AppendEscaped(sb, largeImageText);
            sb.Append("\"}");
        }

        sb.Append("}},\"nonce\":\"gg_");
        sb.Append(nonceCounter);
        sb.Append("\"}");
        return sb.ToString();
    }

    private static string FormatClockShort(float seconds)
    {
        if (seconds < 0f) seconds = 0f;
        int totalSec = Mathf.FloorToInt(seconds);
        int mins = totalSec / 60;
        int secs = totalSec % 60;
        return $"{mins:00}:{secs:00}";
    }

    private static void AppendEscaped(StringBuilder sb, string value)
    {
        if (string.IsNullOrEmpty(value)) return;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c >= ' ') sb.Append(c);
                    break;
            }
        }
    }

    private void StartWorkerIfConfigured()
    {
        if (running || string.IsNullOrWhiteSpace(applicationId)) return;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        running = true;
        ipcThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "DiscordIPCWorker"
        };
        ipcThread.Start();
#endif
    }

    private void StopWorker()
    {
        running = false;
        if (ipcThread != null)
        {
            try
            {
                if (!ipcThread.Join(250))
                {
                    ipcThread.Interrupt();
                }
            }
            catch { }
            ipcThread = null;
        }
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    private void WorkerLoop()
    {
        while (running)
        {
            NamedPipeClientStream pipe = null;
            try
            {
                pipe = TryConnectDiscordPipe();
                if (pipe == null)
                {
                    SleepInterruptible(10000);
                    continue;
                }

                // Handshake (Opcode 0)
                string handshake = $"{{\"v\":1,\"client_id\":\"{applicationId}\"}}";
                WriteFrame(pipe, 0, handshake);
                ReadFrame(pipe); // Consume handshake ack

                while (running && pipe.IsConnected)
                {
                    string jsonToSend = null;
                    lock (payloadLock)
                    {
                        if (forceSendImmediately && !string.IsNullOrEmpty(pendingPayloadJson))
                        {
                            jsonToSend = pendingPayloadJson;
                            forceSendImmediately = false;
                        }
                    }

                    if (jsonToSend != null)
                    {
                        WriteFrame(pipe, 1, jsonToSend);
                        ReadFrame(pipe);
                    }

                    SleepInterruptible(250);
                }
            }
            catch (ThreadInterruptedException)
            {
                break;
            }
            catch
            {
                // Discord not running or restarted; retry silently
                SleepInterruptible(8000);
            }
            finally
            {
                if (pipe != null)
                {
                    try { pipe.Dispose(); } catch { }
                }
            }
        }
    }

    private static NamedPipeClientStream TryConnectDiscordPipe()
    {
        for (int i = 0; i < 10; i++)
        {
            NamedPipeClientStream candidate = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.None);
            try
            {
                candidate.Connect(150);
                if (candidate.IsConnected) return candidate;
            }
            catch
            {
                candidate.Dispose();
            }
        }
        return null;
    }

    private static void WriteFrame(Stream stream, int opcode, string json)
    {
        byte[] payload = Encoding.UTF8.GetBytes(json);
        byte[] header = new byte[8];
        WriteInt32LE(header, 0, opcode);
        WriteInt32LE(header, 4, payload.Length);
        stream.Write(header, 0, 8);
        stream.Write(payload, 0, payload.Length);
        stream.Flush();
    }

    private static void ReadFrame(Stream stream)
    {
        byte[] header = new byte[8];
        int read = ReadExact(stream, header, 8);
        if (read < 8) throw new EndOfStreamException();
        int len = ReadInt32LE(header, 4);
        if (len <= 0 || len > 65536) return;
        byte[] body = new byte[len];
        ReadExact(stream, body, len);
    }

    private static int ReadExact(Stream stream, byte[] buffer, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = stream.Read(buffer, total, count - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static void WriteInt32LE(byte[] dst, int offset, int val)
    {
        dst[offset] = (byte)(val & 0xFF);
        dst[offset + 1] = (byte)((val >> 8) & 0xFF);
        dst[offset + 2] = (byte)((val >> 16) & 0xFF);
        dst[offset + 3] = (byte)((val >> 24) & 0xFF);
    }

    private static int ReadInt32LE(byte[] src, int offset)
    {
        return src[offset] | (src[offset + 1] << 8) | (src[offset + 2] << 16) | (src[offset + 3] << 24);
    }

    private void SleepInterruptible(int totalMs)
    {
        int elapsed = 0;
        while (running && elapsed < totalMs)
        {
            Thread.Sleep(250);
            elapsed += 250;
        }
    }
#endif
}
