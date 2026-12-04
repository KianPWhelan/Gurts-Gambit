using System.Collections.Generic;
using System.Text;
using Unity.Cinemachine;
using UnityEngine;

public class YoRagdoll : MonoBehaviour
{
    [SerializeField] private Transform ragdollRoot; // Assign "Yo"
    [SerializeField] private Transform trackTarget; // Optional: e.g. Hips/Pelvis bone; falls back to ragdollRoot
    [SerializeField] private float riseHeight = 100f;
    [SerializeField] private float riseSpeed = 2f;
    [SerializeField] private float followSpeed = 10f;
    [SerializeField] private float deathPopVelocityY = 15f;

    private readonly List<Rigidbody> ragdollBones = new List<Rigidbody>();
    private readonly List<Collider> ragdollColliders = new List<Collider>();

    private Animator animator;
    private PlayerMovement pm;

    private CinemachineBrain cmBrain;
    private CinemachineCamera cmCamera;

    private bool hasTriggeredRagdoll;
    private float currentRiseOffset;
    private bool initializedDeathCamPos;
    private bool loggedCamMove;
    private Vector3 targetPosition;

    private Camera unityCam;

    private GoblinAI gurtAI;

    private void Awake()
    {
        pm = GetComponentInChildren<PlayerMovement>();

        Transform root = ragdollRoot != null ? ragdollRoot : transform;

        if (trackTarget == null)
        {
            trackTarget = rootFinder();
            if (trackTarget == null)
            {
                trackTarget = root;
            }
        }

        Debug.Log(trackTarget.name);
        
        animator = root.GetComponentInChildren<Animator>();

        cmBrain = GetComponentInChildren<CinemachineBrain>(true);
        cmCamera = GetComponentInChildren<CinemachineCamera>(true);

        if (transform.parent != null)
        {
            foreach (Transform child in transform.parent)
            {
                if (cmBrain == null && child.name == "Camera Holder")
                {
                    cmBrain = child.GetComponentInChildren<CinemachineBrain>(true);
                }

                if (cmCamera == null && child.name == "Swivel Cam")
                {
                    cmCamera = child.GetComponentInChildren<CinemachineCamera>(true);
                }
            }
        }
        
        if (cmBrain != null)
        {
            unityCam = cmBrain.GetComponent<Camera>();
        }
        if (unityCam == null && cmCamera != null)
        {
            unityCam = cmCamera.GetComponent<Camera>();
        }
        if (unityCam == null)
        {
            unityCam = Camera.main;
        }
        
        

        if (cmCamera == null) Debug.LogWarning("[YoRagdoll] CinemachineCamera not found.");
        if (cmBrain == null) Debug.LogWarning("[YoRagdoll] CinemachineBrain not found.");

        Rigidbody rootRb = GetComponent<Rigidbody>();
        Rigidbody playerRb = pm != null ? pm.GetComponent<Rigidbody>() : null;

        ragdollBones.Clear();
        ragdollColliders.Clear();

        foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true))
        {
            if (rb == null || rb == rootRb || rb == playerRb) continue;
            ragdollBones.Add(rb);
        }

        foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
        {
            if (col == null) continue;
            if (col.attachedRigidbody == rootRb || col.attachedRigidbody == playerRb) continue;
            ragdollColliders.Add(col);
        }

        // Disable ragdoll physics and colliders until needed
        SetRagdollComponentsEnabled(false, applyDeathPop: false);
        Debug.Log("RagDoll Off");

        if (ResolveGoblinAI() == null)
        {
            Debug.LogWarning("[YoRagdoll] GoblinAI not found in Awake; will retry when needed.");
        }
    }
    public bool flag = false;
    private void Update()
    {
        
        if (trackTarget == ragdollRoot || trackTarget == transform)
        {
            trackTarget = rootFinder();
        }

        if (trackTarget != null)
        {
            Debug.Log(trackTarget.position);
        }
        
        if (ResolveGoblinAI() == null)
        {
            Debug.LogWarning("[YoRagdoll] GoblinAI not found in Awake; will retry when needed.");
        }
        else if(!flag)
        {
            Debug.Log("Found Gurt");
            flag = true;
        }

        if (!hasTriggeredRagdoll && pm != null && pm.IsDead)
        {
            hasTriggeredRagdoll = true;
            ActivateRagdoll();
            if (gurtAI != null)
            {
                gurtAI.targetPlayer = null;
            }
        }

        if (hasTriggeredRagdoll)
        {
            if (ResolveGoblinAI() == null)
            {
                Debug.LogWarning("[YoRagdoll] GoblinAI not found in Awake; will retry when needed.");
            }
            int idleHash = Animator.StringToHash("Idle");
            int ChaseHash = Animator.StringToHash("Chase");
            if (gurtAI != null)
            {
                gurtAI.targetPlayer = null;
                gurtAI.animator.SetBool(idleHash, true);
                gurtAI.animator.SetBool(ChaseHash, false);
            }
        }
    }

    private void LateUpdate()
    {
        if (!hasTriggeredRagdoll) return;

        UpdateDeathCamera();
    }

    private void SetRagdollComponentsEnabled(bool enabledState, bool applyDeathPop)
    {
        foreach (Collider col in ragdollColliders)
        {
            if (col != null)
            {
                col.enabled = enabledState;
            }
        }

        foreach (Rigidbody rb in ragdollBones)
        {
            if (rb == null) continue;

            rb.isKinematic = !enabledState;
            rb.detectCollisions = enabledState;
            rb.useGravity = enabledState;

            if (enabledState && applyDeathPop)
            {
                rb.linearVelocity = new Vector3(rb.linearVelocity.x, deathPopVelocityY, rb.linearVelocity.z);
            }
        }
    }
    private Vector3 startDeathCamPos;
    private Quaternion startDeathCamRot;
    private Camera ResolveMainUnityCamera()
{
    if (Camera.main != null) return Camera.main;
    if (cmBrain != null && cmBrain.TryGetComponent<Camera>(out Camera brainCam)) return brainCam;
    if (cmCamera != null && cmCamera.TryGetComponent<Camera>(out Camera cmCam)) return cmCam;
    return null;
}

