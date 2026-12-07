
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Unity.Cinemachine;
using Unity.VisualScripting;


public class LevelComplete : MonoBehaviour
{
    //private Collider other;
    public CinemachineCamera camera;

    public Transform camPosStore;

    public Transform firstPersonPosition;

    public GameObject Card;

    public Transform spawnpoint;

    public Transform orientation;

    private GameObject parent;

    private PlayerMovement playerInit;

    private GameManager gm;

    private void Start()
    {
        playerInit = FindAnyObjectByType<PlayerMovement>();
        camera = FindAnyObjectByType<CinemachineCamera>();
        gm = GameManager.instance;
        for (int i = 0; i < playerInit.GetComponentsInChildren<Transform>().Length; i++)
        {
            if (playerInit.GetComponentsInChildren<Transform>()[i].name == "CameraPos")
            {
                firstPersonPosition = playerInit.GetComponentsInChildren<Transform>()[i];
            }
            if(playerInit.GetComponentsInChildren<Transform>()[i].name == "Orientation")
            {
                orientation = playerInit.GetComponentsInChildren<Transform>()[i];
            }
        }
        
    }
    private void OnTriggerEnter(Collider other)
    {

        PlayerMovement player = other.GetComponent<PlayerMovement>();

        parent = other.transform.parent.gameObject;

        

        ThirdPersonCam camScript = camera.GetComponent<ThirdPersonCam>();

        CinemachineOrbitalFollow orbitalFollow = camera.GetComponent<CinemachineOrbitalFollow>();

        CinemachineDecollider decollider = camera.GetComponent<CinemachineDecollider>();

        CinemachineRotationComposer rotationComposer = camera.GetComponent<CinemachineRotationComposer>();

        CinemachineInputAxisController axisController = camera.GetComponent<CinemachineInputAxisController>();

        if(other.tag == "Player")
        {
            FindAnyObjectByType<LevelManager>().EndLevel();
            FindAnyObjectByType<InputsUI>().canPause = false;
            GetComponent<BoxCollider>().enabled = false;
            gm.Score += 100;
            gm.LevelsFinished++;

            Debug.Log("Player Finished Level");
        }

        if (player == null)
        {
            player = other.GetComponentInParent<PlayerMovement>();
        }
        GetComponentInChildren<MeshRenderer>().enabled = false; //disable visuals for level exit
        if (player.crouching)
        {
            player.crouching = false;
        }

        player.movementEnabled = false;
        //Stop player movement basically so he dont slide into frame
        if (player != null) 
        {
            playerInit.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
        }    

        camPosStore = camera.transform;

        axisController.enabled = false;
        rotationComposer.enabled = false;
        decollider.enabled = false;
        orbitalFollow.enabled = false;
        camScript.enabled = false;

        player.movementEnabled = false;

        StartCoroutine(MoveCamera(player.transform));

        Cursor.visible = true;

        Cursor.lockState = CursorLockMode.None;
        
        
    }

    //TODO
    //Fix Camera always turning left when completing a level
    IEnumerator MoveCamera(Transform player)
    {
        GameObject yo = null;
        
        foreach (Transform child in parent.transform)
        {
            if (child.name == "Orientation")
            {
                Debug.Log("Orientation found");
                orientation = child;
            }

            if (child.name == "Yo")
            {
                yo = child.gameObject;
            }
        }
        
        float time = 1.2f;
        Vector3 cameraPosition = camera.transform.position;

        Quaternion startRotation = camera.transform.rotation;

        float targetY = orientation != null ? orientation.eulerAngles.y : camera.transform.eulerAngles.y;
        
        Quaternion cameraRotation = Quaternion.Euler(-15f ,targetY , 0f);
        
        
        float elapsedTime = 0f;
        while (time > elapsedTime)
        {
            elapsedTime += Time.deltaTime;
            float percentageComplete = elapsedTime / time;

            float easedPercentage = Mathf.SmoothStep(0f, 1f, percentageComplete);

            camera.transform.position = Vector3.Lerp(cameraPosition, firstPersonPosition.position, easedPercentage);
            camera.transform.rotation = Quaternion.Slerp(startRotation, cameraRotation, easedPercentage);
            yield return null;
        }
        
        yo.SetActive(false);
        Transform refOrientation = orientation != null ? orientation : player;
        camera.transform.position = firstPersonPosition.position;
        // 1. Calculate the spawn position 3 units in front of the spawn point
        Vector3 spawnPos = refOrientation.position + (refOrientation.transform.forward * 5f) + (Vector3.up * 3f); 

        // 2. Calculate the desired rotation (facing back at the player/spawnpoint)
        Quaternion spawnRot = refOrientation.rotation * Quaternion.Euler(0f, 180f, 0f);

        // 3. FIX: Pass the corrected 'spawnRot' directly into Instantiate
        
        GameObject card = Instantiate(Card, spawnPos, spawnRot);


        List<Transform> children = new List<Transform>();
        foreach (Transform child in card.transform)
        {
            children.Add(child);
            BoxCollider boxCollider = child.GetComponent<BoxCollider>();
            if (boxCollider == null)
            {
                boxCollider = child.GetComponentInParent<BoxCollider>();
            }

            boxCollider.enabled = false;
        }

        yield return new WaitForSeconds(4.78f/1.5f);

        
        foreach (Transform child in children)
        {
            BoxCollider boxCollider = child.GetComponent<BoxCollider>();
            if (boxCollider == null)
            {
                boxCollider = child.GetComponentInParent<BoxCollider>();
            }
            boxCollider.enabled = true;
        }

        yield return null;
    }
}