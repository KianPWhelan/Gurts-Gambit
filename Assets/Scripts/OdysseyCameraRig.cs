using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Super Mario Odyssey-inspired multi-layered predictive 3D platformer camera rig.
/// Supports device-aware Mouse (raw delta) vs Gamepad (damped stick + radial deadzone + lateral auto-assist)
/// across Keyboard+Mouse, Xbox One/Series, PlayStation DualSense, and Nintendo Switch Pro controllers,
/// jump-Y vertical decoupling, dual-layer OccludableProp silhouette vs WorldBounds collision,
/// pitch-driven boom/pivot curves, CameraHintVolume blending, and zero-pop external camera handoffs.
/// </summary>
[DefaultExecutionOrder(-50)]
public class OdysseyCameraRig : MonoBehaviour
{
    [Header("Targets & External References")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform playerModel;
    [SerializeField] private Transform orientation;
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private CinemachineCamera cinemachineCamera;
    [SerializeField] private Camera mainCamera;

    [Tooltip("Optional PlayerInput/InputActionAsset Look action reference; Player/Look bindings are respected without modification.")]
    [SerializeField] private InputActionReference externalLookAction;

    [Header("Core Camera Metrics (Humanoid 1.8m - 2.0m)")]
    [Range(45f, 50f)]
    [SerializeField] private float verticalFov = 48f;

    [Range(7.0f, 8.5f)]
    [SerializeField] private float defaultBoomDistance = 7.5f;

    [Tooltip("Neutral downward pitch angle in degrees (+15 to +20 deg).")]
    [Range(10f, 25f)]
    [SerializeField] private float neutralPitchAngle = 17.5f;

    [Range(-45f, -35f)]
    [SerializeField] private float minPitchAngle = -42f;

    [Range(65f, 75f)]
    [SerializeField] private float maxPitchAngle = 70f;

    [Tooltip("Vertical target anchor height above player's feet at neutral.")]
    [SerializeField] private float neutralVerticalOffset = 1.2f;

    [Tooltip("Horizontal shoulder offset applied when looking sharply upward so the player doesn't block upper view.")]
    [SerializeField] private float upwardShoulderOffset = 0.6f;

    [Tooltip("Maximum forward anchor shift when pitched sharply downward to frame upcoming platform jumps.")]
    [SerializeField] private float maxDownwardForwardPivotOffset = 0.85f;

    [Header("Pitch-to-Distance & Pivot Curves")]
    [Tooltip("Normalized pitch [0 = minPitchAngle (-42°), 1 = maxPitchAngle (+70°)] -> Boom Distance (m).")]
    [SerializeField] private AnimationCurve pitchToDistanceCurve = new AnimationCurve(
        new Keyframe(0f, 4.0f),
        new Keyframe(0.53125f, 7.5f),
        new Keyframe(1f, 12.0f)
    );

    [Tooltip("Normalized pitch [0..1] -> Forward anchor offset multiplier [0..1].")]
    [SerializeField] private AnimationCurve pitchToForwardPivotCurve = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.53f, 0f),
        new Keyframe(1f, 1f)
    );

    [Tooltip("Normalized pitch [0..1] -> Upward shoulder offset weight [1 looking up -> 0 neutral/down].")]
    [SerializeField] private AnimationCurve pitchToShoulderWeightCurve = new AnimationCurve(
        new Keyframe(0f, 1f),
        new Keyframe(0.45f, 0f),
        new Keyframe(1f, 0f)
    );

    [Header("Device-Aware Input Pipeline")]
    [Tooltip("Direct pointer delta multiplier for Mouse (scales alongside SettingsMenu.CameraSensitivity).")]
    [SerializeField] private float mouseSensitivity = 0.13f;

    [Tooltip("Minimal damping for Mouse aim (0.01s - 0.02s) so aiming feels 1:1 without floatiness.")]
    [Range(0.005f, 0.03f)]
    [SerializeField] private float mouseDamping = 0.014f;

    [Tooltip("Gamepad yaw speed in deg/sec at full stick deflection (scales alongside SettingsMenu.CameraSensitivity).")]
    [SerializeField] private float gamepadYawSpeed = 135f;

    [Tooltip("Gamepad pitch speed in deg/sec at full stick deflection (scales alongside SettingsMenu.CameraSensitivity).")]
    [SerializeField] private float gamepadPitchSpeed = 95f;

    [Tooltip("Gamepad rotational inertia damping (seconds) for organic, weighted camera sweeps.")]
    [Range(0.03f, 0.16f)]
    [SerializeField] private float gamepadRotationalDamping = 0.08f;

    [Tooltip("Radial dead-zone for Gamepad right-stick across Xbox, DualSense, and Switch Pro.")]
    [Range(0.05f, 0.35f)]
    [SerializeField] private float gamepadRadialDeadzone = 0.15f;

    [SerializeField] private bool invertY = false;

    [Header("Camera Centering (Recenter)")]
    [Range(0.25f, 0.35f)]
    [SerializeField] private float recenterDuration = 0.30f;

    [SerializeField] private bool easePitchTowardNeutralOnRecenter = true;

    [Header("Module A: Jump-Y Vertical Decoupling")]
    [Tooltip("Vertical jump window (m) above lastGroundedY before airborne upward tracking begins.")]
    [Range(2.5f, 3.5f)]
    [SerializeField] private float jumpDeadZoneHeight = 3.0f;

    [Tooltip("Distance below lastGroundedY before falling vertical tracking releases the lock.")]
    [SerializeField] private float fallThreshold = 1.4f;

    [SerializeField] private float upwardAirSmoothTime = 0.13f;
    [Tooltip("Faster vertical smooth time engaged during trampoline / high-momentum upward launches.")]
    [SerializeField] private float fastUpwardAirSmoothTime = 0.06f;
    [Tooltip("Vertical velocity (m/s) above which the camera tracks upward launches aggressively.")]
    [SerializeField] private float upwardVelocityFastThreshold = 8.5f;
    [SerializeField] private float fallTrackSmoothTime = 0.15f;

    [Range(0.20f, 0.30f)]
    [SerializeField] private float landingEaseSmoothTime = 0.25f;

    [SerializeField] private float groundProbeDistance = 0.28f;

    [Header("Module B: Dual-Layer Obstruction Handling")]
    [Tooltip("Layer mask for thin/dynamic obstacles (trees, pillars, fences) that trigger player silhouette instead of pulling boom in.")]
    [SerializeField] private LayerMask occludablePropMask;

    [Tooltip("Layer mask for solid world geometry (WorldBounds, walls, floors) that collides cleanly with the boom.")]
    [SerializeField] private LayerMask worldCollisionMask;

    [SerializeField] private float collisionSphereRadius = 0.35f;
    [SerializeField] private float collisionPullInSmoothTime = 0.05f;
    [SerializeField] private float collisionPullOutSmoothTime = 0.35f;
    [SerializeField] private Color silhouetteColor = new Color(0.16f, 0.68f, 1.0f, 0.58f);

    [Header("Module D: Lateral Auto-Rotation (Gamepad Only)")]
    [Range(1.2f, 1.5f)]
    [SerializeField] private float autoFollowDelay = 1.35f;

    [Range(15f, 25f)]
    [SerializeField] private float autoFollowDegreesPerSecond = 20f;

    [SerializeField] private float autoFollowLateralDotThreshold = 0.7f;
    [SerializeField] private float autoFollowDisablePitchThreshold = 45f;

    [Header("External Control & Zero-Pop Transitions")]
    [Range(0.30f, 0.50f)]
    [SerializeField] private float externalResumeBlendDuration = 0.38f;

    [Header("Multi-Device Camera Zoom")]
    [SerializeField] private bool enableCameraZoom = true;
    [Tooltip("Initial zoom offset (m) at the start of a fresh run so the camera begins slightly zoomed out.")]
    [SerializeField] private float defaultInitialZoomOffset = 1.25f;
    [Tooltip("Meters zoomed per mouse scroll wheel notch (scroll up = closer, down = farther).")]
    [SerializeField] private float mouseWheelZoomStep = 1.65f;
    [Tooltip("Zoom sensitivity per pixel of mouse Y movement while holding the Camera Zoom key/button.")]
    [SerializeField] private float mouseHoldZoomSensitivity = 0.022f;
    [Tooltip("Analog zoom speed (m/sec) while holding Camera Zoom + pushing Right Stick Up/Down on controllers.")]
    [SerializeField] private float gamepadAnalogZoomSpeed = 13.0f;
    [SerializeField] private float minZoomOffset = -3.0f;
    [SerializeField] private float maxZoomOffset = 5.5f;
    [SerializeField] private float minZoomedBoomDistance = 2.2f;
    [SerializeField] private float maxZoomedBoomDistance = 16.5f;
    [SerializeField] private float zoomSmoothTime = 0.025f;
    [SerializeField] private float[] gamepadZoomCyclePresets = { 1.25f, -1.5f, 4.2f };

    [Header("Near-Camera Player Translucency")]
    [SerializeField] private bool enableNearCameraTranslucency = true;
    [SerializeField] private Shader playerTranslucentShader;
    [SerializeField] private float nearFadeStartDistance = 2.6f;
    [SerializeField] private float nearFadeEndDistance = 1.0f;
    [Range(0.08f, 0.85f)]
    [SerializeField] private float minNearFadeAlpha = 0.22f;

    // Cross-floor zoom persistence (scoped to current run; reset when starting a fresh run from Main Menu)
    private static float? persistedRunZoomOffset;
    private static int persistedRunZoomPresetIndex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetZoomStatics()
    {
        persistedRunZoomOffset = null;
        persistedRunZoomPresetIndex = 0;
    }

    public static void ResetPersistedZoom()
    {
        persistedRunZoomOffset = null;
        persistedRunZoomPresetIndex = 0;
    }

    // Authority & external sync state
    private bool externalControlActive;
    private bool wasUnderPlayerControl = true;
    private CinemachineBrain cinemachineBrain;
    private InputAction resolvedLookAction;
    private Transform cachedPlayerRoot;

    // Spherical coordinates (target vs smoothed)
    private float targetYaw;
    private float targetPitch;
    private float currentYaw;
    private float currentPitch;
    private float yawVelocity;
    private float pitchVelocity;

    // Input device tracking (kept local to look input so mouse never battles gamepad auto-assist)
    private bool lastLookUsedGamepad;
    private float lateralSustainedTimer;

    // Recenter tween state
    private bool isRecentering;
    private float recenterElapsed;
    private float recenterStartYaw;
    private float recenterGoalYaw;
    private float recenterStartPitch;
    private float recenterGoalPitch;

    // Jump-Y decoupling state
    private float lastGroundedY;
    private float currentAnchorY;
    private float anchorYVelocity;
    private float previousPlayerY;
    private bool wasGroundedLastFrame;
    private float landingEaseRemaining;

    // Collision & zoom smoothing
    private float currentBoomLength;
    private float boomLengthVelocity;
    private float targetZoomOffset;
    private float currentZoomOffset;
    private float zoomOffsetVelocity;
    private int gamepadZoomPresetIndex;
    private bool blockPitchForGamepadZoomHold;

    // External resume blend state
    private bool isBlendingFromExternal;
    private float externalBlendElapsed;
    private Vector3 externalResumeStartPos;
    private Quaternion externalResumeStartRot;
    private float externalResumeStartFov;

    // Reusable buffers to avoid GC allocations
    private readonly RaycastHit[] raycastBuffer = new RaycastHit[24];
    private bool renderersRegistered;

    // Near-camera translucency swap cache (safe for opaque VertexWarp shader + PlayerDamageFlash)
    private class TranslucentTarget
    {
        public Renderer renderer;
        public Material[] originalMaterials;
        public Material[] translucentMaterials;
    }
    private readonly System.Collections.Generic.List<TranslucentTarget> translucentTargets = new System.Collections.Generic.List<TranslucentTarget>();
    private bool nearFadeBuilt;
    private bool isPlayerCurrentlyFaded;
    private Shader cachedTranslucentShader;
    private static readonly int FadeAlphaShaderId = Shader.PropertyToID("_FadeAlpha");
    private static readonly int TranslucentBaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int TranslucentBaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int TranslucentColorId = Shader.PropertyToID("_Color");

    public bool HasPlayerControl { get; private set; } = true;

    public void ConfigureTargets(
        Transform playerTransform,
        Transform playerVisualModel,
        Transform orientationTransform,
        CinemachineCamera cmCam)
    {
        if (playerTransform != null) player = playerTransform;
        if (playerVisualModel != null) playerModel = playerVisualModel;
        if (orientationTransform != null) orientation = orientationTransform;
        if (cmCam != null) cinemachineCamera = cmCam;

        CacheSceneReferences();
        RegisterPlayerRenderersForSilhouette();
    }

    public void SetExternalControl(bool active)
    {
        if (externalControlActive == active) return;
        externalControlActive = active;

        if (active)
        {
            PlayerSilhouetteRenderFeature.SetSilhouetteActive(false);
        }
    }

    private void Awake()
    {
        InitializeDefaultLayerMasksIfNeeded();
        CacheSceneReferences();
        InitializeSphericalStateFromPlayer();
        RegisterPlayerRenderersForSilhouette();
    }

    private void Reset()
    {
        InitializeDefaultLayerMasksIfNeeded();
        ApplyRecommendedPitchCurve();
    }

    private void OnValidate()
    {
        if (maxPitchAngle <= minPitchAngle + 5f)
        {
            maxPitchAngle = minPitchAngle + 5f;
        }
        neutralPitchAngle = Mathf.Clamp(neutralPitchAngle, minPitchAngle, maxPitchAngle);
    }

    private void OnEnable()
    {
        CacheSceneReferences();
        RegisterPlayerRenderersForSilhouette();
        SyncStateFromActiveCamera();
    }

    private void OnDisable()
    {
        PlayerSilhouetteRenderFeature.SetSilhouetteActive(false);
        RestoreOriginalPlayerMaterials();
    }

    private void OnDestroy()
    {
        RestoreOriginalPlayerMaterials();
        for (int i = 0; i < translucentTargets.Count; i++)
        {
            TranslucentTarget target = translucentTargets[i];
            if (target?.translucentMaterials == null) continue;
            for (int m = 0; m < target.translucentMaterials.Length; m++)
            {
                if (target.translucentMaterials[m] != null) Destroy(target.translucentMaterials[m]);
            }
        }
        translucentTargets.Clear();
    }

    private void LateUpdate()
    {
        if (player == null)
        {
            CacheSceneReferences();
            if (player == null) return;
        }

        if (!renderersRegistered)
        {
            RegisterPlayerRenderersForSilhouette();
        }

        bool computedPlayerControl = ComputeShouldHavePlayerControl();
        HasPlayerControl = computedPlayerControl;

        if (!HasPlayerControl)
        {
            if (wasUnderPlayerControl)
            {
                wasUnderPlayerControl = false;
                isRecentering = false;
                isBlendingFromExternal = false;
                PlayerSilhouetteRenderFeature.SetSilhouetteActive(false);
                RestoreOriginalPlayerMaterials();
            }

            SyncInBackgroundDuringExternalControl();
            return;
        }

        // Transitioning back from cutscene / card-selection / external virtual camera -> Odyssey rig
        if (!wasUnderPlayerControl)
        {
            wasUnderPlayerControl = true;
            BeginExternalResumeBlend();
        }

        float dt = Time.deltaTime;
        if (dt <= 0f)
        {
            UpdateOrientationTransform();
            return;
        }

        // 1. Evaluate active CameraHintVolume(s) around the player
        CameraHintVolume.EvaluateAtPoint(player.position, out CameraHintVolume.HintSample hint);

        // 2. Process device-aware Zoom, Look & Recenter input
        ProcessZoomInput(dt);
        ProcessLookAndRecenterInput(dt, in hint);

        // 3. Apply pitch limits (HintVolume clamp if active, otherwise core limits)
        float activeMinPitch = hint.clampPitch ? Mathf.Max(minPitchAngle, hint.minPitch) : minPitchAngle;
        float activeMaxPitch = hint.clampPitch ? Mathf.Min(maxPitchAngle, hint.maxPitch) : maxPitchAngle;
        if (activeMaxPitch < activeMinPitch) activeMaxPitch = activeMinPitch;

        targetPitch = Mathf.Clamp(targetPitch, activeMinPitch, activeMaxPitch);
        currentPitch = Mathf.Clamp(currentPitch, activeMinPitch, activeMaxPitch);

        // 4. Module A: Ground-Relative Jump-Y Decoupling
        UpdateJumpYDecoupledAnchor(dt);

        // 5. Module C: Pitch-to-Distance, Forward Pivot & Shoulder Offset
        float normalizedPitch = Mathf.InverseLerp(minPitchAngle, maxPitchAngle, currentPitch);
        float desiredBoom = EvaluateBoomDistance(normalizedPitch, in hint);
        float forwardPivotShift = pitchToForwardPivotCurve.Evaluate(normalizedPitch) * maxDownwardForwardPivotOffset;
        float shoulderWeight = pitchToShoulderWeightCurve.Evaluate(normalizedPitch);
        float shoulderSide = hint.overrideShoulderSide ? hint.shoulderSideMultiplier : 1f;
        float shoulderShift = shoulderWeight * upwardShoulderOffset * shoulderSide;

        Quaternion lookRotation = Quaternion.Euler(currentPitch, currentYaw, 0f);
        Vector3 camForwardHoriz = Vector3.ProjectOnPlane(lookRotation * Vector3.forward, Vector3.up);
        if (camForwardHoriz.sqrMagnitude < 0.0001f) camForwardHoriz = Vector3.forward;
        camForwardHoriz.Normalize();
        Vector3 camRight = lookRotation * Vector3.right;

        Vector3 pivotPos = new Vector3(player.position.x, currentAnchorY + neutralVerticalOffset, player.position.z);
        pivotPos += camForwardHoriz * forwardPivotShift;
        pivotPos += camRight * shoulderShift;

        // 6. Module B (Solid Geometry): SphereCast Collision with Rapid Pull-In & Damped Pull-Out
        Vector3 desiredDir = lookRotation * -Vector3.forward;
        float resolvedBoom = ResolveWorldCollisionBoom(pivotPos, desiredDir, desiredBoom, dt);

        Vector3 targetWorldPos = pivotPos + desiredDir * resolvedBoom;
        Quaternion targetWorldRot = lookRotation;
        float targetFov = verticalFov;

        // Zero-pop blend from external camera if resuming
        if (isBlendingFromExternal)
        {
            externalBlendElapsed += dt;
            float u = Mathf.Clamp01(externalBlendElapsed / Mathf.Max(0.05f, externalResumeBlendDuration));
            float eased = 1f - Mathf.Pow(1f - u, 3f);

            targetWorldPos = Vector3.Lerp(externalResumeStartPos, targetWorldPos, eased);
            targetWorldRot = Quaternion.Slerp(externalResumeStartRot, targetWorldRot, eased);
            targetFov = Mathf.Lerp(externalResumeStartFov, verticalFov, eased);

            if (u >= 1f)
            {
                isBlendingFromExternal = false;
            }
        }

        transform.SetPositionAndRotation(targetWorldPos, targetWorldRot);
        ApplyFov(targetFov);

        // 7. Module B (Thin/Dynamic Props): Activate Player Silhouette when OccludableProp blocks sightline
        UpdateOccludablePropSilhouette(targetWorldPos);

        // 7b. Near-camera wall-squeeze translucency so player stays visible through Yo when camera compresses close
        UpdateNearCameraPlayerTranslucency(targetWorldPos);

        // 8. Sync PlayerMovement orientation vector for camera-relative locomotion
        UpdateOrientationTransform();
    }

    private void ProcessLookAndRecenterInput(float dt, in CameraHintVolume.HintSample hint)
    {
        float menuSensitivity = SettingsMenu.CameraSensitivity;
        // SettingsMenu.CameraSensitivity defaults to 1.6f; normalize factor cleanly around 1.6 so default slider feels balanced.
        float sensScale = Mathf.Max(0.05f, menuSensitivity / 1.6f);

        GameInput.ReadSeparatedLook(
            resolvedLookAction,
            gamepadRadialDeadzone,
            out Vector2 mouseDelta,
            out Vector2 stickVel,
            out InputDevice activeLookDevice);

        bool hasMouseInput = mouseDelta.sqrMagnitude > 0.0001f;
        bool hasGamepadStickInput = stickVel.sqrMagnitude > 0.0001f;

        if (hasMouseInput)
        {
            lastLookUsedGamepad = false;
            lateralSustainedTimer = 0f;
        }
        else if (hasGamepadStickInput)
        {
            lastLookUsedGamepad = true;
            lateralSustainedTimer = 0f;
        }
        else if (GameInput.LastUsedGamepad)
        {
            // Keep gamepad tracking active when controller is the most recently used device overall
            lastLookUsedGamepad = true;
        }
        else if (activeLookDevice is Mouse)
        {
            lastLookUsedGamepad = false;
        }

        // Instant manual interrupt on Recenter if user deflects stick past deadzone or moves mouse
        if (isRecentering && (hasMouseInput || hasGamepadStickInput))
        {
            isRecentering = false;
            targetYaw = currentYaw;
            targetPitch = currentPitch;
        }

        // Check Camera Center / Recenter button across KBM, Xbox, DualSense, Switch Pro
        if (!isRecentering && GameInput.WasCenterCameraPressedThisFrame())
        {
            BeginRecenter();
        }

        if (isRecentering)
        {
            recenterElapsed += dt;
            float t = Mathf.Clamp01(recenterElapsed / Mathf.Max(0.05f, recenterDuration));
            float easeOut = 1f - Mathf.Pow(1f - t, 3f);

            currentYaw = Mathf.LerpAngle(recenterStartYaw, recenterGoalYaw, easeOut);
            targetYaw = currentYaw;
            yawVelocity = 0f;

            if (easePitchTowardNeutralOnRecenter)
            {
                currentPitch = Mathf.Lerp(recenterStartPitch, recenterGoalPitch, easeOut);
                targetPitch = currentPitch;
                pitchVelocity = 0f;
            }

            if (t >= 1f)
            {
                isRecentering = false;
            }
            return;
        }

        float ySign = invertY ? 1f : -1f;

        if (hasMouseInput)
        {
            // Mouse uses raw pointer delta directly (never multiplied by Time.deltaTime again!)
            targetYaw += mouseDelta.x * mouseSensitivity * sensScale;
            if (!blockPitchForGamepadZoomHold)
            {
                targetPitch += mouseDelta.y * mouseSensitivity * sensScale * ySign;
            }

            currentYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw, ref yawVelocity, mouseDamping);
            currentPitch = Mathf.SmoothDamp(currentPitch, targetPitch, ref pitchVelocity, mouseDamping);
        }
        else if (hasGamepadStickInput)
        {
            // Gamepad uses normalized velocity * speed * dt with weighted Odyssey damping
            targetYaw += stickVel.x * gamepadYawSpeed * sensScale * dt;
            if (!blockPitchForGamepadZoomHold)
            {
                targetPitch += stickVel.y * gamepadPitchSpeed * sensScale * ySign * dt;
            }

            currentYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw, ref yawVelocity, gamepadRotationalDamping);
            currentPitch = Mathf.SmoothDamp(currentPitch, targetPitch, ref pitchVelocity, gamepadRotationalDamping);
        }
        else
        {
            // Module D: Subtle Lateral Auto-Rotation (Gamepad only) & HintVolume soft yaw steer
            ApplyAutoAssistAndVolumeBias(dt, in hint);

            float activeDamp = lastLookUsedGamepad ? gamepadRotationalDamping : mouseDamping;
            currentYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw, ref yawVelocity, activeDamp);
            currentPitch = Mathf.SmoothDamp(currentPitch, targetPitch, ref pitchVelocity, activeDamp);
        }
    }

    private void ProcessZoomInput(float dt)
    {
        if (!enableCameraZoom)
        {
            blockPitchForGamepadZoomHold = false;
            targetZoomOffset = 0f;
            currentZoomOffset = 0f;
            return;
        }

        float zoomDelta = GameInput.ReadCameraZoomDelta(
            mouseWheelZoomStep,
            gamepadAnalogZoomSpeed,
            mouseHoldZoomSensitivity,
            dt,
            out blockPitchForGamepadZoomHold,
            out bool cyclePressed);

        if (Mathf.Abs(zoomDelta) > 0.0001f)
        {
            targetZoomOffset = Mathf.Clamp(targetZoomOffset + zoomDelta, minZoomOffset, maxZoomOffset);
            persistedRunZoomOffset = targetZoomOffset;
            persistedRunZoomPresetIndex = gamepadZoomPresetIndex;
        }
        else if (cyclePressed && gamepadZoomCyclePresets != null && gamepadZoomCyclePresets.Length > 0)
        {
            gamepadZoomPresetIndex = (gamepadZoomPresetIndex + 1) % gamepadZoomCyclePresets.Length;
            targetZoomOffset = Mathf.Clamp(gamepadZoomCyclePresets[gamepadZoomPresetIndex], minZoomOffset, maxZoomOffset);
            persistedRunZoomOffset = targetZoomOffset;
            persistedRunZoomPresetIndex = gamepadZoomPresetIndex;
        }

        currentZoomOffset = Mathf.SmoothDamp(currentZoomOffset, targetZoomOffset, ref zoomOffsetVelocity, Mathf.Max(0.01f, zoomSmoothTime), Mathf.Infinity, dt);
    }

    private void ApplyAutoAssistAndVolumeBias(float dt, in CameraHintVolume.HintSample hint)
    {
        // CameraHintVolume soft yaw guidance (idle-only, respects manual control at all times)
        if (hint.hasActiveHint && hint.hasYawBias && hint.yawBiasStrength > 0.001f)
        {
            float yawDiff = Mathf.DeltaAngle(targetYaw, hint.targetYaw);
            float maxStep = 42f * hint.yawBiasStrength * dt;
            targetYaw += Mathf.Clamp(yawDiff, -maxStep, maxStep);
        }

        // Disable lateral auto-follow when mouse is active, pitched sharply down (> 45 deg), or suppressed by HintVolume
        if (!lastLookUsedGamepad ||
            !GameInput.LastUsedGamepad ||
            currentPitch > autoFollowDisablePitchThreshold ||
            (hint.hasActiveHint && hint.disableAutoFollow))
        {
            lateralSustainedTimer = 0f;
            return;
        }

        Vector2 moveInput = GameInput.ReadMove();
        if (moveInput.sqrMagnitude < 0.09f)
        {
            lateralSustainedTimer = 0f;
            return;
        }

        Vector3 camFwd = Quaternion.Euler(0f, currentYaw, 0f) * Vector3.forward;
        Vector3 camRight = Quaternion.Euler(0f, currentYaw, 0f) * Vector3.right;
        Vector3 worldMoveDir = (camFwd * moveInput.y + camRight * moveInput.x);
        if (worldMoveDir.sqrMagnitude < 0.0001f)
        {
            lateralSustainedTimer = 0f;
            return;
        }
        worldMoveDir.Normalize();

        float lateralDot = Vector3.Dot(worldMoveDir, camRight);
        if (Mathf.Abs(lateralDot) > autoFollowLateralDotThreshold)
        {
            lateralSustainedTimer += dt;
            if (lateralSustainedTimer >= autoFollowDelay)
            {
                // Rotate gently behind the player's lateral travel direction
                float sign = Mathf.Sign(lateralDot);
                float strength = Mathf.InverseLerp(autoFollowLateralDotThreshold, 1f, Mathf.Abs(lateralDot));
                targetYaw += sign * autoFollowDegreesPerSecond * Mathf.Lerp(0.65f, 1f, strength) * dt;
            }
        }
        else
        {
            lateralSustainedTimer = Mathf.Max(0f, lateralSustainedTimer - dt * 2f);
        }
    }

    private void BeginRecenter()
    {
        Transform facingRef = playerModel != null ? playerModel : player;
        if (facingRef == null) return;

        Vector3 facingFlat = Vector3.ProjectOnPlane(facingRef.forward, Vector3.up);
        if (facingFlat.sqrMagnitude < 0.0001f) facingFlat = Vector3.forward;

        isRecentering = true;
        recenterElapsed = 0f;
        recenterStartYaw = currentYaw;
        recenterGoalYaw = Quaternion.LookRotation(facingFlat.normalized, Vector3.up).eulerAngles.y;
        recenterStartPitch = currentPitch;
        recenterGoalPitch = neutralPitchAngle;
    }

    private void UpdateJumpYDecoupledAnchor(float dt)
    {
        bool grounded = ProbePlayerGrounded(out float sampledGroundY);
        float playerY = player.position.y;
        float verticalSpeed = dt > 0.0001f ? (playerY - previousPlayerY) / dt : 0f;
        previousPlayerY = playerY;

        if (grounded)
        {
            float previousGroundY = lastGroundedY;
            lastGroundedY = sampledGroundY;

            // Landing on a significantly new elevation triggers smooth ease-out
            if (!wasGroundedLastFrame && Mathf.Abs(lastGroundedY - previousGroundY) > 0.1f)
            {
                landingEaseRemaining = lastGroundedY > previousGroundY
                    ? Mathf.Min(landingEaseSmoothTime, 0.18f)
                    : landingEaseSmoothTime;
            }

            float smoothTime = landingEaseRemaining > 0f ? landingEaseRemaining : 0.08f;
            if (landingEaseRemaining > 0f) landingEaseRemaining = Mathf.Max(0f, landingEaseRemaining - dt);

            currentAnchorY = Mathf.SmoothDamp(currentAnchorY, lastGroundedY, ref anchorYVelocity, Mathf.Max(0.05f, smoothTime));
        }
        else
        {
            float highMomentumT = Mathf.InverseLerp(upwardVelocityFastThreshold, upwardVelocityFastThreshold * 2.2f, verticalSpeed);
            // Shrink dead-zone headroom smoothly during big upward bursts (trampolines/vertical segments)
            float activeDeadZone = Mathf.Lerp(jumpDeadZoneHeight, Mathf.Min(1.25f, jumpDeadZoneHeight), highMomentumT);
            float activeUpSmoothTime = Mathf.Lerp(upwardAirSmoothTime, fastUpwardAirSmoothTime, highMomentumT);

            float upperTriggerY = lastGroundedY + activeDeadZone;
            float lowerTriggerY = lastGroundedY - fallThreshold;

            if (playerY > upperTriggerY)
            {
                // Exceeded jump dead-zone height (or trampoline boost): raise camera with Yo smoothly
                float desiredY = playerY - activeDeadZone;
                lastGroundedY = Mathf.Max(lastGroundedY, desiredY);
                currentAnchorY = Mathf.SmoothDamp(currentAnchorY, desiredY, ref anchorYVelocity, activeUpSmoothTime);
            }
            else if (playerY < lowerTriggerY)
            {
                // Fell below takeoff ledge: release lock and track downward so landing zone stays visible
                lastGroundedY = playerY;
                currentAnchorY = Mathf.SmoothDamp(currentAnchorY, playerY, ref anchorYVelocity, fallTrackSmoothTime);
            }
            else
            {
                // Within jump dead-zone window: hold horizon and landing platform completely steady!
                currentAnchorY = Mathf.SmoothDamp(currentAnchorY, lastGroundedY, ref anchorYVelocity, Mathf.Max(0.18f, landingEaseSmoothTime));
            }
        }

        wasGroundedLastFrame = grounded;
    }

    private bool ProbePlayerGrounded(out float groundY)
    {
        if (player == null)
        {
            groundY = 0f;
            return false;
        }

        groundY = player.position.y;
        if (playerMovement != null && playerMovement.grounded)
        {
            return true;
        }

        Vector3 rayOrigin = player.position + Vector3.up * 0.25f;
        int hitCount = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, raycastBuffer, 0.25f + groundProbeDistance, worldCollisionMask, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = raycastBuffer[i];
            if (h.collider == null) continue;
            if (cachedPlayerRoot != null && h.collider.transform.IsChildOf(cachedPlayerRoot)) continue;
            if (h.normal.y < 0.45f) continue;

            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                groundY = h.point.y;
                found = true;
            }
        }

        return found;
    }

    private float EvaluateBoomDistance(float normalizedPitch, in CameraHintVolume.HintSample hint)
    {
        float curveDist = pitchToDistanceCurve != null && pitchToDistanceCurve.length > 0
            ? pitchToDistanceCurve.Evaluate(normalizedPitch)
            : defaultBoomDistance;

        // Scale proportionally around neutral if designer adjusted defaultBoomDistance away from 7.5m,
        // then apply user-controlled zoom offset before HintVolume & world collision clamps.
        float neutralRatio = defaultBoomDistance / 7.5f;
        float dist = curveDist * neutralRatio + currentZoomOffset;
        dist = Mathf.Clamp(dist, minZoomedBoomDistance, maxZoomedBoomDistance);

        if (hint.clampDistance)
        {
            dist = Mathf.Clamp(dist, hint.minDistance, hint.maxDistance);
        }

        return Mathf.Max(1.25f, dist);
    }

    private float ResolveWorldCollisionBoom(Vector3 pivotPos, Vector3 desiredDir, float desiredBoom, float dt)
    {
        float targetBoom = desiredBoom;
        int hitCount = Physics.SphereCastNonAlloc(
            pivotPos,
            collisionSphereRadius,
            desiredDir,
            raycastBuffer,
            desiredBoom,
            worldCollisionMask,
            QueryTriggerInteraction.Ignore);

        float closestHitDist = desiredBoom;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = raycastBuffer[i];
            if (h.collider == null) continue;
            if (cachedPlayerRoot != null && h.collider.transform.IsChildOf(cachedPlayerRoot)) continue;
            if (h.distance <= 0.001f) continue; // Ignore overlaps already behind the pivot

            if (h.distance < closestHitDist)
            {
                closestHitDist = h.distance;
            }
        }

        targetBoom = Mathf.Clamp(closestHitDist, 0.85f, desiredBoom);

        // Rapid pull-in when wall intrudes, smooth exponential pull-out once clear
        float smoothTime = targetBoom < currentBoomLength ? collisionPullInSmoothTime : collisionPullOutSmoothTime;
        currentBoomLength = Mathf.SmoothDamp(currentBoomLength, targetBoom, ref boomLengthVelocity, Mathf.Max(0.005f, smoothTime), Mathf.Infinity, dt);
        return currentBoomLength;
    }

    private void UpdateOccludablePropSilhouette(Vector3 cameraWorldPos)
    {
        if (occludablePropMask.value == 0 || player == null)
        {
            PlayerSilhouetteRenderFeature.SetSilhouetteActive(false);
            return;
        }

        Vector3 torsoPos = player.position + Vector3.up * 1.0f;
        Vector3 toPlayer = torsoPos - cameraWorldPos;
        float dist = toPlayer.magnitude;
        if (dist <= 0.25f)
        {
            PlayerSilhouetteRenderFeature.SetSilhouetteActive(false);
            return;
        }

        int hitCount = Physics.SphereCastNonAlloc(
            cameraWorldPos,
            0.28f,
            toPlayer / dist,
            raycastBuffer,
            Mathf.Max(0.1f, dist - 0.35f),
            occludablePropMask,
            QueryTriggerInteraction.Ignore);

        bool occludedByProp = false;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = raycastBuffer[i];
            if (h.collider == null) continue;
            if (cachedPlayerRoot != null && h.collider.transform.IsChildOf(cachedPlayerRoot)) continue;

            occludedByProp = true;
            break;
        }

        PlayerSilhouetteRenderFeature.SetSilhouetteActive(occludedByProp, silhouetteColor);
    }

    private bool ComputeShouldHavePlayerControl()
    {
        if (externalControlActive) return false;
        if (!enabled || !gameObject.activeInHierarchy) return false;
        if (cinemachineCamera != null && !cinemachineCamera.enabled) return false;

        // If CinemachineBrain is blending to or focused on a DIFFERENT virtual camera (e.g., cutscene/boss cam),
        // yield authority smoothly and keep our spherical state synced in background.
        if (cinemachineBrain != null && cinemachineCamera != null && cinemachineBrain.ActiveVirtualCamera != null)
        {
            if (!ReferenceEquals(cinemachineBrain.ActiveVirtualCamera, cinemachineCamera))
            {
                return false;
            }
        }

        return true;
    }

    private void SyncInBackgroundDuringExternalControl()
    {
        if (player == null) return;

        if (ProbePlayerGrounded(out float gY))
        {
            lastGroundedY = gY;
            currentAnchorY = gY;
        }
        else
        {
            lastGroundedY = player.position.y;
            currentAnchorY = player.position.y;
        }

        SyncStateFromActiveCamera();
    }

    private void SyncStateFromActiveCamera()
    {
        if (player == null) return;

        Transform sourceCamTransform = mainCamera != null ? mainCamera.transform : transform;
        Vector3 pivotPos = new Vector3(player.position.x, currentAnchorY + neutralVerticalOffset, player.position.z);
        Vector3 offset = sourceCamTransform.position - pivotPos;

        float dist = offset.magnitude;
        if (dist > 0.25f)
        {
            Vector3 lookDir = (-offset).normalized;
            Vector3 euler = Quaternion.LookRotation(lookDir, Vector3.up).eulerAngles;
            float signedPitch = euler.x > 180f ? euler.x - 360f : euler.x;

            currentYaw = euler.y;
            targetYaw = euler.y;
            currentPitch = Mathf.Clamp(signedPitch, minPitchAngle, maxPitchAngle);
            targetPitch = currentPitch;
            currentBoomLength = Mathf.Clamp(dist, 1.25f, 15f);
        }

        yawVelocity = 0f;
        pitchVelocity = 0f;
        boomLengthVelocity = 0f;
        anchorYVelocity = 0f;
    }

    private void BeginExternalResumeBlend()
    {
        Transform sourceCamTransform = mainCamera != null ? mainCamera.transform : transform;
        externalResumeStartPos = sourceCamTransform.position;
        externalResumeStartRot = sourceCamTransform.rotation;
        externalResumeStartFov = mainCamera != null ? mainCamera.fieldOfView : verticalFov;

        SyncInBackgroundDuringExternalControl();

        isBlendingFromExternal = true;
        externalBlendElapsed = 0f;
    }

    private void UpdateOrientationTransform()
    {
        if (orientation == null || player == null) return;

        Vector3 flatFwd = Quaternion.Euler(0f, currentYaw, 0f) * Vector3.forward;
        orientation.forward = flatFwd.normalized;
    }

    private void ApplyFov(float fov)
    {
        if (cinemachineCamera != null)
        {
            var lens = cinemachineCamera.Lens;
            lens.FieldOfView = fov;
            cinemachineCamera.Lens = lens;
        }
        else if (mainCamera != null)
        {
            mainCamera.fieldOfView = fov;
        }
    }

    private void CacheSceneReferences()
    {
        if (cinemachineCamera == null) cinemachineCamera = GetComponent<CinemachineCamera>();
        if (mainCamera == null) mainCamera = Camera.main;
        if (cinemachineBrain == null && mainCamera != null)
        {
            cinemachineBrain = mainCamera.GetComponent<CinemachineBrain>();
        }
        if (cinemachineBrain == null)
        {
            cinemachineBrain = FindAnyObjectByType<CinemachineBrain>();
        }

        if (player == null)
        {
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) player = pm.transform;
        }

        if (player != null)
        {
            cachedPlayerRoot = player.root;
            if (playerMovement == null) playerMovement = player.GetComponent<PlayerMovement>() ?? player.GetComponentInParent<PlayerMovement>();
            if (playerModel == null && playerMovement != null) playerModel = playerMovement.playerModel;
            if (orientation == null && playerMovement != null) orientation = playerMovement.orientation;
        }

        if (resolvedLookAction == null)
        {
            if (externalLookAction != null && externalLookAction.action != null)
            {
                resolvedLookAction = externalLookAction.action;
            }
            else if (player != null && player.TryGetComponent(out PlayerInput pi) && pi.actions != null)
            {
                resolvedLookAction = pi.actions.FindAction("Player/Look", false);
            }
        }
    }

    private void InitializeSphericalStateFromPlayer()
    {
        if (player == null)
        {
            currentYaw = transform.eulerAngles.y;
            targetYaw = currentYaw;
            currentPitch = neutralPitchAngle;
            targetPitch = neutralPitchAngle;
            currentBoomLength = defaultBoomDistance;
            return;
        }

        lastGroundedY = player.position.y;
        previousPlayerY = player.position.y;
        currentAnchorY = lastGroundedY;
        wasGroundedLastFrame = true;

        Transform facingRef = playerModel != null ? playerModel : player;
        Vector3 facingFlat = Vector3.ProjectOnPlane(facingRef.forward, Vector3.up);
        float initialYaw = facingFlat.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(facingFlat.normalized, Vector3.up).eulerAngles.y
            : player.eulerAngles.y;

        currentYaw = initialYaw;
        targetYaw = initialYaw;
        currentPitch = neutralPitchAngle;
        targetPitch = neutralPitchAngle;
        float initialZoom = persistedRunZoomOffset.HasValue
            ? persistedRunZoomOffset.Value
            : (enableCameraZoom ? defaultInitialZoomOffset : 0f);
        float clampedZoom = Mathf.Clamp(initialZoom, minZoomOffset, maxZoomOffset);
        targetZoomOffset = clampedZoom;
        currentZoomOffset = clampedZoom;
        gamepadZoomPresetIndex = persistedRunZoomOffset.HasValue ? persistedRunZoomPresetIndex : 0;
        currentBoomLength = Mathf.Clamp(defaultBoomDistance + clampedZoom, minZoomedBoomDistance, maxZoomedBoomDistance);
    }

    private void InitializeDefaultLayerMasksIfNeeded()
    {
        int occludableLayer = LayerMask.NameToLayer("OccludableProp");
        if (occludablePropMask.value == 0 && occludableLayer >= 0)
        {
            occludablePropMask = 1 << occludableLayer;
        }

        if (worldCollisionMask.value == 0)
        {
            int ignoreMask = (1 << 2) | (1 << 5); // Ignore Raycast & UI
            if (occludableLayer >= 0) ignoreMask |= (1 << occludableLayer);
            worldCollisionMask = ~ignoreMask;
        }
    }

    private void ApplyRecommendedPitchCurve()
    {
        pitchToDistanceCurve = new AnimationCurve(
            new Keyframe(0f, 4.0f),
            new Keyframe(0.53125f, defaultBoomDistance),
            new Keyframe(1f, 12.0f)
        );
    }

    private void RegisterPlayerRenderersForSilhouette()
    {
        Transform visualRoot = playerModel != null ? playerModel : player;
        if (visualRoot == null) return;

        Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        if (renderers != null && renderers.Length > 0)
        {
            PlayerSilhouetteRenderFeature.RegisterPlayerRenderers(renderers);
            renderersRegistered = true;
            BuildNearFadeTargets(renderers);
        }
    }

    private void BuildNearFadeTargets(Renderer[] renderers)
    {
        if (nearFadeBuilt || renderers == null) return;
        nearFadeBuilt = true;

        cachedTranslucentShader = playerTranslucentShader != null
            ? playerTranslucentShader
            : Shader.Find("Custom/PlayerTranslucent");
        if (cachedTranslucentShader == null) return;

        translucentTargets.Clear();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            // Only fade MeshRenderers / SkinnedMeshRenderers on Yo's visual body.
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;

            Material[] originals = r.sharedMaterials;
            if (originals == null || originals.Length == 0) continue;

            Material[] clones = new Material[originals.Length];
            for (int m = 0; m < originals.Length; m++)
            {
                Material src = originals[m];
                Material mat = new Material(cachedTranslucentShader)
                {
                    name = (src != null ? src.name : "YoPart") + "_Translucent"
                };

                if (src != null)
                {
                    if (src.HasProperty(TranslucentBaseMapId))
                    {
                        mat.SetTexture(TranslucentBaseMapId, src.GetTexture(TranslucentBaseMapId));
                    }
                    else if (src.mainTexture != null)
                    {
                        mat.SetTexture(TranslucentBaseMapId, src.mainTexture);
                    }

                    if (src.HasProperty(TranslucentBaseColorId))
                    {
                        mat.SetColor(TranslucentBaseColorId, src.GetColor(TranslucentBaseColorId));
                    }
                    else if (src.HasProperty(TranslucentColorId))
                    {
                        mat.SetColor(TranslucentBaseColorId, src.GetColor(TranslucentColorId));
                    }
                }

                clones[m] = mat;
            }

            translucentTargets.Add(new TranslucentTarget
            {
                renderer = r,
                originalMaterials = originals,
                translucentMaterials = clones
            });
        }
    }

    private void UpdateNearCameraPlayerTranslucency(Vector3 cameraWorldPos)
    {
        if (!enableNearCameraTranslucency || player == null || translucentTargets.Count == 0)
        {
            RestoreOriginalPlayerMaterials();
            return;
        }

        Vector3 torsoCenter = player.position + Vector3.up * 0.9f;
        float dist = Vector3.Distance(cameraWorldPos, torsoCenter);
        if (dist >= nearFadeStartDistance)
        {
            RestoreOriginalPlayerMaterials();
            return;
        }

        float t = Mathf.InverseLerp(nearFadeEndDistance, nearFadeStartDistance, dist);
        float alpha = Mathf.Lerp(minNearFadeAlpha, 1f, Mathf.Clamp01(t));

        for (int i = 0; i < translucentTargets.Count; i++)
        {
            TranslucentTarget target = translucentTargets[i];
            if (target == null || target.renderer == null) continue;

            if (!isPlayerCurrentlyFaded)
            {
                target.renderer.sharedMaterials = target.translucentMaterials;
            }

            for (int m = 0; m < target.translucentMaterials.Length; m++)
            {
                if (target.translucentMaterials[m] != null)
                {
                    target.translucentMaterials[m].SetFloat(FadeAlphaShaderId, alpha);
                }
            }
        }

        isPlayerCurrentlyFaded = true;
    }

    private void RestoreOriginalPlayerMaterials()
    {
        if (!isPlayerCurrentlyFaded) return;
        isPlayerCurrentlyFaded = false;

        for (int i = 0; i < translucentTargets.Count; i++)
        {
            TranslucentTarget target = translucentTargets[i];
            if (target != null && target.renderer != null && target.originalMaterials != null)
            {
                target.renderer.sharedMaterials = target.originalMaterials;
            }
        }
    }
}
