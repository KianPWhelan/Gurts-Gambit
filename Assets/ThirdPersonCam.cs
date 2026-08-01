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



    private float walkHeightTop = 4f;
    private float walkHeightCenter = 1.25f;
    private float walkHeightBottom = 0f;

    private float walkRadiusTop = 6f;
    private float walkRadiusCenter = 4.5f;
    private float walkRadiusBottom = 3.5f;




    public float rotSpeed;

    public Transform combatLookat;

    public CameraType camType;

    public enum CameraType
    {
        Basic,
        Combat
    }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        orbitalFollow = thirdPersonCamera.GetComponent<CinemachineOrbitalFollow>();

    }

    private void Update()
    {
        Vector3 viewDir = player.position - new Vector3(transform.position.x, player.position.y, transform.position.z);
        orientation.forward = viewDir.normalized;


        float horizontal = Input.GetAxis("Horizontal");
        float vertical = Input.GetAxis("Vertical");


        if (camType == CameraType.Basic)
        {
            Vector3 inputDir = orientation.forward * vertical + orientation.right * horizontal;

            if (inputDir != Vector3.zero)
            {
                playerObj.forward = Vector3.Slerp(playerObj.forward, inputDir.normalized, rotSpeed * Time.deltaTime);

            }
        }
        else if (camType == CameraType.Combat)
        {
            Vector3 combatDir = combatLookat.position -
                                new Vector3(transform.position.x, combatLookat.position.y, transform.position.z);
            orientation.forward = combatDir.normalized;

            playerObj.forward = combatDir.normalized;
            
            float targetTopH = walkHeightTop + 1.5f;
            float targetCenterH = walkHeightCenter + 1.75f;
            float targetBottomH = walkHeightBottom - 0.5f;

            float targetTopR = walkRadiusTop + 1.5f;
            float targetCenterR = walkRadiusCenter + 1.75f;
            float targetBottomR = walkRadiusBottom - 0.5f;

            float transitionSpeed = 5.0f;


            if (Input.GetKey(KeyCode.LeftShift))
            {
                
                orbitalFollow.Orbits.Top.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Top.Radius, targetTopR,
                    transitionSpeed * Time.deltaTime);
                orbitalFollow.Orbits.Center.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Center.Radius,
                    targetCenterR, transitionSpeed * Time.deltaTime);
                orbitalFollow.Orbits.Bottom.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Bottom.Radius,
                    targetBottomR, transitionSpeed * Time.deltaTime);

                
            }
            else
            {
                orbitalFollow.Orbits.Top.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Top.Radius, walkRadiusTop,
                    transitionSpeed * Time.deltaTime);
                orbitalFollow.Orbits.Center.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Center.Radius,
                    walkRadiusCenter, transitionSpeed * Time.deltaTime);
                orbitalFollow.Orbits.Bottom.Radius = Mathf.MoveTowards(orbitalFollow.Orbits.Bottom.Radius,
                    walkRadiusBottom, transitionSpeed * Time.deltaTime);

                
            }
        }
    }
}
        
    

