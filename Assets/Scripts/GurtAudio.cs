using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Audio;

// 3D wet-footstep audio for Main Gurt with wall occlusion (low-pass + volume duck when line of sight to the listener is blocked).
[DisallowMultipleComponent]
public class GurtAudio : MonoBehaviour
{
    [Header("Footsteps")]
    public AudioClip[] wetFootstepClips;
    [Range(0f, 1f)] public float footstepVolume = 0.8f;
    [Tooltip("Agent speed (m/s) above which footsteps play.")]
    public float minMoveSpeed = 0.5f;
    [Tooltip("Distance travelled between steps. Cadence scales with speed automatically (faster Gurt = faster steps).")]
    public float strideLength = 1.6f;
    [Tooltip("Shortest allowed time between steps.")]
    public float minStepInterval = 0.12f;
    public Vector2 pitchRange = new Vector2(0.9f, 1.12f);
    public Vector2 volumeVariation = new Vector2(0.85f, 1f);

    [Header("3D Settings")]
    public float minDistance = 3f;
    public float maxDistance = 35f;

    [Header("Mixer Routing")]
    [Tooltip("Optional. Leave empty to use AudioSettingsManager's SFX group automatically.")]
    public AudioMixerGroup outputGroupOverride;

    [Header("Wall Occlusion")]
    [Tooltip("Layers that block sound. Layers in Excluded Layer Names are always removed from this mask.")]
    public LayerMask occlusionLayers = ~0;
    public string[] excludedLayerNames = { "Player", "Enemy", "Ignore Raycast" };
    public float occlusionCheckInterval = 0.1f;
    public Vector3 emitterOffset = new Vector3(0f, 1.2f, 0f);
    public float occludedCutoff = 900f;
    public float openCutoff = 22000f;
    [Range(0f, 1f)] public float occludedVolumeMultiplier = 0.55f;
    [Tooltip("Higher = faster smoothing between occluded and clear.")]
    public float occlusionLerpSpeed = 8f;

    private GoblinAI goblin;
    private NavMeshAgent agent;
    private AudioSource source;
    private AudioLowPassFilter lowPass;
    private AudioListener listener;
    private int effectiveMask;
    private float strideAccumulator;
    private float lastStepTime = -10f;
    private float nextOcclusionCheck;
    private bool occluded;
    private float currentCutoff;
    private float currentVolume = 1f;
    private int lastClipIndex = -1;
    private readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    void Awake()
    {
        goblin = GetComponent<GoblinAI>();
        agent = GetComponent<NavMeshAgent>();

        // Dedicated child so the low-pass filter only affects footsteps.
        GameObject audioObj = new GameObject("GurtFootstepAudio");
        audioObj.transform.SetParent(transform, false);
        audioObj.transform.localPosition = Vector3.zero;

        source = audioObj.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;

        if (outputGroupOverride != null)
        {
            source.outputAudioMixerGroup = outputGroupOverride;
        }
        else
        {
            // Routes to the SFX group now, or as soon as AudioSettingsManager exists.
            AudioMixerRoute route = audioObj.AddComponent<AudioMixerRoute>();
            route.channel = AudioMixerRoute.Channel.SFX;
        }

        lowPass = audioObj.AddComponent<AudioLowPassFilter>();
        lowPass.cutoffFrequency = openCutoff;

        currentCutoff = openCutoff;
        effectiveMask = occlusionLayers.value & ~LayerMask.GetMask(excludedLayerNames);
    }

    void Update()
    {
        if (Time.timeScale == 0f) return;

        // Live-tunable 3D range.
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;

        UpdateOcclusion();
        UpdateFootsteps();
    }

    private bool IsRunningOnGround()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;
        if (agent.isOnOffMeshLink) return false;
        if (goblin != null && goblin.IsTraversingJump) return false;
        return agent.velocity.magnitude > minMoveSpeed;
    }

    private void UpdateFootsteps()
    {
        if (wetFootstepClips == null || wetFootstepClips.Length == 0) return;

        if (!IsRunningOnGround())
        {
            // Next step lands half a stride after starting to run again.
            strideAccumulator = strideLength * 0.5f;
            return;
        }

        strideAccumulator += agent.velocity.magnitude * Time.deltaTime;
        if (strideAccumulator < strideLength) return;
        if (Time.time - lastStepTime < minStepInterval) return;

        strideAccumulator = 0f;
        lastStepTime = Time.time;
        PlayStep();
    }

    private void PlayStep()
    {
        int index = Random.Range(0, wetFootstepClips.Length);
        // Avoid the same clip twice in a row when there are several.
        if (wetFootstepClips.Length > 1 && index == lastClipIndex) index = (index + 1) % wetFootstepClips.Length;
        lastClipIndex = index;

        AudioClip clip = wetFootstepClips[index];
        if (clip == null) return;

        source.pitch = Random.Range(pitchRange.x, pitchRange.y);
        source.PlayOneShot(clip, footstepVolume * Random.Range(volumeVariation.x, volumeVariation.y));
    }

    private void UpdateOcclusion()
    {
        if (listener == null || !listener.isActiveAndEnabled)
            listener = FindAnyObjectByType<AudioListener>();

        if (listener != null && Time.time >= nextOcclusionCheck)
        {
            nextOcclusionCheck = Time.time + occlusionCheckInterval;
            occluded = IsOccluded(listener.transform.position);
        }

        float t = 1f - Mathf.Exp(-occlusionLerpSpeed * Time.deltaTime);
        currentCutoff = Mathf.Lerp(currentCutoff, occluded ? occludedCutoff : openCutoff, t);
        currentVolume = Mathf.Lerp(currentVolume, occluded ? occludedVolumeMultiplier : 1f, t);

        lowPass.cutoffFrequency = currentCutoff;
        source.volume = currentVolume;
    }

    private bool IsOccluded(Vector3 listenerPos)
    {
        Vector3 from = transform.position + emitterOffset;
        if (!Physics.Linecast(from, listenerPos, out RaycastHit hit, effectiveMask, QueryTriggerInteraction.Ignore)) return false;
        if (!IsIgnorableHit(hit.collider)) return true;

        // First hit was Gurt or the listener's own body (e.g. Yo on a non-excluded layer); look for real obstacles behind it.
        Vector3 dir = listenerPos - from;
        float dist = dir.magnitude;
        if (dist < 0.001f) return false;
        int count = Physics.RaycastNonAlloc(from, dir / dist, hitBuffer, dist, effectiveMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!IsIgnorableHit(hitBuffer[i].collider)) return true;
        }
        return false;
    }

    private bool IsIgnorableHit(Collider col)
    {
        Transform root = col.transform.root;
        if (root == transform.root) return true;
        return listener != null && root == listener.transform.root;
    }
}
