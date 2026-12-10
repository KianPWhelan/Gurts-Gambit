using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

// All Mini Gurt tuning lives here. The spawning GoblinAI owns ONE instance and hands the same reference to every
// clone, so editing it in the Inspector (or from code, e.g. a future horde system) changes every live Mini Gurt.
[System.Serializable]
public class MiniGurtSettings
{
    [Header("Body")]
    [Tooltip("Multiplier on the prefab's own scale (and NavMeshAgent size / base offset).")]
    public float scaleMultiplier = 0.5f;

    [Header("Movement (relative to main Gurt)")]
    [Tooltip("Multiplier on main Gurt's current moveSpeed, upgrades included (1.5 = 50% faster). Live.")]
    public float speedMultiplier = 1.5f;
    [Tooltip("Fraction of Gurt's BONUS speed (upgrades, stacked bonuses, Wednesday Mode) that Gurtlings inherit. " +
             "0 = never faster than at base, 1 = full bonus. Base speeds are unaffected.")]
    [Range(0f, 1f)] public float gurtSpeedBonusInheritance = 0.4f;
    public float acceleration = 20f;
    public float angularSpeed = 540f;
    public float repathInterval = 0.4f;

    [Header("Leaping (relative to main Gurt)")]
    [Tooltip("Multiplier on main Gurt's upgraded jump distance (0.75 = 25% shorter). Live.")]
    public float leapDistanceMultiplier = 0.75f;
    public float jumpArcHeight = 1.5f;

    [Header("Desperation (emergency leap)")]
    [Tooltip("Multiplier on main Gurt's upgraded EMERGENCY jump distance, used while a Mini Gurt is desperate.")]
    public float emergencyLeapMultiplier = 0.75f;
    [Tooltip("Seconds a Mini Gurt must be stuck at a ledge (or barely moving on an incomplete route) before going desperate.")]
    public float stuckBeforeDesperationTime = 2f;

    [Header("Organic Horde Movement")]
    [Tooltip("Fraction of moveSpeed the sine wave adds/removes (0.3 = surges between 70% and 130%).")]
    [Range(0f, 0.9f)] public float speedWaveAmplitude = 0.3f;
    [Tooltip("Each clone gets a random frequency between these two values (cycles per second).")]
    public float speedWaveMinFrequency = 0.25f;
    public float speedWaveMaxFrequency = 0.6f;
    [Tooltip("Each clone gets a random NavMeshAgent avoidance priority in this range so the horde spreads out.")]
    [Range(0, 99)] public int minAvoidancePriority = 30;
    [Range(0, 99)] public int maxAvoidancePriority = 70;
    [Tooltip("Each clone aims at its own point this far around the player while still far away. 0 disables it.")]
    public float spreadRadius = 1.5f;

    [Header("Player Impact (bouncy ball)")]
    public float hitDistance = 1.3f;
    [Tooltip("Horizontal launch speed away from the player (applied as a mass-independent velocity change).")]
    public float bounceForce = 18f;
    public float bounceUpForce = 12f;
    [Tooltip("Random tumble spin (radians/second) added on impact.")]
    public float spinTorque = 12f;
    [Tooltip("Seconds spent in physics mode before returning to the NavMesh.")]
    public float recoveryTime = 3f;
    [Range(0f, 1f)] public float bounciness = 0.9f;
    [Tooltip("Optional. If empty, a bouncy PhysicsMaterial is created at runtime using 'bounciness'.")]
    public PhysicsMaterial bouncyMaterial;
}

// A harmless horde chaser: never ends the game, never spits, never spawns clones (it has no spawner code and the
// spawner refuses prefabs that contain a GoblinAI). On reaching the player it slows them and is launched away as a
// rubber ball, then recovers onto the NavMesh and resumes chasing.
[RequireComponent(typeof(NavMeshAgent), typeof(Rigidbody))]
public class MiniGurtAI : MonoBehaviour
{
    private enum State { Chasing, Tumbling }

    private const float TwoPi = Mathf.PI * 2f;
    private const float HitHeightTolerance = 2f;
    private const float OverheadOffsetThreshold = 0.25f;
    private const float JumpSpeedMultiplier = 1.15f;
    private const float OutOfBoundsDepth = 60f;
    private const float OffMeshRetryInterval = 1f;

