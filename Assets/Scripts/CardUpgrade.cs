using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using Unity.VectorGraphics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

public class CardUpgrade : MonoBehaviour
{
    public Ability unlockedAbilities { get; private set; } = Ability.None;
    private BoxCollider boxCollider;
    
    private LevelComplete levelcomplete;

    private Collider other;

    public int randomAbility;
    
    public int setRandomAbility;

    public CinemachineCamera camera;
    public Camera mainCam;
    private Transform thirdpersonCamPos;

    private PlayerMovement movement;

    private GameObject parent;

    private Animator animator;
    private Animator gurtAnimator;
    private Animator siblingAnimator;

    private GameObject gurt;
    public GameObject GurtGrabCard;
    
    //Camera
    private ThirdPersonCam camScript;
    private CinemachineOrbitalFollow orbitalFollow;
    private CinemachineDecollider decollider;
    private CinemachineRotationComposer rotationComposer;
    private CinemachineInputAxisController axisController;
    private GameManager gm;
    private void Start()
    {
        gm = GameManager.instance;
        
        camera = FindAnyObjectByType<CinemachineCamera>();
        mainCam = Camera.main;
        randomAbility = Random.Range(1, 8);
        //setRandomAbility = 3;

        //randomAbility = setRandomAbility;

        parent = transform.parent.gameObject;

        GurtGrabCard = GameObject.Find("GurtCardGrab");
        gurt = null;
        
        camScript = camera.GetComponent<ThirdPersonCam>();
        
        orbitalFollow = camera.GetComponent<CinemachineOrbitalFollow>();

        decollider = camera.GetComponent<CinemachineDecollider>();

        rotationComposer = camera.GetComponent<CinemachineRotationComposer>();
        
        axisController = camera.GetComponent<CinemachineInputAxisController>();

        levelcomplete =  FindObjectOfType<LevelComplete>();
        thirdpersonCamPos = levelcomplete.camPosStore;
        
        
    }

