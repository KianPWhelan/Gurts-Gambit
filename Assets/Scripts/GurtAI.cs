using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Unity.AI.Navigation;

[RequireComponent(typeof(NavMeshAgent))]
public class GoblinAI : MonoBehaviour
{
    [Header("Target & Detection")]
    [SerializeField] private Transform targetPlayer;
    private Rigidbody playerRb;

    [Header("Movement & Upgrades")]
    public float moveSpeed = 10f;
    public float acceleration = 18f;
    public float angularSpeed = 360f;
    public float velocityPredictionTime = 0.25f;
    [Tooltip("Current upgraded jump limit. NavMeshLinks longer than this are disabled by UpdateAvailableJumps().")]
    public float maxNavJumpDistance = 10f;

    [Header("Jumping & Off-Mesh Traversal")]
    public float jumpArcHeight = 3.0f;
    public float jumpSpeedMultiplier = 1.15f;
    public float maxEmergencyLeapDistance = 16f;
    public float maxEmergencyLeapHeight = 10f;
    public float stuckBeforeLeapTime = 2f;

    [Header("Catch / Game Over")]
    public float catchDistance = 1.35f;
    public bool reloadOnCatch = true;

    private NavMeshAgent agent;
    private bool isTraversingJump = false;
    private float stuckTimer = 0f;
    private bool forceRepath = false;

