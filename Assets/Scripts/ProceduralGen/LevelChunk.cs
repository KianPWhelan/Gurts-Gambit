using NUnit.Framework;
using UnityEngine;

public class LevelChunk : MonoBehaviour
{
    public bool isStartChunk = false;
    [Tooltip("The exact point where the next chunk will spawn")]
    public Transform endConnection;
    public Transform startConnection;
    [SerializeField] Transform endLevelPoint;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] GameObject player;
    [SerializeField] LevelComplete levelEnd;

    

    public Ability requiredAbilities = Ability.None;
   

    public void spawnPlayer()
    {
            GameObject playerToSpawn = Instantiate(player, spawnPoint.position, Quaternion.identity); 
    }

    public void spawnEnd()
    {
        LevelComplete levelEndSpawn = Instantiate(levelEnd, endLevelPoint.position, Quaternion.Euler(0f,180f,0));
    }
}