    // Same ledge / stuck thresholds as main Gurt's Desperation.
    private const float LedgeArriveTolerance = 2.0f;
    private const float StuckSpeedThreshold = 1.5f;
    private const float DesperationStepTimeout = 8f;
    private const float DesperationMaxDuration = 30f;

    // Used until a main Gurt is known (e.g. a Mini Gurt placed in a scene by hand); matches GoblinAI's defaults.
    private const float DefaultOwnerSpeed = 10f;
    private const float DefaultOwnerJump = 10f;
    private const float DefaultOwnerEmergencyJump = 25f;

    private static PhysicsMaterial fallbackMaterial;

    private MiniGurtSettings settings = new MiniGurtSettings();
    private GoblinAI owner;
    private float ownerSpeed = DefaultOwnerSpeed;
    private float ownerJump = DefaultOwnerJump;
    private float ownerEmergencyJump = DefaultOwnerEmergencyJump;

    private NavMeshAgent agent;
    private Rigidbody rb;
    private Collider[] colliders;
    private PhysicsMaterial[] originalMaterials;
    private NavMeshPath path;

    private Transform playerTransform;
    private PlayerMovement playerMovement;

    private State state = State.Chasing;
    private bool isJumping;
    private float nextRepathTime;
    private float nextNavRetryTime;
    private Vector3 lastNavPosition;

    // Route / desperation state
    private bool needsFreshPlan = true;
    private bool onPartialPath;
    private Vector3 partialPathEnd;
    private float stuckTimer;
    private bool desperate;
    private Coroutine desperationRoutine;
    private float reportedLeap = -1f;
    private int linkVersion = -1;

    private Vector3 baseScale;
    private float baseRadius;
    private float baseHeight;
    private float baseOffset;
    private float appliedScale = -1f;

    // Per-clone random rolls (0..1) so runtime changes to the settings ranges still apply to existing clones.
    private float frequencyRoll;
    private float priorityRoll;
    private float spreadRoll;
    private float spreadAngle;
    private float wavePhase;

    private bool isLunging;
    private float nextLungeCheckTime;
    private float nextLungeTime;
    private Coroutine lungeRoutine;

    [Header("Anti-Air Lunge")]
    public bool enableLunge = true;
    [Tooltip("Seconds between lunge checks (interval-based, not per-frame).")]
    public float lungeCheckInterval = 0.35f;
    public float minLungeDistance = 1.5f;
    public float maxLungeDistance = 5.5f;
    public float lungeCooldown = 4.5f;
    [Range(0f, 1f)] public float lungeChance = 0.25f;
    [Range(0f, 1f)] public float airborneLungeChance = 0.40f;
    [Tooltip("Yo counts as airborne/above when Yo's Y minus this Mini Gurt's Y exceeds this.")]
    public float airborneHeightThreshold = 0.75f;
    public float lungeWindup = 0.1f;
    public float lungeDuration = 0.52f;
    [Tooltip("0 = plain arc. Higher values slow the motion near the apex so the leap floats longer at the top.")]
    [Range(0f, 0.95f)] public float apexHang = 0.6f;
    public float minLungeHeight = 1.2f;
    public float maxLungeHeight = 3.2f;
    [Tooltip("How far ahead of Yo's horizontal velocity to aim the landing (seconds).")]
    public float lungeLeadTime = 0.1f;
    [Tooltip("Height above the Mini Gurt's feet used for the wall-clearance linecasts.")]
    public float lungeClearanceHeight = 0.4f;
    [Tooltip("Pause after landing before chasing resumes.")]
    public float lungeRecoveryTime = 0.15f;
    [Tooltip("Floor for the speed-scaled recovery so big speed upgrades never reach 0.")]
    public float minLungeRecoveryTime = 0.03f;
    [Tooltip("Recovery = base / SpeedMultiplier^power. 1 = inversely proportional, 0 = no speed scaling.")]
    public float lungeRecoverySpeedScalePower = 1f;
    [Tooltip("Short retry delay when a lunge is aborted (no valid landing / blocked) instead of the full cooldown.")]
    public float lungeAbortRetryDelay = 0.5f;

