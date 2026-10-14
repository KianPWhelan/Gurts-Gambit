

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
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
    private RaycastHit leftWallHit;
    private RaycastHit rightWallHit;
    private bool wallLeft;
    private bool wallRight;
    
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

    // NEW: tracks how long we've been wall running this run
    private float wallRunTimer;
    

    void Start()
    {
        //cc = GetComponent<CharacterController>();
        rb = GetComponent<Rigidbody>();
        move = GetComponent<PlayerMovement>();
        isGravOn = true;

        originallinearDamp = rb.linearDamping;

    }

    void Update()
    {
        wallRunForce = move.moveSpeed;
        if (!move.unlockedWallRun)
        {
            return;
        }
        CheckForWalls();
        StateMachine();
        if (move.grounded)
        {
            rb.linearDamping = originallinearDamp;
        }
    }

    private void FixedUpdate()
    {
        
        if (move.wallRunning)
        {
            WallRunningMovement();
        }
    }

    private void CheckForWalls()
    {
        wallRight = Physics.Raycast(transform.position, orientation.right, out rightWallHit, wallCheckDistance, wallLayer);
        wallLeft = Physics.Raycast(transform.position, -orientation.right, out leftWallHit, wallCheckDistance, wallLayer);
    }

    private bool AboveGround()
    {
        
        return !Physics.Raycast(transform.localPosition, Vector3.down, minJumpHeight, groundLayer) && !move.grounded;
    }

    private void StateMachine()
    {
        if (move.grounded)
        {
            canWallRun = true;
        }
        horizontalInput = Input.GetAxis("Horizontal");
        verticalInput = Input.GetAxis("Vertical");

        bool wallDetected = (wallLeft || wallRight) && AboveGround();

        // --- Start wall run ---
        if (wallDetected && !move.wallRunning && canWallRun && move.unlockedWallRun && !move.crouching)
        {
            StartWallRun();
        }

       
        if (move.wallRunning)
        {
            //wallRunTimer += Time.deltaTime;
            rb.useGravity = false;

            if (Input.GetKeyDown(KeyCode.Space))
            {
                WallJump();
                wallRunTimer = maxWallRunTime;
            }
            else if (wallRunTimer >= maxWallRunTime || !wallDetected)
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
        move.wallRunning = true;
        wallRunTimer = 0f;

        rb.useGravity = false;
        isGravOn = false;
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        rb.AddForce(Vector3.up * 15f, ForceMode.Impulse);
    }

    private void WallRunningMovement()
    {
        wallRunTimer += Time.deltaTime;
        if (rb.useGravity)
        {
            rb.useGravity = false;
            isGravOn = false;
            
        }
        
        rb.linearDamping = 0;

        float tempGravity = 10f;
        
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, tempGravity-(wallRunTimer*13), rb.linearVelocity.z);
        
        Vector3 wallNormal = wallRight ? rightWallHit.normal : leftWallHit.normal;
        Vector3 wallForward = Vector3.Cross(wallNormal, transform.up);

        if ((orientation.forward - wallForward).magnitude > (orientation.forward - -wallForward).magnitude)
        {
            wallForward = -wallForward;
        }
        
        rb.AddForce(wallForward * wallRunForce, ForceMode.Force);
        rb.AddForce(-wallNormal * 12f, ForceMode.Force);
    }

    private void StopWallRun()
    {
        move.wallRunning = false;
        canWallRun = false;
        Invoke(nameof(ResetWallRun), fallOffWRCooldown);
        isGravOn = true;
        //rb.useGravity = true;
        rb.linearDamping = originallinearDamp;
    }

    private void ResetWallRun()
    {
        canWallRun = true;
    }

    private void WallJump()
    {
        //rb.useGravity = true;
        rb.linearDamping = originallinearDamp;
        isGravOn = true;
        Vector3 wallNormal = wallRight ? rightWallHit.normal : leftWallHit.normal;

        Vector3 forceToApply = (wallNormal * wallJumpSideForce) + (transform.up * wallJumpUpForce);
        
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        rb.AddForce(forceToApply, ForceMode.VelocityChange);

        move.wallRunning = false;
        canWallRun = false;
        Invoke(nameof(ResetWallRun), wallRunCooldown);
    }
}
