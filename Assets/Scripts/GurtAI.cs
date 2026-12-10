using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Unity.AI.Navigation;
using Unity.Cinemachine;

[RequireComponent(typeof(NavMeshAgent))]
public class GoblinAI : MonoBehaviour
{
    [Header("Target & Detection")]
    [SerializeField] public Transform targetPlayer;
    private Rigidbody playerRb;

    [Header("Movement & Upgrades")]
    public float moveSpeed = 10f;
    public float acceleration = 18f;
    public float angularSpeed = 360f;
    public float velocityPredictionTime = 0.25f;
    [Tooltip("Current upgraded jump limit. NavMeshLinks longer than this are disabled by UpdateAvailableJumps().")]
    public float maxNavJumpDistance = 10f;
    [Tooltip("Temporary jump limit used by the Desperation state when Gurt is stranded at the end of a partial path.")]
    public float emergencyNavJumpDistance = 25f;

    [Header("Upgrades")]
    public bool hasSpeedBuff;
    public float speedBuffMultiplier = 1.5f;
    public bool hasJumpBuff;
    public float jumpBuffMultiplier = 1.5f;

    [Header("Wednesday Mode (Gurt On Crack)")]
    [Tooltip("Applied only while Wednesday Mode is on. Multiplies chase speed on top of the normal upgrades.")]
    public float wednesdaySpeedMultiplier = 1.3f;
    [Tooltip("Applied only while Wednesday Mode is on. Multiplies the spit, clone and lunge cooldowns (lower = faster).")]
    [Range(0.1f, 1f)] public float wednesdayCooldownMultiplier = 0.6f;
    [Tooltip("Applied only while Wednesday Mode is on. Added to spit velocity.")]
    public float wednesdaySpitVelocityBonus = 8f;
    private float baseMoveSpeed;
    private float baseMaxNavJumpDist;
    private float baseEmergencyNavJumpDist;
    private bool baseStatsSaved;

    [Header("Spit Upgrade")]
    public bool hasSpitUpgrade;
    [Tooltip("Prefab with a SpitProjectile component and a Rigidbody.")]
    public SpitProjectile spitPrefab;
    [Tooltip("Where the spit appears (e.g. an empty child at Gurt's mouth). Falls back to a point above Gurt.")]
    public Transform spitSpawnPoint;
    public float spitMinCooldown = 1.5f;
    public float spitMaxCooldown = 3f;
    public float spitVelocity = 53f;
    [Tooltip("Hard floor for the effective spit cooldown after Wednesday Mode scaling, so it can never become a machine gun.")]
    public float spitMinimumCooldown = 0.4f;
    [Tooltip("Added to the player's position so Gurt aims at the chest/head instead of the feet.")]
    public float spitAimHeight = 1.0f;

    private float baseSpitVelocity;
    private float spitTimer;
    private Collider[] ownColliders;

    [Header("Clone Upgrade")]
    public bool hasCloneUpgrade;
    [Tooltip("Mini Gurt prefab (must have MiniGurtAI and must NOT have GoblinAI, so clones can never spawn clones or end the game).")]
    public MiniGurtAI miniGurtPrefab;
    [Tooltip("Seconds between spawns while chasing. Can be changed at runtime.")]
    public float cloneSpawnInterval = 6f;
    [Tooltip("Maximum Mini Gurts alive from this Gurt at once. 0 = unlimited.")]
    public int maxActiveClones = 8;
    [Tooltip("Clones appear this far from Gurt, on a connected NavMesh point.")]
    public float cloneSpawnRadius = 2.5f;
    [Tooltip("Shared by every Mini Gurt. Edit at runtime to retune the whole horde.")]
    public MiniGurtSettings miniGurtSettings = new MiniGurtSettings();

    private float cloneTimer;
    private bool warnedMissingClonePrefab;
    private readonly List<MiniGurtAI> activeClones = new List<MiniGurtAI>();

    private const int CloneSpawnAttempts = 6;
    private const float CloneSpawnRetryDelay = 0.5f;

    [Header("Jumping & Off-Mesh Traversal")]
    public float jumpArcHeight = 3.0f;
    public float jumpSpeedMultiplier = 1.15f;
    public float stuckBeforeLeapTime = 2f;
    [Tooltip("Pause after an off-mesh jump lands, at base speed. Shrinks as Gurt's speed grows (same scaling as the lunge).")]
    public float jumpLandingRecoveryTime = 0.8f;
    public float minJumpLandingRecoveryTime = 0.15f;