    void Update()
    {
        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            Ray ray = mainCam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                if (hit.collider.gameObject == this.gameObject || hit.transform.IsChildOf(transform))
                {

                    movement = FindAnyObjectByType<PlayerMovement>();


                    foreach (Transform child in parent.transform)
                    {
                        BoxCollider box = child.GetComponent<BoxCollider>();
                        if (box == null)
                        {
                            box = child.GetComponentInParent<BoxCollider>();
                        }

                        if (box)
                        {
                            box.enabled = false;
                        }
                    }


                    if (randomAbility == 1)
                    {
                        if (gm.HasAbility(Ability.Sprint))
                        {
                            gm.IncreaseSprint(0.2f);
                            Debug.Log("Sprint Speed Increased!");
                        }
                        else gm.Unlock(Ability.Sprint);
                        Debug.Log("Sprint Speed Unlocked!");
                    }

                    if (randomAbility == 2)
                    {
                        if (gm.HasAbility(Ability.DoubleJump))
                        {
                            gm.IncreaseJump(1);
                            Debug.Log("Jump Height Increased!");
                        }
                        else gm.Unlock(Ability.DoubleJump);
                        Debug.Log("Double Jump Unlocked!");
                    }

                    //Jump is easiest to test
                    if (randomAbility == 3)
                    {
                        gm.IncreaseJump(1);
                        Debug.Log("Jump Height Increased!");
                    }

                    if (randomAbility == 4)
                    {
                        if (gm.HasAbility(Ability.Dive))
                        {
                            gm.IncreaseDive(1);
                            Debug.Log("Dive Distance Increased!");
                        }
                        else
                        {
                            gm.Unlock(Ability.Dive);
                            Debug.Log("Dive Unlocked!");
                        }
                        
                    }


                    if (randomAbility == 5)
                    {
                        gm.Unlock(Ability.WallRun);
                        Debug.Log("Wall Run Unlocked!");
                    }

                    if (randomAbility == 6)
                    {
                        if (gm.HasAbility(Ability.Dash))
                        {
                            //Dash buff potentially?
                            Debug.Log("U alredy hav dash ):");
                        }

                        else gm.Unlock(Ability.Dash);
                        Debug.Log("Dash Unlocked!");
                    }
                    if (randomAbility == 7)
                    {
                        if (gm.HasAbility(Ability.Crouch))
                        {
                            gm.IncreaseCrouch(1);
                            Debug.Log("Crouch speed increased!");
                        }
                        else 
                        {
                            gm.Unlock(Ability.Crouch);
                            Debug.Log("Crouch Unlocked!");
                        }
                        

                    }

                    List<Transform> siblings = new List<Transform>();

                    int numSiblings = 0;

                    foreach (Transform child in parent.transform)
                    {
                        if (child != this.transform)
                        {
                            siblings.Add(child);
                            numSiblings++;
                        }
                    }
        
                    int random = Random.Range(0, numSiblings);
                    Transform gurtCard = siblings[random];
                    Debug.Log(gurtCard);
                    
                    gurtCard.TryGetComponent<CardUpgrade>(out CardUpgrade cardUpgrade);
                    int gurtRandomAbility = cardUpgrade.randomAbility;
                    
                    if (this.TryGetComponent<Animator>(out animator))
                    {
                        animator.SetTrigger("selected");
                    }
                    

                    //Should always be true, but just to make sure it only does this once
                    if (gurt == null)
                    {
                        Vector3 gurtSpawn = siblings[random].TransformPoint(new Vector3(0f, 0f, -0.333f));
                        GameObject gurt = Instantiate(GurtGrabCard, gurtSpawn, siblings[random].rotation);
                        
                        GameObject sibling = siblings[random].gameObject;
                    
                        StartCoroutine(AnimateCardRisingThenDestroy(gurt, sibling));
                    
                        //Get Gurt's and Card's Animators, then trigger them. Hopefully it lines up
                        siblings[random].TryGetComponent<Animator>(out siblingAnimator);
                        gurt.TryGetComponent<Animator>(out gurtAnimator);
                    
                        gurtAnimator.SetTrigger("GrabCard");
                        siblingAnimator.SetTrigger("CardGrabbed");
                        
                        
                    }
                }
            }
        }
    }
    

    IEnumerator MoveCam3rdPerson()
    {
        float time = 1.2f;
        Vector3 cameraPosition = camera.transform.position;

        Quaternion startRotation = camera.transform.rotation;
        Quaternion cameraRotation = Quaternion.Euler(-15f, 0f, 0f);

        float elapsedTime = 0f;

        while (time > elapsedTime)
        {
            elapsedTime += Time.deltaTime;
            float percentageComplete = elapsedTime / time;

            float easedPercentage = Mathf.SmoothStep(0f, 1f, percentageComplete);

            camera.transform.position = Vector3.Lerp(cameraPosition, thirdpersonCamPos.position, easedPercentage);
            camera.transform.rotation = Quaternion.Slerp(startRotation, cameraRotation, easedPercentage);
            yield return null;
        }
        camera.transform.position = thirdpersonCamPos.position;
        
        axisController.enabled = true;
        rotationComposer.enabled = true;
        decollider.enabled = true;
        orbitalFollow.enabled = true;
        camScript.enabled = true;
        
        Debug.Log("Camera Enabled");

        Cursor.visible = false;

        Cursor.lockState = CursorLockMode.Locked;


        yield return null;
    }

    IEnumerator AnimateCardRisingThenDestroy(GameObject gurt, GameObject sibling)
    {
        float time = 0f;
        Vector3 startPos = this.transform.position;
        Vector3 endPos = transform.position + (new Vector3(0, 7, 0));
        float endTime = 3f;

        yield return new WaitForSeconds(2f);
        while (time < endTime) 
        {

            if (time >= 2.8)
            {
                Destroy(gurt);
                Destroy(sibling);
            }
            time += Time.deltaTime;
            float percentageComplete = time / endTime;

            float easedPercentage = Mathf.SmoothStep(-1f, 3f, percentageComplete);
            this.transform.position = Vector3.Lerp(startPos, endPos , easedPercentage);
            yield return null;
        } 
        
        yield return new WaitForSeconds(3f);

        movement.movementEnabled = true;
        
        this.GetComponentInChildren(typeof(MeshRenderer)).GetComponent<MeshRenderer>().enabled = false;
        
        this.transform.parent = null;
        //DontDestroyOnLoad(this);

        //Just forcing the next scene manually
        //int sceneIndex = SceneManager.GetActiveScene().buildIndex + 1;
        int sceneIndex = SceneManager.GetActiveScene().buildIndex;
        //if (sceneIndex >= SceneManager.sceneCountInBuildSettings)
        //{
        //    SceneManager.LoadScene(0);
        //}
        //else 
        //{
        //    SceneManager.LoadScene(sceneIndex);
        //}
        if(LoadingScreenManager.Instance != null) 
        {
            LoadingScreenManager.Instance.LoadScene("Main");
        }
        else
        {
            SceneManager.LoadScene(sceneIndex);
        }
            

        //StartCoroutine(MoveCam3rdPerson());

        yield return new WaitForSeconds(3f);
        
        Destroy(gameObject);
    }
    
}
