using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;


public class ThirdPersonCam : MonoBehaviour
{
    [Header("References")] public Transform orientation;
    public Transform player;
    public Transform playerObj;
    public Rigidbody rb;

    [SerializeField] private CinemachineCamera thirdPersonCamera;
    [Header("Odyssey Camera Rig")]
    [SerializeField] private bool useOdysseyCamera = true;
    private OdysseyCameraRig odysseyRig;
    private CinemachineOrbitalFollow orbitalFollow;
    private CinemachineDecollider decollider;
    private CinemachineRotationComposer rotationComposer;
    private CinemachineInputAxisController axisController;
    private PlayerMovement playerMovement;

    [Header("Center Camera")]
    [SerializeField] private float centerSmoothTime = 0.09f;
    private bool isCenteringCamera;
    private float targetHorizontalAngle;
    private float targetVerticalAngle;
    private float centerVelH;
    private float centerVelV;
    
    private float walkRadiusTop = 6f;
    private float walkRadiusCenter = 4.5f;
    private float walkRadiusBottom = 3.5f;

    private float mwheelSphereOrbitmax;
    private float mwheelSphereOrbitmin;


    public float rotSpeed;

    public Transform combatLookat;

    public CameraType camType;

    public enum CameraType
    {
        Basic,
        Combat
    }

    
    private void Awake()
    {
        // 1. Get the master container (Player&Cam)
        Transform masterContainer = transform.parent;

        if (masterContainer != null)
        {
            // 2. Find the child object explicitly named "Player"
            Transform playerSibling = masterContainer.Find("Player");

            if (playerSibling != null)
            {
                // Set the main player reference
                if (player == null) player = playerSibling;

                // Set the Rigidbody
                if (rb == null) rb = playerSibling.GetComponent<Rigidbody>();

                // Find "PlayerObj" inside the Player child container
                if (playerObj == null) playerObj = playerSibling.Find("PlayerObj");

                // Find "Orientation" inside the Player child container
                if (orientation == null) orientation = playerSibling.Find("Orientation");

                // Find "CombatLookat" inside the Player child container
                if (combatLookat == null) combatLookat = playerSibling.Find("CombatLookat");
            }
        }

        // Fallback: If your prefab structure is slightly deeper, search the whole local tree
        if (rb == null) rb = transform.root.GetComponentInChildren<Rigidbody>();
        if (player == null && rb != null) player = rb.transform;
        if (orientation == null && player != null) orientation = player.Find("Orientation");
        if (playerObj == null && player != null) playerObj = player.Find("PlayerObj");
        if (combatLookat == null && player != null) combatLookat = player.Find("CombatLookat");
    }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        CacheCameraPipelineComponents();

        if (useOdysseyCamera)
        {
            EnsureOdysseyRig();
            SetLegacyCinemachineComponentsEnabled(false);
            if (odysseyRig != null)
            {
                odysseyRig.enabled = true;
                odysseyRig.SetExternalControl(!enabled);
            }
            return;
        }

        if (orbitalFollow != null)
        {
            orbitalFollow.Radius = 5f;
            mwheelSphereOrbitmax = orbitalFollow.Radius + 2f;
            mwheelSphereOrbitmin = orbitalFollow.Radius - 2f;
        }