    [Header("Catch / Contact Damage")]
    public float catchDistance = 1.35f;
    [Tooltip("Contact also counts inside a cylinder of radius catchDistance that reaches this high above Gurt's feet (covers Yo standing on his head).")]
    public float catchHeight = 2.6f;
    [Tooltip("How far below Gurt's feet the contact cylinder extends.")]
    public float catchBelowTolerance = 1.0f;
    [Tooltip("Yo closer than this horizontally counts as directly overhead: knockback is aimed sideways instead of straight up.")]
    public float overheadOffsetThreshold = 0.25f;
    [Header("Head-Riding Prevention")]
    [Tooltip("Yo within this horizontal distance AND above 'overheadMinHeight' is treated as standing on Gurt's head.")]
    public float overheadRadius = 1.0f;
    public float overheadMinHeight = 1.0f;
    [Tooltip("Acceleration (m/s^2) pushing Yo sideways off Gurt's head.")]
    public float headSlideOffAcceleration = 25f;
    [Tooltip("How far ahead Gurt walks to get out from under Yo.")]
    public float headEscapeDistance = 2.5f;
    [Tooltip("Damage dealt to the player on contact. Game over now happens when the player's health reaches 0.")]
    public int contactDamage = 1;

    [Header("Anti-Air Lunge")]
    public bool enableLunge = true;
    [Tooltip("Seconds between lunge checks (interval-based, not per-frame).")]
    public float lungeCheckInterval = 0.35f;
    public float minLungeDistance = 2.0f;
    public float maxLungeDistance = 7.0f;
    public float lungeCooldown = 4.0f;
    [Range(0f, 1f)] public float lungeChance = 0.30f;
    [Range(0f, 1f)] public float airborneLungeChance = 0.45f;
    [Tooltip("Yo counts as airborne/above when Yo's Y minus Gurt's Y exceeds this.")]
    public float airborneHeightThreshold = 0.75f;
    public float lungeWindup = 0.12f;
    public float lungeDuration = 0.72f;
    [Tooltip("0 = plain arc. Higher values slow the motion near the apex so the leap floats longer at the top.")]
    [Range(0f, 0.95f)] public float apexHang = 0.6f;
    public float minLungeHeight = 1.6f;
    public float maxLungeHeight = 4.0f;
    [Tooltip("How far ahead of Yo's horizontal velocity to aim the landing (seconds).")]
    public float lungeLeadTime = 0.15f;
    [Tooltip("Height above Gurt's feet used for the wall-clearance linecasts.")]
    public float lungeClearanceHeight = 1.0f;
    [Tooltip("Pause after landing before chasing resumes.")]
    public float lungeRecoveryTime = 0.2f;
    [Tooltip("Floor for the speed-scaled recovery so big speed upgrades never reach 0.")]
    public float minLungeRecoveryTime = 0.04f;
    [Tooltip("Recovery = base / SpeedMultiplier^power. 1 = inversely proportional, 0 = no speed scaling.")]
    public float lungeRecoverySpeedScalePower = 1f;
    [Tooltip("Short retry delay when a lunge is aborted (no valid landing / blocked) instead of the full cooldown.")]
    public float lungeAbortRetryDelay = 0.5f;
    [Header("Anti-Air Lunge - Jump Buff Synergy")]
    public float lungeBuffHeightMultiplier = 1.25f;
    public float lungeBuffRangeBonus = 1.5f;
    public float lungeBuffChanceBonus = 0.10f;
    [Range(0.1f, 1f)] public float lungeBuffCooldownMultiplier = 0.75f;

    private PlayerMovement targetPlayerMovement;

    private bool isLunging;
    private bool headRiding;
    private bool wasOverhead;
    private Vector3 overheadSlideDir = Vector3.forward;
    private const float HeadRidingMaxVerticalSpeed = 2f;
    private float nextLungeCheckTime;
    private float nextLungeTime;
    private Coroutine lungeRoutine;

    private NavMeshAgent agent;
    private bool isTraversingJump = false;
    public bool IsTraversingJump => isTraversingJump;
    private float stuckTimer = 0f;
    private bool forceRepath = false;
    private Coroutine desperationRoutine;
    private int linkVersion = -1;
    private int navAgentTypeId = NavAgentTypes.Humanoid;

    private const float RepathInterval = 0.25f;
    private const float LedgeArriveTolerance = 2.0f;
    private const float StuckSpeedThreshold = 1.5f;
    // Long enough to walk to an emergency link, short enough that Gurt never soft-locks if none is reachable.
    // Desperation watchdogs: no landing/plan progress for the step time, or the absolute cap, restores base stats.
    private const float DesperationStepTimeout = 8f;
    private const float DesperationMaxDuration = 30f;
    private const float EmergencyLinkMatchRadius = 1.5f;
    private UnityEngine.AI.NavMeshPath chasePath;

    private bool onPartialPath = false;
    private bool hasChaseTargetNav = false;
    private Vector3 partialPathEnd;
    private Vector3 chaseTargetNav;
    private Vector3 lastChaseTarget = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
    private float nextRepathTime = 0f;
    