    public MiniGurtSettings Settings => settings;
    public bool IsTumbling => state == State.Tumbling;
    public bool IsDesperate => desperate;

    // Derived live from main Gurt's stats, so upgrades and multiplier edits take effect immediately.
    public float DerivedSpeed => ownerSpeed * settings.speedMultiplier;
    // Main Gurt's speed ratio when known; otherwise this Mini Gurt's own current speed over its default base speed.
    public float SpeedMultiplier => owner != null
        ? owner.SpeedMultiplier
        : AntiAirLunge.SpeedMultiplier(DerivedSpeed, DefaultOwnerSpeed * settings.speedMultiplier);
    public float BaseLeapLimit => ownerJump * settings.leapDistanceMultiplier;
    public float EmergencyLeapLimit => Mathf.Max(BaseLeapLimit, ownerEmergencyJump * settings.emergencyLeapMultiplier);
    public float LeapLimit => desperate ? EmergencyLeapLimit : BaseLeapLimit;

    public Animator animator;
    public readonly int idleHash =  Animator.StringToHash("Idle");
    public readonly int ChaseHash =  Animator.StringToHash("Chase");
    public readonly int jumpHash =  Animator.StringToHash("Jump");
    public readonly int FallHash =  Animator.StringToHash("Fall");

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        // Mini Gurts live on the MiniGurt NavMesh (they fit under low walls); keep the agent on that type.
        if (NavAgentTypes.HasMiniGurtType && agent.agentTypeID != NavAgentTypes.MiniGurt) agent.agentTypeID = NavAgentTypes.MiniGurt;
        rb = GetComponent<Rigidbody>();
        path = new NavMeshPath();

        colliders = GetComponentsInChildren<Collider>();
        if (colliders.Length == 0) colliders = new Collider[] { gameObject.AddComponent<BoxCollider>() };
        originalMaterials = new PhysicsMaterial[colliders.Length];
        for (int i = 0; i < colliders.Length; i++) originalMaterials[i] = colliders[i].sharedMaterial;

        baseScale = transform.localScale;
        baseRadius = agent.radius;
        baseHeight = agent.height;
        baseOffset = agent.baseOffset;

        agent.autoTraverseOffMeshLink = false;
        rb.isKinematic = true;
        rb.useGravity = false;