public void ActivateRagdoll()
{
    Debug.Log("Ragdoll On");

    if (pm != null)
    {
        pm.movementEnabled = false;
    }

    if (animator != null)
    {
        animator.enabled = false;
    }

    unityCam = ResolveMainUnityCamera();
    if (unityCam != null)
    {
        unityCam.transform.SetParent(null, true);

        foreach (MonoBehaviour mb in unityCam.GetComponents<MonoBehaviour>())
        {
            if (mb != null && mb != this && !(mb is CinemachineBrain))
            {
                mb.enabled = false;
            }
        }
    }

    if (cmBrain != null)
    {
        cmBrain.enabled = false;
    }

    if (cmCamera != null)
    {
        ThirdPersonCam camScript = cmCamera.GetComponent<ThirdPersonCam>();
        CinemachineOrbitalFollow orbitalFollow = cmCamera.GetComponent<CinemachineOrbitalFollow>();
        CinemachineDecollider decollider = cmCamera.GetComponent<CinemachineDecollider>();
        CinemachineRotationComposer rotationComposer = cmCamera.GetComponent<CinemachineRotationComposer>();
        CinemachineInputAxisController axisController = cmCamera.GetComponent<CinemachineInputAxisController>();

        if (axisController != null) axisController.enabled = false;
        if (rotationComposer != null) rotationComposer.enabled = false;
        if (decollider != null) decollider.enabled = false;
        if (orbitalFollow != null) orbitalFollow.enabled = false;
        if (camScript != null) camScript.enabled = false;

        cmCamera.enabled = false;
        cmCamera.transform.SetParent(null, true);
    }

    currentRiseOffset = 0f;
    initializedDeathCamPos = false;
    SetRagdollComponentsEnabled(true, applyDeathPop: true);
}

private float deathRiseProgress;