    public Animator animator;
    private readonly int idleHash =  Animator.StringToHash("Idle");
    private readonly int ChaseHash =  Animator.StringToHash("Chase");
    private readonly int jumpHash =  Animator.StringToHash("Jump");
    private readonly int FallHash =  Animator.StringToHash("Fall");
    public bool isMoving;

    private GameManager gm;
    void Awake()
    {
        // Safety net: clips only persist if GurtAudio is added to the prefab itself.
        if (GetComponent<GurtAudio>() == null) gameObject.AddComponent<GurtAudio>();
        chasePath = new NavMeshPath();
        NavMeshAgent ownAgent = GetComponent<NavMeshAgent>();
        if (ownAgent != null) navAgentTypeId = ownAgent.agentTypeID;
        ownColliders = GetComponentsInChildren<Collider>(true);
        ResetSpitTimer();
        cloneTimer = EffectiveCloneInterval;
    }

    void Start()
    {
        animator = GetComponentInParent<Animator>();
        gm = GameManager.instance;
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
        baseMoveSpeed = moveSpeed;
        baseMaxNavJumpDist = maxNavJumpDistance;
        baseEmergencyNavJumpDist = emergencyNavJumpDistance;
        baseSpitVelocity = spitVelocity;
        baseStatsSaved = true;


        ApplyUpgrades();

        agent = GetComponent<NavMeshAgent>();
        agent.speed = moveSpeed;
        agent.acceleration = acceleration;
        agent.angularSpeed = angularSpeed;
        agent.autoTraverseOffMeshLink = false;
        UpdateAvailableJumps();
        TryAcquirePlayer();
    }

    // Recomputes the active stats from the saved base values, so it is safe to call repeatedly.
    public void ApplyUpgrades()
    {
        

        if (gm)
        {
            hasSpitUpgrade = gm.GurtHasAbility(GurtAbility.Spit);
            hasCloneUpgrade = gm.GurtHasAbility(GurtAbility.Clone);
            hasSpeedBuff = gm.GurtHasAbility(GurtAbility.Speed);
            hasJumpBuff = gm.GurtHasAbility(GurtAbility.Jump);

            moveSpeed = hasSpeedBuff ? baseMoveSpeed * speedBuffMultiplier : baseMoveSpeed;
            maxNavJumpDistance = hasJumpBuff ? baseMaxNavJumpDist * jumpBuffMultiplier : baseMaxNavJumpDist;
            emergencyNavJumpDistance = hasJumpBuff ? baseEmergencyNavJumpDist * jumpBuffMultiplier : baseEmergencyNavJumpDist;

            moveSpeed += gm.gurtBonusSpeed;
            maxNavJumpDistance += gm.gurtBonusJump;
            emergencyNavJumpDistance += gm.gurtBonusJump;
            maxActiveClones += gm.gurtBonusClones; maxActiveClones = (int)Mathf.Clamp(maxActiveClones, 2, 7);
            spitVelocity = baseSpitVelocity + gm.gurtBonusSpit;

            if (GameManager.WednesdayMode)
            {
                moveSpeed *= wednesdaySpeedMultiplier;
                spitVelocity += wednesdaySpitVelocityBonus;
            }
        }

        UpdateAvailableJumps();
    }

    // Lets the Upgrades toggles take effect live in Play Mode. Skipped during Desperation, which holds a
    // temporarily widened jump limit that it restores itself.
    //void OnValidate()
    //{
    //    if (Application.isPlaying && baseStatsSaved && agent != null && desperationRoutine == null) ApplyUpgrades();
    //}

    // Call again whenever maxNavJumpDistance changes (e.g. after an upgrade) or new chunks/links appear.
    // The scene's links are shared with the Mini Gurts, so this only reports Gurt's current jump limit to the
    // coordinator, which keeps links enabled for the largest limit any unit needs.
    public void UpdateAvailableJumps()
    {
        NavLinkCoordinator.SetRequirement(this, navAgentTypeId, maxNavJumpDistance, forceApply: true);
        SyncLinkVersion();
    }

    // Jump limits derived from the upgrades only, ignoring the temporary Desperation boost (Mini Gurts scale from these).
    // Current chase speed (upgrades + GameManager bonuses) relative to Gurt's unbuffed base speed. 1 = base.
    public float SpeedMultiplier => baseStatsSaved ? AntiAirLunge.SpeedMultiplier(moveSpeed, baseMoveSpeed) : 1f;

    // Gurt's unbuffed base speed (no upgrades, GameManager bonuses or Wednesday boost).
    public float BaseMoveSpeed => baseStatsSaved ? baseMoveSpeed : moveSpeed;

    public float UpgradedJumpDistance => baseStatsSaved
        ? (hasJumpBuff ? baseMaxNavJumpDist * jumpBuffMultiplier : baseMaxNavJumpDist)
        : maxNavJumpDistance;

