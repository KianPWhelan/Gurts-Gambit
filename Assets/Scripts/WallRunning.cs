

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using Quaternion = UnityEngine.Quaternion;
using Vector3 = UnityEngine.Vector3;

public class WallRunning : MonoBehaviour
{
    [Header("WallRunning")]

    public LayerMask wallLayer;
    public LayerMask groundLayer;
    public float wallRunForce;
    public float maxWallRunTime;
    public float wallRunCooldown;
    public float fallOffWRCooldown;

    [Header("Input")]
    private float horizontalInput;
    private float verticalInput;

    public bool isGravOn;

    public float wallCheckDistance;
    public float minJumpHeight;

    [Header("Detection")]
    private bool wallOnRight;
    
    [Header("WallJump")]
    
    public float wallJumpSideForce;
    public float wallJumpUpForce;

    [Header("References")]
    public Transform orientation;

    private PlayerMovement move;
    private Rigidbody rb;
    //private CharacterController cc;

    private float originallinearDamp;
    
    private bool canWallRun = true;

    /// <summary>True when wall-running is unlocked and currently able to engage or active.</summary>
    public bool CanWallRun => move != null && move.unlockedWallRun && move.movementEnabled && !move.IsDead && !move.crouching && (canWallRun || move.wallRunning);

    // NEW: tracks how long we've been wall running this run
    private float wallRunTimer;

    public Transform position;

    

    public Animator animator;
    
    public readonly int WRLHash = Animator.StringToHash("WR.L");
    public readonly int WRRHash = Animator.StringToHash("WR.R");

    void Start()
    {
        if (!position)
        {
            position = null;
        }
        
        animator = GetComponentInChildren<Animator>();
        //cc = GetComponent<CharacterController>();
        rb = GetComponent<Rigidbody>();
        move = GetComponent<PlayerMovement>();
        isGravOn = true;

        originallinearDamp = rb.linearDamping;

    }

    void Update()
    {
        if (move == null) return;
        wallRunForce = move.moveSpeed;

        if (move.IsLedgeGrabbing || move.IsMantling || move.IsGroundPounding)
        {
            if (move.wallRunning) StopWallRun();
            return;
        }

        if (!move.unlockedWallRun)
        {
            return;
        }
        CheckForWalls();
        StateMachine();

        if (!move.wallRunning && !move.IsLedgeGrabbing && !move.IsMantling && !move.IsGroundPounding)
        {
            animator.SetBool(WRLHash, false);
            animator.SetBool(WRRHash, false);
            rb.useGravity = true;
        }
    }

    private void FixedUpdate()
    {
        
        if (move.wallRunning)
        {
            WallRunningMovement();
        }
    }

    private RaycastHit wallHit;
    private bool hasWall;