private void UpdateDeathCamera()
{
    if (trackTarget == null)
    {
        trackTarget = ragdollRoot != null ? ragdollRoot : transform;
    }

    if (unityCam == null)
    {
        unityCam = ResolveMainUnityCamera();
    }

    Transform camTransform = unityCam != null ? unityCam.transform : (cmCamera != null ? cmCamera.transform : null);
    if (camTransform == null || trackTarget == null) return;

    if (!initializedDeathCamPos)
    {
        initializedDeathCamPos = true;
        startDeathCamPos = camTransform.position;
        startDeathCamRot = camTransform.rotation;
        deathRiseProgress = 0f;
    }

    Vector3 focusPoint = trackTarget.position;

    // Ease-out progress from 0 -> 1 (slows down as it approaches the top)
    float remainingProgress = Mathf.Max(0f, 1f - deathRiseProgress);
    float easeFactor = Mathf.Clamp01(remainingProgress);
    float stepSpeed = (riseSpeed / Mathf.Max(0.01f, riseHeight)) * Mathf.Lerp(0.15f, 1f, easeFactor);
    deathRiseProgress = Mathf.MoveTowards(deathRiseProgress, 1f, stepSpeed * Time.deltaTime);

    // Cubic ease-out curve for smooth deceleration
    float easedT = 1f - Mathf.Pow(1f - deathRiseProgress, 3f);

    // Top of the rise is above the current bone position in world space
    Vector3 aboveBonePos = focusPoint + Vector3.up * riseHeight;
    Vector3 desiredPos = Vector3.Lerp(startDeathCamPos, aboveBonePos, easedT);

    float moveT = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
    camTransform.position = Vector3.Lerp(camTransform.position, desiredPos, moveT);

    // Slowly turn to look at the bone/body
    Vector3 lookDir = focusPoint - camTransform.position;
    if (lookDir.sqrMagnitude > 0.0001f)
    {
        Quaternion targetLookRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
        float turnT = 1f - Mathf.Exp(-(followSpeed * 0.5f) * Time.deltaTime);
        camTransform.rotation = Quaternion.Slerp(camTransform.rotation, targetLookRot, turnT);
    }

    if (!loggedCamMove)
    {
        loggedCamMove = true;
        Debug.Log(
            $"[DeathCam] Start={startDeathCamPos} -> AboveBone={aboveBonePos}, target='{trackTarget.name}' at {focusPoint}");
    }
}

    private Transform FindChildContaining(Transform parent, string namePart, bool ignoreCase = true)
    {
        if (parent == null || string.IsNullOrEmpty(namePart)) return null;

        System.StringComparison comparison = ignoreCase
            ? System.StringComparison.OrdinalIgnoreCase
            : System.StringComparison.Ordinal;

        foreach (Transform child in parent)
        {
            if (child.name.IndexOf(namePart, comparison) >= 0) return child;

            Transform found = FindChildContaining(child, namePart, ignoreCase);
            if (found != null) return found;
        }

        return null;
    }

    private Transform FindInSceneContaining(string namePart, bool includeInactive = true, bool ignoreCase = true)
    {
        if (string.IsNullOrEmpty(namePart)) return null;

        UnityEngine.SceneManagement.Scene activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (GameObject rootObj in activeScene.GetRootGameObjects())
        {
            if (rootObj == null) continue;
            if (!includeInactive && !rootObj.activeInHierarchy) continue;

            System.StringComparison comparison = ignoreCase
                ? System.StringComparison.OrdinalIgnoreCase
                : System.StringComparison.Ordinal;

            if (rootObj.name.IndexOf(namePart, comparison) >= 0) return rootObj.transform;

            Transform found = FindChildContaining(rootObj.transform, namePart, ignoreCase);
            if (found != null) return found;
        }

        return null;
    }

    private GoblinAI ResolveGoblinAI()
    {
        if (gurtAI != null) return gurtAI;

        // 1. Check under Player and Current(Clone) first (matches your Hierarchy)
        Transform gurt = FindChildContaining(transform, "Goblin");
        if (gurt == null && transform.parent != null)
        {
            gurt = FindChildContaining(transform.parent, "Goblin");
        }

        // 2. Fallback to anywhere in the active scene
        if (gurt == null)
        {
            gurt = FindInSceneContaining("Goblin");
        }

        if (gurt != null)
        {
            gurtAI = gurt.GetComponentInChildren<GoblinAI>(true);
        }

        // 3. Last-resort component search across the scene
        if (gurtAI == null)
        {
            gurtAI = FindAnyObjectByType<GoblinAI>(FindObjectsInactive.Include);
        }

        return gurtAI;
    }

    private Transform rootFinder()
    {
        Transform bone = FindInSceneContaining("Bone.002_endYo");
        if (bone != null)
        {
            trackTarget = bone;
            Debug.Log("Bone is now root");
            return bone;
        }
        else
        {
            Debug.Log("Bone not found in Scene");
            return ragdollRoot;
        }
    }
}