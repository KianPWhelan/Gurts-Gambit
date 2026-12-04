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
    private Vector3 targetPosition;

    private GoblinAI gurtAI;
    

    private void Awake()
    {
        gurtAI = FindAnyObjectByType(typeof(GoblinAI)) as GoblinAI;
        if (gurtAI == null)
        {
            Debug.Log("GurtAI not found");
        }
        pm = GetComponentInChildren<PlayerMovement>();

        Transform root = ragdollRoot != null ? ragdollRoot : transform;
        if (ragdollRoot == null)
        {
            Transform bone = FindChildRecursive(transform, "Bone.001");
            if (bone != null)
            {
                root = bone;
                ragdollRoot = bone;
            }
            
        }

        trackTarget = root;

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
    }

    private void Update()
    {
        if (!hasTriggeredRagdoll && pm != null && pm.IsDead)
        {
            hasTriggeredRagdoll = true;
            ActivateRagdoll();
            gurtAI.targetPlayer = null;
        }

        if (hasTriggeredRagdoll)
        {
            UpdateDeathCamera();
        }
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

        if (cmBrain != null)
        {
            cmBrain.enabled = false;
        }

        if (cmCamera != null)
        {
            cmCamera.enabled = false;
            cmCamera.transform.SetParent(null, true);
        }

       
        currentRiseOffset = 0f;
        SetRagdollComponentsEnabled(true, applyDeathPop: true);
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

    private Camera unityCam;
    private bool loggedCamMove;

    private void UpdateDeathCamera()
    {
        if (trackTarget == null)
        {
            trackTarget = ragdollRoot;
        }

        if (unityCam == null)
        {
            unityCam = cmCamera != null ? cmCamera.GetComponent<Camera>() : null;
            if (unityCam == null) unityCam = Camera.main;
        }

        Transform camTransform = unityCam != null ? unityCam.transform : (cmCamera != null ? cmCamera.transform : null);
        if (camTransform == null) return;

        currentRiseOffset = Mathf.MoveTowards(currentRiseOffset, riseHeight, riseSpeed * Time.deltaTime);

        Vector3 focusPoint = trackTarget.position;
        Vector3 desiredPos = new Vector3(focusPoint.x, focusPoint.y + currentRiseOffset, focusPoint.z);

        Vector3 currentPos = camTransform.position;
        Vector3 nextPos = new Vector3(
            Mathf.Lerp(currentPos.x, desiredPos.x, followSpeed * Time.deltaTime),
            desiredPos.y,
            Mathf.Lerp(currentPos.z, desiredPos.z, followSpeed * Time.deltaTime)
        );

        camTransform.position = nextPos;
        camTransform.LookAt(focusPoint, Vector3.forward);

        if (cmCamera != null && cmCamera.transform != camTransform)
        {
            cmCamera.transform.SetPositionAndRotation(nextPos, camTransform.rotation);
        }

        if (!loggedCamMove)
        {
            loggedCamMove = true;
            Debug.Log($"[DeathCam] Moving '{camTransform.name}' from {currentPos} toward {nextPos}, target='{trackTarget.name}' at {focusPoint}");
        }
    }

    private Transform FindChildRecursive(Transform parent, string targetName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == targetName) return child;
            Transform found = FindChildRecursive(child, targetName);
            if (found != null) return found;
        }
        return null;
    }
}