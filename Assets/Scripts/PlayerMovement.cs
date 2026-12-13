using UnityEngine;
using System.Collections;
using System.Text;


public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    public float moveSpeed;
    public float walkSpeed;
    public float groundDrag;
    public float sprintSpeed;
    public float wallRunSpeed;
    public float diveSpeed;

    [Header("Slow Debuff")]
    [Tooltip("Fraction of speed removed while slowed (0.4 = 40% slower).")]
    [Range(0f, 0.95f)] public float slowPercent = 0.4f;
    [Tooltip("Seconds the slow lasts. Re-applying while slowed refreshes this back to full.")]
    public float slowDuration = 2f;

    private float slowEndTime = float.NegativeInfinity;

    public bool IsSlowed => Time.time < slowEndTime;

    // 1 normally, (1 - slowPercent) while slowed. Applied only where speed is consumed, so moveSpeed
    // and the walk/sprint/crouch/etc. base values are never modified and nothing can get stuck slow.
    public float SpeedMultiplier => IsSlowed ? 1f - Mathf.Clamp(slowPercent, 0f, 0.95f) : 1f;

    // Single entry point for anything that slows the player (spit, mini Gurts, ...). Non-stacking: re-applying
    // only refreshes the remaining duration.
    public void ApplySlow()
    {
        if (externalInvulnerable || IsDead) return;
        slowEndTime = Time.time + slowDuration;
    }

    [Header("Health")]
    [Tooltip("Current health. Reset to Max Health when the player spawns.")]
    public int health;
    public int maxHealth = 3;
    [Tooltip("Seconds of damage immunity after taking a hit.")]
    public float invincibilityDuration = 3f;

    [Header("Damage Knockback")]
    [Tooltip("Horizontal speed (m/s) added away from the damage source.")]
    public float knockbackHorizontalForce = 22f;
    [Tooltip("Upward speed (m/s) added with the knockback so the player is lifted off the ground.")]
    public float knockbackUpwardForce = 8f;
    [Tooltip("Minimum seconds the speed clamp, ground drag and steering are suspended so the launch isn't erased.")]
    public float knockbackLockDuration = 0.35f;
    [Tooltip("The lock is kept while airborne after the minimum, up to this many seconds, so the launch lasts until landing.")]
    public float knockbackMaxDuration = 1.5f;

    [Header("Death")]
    [Tooltip("Reload the active scene on death (the game over flow Gurt used to trigger on contact).")]
    public bool reloadSceneOnDeath = true;
    [Tooltip("Real-time seconds between OnDeath and the scene reload, for death animations.")]
    public float deathReloadDelay = 5f;

    // OnDamaged(amount), OnHealthChanged(current, max), OnInvincibilityChanged(isInvincible), OnDeath()
    public event System.Action<int> OnDamaged;
    public event System.Action<int, int> OnHealthChanged;
    public event System.Action<bool> OnInvincibilityChanged;
    public event System.Action OnDeath;

    private float invincibleEndTime = float.NegativeInfinity;
    private bool externalInvulnerable;
    private bool invincibleFlag;
    private float knockbackEndTime = float.NegativeInfinity;
    private float knockbackMaxEndTime = float.NegativeInfinity;
    private Vector3 pendingKnockback;
    private bool hasPendingKnockback;

    public bool IsInvincible => externalInvulnerable || Time.time < invincibleEndTime;
    public bool IsDead { get; private set; }

    /// <summary>
    /// Enables or disables external invulnerability (e.g. during final-floor exit transition)
    /// so Gurt cannot damage or slow the player after completing the run.
    /// </summary>
    public void SetExternalInvulnerable(bool invulnerable)
    {
        externalInvulnerable = invulnerable;
        SetInvincibleFlag(IsInvincible);
    }
    
    // Locked for the minimum duration, then stays locked while still airborne (up to the max), so the launch
    // isn't clamped or dragged away mid-flight.
    private bool InKnockback => Time.time < knockbackEndTime || (Time.time < knockbackMaxEndTime && !grounded);

    private void Awake()
    {
        health = maxHealth;
        IsDead = false;
    }

    // Applies damage, i-frames and knockback away from sourcePosition (slight upward lift).
    public void TakeDamage(int amount, Vector3 sourcePosition)
    {
        if (!TryApplyDamage(amount) || IsDead) return;

        Vector3 away = transform.position - sourcePosition;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
        {
            Transform facing = playerModel != null ? playerModel : transform;
            away = -facing.forward;
            away.y = 0f;
        }

        pendingKnockback = away.normalized * knockbackHorizontalForce + Vector3.up * knockbackUpwardForce;
        hasPendingKnockback = true;
        knockbackEndTime = Time.time + knockbackLockDuration;
        knockbackMaxEndTime = Time.time + Mathf.Max(knockbackLockDuration, knockbackMaxDuration);
    }

    // Damage and i-frames only, for hazards that have no direction.
    public void TakeDamage(int amount)
    {
        TryApplyDamage(amount);
    }

    public void Heal(int amount)
    {
        if (amount <= 0 || IsDead || health >= maxHealth) return;
        health = Mathf.Min(health + amount, maxHealth);
        OnHealthChanged?.Invoke(health, maxHealth);
    }

    // Restores full health and clears death/i-frame/knockback state.
    public void ResetHealth()
    {
        IsDead = false;
        VoiceDirector.NotifyYoRevived();
        health = maxHealth;
        invincibleEndTime = float.NegativeInfinity;
        knockbackEndTime = float.NegativeInfinity;
        knockbackMaxEndTime = float.NegativeInfinity;
        hasPendingKnockback = false;
        movementEnabled = true;
        SetInvincibleFlag(false);
        OnHealthChanged?.Invoke(health, maxHealth);
    }

    private bool TryApplyDamage(int amount)
    {
        if (amount <= 0 || IsDead || IsInvincible) return false;

        health = Mathf.Clamp(health - amount, 0, maxHealth);
        invincibleEndTime = Time.time + invincibilityDuration;
        SetInvincibleFlag(true);
        if (diving || alreadyDived) CancelDive();
        if (groundPounding) CancelGroundPound();
        if (ledgeGrabbing || mantling) CancelLedgeGrabAndMantle();
        ResetJumpChain();

        OnDamaged?.Invoke(amount);
        OnHealthChanged?.Invoke(health, maxHealth);

        if (health <= 0) Die();
        else VoiceDirector.PlayYoHurt();
        return true;
    }

    private void SetInvincibleFlag(bool value)
    {
        if (invincibleFlag == value) return;
        invincibleFlag = value;
        OnInvincibilityChanged?.Invoke(value);
    }

    private void Die()
    {
        IsDead = true;
        movementEnabled = false;
        hasPendingKnockback = false;
        if (GameManager.instance != null)
        {
            GameManager.instance.FinalizeAndSaveRunStats(wonRun: false, quitEarly: false);
        }
        OnDeath?.Invoke();
        VoiceDirector.PlayYoDeath();
        if (reloadSceneOnDeath) StartCoroutine(ReloadAfterDeath());
    }
    
    private bool reloadStarted;

    private IEnumerator ReloadAfterDeath()
    {
        if (reloadStarted) yield break;
        reloadStarted = true;
        
        yield return new WaitForSecondsRealtime(deathReloadDelay);
        FindAnyObjectByType<InputsUI>().loseScreen.enabled = true;
        FindAnyObjectByType<InputsUI>().canPause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        //if (LoadingScreenManager.Instance)
        //{
        //    LoadingScreenManager.Instance.LoadScene("MainMenu");
        //}
        //else
        //{
        //    AsyncOperation op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex - 1);
        //    while (op != null && !op.isDone)
        //    {
        //        yield return null;
        //    }
        //}


    }

    private void UpdateInvincibility()
    {
        if (invincibleFlag && !IsInvincible) SetInvincibleFlag(false);
    }

    [Header("Triple Jump Chain (Linked to Double Jump)")]
    public bool unlockedTripleJump;
    [Tooltip("Grace window (seconds) after touching the ground to input the next jump in the chain (Odyssey ~0.25s).")]
    [SerializeField] private float tripleJumpLandGraceDuration = 0.25f;
    [Tooltip("Minimum horizontal direction alignment (dot product) between consecutive jumps in the chain.")]
    [Range(0f, 1f)]
    [SerializeField] private float tripleJumpMinDirectionDot = 0.55f;
    [Tooltip("Minimum horizontal speed or directional movement required to advance the jump chain.")]
    [SerializeField] private float tripleJumpMinMoveSpeed = 2.0f;
    [Tooltip("Vertical jump multiplier for Triple Jump relative to jumpForce (Backflip is 1.32x; 1.50x gives higher arc).")]
    [SerializeField] private float tripleJumpForceMultiplier = 1.50f;
    [Tooltip("Additional forward horizontal speed added on Triple Jump takeoff.")]
    [SerializeField] private float tripleJumpForwardBoost = 6.0f;
    [Tooltip("Forward horizontal speed multiplier relative to current moveSpeed on Triple Jump.")]
    [SerializeField] private float tripleJumpSpeedMultiplier = 1.55f;
    [Tooltip("Minimum forward horizontal speed on Triple Jump takeoff (m/s).")]
    [SerializeField] private float tripleJumpMinForwardSpeed = 14.5f;
    [SerializeField] private float tripleJumpSpinDuration = 0.58f;
    [Tooltip("Y-axis twirl degrees added onto the Triple Jump flip for extra visual feedback.")]
    [SerializeField] private float tripleJumpTwirlDegrees = 360f;

    private int jumpChainStep;
    private bool jumpChainAwaitingLanding;
    private bool leftGroundSinceChainJump;
    private float jumpChainLandTime = float.NegativeInfinity;
    private Vector3 jumpChainDir = Vector3.forward;
    private bool tripleJumping;
    private float tripleJumpHorizCap;
    private Quaternion tripleJumpSavedLocalRot = Quaternion.identity;
    private Coroutine tripleJumpSpinCoroutine;
    
    [Header("Jumping")]
    public float jumpForce;
    public float jumpCooldown;
    public float airMultiplier;
    bool readyToJump;
    public bool hasDoubleJumped;
    public bool actuallyJumped;
    
    public int JumpCount = 1;
    public int JumpsLeft;
    public bool hasJumped;
    private float djTime;

    [Header("Variable Jump Height")]
    [Tooltip("Holds full original jump height while Jump is held; releasing Jump early cuts upward velocity and adds extra gravity until apex.")]
    [SerializeField] private bool enableVariableJumpHeight = true;
    [Range(0.20f, 0.85f)]
    [SerializeField] private float jumpReleaseVelocityCut = 0.42f;
    [SerializeField] private float earlyReleaseExtraGravity = 34f;
    [SerializeField] private float minVariableJumpHoldTime = 0.05f;
    [SerializeField] private float groundedTakeoffGrace = 0.14f;
    private bool isVariableJumpActive;
    private bool variableJumpCutApplied;
    
    
    [Header("Crouching")] 
    public float crouchSpeed;
    public float crouchYScale;
    public float slideDecaySpeed;
    private float startYscale;
    

    [Header("Slope Handling")] 
    public float maxSlopeAngle;
    private RaycastHit slopeHit;
    private bool exitingSlope;
    
    [Header("Dashing")]
    public float dashSpeed;
    public float dashDuration;
    public float dashCooldown;

    private float doubleTapWindow = 0.3f;
    private float lastShiftPress = -10f;
    private bool canDash = true;
    private bool dashing = false;
    

    [Header("Keybinds")]
    public KeyCode jumpKey =  KeyCode.Space;
    public KeyCode sprintKey = KeyCode.LeftShift;
    public KeyCode crouchKey = KeyCode.LeftControl;
    public KeyCode DiveKey = KeyCode.E;


    [Header("Ground Check")]
    public float playerHeight;
    public LayerMask whatIsGround;
    public Transform groundCheck;
    public bool grounded;
    
    
    public Transform orientation;
    
    
    
    float horizontal;
    float vertical;

    private Vector3 moveDirection;

    private Rigidbody rb;

    public MovementState state;
    public enum MovementState
    {
        walking,
        sprinting,
        wallRunning,
        crouching,
        sliding, //TODO
        diving,
        dashing,
        air
    }

    public bool wallRunning;
    public bool diving;
    private bool sliding;
    public bool crouching;
    private bool alreadyDived = false;
    private Coroutine diveCoroutine;
    private Coroutine dashCoroutine;
    private WallRunning wallRunScript;

    [Header("Slide")]
    [Tooltip("Enables the Slide move when holding Crouch while moving fast / on slopes (disabled for now; tuning preserved below).")]
    [SerializeField] private bool enableSlideMove = false;
    [Tooltip("Extra acceleration gained per second when sliding down an incline (< 90 deg toward ground).")]
    [SerializeField] private float slideDownhillAccel = 28f;
    [Tooltip("Proportional viscous friction applied per second when sliding on flat ground.")]
    [SerializeField] private float slideFlatViscousFriction = 0.72f;
    [Tooltip("Linear friction decay per second when sliding across flat / straight terrain.")]
    [SerializeField] private float slideFlatDecay = 2.6f;
    [Tooltip("Extra braking decay per second applied when sliding uphill.")]
    [SerializeField] private float slideUphillExtraDecay = 24f;
    [SerializeField] private float maxSlideSpeed = 30f;
    [SerializeField] private float slideMinContinueSpeed = 1.8f;
    [SerializeField] private float slideMinSlopeEntrySpeed = 13.5f;
    [SerializeField] private float slideFlatEntryBoost = 2.0f;
    [SerializeField] private float maxLedgeSlideExitSpeed = 16.5f;
    [SerializeField] private float slideSteerRate = 2.4f;
    private float currentSlideSpeed;
    private Vector3 slideDir = Vector3.forward;
    private float lastAirHorizSpeed;
    private float lastAirDownwardSpeed;
    private float lastAirTimestamp = float.NegativeInfinity;
    private bool wasGroundedPrevFrame;

    [Header("Landing Momentum Grace Period")]
    [Tooltip("Duration (seconds) after touching ground where carried jump/dive/air speed is preserved without instant walkSpeed clamping.")]
    [SerializeField] private float landingMomentumGraceDuration = 0.24f;
    [Tooltip("Linear damping applied during the landing grace window so jump-chaining & jump-sliding stay fluid.")]
    [SerializeField] private float landingGraceDrag = 0.25f;
    [Tooltip("Hard upper horizontal speed ceiling for jump-chaining and jump-sliding (prevents infinite compounding speed).")]
    [SerializeField] private float maxChainMomentumSpeed = 22f;
    private float landingMomentumGraceEndTime = float.NegativeInfinity;
    private float preLandHorizSpeed;
    private float landingPreservedSpeed;

    private bool HasDirectionalMoveInput =>
        (horizontal * horizontal + vertical * vertical) > 0.04f || GameInput.ReadMove().sqrMagnitude > 0.04f;

    private bool InLandingMomentumGrace =>
        grounded && Time.time < landingMomentumGraceEndTime &&
        (Time.time - lastJumpTime) > 0.22f &&
        !dashing && !InKnockback && HasDirectionalMoveInput;

    [Header("Backflip (Linked to Crouch)")]
    public bool unlockedBackflip = true;
    [Tooltip("Continuous crouch hold duration (s) on ground required before Jump performs a high Backflip.")]
    [SerializeField] private float backflipRequiredCrouchTime = 0.22f;
    [Tooltip("Jump velocity multiplier applied to Backflip relative to regular jumpForce.")]
    [SerializeField] private float backflipJumpForceMultiplier = 1.32f;
    [SerializeField] private float backflipBackwardSpeed = 6.2f;
    [SerializeField] private float backflipFlipSpinDuration = 0.48f;
    private float crouchHeldOnGroundTime;
    private bool backflipping;
    private Coroutine backflipFlipCoroutine;

    [Header("Long Jump (Linked to Crouch)")]
    public bool unlockedLongJump = true;
    [Tooltip("Time window (s) after pressing Crouch while moving where pressing Jump triggers Long Jump.")]
    [SerializeField] private float longJumpComboWindow = 0.22f;
    [Tooltip("Grace delay (s) before Crouch slowdown/squash triggers while moving so Long Jump / Slide inputs stay unhindered.")]
    [SerializeField] private float crouchMoveGraceDelay = 0.14f;
    [Tooltip("Minimum recent moving speed (m/s) required to trigger Long Jump instead of Backflip.")]
    [SerializeField] private float longJumpMinMoveSpeed = 3.0f;
    [SerializeField] private float longJumpForwardSpeed = 19.5f;
    [SerializeField] private float longJumpUpVelocity = 9.0f;
    [SerializeField] private float longJumpUpImpulse = 5.5f;
    [Range(0f, 1f)]
    [SerializeField] private float longJumpAirSteerInfluence = 0.22f;
    [Tooltip("Fraction of Long Jump horizontal speed kept when cancelling directly into a mid-air Double Jump.")]
    [Range(0.5f, 1.0f)]
    [SerializeField] private float longJumpDoubleJumpCarryMultiplier = 0.65f;
    [Tooltip("Middle-ground blend between normal move speed and Dive speed when cancelling a regular Dive into Double Jump.")]
    [Range(0.45f, 1.0f)]
    [SerializeField] private float diveDoubleJumpCarryMultiplier = 0.80f;
    [Tooltip("Blend between normal move speed and boosted Ground Pound Dive speed when cancelling Ground Pound Dive into Double Jump.")]
    [Range(0.55f, 1.0f)]
    [SerializeField] private float groundPoundDiveDoubleJumpCarryMultiplier = 0.88f;
    [Tooltip("Air-speed multiplier granted to normal Jumps and Double Jumps.")]
    [Range(1.0f, 1.5f)]
    [SerializeField] private float normalAirSpeedMultiplier = 1.22f;
    [Tooltip("Air-speed multiplier granted to Coyote Jumps (faster edge jump feel without runaway ramping).")]
    [Range(1.05f, 1.65f)]
    [SerializeField] private float coyoteJumpAirSpeedMultiplier = 1.38f;
    private bool longJumping;
    private bool doubleJumpedFromLongJump;
    private float longJumpDoubleJumpCarrySpeed;
    private bool doubleJumpedFromDive;
    private float diveDoubleJumpCarrySpeed;
    private bool coyoteJumpMomentumActive;
    private bool activeDiveFromGroundPound;
    private float activeDiveHorizontalSpeed;
    private Vector3 longJumpDir = Vector3.forward;
    private float lastCrouchPressForComboTime = float.NegativeInfinity;
    private float preCrouchMoveSpeed;
    private Vector3 preCrouchMoveDir = Vector3.forward;
    private float lastMovingForLongJumpTime = float.NegativeInfinity;

    [Header("Wall Jump (Linked to Double Jump)")]
    [SerializeField] private float wallJumpCheckDistance = 0.9f;
    [SerializeField] private float wallJumpOutSpeed = 13.5f;
    [SerializeField] private float wallJumpUpForce = 18.5f;
    [SerializeField] private float wallJumpUnlockVerticalSpeed = 3.5f;
    [SerializeField] private float wallJumpMaxLockDuration = 0.65f;
    private bool hasUsedWallJumpSinceReset;
    private Vector3 lastWallJumpNormal = Vector3.forward;
    private bool wallJumpLocked;
    private Vector3 wallJumpLockDir = Vector3.forward;
    private float wallJumpLockStartTime = float.NegativeInfinity;
    private float wallJumpLockMaxEndTime = float.NegativeInfinity;

    [Header("Ground Pound")]
    [SerializeField] private float groundPoundWindupDuration = 0.322f;
    [SerializeField] private float groundPoundFallSpeed = 38f;
    [SerializeField] private float groundPoundDiveForwardMultiplier = 1.29f;
    [SerializeField] private float groundPoundDiveMinSpeed = 16.5f;
    [SerializeField] private float groundPoundDiveUpwardBoost = 11.3f;
    private bool groundPounding;
    private bool alreadyGroundPounded;
    private Quaternion groundPoundSavedLocalRot = Quaternion.identity;
    private Coroutine groundPoundCoroutine;

    [Header("Ledge Grab & Mantle")]
    [SerializeField] private float ledgeDetectDistance = 0.95f;
    [SerializeField] private float ledgeDetectRadius = 0.25f;
    [SerializeField] private float ledgeMinGrabHeight = -0.15f;
    [SerializeField] private float ledgeMaxGrabHeight = 1.35f;
    [SerializeField] private float ledgeHangBackOffset = 0.52f;
    [SerializeField] private float ledgeHangDownOffset = 0.72f;
    [SerializeField] private float ledgeMantleDuration = 0.18f;
    [SerializeField] private float ledgeWallJumpUpForce = 15f;
    [SerializeField] private float ledgeWallJumpOutForce = 14f;
    [SerializeField] private float ledgeRegrabCooldown = 0.35f;
    [SerializeField] private float ledgeSettleLockDuration = 0.14f;
    private bool ledgeGrabbing;
    private bool mantling;
    private Vector3 ledgeHangPos;
    private Vector3 ledgeTopPoint;
    private Vector3 ledgeWallNormal;
    private float ledgeGrabCooldownEnd = float.NegativeInfinity;
    private float ledgeControlReadyTime = float.NegativeInfinity;
    private Coroutine mantleCoroutine;

    public float LastJumpTime => lastJumpTime;
    public bool IsGroundPounding => groundPounding;
    public bool IsLedgeGrabbing => ledgeGrabbing;
    public bool IsMantling => mantling;
    public bool IsWallJumpUnlocked => JumpCount > 1;
    public bool CanGroundPound =>
        movementEnabled && !IsDead && !grounded && !wallRunning &&
        !groundPounding && !ledgeGrabbing && !mantling &&
        (diving || !alreadyGroundPounded) && !InKnockback;

    public bool IsSlideMoveEnabled => enableSlideMove && unlockedSlide;

    public bool IsSlideUsableForHUD =>
        enableSlideMove && movementEnabled && !IsDead && unlockedSlide && grounded && !diving && !dashing && !groundPounding && !wallRunning && !InKnockback &&
        (sliding || IsEligibleToStartSlideNow());

    public bool IsBackflipUsableForHUD =>
        movementEnabled && !IsDead && unlockedBackflip && grounded && !sliding && !diving && !dashing &&
        !groundPounding && !wallRunning && !ledgeGrabbing && !mantling && !longJumping && !backflipping &&
        GameInput.IsCrouchHeld(crouchKey) && crouchHeldOnGroundTime >= backflipRequiredCrouchTime;

    public bool IsLongJumpUsableForHUD =>
        movementEnabled && !IsDead && unlockedLongJump && grounded && !diving && !dashing && !groundPounding &&
        !wallRunning && !ledgeGrabbing && !mantling && !longJumping && !backflipping && !IsBackflipUsableForHUD &&
        (Time.time - lastMovingForLongJumpTime <= 0.25f && preCrouchMoveSpeed >= longJumpMinMoveSpeed);

    public bool IsWallJumpUsableForHUD
    {
        get
        {
            if (!movementEnabled || IsDead || !unlockedJump || !IsWallJumpUnlocked) return false;
            if (ledgeGrabbing || wallRunning) return true;
            if (grounded || canCoyoteJump || groundPounding || mantling || InKnockback) return false;
            return TryFindDedicatedWallJumpHit(out _);
        }
    }

    public int TripleJumpChainStep => jumpChainStep;

    public bool IsTripleJumpUsableForHUD =>
        movementEnabled && !IsDead && (unlockedTripleJump || JumpCount > 1) &&
        !diving && !dashing && !sliding && !crouching && !wallRunning && !groundPounding &&
        !ledgeGrabbing && !mantling && !InKnockback && !hasDoubleJumped &&
        (grounded || canCoyoteJump || jumpChainStep > 0 || tripleJumping);
    
    //Unlocked Abilities as Booleans
    //Temp true. All False on game start
        
    public bool unlockedJump = true;
    public bool unlockedCrouch = true;
    public bool unlockedSprint = true;
    public bool unlockedSlide = false;
    public bool unlockedDash = true;
    public bool unlockedWallRun = true;
    public bool unlockedDive = true;

    private Vector3 crouchScale;
    private Vector3 startScale;

    private struct CapsuleColliderState
    {
        public CapsuleCollider collider;
        public float baseHeight;
        public Vector3 baseCenter;
        public float baseRadius;
    }

    private struct BoxColliderState
    {
        public BoxCollider collider;
        public Vector3 baseSize;
        public Vector3 baseCenter;
    }

    private readonly System.Collections.Generic.List<CapsuleColliderState> bodyCapsuleColliders =
        new System.Collections.Generic.List<CapsuleColliderState>();
    private readonly System.Collections.Generic.List<BoxColliderState> bodyBoxColliders =
        new System.Collections.Generic.List<BoxColliderState>();
    private bool colliderCurrentlyShrunk;


    public bool movementEnabled = true;
    
    public Transform playerModel;
    public float turnspeed = 720f;
    
    private readonly float coyoteTimeMax = 0.25f;
    private float lastGroundTime = -10f;
    private float lastJumpTime = -10f;
    private float coyoteTimeCurr = 0f;
    public bool canCoyoteJump = false;
    
    private GameManager gm;

    public Animator animator;

    

    public readonly int IdleHash = Animator.StringToHash("idle");
    public readonly int DiveHash = Animator.StringToHash("diving");
    public readonly int WalkHash = Animator.StringToHash("walking");
    public readonly int JumpHash = Animator.StringToHash("jump");
    public readonly int FallHash =  Animator.StringToHash("falling");
    public readonly int RunHash = Animator.StringToHash("sprint");
    public readonly int speedHash = Animator.StringToHash("Speed");
    public readonly int doubleJHash = Animator.StringToHash("doubleJ");
    public readonly int DJFallHash = Animator.StringToHash("DJFall");
    
    
    private float baseSprintSpeed;
    private float baseDiveSpeed;
    private float baseJumpForce;
    private float baseCrouchSpeed;
    private float baseDashSpeed;
    private float baseWallRunSpeed;
    private bool baseSpeedsCaptured;
    
    void Start()
    {
        hasJumped = false;
        JumpsLeft = JumpCount; //So player initializes with jump available.
        animator = GetComponentInChildren<Animator>();
        if (playerModel == null)
        {
            foreach (Transform child in this.transform)
            {
                if (child.name == "Yo")
                {
                    Debug.Log("Yo found.");
                    playerModel = child;
                    break;
                }
            }
        }
        // Grab the Rigidbody first so an ability-lookup problem can never leave rb null.
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;

        CaptureBaseSpeeds();
        RefreshUpgradesFromGameManager();
        if (gm == null)
        {
            unlockedTripleJump = JumpCount > 1;
        }

        bool freezeForEndlessCardPick = gm != null && gm.IsEndlessIntroCardSelectActive;
        movementEnabled = !freezeForEndlessCardPick;
        if (freezeForEndlessCardPick)
        {
            SetExternalInvulnerable(true);
        }

        // Yo's invincibility flash & standalone Odyssey drop shadow; added here so no prefab wiring is needed.
        if (GetComponentInChildren<PlayerDamageFlash>(true) == null) gameObject.AddComponent<PlayerDamageFlash>();
        if (GetComponentInChildren<PlayerShadowProjector>(true) == null) gameObject.AddComponent<PlayerShadowProjector>();

        readyToJump = true;
        
        startYscale = transform.localScale.y;
        crouchScale = new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);
        startScale = new Vector3(transform.localScale.x, startYscale, transform.localScale.z);
        CaptureBodyColliders();
        Debug.Log($"[{name}] mass={rb.mass} drag={rb.linearDamping} walk={walkSpeed} sprint={sprintSpeed} " +
             $"movers={FindObjectsByType<PlayerMovement>().Length} " +
             $"bodies={GetComponentsInChildren<Rigidbody>().Length}");
    }

    private void CaptureBaseSpeeds()
    {
        if (baseSpeedsCaptured) return;
        baseSpeedsCaptured = true;
        baseSprintSpeed = sprintSpeed;
        baseDiveSpeed = diveSpeed;
        baseJumpForce = jumpForce;
        baseCrouchSpeed = crouchSpeed;
        baseDashSpeed = dashSpeed;
        baseWallRunSpeed = wallRunSpeed;
    }

    /// <summary>
    /// Re-syncs unlocked movement abilities and speed/jump bonuses from GameManager
    /// (e.g. after selecting a card at the start of Endless Mode).
    /// </summary>
    public void RefreshUpgradesFromGameManager()
    {
        CaptureBaseSpeeds();
        gm = GameManager.instance;
        if (gm == null) return;

        unlockedCrouch = gm.HasAbility(Ability.Crouch);
        unlockedSlide = enableSlideMove && unlockedCrouch;
        unlockedBackflip = unlockedCrouch;
        unlockedLongJump = unlockedCrouch;
        unlockedDash = gm.HasAbility(Ability.Dash);
        unlockedDive = gm.HasAbility(Ability.Dive);
        unlockedWallRun = gm.HasAbility(Ability.WallRun);
        unlockedSprint = gm.HasAbility(Ability.Sprint);
        bool hasDoubleJump = gm.HasAbility(Ability.DoubleJump);
        JumpCount = 1 + (hasDoubleJump ? 1 : 0);
        unlockedTripleJump = hasDoubleJump;
        JumpsLeft = JumpCount;

        sprintSpeed = baseSprintSpeed + gm.bonusSprintSpeed;
        diveSpeed = baseDiveSpeed + gm.bonusDiveSpeed;
        jumpForce = baseJumpForce + gm.bonusJumpForce;
        crouchSpeed = baseCrouchSpeed + gm.bonusCrouchSpeed;
        dashSpeed = baseDashSpeed + gm.bonusDashSpeed;
        wallRunSpeed = baseWallRunSpeed + gm.bonusWallRunSpeed;
    }

    public bool timeRanOut = false;
    private void Update()
    {
        UpdateInvincibility();
        grounded = CheckGrounded();

        if (ledgeGrabbing)
        {
            UpdateLedgeGrab();
            UpdateScaleAndHitbox();
            UpdateAnimator();
            return;
        }

        if (mantling)
        {
            UpdateScaleAndHitbox();
            UpdateAnimator();
            return;
        }

        if (grounded && !wallRunning && !groundPounding)
        {
            // Only refresh landing state once past the initial jump takeoff frames.
            lastGroundTime = Time.time;
            if (Time.time - lastJumpTime > Mathf.Max(0.2f, jumpCooldown))
            {
                coyoteTimeCurr = 0f;
                timeRanOut = false;
                canCoyoteJump = false;
                ResetJump();
                hasDoubleJumped = false;
                hasJumped = false;
                actuallyJumped = false;
                backflipping = false;
                longJumping = false;
                hasUsedWallJumpSinceReset = false;
                wallJumpLocked = false;
                doubleJumpedFromLongJump = false;
                doubleJumpedFromDive = false;
                coyoteJumpMomentumActive = false;
                JumpsLeft = JumpCount;
                if (!diving) alreadyDived = false;
                alreadyGroundPounded = false;
            }

            // Triple Jump chain landing & Odyssey-style grace window tracking.
            if (jumpChainStep > 0 && jumpChainAwaitingLanding &&
                (leftGroundSinceChainJump || Time.time - lastJumpTime > 0.2f))
            {
                if (jumpChainStep >= 3)
                {
                    ResetJumpChain();
                }
                else
                {
                    jumpChainAwaitingLanding = false;
                    jumpChainLandTime = Time.time;
                }
            }
            else if (jumpChainStep > 0 && !jumpChainAwaitingLanding &&
                     (Time.time - jumpChainLandTime > tripleJumpLandGraceDuration || crouching || sliding || InKnockback))
            {
                ResetJumpChain();
            }
        }
        else if (!grounded && !wallRunning)
        {
            if (jumpChainAwaitingLanding)
            {
                leftGroundSinceChainJump = true;
            }
            bool coyoteEligible = !actuallyJumped && !hasJumped && !diving && !groundPounding && !timeRanOut;
            if (coyoteEligible)
            {
                coyoteTimeCurr += Time.deltaTime;
                if (coyoteTimeCurr <= coyoteTimeMax)
                {
                    canCoyoteJump = true;
                }
                else
                {
                    canCoyoteJump = false;
                    timeRanOut = true;
                    // Walking off a ledge without jumping consumes only the grounded jump, keeping Double Jump available.
                    if (JumpsLeft >= JumpCount)
                    {
                        JumpsLeft = Mathf.Max(0, JumpCount - 1);
                    }
                }
            }
            else
            {
                canCoyoteJump = false;
            }
        }
        else
        {
            canCoyoteJump = false;
            if (wallRunning && jumpChainStep > 0)
            {
                ResetJumpChain();
            }
        }

        if (!wallRunning)
        {
            RotateToInput();
        }

        UpdateWallJumpDirectionLock();

        Inputs();

        if (!wallRunning && !grounded && !groundPounding && !diving && !InKnockback)
        {
            TryGrabLedge();
            if (ledgeGrabbing)
            {
                UpdateScaleAndHitbox();
                UpdateAnimator();
                return;
            }
        }

        // Keep jump count synced when wall running (without running after a jump takeoff).
        if (wallRunning && Time.time - lastJumpTime > 0.2f && !hasJumped)
        {
            JumpsLeft = JumpCount;
            alreadyDived = false;
            alreadyGroundPounded = false;
        }

        if (wallRunning)
        {
            moveSpeed = wallRunSpeed;
        }

        // Track airborne horizontal & vertical fall speed for jump/dive-to-slide momentum carry.
        if (!grounded && !wallRunning && !ledgeGrabbing && !mantling)
        {
            float airHoriz = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude;
            preLandHorizSpeed = airHoriz;
            lastAirHorizSpeed = Mathf.Max(lastAirHorizSpeed * (1f - Time.deltaTime * 1.4f), airHoriz);
            if (rb.linearVelocity.y < 0f)
            {
                lastAirDownwardSpeed = Mathf.Max(lastAirDownwardSpeed, -rb.linearVelocity.y);
            }
            lastAirTimestamp = Time.time;
        }
        else if (grounded && !wasGroundedPrevFrame)
        {
            if (!groundPounding && !wallRunning && !InKnockback && HasDirectionalMoveInput)
            {
                landingMomentumGraceEndTime = Time.time + landingMomentumGraceDuration;
                // Strictly preserve ONLY the true horizontal speed Yo actually had right before touching ground (no spike).
                Vector3 currentFlat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                float trueAirSpeed = Mathf.Min(maxChainMomentumSpeed, Mathf.Max(currentFlat.magnitude, preLandHorizSpeed));
                landingPreservedSpeed = trueAirSpeed;

                if (trueAirSpeed > walkSpeed + 0.5f && currentFlat.magnitude < trueAirSpeed - 0.1f && currentFlat.sqrMagnitude > 0.01f)
                {
                    Vector3 carryDir = currentFlat.normalized;
                    rb.linearVelocity = new Vector3(carryDir.x * trueAirSpeed, rb.linearVelocity.y, carryDir.z * trueAirSpeed);
                }
            }
            else
            {
                landingMomentumGraceEndTime = float.NegativeInfinity;
                landingPreservedSpeed = 0f;
            }

            // Landed this frame; TryEvaluateSlideStart below will consume air momentum if Crouch is held.
            if (!GameInput.IsCrouchHeld(crouchKey))
            {
                preLandHorizSpeed = 0f;
                lastAirHorizSpeed = 0f;
                lastAirDownwardSpeed = 0f;
            }
        }

        // Track continuous crouch hold duration for Backflip (works even before delayed Crouch enters) and pre-crouch move speed for Long Jump.
        bool eligibleForCrouchHoldTimer = grounded && unlockedCrouch && !sliding && !diving && !dashing &&
                                          !wallRunning && !groundPounding && !ledgeGrabbing && !mantling &&
                                          !longJumping && !backflipping && !InKnockback &&
                                          (Time.time - lastJumpTime > 0.2f) && GameInput.IsCrouchHeld(crouchKey);
        if (eligibleForCrouchHoldTimer)
        {
            crouchHeldOnGroundTime += Time.deltaTime;
        }
        else
        {
            crouchHeldOnGroundTime = 0f;
        }

        if (grounded && !crouching && !sliding && !diving && !GameInput.IsCrouchHeld(crouchKey))
        {
            Vector3 curFlat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            float curMag = curFlat.magnitude;
            if (curMag > 0.5f || HasDirectionalMoveInput)
            {
                preCrouchMoveSpeed = Mathf.Max(curMag, HasDirectionalMoveInput ? walkSpeed : 0f);
                Vector3 inDir = GetInputDir();
                preCrouchMoveDir = inDir.sqrMagnitude > 0.01f
                    ? inDir.normalized
                    : (curMag > 0.5f ? curFlat.normalized : (playerModel != null ? playerModel.forward : orientation.forward));
                lastMovingForLongJumpTime = Time.time;
            }
        }

        // Continuously check ground-exclusive Slide initiation when fast or on a downward slope while holding Crouch
        TryEvaluateSlideStart();

        StateHandler();

        if (!groundPounding && GameInput.WasDivePressedThisFrame(DiveKey))
        {
            if (!diving && !alreadyDived)
            {
                if (sliding) StopSlide(keepVelocity: false);
                TryDive();
            }
        }

        // Detect if dash (ground slide + sprint is handled via TryEvaluateSlideStart / StartSlide)
        if (!groundPounding && GameInput.WasSprintPressedThisFrame(sprintKey))
        {
            if (Time.time - lastShiftPress <= doubleTapWindow && unlockedDash)
            {
                state = MovementState.dashing;
                TryDash();
            }

            lastShiftPress = Time.time;
        }

        UpdateScaleAndHitbox();
        wasGroundedPrevFrame = grounded;
        UpdateAnimator();
    }

    
    private void UpdateAnimator()
    {
        if (animator == null)
        {
            return;
        }



        Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        bool isMoving = grounded && flatVel.magnitude > 0.7f;

        animator.SetBool(IdleHash, !isMoving && !diving && !sliding && !groundPounding && grounded && !wallRunning);
        animator.SetBool(WalkHash, isMoving && !diving && !sliding && !groundPounding && grounded && !wallRunning && !sprinting);
        animator.SetBool(RunHash, isMoving && !diving && !sliding && !groundPounding && grounded && !wallRunning && sprinting);
        
        if (isMoving && !diving && !sliding && !groundPounding && grounded && !wallRunning && sprinting && unlockedSprint)
        {
            animator.SetFloat(speedHash, 1.5f);
        }

        animator.SetBool(JumpHash, (hasJumped || backflipping || longJumping) && !diving && !sliding && !groundPounding && !grounded && !wallRunning);
        // Use Dive animation as placeholder for Slide; use Falling animation as placeholder for Ground Pound so combos reset cleanly.
        animator.SetBool(DiveHash, (diving || sliding) && !groundPounding && !wallRunning);
        animator.SetBool(FallHash, groundPounding || (!diving && !sliding && !grounded && !wallRunning));
        if (!grounded || !sprinting || diving || sliding || groundPounding || wallRunning)
        {
            animator.SetFloat(speedHash, 1f);
        }
        
        animator.SetBool(doubleJHash, hasDoubleJumped && !groundPounding);
        //animator.SetBool(DJFallHash, hasDoubleJumped);     
        
        
        if (hasDoubleJumped)
        {
            if (Time.time - djTime > 0.2f)
            {
                hasDoubleJumped = false;
            }
        }
        
    }
    
   
    
    private Vector3 GetInputDir()
    {
        Vector3 camF = orientation.forward;
        camF.y = 0f;
        camF.Normalize();
        Vector3 camR = orientation.right;
        camR.y = 0f; camR.Normalize();
        return (camF * vertical + camR * horizontal).normalized;
    }

    private void RotateToInput()
    {
        if (!movementEnabled || dashing || diving || longJumping || groundPounding || ledgeGrabbing || mantling || tripleJumpSpinCoroutine != null) return;
        if (wallJumpLocked)
        {
            if (playerModel != null && wallJumpLockDir.sqrMagnitude > 0.001f)
            {
                playerModel.rotation = Quaternion.LookRotation(wallJumpLockDir);
            }
            return;
        }
        Vector3 inputDir = GetInputDir();
        if (inputDir.sqrMagnitude < 0.01f) return;
        Quaternion target = Quaternion.LookRotation(inputDir);
        playerModel.rotation = Quaternion.RotateTowards(playerModel.rotation, target, turnspeed * Time.deltaTime);
    }

    private void FixedUpdate()
    {
        // Applied here (after every Update-driven velocity write, e.g. dive/dash) so nothing overwrites it this frame.
        if (hasPendingKnockback)
        {
            hasPendingKnockback = false;
            rb.linearVelocity = Vector3.zero;
            rb.AddForce(pendingKnockback, ForceMode.VelocityChange);
        }

        if (ledgeGrabbing || mantling)
        {
            rb.useGravity = false;
            rb.linearDamping = 0f;
            return;
        }

        HandleVariableJumpHeight();
        ApplyDrag();
        if (sliding)
        {
            UpdateSlidePhysics(Time.fixedDeltaTime);
            return;
        }
        if (longJumping)
        {
            UpdateLongJumpPhysics(Time.fixedDeltaTime);
            return;
        }
        Movement();
        SpeedControl();
    }

    private void ApplyDrag()
    {
        if (wallRunning)
        {
            alreadyDived = false;
            alreadyGroundPounded = false;
            doubleJumpedFromLongJump = false;
            doubleJumpedFromDive = false;
            coyoteJumpMomentumActive = false;
            return;
        }
        if (groundPounding || sliding)
        {
            rb.linearDamping = 0f;
            return;
        }
        if (InKnockback)
        {
            rb.linearDamping = 1;
            return;
        }
        if (grounded && !dashing && !sliding && !diving)
        {
            rb.linearDamping = (InLandingMomentumGrace && rb.linearVelocity.y <= 0.5f) ? landingGraceDrag : groundDrag;
        }
        else
            rb.linearDamping = 1;

    }

    public bool cantJumpWallRun = false;
    public bool coyoteJumped = false;
    private void Inputs()
    {
        Vector2 moveInput = GameInput.ReadMove();
        horizontal = moveInput.x;
        vertical = moveInput.y;

        if (ledgeGrabbing || mantling) return;

        // Ground Pound cancels (allowed during either wind-up or downward plummet)
        if (groundPounding)
        {
            if (GameInput.WasJumpPressedThisFrame(jumpKey) && !grounded && JumpsLeft > 0 && readyToJump && unlockedJump && movementEnabled)
            {
                CancelGroundPound();
                Jump(isCoyoteJump: false);
                Invoke(nameof(ResetJump), jumpCooldown);
                return;
            }

            if (GameInput.WasDivePressedThisFrame(DiveKey) && unlockedDive && !alreadyDived && movementEnabled)
            {
                CancelGroundPound();
                TryDive(fromGroundPound: true);
                return;
            }
            return;
        }

        if (GameInput.WasJumpPressedThisFrame(jumpKey) && readyToJump && unlockedJump && !diving)
        {
            if (!movementEnabled) return;

            if (grounded)
            {
                bool crouchPressedSimultaneously = GameInput.WasCrouchPressedThisFrame(crouchKey);
                bool backflipReady = unlockedBackflip && !sliding && GameInput.IsCrouchHeld(crouchKey) &&
                                     crouchHeldOnGroundTime >= backflipRequiredCrouchTime;
                if (backflipReady)
                {
                    ExecuteBackflip();
                    return;
                }

                bool recentMovingForLongJump = (Time.time - lastMovingForLongJumpTime <= 0.28f) &&
                                               preCrouchMoveSpeed >= longJumpMinMoveSpeed;
                bool withinLongJumpWindow = crouchPressedSimultaneously ||
                                            (Time.time - lastCrouchPressForComboTime <= longJumpComboWindow);

                if (unlockedLongJump && withinLongJumpWindow && recentMovingForLongJump)
                {
                    ExecuteLongJump();
                    return;
                }

                if (sliding) StopSlide(keepVelocity: true);
                canCoyoteJump = false;
                Jump(isCoyoteJump: false);
                Invoke(nameof(ResetJump), jumpCooldown);
            }
            else if (canCoyoteJump)
            {
                canCoyoteJump = false;
                Jump(isCoyoteJump: true);
                Invoke(nameof(ResetJump), jumpCooldown);
            }
            else if (!cantJumpWallRun)
            {
                if (IsWallJumpUnlocked && TryFindDedicatedWallJumpHit(out Vector3 wallNormal))
                {
                    if (longJumping) CancelLongJump();
                    if (backflipping) backflipping = false;
                    ExecuteDedicatedWallJump(wallNormal);
                    return;
                }

                if (JumpsLeft > 0)
                {
                    bool wasLongJumping = longJumping;
                    if (longJumping) CancelLongJump();
                    if (backflipping) backflipping = false;
                    Jump(isCoyoteJump: false, fromLongJump: wasLongJumping);
                    Invoke(nameof(ResetJump), jumpCooldown);
                }
            }
        }

        // Ground Pound trigger when airborne (including cancelling out of any phase of an airborne Dive); Ground Crouch / Slide when grounded
        if (GameInput.WasCrouchPressedThisFrame(crouchKey) && movementEnabled)
        {
            if (!grounded && !wallRunning && (!dashing || diving) && (diving || !alreadyGroundPounded) && !InKnockback)
            {
                if (diving) StopDiveForGroundPound();
                if (longJumping) CancelLongJump();
                if (backflipping) backflipping = false;
                TryGroundPound();
                return;
            }

            if (grounded && unlockedCrouch && !sliding && !diving && !dashing && !longJumping && !backflipping)
            {
                lastCrouchPressForComboTime = Time.time;
                if (GameInput.IsCrouchHeld(crouchKey) && !TryEvaluateSlideStart() && CanEnterCrouchState())
                {
                    rb.AddForce(Vector3.down, ForceMode.Impulse);
                    if (!crouching) gm?.RecordMoveUsed("Crouch");
                    crouching = true;
                    sliding = false;
                    moveSpeed = crouchSpeed;
                }
            }
        }
    }

    private bool CanEnterCrouchState()
    {
        if (!grounded || !unlockedCrouch || !movementEnabled || IsDead || InKnockback) return false;
        if (!GameInput.IsCrouchHeld(crouchKey)) return false;
        if (sliding || diving || dashing || wallRunning || groundPounding || ledgeGrabbing || mantling ||
            longJumping || backflipping || tripleJumping)
            return false;
        if (Time.time - lastJumpTime <= 0.2f) return false;
        if (IsEligibleToStartSlideNow()) return false;

        // Lowest priority: delay Crouch while moving right after pressing Crouch so Long Jump / Slide execute unobstructed.
        bool inMoveComboGrace = (Time.time - lastCrouchPressForComboTime) < crouchMoveGraceDelay;
        bool movingOrRecent = HasDirectionalMoveInput || (Time.time - lastMovingForLongJumpTime) <= 0.2f;
        if (inMoveComboGrace && movingOrRecent) return false;

        return true;
    }

    private void CaptureBodyColliders()
    {
        bodyCapsuleColliders.Clear();
        bodyBoxColliders.Clear();

        foreach (CapsuleCollider col in GetComponentsInChildren<CapsuleCollider>(true))
        {
            if (col == null || col.isTrigger || col.height < 0.5f) continue;
            bodyCapsuleColliders.Add(new CapsuleColliderState
            {
                collider = col,
                baseHeight = col.height,
                baseCenter = col.center,
                baseRadius = col.radius
            });
        }

        if (bodyCapsuleColliders.Count == 0)
        {
            foreach (BoxCollider col in GetComponentsInChildren<BoxCollider>(true))
            {
                if (col == null || col.isTrigger || col.size.y < 0.5f) continue;
                bodyBoxColliders.Add(new BoxColliderState
                {
                    collider = col,
                    baseSize = col.size,
                    baseCenter = col.center
                });
            }
        }
    }

    private void ApplyColliderHitboxShrink(bool shrink)
    {
        if (shrink == colliderCurrentlyShrunk) return;
        colliderCurrentlyShrunk = shrink;

        float ratio = startYscale > 0.01f ? Mathf.Clamp(crouchYScale / startYscale, 0.35f, 0.9f) : 0.5f;

        for (int i = 0; i < bodyCapsuleColliders.Count; i++)
        {
            CapsuleColliderState s = bodyCapsuleColliders[i];
            if (s.collider == null) continue;
            if (shrink)
            {
                float baseBottom = s.baseCenter.y - s.baseHeight * 0.5f;
                float targetHeight = Mathf.Max(0.2f, s.baseHeight * ratio);
                s.collider.radius = Mathf.Min(s.baseRadius, targetHeight * 0.48f);
                s.collider.height = Mathf.Max(s.collider.radius * 2f, targetHeight);
                s.collider.center = new Vector3(s.baseCenter.x, baseBottom + s.collider.height * 0.5f, s.baseCenter.z);
            }
            else
            {
                s.collider.radius = s.baseRadius;
                s.collider.height = s.baseHeight;
                s.collider.center = s.baseCenter;
            }
        }

        for (int i = 0; i < bodyBoxColliders.Count; i++)
        {
            BoxColliderState b = bodyBoxColliders[i];
            if (b.collider == null) continue;
            if (shrink)
            {
                float baseBottom = b.baseCenter.y - b.baseSize.y * 0.5f;
                float targetH = Mathf.Max(0.2f, b.baseSize.y * ratio);
                b.collider.size = new Vector3(b.baseSize.x, targetH, b.baseSize.z);
                b.collider.center = new Vector3(b.baseCenter.x, baseBottom + targetH * 0.5f, b.baseCenter.z);
            }
            else
            {
                b.collider.size = b.baseSize;
                b.collider.center = b.baseCenter;
            }
        }
    }

    private void UpdateScaleAndHitbox()
    {
        bool inNonCrouchAbility =
            !grounded || sliding || diving || dashing || groundPounding ||
            wallRunning || ledgeGrabbing || mantling || longJumping || backflipping || tripleJumping ||
            InKnockback || (Time.time - lastJumpTime <= 0.2f);

        // Slide and Dive shrink the collider hitbox cleanly without squashing the visual model.
        bool wantsHitboxOnlyShrink = !groundPounding && !ledgeGrabbing && !mantling && !InKnockback &&
                                     (diving || (grounded && sliding));
        ApplyColliderHitboxShrink(wantsHitboxOnlyShrink);

        if (inNonCrouchAbility)
        {
            // Immediately remove any Crouch squash model distortion on non-crouch abilities.
            transform.localScale = startScale;
            return;
        }

        if (crouching && GameInput.IsCrouchHeld(crouchKey) && unlockedCrouch)
        {
            transform.localScale = Vector3.Lerp(transform.localScale, crouchScale, 10f * Time.deltaTime);
            if (transform.localScale.y < crouchYScale + 0.08f)
            {
                transform.localScale = new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);
            }
        }
        else if (transform.localScale.y < startYscale - 0.001f)
        {
            if (CanUncrouch())
            {
                crouching = false;
                transform.localScale = Vector3.Lerp(transform.localScale, startScale, 10f * Time.deltaTime);
                if (transform.localScale.y > startYscale - 0.1f)
                {
                    transform.localScale = new Vector3(transform.localScale.x, startYscale, transform.localScale.z);
                }
            }
            else
            {
                transform.localScale = new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);
            }
        }
        else if (transform.localScale != startScale)
        {
            transform.localScale = startScale;
        }
    }

    public bool sprinting = false;

    private void StateHandler()
    {
        //Mode - WallRunning
        if (wallRunning && unlockedWallRun)
        {
            if (diving)
            {
                CancelDive();
            }
            state = MovementState.wallRunning;
            moveSpeed = sprintSpeed;
        }

        else if (unlockedDive && diving)
        {
            crouching = false;
            sliding = false;
            state = MovementState.diving;
            moveSpeed = diveSpeed;
        }

        //Mode - Sliding (mutually exclusive with Crouching)
        else if (grounded && sliding && unlockedSlide)
        {
            crouching = false;
            state = MovementState.sliding;
            moveSpeed = Mathf.Max(crouchSpeed, currentSlideSpeed);
            sprinting = false;
        }

        //Mode - Crouching (strictly lowest priority on ground)
        else if (CanEnterCrouchState())
        {
            if (!crouching) gm?.RecordMoveUsed("Crouch");
            crouching = true;
            state = MovementState.crouching;
            moveSpeed = crouchSpeed;
            sprinting = false;
        }

        //Mode - Walking
        else if (grounded && !GameInput.IsSprintHeld(sprintKey))
        {
            crouching = false;
            state = MovementState.walking;
            moveSpeed = walkSpeed;
            sprinting = false;
        }

        //Mode - Sprinting
        else if (grounded && GameInput.IsSprintHeld(sprintKey) && unlockedSprint)
        {
            crouching = false;
            float flatMag = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude;
            if (!sprinting && flatMag > 1.5f)
            {
                gm?.RecordMoveUsed("Sprint");
            }
            state = MovementState.sprinting;
            sprinting = true;
            moveSpeed = sprintSpeed;
        }
        else
        {
            crouching = false;
            state = MovementState.air;
            if (moveSpeed < walkSpeed) moveSpeed = walkSpeed;
        }
    }

    public float groundAccel = 7f;
    public float groundDecel = 12f;

    private void Movement()
    {
        if (groundPounding)
        {
            rb.useGravity = false;
            return;
        }
        if (movementEnabled)
        {



            float speed = moveSpeed * SpeedMultiplier;
            Vector3 dir = GetInputDir();
            moveDirection = dir;

            if (grounded && !OnSlope() && !dashing && !sliding && !diving && !InKnockback)
            {
                Vector3 flat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                Vector3 target = dir * speed;
                if (InLandingMomentumGrace && flat.magnitude > speed)
                {
                    // During landing momentum grace, preserve high speed while letting player steer smoothly (no walkSpeed snap).
                    float preservedSpeed = Mathf.Min(maxChainMomentumSpeed, flat.magnitude);
                    if (dir.sqrMagnitude > 0.01f)
                    {
                        Vector3 steeredDir = Vector3.Slerp(flat.normalized, dir.normalized, 6f * Time.fixedDeltaTime);
                        flat = steeredDir * preservedSpeed;
                    }
                }
                else
                {
                    float rate = dir.sqrMagnitude > 0.01f ? groundAccel : groundDecel;
                    flat = Vector3.MoveTowards(flat, target, rate * Time.fixedDeltaTime);
                }
                rb.linearVelocity = new Vector3(flat.x, rb.linearVelocity.y, flat.z);
            }

            moveDirection = orientation.forward * vertical + orientation.right * horizontal;

            // Steering forces would fight the launch, so skip them while knocked back.
            if (InKnockback)
            {
                rb.useGravity = true;
                return;
            }

            if (OnSlope() && !exitingSlope)
            {
                rb.AddForce(GetSlopeMoveDirection() * speed * 20f, ForceMode.Force);

                if (rb.linearVelocity.y > 0f)
                {
                    rb.AddForce(Vector3.down * 80f, ForceMode.Force);
                }
            }

            else if (grounded && (!InLandingMomentumGrace || new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude < speed))
            {
                rb.AddForce(moveDirection.normalized * speed * 10f, ForceMode.Force);
            }
            else if (!grounded)
            {
                if (wallJumpLocked)
                {
                    doubleJumpedFromLongJump = false;
                    // Lock horizontal trajectory away from the wall until just before the jump peak (without inheriting runaway speed).
                    float lockedSpeed = Mathf.Max(wallJumpOutSpeed, sprintSpeed * 1.08f) * SpeedMultiplier;
                    rb.linearVelocity = new Vector3(wallJumpLockDir.x * lockedSpeed, rb.linearVelocity.y, wallJumpLockDir.z * lockedSpeed);
                }
                else if (doubleJumpedFromLongJump && longJumpDoubleJumpCarrySpeed > speed + 0.05f)
                {
                    // Carry Long Jump speed cleanly through Double Jump without surging above entry speed.
                    longJumpDoubleJumpCarrySpeed = Mathf.MoveTowards(longJumpDoubleJumpCarrySpeed, speed, 0.35f * Time.fixedDeltaTime);
                    Vector3 currentFlat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                    Vector3 inputDir = GetInputDir();
                    Vector3 nextDir = currentFlat.sqrMagnitude > 0.001f ? currentFlat.normalized : (playerModel != null ? playerModel.forward : orientation.forward);
                    if (inputDir.sqrMagnitude > 0.01f)
                    {
                        nextDir = Vector3.Slerp(nextDir, inputDir.normalized, 6f * airMultiplier * Time.fixedDeltaTime).normalized;
                    }
                    rb.linearVelocity = new Vector3(nextDir.x * longJumpDoubleJumpCarrySpeed, rb.linearVelocity.y, nextDir.z * longJumpDoubleJumpCarrySpeed);
                }
                else
                {
                    doubleJumpedFromLongJump = false;
                    rb.AddForce(moveDirection.normalized * speed * airMultiplier * 10f, ForceMode.Force);
                }
            }

            rb.useGravity = !OnSlope();
        }
    }

    public void SpeedControl()
    {
        // The speed clamp would erase the knockback impulse, so it waits until the knockback lock ends.
        if (InKnockback || groundPounding || ledgeGrabbing || mantling) return;

        float speed = moveSpeed * SpeedMultiplier;

        //Limit slope speed
        if (OnSlope() && !exitingSlope)
        {
            if (rb.linearVelocity.magnitude > speed)
            {
                rb.linearVelocity = rb.linearVelocity.normalized * speed;
            }
        }

        //Limit on ground or in air
        else
        {

            if (!grounded && !dashing && !diving)
            {
                Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                float airMax;
                if (wallJumpLocked)
                {
                    airMax = Mathf.Max(speed, Mathf.Max(wallJumpOutSpeed, sprintSpeed * 1.08f) * SpeedMultiplier);
                }
                else if (tripleJumping)
                {
                    airMax = Mathf.Max(speed * 1.65f, tripleJumpHorizCap);
                }
                else if (doubleJumpedFromLongJump)
                {
                    airMax = Mathf.Max(speed, longJumpDoubleJumpCarrySpeed);
                }
                else if (doubleJumpedFromDive)
                {
                    airMax = Mathf.Max(speed, diveDoubleJumpCarrySpeed);
                }
                else if (backflipping)
                {
                    airMax = Mathf.Max(speed, Mathf.Max(walkSpeed, backflipBackwardSpeed) * SpeedMultiplier);
                }
                else if (coyoteJumpMomentumActive)
                {
                    airMax = speed * coyoteJumpAirSpeedMultiplier;
                }
                else
                {
                    airMax = speed * normalAirSpeedMultiplier;
                }

                airMax = Mathf.Min(airMax, maxChainMomentumSpeed);
                if (tripleJumping)
                {
                    airMax = Mathf.Max(airMax, Mathf.Max(speed * 1.65f, tripleJumpHorizCap));
                }

                if (flatVel.magnitude > airMax)
                {
                    Vector3 limitedVel = flatVel.normalized * airMax;
                    rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
                }
            }
            else if (grounded)
            {
                Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                float graceCap = Mathf.Min(maxChainMomentumSpeed, Mathf.Max(speed, landingPreservedSpeed));
                float maxAllowed = InLandingMomentumGrace ? graceCap : speed;

                // Preserve true landing speed during grace (never exceeds what Yo entered with); otherwise clamp to walk/sprint speed
                if (flatVel.magnitude > maxAllowed && !dashing && !sliding && !diving)
                {
                    Vector3 limitedVel = flatVel.normalized * maxAllowed;
                    rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
                }
            }
            // }
        }
    }

    private void ResetJumpChain(bool keepActiveTripleJumpFlag = false)
    {
        jumpChainStep = 0;
        jumpChainAwaitingLanding = false;
        leftGroundSinceChainJump = false;
        jumpChainLandTime = float.NegativeInfinity;
        if (!keepActiveTripleJumpFlag)
        {
            StopTripleJumpVisualAndFlag();
        }
    }

    private void StopTripleJumpVisualAndFlag()
    {
        tripleJumping = false;
        tripleJumpHorizCap = 0f;
        if (tripleJumpSpinCoroutine != null)
        {
            StopCoroutine(tripleJumpSpinCoroutine);
            tripleJumpSpinCoroutine = null;
            if (playerModel != null) playerModel.localRotation = tripleJumpSavedLocalRot;
        }
    }

    private IEnumerator TripleJumpSpinRoutine()
    {
        if (playerModel == null) yield break;
        tripleJumpSavedLocalRot = playerModel.localRotation;
        float elapsed = 0f;
        float dur = Mathf.Max(0.15f, tripleJumpSpinDuration);
        while (elapsed < dur && tripleJumping && !grounded && !wallRunning && !diving && !ledgeGrabbing && !groundPounding && !InKnockback)
        {
            float t = Mathf.Clamp01(elapsed / dur);
            playerModel.localRotation = tripleJumpSavedLocalRot * Quaternion.Euler(360f * t, tripleJumpTwirlDegrees * t, 0f);
            elapsed += Time.deltaTime;
            yield return null;
        }
        if (playerModel != null) playerModel.localRotation = tripleJumpSavedLocalRot;
        tripleJumpSpinCoroutine = null;
    }

    private void Jump(bool isCoyoteJump = false, bool fromLongJump = false, bool fromDive = false)
    {
        lastJumpTime = Time.time;
        lastGroundTime = -10f;
        landingMomentumGraceEndTime = float.NegativeInfinity;
        landingPreservedSpeed = 0f;
        crouching = false;
        if (!unlockedJump || !movementEnabled)
        {
            return;
        }
        if (OnSlope())
        {
            exitingSlope = true;
        }
        readyToJump = false;

        bool countsAsGroundJump = grounded || isCoyoteJump;

        // Any valid jump (including Double Jump out of a Dive) refreshes Dive so Jump->Dive->Jump->Dive chains work cleanly
        // without enabling infinite mid-air Dive loops when out of jumps.
        alreadyDived = false;

        bool isTripleJump = false;
        Vector3 tripleJumpLaunchDir = Vector3.forward;
        Vector3 flatVelAtTakeoff = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

        if (!countsAsGroundJump)
        {
            // Standard 3D Mario rules: mid-air Double Jump breaks the grounded Triple Jump chain.
            ResetJumpChain();
            // Consuming Double Jump resets the same-wall Wall Jump restriction and refreshes Ground Pound.
            hasUsedWallJumpSinceReset = false;
            wallJumpLocked = false;
            alreadyGroundPounded = false;
            coyoteJumpMomentumActive = false;

            Vector3 airFlat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            if (fromLongJump && airFlat.sqrMagnitude > 0.01f)
            {
                // Preserve Long Jump's horizontal speed into Double Jump without accelerating above it.
                float baseAir = Mathf.Max(walkSpeed, moveSpeed) * SpeedMultiplier;
                float carriedSpeed = Mathf.Clamp(airFlat.magnitude * longJumpDoubleJumpCarryMultiplier, baseAir * 1.05f, maxChainMomentumSpeed);
                Vector3 carryDir = airFlat.normalized;
                rb.linearVelocity = new Vector3(carryDir.x * carriedSpeed, 0f, carryDir.z * carriedSpeed);
                longJumpDoubleJumpCarrySpeed = carriedSpeed;
                doubleJumpedFromLongJump = true;
                doubleJumpedFromDive = false;
            }
            else if (fromDive)
            {
                // Middle-ground Dive -> Double Jump carry (using boosted speed when launched out of a Ground Pound).
                doubleJumpedFromLongJump = false;
                float normalMove = (unlockedSprint && GameInput.IsSprintHeld(sprintKey)) ? sprintSpeed : walkSpeed;
                moveSpeed = normalMove;
                float baseNormalSpeed = normalMove * SpeedMultiplier;
                float diveRefSpeed = Mathf.Max(diveSpeed * SpeedMultiplier, activeDiveHorizontalSpeed * SpeedMultiplier);
                float diveEntrySpeed = airFlat.sqrMagnitude > 0.01f ? Mathf.Max(airFlat.magnitude, diveRefSpeed) : diveRefSpeed;
                float blendFactor = activeDiveFromGroundPound
                    ? groundPoundDiveDoubleJumpCarryMultiplier
                    : diveDoubleJumpCarryMultiplier;
                float blended = Mathf.Lerp(baseNormalSpeed, Mathf.Max(baseNormalSpeed, diveEntrySpeed), blendFactor);
                diveDoubleJumpCarrySpeed = Mathf.Clamp(
                    blended,
                    baseNormalSpeed * (activeDiveFromGroundPound ? 1.32f : 1.18f),
                    Mathf.Min(maxChainMomentumSpeed, Mathf.Max(diveRefSpeed, baseNormalSpeed * 1.55f)));
                doubleJumpedFromDive = true;
                Vector3 carryDir = airFlat.sqrMagnitude > 0.01f
                    ? airFlat.normalized
                    : (playerModel != null ? playerModel.forward : orientation.forward);
                rb.linearVelocity = new Vector3(carryDir.x * diveDoubleJumpCarrySpeed, 0f, carryDir.z * diveDoubleJumpCarrySpeed);
            }
            else
            {
                doubleJumpedFromLongJump = false;
                doubleJumpedFromDive = false;
                rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            }
            hasDoubleJumped = true;
            djTime = Time.time;
            JumpsLeft = Mathf.Max(0, JumpsLeft - 1);
        }
        else
        {
            doubleJumpedFromLongJump = false;
            doubleJumpedFromDive = false;
            coyoteJumpMomentumActive = isCoyoteJump;
            StopTripleJumpVisualAndFlag();
            coyoteJumped = isCoyoteJump;
            JumpsLeft = Mathf.Max(0, JumpCount - 1);

            bool hasTripleJumpUnlocked = unlockedTripleJump || JumpCount > 1;
            if (hasTripleJumpUnlocked && !InKnockback)
            {
                Vector3 inDir = GetInputDir();
                inDir.y = 0f;
                bool hasMoveInput = inDir.sqrMagnitude > 0.04f;
                float flatSpeed = flatVelAtTakeoff.magnitude;
                if (Time.time - lastAirTimestamp < 0.15f)
                {
                    flatSpeed = Mathf.Max(flatSpeed, preLandHorizSpeed);
                }

                float effectiveSpeed = Mathf.Max(flatSpeed, hasMoveInput ? moveSpeed * SpeedMultiplier : 0f);
                Vector3 currentDir = hasMoveInput
                    ? inDir.normalized
                    : (flatVelAtTakeoff.sqrMagnitude > 0.25f ? flatVelAtTakeoff.normalized : Vector3.zero);

                bool withinLandGrace = !jumpChainAwaitingLanding && (Time.time - jumpChainLandTime <= tripleJumpLandGraceDuration);
                bool canContinueChain = (jumpChainStep == 1 || jumpChainStep == 2) &&
                                        withinLandGrace &&
                                        effectiveSpeed >= tripleJumpMinMoveSpeed &&
                                        currentDir != Vector3.zero &&
                                        Vector3.Dot(currentDir, jumpChainDir) >= tripleJumpMinDirectionDot;

                if (canContinueChain)
                {
                    jumpChainStep++;
                    jumpChainDir = currentDir;
                }
                else if (effectiveSpeed >= tripleJumpMinMoveSpeed && currentDir != Vector3.zero)
                {
                    jumpChainStep = 1;
                    jumpChainDir = currentDir;
                }
                else
                {
                    jumpChainStep = 0;
                }

                jumpChainAwaitingLanding = jumpChainStep > 0;
                leftGroundSinceChainJump = false;

                if (jumpChainStep == 3)
                {
                    isTripleJump = true;
                    tripleJumping = true;
                    tripleJumpLaunchDir = currentDir;
                }
            }
            else
            {
                ResetJumpChain();
            }
        }

        VoiceDirector.PlayYoJump(isTripleJump || !countsAsGroundJump);
        gm?.RecordMoveUsed(isTripleJump ? "JumpChain" : (countsAsGroundJump ? "Jump" : "DoubleJump"));

        canCoyoteJump = false;
        timeRanOut = true;
        coyoteTimeCurr = coyoteTimeMax;
        hasJumped = true;
        actuallyJumped = true;

        if (isTripleJump)
        {
            // Keep Triple Jump full height consistent even on rhythmic Jump taps (just like Backflip/Long Jump).
            isVariableJumpActive = false;
            variableJumpCutApplied = false;

            float appliedUpForce = jumpForce * tripleJumpForceMultiplier;
            float baseMoveCap = moveSpeed * SpeedMultiplier;
            float desiredTripleSpeed = Mathf.Max(
                flatVelAtTakeoff.magnitude + tripleJumpForwardBoost,
                Mathf.Max(baseMoveCap * tripleJumpSpeedMultiplier, tripleJumpMinForwardSpeed));
            float finalTripleSpeed = Mathf.Min(maxChainMomentumSpeed, desiredTripleSpeed);
            tripleJumpHorizCap = Mathf.Max(baseMoveCap * 1.65f, finalTripleSpeed);

            if (playerModel != null)
            {
                playerModel.rotation = Quaternion.LookRotation(tripleJumpLaunchDir);
            }

            rb.linearVelocity = new Vector3(
                tripleJumpLaunchDir.x * finalTripleSpeed,
                appliedUpForce,
                tripleJumpLaunchDir.z * finalTripleSpeed);
            rb.AddForce(transform.up * appliedUpForce, ForceMode.Impulse);

            if (tripleJumpSpinCoroutine != null) StopCoroutine(tripleJumpSpinCoroutine);
            tripleJumpSpinCoroutine = StartCoroutine(TripleJumpSpinRoutine());
        }
        else
        {
            ActivateVariableJump();

            rb.linearVelocity = new Vector3(rb.linearVelocity.x, jumpForce, rb.linearVelocity.z);
            rb.AddForce(transform.up * jumpForce, ForceMode.Impulse);

            // Enforce soft asymptotic ceiling on horizontal jump-chain speed (never multiplies indefinitely).
            Vector3 postJumpFlat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            if (postJumpFlat.magnitude > maxChainMomentumSpeed)
            {
                Vector3 capped = postJumpFlat.normalized * maxChainMomentumSpeed;
                rb.linearVelocity = new Vector3(capped.x, rb.linearVelocity.y, capped.z);
            }
        }
    }

    public void ActivateVariableJump()
    {
        if (!enableVariableJumpHeight)
        {
            isVariableJumpActive = false;
            variableJumpCutApplied = false;
            return;
        }
        lastJumpTime = Time.time;
        isVariableJumpActive = true;
        variableJumpCutApplied = false;
    }

    private void HandleVariableJumpHeight()
    {
        if (!isVariableJumpActive) return;

        bool pastTakeoffGrace = (Time.time - lastJumpTime) > groundedTakeoffGrace;
        if ((pastTakeoffGrace && grounded) || wallRunning || groundPounding || diving || ledgeGrabbing || mantling || InKnockback)
        {
            isVariableJumpActive = false;
            variableJumpCutApplied = false;
            return;
        }

        // Wait a short minimum hold window so brief physics frames right after AddForce(Impulse) have integrated.
        float elapsed = Time.time - lastJumpTime;
        if (elapsed < minVariableJumpHoldTime) return;

        if (rb.linearVelocity.y <= 0.1f)
        {
            isVariableJumpActive = false;
            variableJumpCutApplied = false;
            return;
        }

        if (!GameInput.IsJumpHeld(jumpKey))
        {
            if (!variableJumpCutApplied)
            {
                rb.linearVelocity = new Vector3(
                    rb.linearVelocity.x,
                    rb.linearVelocity.y * jumpReleaseVelocityCut,
                    rb.linearVelocity.z);
                variableJumpCutApplied = true;
            }

            if (earlyReleaseExtraGravity > 0f)
            {
                rb.AddForce(Vector3.down * earlyReleaseExtraGravity, ForceMode.Acceleration);
            }
        }
    }

    private void ResetJump()
    {
        readyToJump = true;
        exitingSlope = false;
        coyoteJumped = false;

    }

    

    private void GetBodyVerticalBounds(out Vector3 center, out float halfHeight, out float radius)
    {
        for (int i = 0; i < bodyCapsuleColliders.Count; i++)
        {
            CapsuleCollider col = bodyCapsuleColliders[i].collider;
            if (col != null && col.enabled)
            {
                Bounds b = col.bounds;
                center = b.center;
                halfHeight = Mathf.Max(0.25f, b.extents.y);
                radius = Mathf.Max(0.15f, Mathf.Min(b.extents.x, b.extents.z));
                return;
            }
        }

        for (int i = 0; i < bodyBoxColliders.Count; i++)
        {
            BoxCollider col = bodyBoxColliders[i].collider;
            if (col != null && col.enabled)
            {
                Bounds b = col.bounds;
                center = b.center;
                halfHeight = Mathf.Max(0.25f, b.extents.y);
                radius = Mathf.Max(0.15f, Mathf.Min(b.extents.x, b.extents.z));
                return;
            }
        }

        Vector3 fallbackBase = groundCheck != null ? groundCheck.position : transform.position;
        halfHeight = Mathf.Max(0.25f, playerHeight * 0.5f);
        center = fallbackBase + Vector3.up * (halfHeight - 0.2f);
        radius = 0.45f;
    }

    private bool CheckGrounded()
    {
        GetBodyVerticalBounds(out Vector3 center, out float halfHeight, out float radius);
        float probeRadius = Mathf.Clamp(radius * 0.78f, 0.15f, 0.42f);
        float castDist = Mathf.Max(0.02f, halfHeight - probeRadius) + 0.08f;

        if (Physics.SphereCast(center, probeRadius, Vector3.down, out RaycastHit sphereHit, castDist, whatIsGround, QueryTriggerInteraction.Ignore) &&
            sphereHit.normal.y > 0.35f)
        {
            return true;
        }

        return Physics.Raycast(center, Vector3.down, halfHeight + 0.08f, whatIsGround, QueryTriggerInteraction.Ignore);
    }

    private bool OnSlope()
    {
        GetBodyVerticalBounds(out Vector3 center, out float halfHeight, out _);
        if (Physics.Raycast(center, Vector3.down, out slopeHit, halfHeight + 0.2f, whatIsGround, QueryTriggerInteraction.Ignore))
        {
            float angle = Vector3.Angle(Vector3.up, slopeHit.normal);
            return angle < maxSlopeAngle && angle != 0;
        }

        return false;
    }

    private Vector3 GetSlopeMoveDirection()
    {
        return Vector3.ProjectOnPlane(moveDirection, slopeHit.normal).normalized;
    }

    private bool CanUncrouch()
    {
        //Returns False unless smth is above it, so would be stuck crouched. 
        //Used ! to make it True unless something's above you.
        return !Physics.Raycast(transform.position, Vector3.up, playerHeight + 0.5f);
    }

    /// <summary>
    /// Stops any active dive coroutine and clears dive locks so taking damage or
    /// entering a wall-run cannot leave dive permanently disabled.
    /// </summary>
    public void ResetDiveToken()
    {
        alreadyDived = false;
    }

    public void CancelDive()
    {
        if (diveCoroutine != null)
        {
            StopCoroutine(diveCoroutine);
            diveCoroutine = null;
        }
        diving = false;
        alreadyDived = false;
    }

    private void StopDiveForGroundPound()
    {
        if (diveCoroutine != null)
        {
            StopCoroutine(diveCoroutine);
            diveCoroutine = null;
        }
        diving = false;
        // Keep alreadyDived = true so Dive -> Ground Pound -> Dive infinites are prevented.
    }

    /// <summary>
    /// Refreshes aerial move cooldowns/tokens (Double Jump, Dive, Dash, Ground Pound, Wall Jump, Wall Run)
    /// when launching off a trampoline / bounce pad.
    /// </summary>
    public void RefreshAerialMovesFromBouncePad()
    {
        if (groundPounding) CancelGroundPound();
        CancelDive();
        if (dashCoroutine != null)
        {
            StopCoroutine(dashCoroutine);
            dashCoroutine = null;
        }
        dashing = false;
        canDash = true;
        if (sliding) StopSlide(keepVelocity: false);
        longJumping = false;
        backflipping = false;
        crouching = false;
        isVariableJumpActive = false;
        variableJumpCutApplied = false;

        CancelInvoke(nameof(ResetJump));
        readyToJump = true;
        hasDoubleJumped = false;
        hasJumped = true;
        actuallyJumped = true;
        coyoteTimeCurr = 0f;
        canCoyoteJump = false;
        timeRanOut = true;
        JumpsLeft = Mathf.Max(0, JumpCount - 1);

        alreadyDived = false;
        alreadyGroundPounded = false;
        hasUsedWallJumpSinceReset = false;
        wallJumpLocked = false;
        doubleJumpedFromLongJump = false;
        doubleJumpedFromDive = false;
        coyoteJumpMomentumActive = false;

        if (wallRunScript == null) wallRunScript = GetComponent<WallRunning>();
        if (wallRunScript != null)
        {
            wallRunScript.ForceStopWallRunForLedge();
            wallRunScript.ResetWallRunCooldown();
        }

        if (rb != null) rb.useGravity = true;
    }

    public void UnlockWallJumpLock()
    {
        wallJumpLocked = false;
    }

    private void UpdateWallJumpDirectionLock()
    {
        if (!wallJumpLocked) return;

        bool pastMinLock = (Time.time - wallJumpLockStartTime) >= 0.08f;
        if (grounded || wallRunning || diving || dashing || groundPounding || ledgeGrabbing || mantling || InKnockback ||
            (pastMinLock && rb != null && rb.linearVelocity.y <= wallJumpUnlockVerticalSpeed) ||
            Time.time >= wallJumpLockMaxEndTime)
        {
            wallJumpLocked = false;
        }
    }

    private bool TryFindDedicatedWallJumpHit(out Vector3 wallNormalFlat)
    {
        wallNormalFlat = Vector3.zero;
        if (!unlockedJump || !IsWallJumpUnlocked || !movementEnabled || IsDead) return false;

        GetBodyVerticalBounds(out Vector3 center, out _, out _);
        float bestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < 8; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
            if (!Physics.Raycast(center, dir, out RaycastHit hit, wallJumpCheckDistance, ~0, QueryTriggerInteraction.Ignore))
                continue;

            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (IsForbiddenLedgeTarget(hit.collider)) continue;
            if (Mathf.Abs(hit.normal.y) > 0.35f) continue;

            Vector3 candidateNormal = new Vector3(hit.normal.x, 0f, hit.normal.z);
            if (candidateNormal.sqrMagnitude < 0.001f) continue;
            candidateNormal.Normalize();

            if (!IsWallJumpNormalAllowed(candidateNormal)) continue;

            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                wallNormalFlat = candidateNormal;
                found = true;
            }
        }

        return found;
    }

    private bool IsWallJumpNormalAllowed(Vector3 candidateNormal)
    {
        if (!hasUsedWallJumpSinceReset) return true;
        // Allowed only if the new wall faces at an acute angle opposite of the previous wall jumped off of.
        return Vector3.Angle(-lastWallJumpNormal, candidateNormal) < 89f;
    }

    private void ExecuteDedicatedWallJump(Vector3 wallNormalFlat)
    {
        ResetJumpChain();
        StopSlide(keepVelocity: false);
        crouching = false;
        backflipping = false;
        longJumping = false;
        landingMomentumGraceEndTime = float.NegativeInfinity;
        landingPreservedSpeed = 0f;
        canCoyoteJump = false;
        timeRanOut = true;
        coyoteTimeCurr = coyoteTimeMax;

        hasUsedWallJumpSinceReset = true;
        lastWallJumpNormal = wallNormalFlat;

        // Dedicated Wall Jump does not consume Double Jump and refreshes Dive so Wall Jump -> turn around -> Dive works cleanly.
        alreadyDived = false;
        alreadyGroundPounded = false;

        lastJumpTime = Time.time;
        hasJumped = true;
        actuallyJumped = true;
        readyToJump = false;
        Invoke(nameof(ResetJump), jumpCooldown);

        doubleJumpedFromLongJump = false;
        doubleJumpedFromDive = false;
        coyoteJumpMomentumActive = false;
        wallJumpLocked = true;
        wallJumpLockDir = wallNormalFlat;
        wallJumpLockStartTime = Time.time;
        wallJumpLockMaxEndTime = Time.time + wallJumpMaxLockDuration;

        float outSpeed = Mathf.Max(wallJumpOutSpeed, sprintSpeed * 1.08f) * SpeedMultiplier;
        rb.useGravity = true;
        rb.linearVelocity = new Vector3(wallNormalFlat.x * outSpeed, 0f, wallNormalFlat.z * outSpeed);
        rb.AddForce(Vector3.up * wallJumpUpForce, ForceMode.VelocityChange);
        ActivateVariableJump();

        if (playerModel != null)
        {
            playerModel.rotation = Quaternion.LookRotation(wallNormalFlat);
        }

        VoiceDirector.PlayYoJump(true);
        gm?.RecordMoveUsed("WallJump");
    }

    private void TryDive(bool fromGroundPound = false)
    {
        if (!unlockedDive || !movementEnabled) return;
        if (alreadyDived || diving || state == MovementState.diving || wallRunning || ledgeGrabbing || mantling) return;
        ResetJumpChain();
        doubleJumpedFromLongJump = false;
        doubleJumpedFromDive = false;
        coyoteJumpMomentumActive = false;
        if (fromGroundPound)
        {
            // Allow Dives launched out of a Ground Pound to be cancelled into Ground Pound;
            // Dive() still sets alreadyDived = true so Dive -> Ground Pound -> Dive infinites stay blocked.
            alreadyGroundPounded = false;
        }
        if (dashing)
        {
            if (dashCoroutine != null)
            {
                StopCoroutine(dashCoroutine);
                dashCoroutine = null;
            }
            dashing = false;
        }
        if (sliding) StopSlide(keepVelocity: false);
        if (longJumping) CancelLongJump();
        if (backflipping) backflipping = false;
        if (diveCoroutine != null) StopCoroutine(diveCoroutine);
        diveCoroutine = StartCoroutine(Dive(fromGroundPound));
    }

    public IEnumerator Dive(bool fromGroundPound = false)
    {
        if (wallRunning)
        {
            diveCoroutine = null;
            yield break;
        }
        hasJumped = false;
        crouching = false;
        sliding = false;
        landingMomentumGraceEndTime = float.NegativeInfinity;
        moveSpeed = diveSpeed;

        float timeElapsed = 0f;

        diving = true;
        alreadyDived = true;
        gm?.RecordMoveUsed("Dive");

        float steerInfluence = 0.3f;
        float effectiveDiveSpeed = fromGroundPound
            ? Mathf.Max(diveSpeed * groundPoundDiveForwardMultiplier, groundPoundDiveMinSpeed)
            : diveSpeed;
        activeDiveFromGroundPound = fromGroundPound;
        activeDiveHorizontalSpeed = effectiveDiveSpeed;

        Vector3 diveDir = playerModel != null ? playerModel.forward : orientation.forward;
        if (diveDir == Vector3.zero) diveDir = orientation.forward;
        diveDir.y = 0f;
        diveDir = diveDir.normalized;

        // Initial boost (Ground Pound cancel zeroes fall momentum and applies an Odyssey-style forward/upward burst).
        VoiceDirector.PlayYoJump(false);
        if (fromGroundPound)
        {
            rb.useGravity = true;
            rb.linearVelocity = new Vector3(
                diveDir.x * effectiveDiveSpeed,
                groundPoundDiveUpwardBoost,
                diveDir.z * effectiveDiveSpeed);
        }
        else
        {
            if (!grounded && rb.linearVelocity.y <= 0f)
            {
                rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            }
            rb.AddForce(0f, 15f, 0f, ForceMode.Impulse);
        }

        bool transitionedToSlide = false;
        while (diving)
        {
            if (wallRunning || InKnockback || ledgeGrabbing) { break; }
            // Keep Dive -> Wall Jump / Jump / Double Jump momentum cancel intact!
            if (GameInput.WasJumpPressedThisFrame(jumpKey) && readyToJump && unlockedJump && movementEnabled)
            {
                if (!grounded && !canCoyoteJump && IsWallJumpUnlocked && TryFindDedicatedWallJumpHit(out Vector3 wallNormal))
                {
                    diving = false;
                    ExecuteDedicatedWallJump(wallNormal);
                    break;
                }
                if ((JumpsLeft > 0 && JumpCount > 1) || grounded || canCoyoteJump)
                {
                    diving = false;
                    Jump(isCoyoteJump: !grounded && canCoyoteJump, fromDive: !grounded && !canCoyoteJump);
                    Invoke(nameof(ResetJump), jumpCooldown);
                    Debug.Log("Double Jumped out of dive");
                    break;
                }
            }

            Vector3 steerDir = (playerModel.forward * vertical + playerModel.right * horizontal).normalized;
            Vector3 finalVector = diveDir + (steerDir * steerInfluence);

            rb.linearVelocity = new Vector3(finalVector.x * effectiveDiveSpeed, rb.linearVelocity.y, finalVector.z * effectiveDiveSpeed);

            // Ground contact out of a Dive while Crouch is held transitions cleanly into a momentum Slide!
            if (timeElapsed > 0.08f && grounded && rb.linearVelocity.y <= 1.5f)
            {
                if (enableSlideMove && unlockedSlide && GameInput.IsCrouchHeld(crouchKey))
                {
                    float carrySpeed = Mathf.Max(effectiveDiveSpeed,
                        new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude +
                        Mathf.Max(0f, -rb.linearVelocity.y * 0.42f));
                    Vector3 flatDiveHeading = new Vector3(finalVector.x, 0f, finalVector.z);
                    if (flatDiveHeading.sqrMagnitude < 0.01f) flatDiveHeading = diveDir;
                    diving = false;
                    alreadyDived = false;
                    diveCoroutine = null;
                    transitionedToSlide = true;
                    StartSlide(carrySpeed, flatDiveHeading.normalized);
                    yield break;
                }

                if (timeElapsed > 0.5f)
                {
                    break;
                }
            }
            yield return null;

            timeElapsed += Time.deltaTime;
        }

        diving = false;
        // Dive token stays consumed for the rest of this airtime unless grounded, wall-running, or refreshed by a jump.
        if ((grounded || wallRunning) && !transitionedToSlide)
        {
            alreadyDived = false;
        }
        diveCoroutine = null;
    }

    private void TryGroundPound()
    {
        if (!CanGroundPound) return;
        ResetJumpChain();
        doubleJumpedFromLongJump = false;
        doubleJumpedFromDive = false;
        coyoteJumpMomentumActive = false;
        hasJumped = false;
        backflipping = false;
        longJumping = false;
        hasDoubleJumped = false;
        gm?.RecordMoveUsed("Crouch");
        if (groundPoundCoroutine != null) StopCoroutine(groundPoundCoroutine);
        groundPoundCoroutine = StartCoroutine(GroundPoundRoutine());
    }

    public void CancelGroundPound()
    {
        if (groundPoundCoroutine != null)
        {
            StopCoroutine(groundPoundCoroutine);
            groundPoundCoroutine = null;
        }
        groundPounding = false;
        if (rb != null) rb.useGravity = true;
        if (playerModel != null) playerModel.localRotation = groundPoundSavedLocalRot;
    }

    private IEnumerator GroundPoundRoutine()
    {
        groundPounding = true;
        alreadyGroundPounded = true;

        crouching = false;
        transform.localScale = startScale;
        rb.useGravity = false;
        rb.linearVelocity = Vector3.zero;
        groundPoundSavedLocalRot = playerModel != null ? playerModel.localRotation : Quaternion.identity;

        // Mario Odyssey-style mid-air windup & front flip with momentum suspended.
        float elapsed = 0f;
        float windup = Mathf.Max(0.05f, groundPoundWindupDuration);
        while (elapsed < windup && groundPounding)
        {
            if (InKnockback || wallRunning || ledgeGrabbing || !movementEnabled)
            {
                CancelGroundPound();
                yield break;
            }

            rb.useGravity = false;
            rb.linearVelocity = Vector3.zero;
            if (playerModel != null)
            {
                float angle = Mathf.Lerp(0f, 360f, Mathf.Clamp01(elapsed / windup));
                playerModel.localRotation = groundPoundSavedLocalRot * Quaternion.Euler(angle, 0f, 0f);
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (playerModel != null) playerModel.localRotation = groundPoundSavedLocalRot;

        // Rapid vertical plummet until hitting the ground.
        while (groundPounding && !grounded)
        {
            if (InKnockback || wallRunning || ledgeGrabbing || !movementEnabled)
            {
                CancelGroundPound();
                yield break;
            }

            rb.useGravity = false;
            rb.linearVelocity = new Vector3(0f, -groundPoundFallSpeed, 0f);
            yield return null;
        }

        groundPounding = false;
        groundPoundCoroutine = null;
        rb.useGravity = true;
        if (playerModel != null) playerModel.localRotation = groundPoundSavedLocalRot;
        if (grounded)
        {
            rb.linearVelocity = new Vector3(0f, -2f, 0f);
        }
    }

    private void TryGrabLedge()
    {
        if (!movementEnabled || IsDead || grounded || groundPounding || diving || wallRunning || InKnockback) return;
        if (Time.time < ledgeGrabCooldownEnd) return;
        if (rb.linearVelocity.y > 3.5f) return;

        // Ignore floor if player is essentially still grounded/about to land.
        GetBodyVerticalBounds(out Vector3 bodyCenter, out float bodyHalfHeight, out _);
        if (Physics.Raycast(bodyCenter, Vector3.down, bodyHalfHeight + 0.45f, ~0, QueryTriggerInteraction.Ignore))
            return;

        Vector3 probeDir = GetInputDir();
        if (probeDir.sqrMagnitude < 0.05f)
        {
            probeDir = playerModel != null ? playerModel.forward : orientation.forward;
        }
        probeDir.y = 0f;
        if (probeDir.sqrMagnitude < 0.001f) return;
        probeDir.Normalize();

        Vector3 chestOrigin = transform.position + Vector3.up * 0.1f;
        if (!Physics.SphereCast(chestOrigin, ledgeDetectRadius, probeDir, out RaycastHit wallHit, ledgeDetectDistance, ~0, QueryTriggerInteraction.Ignore))
            return;

        if (wallHit.collider == null || wallHit.collider.transform.IsChildOf(transform)) return;
        if (IsForbiddenLedgeTarget(wallHit.collider)) return;
        if (Mathf.Abs(wallHit.normal.y) > 0.35f) return;

        Vector3 wallNormalFlat = new Vector3(wallHit.normal.x, 0f, wallHit.normal.z).normalized;
        if (wallNormalFlat.sqrMagnitude < 0.01f) return;

        // Probe downward onto the ledge surface just past the wall face.
        Vector3 topOrigin = new Vector3(wallHit.point.x, transform.position.y + ledgeMaxGrabHeight + 0.25f, wallHit.point.z)
                            - wallNormalFlat * 0.28f;

        // Block grabbing THROUGH solid room walls/doors: ensure open space overhead and straight to topOrigin!
        Vector3 topCheckStart = new Vector3(transform.position.x, topOrigin.y, transform.position.z);
        if (Physics.Linecast(chestOrigin, topCheckStart, out RaycastHit headHit, ~0, QueryTriggerInteraction.Ignore) &&
            !headHit.collider.transform.IsChildOf(transform))
        {
            return;
        }
        if (Physics.Linecast(topCheckStart, topOrigin, out RaycastHit wallTopBlock, ~0, QueryTriggerInteraction.Ignore) &&
            !wallTopBlock.collider.transform.IsChildOf(transform))
        {
            return;
        }

        float downDist = (ledgeMaxGrabHeight - ledgeMinGrabHeight) + 0.45f;
        if (!Physics.Raycast(topOrigin, Vector3.down, out RaycastHit topHit, downDist, ~0, QueryTriggerInteraction.Ignore))
            return;

        if (topHit.collider == null || topHit.collider.transform.IsChildOf(transform)) return;
        if (IsForbiddenLedgeTarget(topHit.collider)) return;
        if (topHit.normal.y < 0.7f) return;

        float lipOffset = topHit.point.y - transform.position.y;
        if (lipOffset < ledgeMinGrabHeight || lipOffset > ledgeMaxGrabHeight) return;

        // Verify standing clearance atop the ledge AND unobstructed mantle trajectory so Yo can't clip through walls/doors.
        Vector3 standBottom = topHit.point + Vector3.up * 0.45f;
        Vector3 standTop = topHit.point + Vector3.up * Mathf.Max(0.75f, playerHeight - 0.25f);
        if (Physics.CheckCapsule(standBottom, standTop, 0.28f, ~0, QueryTriggerInteraction.Ignore))
            return;

        Vector3 mantleDest = topHit.point + Vector3.up * (playerHeight * 0.5f + 0.08f) - wallNormalFlat * 0.25f;
        Vector3 mantleLiftApex = new Vector3(transform.position.x, mantleDest.y, transform.position.z);
        if (Physics.Linecast(mantleLiftApex, mantleDest, out RaycastHit pathHit, ~0, QueryTriggerInteraction.Ignore) &&
            !pathHit.collider.transform.IsChildOf(transform))
        {
            return;
        }

        BeginLedgeGrab(wallHit.point, wallNormalFlat, topHit.point);
    }

    private bool IsForbiddenLedgeTarget(Collider col)
    {
        if (col == null) return true;
        if (col.GetComponentInParent<GoblinAI>() != null ||
            col.GetComponentInParent<MiniGurtAI>() != null ||
            col.GetComponentInParent<LockedDoor>() != null ||
            col.GetComponentInParent<ButtonDoor>() != null)
        {
            return true;
        }
        return false;
    }

    private void BeginLedgeGrab(Vector3 wallPoint, Vector3 wallNormalFlat, Vector3 topPoint)
    {
        if (wallRunScript == null) wallRunScript = GetComponent<WallRunning>();
        wallRunScript?.ForceStopWallRunForLedge();
        CancelDive();
        CancelGroundPound();
        ResetJumpChain();
        if (dashCoroutine != null)
        {
            StopCoroutine(dashCoroutine);
            dashCoroutine = null;
        }
        dashing = false;
        sliding = false;
        crouching = false;

        ledgeGrabbing = true;
        ledgeWallNormal = wallNormalFlat;
        ledgeTopPoint = topPoint;
        ledgeHangPos = new Vector3(
            wallPoint.x + wallNormalFlat.x * ledgeHangBackOffset,
            topPoint.y - ledgeHangDownOffset,
            wallPoint.z + wallNormalFlat.z * ledgeHangBackOffset);

        ledgeControlReadyTime = Time.time + ledgeSettleLockDuration;

        rb.useGravity = false;
        rb.linearVelocity = Vector3.zero;
        transform.position = ledgeHangPos;

        if (playerModel != null)
        {
            playerModel.localRotation = Quaternion.identity;
            playerModel.rotation = Quaternion.LookRotation(-wallNormalFlat);
        }
    }

    private void UpdateLedgeGrab()
    {
        if (!movementEnabled || IsDead || InKnockback)
        {
            DropFromLedge();
            return;
        }

        Vector2 moveInput = GameInput.ReadMove();
        horizontal = moveInput.x;
        vertical = moveInput.y;

        rb.useGravity = false;
        rb.linearVelocity = Vector3.zero;
        transform.position = Vector3.Lerp(transform.position, ledgeHangPos, Time.deltaTime * 20f);

        if (Time.time < ledgeControlReadyTime) return;

        // Option 1: Ledge Wall Jump -> launches off the wall and resets move cooldowns (except Jump & Coyote Time).
        if (GameInput.WasJumpPressedThisFrame(jumpKey) && unlockedJump)
        {
            PerformLedgeWallJump();
            return;
        }

        // Option 2: Mantle up onto the ledge by pressing forward into the wall.
        Vector3 inputDir = GetInputDir();
        bool pressingTowardLedge = vertical > 0.35f ||
                                   (inputDir.sqrMagnitude > 0.05f && Vector3.Dot(inputDir.normalized, -ledgeWallNormal) > 0.45f);
        if (pressingTowardLedge)
        {
            StartMantle();
            return;
        }

        // Option 3: Drop cleanly with Crouch or Back.
        if (GameInput.WasCrouchPressedThisFrame(crouchKey) || vertical < -0.5f)
        {
            DropFromLedge();
        }
    }

    private void PerformLedgeWallJump()
    {
        ledgeGrabbing = false;
        ledgeGrabCooldownEnd = Time.time + ledgeRegrabCooldown;

        // Reset all non-jump move cooldowns (Dash, Dive, WallRun, Ground Pound, Slide).
        if (dashCoroutine != null)
        {
            StopCoroutine(dashCoroutine);
            dashCoroutine = null;
        }
        dashing = false;
        canDash = true;

        CancelDive();
        alreadyGroundPounded = false;
        sliding = false;
        crouching = false;

        if (wallRunScript == null) wallRunScript = GetComponent<WallRunning>();
        wallRunScript?.ResetWallRunCooldown();

        // Keep Jump cooldown and Coyote Time un-reset.
        canCoyoteJump = false;
        timeRanOut = true;
        coyoteTimeCurr = coyoteTimeMax;
        lastJumpTime = Time.time;
        landingMomentumGraceEndTime = float.NegativeInfinity;
        landingPreservedSpeed = 0f;
        hasJumped = true;
        actuallyJumped = true;
        readyToJump = false;
        Invoke(nameof(ResetJump), jumpCooldown);

        rb.useGravity = true;
        rb.linearVelocity = ledgeWallNormal * ledgeWallJumpOutForce + Vector3.up * ledgeWallJumpUpForce;
        ActivateVariableJump();

        if (playerModel != null)
        {
            playerModel.rotation = Quaternion.LookRotation(ledgeWallNormal);
        }
        VoiceDirector.PlayYoJump(false);
    }

    private void StartMantle()
    {
        ledgeGrabbing = false;
        if (mantleCoroutine != null) StopCoroutine(mantleCoroutine);
        mantleCoroutine = StartCoroutine(MantleRoutine());
    }

    private IEnumerator MantleRoutine()
    {
        mantling = true;
        ledgeGrabCooldownEnd = Time.time + ledgeRegrabCooldown;

        Vector3 startPos = transform.position;
        Vector3 targetPos = ledgeTopPoint + Vector3.up * (playerHeight * 0.5f + 0.08f) - ledgeWallNormal * 0.25f;

        float elapsed = 0f;
        float dur = Mathf.Max(0.05f, ledgeMantleDuration);
        while (elapsed < dur)
        {
            if (InKnockback || IsDead || !movementEnabled)
            {
                mantling = false;
                rb.useGravity = true;
                mantleCoroutine = null;
                yield break;
            }

            rb.useGravity = false;
            rb.linearVelocity = Vector3.zero;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
            transform.position = Vector3.Lerp(startPos, targetPos, t);
            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.position = targetPos;
        rb.useGravity = true;
        rb.linearVelocity = (-ledgeWallNormal) * Mathf.Min(walkSpeed * 0.6f, 4f);
        alreadyDived = false;
        alreadyGroundPounded = false;
        mantling = false;
        mantleCoroutine = null;
    }

    private void DropFromLedge()
    {
        ledgeGrabbing = false;
        ledgeGrabCooldownEnd = Time.time + ledgeRegrabCooldown;
        rb.useGravity = true;
    }

    private void CancelLedgeGrabAndMantle()
    {
        if (mantleCoroutine != null)
        {
            StopCoroutine(mantleCoroutine);
            mantleCoroutine = null;
        }
        ledgeGrabbing = false;
        mantling = false;
        if (rb != null) rb.useGravity = true;
    }

    /// <summary>True while coyote jump can still be performed (on ground or within active coyote window).</summary>
    public bool IsCoyoteJumpReady =>
        movementEnabled && !IsDead && !diving && !wallRunning && !groundPounding && !ledgeGrabbing && !mantling &&
        ((grounded && Time.time - lastJumpTime > 0.2f) || (canCoyoteJump && !actuallyJumped && !timeRanOut));

    /// <summary>Normalized remaining time (1 when grounded/full, 1..0 during coyote window, 0 when expired/unavailable).</summary>
    public float CoyoteTimeRemainingFraction
    {
        get
        {
            if (!IsCoyoteJumpReady) return 0f;
            if (grounded) return 1f;
            float maxTime = Mathf.Max(0.001f, coyoteTimeMax);
            return Mathf.Clamp01(1f - (coyoteTimeCurr / maxTime));
        }
    }

    /// <summary>
    /// Reports whether the specified movement ability is currently unlocked on the player.
    /// </summary>
    public bool IsAbilityUnlocked(Ability ability)
    {
        switch (ability)
        {
            case Ability.Crouch: return unlockedCrouch;
            case Ability.Sprint: return unlockedSprint;
            case Ability.DoubleJump: return JumpCount > 1;
            case Ability.Dash: return unlockedDash;
            case Ability.WallRun: return unlockedWallRun;
            case Ability.Dive: return unlockedDive;
            default: return false;
        }
    }

    /// <summary>
    /// Reports whether the specified unlocked ability can currently be triggered by the player.
    /// </summary>
    public bool IsAbilityUsable(Ability ability)
    {
        if (!movementEnabled || IsDead) return false;

        switch (ability)
        {
            case Ability.Crouch:
                return unlockedCrouch && (crouching || CanEnterCrouchState());
            case Ability.Sprint:
                return unlockedSprint && grounded && !crouching && !sliding && !diving && !dashing &&
                       !groundPounding && !wallRunning && !ledgeGrabbing && !mantling && !InKnockback;
            case Ability.DoubleJump:
                return JumpCount > 1 && !wallRunning && !mantling && !InKnockback &&
                       (grounded || JumpsLeft > 0 || canCoyoteJump);
            case Ability.Dash:
                return unlockedDash && canDash && !dashing && !sliding && !diving && !wallRunning &&
                       !groundPounding && !ledgeGrabbing && !mantling && !InKnockback && state != MovementState.crouching;
            case Ability.WallRun:
                if (wallRunScript == null) wallRunScript = GetComponent<WallRunning>();
                return wallRunScript != null ? wallRunScript.CanWallRun : unlockedWallRun && !grounded && !crouching;
            case Ability.Dive:
                return unlockedDive && !alreadyDived && !diving && !wallRunning && !ledgeGrabbing && !mantling && !InKnockback;
            default:
                return false;
        }
    }

    private void TryDash()
    {
        if (!unlockedDash || !movementEnabled) return;
        if (!canDash || dashing || sliding || diving || wallRunning || groundPounding || ledgeGrabbing || mantling || InKnockback || state == MovementState.crouching) return;
        ResetJumpChain();
        if (longJumping) CancelLongJump();
        if (backflipping) backflipping = false;
        if (dashCoroutine != null) StopCoroutine(dashCoroutine);
        dashCoroutine = StartCoroutine(Dash());
    }

    private IEnumerator Dash()
    {
        dashing = true;
        canDash = false;
        gm?.RecordMoveUsed("Dash");
        Vector3 dashDir = orientation.forward * vertical + orientation.right * horizontal;
        if (dashDir == Vector3.zero) dashDir = orientation.forward;
        dashDir = dashDir.normalized;

        float endTime = Time.time + dashDuration;
        while (Time.time < endTime && !InKnockback && grounded)
        {
            rb.linearVelocity = new Vector3(dashDir.x * dashSpeed, 0, dashDir.z * dashSpeed);
            yield return null;
        }

        while (Time.time < endTime && !InKnockback && !grounded)
        {
            rb.linearDamping = 0f;
            Vector3 targetVel = new Vector3(dashDir.x * dashSpeed, 0, dashDir.z * dashSpeed);
            rb.linearVelocity = targetVel;

            yield return null;
        }

        dashing = false;
        rb.linearDamping = 1f;
        moveSpeed = walkSpeed;
        while (!grounded)
        {
            yield return null;
        }

        yield return new WaitForSeconds(dashCooldown);
        canDash = true;
        dashCoroutine = null;
        
    }

    private bool IsEligibleToStartSlideNow()
    {
        if (!grounded || !unlockedSlide || diving || dashing || wallRunning || groundPounding || ledgeGrabbing || mantling || InKnockback)
            return false;

        Vector3 horizVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        float horizSpeed = horizVel.magnitude;
        Vector3 inputDir = GetInputDir();
        Vector3 desiredDir = horizSpeed > 0.8f
            ? horizVel.normalized
            : (inputDir.sqrMagnitude > 0.01f ? inputDir.normalized : (playerModel != null ? playerModel.forward : orientation.forward));
        desiredDir.y = 0f;
        if (desiredDir.sqrMagnitude < 0.001f) desiredDir = Vector3.forward;
        desiredDir.Normalize();

        bool movingDownSlope = false;
        GetBodyVerticalBounds(out Vector3 slopeRayOrigin, out float slopeHalfHeight, out _);
        if (Physics.Raycast(slopeRayOrigin, Vector3.down, out RaycastHit gHit,
            slopeHalfHeight + 0.3f, whatIsGround, QueryTriggerInteraction.Ignore) &&
            Vector3.Angle(gHit.normal, Vector3.up) <= maxSlopeAngle)
        {
            Vector3 slopeTangent = Vector3.ProjectOnPlane(desiredDir, gHit.normal);
            if (slopeTangent.sqrMagnitude > 0.0001f)
            {
                slopeTangent.Normalize();
                movingDownSlope = Vector3.Angle(slopeTangent, Vector3.down) < 86.5f && (horizSpeed > 0.4f || inputDir.sqrMagnitude > 0.01f);
            }
        }

        bool recentAir = (Time.time - lastAirTimestamp) < 0.22f &&
                         (lastAirHorizSpeed > walkSpeed + 0.5f || lastAirDownwardSpeed > 6.0f);
        bool fasterWalk = horizSpeed > walkSpeed + 0.5f || sprinting;
        return fasterWalk || movingDownSlope || recentAir;
    }

    private void ExecuteBackflip()
    {
        ResetJumpChain();
        StopSlide(keepVelocity: false);
        CancelLongJump();
        crouching = false;
        crouchHeldOnGroundTime = 0f;
        landingMomentumGraceEndTime = float.NegativeInfinity;
        landingPreservedSpeed = 0f;
        canCoyoteJump = false;
        timeRanOut = true;
        coyoteTimeCurr = coyoteTimeMax;

        // Backflip cleanly refreshes aerial combo tools (Dive, Dash, GroundPound) and keeps Double Jump available.
        alreadyDived = false;
        alreadyGroundPounded = false;
        canDash = true;
        JumpsLeft = Mathf.Max(0, JumpCount - 1);

        lastJumpTime = Time.time;
        hasJumped = true;
        actuallyJumped = true;
        backflipping = true;
        readyToJump = false;
        Invoke(nameof(ResetJump), jumpCooldown);

        Vector3 facing = playerModel != null ? playerModel.forward : orientation.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude < 0.001f) facing = Vector3.forward;
        facing.Normalize();

        Vector3 backDir = -facing;
        Vector3 inputSteer = GetInputDir();
        Vector3 horizVel = inputSteer.sqrMagnitude > 0.05f
            ? Vector3.Lerp(backDir * backflipBackwardSpeed, inputSteer.normalized * Mathf.Max(walkSpeed, backflipBackwardSpeed), 0.45f)
            : backDir * backflipBackwardSpeed;

        float upForce = jumpForce * backflipJumpForceMultiplier;
        rb.useGravity = true;
        rb.linearVelocity = new Vector3(horizVel.x, upForce, horizVel.z);
        rb.AddForce(Vector3.up * upForce, ForceMode.Impulse);

        VoiceDirector.PlayYoJump(false);
        gm?.RecordMoveUsed("Backflip");

        if (backflipFlipCoroutine != null) StopCoroutine(backflipFlipCoroutine);
        backflipFlipCoroutine = StartCoroutine(BackflipSpinRoutine());
    }

    private IEnumerator BackflipSpinRoutine()
    {
        if (playerModel == null) yield break;
        Quaternion baseRot = playerModel.localRotation;
        float elapsed = 0f;
        float dur = Mathf.Max(0.15f, backflipFlipSpinDuration);
        while (elapsed < dur && backflipping && !grounded && !wallRunning && !diving && !ledgeGrabbing && !groundPounding)
        {
            float t = Mathf.Clamp01(elapsed / dur);
            playerModel.localRotation = baseRot * Quaternion.Euler(-360f * t, 0f, 0f);
            elapsed += Time.deltaTime;
            yield return null;
        }
        if (playerModel != null) playerModel.localRotation = baseRot;
        backflipFlipCoroutine = null;
    }

    private void ExecuteLongJump()
    {
        ResetJumpChain();
        StopSlide(keepVelocity: false);
        crouching = false;
        backflipping = false;
        crouchHeldOnGroundTime = 0f;
        lastCrouchPressForComboTime = float.NegativeInfinity;
        landingMomentumGraceEndTime = float.NegativeInfinity;
        landingPreservedSpeed = 0f;
        canCoyoteJump = false;
        timeRanOut = true;
        coyoteTimeCurr = coyoteTimeMax;

        // Long Jump leaves aerial interrupts ready (Dive, Air Dash, Double Jump, Ground Pound).
        alreadyDived = false;
        alreadyGroundPounded = false;
        JumpsLeft = Mathf.Max(0, JumpCount - 1);

        lastJumpTime = Time.time;
        hasJumped = true;
        actuallyJumped = true;
        longJumping = true;
        readyToJump = false;
        Invoke(nameof(ResetJump), jumpCooldown);

        Vector3 inDir = GetInputDir();
        longJumpDir = inDir.sqrMagnitude > 0.05f ? inDir.normalized : preCrouchMoveDir;
        longJumpDir.y = 0f;
        if (longJumpDir.sqrMagnitude < 0.001f) longJumpDir = orientation.forward;
        longJumpDir.Normalize();

        if (playerModel != null)
        {
            playerModel.rotation = Quaternion.LookRotation(longJumpDir);
        }

        float boostSpeed = Mathf.Max(longJumpForwardSpeed, sprintSpeed * 1.45f);
        rb.useGravity = true;
        rb.linearVelocity = new Vector3(longJumpDir.x * boostSpeed, longJumpUpVelocity, longJumpDir.z * boostSpeed);
        rb.AddForce(Vector3.up * longJumpUpImpulse, ForceMode.Impulse);

        VoiceDirector.PlayYoJump(false);
        gm?.RecordMoveUsed("LongJump");
    }

    private void CancelLongJump()
    {
        longJumping = false;
    }

    private void UpdateLongJumpPhysics(float dt)
    {
        bool pastGrace = (Time.time - lastJumpTime) > 0.16f;
        if ((pastGrace && grounded) || wallRunning || ledgeGrabbing || mantling || InKnockback || diving || dashing || groundPounding)
        {
            longJumping = false;
            return;
        }

        // Lock facing and direction to longJumpDir like Dive (gentle lateral nudge only; prevents mid-air reversals).
        if (playerModel != null && longJumpDir.sqrMagnitude > 0.001f)
        {
            playerModel.rotation = Quaternion.LookRotation(longJumpDir);
        }

        Vector3 steer = GetInputDir();
        Vector3 lateralAxis = Vector3.Cross(Vector3.up, longJumpDir).normalized;
        Vector3 lateralSteer = lateralAxis * Vector3.Dot(steer, lateralAxis);
        Vector3 desiredDir = (longJumpDir + lateralSteer * longJumpAirSteerInfluence).normalized;

        float targetSpeed = Mathf.Max(longJumpForwardSpeed, sprintSpeed * 1.45f);
        Vector3 currentFlat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        Vector3 nextFlat = Vector3.MoveTowards(currentFlat, desiredDir * targetSpeed, 22f * dt);

        rb.useGravity = true;
        rb.linearVelocity = new Vector3(nextFlat.x, rb.linearVelocity.y, nextFlat.z);
    }

    private bool TryEvaluateSlideStart()
    {
        if (!enableSlideMove || sliding || !unlockedSlide || !movementEnabled || !grounded) return false;
        if (diving || dashing || wallRunning || groundPounding || ledgeGrabbing || mantling || InKnockback) return false;
        if (!GameInput.IsCrouchHeld(crouchKey)) return false;

        Vector3 horizVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        float horizSpeed = horizVel.magnitude;

        Vector3 inputDir = GetInputDir();
        Vector3 desiredDir = horizSpeed > 0.8f
            ? horizVel.normalized
            : (inputDir.sqrMagnitude > 0.01f ? inputDir.normalized : (playerModel != null ? playerModel.forward : orientation.forward));
        desiredDir.y = 0f;
        if (desiredDir.sqrMagnitude < 0.001f) desiredDir = Vector3.forward;
        desiredDir.Normalize();

        GetBodyVerticalBounds(out Vector3 slideRayOrigin, out float slideHalfHeight, out _);
        bool onGroundSurface = Physics.Raycast(slideRayOrigin, Vector3.down, out RaycastHit gHit,
            slideHalfHeight + 0.3f, whatIsGround, QueryTriggerInteraction.Ignore);

        bool movingDownwardSlope = false;
        if (onGroundSurface)
        {
            Vector3 slopeTangent = Vector3.ProjectOnPlane(desiredDir, gHit.normal);
            if (slopeTangent.sqrMagnitude > 0.0001f)
            {
                slopeTangent.Normalize();
                // Angle < 90 degrees with Vector3.down means heading downward along the ground surface.
                movingDownwardSlope = Vector3.Angle(slopeTangent, Vector3.down) < 88.5f && (horizSpeed > 0.4f || inputDir.sqrMagnitude > 0.01f);
            }
        }

        bool recentAirCarry = (Time.time - lastAirTimestamp) < 0.22f &&
                              (lastAirHorizSpeed > walkSpeed + 0.5f || lastAirDownwardSpeed > 6.0f);
        bool fasterThanWalk = horizSpeed > walkSpeed + 0.5f || sprinting;

        if (!fasterThanWalk && !movingDownwardSlope && !recentAirCarry)
        {
            return false;
        }

        float inheritedSpeed = horizSpeed;
        if (recentAirCarry)
        {
            // Preserve true pre-landing horizontal speed (or convert steep vertical drops into forward slide) without summing into a spike.
            float verticalFallback = Mathf.Clamp(lastAirDownwardSpeed * 0.52f, 0f, sprintSpeed * 1.35f);
            inheritedSpeed = Mathf.Clamp(
                Mathf.Max(inheritedSpeed, Mathf.Max(landingPreservedSpeed, verticalFallback)),
                0f,
                maxChainMomentumSpeed);
        }
        if (movingDownwardSlope)
        {
            inheritedSpeed = Mathf.Max(inheritedSpeed, slideMinSlopeEntrySpeed);
        }
        else if (fasterThanWalk)
        {
            float entryBase = sprinting ? Mathf.Max(horizSpeed, sprintSpeed) : horizSpeed;
            inheritedSpeed = Mathf.Min(maxChainMomentumSpeed, entryBase + slideFlatEntryBoost);
        }

        lastAirHorizSpeed = 0f;
        lastAirDownwardSpeed = 0f;
        StartSlide(inheritedSpeed, desiredDir);
        return true;
    }

    private void StartSlide(float initialSpeed, Vector3 initialDir)
    {
        if (!enableSlideMove || !grounded || !unlockedSlide) return;

        ResetJumpChain();
        crouching = false;
        sliding = true;
        state = MovementState.sliding;

        initialDir.y = 0f;
        slideDir = initialDir.sqrMagnitude > 0.001f ? initialDir.normalized : orientation.forward;
        currentSlideSpeed = Mathf.Clamp(initialSpeed, slideMinContinueSpeed, maxSlideSpeed);

        gm?.RecordMoveUsed("Slide");
    }

    private void StopSlide(bool keepVelocity)
    {
        if (!sliding) return;
        sliding = false;
        if (!keepVelocity && rb != null)
        {
            rb.linearVelocity = new Vector3(rb.linearVelocity.x * 0.5f, rb.linearVelocity.y, rb.linearVelocity.z * 0.5f);
        }
    }

    private void UpdateSlidePhysics(float dt)
    {
        if (!grounded)
        {
            // Sliding off a ledge: retain smooth momentum but cap below excessive launch speeds.
            StopSlide(keepVelocity: true);
            if (rb != null)
            {
                Vector3 exitFlat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                float maxExit = Mathf.Max(walkSpeed, maxLedgeSlideExitSpeed);
                if (exitFlat.magnitude > maxExit)
                {
                    Vector3 capped = exitFlat.normalized * maxExit;
                    rb.linearVelocity = new Vector3(capped.x, rb.linearVelocity.y, capped.z);
                }
            }
            return;
        }

        if (!movementEnabled || InKnockback || !GameInput.IsCrouchHeld(crouchKey) || diving || wallRunning || groundPounding)
        {
            StopSlide(keepVelocity: false);
            if (CanEnterCrouchState())
            {
                crouching = true;
                state = MovementState.crouching;
                moveSpeed = crouchSpeed;
            }
            return;
        }

        crouching = false;

        // Gentle manual steering so the player can carve lines while sliding.
        Vector3 steer = GetInputDir();
        if (steer.sqrMagnitude > 0.01f)
        {
            slideDir = Vector3.Slerp(slideDir, steer.normalized, slideSteerRate * dt);
            slideDir.y = 0f;
            if (slideDir.sqrMagnitude > 0.001f) slideDir.Normalize();
        }

        Vector3 groundNormal = Vector3.up;
        bool hasValidWalkableGround = false;
        GetBodyVerticalBounds(out Vector3 slideHitOrigin, out float slideHitHalfHeight, out _);
        if (Physics.Raycast(slideHitOrigin, Vector3.down, out RaycastHit hit,
            slideHitHalfHeight + 0.35f, whatIsGround, QueryTriggerInteraction.Ignore))
        {
            // Ignore steep beveled ledge lips so crossing a platform edge doesn't spike downhill acceleration.
            if (Vector3.Angle(hit.normal, Vector3.up) <= maxSlopeAngle)
            {
                groundNormal = hit.normal;
                hasValidWalkableGround = true;
            }
        }

        Vector3 slopeDir = Vector3.ProjectOnPlane(slideDir, groundNormal);
        if (slopeDir.sqrMagnitude < 0.0001f) slopeDir = slideDir;
        slopeDir.Normalize();

        float angleToDown = Vector3.Angle(slopeDir, Vector3.down);

        if (hasValidWalkableGround && angleToDown < 86.5f)
        {
            // Genuine downward incline (< ~86.5 deg toward ground): builds momentum smoothly.
            float steepFactor = Mathf.Clamp01(-slopeDir.y);
            currentSlideSpeed = Mathf.Min(maxSlideSpeed, currentSlideSpeed + slideDownhillAccel * Mathf.Max(0.25f, steepFactor) * dt);
        }
        else if (hasValidWalkableGround && angleToDown > 93.5f)
        {
            // Upward incline: rapidly diminishes momentum.
            float uphillFactor = Mathf.Clamp01(slopeDir.y);
            float totalDecay = slideFlatDecay + slideUphillExtraDecay * Mathf.Max(0.25f, uphillFactor);
            currentSlideSpeed *= Mathf.Clamp01(1f - slideFlatViscousFriction * dt);
            currentSlideSpeed = Mathf.MoveTowards(currentSlideSpeed, 0f, totalDecay * dt);
        }
        else
        {
            // Flat / straight ground: realistic surface friction gradually slows Yo to a complete stop.
            currentSlideSpeed *= Mathf.Clamp01(1f - slideFlatViscousFriction * dt);
            currentSlideSpeed = Mathf.MoveTowards(currentSlideSpeed, 0f, slideFlatDecay * dt);
        }

        if (currentSlideSpeed <= slideMinContinueSpeed && angleToDown >= 86.5f)
        {
            StopSlide(keepVelocity: false);
            if (rb != null)
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            }
            if (CanEnterCrouchState())
            {
                crouching = true;
                state = MovementState.crouching;
                moveSpeed = crouchSpeed;
            }
            return;
        }

        rb.useGravity = true;
        Vector3 targetVel = slopeDir * currentSlideSpeed;
        if (targetVel.y > 0f && hasValidWalkableGround && angleToDown > 89f)
        {
            targetVel.y = Mathf.Min(targetVel.y, rb.linearVelocity.y);
        }
        rb.linearVelocity = new Vector3(targetVel.x, hasValidWalkableGround && angleToDown <= 89.5f ? targetVel.y - 1.5f : rb.linearVelocity.y, targetVel.z);

        if (playerModel != null && slideDir.sqrMagnitude > 0.01f)
        {
            playerModel.rotation = Quaternion.RotateTowards(playerModel.rotation, Quaternion.LookRotation(slideDir), turnspeed * dt);
        }
    }
}
