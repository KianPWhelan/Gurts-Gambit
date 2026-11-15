using System;
using Unity.Cinemachine;
using UnityEngine;


public class ThirdPersonCam : MonoBehaviour
{
    [Header("References")] public Transform orientation;
    public Transform player;
    public Transform playerObj;
    public Rigidbody rb;

    [SerializeField] private CinemachineCamera thirdPersonCamera;
    private CinemachineOrbitalFollow orbitalFollow;
    private CinemachineDecollider decollider;

    
    
    private float walkHeightTop = 4f;
    private float walkHeightCenter = 1.25f;
    private float walkHeightBottom = 0f;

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

        orbitalFollow = thirdPersonCamera.GetComponent<CinemachineOrbitalFollow>();
        orbitalFollow.Radius = 5f;
        decollider = thirdPersonCamera.GetComponent<CinemachineDecollider>();
        mwheelSphereOrbitmax = orbitalFollow.Radius + 2f;
        mwheelSphereOrbitmin = orbitalFollow.Radius - 2f;
    }

    private void Update()
    {
       
        Vector3 viewDir = player.position - new Vector3(transform.position.x, player.position.y, transform.position.z);
        orientation.forward = viewDir.normalized;

        decollider.CameraRadius = orbitalFollow.Radius;

        float horizontal = Input.GetAxis("Horizontal");
        float vertical = Input.GetAxis("Vertical");

        float mwheel = Input.GetAxis("Mouse ScrollWheel");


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


                        if (Input.GetKey(KeyCode.LeftShift))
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
    

