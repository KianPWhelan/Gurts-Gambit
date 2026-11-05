using UnityEngine;

public class LevelChunk : MonoBehaviour
{
    public bool isStartChunk = false;
    [Tooltip("The exact point where the next chunk will spawn")]
    public Transform endConnection;
    public Transform startConnection;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] GameObject player;


   

    public void spawnPlayer()
    {
            GameObject playerToSpawn = Instantiate(player, spawnPoint.position, Quaternion.identity); 
    }
}