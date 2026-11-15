using System.Collections.Generic;
using UnityEngine;

public class LevelManager : MonoBehaviour
{
    [Header("Chunk Prefabs")]
    public LevelChunk startingChunk;  
    public LevelChunk[] chunkPrefabs; 

    [Header("Generation Settings")]
    public Transform player;
    public int levelSize = 5;
    public int totalActiveChunks = 3; // Exactly how many chunks exist at once
    public List<LevelChunk> chunksCanSpawn = new List<LevelChunk>();

    private List<LevelChunk> activeChunks = new List<LevelChunk>(); // Swapped to a List for precise indexing
    private Vector3 nextSpawnPosition;
    private AutoNavLinkGenerator navLinkGenerator;
    int chunkCount = 0;
    

    private void Awake()
    {
        nextSpawnPosition = Vector3.zero;
        
    }

    void Start()
    {
        navLinkGenerator = FindAnyObjectByType<AutoNavLinkGenerator>();

        CreateSpawnableList();

        // Spawn Chunk 1
        SpawnSpecificChunk(startingChunk);

        // Spawn Chunk 2 and Chunk 3
        for (int i = 0; i < levelSize; i++)
        {
            SpawnRandomChunk();
        }

        player = FindAnyObjectByType<PlayerMovement>().GetComponent<Transform>();

        navLinkGenerator.ClearGeneratedLinks();
        navLinkGenerator.BakeAndGenerateLinks();
    }

    void Update()
    {
        
        // We only run this check if we have enough chunks loaded
        if (activeChunks.Count >= 2)
        {
            // activeChunks[0] is the chunk behind you.
            // activeChunks[1] is the chunk you are currently in.
            // We want to know the exact moment you step out of [1] and into [2].
            LevelChunk currentChunk = activeChunks[1];
            Debug.Log($"playerPos.x: {player.position.z}, enPoint.x: {currentChunk.endConnection.position.z}");

            // The millisecond your X position crosses the end of your current chunk...
            //if (player.position.z > currentChunk.endConnection.position.z)
            //{
            //    // 1. Instantly delete the oldest chunk (Chunk 1)
            //    LevelChunk oldestChunk = activeChunks[0];
            //    activeChunks.RemoveAt(0);
            //    Destroy(oldestChunk.gameObject);

            //    // 2. Instantly spawn the newest chunk (Chunk 4) at the end of the track
            //    SpawnRandomChunk();
                

            //}
        }
    }

    private void SpawnRandomChunk()
    {
        int randomIndex = Random.Range(0, chunksCanSpawn.Count);
        chunkCount++;
        SpawnSpecificChunk(chunksCanSpawn[randomIndex], chunkCount >= levelSize);
        RemoveChunkFromPool(randomIndex);

    }

    private void SpawnSpecificChunk(LevelChunk chunkToSpawn, bool isFinalChunk = false)
    {
        LevelChunk newChunk = Instantiate(chunkToSpawn, Vector3.zero, Quaternion.identity);

        Vector3 offset = newChunk.transform.position - newChunk.startConnection.position;

        newChunk.transform.position = nextSpawnPosition + offset;

        if (activeChunks.Count == 0)
            newChunk.isStartChunk = true;

        nextSpawnPosition = newChunk.endConnection.position;
        activeChunks.Add(newChunk);

        if (newChunk.isStartChunk)
        {
            newChunk.spawnPlayer();
            newChunk.spawnGurt();
        }
        if (isFinalChunk)
        {
            newChunk.spawnEnd();
        }
    }

    private void RemoveChunkFromPool(int index)
    {
        chunksCanSpawn.RemoveAt(index);
        if (chunksCanSpawn.Count == 0)
        {
            CreateSpawnableList();
        }
    }
    private void CreateSpawnableList()
    {
        for (int i = 0; i < chunkPrefabs.Length; i++)
        {
            if (GameManager.instance.HasAbility(chunkPrefabs[i].requiredAbilities))
            {
                chunksCanSpawn.Add(chunkPrefabs[i]);
            }
        }
    }
}