
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Unity.Cinemachine;

public class LevelComplete : MonoBehaviour
{
    public CinemachineCamera camera;

    public Transform camPosStore;

    public Transform firstPersonPosition;

    public GameObject Card;

    public Transform spawnpoint;

    public Transform orientation;

    [Header("Final Floor Transition")]
    [Tooltip("Delay after finishing the final floor (while player is invulnerable to Gurt) before transitioning to Outro/Credits.")]
    [SerializeField] private float finalLevelOutroDelay = 2f;

    private GameObject parent;
    private GameObject yoObject;
    private GameObject spawnedCardsParent;

    private PlayerMovement playerInit;
    private GameManager gm;

    private bool completedTriggered;
    private Vector3 savedThirdPersonCamPos;
    private Quaternion savedThirdPersonCamRot;

    private ThirdPersonCam camScript;
    private CinemachineOrbitalFollow orbitalFollow;
    private CinemachineDecollider decollider;
    private CinemachineRotationComposer rotationComposer;
    private CinemachineInputAxisController axisController;

    private readonly List<GoblinAI> pausedGurts = new List<GoblinAI>();
    private readonly List<MiniGurtAI> pausedMiniGurts = new List<MiniGurtAI>();

    private void Start()
    {
        playerInit = FindAnyObjectByType<PlayerMovement>();
        camera = FindAnyObjectByType<CinemachineCamera>();
        gm = GameManager.instance;
        CachePlayerChildTransforms();

        if (gm != null && gm.IsEndlessIntroCardSelectActive)
        {
            if (playerInit != null)
            {
                playerInit.SetExternalInvulnerable(true);
                playerInit.movementEnabled = false;
            }
            StartCoroutine(RunEndlessIntroCardSelection());
        }
    }

