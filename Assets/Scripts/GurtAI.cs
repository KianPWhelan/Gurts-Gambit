using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class GoblinAI : MonoBehaviour
{
    [SerializeField] private Transform targetPlayer;
    private NavMeshAgent agent;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        
        // Automatically find the Player object if not assigned in the Inspector
        if (targetPlayer == null)
        {
            GameObject playerObj = GameObject.Find("Player");
            if (playerObj != null)
            {
                targetPlayer = playerObj.transform;
            }
            else
            {
                Debug.LogWarning("Player not found in the scene.");
            }
        }
    }

    void Update()
    {
        if (targetPlayer != null)
        {
            NavMeshHit hit;
            // Searches a 2-unit radius around the player to find the closest valid NavMesh surface
            if (NavMesh.SamplePosition(targetPlayer.position, out hit, 2.0f, NavMesh.AllAreas))
            {
                agent.SetDestination(hit.position);
            }
        }
    }
}