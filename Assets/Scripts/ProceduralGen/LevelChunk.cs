using NUnit.Framework;
using UnityEngine;

public class LevelChunk : MonoBehaviour
{
    public bool isStartChunk = false;
    [Tooltip("The exact point where the next chunk will spawn")]
    public Transform endConnection;
    public Transform startConnection;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] GameObject player;

    

    public Ability requiredAbilities = Ability.None;
   

    public void spawnPlayer()
    {
            GameObject playerToSpawn = Instantiate(player, spawnPoint.position, Quaternion.identity); 
    }
}