    private void CachePlayerChildTransforms()
    {
        if (playerInit == null) return;
        foreach (Transform t in playerInit.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "CameraPos") firstPersonPosition = t;
            else if (t.name == "Orientation") orientation = t;
            else if (t.name == "Yo") yoObject = t.gameObject;
        }
    }

    private void CacheCameraComponents()
    {
        if (camera == null) camera = FindAnyObjectByType<CinemachineCamera>();
        if (camera == null) return;
        camScript = camera.GetComponent<ThirdPersonCam>();
        orbitalFollow = camera.GetComponent<CinemachineOrbitalFollow>();
        decollider = camera.GetComponent<CinemachineDecollider>();
        rotationComposer = camera.GetComponent<CinemachineRotationComposer>();
        axisController = camera.GetComponent<CinemachineInputAxisController>();
    }

    private void SetCameraControlEnabled(bool enabled)
    {
        if (axisController) axisController.enabled = enabled;
        if (rotationComposer) rotationComposer.enabled = enabled;
        if (decollider) decollider.enabled = enabled;
        if (orbitalFollow) orbitalFollow.enabled = enabled;
        if (camScript) camScript.enabled = enabled;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (completedTriggered || !other.CompareTag("Player")) return;
        completedTriggered = true;

        PlayerMovement player = other.GetComponent<PlayerMovement>() ?? other.GetComponentInParent<PlayerMovement>();
        if (player == null) player = playerInit;
        if (player != null)
        {
            // Keep player invulnerable to Gurt / MiniGurts / Spit during final-floor delay and transition.
            player.SetExternalInvulnerable(true);
            playerInit = player;
            parent = player.gameObject;
            CachePlayerChildTransforms();
        }
        else if (other.transform.parent != null)
        {
            parent = other.transform.parent.gameObject;
        }

        LevelManager levelManager = FindAnyObjectByType<LevelManager>();
        if (levelManager != null) levelManager.EndLevel();

        InputsUI inputsUI = FindAnyObjectByType<InputsUI>();
        if (inputsUI != null) inputsUI.canPause = false;

        BoxCollider triggerCollider = GetComponent<BoxCollider>();
        if (triggerCollider != null) triggerCollider.enabled = false;

        if (gm == null) gm = GameManager.instance;
        if (gm != null)
        {
            gm.Score += 100;
            gm.LevelsFinished++;
        }

        Debug.Log("Player Finished Level");

        MeshRenderer meshRend = GetComponentInChildren<MeshRenderer>();
        if (meshRend != null) meshRend.enabled = false; //disable visuals for level exit

        if (player != null && player.crouching)
        {
            player.crouching = false;
        }

        if (gm != null && gm.sandboxMode)
        {
            StartCoroutine(TransitionSandboxStageComplete(player));
            return;
        }

        // On completing the final non-endless floor, skip card selection for now (it happens
        // when Endless Mode is chosen after Credits) and transition after a safe delay.
        if (gm != null && gm.LevelsFinished >= gm.levelsNeededToWin && !gm.endlessMode)
        {
            StartCoroutine(TransitionFinalFloorToOutro(player));
            return;
        }

        PreparePlayerAndCameraForCardSelection(player);
        StartCoroutine(MoveCamera(player != null ? player.transform : other.transform, isEndlessIntro: false));
    }

    private IEnumerator TransitionSandboxStageComplete(PlayerMovement player)
    {
        if (player != null)
        {
            player.SetExternalInvulnerable(true);
        }

        yield return new WaitForSeconds(Mathf.Min(1.2f, finalLevelOutroDelay));

        if (gm != null)
        {
            gm.ResetGameManager();
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (LoadingScreenManager.Instance != null)
            LoadingScreenManager.Instance.LoadScene("MainMenu");
        else
            SceneManager.LoadScene("MainMenu");
    }

    private IEnumerator TransitionFinalFloorToOutro(PlayerMovement player)
    {
        if (player != null)
        {
            player.SetExternalInvulnerable(true);
        }

        yield return new WaitForSeconds(finalLevelOutroDelay);

        if (gm != null)
        {
            gm.FinalizeAndSaveRunStats(wonRun: true, quitEarly: false);
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (LoadingScreenManager.Instance != null)
            LoadingScreenManager.Instance.LoadScene("OutroCutscene");
        else
            SceneManager.LoadScene("OutroCutscene");
    }

    private IEnumerator RunEndlessIntroCardSelection()
    {
        yield return null;
        while (Time.timeScale <= 0f)
        {
            yield return null;
        }

        if (gm == null) gm = GameManager.instance;
        if (gm == null || !gm.endlessMode || !gm.pendingEndlessCardSelection) yield break;

        if (playerInit == null) playerInit = FindAnyObjectByType<PlayerMovement>();
        if (playerInit == null) yield break;

        parent = playerInit.gameObject;
        CachePlayerChildTransforms();

        InputsUI inputsUI = FindAnyObjectByType<InputsUI>();
        if (inputsUI != null) inputsUI.canPause = false;

        PauseGurtsForCardSelection();
        PreparePlayerAndCameraForCardSelection(playerInit);
        yield return StartCoroutine(MoveCamera(playerInit.transform, isEndlessIntro: true));
    }

    private void PreparePlayerAndCameraForCardSelection(PlayerMovement player)
    {
        if (player != null)
        {
            player.SetExternalInvulnerable(true);
            player.movementEnabled = false;
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = Vector3.zero;
        }

        CacheCameraComponents();
        if (camera != null)
        {
            camPosStore = camera.transform;
            savedThirdPersonCamPos = camera.transform.position;
            savedThirdPersonCamRot = camera.transform.rotation;
        }

        SetCameraControlEnabled(false);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private void PauseGurtsForCardSelection()
    {
        pausedGurts.Clear();
        pausedMiniGurts.Clear();

        foreach (GoblinAI gurt in FindObjectsByType<GoblinAI>())
        {
            if (gurt == null) continue;
            NavMeshAgent agent = gurt.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
                agent.velocity = Vector3.zero;
            }
            pausedGurts.Add(gurt);
        }

        foreach (MiniGurtAI mini in FindObjectsByType<MiniGurtAI>())
        {
            if (mini == null) continue;
            NavMeshAgent agent = mini.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
                agent.velocity = Vector3.zero;
            }
            pausedMiniGurts.Add(mini);
        }
    }

    /// <summary>
    /// Called by CardUpgrade after picking the Endless Mode intro card to return to 3rd person
    /// and begin the Endless Mode floor.
    /// </summary>
    public void FinishEndlessIntroCardSelection()
    {
        StartCoroutine(ResumeEndlessGameplayRoutine());
    }

    private IEnumerator ResumeEndlessGameplayRoutine()
    {
        if (spawnedCardsParent != null)
        {
            Destroy(spawnedCardsParent);
            spawnedCardsParent = null;
        }

        if (yoObject != null) yoObject.SetActive(true);

        if (camera != null)
        {
            Vector3 startPos = camera.transform.position;
            Quaternion startRot = camera.transform.rotation;
            float duration = 1.0f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                camera.transform.position = Vector3.Lerp(startPos, savedThirdPersonCamPos, t);
                camera.transform.rotation = Quaternion.Slerp(startRot, savedThirdPersonCamRot, t);
                yield return null;
            }

            camera.transform.position = savedThirdPersonCamPos;
            camera.transform.rotation = savedThirdPersonCamRot;
        }

        SetCameraControlEnabled(true);

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;

        if (gm != null) gm.pendingEndlessCardSelection = false;

        if (playerInit != null)
        {
            playerInit.RefreshUpgradesFromGameManager();
            playerInit.SetExternalInvulnerable(false);
            playerInit.movementEnabled = true;
        }

        foreach (GoblinAI gurt in FindObjectsByType<GoblinAI>())
        {
            if (gurt == null) continue;
            gurt.ApplyUpgrades();
            NavMeshAgent agent = gurt.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.speed = gurt.moveSpeed;
                if (agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
            }
            gurt.enabled = true;
        }
        pausedGurts.Clear();

        foreach (MiniGurtAI mini in FindObjectsByType<MiniGurtAI>())
        {
            if (mini == null) continue;
            mini.enabled = true;
            NavMeshAgent agent = mini.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
        }
        pausedMiniGurts.Clear();

        InputsUI inputsUI = FindAnyObjectByType<InputsUI>();
        if (inputsUI != null) inputsUI.canPause = true;
    }

    //TODO
    //Fix Camera always turning left when completing a level
    IEnumerator MoveCamera(Transform player, bool isEndlessIntro)
    {
        if (parent != null)
        {
            foreach (Transform child in parent.transform)
            {
                if (child.name == "Orientation")
                {
                    orientation = child;
                }
                else if (child.name == "Yo")
                {
                    yoObject = child.gameObject;
                }
            }
        }

        float time = 1.2f;
        Vector3 cameraPosition = camera.transform.position;
        Quaternion startRotation = camera.transform.rotation;
        float targetY = orientation != null ? orientation.eulerAngles.y : camera.transform.eulerAngles.y;
        Quaternion cameraRotation = Quaternion.Euler(-15f, targetY, 0f);

        float elapsedTime = 0f;
        while (time > elapsedTime)
        {
            elapsedTime += Time.deltaTime;
            float percentageComplete = elapsedTime / time;
            float easedPercentage = Mathf.SmoothStep(0f, 1f, percentageComplete);

            if (firstPersonPosition != null)
                camera.transform.position = Vector3.Lerp(cameraPosition, firstPersonPosition.position, easedPercentage);
            camera.transform.rotation = Quaternion.Slerp(startRotation, cameraRotation, easedPercentage);
            yield return null;
        }

        if (yoObject != null) yoObject.SetActive(false);
        Transform refOrientation = orientation != null ? orientation : player;
        if (firstPersonPosition != null) camera.transform.position = firstPersonPosition.position;

        // 1. Calculate the spawn position 5 units in front of the player
        Vector3 spawnPos = refOrientation.position + (refOrientation.forward * 5f) + (Vector3.up * 3f);

        // 2. Calculate the desired rotation (facing back at the player)
        Quaternion spawnRot = refOrientation.rotation * Quaternion.Euler(0f, 180f, 0f);

        // 3. Instantiate cards
        spawnedCardsParent = Instantiate(Card, spawnPos, spawnRot);
        if (!isEndlessIntro && gm != null)
        {
            // First frame the card selection UI/cards appear: freeze the floor timer.
            gm.StopFloorTimer();
        }

        List<Transform> children = new List<Transform>();
        foreach (Transform child in spawnedCardsParent.transform)
        {
            children.Add(child);
            if (isEndlessIntro && child.TryGetComponent<CardUpgrade>(out CardUpgrade cardUpgrade))
            {
                cardUpgrade.ConfigureAsEndlessIntro(this);
            }

            BoxCollider boxCollider = child.GetComponent<BoxCollider>();
            if (boxCollider == null)
            {
                boxCollider = child.GetComponentInParent<BoxCollider>();
            }

            if (boxCollider != null) boxCollider.enabled = false;
        }

        yield return new WaitForSeconds(4.78f / 1.5f);

        foreach (Transform child in children)
        {
            if (child == null) continue;
            BoxCollider boxCollider = child.GetComponent<BoxCollider>();
            if (boxCollider == null)
            {
                boxCollider = child.GetComponentInParent<BoxCollider>();
            }
            if (boxCollider != null) boxCollider.enabled = true;
        }

        yield return null;
    }
}