    public float UpgradedEmergencyJumpDistance => baseStatsSaved
        ? (hasJumpBuff ? baseEmergencyNavJumpDist * jumpBuffMultiplier : baseEmergencyNavJumpDist)
        : emergencyNavJumpDistance;

    // The agent caches its corridor (and SetDestination is throttled), so drop any path that may route over a link
    // that was just disabled (by this Gurt or by another unit's request).
    private void SyncLinkVersion()
    {
        int currentVersion = NavLinkCoordinator.GetVersion(navAgentTypeId);
        if (linkVersion == currentVersion) return;
        linkVersion = currentVersion;
        if (agent == null) return;

        forceRepath = true;
        if (agent.isOnNavMesh && !isTraversingJump && !agent.isOnOffMeshLink) agent.ResetPath();
    }

    void OnDestroy()
    {
        NavLinkCoordinator.Release(this);
    }

    void Update()
    {
        if (gm == null) gm = GameManager.instance;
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

        headRiding = false;
        SyncLinkVersion();

        if (targetPlayer == null)
        {
            animator.SetBool(idleHash, true);
            TryAcquirePlayer();
            
            return;
        }
        
        

        agent.speed = moveSpeed;

        if (IsPlayerInContact())
        {
            OnCatchPlayer();
        }

        if (isTraversingJump || isLunging) return;
        if (agent.isOnNavMesh)
        { 
            animator.SetBool(jumpHash, false);
            animator.SetBool(FallHash, false);
        }

        if (agent.isOnOffMeshLink)
        {
            StartCoroutine(PerformParabolicJump(agent.currentOffMeshLinkData.endPos, isOffMeshLink: true));
            return;
        }

        if (targetPlayer)
        {
            animator.SetBool(ChaseHash, true);
        }
        isMoving = agent.velocity.magnitude > 0.1f;
        if (isMoving) VoiceDirector.TickGurtChase(transform);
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

        bool overhead = UpdateHeadRiding();
        if (overhead) EscapeFromUnderPlayer();
        else if (wasOverhead)
        {
            wasOverhead = false;
            forceRepath = true;
        }

        Vector3 targetFloorPoint = GetPlayerProjectedFloorPosition();

        // Only re-plan when the target moved, a link set changed, or Gurt has no path.
        // Re-planning every frame breaks multi-link traversal.
        bool targetMoved = Vector3.Distance(lastChaseTarget, targetFloorPoint) > 1.0f;
        bool idleWithoutPath = !agent.hasPath && !agent.pathPending && Time.time >= nextRepathTime;
        if (!overhead && agent.isOnNavMesh && (forceRepath || targetMoved || idleWithoutPath))
        {
            forceRepath = false;
            nextRepathTime = Time.time + RepathInterval;
            lastChaseTarget = targetFloorPoint;
            UpdateChasePath(targetFloorPoint);
        }

        UpdateSpit();
        UpdateCloneSpawner();
        if (!overhead) CheckForEmergencyLeap();
        UpdateLunge();
    }

    private bool IsPlayerInContact()
    {
        Vector3 delta = targetPlayer.position - transform.position;
        if (delta.magnitude <= catchDistance) return true;

        // Cylinder check so Yo standing on (or hanging above) Gurt's head still counts.
        float vertical = delta.y;
        delta.y = 0f;
        return delta.magnitude <= catchDistance && vertical >= -catchBelowTolerance && vertical <= catchHeight;
    }

    // True while Yo is standing on Gurt's head (close in XZ, well above him, not rising/falling fast).
    // Also records the direction used to slide Yo off; FixedUpdate applies the push.
    private bool UpdateHeadRiding()
    {
        headRiding = false;
        if (targetPlayer == null) return false;

        Vector3 offset = targetPlayer.position - transform.position;
        float vertical = offset.y;
        offset.y = 0f;
        if (vertical < overheadMinHeight || offset.magnitude > overheadRadius) return false;
        if (playerRb != null && Mathf.Abs(playerRb.linearVelocity.y) > HeadRidingMaxVerticalSpeed) return false;

        Vector3 slide = offset.magnitude > 0.05f ? offset.normalized : -transform.forward;
        slide.y = 0f;
        overheadSlideDir = slide.sqrMagnitude > 0.0001f ? slide.normalized : Vector3.forward;
        headRiding = true;
        wasOverhead = true;
        return true;
    }