        frequencyRoll = Random.value;
        priorityRoll = Random.value;
        spreadRoll = Random.Range(0.4f, 1f);
        spreadAngle = Random.value * 360f;
        wavePhase = Random.value * TwoPi;
        lastNavPosition = transform.position;
    }

    // Called by the spawner right after Instantiate. 'sharedSettings' is held by reference, not copied.
    public void Init(MiniGurtSettings sharedSettings, Transform player, GoblinAI ownerGurt = null)
    {
        if (sharedSettings != null) settings = sharedSettings;
        owner = ownerGurt;
        RefreshOwnerStats();
        SetPlayer(player);
        lastNavPosition = transform.position;
        ApplyTuning();
        SyncLeapRequirement();
    }

    private void Start()
    {
        animator = GetComponent<Animator>();
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
        if (playerTransform == null) TryAcquirePlayer();
        ApplyTuning();
        SyncLeapRequirement();
    }

    private void OnDestroy()
    {
        NavLinkCoordinator.Release(this);
    }

    private void RefreshOwnerStats()
    {
        if (owner == null) return;
        float baseSpeed = owner.BaseMoveSpeed;
        float bonus = owner.moveSpeed - baseSpeed;
        ownerSpeed = baseSpeed + bonus * settings.gurtSpeedBonusInheritance;
        ownerJump = owner.UpgradedJumpDistance;
        ownerEmergencyJump = owner.UpgradedEmergencyJumpDistance;
    }

    // Reports this unit's current jump limit so the shared links stay open for the largest one any unit needs.
    private void SyncLeapRequirement()
    {
        float limit = LeapLimit;
        if (Mathf.Approximately(limit, reportedLeap)) return;
        reportedLeap = limit;
        NavLinkCoordinator.SetRequirement(this, NavAgentTypes.MiniGurt, limit);
    }

    // The links changed (possibly because another unit's request changed): re-plan and drop a stale corridor.
    private void SyncLinkVersion()
    {
        int currentVersion = NavLinkCoordinator.GetVersion(NavAgentTypes.MiniGurt);
        if (linkVersion == currentVersion) return;
        linkVersion = currentVersion;
        needsFreshPlan = true;
        if (agent.isOnNavMesh && !isJumping && !agent.isOnOffMeshLink) agent.ResetPath();
    }

    private void SetPlayer(Transform player)
    {
        if (player == null) return;
        playerTransform = player;
        playerMovement = player.GetComponentInParent<PlayerMovement>();

        // The bounce must never shove the player around, so physics contact with them is disabled entirely.
        // Hits are detected by distance instead.
        foreach (Collider playerCollider in player.GetComponentsInChildren<Collider>())
        {
            foreach (Collider own in colliders) Physics.IgnoreCollision(own, playerCollider, true);
        }
    }

    private void TryAcquirePlayer()
    {
        PlayerMovement found = FindAnyObjectByType<PlayerMovement>();
        if (found != null) SetPlayer(found.transform);
    }

    private void Update()
    {
        GameManager gm = GameManager.instance;
        if (gm != null && gm.IsEndlessIntroCardSelectActive)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
                agent.velocity = Vector3.zero;
            }
            if (animator != null)
            {
                animator.SetBool(idleHash, true);
                animator.SetBool(ChaseHash, false);
            }
            return;
        }

        RefreshOwnerStats();
        SyncLeapRequirement();
        SyncLinkVersion();

        if (state == State.Chasing)
        {
            animator.SetBool(ChaseHash, true);
        }
        else
        {
            animator.SetBool(ChaseHash, false);
            return;
        }
        
        if (playerTransform == null)
        {
            TryAcquirePlayer();
            return;
        }

        if (isLunging)
        {
            // Contact is checked here (not in the coroutine) so it also works during the wind-up.
            if (IsTouchingPlayer())
            {
                CancelLunge();
                StartCoroutine(TumbleRoutine());
            }
            return;
        }

        if (!agent.isOnNavMesh)
        {
            // Placed (or left) off the mesh: keep trying to get back onto it instead of idling forever.
            if (!isJumping && Time.time >= nextNavRetryTime)
            {
                nextNavRetryTime = Time.time + OffMeshRetryInterval;
                if (agent.enabled && TryFindRecoveryPosition(out Vector3 pos)) agent.Warp(pos);
            }
            return;
        }

        ApplyTuning();
        UpdateSpeedWave();
        if (isJumping) return;
        animator.SetBool(jumpHash, false);
        animator.SetBool(FallHash, false);
        
        lastNavPosition = agent.nextPosition;

        if (IsTouchingPlayer())
        {
            StartCoroutine(TumbleRoutine());
            return;
        }
        bool isMoving = agent.velocity.magnitude > 0.1f;
        if (isMoving) VoiceDirector.TickGurtlingChase(transform);
        if (!isMoving)
        {
            animator.SetBool(idleHash, true);
            animator.SetBool(ChaseHash,false);
        }
        else
        {
            animator.SetBool(idleHash, false);
            animator.SetBool(ChaseHash,true);
        }

        if (agent.isOnOffMeshLink)
        {
            StartCoroutine(JumpRoutine(agent.currentOffMeshLinkData.endPos));
            return;
        }

        if (needsFreshPlan || Time.time >= nextRepathTime)
        {
            nextRepathTime = Time.time + Mathf.Max(0.1f, settings.repathInterval) * Random.Range(0.8f, 1.2f);
            Repath();
        }

        CheckForDesperation();
        UpdateLunge();
    }

    private bool PlayerIsAlive()
    {
        if (playerTransform == null) return false;
        return playerMovement == null || !playerMovement.IsDead;
    }

    private NavMeshQueryFilter LungeFilter => NavAgentTypes.MiniGurtFilter(agent.areaMask);

    private void UpdateLunge()
    {
        if (!enableLunge || isLunging || isJumping || state != State.Chasing || desperationRoutine != null) return;
        if (Time.time < nextLungeCheckTime) return;
        nextLungeCheckTime = Time.time + lungeCheckInterval;

        if (Time.time < nextLungeTime) return;
        if (!agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink || !PlayerIsAlive()) return;

        Vector3 toPlayer = playerTransform.position - transform.position;
        float flatDistance = new Vector3(toPlayer.x, 0f, toPlayer.z).magnitude;
        if (flatDistance < minLungeDistance || flatDistance > maxLungeDistance) return;

        float chance = toPlayer.y > airborneHeightThreshold ? airborneLungeChance : lungeChance;
        if (Random.value > chance) return;

        if (!TryPlanLunge(out _, out _))
        {
            nextLungeTime = Time.time + lungeAbortRetryDelay;
            return;
        }

        lungeRoutine = StartCoroutine(LungeRoutine());
    }

    private bool TryPlanLunge(out Vector3 landing, out float peak)
    {
        landing = transform.position;
        peak = minLungeHeight;
        if (!PlayerIsAlive() || !agent.isOnNavMesh) return false;

        Vector3 velocity = Vector3.zero;
        Rigidbody playerBody = playerTransform.GetComponentInParent<Rigidbody>();
        if (playerBody != null) velocity = playerBody.linearVelocity;

        return AntiAirLunge.TryPlan(transform.position, Vector3.up * lungeClearanceHeight, playerTransform.position, velocity,
            lungeLeadTime, LungeFilter, Mathf.Min(minLungeHeight, maxLungeHeight), maxLungeHeight, transform.root, playerTransform.root,
            out landing, out peak);
    }

    private IEnumerator LungeRoutine()
    {
        isLunging = true;
        Vector3 startPos = transform.position;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;

        float windup = 0f;
        while (windup < lungeWindup)
        {
            if (!PlayerIsAlive() || !agent.isOnNavMesh)
            {
                AbortLunge();
                yield break;
            }
            Vector3 face = playerTransform.position - transform.position;
            face.y = 0f;
            if (face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), Time.deltaTime * 20f);
            windup += Time.deltaTime;
            yield return null;
        }

        // Yo kept moving during the wind-up, so plan the landing again at launch.
        if (!TryPlanLunge(out Vector3 landing, out float peak))
        {
            AbortLunge();
            yield break;
        }

        animator.SetBool(jumpHash, true);
        animator.SetBool(FallHash, true);
        agent.isStopped = false;
        agent.enabled = false;

        float duration = Mathf.Max(0.1f, lungeDuration);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            transform.position = AntiAirLunge.Evaluate(startPos, landing, peak, t, apexHang);

            Vector3 flatDir = new Vector3(landing.x - startPos.x, 0f, landing.z - startPos.z);
            if (flatDir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flatDir), Time.deltaTime * 12f);
            yield return null;
        }

        transform.position = landing;
        agent.enabled = true;
        Vector3 warpTarget = startPos;
        if (NavMesh.SamplePosition(landing, out NavMeshHit hit, 2.0f, LungeFilter)) warpTarget = hit.position;
        agent.Warp(warpTarget);
        lastNavPosition = warpTarget;

        animator.SetBool(jumpHash, false);
        animator.SetBool(FallHash, false);
        nextLungeTime = Time.time + lungeCooldown;

        yield return new WaitForSeconds(AntiAirLunge.ScaledRecovery(lungeRecoveryTime, SpeedMultiplier, lungeRecoverySpeedScalePower, minLungeRecoveryTime));

        isLunging = false;
        lungeRoutine = null;
        needsFreshPlan = true;
        nextRepathTime = 0f;
    }

    // Before launch only: resume chasing and retry soon instead of burning the full cooldown.
    private void AbortLunge()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
        nextLungeTime = Time.time + lungeAbortRetryDelay;
        isLunging = false;
        lungeRoutine = null;
    }

    // Stops a lunge in progress (hit the player, disabled). The caller decides where the Mini Gurt ends up next.
    private void CancelLunge()
    {
        if (lungeRoutine != null)
        {
            StopCoroutine(lungeRoutine);
            lungeRoutine = null;
        }
        isLunging = false;
        nextLungeTime = Time.time + lungeCooldown;
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
        if (animator != null)
        {
            animator.SetBool(jumpHash, false);
            animator.SetBool(FallHash, false);
        }
    }

    private void OnDisable()
    {
        if (isLunging) CancelLunge();
    }

    // Cheap per-frame sync so Inspector / code edits to the shared settings take effect immediately.
    private void ApplyTuning()
    {
        agent.acceleration = settings.acceleration;
        agent.angularSpeed = settings.angularSpeed;
        agent.avoidancePriority = Mathf.Clamp(
            Mathf.RoundToInt(Mathf.Lerp(settings.minAvoidancePriority, settings.maxAvoidancePriority, priorityRoll)), 0, 99);

        if (!Mathf.Approximately(appliedScale, settings.scaleMultiplier)) ApplyScale();
    }

    private void ApplyScale()
    {
        appliedScale = settings.scaleMultiplier;
        float s = Mathf.Max(0.05f, appliedScale);
        transform.localScale = baseScale * s;
        agent.radius = Mathf.Max(0.05f, baseRadius * s);
        agent.height = Mathf.Max(0.1f, baseHeight * s);
        agent.baseOffset = baseOffset * s;
    }

    // Smooth sine-wave surge/ease with a per-clone phase and frequency (no per-frame randomness).
    private void UpdateSpeedWave()
    {
        float frequency = Mathf.Lerp(settings.speedWaveMinFrequency, settings.speedWaveMaxFrequency, frequencyRoll);
        wavePhase += TwoPi * frequency * Time.deltaTime;
        if (wavePhase > TwoPi) wavePhase -= TwoPi;

        float factor = 1f + settings.speedWaveAmplitude * Mathf.Sin(wavePhase);
        agent.speed = Mathf.Max(0.1f, DerivedSpeed * factor);
    }

    private bool IsTouchingPlayer()
    {
        Vector3 delta = playerTransform.position - transform.position;
        float vertical = Mathf.Abs(delta.y);
        delta.y = 0f;
        return vertical <= HitHeightTolerance && delta.magnitude <= settings.hitDistance;
    }

    private void Repath()
    {
        needsFreshPlan = false;
        Vector3 target = playerTransform.position;

        // Fan out around the player while still far away; close in directly for the hit.
        Vector3 flat = target - transform.position;
        flat.y = 0f;
        if (settings.spreadRadius > 0f && flat.magnitude > settings.spreadRadius * 2f + settings.hitDistance)
        {
            float angle = spreadAngle * Mathf.Deg2Rad;
            target += new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (settings.spreadRadius * spreadRoll);
        }

        NavMeshQueryFilter filter = NavAgentTypes.MiniGurtFilter(agent.areaMask);
        if (!NavMesh.SamplePosition(target, out NavMeshHit hit, 8f, filter) &&
            !NavMesh.SamplePosition(target, out hit, 40f, filter))
        {
            return;
        }

        if (!NavMesh.CalculatePath(agent.transform.position, hit.position, filter, path) || path.status == NavMeshPathStatus.PathInvalid) return;

        // Links are enabled for the largest jump any unit needs, so a mini that can't make a leap stops at the
        // ledge in front of it instead of committing to the route. Desperation widens its own limit.
        Vector3[] corners = path.corners;
        if (NavLinkCoordinator.TryFindBlockedLink(NavAgentTypes.MiniGurt, corners, LeapLimit, out int blockedIndex))
        {
            onPartialPath = true;
            partialPathEnd = corners[blockedIndex];
            agent.SetDestination(partialPathEnd);
            return;
        }

        onPartialPath = path.status == NavMeshPathStatus.PathPartial;
        if (onPartialPath && corners.Length > 0) partialPathEnd = corners[corners.Length - 1];
        agent.SetPath(path);
    }

    // Mirrors main Gurt's trigger: only a complete route resets the timer; on a partial route it ticks while at the
    // ledge OR slow, so swaying along the edge still counts, and merely pauses while running toward it.
    // Not called while tumbling or jumping (Update returns before this).
    private void CheckForDesperation()
    {
        if (desperationRoutine != null) return;

        if (!onPartialPath || EmergencyLeapLimit <= BaseLeapLimit)
        {
            stuckTimer = 0f;
            return;
        }

        bool atLedge = Vector3.Distance(agent.nextPosition, partialPathEnd) <= LedgeArriveTolerance;
        bool barelyMoving = agent.velocity.magnitude < StuckSpeedThreshold;
        if (!atLedge && !barelyMoving) return;

        stuckTimer += Time.deltaTime;
        if (stuckTimer < settings.stuckBeforeDesperationTime) return;

        stuckTimer = 0f;
        desperationRoutine = StartCoroutine(DesperationRoutine());
    }

    // Holds the boosted leap limit until the planned route no longer crosses a link that only exists because of it.
    // Small jumps on the way don't end it, nothing is judged or reverted mid-jump, and watchdogs prevent soft-locks.
    private IEnumerator DesperationRoutine()
    {
        float baseLimit = BaseLeapLimit;
        desperate = true;
        SyncLeapRequirement();
        List<(Vector3 entry, Vector3 exit)> emergencyCrossings = NavLinkCoordinator.CollectCrossingsAbove(NavAgentTypes.MiniGurt, baseLimit);
        needsFreshPlan = true;

        float hardDeadline = Time.time + DesperationMaxDuration;
        float stepDeadline = Time.time + DesperationStepTimeout;
        bool wasJumping = false;

        while (state == State.Chasing)
        {
            if (isJumping)
            {
                animator.SetBool(jumpHash, true);
                animator.SetBool(FallHash, true);
                wasJumping = true;
                yield return null;
                continue;
            }

            if (wasJumping)
            {
                animator.SetBool(jumpHash, false);
                animator.SetBool(FallHash, false);
                wasJumping = false;
                stepDeadline = Time.time + DesperationStepTimeout;
            }

            // A pending fresh plan means the stored route is stale; wait for it before judging.
            if (!needsFreshPlan && !RouteNeedsEmergencyLink(emergencyCrossings)) break;
            if (Time.time >= hardDeadline || Time.time >= stepDeadline) break;
            yield return null;
        }

        EndDesperation();
    }

    private bool RouteNeedsEmergencyLink(List<(Vector3 entry, Vector3 exit)> emergencyCrossings)
    {
        if (onPartialPath || path == null || path.status != NavMeshPathStatus.PathComplete) return true;
        return NavLinkCoordinator.PathUsesAnyCrossing(path.corners, emergencyCrossings);
    }

    // Reverts to the base leap limit and releases the shared links this unit was holding open.
    private void EndDesperation()
    {
        desperate = false;
        desperationRoutine = null;
        stuckTimer = 0f;
        SyncLeapRequirement();
    }

    // Used when tumbling starts: drop the boost immediately so recovery begins from a clean state.
    private void CancelDesperation()
    {
        if (desperationRoutine != null) StopCoroutine(desperationRoutine);
        onPartialPath = false;
        EndDesperation();
    }

    private IEnumerator JumpRoutine(Vector3 landingPos)
    {
        
        animator.SetBool(jumpHash, true);
        animator.SetBool(FallHash, true);
        isJumping = true;
        Vector3 startPos = transform.position;
        float distance = Vector3.Distance(startPos, landingPos);
        float duration = Mathf.Clamp(distance / (Mathf.Max(0.1f, DerivedSpeed) * JumpSpeedMultiplier), 0.3f, 1.2f);
        float peakHeight = Mathf.Max(settings.jumpArcHeight, Mathf.Abs(landingPos.y - startPos.y) * 0.6f + 0.75f);

        Vector3 flatDir = new Vector3(landingPos.x - startPos.x, 0f, landingPos.z - startPos.z);
        Quaternion faceRotation = flatDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flatDir) : transform.rotation;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            Vector3 current = Vector3.Lerp(startPos, landingPos, t);
            current.y += 4f * peakHeight * t * (1f - t);
            transform.position = current;
            transform.rotation = Quaternion.Slerp(transform.rotation, faceRotation, Time.deltaTime * 12f);
            yield return null;
        }

        transform.position = landingPos;
        if (agent.isOnNavMesh) agent.CompleteOffMeshLink();
        isJumping = false;
        animator.SetBool(jumpHash, false);
        nextRepathTime = 0f;
        needsFreshPlan = true;
    }

    private IEnumerator TumbleRoutine()
    {
        // The state lock is what prevents re-triggering: nothing checks for the player again until recovery.
        state = State.Tumbling;
        CancelDesperation();
        VoiceDirector.PlayGurtlingDie(transform);

        if (playerMovement == null && playerTransform != null) playerMovement = playerTransform.GetComponentInParent<PlayerMovement>();
        if (playerMovement != null)
        {
            // Must be read before ApplySlow(): a hit while already slowed is the one that hurts.
            bool wasAlreadySlowed = playerMovement.IsSlowed;
            playerMovement.ApplySlow();
            if (wasAlreadySlowed && !playerMovement.IsInvincible)
            {
                // Yo directly overhead would be launched straight up; aim the knockback sideways instead.
                Vector3 source = transform.position;
                Vector3 flatOffset = playerTransform.position - transform.position;
                flatOffset.y = 0f;
                if (flatOffset.magnitude < OverheadOffsetThreshold) source = transform.position - transform.forward * 1.0f;
                playerMovement.TakeDamage(1, source);
            }
        }

        if (agent.isOnNavMesh) agent.ResetPath();
        agent.enabled = false;

        PhysicsMaterial bouncy = settings.bouncyMaterial != null ? settings.bouncyMaterial : GetFallbackMaterial(settings.bounciness);
        foreach (Collider c in colliders) c.sharedMaterial = bouncy;

        rb.isKinematic = false;
        rb.useGravity = true;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.maxAngularVelocity = 50f;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        Vector3 away = transform.position - playerTransform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            Vector2 random = Random.insideUnitCircle;
            away = new Vector3(random.x, 0f, random.y);
        }
        away = Quaternion.AngleAxis(Random.Range(-20f, 20f), Vector3.up) * away.normalized;

        rb.AddForce(away * settings.bounceForce + Vector3.up * settings.bounceUpForce, ForceMode.VelocityChange);
        rb.AddTorque(Random.onUnitSphere * settings.spinTorque, ForceMode.VelocityChange);

        float endTime = Time.time + Mathf.Max(0f, settings.recoveryTime);
        while (Time.time < endTime)
        {
            // Flew off the map: stop waiting and recover now.
            if (transform.position.y < lastNavPosition.y - OutOfBoundsDepth) break;
            yield return null;
        }

        Recover();
    }

    private void Recover()
    {
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
        rb.useGravity = false;
        rb.isKinematic = true;

        for (int i = 0; i < colliders.Length; i++) colliders[i].sharedMaterial = originalMaterials[i];

        if (!TryFindRecoveryPosition(out Vector3 position))
        {
            Debug.LogWarning($"[{name}] Could not find any NavMesh position to recover to; removing this Mini Gurt.", this);
            Destroy(gameObject);
            return;
        }

        Vector3 toPlayer = playerTransform != null ? playerTransform.position - position : Vector3.forward;
        toPlayer.y = 0f;
        Quaternion upright = toPlayer.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity;

        transform.SetPositionAndRotation(position, upright);
        agent.enabled = true;
        agent.Warp(position);

        nextRepathTime = 0f;
        needsFreshPlan = true;
        onPartialPath = false;
        stuckTimer = 0f;
        state = State.Chasing;
    }

    // Tries where it is now, then its last known good spot, then near the player, so it can always get back.
    private bool TryFindRecoveryPosition(out Vector3 position)
    {
        NavMeshQueryFilter filter = NavAgentTypes.MiniGurtFilter();
        NavMeshHit hit;
        if (NavMesh.SamplePosition(transform.position, out hit, 5f, filter) ||
            NavMesh.SamplePosition(transform.position, out hit, 25f, filter) ||
            NavMesh.SamplePosition(lastNavPosition, out hit, 5f, filter) ||
            (playerTransform != null && NavMesh.SamplePosition(playerTransform.position, out hit, 15f, filter)))
        {
            position = hit.position;
            return true;
        }

        position = default;
        return false;
    }

    private static PhysicsMaterial GetFallbackMaterial(float bounciness)
    {
        if (fallbackMaterial == null)
        {
            fallbackMaterial = new PhysicsMaterial("MiniGurtBouncy")
            {
                dynamicFriction = 0.4f,
                staticFriction = 0.4f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };
        }

        fallbackMaterial.bounciness = bounciness;
        return fallbackMaterial;
    }
}
