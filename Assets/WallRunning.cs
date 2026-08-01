

using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class WallRunning : MonoBehaviour
{
    [Header("WallRunning")]

    public LayerMask wallLayer;
    public LayerMask groundLayer;
    public float wallRunForce;
    public float maxWallRunTime;
    public float wallRunCooldown;

    [Header("Input")]
    private float horizontalInput;
    private float verticalInput;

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
    private CharacterController cc;

    private bool canWallRun = true;

    // NEW: tracks how long we've been wall running this run
    private float wallRunTimer;

    void Start()
    {
        cc = GetComponent<CharacterController>();
        rb = GetComponent<Rigidbody>();
        move = GetComponent<PlayerMovement>();
    }

    void Update()
    {
        CheckForWalls();
        StateMachine();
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
        horizontalInput = Input.GetAxis("Horizontal");
        verticalInput = Input.GetAxis("Vertical");

        bool wallDetected = (wallLeft || wallRight) && AboveGround();

        // --- Start wall run ---
        if (wallDetected && !move.wallRunning && canWallRun)
        {
            StartWallRun();
        }

       
        if (move.wallRunning)
        {
            wallRunTimer += Time.deltaTime;

            if (Input.GetKeyDown(KeyCode.Space))
            {
                WallJump();
                wallRunTimer = maxWallRunTime;
            }
            else if (!wallDetected || wallRunTimer >= maxWallRunTime)
            {
                StopWallRun();
                wallRunTimer = maxWallRunTime;
            }
        }
    }

    private void StartWallRun()
    {
        move.wallRunning = true;
        wallRunTimer = 0f;
    }

    private void WallRunningMovement()
    {
        //Vector3 target = new Vector3(rb.linearVelocity.x, 0.1f, rb.linearVelocity.z);
        
        //rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, target, Time.deltaTime * 5f);
        
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);  
        
        Vector3 wallNormal = wallRight ? rightWallHit.normal : leftWallHit.normal;
        Vector3 wallForward = Vector3.Cross(wallNormal, transform.up);

        if ((orientation.forward - wallForward).magnitude > (orientation.forward - -wallForward).magnitude)
        {
            wallForward = -wallForward;
        }

        //rb.AddForce(wallForward * wallRunForce, ForceMode.Force);
    }

    private void StopWallRun()
    {
        move.wallRunning = false;
        canWallRun = false;
        Invoke(nameof(ResetWallRun), wallRunCooldown);
    }

    private void ResetWallRun()
    {
        canWallRun = true;
    }

    private void WallJump()
    {
        Vector3 wallNormal = wallRight ? rightWallHit.normal : leftWallHit.normal;

        Vector3 forceToApply = (wallNormal * wallJumpSideForce) + (transform.up * wallJumpUpForce);
        
        
        
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        rb.AddForce(forceToApply, ForceMode.VelocityChange);

        move.wallRunning = false;
        canWallRun = false;
        Invoke(nameof(ResetWallRun), wallRunCooldown);
    }
}