    // Gurt walks out from under Yo instead of stopping at a ~0 distance destination.
    private void EscapeFromUnderPlayer()
    {
        if (!agent.isOnNavMesh || isTraversingJump || isLunging) return;
        if (agent.pathPending || (agent.hasPath && agent.remainingDistance > 0.5f)) return;

        // Opposite of Yo's slide direction, so the two separate (forward when Yo is dead centre).
        Vector3 direction = Vector3.Dot(overheadSlideDir, -transform.forward) > 0.99f ? transform.forward : -overheadSlideDir;
        Vector3 desired = transform.position + direction * headEscapeDistance;
        if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 2f, LungeFilter)) agent.SetDestination(hit.position);
    }

    void FixedUpdate()
    {
        if (headRiding && playerRb != null) playerRb.AddForce(overheadSlideDir * headSlideOffAcceleration, ForceMode.Acceleration);
    }

    private float EffectiveMaxLungeDistance => maxLungeDistance + (hasJumpBuff ? lungeBuffRangeBonus : 0f);
    private float EffectiveMaxLungeHeight => maxLungeHeight * (hasJumpBuff ? lungeBuffHeightMultiplier : 1f);
    private float EffectiveLungeCooldown => lungeCooldown * (hasJumpBuff ? lungeBuffCooldownMultiplier : 1f) * CooldownScale;

    // Wednesday Mode shortens the spit, clone and lunge cooldowns.
    private float CooldownScale => GameManager.WednesdayMode ? Mathf.Clamp(wednesdayCooldownMultiplier, 0.1f, 1f) : 1f;
    private float EffectiveCloneInterval => Mathf.Max(0.1f, cloneSpawnInterval * CooldownScale);

    private NavMeshQueryFilter LungeFilter => NavAgentTypes.Filter(agent.agentTypeID, agent.areaMask);

    private bool PlayerIsAlive()
    {
        if (targetPlayer == null) return false;
        if (targetPlayerMovement == null) targetPlayerMovement = targetPlayer.GetComponentInParent<PlayerMovement>();
        return targetPlayerMovement == null || !targetPlayerMovement.IsDead;
    }

    private void UpdateLunge()
    {
        if (!enableLunge || isLunging || isTraversingJump || desperationRoutine != null) return;
        if (Time.time < nextLungeCheckTime) return;
        nextLungeCheckTime = Time.time + lungeCheckInterval;

        if (Time.time < nextLungeTime) return;
        if (!agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink || !PlayerIsAlive()) return;

        Vector3 toPlayer = targetPlayer.position - transform.position;
        float flatDistance = new Vector3(toPlayer.x, 0f, toPlayer.z).magnitude;
        if (flatDistance < minLungeDistance || flatDistance > EffectiveMaxLungeDistance) return;

        bool airborne = toPlayer.y > airborneHeightThreshold;
        float chance = airborne ? airborneLungeChance : lungeChance;
        if (hasJumpBuff) chance = Mathf.Clamp01(chance + lungeBuffChanceBonus);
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

        Vector3 velocity = playerRb != null ? playerRb.linearVelocity : Vector3.zero;
        float maxHeight = EffectiveMaxLungeHeight;
        return AntiAirLunge.TryPlan(transform.position, Vector3.up * lungeClearanceHeight, targetPlayer.position, velocity,
            lungeLeadTime, LungeFilter, Mathf.Min(minLungeHeight, maxHeight), maxHeight, transform.root, targetPlayer.root,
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
            Vector3 face = targetPlayer.position - transform.position;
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

        VoiceDirector.PlayGurtJump(transform);
        animator.SetBool(jumpHash, true);
        animator.SetBool(FallHash, true);
        isTraversingJump = true;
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

        animator.SetBool(FallHash, false);
        animator.SetBool(jumpHash, false);
        nextLungeTime = Time.time + EffectiveLungeCooldown;

        yield return new WaitForSeconds(AntiAirLunge.ScaledRecovery(lungeRecoveryTime, SpeedMultiplier, lungeRecoverySpeedScalePower, minLungeRecoveryTime));

        isTraversingJump = false;
        isLunging = false;
        lungeRoutine = null;
        stuckTimer = 0f;
        forceRepath = true;
    }

    // Used only before launch (wind-up or re-plan failed): resume chasing and retry soon instead of a full cooldown.
    private void AbortLunge()
    {
        if (agent != null && agent.isOnNavMesh) agent.isStopped = false;
        nextLungeTime = Time.time + lungeAbortRetryDelay;
        isLunging = false;
        lungeRoutine = null;
    }

    void OnDisable()
    {
        if (lungeRoutine != null)
        {
            StopCoroutine(lungeRoutine);
            lungeRoutine = null;
        }
        isLunging = false;
        headRiding = false;
        isTraversingJump = false;
    }

    public IReadOnlyList<MiniGurtAI> ActiveClones => activeClones;

    // Same gating as the spit: reached only while Gurt is alive, has a target and is actively chasing.
    private void UpdateCloneSpawner()
    {
        if (!hasCloneUpgrade || !agent.isOnNavMesh) return;

        if (miniGurtPrefab == null)
        {
            if (!warnedMissingClonePrefab)
            {
                warnedMissingClonePrefab = true;
                Debug.LogWarning("Clone Upgrade is enabled but no Mini Gurt prefab is assigned.", this);
            }
            return;
        }

        activeClones.RemoveAll(clone => clone == null);
        if (maxActiveClones > 0 && activeClones.Count >= maxActiveClones) return;

        // Clamp so shortening the interval at runtime takes effect right away.
        cloneTimer = Mathf.Min(cloneTimer, EffectiveCloneInterval);
        cloneTimer -= Time.deltaTime;
        if (cloneTimer > 0f) return;

        cloneTimer = TrySpawnClone() ? EffectiveCloneInterval : CloneSpawnRetryDelay;
    }

    private bool TrySpawnClone()
    {
        // A prefab carrying GoblinAI would grab the player (reloading the scene) and could spawn clones of its own.
        if (miniGurtPrefab.GetComponent<GoblinAI>() != null)
        {
            Debug.LogError("The Mini Gurt prefab contains a GoblinAI. Remove it (clones use MiniGurtAI only). Clone Upgrade disabled.", this);
            hasCloneUpgrade = false;
            return false;
        }

        // Clones live on the MiniGurt NavMesh, so every spawn query uses its agent type instead of Gurt's.
        NavMeshQueryFilter miniFilter = NavAgentTypes.MiniGurtFilter();
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit origin, 2f, miniFilter)) return false;

        for (int attempt = 0; attempt < CloneSpawnAttempts; attempt++)
        {
            float angle = Random.value * Mathf.PI * 2f;
            float radius = Random.Range(cloneSpawnRadius * 0.5f, cloneSpawnRadius);
            Vector3 candidate = origin.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;

            // Must be on the mesh and directly connected to Gurt (not across a wall or gap).
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit spawnHit, 2f, miniFilter)) continue;
            if (NavMesh.Raycast(origin.position, spawnHit.position, out _, miniFilter)) continue;

            Vector3 toPlayer = targetPlayer.position - spawnHit.position;
            toPlayer.y = 0f;
            Quaternion rotation = toPlayer.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity;

            MiniGurtAI clone = Instantiate(miniGurtPrefab, spawnHit.position, rotation);
            clone.Init(miniGurtSettings, targetPlayer, this);
            activeClones.Add(clone);
            VoiceDirector.PlayGurtLingSpawn(transform);
            return true;
        }

        return false;
    }

    private void ResetSpitTimer()
    {
        float min = Mathf.Max(0f, Mathf.Min(spitMinCooldown, spitMaxCooldown));
        float max = Mathf.Max(spitMinCooldown, spitMaxCooldown);
        spitTimer = Mathf.Max(spitMinimumCooldown, Random.Range(min, max) * CooldownScale);
    }

    // Reached from Update only after the catch, jump-in-progress and off-mesh-link early-outs, so the timer
    // ticks only while Gurt is alive and actively chasing (including standing at a ledge he can't cross).
    private void UpdateSpit()
    {
        if (!hasSpitUpgrade || spitPrefab == null || !agent.isOnNavMesh) return;

        spitTimer -= Time.deltaTime;
        if (spitTimer > 0f) return;

        FireSpit();
        ResetSpitTimer();
    }

    private void FireSpit()
    {
        Vector3 origin = spitSpawnPoint != null ? spitSpawnPoint.position : transform.position + Vector3.up * 1.0f;
        Vector3 aimPoint = targetPlayer.position + Vector3.up * spitAimHeight;
        Vector3 direction = aimPoint - origin;
        if (direction.sqrMagnitude < 0.0001f) return;
        direction.Normalize();

        SpitProjectile spit = Instantiate(spitPrefab, origin, Quaternion.LookRotation(direction));
        // Collision is disabled against every collider on Gurt before the first physics step, so it can never hit him.
        spit.Launch(direction * spitVelocity, ownColliders);
        VoiceDirector.PlayGurtSpit(transform);
    }

    // Plans the route ourselves so an unreachable target never leaves Gurt idle: a partial path is
    // assigned explicitly, which walks him to the reachable point closest to the player.
    private void UpdateChasePath(Vector3 targetFloorPoint)
    {
        if (!NavMesh.SamplePosition(targetFloorPoint, out NavMeshHit navHit, 8.0f, NavMesh.AllAreas) &&
            !NavMesh.SamplePosition(targetFloorPoint, out navHit, 40.0f, NavMesh.AllAreas))
        {
            return;
        }

        chaseTargetNav = navHit.position;
        hasChaseTargetNav = true;
        if (chasePath == null) chasePath = new NavMeshPath();
        if (!agent.CalculatePath(chaseTargetNav, chasePath)) return;

        // Links can be open for another unit's bigger jump (e.g. a desperate Mini Gurt). Stop at the ledge instead of
        // committing to a crossing beyond Gurt's own limit; Desperation then widens it if he stays stuck there.
        if (chasePath.status != NavMeshPathStatus.PathInvalid &&
            NavLinkCoordinator.TryFindBlockedLink(navAgentTypeId, chasePath.corners, maxNavJumpDistance, out int blockedIndex))
        {
            onPartialPath = true;
            partialPathEnd = chasePath.corners[blockedIndex];
            agent.SetDestination(partialPathEnd);
            return;
        }

        if (chasePath.status == NavMeshPathStatus.PathComplete)
        {
            onPartialPath = false;
            agent.SetPath(chasePath);
        }
        else if (chasePath.status == NavMeshPathStatus.PathPartial && chasePath.corners.Length > 0)
        {
            onPartialPath = true;
            partialPathEnd = chasePath.corners[chasePath.corners.Length - 1];
            if (!agent.SetPath(chasePath)) agent.SetDestination(partialPathEnd);
        }
        else
        {
            onPartialPath = false;
        }
    }

    private void TryAcquirePlayer()
    {
        //GameObject playerObj = GameObject.FindGameObjectWithTag("Player") ?? GameObject.Find("Player");
        PlayerMovement playerObj = FindAnyObjectByType<PlayerMovement>();
        if (playerObj != null)
        {
            targetPlayer = playerObj.transform;
            playerRb = playerObj.GetComponent<Rigidbody>();
        }
    }

    private Vector3 GetPlayerProjectedFloorPosition()
    {
        Vector3 predictedPos = targetPlayer.position;
        if (playerRb != null) predictedPos += new Vector3(playerRb.linearVelocity.x, 0f, playerRb.linearVelocity.z) * velocityPredictionTime;

        if (Physics.Raycast(predictedPos + Vector3.up * 0.5f, Vector3.down, out RaycastHit groundHit, 60f, ~0, QueryTriggerInteraction.Ignore))
            return groundHit.point;

        return targetPlayer.position;
    }

    // Desperation trigger. Only a complete (or no) route resets the timer. While Gurt is on a partial path
    // (the player is unreachable) the timer ticks whenever he is at the ledge OR slow, so swaying along the
    // edge as the player strafes still counts. Running toward the ledge merely pauses it.
    private void CheckForEmergencyLeap()
    {
        if (desperationRoutine != null) return;

        if (!agent.isOnNavMesh || !hasChaseTargetNav || !onPartialPath)
        {
            stuckTimer = 0f;
            return;
        }

        // pathPending is deliberately ignored: re-planning as the player moves must not restart the wait.
        bool atLedge = Vector3.Distance(agent.nextPosition, partialPathEnd) <= LedgeArriveTolerance;
        bool barelyMoving = agent.velocity.magnitude < StuckSpeedThreshold;
        if (!atLedge && !barelyMoving) return;

        stuckTimer += Time.deltaTime;
        if (stuckTimer < stuckBeforeLeapTime) return;

        stuckTimer = 0f;
        desperationRoutine = StartCoroutine(DesperationRoutine());
    }

    // NavMesh-only failsafe: widen the jump limit so the pre-baked emergency links turn on, then keep it widened
    // until Gurt's planned route no longer crosses a link that only exists because of the buff. Ordinary jumps
    // taken on the way do not end it. A watchdog restores the base limit if he makes no progress.
    private IEnumerator DesperationRoutine()
    {
        float baseNavJumpDistance = maxNavJumpDistance;
        maxNavJumpDistance = Mathf.Max(baseNavJumpDistance, emergencyNavJumpDistance);
        UpdateAvailableJumps();
        List<(Vector3 entry, Vector3 exit)> emergencyCrossings = CollectEmergencyCrossings(baseNavJumpDistance);

        float hardDeadline = Time.time + DesperationMaxDuration;
        float stepDeadline = Time.time + DesperationStepTimeout;
        bool wasJumping = false;

        while (true)
        {
            // Never judge or revert mid-jump; each landing counts as progress and refreshes the watchdog.
            if (isTraversingJump)
            {
                animator.SetBool(jumpHash, true);
                wasJumping = true;
                yield return null;
                continue;
            }

            if (wasJumping)
            {
                wasJumping = false;
                stepDeadline = Time.time + DesperationStepTimeout;
                animator.SetBool(jumpHash, false);
            }

            // forceRepath means the chase path is stale (just landed or links just changed); wait for a fresh plan.
            if (!forceRepath && !RouteNeedsEmergencyLink(emergencyCrossings)) break;
            if (Time.time >= hardDeadline || Time.time >= stepDeadline) break;
            yield return null;
        }

        maxNavJumpDistance = baseNavJumpDistance;
        UpdateAvailableJumps();
        stuckTimer = 0f;
        desperationRoutine = null;
    }

    // Directed link crossings that are only legal because of the emergency buff: any crossing of a link longer than the
    // base limit, and the upward direction of a link taller than it (it is a drop-only link at base stats).
    private List<(Vector3 entry, Vector3 exit)> CollectEmergencyCrossings(float baseDistance)
    {
        List<(Vector3 entry, Vector3 exit)> crossings = new List<(Vector3, Vector3)>();
        foreach (NavMeshLink link in FindObjectsByType<NavMeshLink>(FindObjectsInactive.Include))
        {
            // Twin MiniGurt links share these spots but belong to another agent type; Gurt can only use his own.
            if (!link.enabled || link.agentTypeID != navAgentTypeId) continue;

            Vector3 a = link.transform.TransformPoint(link.startPoint);
            Vector3 b = link.transform.TransformPoint(link.endPoint);
            float horizontal = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            if (horizontal > baseDistance)
            {
                crossings.Add((a, b));
                crossings.Add((b, a));
            }
            else if (Mathf.Abs(a.y - b.y) > baseDistance)
            {
                crossings.Add(a.y < b.y ? (a, b) : (b, a));
            }
        }
        return crossings;
    }

    // Off-mesh link endpoints appear as consecutive corners in a path, so a crossing is a corner pair matching one.
    // A partial or invalid route counts as still needing the buff; the watchdog covers it if no link can help.
    private bool RouteNeedsEmergencyLink(List<(Vector3 entry, Vector3 exit)> emergencyCrossings)
    {
        if (onPartialPath || chasePath == null || chasePath.status != NavMeshPathStatus.PathComplete) return true;

        Vector3[] corners = chasePath.corners;
        for (int i = 0; i + 1 < corners.Length; i++)
        {
            foreach ((Vector3 entry, Vector3 exit) in emergencyCrossings)
            {
                if (Vector3.Distance(corners[i], entry) <= EmergencyLinkMatchRadius &&
                    Vector3.Distance(corners[i + 1], exit) <= EmergencyLinkMatchRadius) return true;
            }
        }
        return false;
    }

    
    private IEnumerator PerformParabolicJump(Vector3 landingPos, bool isOffMeshLink)
    {
        VoiceDirector.PlayGurtJump(transform);
        animator.SetBool(jumpHash, true);
        animator.SetBool(FallHash, true);
        isTraversingJump = true;
        Vector3 startPos = transform.position;
        if (!isOffMeshLink) agent.enabled = false; 

        float distance = Vector3.Distance(startPos, landingPos);
        float duration = Mathf.Clamp(distance / (moveSpeed * jumpSpeedMultiplier), 0.35f, 1.4f);
        float peakHeight = Mathf.Max(jumpArcHeight, Mathf.Abs(landingPos.y - startPos.y) * 0.6f + 1.5f);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            Vector3 currentPos = Vector3.Lerp(startPos, landingPos, t);
            currentPos.y += 4f * peakHeight * t * (1f - t);
            transform.position = currentPos;

            Vector3 flatDir = new Vector3(landingPos.x - startPos.x, 0f, landingPos.z - startPos.z);
            if (flatDir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flatDir), Time.deltaTime * 12f);

            yield return null;
        }

        transform.position = landingPos;
        animator.SetBool(FallHash, false);
        animator.SetBool(ChaseHash,false);
        yield return new WaitForSeconds(AntiAirLunge.ScaledRecovery(jumpLandingRecoveryTime, SpeedMultiplier, lungeRecoverySpeedScalePower, minJumpLandingRecoveryTime));
        if (isOffMeshLink) { if (agent.isOnNavMesh) agent.CompleteOffMeshLink(); }
        else
        {
            agent.enabled = true;
            if (NavMesh.SamplePosition(landingPos, out NavMeshHit hit, 2.0f, NavMesh.AllAreas)) agent.Warp(hit.position);
        }
        isTraversingJump = false;
        forceRepath = true;
    }

    private void OnCatchPlayer()
    {
        if (targetPlayerMovement == null) targetPlayerMovement = targetPlayer.GetComponentInParent<PlayerMovement>();
        if (targetPlayerMovement == null) return;

        // Yo directly overhead would be launched straight up (and land on Gurt again), so aim the knockback sideways.
        Vector3 source = transform.position;
        Vector3 flatOffset = targetPlayer.position - transform.position;
        flatOffset.y = 0f;
        if (flatOffset.magnitude < overheadOffsetThreshold) source = transform.position - transform.forward * 1.0f;

        // Ignored by the player while invincible, so contact during i-frames does no damage or knockback.
        if (!targetPlayerMovement.IsInvincible && !targetPlayerMovement.IsDead)
        {
            targetPlayerMovement.TakeDamage(contactDamage, source);
            VoiceDirector.PlayGurtAttack(transform);
        }
    }
}