    private const float RepathInterval = 0.25f;
    private const float LedgeArriveTolerance = 1.25f;
    private const float LeapSearchStep = 1.0f;
    private const float LeapSearchMinDistance = 2.0f;
    private const float LeapSearchDropDepth = 60f;
    private const float LeapSampleRadius = 1.0f;
    private const float LeapMinProgress = 1.5f;
    private const float LeapClearanceLift = 1.0f;
    private const float LeapRetryInterval = 0.5f;
    private static readonly float[] LeapFanAngles = { 0f, 20f, -20f };
    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private NavMeshPath leapProbePath;
    private float nextLeapSearchTime = 0f;
    private NavMeshPath chasePath;
    private bool onPartialPath = false;
    private bool hasChaseTargetNav = false;
    private Vector3 partialPathEnd;
    private Vector3 chaseTargetNav;
    private Vector3 lastChaseTarget = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
    private float nextRepathTime = 0f;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.speed = moveSpeed;
        agent.acceleration = acceleration;
        agent.angularSpeed = angularSpeed;
        agent.autoTraverseOffMeshLink = false;
        UpdateAvailableJumps();
        TryAcquirePlayer();
    }

    // Call again whenever maxNavJumpDistance changes (e.g. after an upgrade) or new chunks/links appear.
    public void UpdateAvailableJumps()
    {
        bool anyChanged = false;
        NavMeshLink[] links = FindObjectsByType<NavMeshLink>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (NavMeshLink link in links)
        {
            // startPoint/endPoint are local to the link transform, so compare in world space.
            Vector3 startWorld = link.transform.TransformPoint(link.startPoint);
            Vector3 endWorld = link.transform.TransformPoint(link.endPoint);
            float horizontalDistance = Vector2.Distance(
                new Vector2(startWorld.x, startWorld.z),
                new Vector2(endWorld.x, endWorld.z));

            // No flying squirrels: over-wide links are disabled outright.
            if (horizontalDistance > maxNavJumpDistance)
            {
                if (link.enabled)
                {
                    link.enabled = false;
                    anyChanged = true;
                }
                continue;
            }

            // Keep startPoint on the higher ledge so a one-way link always travels downward.
            if (endWorld.y > startWorld.y)
            {
                (link.startPoint, link.endPoint) = (link.endPoint, link.startPoint);
                anyChanged = true;
            }

            float absHeight = Mathf.Abs(startWorld.y - endWorld.y);
            // Too tall to climb: keep it as a one-way drop. Otherwise allow travel in both directions.
            bool canJumpUp = absHeight <= maxNavJumpDistance;
            if (link.bidirectional != canJumpUp)
            {
                link.bidirectional = canJumpUp;
                anyChanged = true;
            }

            if (!link.enabled)
            {
                link.enabled = true;
                anyChanged = true;
            }
        }

        // The agent caches its corridor (and SetDestination is throttled), so drop any path that may route over a link we just disabled.
        if (anyChanged && agent != null)
        {
            forceRepath = true;
            if (agent.isOnNavMesh && !isTraversingJump && !agent.isOnOffMeshLink) agent.ResetPath();
        }
    }

    void Update()
    {
        if (targetPlayer == null)
        {
            TryAcquirePlayer();
            return;
        }

        agent.speed = moveSpeed;

        if (Vector3.Distance(transform.position, targetPlayer.position) <= catchDistance)
        {
            OnCatchPlayer();
            return;
        }

        if (isTraversingJump) return;

        if (agent.isOnOffMeshLink)
        {
            StartCoroutine(PerformParabolicJump(agent.currentOffMeshLinkData.endPos, isOffMeshLink: true));
            return;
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

        CheckForEmergencyLeap(targetFloorPoint);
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

    // The timer only runs while Gurt is standing at the end of a partial path (the ledge nearest the player),
    // so he always runs to the ledge first and then waits stuckBeforeLeapTime seconds before leaping.
    private void CheckForEmergencyLeap(Vector3 targetFloorPoint)
    {
        if (!agent.isOnNavMesh || agent.pathPending || !onPartialPath || !hasChaseTargetNav)
        {
            stuckTimer = 0f;
            return;
        }

        if (Vector3.Distance(agent.nextPosition, partialPathEnd) > LedgeArriveTolerance)
        {
            stuckTimer = 0f;
            return;
        }

        stuckTimer += Time.deltaTime;
        if (stuckTimer < stuckBeforeLeapTime) return;
        if (Time.time < nextLeapSearchTime) return;

        if (TryFindLeapTarget(out Vector3 landing))
        {
            stuckTimer = 0f;
            StartCoroutine(PerformParabolicJump(landing, isOffMeshLink: false));
        }
        else
        {
            // The ground sweep is not free, so retry a few times per second instead of every frame.
            nextLeapSearchTime = Time.time + LeapRetryInterval;
        }
    }

    // 1) Jump straight to the player's NavMesh point if it is in range.
    // 2) Otherwise sweep from the farthest reachable distance back toward Gurt along the line to the player
    //    (plus a small fan either side) and take the first ground that is walkable, closer to the player,
    //    on a different island than Gurt's, and has a clear arc.
    private bool TryFindLeapTarget(out Vector3 landing)
    {
        landing = default;
        Vector3 pos = transform.position;
        Vector3 playerPos = targetPlayer.position;

        if (HorizontalDistance(pos, chaseTargetNav) <= maxEmergencyLeapDistance &&
            chaseTargetNav.y - pos.y <= maxEmergencyLeapHeight)
        {
            landing = chaseTargetNav;
            return true;
        }

        Vector3 toPlayer = playerPos - pos;
        toPlayer.y = 0f;
        float distToPlayer = toPlayer.magnitude;
        if (distToPlayer < 0.01f) return false;
        Vector3 dir = toPlayer / distToPlayer;

        float maxReach = Mathf.Min(maxEmergencyLeapDistance, distToPlayer);
        for (float d = maxReach; d >= LeapSearchMinDistance; d -= LeapSearchStep)
        {
            foreach (float angle in LeapFanAngles)
            {
                Vector3 probe = pos + Quaternion.AngleAxis(angle, Vector3.up) * dir * d;
                if (TrySampleLeapGround(probe, pos, playerPos, distToPlayer, out landing)) return true;
            }
        }

        return false;
    }

    private bool TrySampleLeapGround(Vector3 probeXZ, Vector3 from, Vector3 playerPos, float currentDistToPlayer, out Vector3 landing)
    {
        landing = default;

        // Start above the highest ledge Gurt could climb to and look at every surface on the way down,
        // so a roof or an upper platform does not hide the walkable ground beneath it.
        float startHeight = maxEmergencyLeapHeight + 0.5f;
        Vector3 origin = new Vector3(probeXZ.x, from.y + startHeight, probeXZ.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, startHeight + LeapSearchDropDepth, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.normal.y < 0.5f) continue;
            if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform.IsChildOf(targetPlayer)) continue;

            if (!NavMesh.SamplePosition(hit.point, out NavMeshHit navHit, LeapSampleRadius, NavMesh.AllAreas)) continue;
            Vector3 candidate = navHit.position;

            if (candidate.y - from.y > maxEmergencyLeapHeight) continue;
            if (HorizontalDistance(from, candidate) > maxEmergencyLeapDistance) continue;
            if (HorizontalDistance(candidate, playerPos) > currentDistToPlayer - LeapMinProgress) continue;

            // Anything Gurt can already walk to (links included) is not a gap-close, it is his own island.
            if (leapProbePath == null) leapProbePath = new NavMeshPath();
            if (agent.CalculatePath(candidate, leapProbePath) && leapProbePath.status == NavMeshPathStatus.PathComplete) continue;

            if (!HasLeapClearance(from, candidate)) continue;

            landing = candidate;
            return true;
        }

        return false;
    }

    // Mirrors the arc in PerformParabolicJump (peak at the midpoint) so Gurt never leaps through geometry.
    private bool HasLeapClearance(Vector3 from, Vector3 to)
    {
        float peakHeight = Mathf.Max(jumpArcHeight, Mathf.Abs(to.y - from.y) * 0.6f + 1.5f);
        Vector3 peak = Vector3.Lerp(from, to, 0.5f) + Vector3.up * peakHeight;
        Vector3 a = from + Vector3.up * LeapClearanceLift;
        Vector3 b = to + Vector3.up * LeapClearanceLift;

        if (Physics.Linecast(a, peak, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (Physics.Linecast(peak, b, ~0, QueryTriggerInteraction.Ignore)) return false;
        return true;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }

    private IEnumerator PerformParabolicJump(Vector3 landingPos, bool isOffMeshLink)
    {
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
        if (reloadOnCatch) SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}