    private void CheckForWalls()
    {
        hasWall = false;
        float best = float.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 dir  = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
            if (position)
            {
                if (Physics.Raycast(position.position, dir, out RaycastHit hit, wallCheckDistance, wallLayer) &&
                    hit.distance < best)
                {
                    best = hit.distance;
                    wallHit = hit;
                    hasWall = true;
                }
            }else
            if (Physics.Raycast(transform.position, dir, out RaycastHit hit, wallCheckDistance, wallLayer)
                && hit.distance < best)
            {
                best = hit.distance;
                wallHit = hit;
                hasWall = true;
            }
            if (hasWall)
            {   wallOnRight = Vector3.Dot(orientation.right, -wallHit.normal) > 0f;}
           
        }
        
    }

    private bool AboveGround()
    {
        return !Physics.Raycast(transform.position, Vector3.down, minJumpHeight, groundLayer) && !move.grounded;
    }

    private float lastWallTime;
    private void StateMachine()
    {
        if (move.grounded) canWallRun = true;
        

        bool wallDetected = hasWall && AboveGround();
        
        lastWallTime = Time.time;
        bool wallRecent = Time.time - lastWallTime < 0.05f;
       
        UnityEngine.Vector2 moveInput = GameInput.ReadMove();
        horizontalInput = moveInput.x;
        verticalInput = moveInput.y;

        // --- Start wall run ---
       
        if (wallDetected && !move.wallRunning && canWallRun && move.unlockedWallRun && !move.crouching)
        {
            
            move.canCoyoteJump = false;
            move.cantJumpWallRun = true;
            StartWallRun();
        }
       
        if (move.wallRunning)
        {
            if (!hasWall)
            {
                StopWallRun();
                move.cantJumpWallRun = false;
            }
            
            //wallRunTimer += Time.deltaTime;
            rb.useGravity = false;

            if (GameInput.WasJumpPressedThisFrame(move != null ? move.jumpKey : KeyCode.Space))
            {
                WallJump();
                wallRunTimer = maxWallRunTime;
            }
            else if (wallRunTimer >= maxWallRunTime || !wallRecent)
            {
                rb.linearDamping = originallinearDamp;
                StopWallRun();
                wallRunTimer = maxWallRunTime;
                canWallRun = false;
            }
        }
        
    }

    private void StartWallRun()
    {

        if (move.diving)
        {
            move.CancelDive();
        }
        GameManager.instance?.RecordMoveUsed("WallRun");
        move.wallRunning = true;
        wallRunTimer = 0f;
        rb.useGravity = false;
        isGravOn = false;
        
        //rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        //rb.AddForce(Vector3.up * 15f, ForceMode.Impulse);
        Vector3 v = Vector3.ProjectOnPlane(rb.linearVelocity, wallHit.normal);
        v.y = 0f;
        rb.linearVelocity = Vector3.ClampMagnitude(v, move.wallRunSpeed * move.SpeedMultiplier);

        rb.AddForce(Vector3.up * 15f, ForceMode.Impulse);
    }

    private void WallRunningMovement()
    {
        move.JumpsLeft = move.JumpCount-1; //Gives double jump back if you have it
        move.grounded = !move.grounded;
        move.canCoyoteJump = false;
        animator.SetBool(WRLHash, !wallOnRight);
        animator.SetBool(WRRHash, wallOnRight);
            
        
        wallRunTimer += Time.deltaTime;
        if (rb.useGravity)
        {
            rb.useGravity = false;
            isGravOn = false;
            
        }
        
        rb.linearDamping = 0;

        float tempGravity = 10f;
        
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, tempGravity-(wallRunTimer*13), rb.linearVelocity.z);
        
        Vector3 wallNormal = wallHit.normal;
        Vector3 wallForward = Vector3.Cross(wallNormal, transform.up);
        
        Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        Vector3 intent = flatVel.sqrMagnitude > 1f ? flatVel : orientation.forward;
        if (Vector3.Dot(wallForward, intent) < 0f) wallForward = -wallForward;
        // if ((orientation.forward - wallForward).magnitude > (orientation.forward - -wallForward).magnitude)
        // {
        //     wallForward = -wallForward;
        // }
        
        rb.AddForce(wallForward * wallRunForce * move.SpeedMultiplier, ForceMode.Force);
        rb.AddForce(-wallNormal * 12f, ForceMode.Force);
    }

    private void StopWallRun()
    {
        //Set both to false, i dont wanna check individually
        animator.SetBool(WRLHash, false);
        animator.SetBool(WRRHash, false);
        
       
        canWallRun = false;
        Invoke(nameof(ResetWallRun), fallOffWRCooldown);
        isGravOn = true;
        //rb.useGravity = true;
        rb.linearDamping = originallinearDamp;
        move.wallRunning = false;
    }

    public void ForceStopWallRunForLedge()
    {
        if (move != null && move.wallRunning)
        {
            StopWallRun();
        }
    }

    public void ResetWallRunCooldown()
    {
        CancelInvoke(nameof(ResetWallRun));
        canWallRun = true;
        wallRunTimer = 0f;
        if (move != null) move.cantJumpWallRun = false;
    }

    private void ResetWallRun()
    {
        canWallRun = true;
        move.cantJumpWallRun = false;
        
    }

    private void WallJump()
    {
        animator.SetBool(WRLHash, false);
        animator.SetBool(WRRHash, false);

        //rb.useGravity = true;
        rb.linearDamping = originallinearDamp;
        isGravOn = true;
        Vector3 wallNormal = wallHit.normal;

        Vector3 forceToApply = (wallNormal * wallJumpSideForce) + (transform.up * wallJumpUpForce);

        rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        rb.AddForce(forceToApply, ForceMode.VelocityChange);
        move?.ResetDiveToken();
        move?.ActivateVariableJump();

        Invoke(nameof(ResetWallRun), wallRunCooldown);
        move.wallRunning = false;
        canWallRun = false;
        
    }
}
