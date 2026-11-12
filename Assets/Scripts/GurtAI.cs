using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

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

    [Header("Jumping & Off-Mesh Traversal")]
    public float jumpArcHeight = 3.0f;
    public float jumpSpeedMultiplier = 1.15f;
    public float maxEmergencyLeapDistance = 16f;
    public float maxEmergencyLeapHeight = 10f;
    public float stuckBeforeLeapTime = 1.1f;

    [Header("Catch / Game Over")]
    public float catchDistance = 1.35f;
    public bool reloadOnCatch = true;

    private NavMeshAgent agent;
    private bool isTraversingJump = false;
    private float stuckTimer = 0f;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.speed = moveSpeed;
        agent.acceleration = acceleration;
        agent.angularSpeed = angularSpeed;
        agent.autoTraverseOffMeshLink = false;
        TryAcquirePlayer();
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

        if (NavMesh.SamplePosition(targetFloorPoint, out NavMeshHit navHit, 8.0f, NavMesh.AllAreas))
        {
            if (agent.isOnNavMesh)
            {
                // FIX: Only recalculate if the destination changed significantly.
                // Spamming SetDestination every frame breaks multi-link traversal.
                if (Vector3.Distance(agent.destination, navHit.position) > 1.0f)
                {
                    agent.SetDestination(navHit.position);
                }
            }
        }

        CheckForEmergencyLeap(targetFloorPoint);
    }

    private void TryAcquirePlayer()
    {
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player") ?? GameObject.Find("Player");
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

    private void CheckForEmergencyLeap(Vector3 targetFloorPoint)
    {
        if (!agent.isOnNavMesh || agent.pathPending) return;

        float horizDistToPlayer = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(targetPlayer.position.x, targetPlayer.position.z));
        float vertDiff = targetPlayer.position.y - transform.position.y;

        bool pathIncomplete = agent.pathStatus == NavMeshPathStatus.PathPartial || agent.pathStatus == NavMeshPathStatus.PathInvalid;
        bool reachedDeadEnd = agent.remainingDistance <= 1.5f && (vertDiff > 1.8f || horizDistToPlayer > 2.0f);

        if (pathIncomplete || reachedDeadEnd)
        {
            stuckTimer += Time.deltaTime;
            if (stuckTimer >= stuckBeforeLeapTime && horizDistToPlayer <= maxEmergencyLeapDistance && vertDiff <= maxEmergencyLeapHeight)
            {
                if (NavMesh.SamplePosition(targetFloorPoint, out NavMeshHit landingHit, 4.0f, NavMesh.AllAreas))
                {
                    stuckTimer = 0f;
                    StartCoroutine(PerformParabolicJump(landingHit.position, isOffMeshLink: false));
                }
            }
        }
        else stuckTimer = Mathf.Max(0f, stuckTimer - Time.deltaTime);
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
    }

    private void OnCatchPlayer()
    {
        if (reloadOnCatch) SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}