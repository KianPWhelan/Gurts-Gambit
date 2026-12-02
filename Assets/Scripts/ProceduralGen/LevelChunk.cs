using NUnit.Framework;
using UnityEngine;

public class LevelChunk : MonoBehaviour
{
    public bool isStartChunk = false;

    [Header("Connection Points")]
    [Tooltip("The exact point where the next chunk will spawn")]
    public Transform endConnection;
    public Transform startConnection;

    [Header("Spawn Points")]
    [SerializeField] Transform endLevelPoint;
    [SerializeField] public Transform spawnPoint;
    [SerializeField] public Transform gurtSpawnPoint;

    [Header("Spawned Objects")]
    [SerializeField] GoblinAI gurt;
    [SerializeField] GameObject player;
    [SerializeField] LevelComplete levelEnd;


    [Header("Ability Flags")]
    [Tooltip("Abilities the player must aquire for this chunk to be spawned")]
    public Ability requiredAbilities = Ability.None;
    public bool requiresOnlyOneAbility = false;
   
    public void spawnGurt()
    {
        GoblinAI gurtToSpawn = Instantiate(gurt, gurtSpawnPoint.position, Quaternion.identity);
    }
    public void spawnPlayer()
    {
        GameObject playerToSpawn = Instantiate(player, spawnPoint.position, Quaternion.identity); 
    }

    public void spawnEnd()
    {
        LevelComplete levelEndSpawn = Instantiate(levelEnd, endLevelPoint.position, Quaternion.Euler(0f,180f,0));
    }
}