using UnityEngine;
using System.Collections;
using System.Diagnostics;
using UnityEngine.InputSystem.Controls;
using Debug = UnityEngine.Debug;

public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    private float moveSpeed;
    public float walkSpeed;
    public float groundDrag;
    public float sprintSpeed;
    public float wallRunSpeed;
    
    [Header("Jumping")]
    public float jumpForce;
    public float jumpCooldown;
    public float airMultiplier;
    bool readyToJump;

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
        dashing,
        air
    }

    public bool wallRunning;
    private bool sliding;
    

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;

        readyToJump = true;
        
        startYscale = transform.localScale.y;
    }

    private void Update()
    {
        grounded = Physics.Raycast(groundCheck.position, Vector3.down, playerHeight* 0.5f + 0.3f, whatIsGround);
        
        Inputs();
        SpeedControl();
        StateHandler();

        //Drag
        if (grounded)
            rb.linearDamping = groundDrag;
        else 
            rb.linearDamping = 0;

        if (Input.GetKeyDown(sprintKey))
        {
            if (Time.time - lastShiftPress <= doubleTapWindow)
            {
                state = MovementState.dashing;
                TryDash();
            }
            //Guarantee either order works.
            else if ((Input.GetKey(crouchKey) && Input.GetKey(sprintKey)) || (Input.GetKey(sprintKey) && Input.GetKey(crouchKey)))
            {
                TrySlide();
            }

            lastShiftPress = Time.time;
        }

        
    }
    
    

    private void FixedUpdate()
    {
        Movement();
    }
    private void Inputs()
    {
        horizontal = Input.GetAxisRaw("Horizontal");
        vertical = Input.GetAxisRaw("Vertical");
        
        if (Input.GetKeyDown(jumpKey)  &&  grounded && readyToJump )
        {
            
            readyToJump = false;
            
            
            Jump();
            
            Invoke(nameof(ResetJump),  jumpCooldown);
        }

        //Crouch
        if (Input.GetKeyDown(crouchKey))
        {
            transform.localScale = new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);
            
            rb.AddForce(Vector3.down,  ForceMode.Impulse);
            //Make SURE that every frame its crouch speed
            if(Input.GetKey(crouchKey))
                moveSpeed = crouchSpeed;
        }
        
        //Stop Crouch
        if (!Input.GetKey(crouchKey))
        {
            if (transform.localScale.y < startYscale)
            {
                if (CanUncrouch())
                {
                
                    transform.localScale = new Vector3(transform.localScale.x, startYscale, transform.localScale.z);

                }
                else
                {
                    transform.localScale = new Vector3(transform.localScale.x, crouchYScale, transform.localScale.z);
                    
                }

            }
            
        }
            
    }
    

    private void StateHandler()
    {
        //Mode - WallRunning
        if (wallRunning)
        {
            state = MovementState.wallRunning;
            moveSpeed = wallRunSpeed;
        }
        
        //Mode - Crouching
        else if (grounded && (Input.GetKey(sprintKey) && Input.GetKey(crouchKey)) || (Input.GetKey(crouchKey) && Input.GetKey(sprintKey)))
        {
            state = MovementState.sliding;
        }
        
        else if (grounded && Input.GetKey(crouchKey))
        {
            state = MovementState.crouching;
            moveSpeed = crouchSpeed;
        }
        
        //Mode - Walking
        else if (grounded && !Input.GetKey(sprintKey))
        {
            state = MovementState.walking;
            moveSpeed = walkSpeed;
        }
        
        
        
        
        //Mode - Sprinting
        else if (grounded && Input.GetKey(sprintKey))
        {
            state =  MovementState.sprinting;
            moveSpeed = sprintSpeed;
        }
        else
        {
            state = MovementState.air;
        }
    }

    private void Movement()
    {
        moveDirection = orientation.forward * vertical + orientation.right * horizontal;


        if (OnSlope() && !exitingSlope)
        {
            rb.AddForce(GetSlopeMoveDirection() * moveSpeed * 20f, ForceMode.Force);

            if (rb.linearVelocity.y > 0f)
            {
                rb.AddForce(Vector3.down * 80f,  ForceMode.Force);
            }
        }
        
        else if (grounded)
        {
            rb.AddForce(moveDirection.normalized * moveSpeed * 10f, ForceMode.Force);
        }
        else if(!grounded)
        {
            rb.AddForce(moveDirection.normalized * moveSpeed * airMultiplier * 10f, ForceMode.Force);
        }

        rb.useGravity = !OnSlope();
    }

    public void SpeedControl()
    {
        //Limit slope speed
        if (OnSlope() && !exitingSlope)
        {
            if (rb.linearVelocity.magnitude > moveSpeed)
            {
                rb.linearVelocity = rb.linearVelocity.normalized * moveSpeed;
            }
        }

        //Limit on ground or in air
        else
        {

            if (!grounded)
            {
                Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

                if (flatVel.magnitude > moveSpeed)
                {
                    Vector3 limitedVel = Vector3.MoveTowards(flatVel, flatVel.normalized * moveSpeed,
                        airMultiplier * Time.deltaTime);
                    rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
                }

                if (flatVel.magnitude > moveSpeed * 1.5f)
                {
                    Vector3 limitedVel =  flatVel.normalized * moveSpeed*1.5f;
                    rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
                    
                    
                }
            }
        }
    }

    private void Jump()
    {
        if (OnSlope())
        {
            exitingSlope = true;
        }
        readyToJump = false;
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, jumpForce, rb.linearVelocity.z);
        
        rb.AddForce(transform.up * jumpForce, ForceMode.Impulse);
        
    }

    private void ResetJump()
    {
        readyToJump = true;
        exitingSlope = false;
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

    private void TryDash()
    {
        if (!canDash || dashing || sliding || state == MovementState.crouching) return;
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
        while (Time.time < endTime)
        {
            rb.linearVelocity = new Vector3(dashDir.x * dashSpeed, rb.linearVelocity.y, dashDir.z * dashSpeed);
            yield return null;
        }
 
        dashing = false;
        moveSpeed = walkSpeed;
        yield return new WaitForSeconds(dashCooldown);
        canDash = true;
        
    }

    private void TrySlide()
    {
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
        
        while (grounded && Input.GetKey(crouchKey) && currentSlideSpeed > crouchSpeed + 0.05f)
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