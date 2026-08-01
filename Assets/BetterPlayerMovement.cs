using UnityEngine;
using System.Collections;

public class BetterPlayerMovement : MonoBehaviour
{
    public float moveSpeed;
    public Transform orientation;
    
    float horizontal;
    float vertical;

    private Vector3 moveDirection;

    private Rigidbody rb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;
    }

    private void Update()
    {
        Inputs();
    }

    private void FixedUpdate()
    {
        Movement();
    }
    private void Inputs()
    {
        horizontal = Input.GetAxis("Horizontal");
        vertical = Input.GetAxis("Vertical");
    }

    private void Movement()
    {
        moveDirection = orientation.forward * vertical + orientation.right * horizontal;
        
        rb.AddForce(moveDirection.normalized * moveSpeed * 10f, ForceMode.Force);
    }
}