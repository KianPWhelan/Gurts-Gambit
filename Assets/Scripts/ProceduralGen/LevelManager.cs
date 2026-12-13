using System.Collections.Generic;
using System.Reflection.Metadata.Ecma335;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Audio;

public class LevelManager : MonoBehaviour
{
    [Header("Chunk Prefabs")]
    public LevelChunk[] chunkPrefabs; 

    [Header("Generation Settings")]
    [SerializeField] private bool randomizeStartChunk = false;
    [SerializeField] private bool setEndChunk = false;
    public LevelChunk startingChunk;
    public LevelChunk endingChunk;
    public Transform player;
    public int levelSize = 5;
    public int totalActiveChunks = 3; // Exactly how many chunks exist at once
    public List<LevelChunk> chunksCanSpawn = new List<LevelChunk>();
    

    [Header("Gurt Teleport Audio")]
    public AudioClip gurtTeleportClip;
    [Range(0f, 1f)] public float gurtTeleportVolume = 0.85f;
    [Range(0f, 1f)] public float gurtTeleportSpatialBlend = 0.45f;
    public bool playTeleportSoundOnInitialSpawn = false;
    [Tooltip("Optional. Leave empty to use AudioSettingsManager's SFX group automatically.")]
    public AudioMixerGroup gurtTeleportMixerGroup;

    private List<LevelChunk> activeChunks = new List<LevelChunk>(); // Swapped to a List for precise indexing
    private Vector3 nextSpawnPosition;
    private AutoNavLinkGenerator navLinkGenerator;
    private LevelChunk playerChunk;
    private LevelChunk mostRecentPlayerChunk;
    private bool shouldMoveGurt = false;
    private bool levelFinished = false;
    private bool abilityChunkSpawned = false;
    int chunkCount = 0;
    int playerChunkIndex = 0;

    private bool isFirstFrame = true;
    

    private void Awake()
    {
        nextSpawnPosition = Vector3.zero;
        
    }

    void Start()
    {
        navLinkGenerator = FindAnyObjectByType<AutoNavLinkGenerator>();
        bool isSandbox = GameManager.instance != null && GameManager.instance.sandboxMode;

        CreateSpawnableList();

        // Spawn Chunk 1
        if (!randomizeStartChunk)
        {
            SpawnSpecificChunk(startingChunk);
        }

        int initialChunks = isSandbox ? Mathf.Max(4, totalActiveChunks + 1) : levelSize;
        for (int i = 0; i < initialChunks; i++)
        {
            if (!isSandbox && setEndChunk && i == levelSize - 1)
            {
                SpawnSpecificChunk(endingChunk, true);
            }
            else
            {
                SpawnRandomChunk(allowEndTrigger: !isSandbox);
            }
        }

        Physics.SyncTransforms();
        if (!isSandbox && navLinkGenerator != null)
        {
            navLinkGenerator.ClearGeneratedLinks();
            navLinkGenerator.BakeAndGenerateLinks();
        }

        activeChunks[0].spawnPlayer();
        if (!isSandbox)
        {
            activeChunks[0].spawnGurt();
        }
        else
        {
            foreach (GoblinAI existingGurt in FindObjectsByType<GoblinAI>())
            {
                if (existingGurt != null) Destroy(existingGurt.gameObject);
            }
            foreach (MiniGurtAI existingMini in FindObjectsByType<MiniGurtAI>())
            {
                if (existingMini != null) Destroy(existingMini.gameObject);
            }
        }

        player = FindAnyObjectByType<PlayerMovement>().GetComponent<Transform>();
        GoblinAI gurt = FindAnyObjectByType<GoblinAI>();
        if (gurt != null) gurt.UpdateAvailableJumps();
    }
    private void LateUpdate()
    {
        if (isFirstFrame)
        {
            if (GameManager.instance != null)
            {
                GameManager.instance.SetTotalCollectibles();
                GameManager.instance.CollectiblesFound -= 1;
                GameManager.instance.CollectiblesFound += 1;
            }
            isFirstFrame = false;
        }
    }


    void Update()
    {
        if (player == null || activeChunks.Count == 0) return;

        bool isSandbox = GameManager.instance != null && GameManager.instance.sandboxMode;

        mostRecentPlayerChunk = playerChunk;
        for (int i = 0; i < activeChunks.Count; i++)
        {
            if (activeChunks[i] == null) continue;
            Vector3 startOfChunk = activeChunks[i].startConnection.position;
            Vector3 endOfchunk = activeChunks[i].endConnection.position;
            if (player.position.z >= startOfChunk.z && player.position.z <= endOfchunk.z)
            {
                playerChunk = activeChunks[i];
                playerChunkIndex = i;
            }
        }

        if (isSandbox)
        {
            // Continuously deload chunks from 2+ chunks behind and generate new chunks ahead.
            while (playerChunkIndex >= 2 && activeChunks.Count > 2)
            {
                LevelChunk oldChunk = activeChunks[0];
                activeChunks.RemoveAt(0);
                playerChunkIndex--;
                if (oldChunk != null) Destroy(oldChunk.gameObject);
            }

            while ((activeChunks.Count - 1 - playerChunkIndex) < 4)
            {
                SpawnRandomChunk(allowEndTrigger: false);
            }
        }
        else
        {
            //If player moves to new chunk move gurt with him
            shouldMoveGurt = mostRecentPlayerChunk != playerChunk;
            if (shouldMoveGurt) MoveGurt();
        }

        // if player falls off map return to most recent chunk
        if (playerChunk != null && player.position.y < playerChunk.startConnection.position.y - 10 && !levelFinished)
        {
            PlayerMovement p = FindAnyObjectByType<PlayerMovement>();
            if (!isSandbox && p != null) p.TakeDamage(1);
            if (p != null && (isSandbox || p.health > 0))
            {
                int safeIdx = Mathf.Clamp(playerChunkIndex - 1, 0, activeChunks.Count - 1);
                if (activeChunks[safeIdx] != null && activeChunks[safeIdx].spawnPoint != null)
                {
                    player.position = activeChunks[safeIdx].spawnPoint.position;
                    Rigidbody pRb = p.GetComponent<Rigidbody>();
                    if (pRb != null) pRb.linearVelocity = Vector3.zero;
                }
            }
        }
    }

