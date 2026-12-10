using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Voice line categories for Main Gurt.</summary>
public enum GurtLine { Attack, Chase, Jump, LingSpawn, Select, Spit, Win }

/// <summary>
/// Plays every character voice line (Yo, Gurt, Gurtlings) through the SFX mixer group.
/// <para>
/// Lives next to <see cref="AudioSettingsManager"/> on the persistent manager object, so cooldown timers and
/// playing lines survive <c>LevelManager.MoveGurt</c> destroying and respawning Gurt and the Mini Gurts.
/// Drag the clips into this component on <c>Assets/Resources/AudioSettingsManager.prefab</c>.
/// </para>
/// <para>
/// All timers use scaled <see cref="Time.time"/>, so pausing (timeScale 0) freezes them. Every static
/// entry point is null-safe and does nothing if no director exists.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public class VoiceDirector : MonoBehaviour
{
    private enum Speaker { Yo, Gurt, Gurtling }

    // Speaker priorities: a new line cuts lower-priority lines, and is dropped if an equal or higher one is playing.
    private const int YoJumpPriority = 1, YoHurtPriority = 2, YoDeathPriority = 3;
    // Gurt: Win > Attack/Select/Spit > LingSpawn > Chase > Jump (Jump never cuts anything and only plays when Gurt is silent).
    private const int GurtJumpPriority = 1, GurtChasePriority = 2, GurtLingSpawnPriority = 3, GurtMajorPriority = 4,
        GurtWinPriority = 5;
    private const float HeadHeight = 1f;

    public static VoiceDirector Instance { get; private set; }

    [Header("Yo Clips (2D)")]
    [Tooltip("Normal jumps. Also used for double jumps if Yo Double Jump Clips is empty.")]
    public AudioClip[] yoJumpClips;
    [Tooltip("Optional. Played on air/double jumps instead of the normal jump clips.")]
    public AudioClip[] yoDoubleJumpClips;
    public AudioClip[] yoHurtClips;
    public AudioClip[] yoDeathClips;

    [Header("Gurt Clips (3D-ish, never occluded)")]
    public AudioClip[] gurtAttackClips;
    public AudioClip[] gurtChaseClips;
    [Tooltip("Played on OffMeshLink jumps and anti-air lunge launches.")]
    public AudioClip[] gurtJumpClips;
    public AudioClip[] gurtLingSpawnClips;
    [Tooltip("Played when Gurt grabs an upgrade card.")]
    public AudioClip[] gurtSelectClips;
    public AudioClip[] gurtSpitClips;
    [Tooltip("Played (2D) shortly after Yo dies.")]
    public AudioClip[] gurtWinClips;

    [Header("Gurtling Clips")]
    public AudioClip[] gurtlingChaseClips;
    [Tooltip("Played at the start of a Mini Gurt's tumble after it hits Yo.")]
    public AudioClip[] gurtlingDieClips;

    [Header("Yo Settings")]
    [Range(0f, 1f)] public float yoVolume = 1f;
    public Vector2 yoPitchRange = new Vector2(0.98f, 1.03f);
    [Tooltip("Minimum seconds between jump lines.")]
    public float yoJumpMinGap = 0.15f;

    [Header("Gurt Settings")]
    [Range(0f, 1f)] public float gurtVolume = 1f;
    [Range(0f, 1f)] public float gurtWinVolume = 1f;
    public Vector2 gurtPitchRange = new Vector2(0.96f, 1.04f);
    [Tooltip("0 = 2D, 1 = fully 3D. Semi-3D keeps Gurt audible while still hinting at his direction.")]
    [Range(0f, 1f)] public float gurtSpatialBlend = 0.6f;
    public float gurtMinDistance = 8f;
    public float gurtMaxDistance = 60f;
    [Tooltip("Seconds after Yo dies before Gurt gloats.")]
    public float gurtWinDelay = 0.6f;
    [Tooltip("Random seconds between chase barks (shared, so a respawned Gurt does not reset it).")]
    public Vector2 gurtChaseInterval = new Vector2(6f, 12f);
    public float gurtAttackCooldown = 1.5f;
    public float gurtJumpCooldown = 2.5f;
    public float gurtLingSpawnCooldown = 0.5f;
    public float gurtSpitCooldown = 1f;

    [Header("Gurtling Settings")]
    [Range(0f, 1f)] public float gurtlingVolume = 0.8f;
    public Vector2 gurtlingPitchRange = new Vector2(0.9f, 1.15f);
    [Range(0f, 1f)] public float gurtlingSpatialBlend = 1f;
    public float gurtlingMinDistance = 4f;
    public float gurtlingMaxDistance = 40f;
    [Tooltip("Random seconds between chase barks across ALL Gurtlings combined.")]
    public Vector2 gurtlingChaseInterval = new Vector2(2.5f, 5f);
    public float gurtlingDieCooldown = 0.3f;
    [Tooltip("Most Gurtling voices that may play at once.")]
    public int maxGurtlingVoices = 3;

    private class Voice
    {
        public AudioSource source;
        public Transform follow;
        public int priority;
        public bool isPaused;
    }

    private readonly List<Voice> yoVoices = new List<Voice>();
    private readonly List<Voice> gurtVoices = new List<Voice>();
    private readonly List<Voice> gurtlingVoices = new List<Voice>();
    private readonly Dictionary<AudioClip[], int> lastPicked = new Dictionary<AudioClip[], int>();
    private readonly float[] nextGurtLineTime = new float[System.Enum.GetValues(typeof(GurtLine)).Length];

    private float nextYoJumpTime;
    private float nextGurtlingChaseTime;
    private float nextGurtlingDieTime;
    private bool yoDead;
    private bool voicesPaused;
    private Coroutine winRoutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Start()
    {
        // A duplicate manager destroys itself; its director must not become the active one.
        AudioSettingsManager manager = AudioSettingsManager.Instance;
        if (manager == null || manager.gameObject != gameObject)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResetChaseTimers();
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (!HasAnyClip())
            Debug.LogWarning("[VoiceDirector] No clips assigned. Drag them into the VoiceDirector on " +
                             "Assets/Resources/AudioSettingsManager.prefab.", this);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }
    }

    private void Update()
    {
        SyncPauseState(Time.timeScale <= 0f);
        UpdateVoices(yoVoices);
        UpdateVoices(gurtVoices);
        UpdateVoices(gurtlingVoices);
    }

    private void SyncPauseState(bool shouldPause)
    {
        if (voicesPaused == shouldPause) return;
        voicesPaused = shouldPause;

        foreach (List<Voice> list in new[] { yoVoices, gurtVoices, gurtlingVoices })
        {
            for (int i = 0; i < list.Count; i++)
            {
                Voice v = list[i];
                if (v == null || v.source == null) continue;
                if (shouldPause)
                {
                    if (v.source.isPlaying)
                    {
                        v.source.Pause();
                        v.isPaused = true;
                    }
                }
                else if (v.isPaused)
                {
                    v.isPaused = false;
                    v.source.UnPause();
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Yo
    // ------------------------------------------------------------------

    /// <summary>Yo jumped. <paramref name="isAirJump"/> is true for double / air jumps.</summary>
    public static void PlayYoJump(bool isAirJump)
    {
        if (Instance != null) Instance.DoYoJump(isAirJump);
    }

    /// <summary>Yo took damage and survived. Dead Yo never plays hurt lines.</summary>
    public static void PlayYoHurt()
    {
        if (Instance != null) Instance.DoYoHurt();
    }

    /// <summary>Yo died: plays the death line (cutting jump/hurt) and, shortly after, Gurt's win line.</summary>
    public static void PlayYoDeath()
    {
        if (Instance != null) Instance.DoYoDeath();
    }

    /// <summary>Yo was revived or the run restarted: lifts the dead-Yo silence.</summary>
    public static void NotifyYoRevived()
    {
        if (Instance != null) Instance.ClearDeathState();
    }

    private void DoYoJump(bool isAirJump)
    {
        if (yoDead || voicesPaused || Time.timeScale <= 0f || Time.time < nextYoJumpTime) return;

        AudioClip[] clips = isAirJump && HasClips(yoDoubleJumpClips) ? yoDoubleJumpClips : yoJumpClips;
        if (SpeakExclusive(yoVoices, clips, YoJumpPriority, null, transform.position, yoVolume, 0f, 1f, 500f, yoPitchRange))
            nextYoJumpTime = Time.time + yoJumpMinGap;
    }

    private void DoYoHurt()
    {
        if (yoDead) return;
        SpeakExclusive(yoVoices, yoHurtClips, YoHurtPriority, null, transform.position, yoVolume, 0f, 1f, 500f, yoPitchRange);
    }

    private void DoYoDeath()
    {
        if (yoDead) return;
        yoDead = true;

        SpeakExclusive(yoVoices, yoDeathClips, YoDeathPriority, null, transform.position, yoVolume, 0f, 1f, 500f, yoPitchRange);
        if (winRoutine != null) StopCoroutine(winRoutine);
        winRoutine = StartCoroutine(GurtWinRoutine());
    }

    private IEnumerator GurtWinRoutine()
    {
        yield return new WaitForSeconds(gurtWinDelay);
        winRoutine = null;
        if (!yoDead) yield break;

        GoblinAI gurt = FindAnyObjectByType<GoblinAI>();
        Transform follow = gurt != null ? gurt.transform : null;
        SpeakExclusive(gurtVoices, gurtWinClips, GurtWinPriority, follow, transform.position, gurtWinVolume, 0f,
            gurtMinDistance, gurtMaxDistance, gurtPitchRange);
    }

    private void ClearDeathState()
    {
        yoDead = false;
        if (winRoutine != null)
        {
            StopCoroutine(winRoutine);
            winRoutine = null;
        }
    }

    // ------------------------------------------------------------------
    // Gurt
    // ------------------------------------------------------------------

    /// <summary>Contact hit on Yo (call only when the hit actually lands).</summary>
    public static void PlayGurtAttack(Transform gurt) => PlayGurtLine(GurtLine.Attack, gurt);

    /// <summary>OffMeshLink jump or anti-air lunge launch.</summary>
    public static void PlayGurtJump(Transform gurt) => PlayGurtLine(GurtLine.Jump, gurt);

    /// <summary>A Mini Gurt was spawned.</summary>
    public static void PlayGurtLingSpawn(Transform gurt) => PlayGurtLine(GurtLine.LingSpawn, gurt);

    /// <summary>Gurt grabbed an upgrade card. Pass the card-grabbing Gurt object.</summary>
    public static void PlayGurtSelect(Transform gurt) => PlayGurtLine(GurtLine.Select, gurt);

    /// <summary>Gurt fired a spit projectile.</summary>
    public static void PlayGurtSpit(Transform gurt) => PlayGurtLine(GurtLine.Spit, gurt);

    /// <summary>Call every frame while Gurt is chasing; plays a bark whenever the shared random timer has elapsed.</summary>
    public static void TickGurtChase(Transform gurt)
    {
        if (Instance != null) Instance.DoGurtChaseTick(gurt);
    }

    private static void PlayGurtLine(GurtLine line, Transform gurt)
    {
        if (Instance != null) Instance.DoGurtLine(line, gurt);
    }

    private bool DoGurtLine(GurtLine line, Transform gurt)
    {
        // After Yo dies only the win line may speak.
        if (yoDead) return false;
        if (Time.time < nextGurtLineTime[(int)line]) return false;

        AudioClip[] clips = GetGurtClips(line);
        int priority = line == GurtLine.Jump ? GurtJumpPriority
            : line == GurtLine.Chase ? GurtChasePriority
            : line == GurtLine.LingSpawn ? GurtLingSpawnPriority
            : GurtMajorPriority;

        Vector3 pos = gurt != null ? gurt.position : transform.position;
        if (!SpeakExclusive(gurtVoices, clips, priority, gurt, pos, gurtVolume, gurtSpatialBlend,
                gurtMinDistance, gurtMaxDistance, gurtPitchRange))
            return false;

        nextGurtLineTime[(int)line] = Time.time + GetGurtCooldown(line);
        return true;
    }

    private void DoGurtChaseTick(Transform gurt)
    {
        if (Time.time < nextGurtLineTime[(int)GurtLine.Chase]) return;

        bool spoke = DoGurtLine(GurtLine.Chase, gurt);
        // If something else was talking, check again in a second instead of every frame.
        nextGurtLineTime[(int)GurtLine.Chase] = Time.time + (spoke ? RandomRange(gurtChaseInterval) : 1f);
    }

    private AudioClip[] GetGurtClips(GurtLine line)
    {
        switch (line)
        {
            case GurtLine.Attack: return gurtAttackClips;
            case GurtLine.Chase: return gurtChaseClips;
            case GurtLine.Jump: return gurtJumpClips;
            case GurtLine.LingSpawn: return gurtLingSpawnClips;
            case GurtLine.Select: return gurtSelectClips;
            case GurtLine.Spit: return gurtSpitClips;
            case GurtLine.Win: return gurtWinClips;
            default: return null;
        }
    }

    private float GetGurtCooldown(GurtLine line)
    {
        switch (line)
        {
            case GurtLine.Attack: return gurtAttackCooldown;
            case GurtLine.Jump: return gurtJumpCooldown;
            case GurtLine.LingSpawn: return gurtLingSpawnCooldown;
            case GurtLine.Spit: return gurtSpitCooldown;
            default: return 0f;
        }
    }

    // ------------------------------------------------------------------
    // Gurtlings
    // ------------------------------------------------------------------

    /// <summary>Call every frame while a Mini Gurt is chasing; one shared timer limits barks across all of them.</summary>
    public static void TickGurtlingChase(Transform gurtling)
    {
        if (Instance != null) Instance.DoGurtlingChaseTick(gurtling);
    }

    /// <summary>A Mini Gurt started tumbling after hitting Yo.</summary>
    public static void PlayGurtlingDie(Transform gurtling)
    {
        if (Instance != null) Instance.DoGurtlingDie(gurtling);
    }

    private void DoGurtlingChaseTick(Transform gurtling)
    {
        if (yoDead || Time.time < nextGurtlingChaseTime) return;

        bool spoke = SpeakGurtling(gurtlingChaseClips, gurtling);
        nextGurtlingChaseTime = Time.time + (spoke ? RandomRange(gurtlingChaseInterval) : 1f);
    }

    private void DoGurtlingDie(Transform gurtling)
    {
        if (yoDead || Time.time < nextGurtlingDieTime) return;
        if (SpeakGurtling(gurtlingDieClips, gurtling)) nextGurtlingDieTime = Time.time + gurtlingDieCooldown;
    }

    private bool SpeakGurtling(AudioClip[] clips, Transform gurtling)
    {
        PruneVoices(gurtlingVoices);
        if (gurtlingVoices.Count >= Mathf.Max(1, maxGurtlingVoices)) return false;

        AudioClip clip = PickClip(clips);
        if (clip == null) return false;

        Vector3 pos = gurtling != null ? gurtling.position : transform.position;
        gurtlingVoices.Add(CreateVoice(clip, 0, gurtling, pos, gurtlingVolume, gurtlingSpatialBlend,
            gurtlingMinDistance, gurtlingMaxDistance, gurtlingPitchRange));
        return true;
    }

    // ------------------------------------------------------------------
    // Playback internals
    // ------------------------------------------------------------------

    // One voice at a time per speaker: higher priority cuts lower, equal or lower is dropped.
    private bool SpeakExclusive(List<Voice> voices, AudioClip[] clips, int priority, Transform follow, Vector3 pos,
        float volume, float blend, float minDistance, float maxDistance, Vector2 pitchRange)
    {
        if (voicesPaused || Time.timeScale <= 0f) return false;
        PruneVoices(voices);
        for (int i = 0; i < voices.Count; i++)
            if (voices[i].priority >= priority) return false;

        AudioClip clip = PickClip(clips);
        if (clip == null) return false;

        for (int i = voices.Count - 1; i >= 0; i--) DestroyVoice(voices[i]);
        voices.Clear();

        voices.Add(CreateVoice(clip, priority, follow, pos, volume, blend, minDistance, maxDistance, pitchRange));
        return true;
    }

    private Voice CreateVoice(AudioClip clip, int priority, Transform follow, Vector3 pos, float volume, float blend,
        float minDistance, float maxDistance, Vector2 pitchRange)
    {
        GameObject go = new GameObject("Voice_" + clip.name);
        go.transform.SetParent(transform, false);
        go.transform.position = follow != null ? follow.position + Vector3.up * HeadHeight : pos;

        AudioSource src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = RandomRange(pitchRange);
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = blend;
        src.dopplerLevel = 0f;
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = minDistance;
        src.maxDistance = maxDistance;
        src.priority = 64;
        src.outputAudioMixerGroup = AudioSettingsManager.GetGroupOrNull(AudioMixerRoute.Channel.SFX);
        src.Play();

        return new Voice { source = src, follow = follow, priority = priority };
    }

    private void UpdateVoices(List<Voice> voices)
    {
        PruneVoices(voices);
        for (int i = 0; i < voices.Count; i++)
        {
            Voice v = voices[i];
            if (v.follow != null) v.source.transform.position = v.follow.position + Vector3.up * HeadHeight;
        }
    }

    private void PruneVoices(List<Voice> voices)
    {
        for (int i = voices.Count - 1; i >= 0; i--)
        {
            Voice v = voices[i];
            if (v.source != null && (v.source.isPlaying || v.isPaused)) continue;
            DestroyVoice(v);
            voices.RemoveAt(i);
        }
    }

    private static void DestroyVoice(Voice v)
    {
        if (v.source != null) Destroy(v.source.gameObject);
    }

    private AudioClip PickClip(AudioClip[] clips)
    {
        if (!HasClips(clips)) return null;

        int index = Random.Range(0, clips.Length);
        if (clips.Length > 1 && lastPicked.TryGetValue(clips, out int last) && index == last)
            index = (index + 1) % clips.Length;
        lastPicked[clips] = index;
        return clips[index];
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;

        ClearDeathState();
        StopAllVoices();
        ResetChaseTimers();
    }

    private void StopAllVoices()
    {
        foreach (List<Voice> list in new[] { yoVoices, gurtVoices, gurtlingVoices })
        {
            foreach (Voice v in list) DestroyVoice(v);
            list.Clear();
        }
    }

    // A fresh level starts quietly instead of barking on frame one.
    private void ResetChaseTimers()
    {
        nextGurtLineTime[(int)GurtLine.Chase] = Time.time + gurtChaseInterval.x;
        nextGurtlingChaseTime = Time.time + gurtlingChaseInterval.x;
    }

    private static float RandomRange(Vector2 range) => Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));

    private static bool HasClips(AudioClip[] clips) => clips != null && clips.Length > 0;

    private bool HasAnyClip()
    {
        return HasClips(yoJumpClips) || HasClips(yoDoubleJumpClips) || HasClips(yoHurtClips) || HasClips(yoDeathClips)
            || HasClips(gurtAttackClips) || HasClips(gurtChaseClips) || HasClips(gurtJumpClips)
            || HasClips(gurtLingSpawnClips) || HasClips(gurtSelectClips) || HasClips(gurtSpitClips)
            || HasClips(gurtWinClips) || HasClips(gurtlingChaseClips) || HasClips(gurtlingDieClips);
    }
}
