using NUnit.Framework;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// How to use
/// 1. Create empty object (Parent)
/// 2. Create platform and make it the child of said object 
/// 3. add this script to platform object
/// 4. add as many travel points as you like to the parent object
/// 5. position the points as you'd like
/// 6. add each point to the travelPoints list in the inspector in the order you want the platform to move
/// 

[RequireComponent(typeof(Rigidbody))]
public class PlatformMover : MonoBehaviour
{
    [SerializeField] private List<Transform> travelPoints = new List<Transform>();
    [SerializeField] private float speed = 2f;
    [SerializeField] private float waitTime = 0.5f;

    public Vector3 Velocity { get; private set; }

    private Rigidbody rb;
    private Vector3 target;
    private float waitTimer;
    private int startIndex = 0;
    private int currentIndex = 0;
    private bool isMovingForwards = true;


    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    void Start()
    {
        rb.position = travelPoints[startIndex].position;
        target = travelPoints[startIndex+1].position;
    }

    void FixedUpdate()
    {
        if (waitTimer > 0f)
        {
            waitTimer -= Time.fixedDeltaTime;
            Velocity = Vector3.zero;
            return;
        }

        Vector3 next = Vector3.MoveTowards(rb.position, target, speed * Time.fixedDeltaTime);
        Velocity = (next - rb.position) / Time.fixedDeltaTime;
        rb.MovePosition(next);

        if (next == target)
        {
            waitTimer = waitTime;
            if (isMovingForwards)
            {
                currentIndex++;
                if (currentIndex + 1 >= travelPoints.Count)
                {
                    isMovingForwards = false;
                    target = travelPoints[currentIndex - 1].position;
                }
                else
                {
                    target = travelPoints[currentIndex + 1].position;
                }
            }
            else 
            {
                currentIndex--;
                if (currentIndex - 1 < 0)
                {
                    isMovingForwards = true;
                    target = travelPoints[currentIndex + 1].position;
                }
                else
                {
                    target = travelPoints[currentIndex - 1].position;
                }
            }
        }
    }

    // Draws the path in the Scene view so you can see it while placing platforms
    void OnDrawGizmos()
    {
        if (travelPoints.Count == 0) return;
        if (travelPoints[0] == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(travelPoints[0].position, 0.2f);
        for (int i = 0; i < travelPoints.Count; i++)
        {
            if(travelPoints[i] == null) return;
            if (i + 1 >= travelPoints.Count)
                break;
            if (travelPoints[i+1] == null) return;
            Gizmos.DrawLine(travelPoints[i].position, travelPoints[i + 1].position);
            Gizmos.DrawWireSphere(travelPoints[i + 1].position, 0.2f);
        }
    }
}