    private void SpawnRandomChunk(bool allowEndTrigger = true)
    {
        int randomIndex = Random.Range(0, chunksCanSpawn.Count);
        int rng = Random.Range(1, 4);
        List<LevelChunk> abilityChunks = new List<LevelChunk>();
        chunkCount++;
        for (int i = 0; i < chunksCanSpawn.Count; i++)
        {
            if (chunksCanSpawn[i].requiredAbilities > 0)
            {
                abilityChunks.Add(chunksCanSpawn[i]);
            }
        }
        if (!abilityChunkSpawned && GameManager.instance.unlockedAbilities > 0 && abilityChunks.Count > 0 && rng == 1)
        {
            
            int randomAbilityChunkIndex = Random.Range(0, abilityChunks.Count);
            int indexInSpawnPool = 0;
            
            for (int i = 0; i < chunksCanSpawn.Count; i++)
            {
                if (abilityChunks[randomAbilityChunkIndex] == chunksCanSpawn[i])
                {
                    indexInSpawnPool = i;
                }
            }
            abilityChunkSpawned = true;
            abilityChunks.Clear();
            SpawnSpecificChunk(chunksCanSpawn[indexInSpawnPool], allowEndTrigger && chunkCount >= levelSize);
            RemoveChunkFromPool(indexInSpawnPool);  
        }
        else
        {
            SpawnSpecificChunk(chunksCanSpawn[randomIndex], allowEndTrigger && chunkCount >= levelSize);
            RemoveChunkFromPool(randomIndex);
        }
    }

    private void SpawnSpecificChunk(LevelChunk chunkToSpawn, bool isFinalChunk = false)
    {
        Vector3 offset = chunkToSpawn.transform.position - chunkToSpawn.startConnection.position;

        LevelChunk newChunk = Instantiate(chunkToSpawn, nextSpawnPosition + offset, Quaternion.identity);

        if (activeChunks.Count == 0)
            newChunk.isStartChunk = true;

        nextSpawnPosition = newChunk.endConnection.position;
        activeChunks.Add(newChunk);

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
            if (chunkPrefabs[i].requiresOnlyOneAbility)
            {
                if ((GameManager.instance.unlockedAbilities & chunkPrefabs[i].requiredAbilities) > 0)
                {
                    chunksCanSpawn.Add(chunkPrefabs[i]);
                }
            }
            else 
            {
                if (GameManager.instance.HasAbility(chunkPrefabs[i].requiredAbilities))
                {
                    chunksCanSpawn.Add(chunkPrefabs[i]);
                }
            }
            
        }
    }

    private void MoveGurt()
    {
        GoblinAI gurt = FindAnyObjectByType<GoblinAI>();
        if(gurt != null) 
            Destroy(gurt.gameObject);

        MiniGurtAI[] miniGurts = FindObjectsByType<MiniGurtAI>();
        foreach (MiniGurtAI mini in miniGurts) 
        {
            Destroy(mini.gameObject);
        }

        if (!levelFinished && !(GameManager.instance != null && GameManager.instance.sandboxMode))
        {
            playerChunk.spawnGurt();

            // On the very first Update there is no previous chunk, so this respawn is the level's initial spawn.
            bool isInitialSpawn = mostRecentPlayerChunk == null;
            if (!isInitialSpawn || playTeleportSoundOnInitialSpawn)
                PlayGurtTeleportSound(playerChunk.gurtSpawnPoint.position);
        }

        shouldMoveGurt = false;
    }

    private void PlayGurtTeleportSound(Vector3 position)
    {
        if (gurtTeleportClip == null) return;

        GameObject temp = new GameObject("GurtTeleportAudio");
        temp.transform.position = position;
        AudioSource src = temp.AddComponent<AudioSource>();
        src.clip = gurtTeleportClip;
        src.volume = gurtTeleportVolume;
        src.spatialBlend = gurtTeleportSpatialBlend;
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = 8f;
        src.maxDistance = 80f;
        src.playOnAwake = false;
        src.outputAudioMixerGroup = gurtTeleportMixerGroup != null
            ? gurtTeleportMixerGroup
            : AudioSettingsManager.GetGroupOrNull(AudioMixerRoute.Channel.SFX);
        src.Play();
        Destroy(temp, gurtTeleportClip.length + 0.1f);
    }

    public void EndLevel() 
    {
        GoblinAI gurt = FindAnyObjectByType<GoblinAI>();
        if (gurt != null)
            Destroy(gurt.gameObject);

        MiniGurtAI[] miniGurts = FindObjectsByType<MiniGurtAI>();
        foreach (MiniGurtAI mini in miniGurts)
        {
            Destroy(mini.gameObject);
        }
        levelFinished = true;
    }

}