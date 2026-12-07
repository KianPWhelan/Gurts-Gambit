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
    public float spitMinCooldown = 2f;
    public float spitMaxCooldown = 4f;
    public float spitVelocity = 20f;
    [Tooltip("Added to the player's position so Gurt aims at the chest/head instead of the feet.")]
    public float spitAimHeight = 1.0f;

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

    [Header("Catch / Contact Damage")]
    public float catchDistance = 1.35f;
    [Tooltip("Damage dealt to the player on contact. Game over now happens when the player's health reaches 0.")]
    public int contactDamage = 1;

    private PlayerMovement targetPlayerMovement;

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
        cloneTimer = cloneSpawnInterval;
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
            spitVelocity += gm.gurtBonusSpit;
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
        
        
        SyncLinkVersion();

        if (targetPlayer == null)
        {
            animator.SetBool(idleHash, true);
            TryAcquirePlayer();
            
            return;
        }
        
        

        agent.speed = moveSpeed;

        if (Vector3.Distance(transform.position, targetPlayer.position) <= catchDistance)
        {
            OnCatchPlayer();
        }

        if (isTraversingJump) return;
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

        Vector3 targetFloorPoint = GetPlayerProjectedFloorPosition();

        // Only re-plan when the target moved, a link set changed, or Gurt has no path.
        // Re-planning every frame breaks multi-link traversal.
        bool targetMoved = Vector3.Distance(lastChaseTarget, targetFloorPoint) > 1.0f;
        bool idleWithoutPath = !agent.hasPath && !agent.pathPending && Time.time >= nextRepathTime;
        if (agent.isOnNavMesh && (forceRepath || targetMoved || idleWithoutPath))
        {
            forceRepath = false;
            nextRepathTime = Time.time + RepathInterval;
            lastChaseTarget = targetFloorPoint;
            UpdateChasePath(targetFloorPoint);
        }

        UpdateSpit();
        UpdateCloneSpawner();
        CheckForEmergencyLeap();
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
        cloneTimer = Mathf.Min(cloneTimer, Mathf.Max(0.1f, cloneSpawnInterval));
        cloneTimer -= Time.deltaTime;
        if (cloneTimer > 0f) return;

        cloneTimer = TrySpawnClone() ? Mathf.Max(0.1f, cloneSpawnInterval) : CloneSpawnRetryDelay;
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
            return true;
        }

        return false;
    }

    private void ResetSpitTimer()
    {
        float min = Mathf.Max(0f, Mathf.Min(spitMinCooldown, spitMaxCooldown));
        float max = Mathf.Max(spitMinCooldown, spitMaxCooldown);
        spitTimer = Random.Range(min, max);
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
        yield return new WaitForSeconds(0.80f);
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

        // Ignored by the player while invincible, so contact during i-frames does no damage or knockback.
        if (!targetPlayerMovement.IsInvincible) targetPlayerMovement.TakeDamage(contactDamage, transform.position);
    }
}