        if (axisController != null)
        {
            axisController.ReadControlValueOverride = ReadCameraLookAxis;
        }
    }

    private void OnEnable()
    {
        CacheCameraPipelineComponents();

        if (useOdysseyCamera)
        {
            EnsureOdysseyRig();
            SetLegacyCinemachineComponentsEnabled(false);
            if (odysseyRig != null)
            {
                odysseyRig.enabled = true;
                odysseyRig.SetExternalControl(false);
            }
            return;
        }

        if (axisController != null)
        {
            axisController.ReadControlValueOverride = ReadCameraLookAxis;
        }
    }

    private void CacheCameraPipelineComponents()
    {
        if (thirdPersonCamera == null)
        {
            thirdPersonCamera = GetComponent<CinemachineCamera>();
        }

        if (thirdPersonCamera != null)
        {
            if (orbitalFollow == null) orbitalFollow = thirdPersonCamera.GetComponent<CinemachineOrbitalFollow>();
            if (decollider == null) decollider = thirdPersonCamera.GetComponent<CinemachineDecollider>();
            if (rotationComposer == null) rotationComposer = thirdPersonCamera.GetComponent<CinemachineRotationComposer>();
            if (axisController == null) axisController = thirdPersonCamera.GetComponent<CinemachineInputAxisController>();
        }

        if (playerMovement == null)
        {
            playerMovement = player != null ? player.GetComponent<PlayerMovement>() : null;
            if (playerMovement == null)
            {
                playerMovement = transform.root.GetComponentInChildren<PlayerMovement>();
            }
        }
    }

    private void OnDisable()
    {
        if (odysseyRig != null)
        {
            odysseyRig.SetExternalControl(true);
        }

        if (axisController != null && axisController.ReadControlValueOverride == ReadCameraLookAxis)
        {
            axisController.ReadControlValueOverride = null;
        }
    }

    private void EnsureOdysseyRig()
    {
        if (odysseyRig == null)
        {
            odysseyRig = GetComponent<OdysseyCameraRig>();
            if (odysseyRig == null)
            {
                odysseyRig = gameObject.AddComponent<OdysseyCameraRig>();
            }
        }

        Transform modelRef = (playerMovement != null && playerMovement.playerModel != null)
            ? playerMovement.playerModel
            : playerObj;

        odysseyRig.ConfigureTargets(player, modelRef, orientation, thirdPersonCamera);
    }

    private void SetLegacyCinemachineComponentsEnabled(bool active)
    {
        if (axisController != null) axisController.enabled = active;
        if (rotationComposer != null) rotationComposer.enabled = active;
        if (decollider != null) decollider.enabled = active;
        if (orbitalFollow != null) orbitalFollow.enabled = active;
    }

    private float ReadCameraLookAxis(
        InputAction action,
        IInputAxisOwner.AxisDescriptor.Hints hint,
        UnityEngine.Object context,
        CinemachineInputAxisController.Reader.ControlValueReader defaultReader)
    {
        if (isCenteringCamera) return 0f;
        float value = defaultReader != null ? defaultReader(action, hint, context, null) : 0f;
        return value * SettingsMenu.CameraSensitivity;
    }

    private void UpdateCenterCamera()
    {
        if (orbitalFollow == null || Time.timeScale <= 0f) return;

        bool canMove = playerMovement == null || playerMovement.movementEnabled;
        if (canMove && GameInput.WasCenterCameraPressedThisFrame())
        {
            Transform facingTransform = (playerMovement != null && playerMovement.playerModel != null)
                ? playerMovement.playerModel
                : (playerObj != null ? playerObj : player);

            if (facingTransform != null)
            {
                Vector3 fwd = facingTransform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f)
                {
                    fwd.Normalize();
                    targetHorizontalAngle = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                    targetVerticalAngle = orbitalFollow.VerticalAxis.Center;
                    centerVelH = 0f;
                    centerVelV = 0f;
                    isCenteringCamera = true;
                }
            }
        }

        if (!isCenteringCamera) return;

        // Cancel centering immediately if the player manually moves the camera.
        if (GameInput.ReadLookStick().sqrMagnitude > 0.04f || GameInput.ReadMouseDelta().sqrMagnitude > 4f)
        {
            isCenteringCamera = false;
            return;
        }

        float nextH = Mathf.SmoothDampAngle(
            orbitalFollow.HorizontalAxis.Value,
            targetHorizontalAngle,
            ref centerVelH,
            centerSmoothTime,
            900f);
        float nextV = Mathf.SmoothDamp(
            orbitalFollow.VerticalAxis.Value,
            targetVerticalAngle,
            ref centerVelV,
            centerSmoothTime,
            450f);

        orbitalFollow.HorizontalAxis.Value = orbitalFollow.HorizontalAxis.ClampValue(nextH);
        orbitalFollow.VerticalAxis.Value = orbitalFollow.VerticalAxis.ClampValue(nextV);

        if (Mathf.Abs(Mathf.DeltaAngle(orbitalFollow.HorizontalAxis.Value, targetHorizontalAngle)) < 0.5f &&
            Mathf.Abs(orbitalFollow.VerticalAxis.Value - targetVerticalAngle) < 0.5f)
        {
            orbitalFollow.HorizontalAxis.Value = orbitalFollow.HorizontalAxis.ClampValue(targetHorizontalAngle);
            orbitalFollow.VerticalAxis.Value = orbitalFollow.VerticalAxis.ClampValue(targetVerticalAngle);
            isCenteringCamera = false;
        }
    }

    private void Update()
    {
        if (useOdysseyCamera)
        {
            if (odysseyRig != null && odysseyRig.HasPlayerControl)
            {
                SetLegacyCinemachineComponentsEnabled(false);
            }
            return;
        }

        UpdateCenterCamera();

        Vector3 viewDir = player.position - new Vector3(transform.position.x, player.position.y, transform.position.z);
        orientation.forward = viewDir.normalized;

        decollider.CameraRadius = orbitalFollow.Radius;

        Vector2 moveInput = GameInput.ReadMove();
        float horizontal = moveInput.x;
        float vertical = moveInput.y;

        float mwheel = GameInput.ReadScrollWheel();


        if (camType == CameraType.Basic)
        {
            if (orbitalFollow.OrbitStyle == CinemachineOrbitalFollow.OrbitStyles.Sphere)
            {
                if (mwheel < 0f)
                {
                    orbitalFollow.Radius += 0.3f;
                    if (orbitalFollow.Radius >= mwheelSphereOrbitmax)
                    {
                        orbitalFollow.Radius = mwheelSphereOrbitmax;
                    }
                }
                else if (mwheel > 0f)
                {
                    orbitalFollow.Radius -= 0.3f;
                    if (orbitalFollow.Radius <= mwheelSphereOrbitmin)
                    {
                        orbitalFollow.Radius = mwheelSphereOrbitmin;
                    }
                }
            }
            else
            {
                Vector3 inputDir = orientation.forward * vertical + orientation.right * horizontal;

                if (inputDir != Vector3.zero)
                {
                    playerObj.forward =
                        Vector3.Slerp(playerObj.forward, inputDir.normalized, rotSpeed * Time.deltaTime);

                }

                if (mwheel < 0f)
                {

                    float mwheelTopR = walkRadiusTop + 2.5f;
                    float mwheelBottomR = walkRadiusBottom + 0.5f;
                    float mwheelCenterR = walkRadiusCenter + 3f;



                    orbitalFollow.Orbits.Top.Radius += 0.1f;
                    orbitalFollow.Orbits.Center.Radius += 0.1f;
                    orbitalFollow.Orbits.Bottom.Radius += 0.1f;
                    if (orbitalFollow.Orbits.Top.Radius >= mwheelTopR)
                    {
                        orbitalFollow.Orbits.Top.Radius = mwheelTopR;
                    }

                    if (orbitalFollow.Orbits.Bottom.Radius >= mwheelBottomR)
                    {
                        orbitalFollow.Orbits.Bottom.Radius = mwheelBottomR;
                    }

                    if (orbitalFollow.Orbits.Center.Radius >= mwheelCenterR)
                    {
                        orbitalFollow.Orbits.Center.Radius = mwheelCenterR;
                    }
                }
                else if (mwheel > 0f)
                {

                    orbitalFollow.Orbits.Top.Radius -= 0.1f;
                    orbitalFollow.Orbits.Center.Radius -= 0.1f;
                    orbitalFollow.Orbits.Bottom.Radius -= 0.1f;
                    if (orbitalFollow.Orbits.Top.Radius <= walkRadiusTop)
                    {
                        orbitalFollow.Orbits.Top.Radius = walkRadiusTop;
                    }

                    if (orbitalFollow.Orbits.Bottom.Radius <= walkRadiusBottom)
                    {
                        orbitalFollow.Orbits.Bottom.Radius = walkRadiusBottom;
                    }

                    if (orbitalFollow.Orbits.Top.Radius <= walkRadiusCenter)
                    {
                        orbitalFollow.Orbits.Center.Radius = walkRadiusCenter;
                    }
                    else if (camType == CameraType.Combat)
                    {
                        Vector3 combatDir = combatLookat.position -
                                            new Vector3(transform.position.x, combatLookat.position.y,
                                                transform.position.z);
                        orientation.forward = combatDir.normalized;

                        playerObj.forward = combatDir.normalized;



                        float targetTopR = walkRadiusTop + 1.5f;
                        float targetCenterR = walkRadiusCenter + 1.75f;
                        float targetBottomR = walkRadiusBottom - 0.5f;

                        //Scroll Wheel Max Distances

                        float transitionSpeed = 5.0f;


                        if (GameInput.IsSprintHeld())
                        {

                            orbitalFollow.Orbits.Top.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Top.Radius,
                                targetTopR,
                                transitionSpeed * Time.deltaTime);
                            orbitalFollow.Orbits.Center.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Center.Radius,
                                targetCenterR, transitionSpeed * Time.deltaTime);
                            orbitalFollow.Orbits.Bottom.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Bottom.Radius,
                                targetBottomR, transitionSpeed * Time.deltaTime);


                        }
                        else
                        {
                            orbitalFollow.Orbits.Top.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Top.Radius,
                                walkRadiusTop,
                                transitionSpeed * Time.deltaTime);
                            orbitalFollow.Orbits.Center.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Center.Radius,
                                walkRadiusCenter, transitionSpeed * Time.deltaTime);
                            orbitalFollow.Orbits.Bottom.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Bottom.Radius,
                                walkRadiusBottom, transitionSpeed * Time.deltaTime);


                        }
                    }
                }
            }
        }
        
    }
}
    

