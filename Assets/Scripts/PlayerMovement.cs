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
        if (GameManager.instance != null) GameManager.instance.StopAllTimers();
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
    private WallRunning wallRunScript;
    
    //Unlocked Abilities as Booleans
    //Temp true. All False on game start
        
    public bool unlockedJump = true;
    public bool unlockedCrouch = true;
    public bool unlockedSprint = true;
    public bool unlockedSlide = true;
    public bool unlockedDash = true;
    public bool unlockedWallRun = true;
    public bool unlockedDive = true;

    private Vector3 crouchScale;
    private Vector3 startScale;


    public bool movementEnabled = true;
    
    public Transform playerModel;
    public float turnspeed = 720f;
    
    private readonly float coyoteTimeMax = .20f;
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

        bool freezeForEndlessCardPick = gm != null && gm.IsEndlessIntroCardSelectActive;
        movementEnabled = !freezeForEndlessCardPick;
        if (freezeForEndlessCardPick)
        {
            SetExternalInvulnerable(true);
        }

        // Yo's invincibility flash; added here so no prefab wiring is needed.
        if (GetComponentInChildren<PlayerDamageFlash>(true) == null) gameObject.AddComponent<PlayerDamageFlash>();

        readyToJump = true;
        
        startYscale = transform.localScale.y;
        crouchScale = new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);
        startScale = new Vector3(transform.localScale.x, startYscale, transform.localScale.z);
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
        unlockedDash = gm.HasAbility(Ability.Dash);
        unlockedDive = gm.HasAbility(Ability.Dive);
        unlockedWallRun = gm.HasAbility(Ability.WallRun);
        unlockedSprint = gm.HasAbility(Ability.Sprint);
        JumpCount = 1 + (gm.HasAbility(Ability.DoubleJump) ? 1 : 0);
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
        //Debug.Log($"Jumps: {JumpsLeft}");
        grounded = Physics.Raycast(groundCheck.position, Vector3.down, playerHeight * 0.5f + 0.3f, whatIsGround);

        if (grounded && !wallRunning)
        {
            // Don't refresh coyote time in the few frames right after a jump
            lastGroundTime = Time.time;
            if (lastGroundTime - lastJumpTime > 0.2f)
            {
                if (grounded)
                {
                    coyoteTimeCurr = 0f;
                    timeRanOut = false;
                    canCoyoteJump = true;    
                    ResetJump();
                    hasDoubleJumped = false;
                    hasJumped = false;
                    actuallyJumped = false;
                    if (!diving) alreadyDived = false;
                }
            }
            
        }
        
        if (!grounded && !actuallyJumped && !diving && !wallRunning && !timeRanOut)
        {
            
            coyoteTimeCurr += Time.deltaTime;
            canCoyoteJump = coyoteTimeCurr <= coyoteTimeMax;

            if (coyoteTimeCurr > coyoteTimeMax)
            {
                timeRanOut = true;
            }

            if (timeRanOut && !actuallyJumped)
            {
                JumpsLeft--;
            }

        }
        
        if (!wallRunning)
        {
            RotateToInput();
        }
        
            //Checking if grounded
            
            Inputs();

            //Double jump count (if we have them)
            if ((grounded || wallRunning) && Time.time - lastJumpTime > 0.2f && !hasJumped)
            {
                JumpsLeft = JumpCount;
            }

            //Change movespeed when wr
            if (wallRunning)
            {
                moveSpeed = wallRunSpeed;
            }


            //(Lerp crouch for smoothness)
            if (GameInput.IsCrouchHeld(crouchKey) && unlockedCrouch)
            {
                transform.localScale = Vector3.Lerp(transform.localScale, crouchScale, 10f * Time.deltaTime);
                if (transform.localScale.y < crouchYScale + 0.1f)
                {
                    transform.localScale =
                        new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);
                }
            }

            //SpeedControl();
            StateHandler();

            //Drag
        
            if (GameInput.WasDivePressedThisFrame(DiveKey))
            {
                if (!diving && !alreadyDived)
                {
                    TryDive();
                }
            }

            //Detect if dash
            if (GameInput.WasSprintPressedThisFrame(sprintKey))
            {
                if (Time.time - lastShiftPress <= doubleTapWindow && unlockedDash)
                {
                    state = MovementState.dashing;
                    TryDash();
                }
                //Guarantee either order works.
                else if (GameInput.IsCrouchHeld(crouchKey) && GameInput.IsSprintHeld(sprintKey) && unlockedSlide)
                {
                    TrySlide();
                }

                lastShiftPress = Time.time;
            }

            UpdateAnimator();
      //  Debug.Log($"grounded={grounded} state={state} drag={rb.linearDamping} " +
      //$"speed={new Vector3(rb.linearVelocity.x, 0, rb.linearVelocity.z).magnitude:F1} " + $"damping={rb.linearDamping}");

    }

    
    private void UpdateAnimator()
    {
        if (animator == null)
        {
            return;
        }



        Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        bool isMoving = grounded && flatVel.magnitude > 0.7f;

        animator.SetBool(IdleHash, !isMoving && !diving && grounded && !wallRunning);
        animator.SetBool(WalkHash, isMoving && !diving && grounded && !wallRunning && !sprinting);
        animator.SetBool(RunHash, isMoving && !diving && grounded && !wallRunning && sprinting);
        
        if (isMoving && !diving && grounded && !wallRunning && sprinting && unlockedSprint)
        {
            animator.SetFloat(speedHash, 1.5f);
        }

        animator.SetBool(JumpHash, hasJumped && !diving && !grounded && !wallRunning);
        animator.SetBool(DiveHash, diving && !wallRunning);
        animator.SetBool(FallHash, !diving && !grounded && !wallRunning);
        if (!grounded || !sprinting || diving || wallRunning)
        {
            animator.SetFloat(speedHash, 1f);
        }
        
        animator.SetBool(doubleJHash, hasDoubleJumped);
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
        if (!movementEnabled || dashing || diving) return;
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

        ApplyDrag();
        SpeedControl();
        Movement();
    }

    private void ApplyDrag()
    {
        if (wallRunning)
        {
            alreadyDived = false;
            return;
        }
        if (InKnockback)
        {
            rb.linearDamping = 1;
            return;
        }
        if (grounded && !dashing && !sliding && !diving)
        {
            rb.linearDamping = groundDrag;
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

        bool jumpedThisFrame = false;

        if (canCoyoteJump && GameInput.WasJumpPressedThisFrame(jumpKey) && !diving)
        {
            canCoyoteJump = false;
            if (!movementEnabled) return;
            
            Jump();
            hasJumped = true;
            jumpedThisFrame = true;
            Invoke(nameof(ResetJump), jumpCooldown);
        }

        if (!jumpedThisFrame && GameInput.WasJumpPressedThisFrame(jumpKey) && (grounded || JumpsLeft > 0) && readyToJump && unlockedJump)
        {
            if (!movementEnabled) return;

            if (!cantJumpWallRun && !diving)
            {
                Jump();
                canCoyoteJump = false;
            }
            hasJumped = true;
            Invoke(nameof(ResetJump), jumpCooldown);
            
        }

            //Crouch
            if (GameInput.WasCrouchPressedThisFrame(crouchKey) && unlockedCrouch)
            {
                if (movementEnabled)
                {

                    rb.AddForce(Vector3.down, ForceMode.Impulse);
                    //Make SURE that every frame its crouch speed
                    if (GameInput.IsCrouchHeld(crouchKey))
                    {
                        crouching = true;
                        moveSpeed = crouchSpeed;
                    }
                }

            }

            //Stop Crouch
            if (!crouching || !GameInput.IsCrouchHeld(crouchKey))
            {
                if (transform.localScale.y < startYscale)
                {
                    if (CanUncrouch())
                    {
                        crouching = false;
                        transform.localScale = Vector3.Lerp(transform.localScale, startScale, 10f * Time.deltaTime);
                        if (transform.localScale.y > startYscale - 0.1f)
                        {
                            transform.localScale =
                                new Vector3(transform.localScale.x, startYscale, transform.localScale.z);
                        }

                    }
                    else
                    {
                        transform.localScale =
                            new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);

                    }

                }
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
            state = MovementState.diving;
            moveSpeed = diveSpeed;
        }

        //Mode - Crouching
        else if (grounded && GameInput.IsSprintHeld(sprintKey) && GameInput.IsCrouchHeld(crouchKey) && unlockedSlide)
        {
            state = MovementState.sliding;
        }

        else if (grounded && GameInput.IsCrouchHeld(crouchKey) && unlockedCrouch)
        {
            state = MovementState.crouching;
            moveSpeed = crouchSpeed;
        }

        //Mode - Walking
        else if (grounded && !GameInput.IsSprintHeld(sprintKey))
        {
            state = MovementState.walking;
            moveSpeed = walkSpeed;
            sprinting = false;
        }

        //Mode - Sprinting
        else if (grounded && GameInput.IsSprintHeld(sprintKey) && unlockedSprint)
        {
            state = MovementState.sprinting;
            sprinting = true;
            moveSpeed = sprintSpeed;
        }
        else
        {
            state = MovementState.air;
        }
    }

    public float groundAccel = 7f;
    public float groundDecel = 12f;

    private void Movement()
    {
        if (movementEnabled)
        {



            float speed = moveSpeed * SpeedMultiplier;
            Vector3 dir = GetInputDir();
            moveDirection = dir;

            if (grounded && !OnSlope() && !dashing && !sliding && !diving && !InKnockback)
            {
                Vector3 flat = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                Vector3 target = dir * speed;
                float rate = dir.sqrMagnitude > 0.01f ? groundAccel : groundDecel;

                flat = Vector3.MoveTowards(flat, target, rate * Time.fixedDeltaTime);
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

            else if (grounded)
            {
                rb.AddForce(moveDirection.normalized * speed * 10f, ForceMode.Force);
            }
            else if (!grounded)
            {
                rb.AddForce(moveDirection.normalized * speed * airMultiplier * 10f, ForceMode.Force);
            }

            rb.useGravity = !OnSlope();
        }
    }

    public void SpeedControl()
    {
        // The speed clamp would erase the knockback impulse, so it waits until the knockback lock ends.
        if (InKnockback) return;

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

            if (!grounded && !dashing)
            {
                Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

                if (flatVel.magnitude > speed)
                {
                    Vector3 limitedVel = Vector3.MoveTowards(flatVel, flatVel.normalized * speed,
                        airMultiplier * Time.deltaTime);
                    rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
                }

                if (flatVel.magnitude > speed * 1.5f)
                {
                    Vector3 limitedVel =  flatVel.normalized * speed*1.5f;
                    rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
                    
                    
                }
            }
            else if (grounded)
            {
                Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

                // If your current physical velocity exceeds your active state speed
                if (flatVel.magnitude > speed && !dashing && !sliding && !diving)
                {
                    Vector3 limitedVel = flatVel.normalized * speed;
                    rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
                }
            }
            // }
        }
    }

    private void Jump()
    {
        
        lastJumpTime = Time.time;
        lastGroundTime = -10f;
        if (!unlockedJump || !movementEnabled)
        {
            return;
        }
        if (OnSlope())
        {
            exitingSlope = true; 
        }
        readyToJump = false;
        VoiceDirector.PlayYoJump(!grounded);
        if (!grounded)
        {
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            hasDoubleJumped = true;
            djTime = Time.time;
        }
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, jumpForce, rb.linearVelocity.z);
        hasJumped = true;
        actuallyJumped = true;
        rb.AddForce(transform.up * jumpForce, ForceMode.Impulse);
        JumpsLeft--;

    }

    private void ResetJump()
    {
        readyToJump = true;
        exitingSlope = false;
        coyoteJumped = false;

    }

    

    private bool OnSlope()
    {
        if (Physics.Raycast(transform.position, Vector3.down, out slopeHit, playerHeight * 0.5f + 0.3f))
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

    private void TryDive()
    {
        if (!unlockedDive || !movementEnabled) return;
        if (alreadyDived || diving || sliding || state == MovementState.diving || wallRunning) return;
        if (diveCoroutine != null) StopCoroutine(diveCoroutine);
        diveCoroutine = StartCoroutine(Dive());
    }

    public IEnumerator Dive()
    {
        if (wallRunning)
        {
            diveCoroutine = null;
            yield break;
        }
        hasJumped = false;
        
        float timeElapsed = 0f;
        
        diving = true;
        alreadyDived = true;

        float steerInfluence = 0.3f;
        
        Vector3 diveDir = playerModel.forward;// *vertical + playerModel.right * horizontal;
        if(diveDir == Vector3.zero) diveDir = playerModel.forward;
        diveDir = diveDir.normalized;
        
        
        //Initial boost
        VoiceDirector.PlayYoJump(false);
        if(!grounded && rb.linearVelocity.y <= 0f) {rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);}
        rb.AddForce(0f, 15f, 0f, ForceMode.Impulse);
        while (diving)
        {

            if (wallRunning || InKnockback) {break;}
            if (GameInput.WasJumpPressedThisFrame(jumpKey) && (JumpsLeft < JumpCount && !(JumpsLeft <= 0)) && JumpCount != 1)
            {
                diving = false;
                Jump();
                Debug.Log("Double Jumped out of dive");
                break;
            }
            
            Vector3 steerDir = (playerModel.forward * vertical + playerModel.right * horizontal).normalized;

            Vector3 finalVector = diveDir + (steerDir * steerInfluence);

            rb.linearVelocity = new Vector3(finalVector.x * diveSpeed, rb.linearVelocity.y, finalVector.z * diveSpeed);
            if (timeElapsed > 0.5f)
            {
                if (grounded) break;
            }
            yield return null;
            
            timeElapsed += Time.deltaTime;
        }
        
        
        
        diving = false;
        
        if (!grounded && readyToJump && hasJumped && !InKnockback)
        {
            alreadyDived = true;
            float waitEnd = Time.time + 2f;
            while (Time.time < waitEnd && !grounded && !wallRunning && !InKnockback)
            {
                yield return null;
            }
        }

        alreadyDived = false;
        diveCoroutine = null;
    }

    /// <summary>True while coyote jump can still be performed (on ground or within active coyote window).</summary>
    public bool IsCoyoteJumpReady =>
        movementEnabled && !IsDead && !diving && !wallRunning &&
        (grounded || (canCoyoteJump && !actuallyJumped && !timeRanOut && Time.time - lastJumpTime > 0.2f));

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
                return unlockedCrouch && !diving && !dashing;
            case Ability.Sprint:
                return unlockedSprint && grounded && !crouching && !diving && !dashing;
            case Ability.DoubleJump:
                return JumpCount > 1 && !diving && (grounded || JumpsLeft > 0 || canCoyoteJump);
            case Ability.Dash:
                return unlockedDash && canDash && !dashing && !sliding && !diving && state != MovementState.crouching;
            case Ability.WallRun:
                if (wallRunScript == null) wallRunScript = GetComponent<WallRunning>();
                return wallRunScript != null ? wallRunScript.CanWallRun : unlockedWallRun && !crouching;
            case Ability.Dive:
                return unlockedDive && !alreadyDived && !diving && !sliding && state != MovementState.diving && !wallRunning;
            default:
                return false;
        }
    }

    private void TryDash()
    {
        if (!unlockedDash || !movementEnabled) return;
        if (!canDash || dashing || sliding || diving || state == MovementState.crouching) return;
        StartCoroutine(Dash());
    }

    private IEnumerator Dash()
    {

        dashing = true;
        canDash = false;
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
        
    }

    private void TrySlide()
    {
        if (!unlockedSlide || !movementEnabled) return;
        if (!grounded || sliding || dashing) return;
        StartCoroutine(Slide());
    }
 
    private IEnumerator Slide()
    {
        sliding = true;
        state = MovementState.sliding;
 
        Vector3 slideDir = orientation.forward * vertical + orientation.right * horizontal;
        if (slideDir == Vector3.zero) slideDir = orientation.forward;
        slideDir = slideDir.normalized;

        float slideDecayOrig = slideDecaySpeed;
        float currentSlideSpeed = sprintSpeed*1.5f;
        slideDecaySpeed = 0.0001f;
        float timer = Time.time;
        
        while (grounded && !InKnockback && GameInput.IsCrouchHeld(crouchKey) && currentSlideSpeed > crouchSpeed + 0.05f)
        {
            currentSlideSpeed = Mathf.Lerp(currentSlideSpeed, crouchSpeed, slideDecaySpeed * Time.deltaTime);
            rb.linearVelocity = new Vector3(slideDir.x * currentSlideSpeed, rb.linearVelocity.y, slideDir.z * currentSlideSpeed);
            if (timer > 3)
            {
                slideDecaySpeed = slideDecayOrig;
                timer = 0f;
            }
            slideDecaySpeed *= 1.25f;
            yield return null;
        }
        slideDecaySpeed = slideDecayOrig;
        state = MovementState.crouching;
        moveSpeed = crouchSpeed;
        sliding = false;
    }
    
    
}