using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Cinemachine;
using Unity.VectorGraphics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

public class CardUpgrade : MonoBehaviour
{
    //public Ability unlockedAbilities { get; private set; } = Ability.None;
    static readonly Ability[] abilities = Enum.GetValues(typeof(Ability))
        .Cast<Ability>()
        .Where(a => a != Ability.None)
        .ToArray();
    static readonly GurtAbility[] gurtAbilities = Enum.GetValues(typeof(GurtAbility))
        .Cast<GurtAbility>()
        .Where(a => a != GurtAbility.None)
        .ToArray();

    private Ability attachedAbility = Ability.None;
    private GurtAbility attachedGurtAbility = GurtAbility.None;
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

    [SerializeField] private TextMeshPro playerText;
    [SerializeField] private TextMeshPro gurtText;
    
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

        attachedAbility = abilities[UnityEngine.Random.Range(0, abilities.Length)];
        attachedGurtAbility = gurtAbilities[UnityEngine.Random.Range(0, gurtAbilities.Length)];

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

        SetCardText();
        
        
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

                    switch (attachedAbility)
                    {
                        case Ability.Crouch:
                            if (gm.HasAbility(Ability.Crouch)) gm.IncreaseCrouch(1);
                            gm.Unlock(Ability.Crouch);
                            break;
                        case Ability.Dash:
                            if (gm.HasAbility(Ability.Dash)); // add future Dash increase?
                            gm.Unlock(Ability.Dash);
                            break;
                        case Ability.Dive:
                            if (gm.HasAbility(Ability.Dive)) gm.IncreaseDive(1);
                            gm.Unlock(Ability.Dive);
                            break;
                        case Ability.DoubleJump:
                            if (gm.HasAbility(Ability.DoubleJump)) gm.IncreaseJump(1);
                            gm.Unlock(Ability.DoubleJump);
                            break;
                        case Ability.Sprint:
                            if (gm.HasAbility(Ability.Sprint)) gm.IncreaseSprint(.2f);
                            gm.Unlock(Ability.Sprint);
                            break;
                        case Ability.WallRun:
                            if (gm.HasAbility(Ability.WallRun)); // add future wallrun increase?
                            gm.Unlock(Ability.WallRun);
                            break;
                        default:
                            break;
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
    private void SetCardText()
    {
        string text = "";
        switch (attachedAbility) 
        {
            case Ability.Crouch:
                text = gm.HasAbility(Ability.Crouch) ? "Increase crouch walk speed" : "Unlock crouch";
                break;
            case Ability.Dash:
                text = gm.HasAbility(Ability.Dash) ? "Unlock dash" : "Unlock dash";
                break;
            case Ability.Dive:
                text = gm.HasAbility(Ability.Dive) ? "Increase dive distance" : "Unlock dive";
                break;
            case Ability.DoubleJump:
                text = gm.HasAbility(Ability.DoubleJump) ? "Increase jump" : "Unlock double jump";
                break;
            case Ability.Sprint:
                text = gm.HasAbility(Ability.Sprint) ? "Increase sprint speed" : "Unlock sprint";
                break;
            case Ability.WallRun:
                text = gm.HasAbility(Ability.WallRun) ? "Unlock wall run" : "Unlock wall run";
                break;
            default:
                text = "???";
                break;
        }
        playerText.text = text;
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
