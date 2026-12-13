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
using System.Diagnostics;

public class CardUpgrade : MonoBehaviour
{
    //public Ability unlockedAbilities { get; private set; } = Ability.None;
    static readonly Ability[] abilities = Enum.GetValues(typeof(Ability))
        .Cast<Ability>()
        .Where(a => a != Ability.None)
        .ToArray();
    static readonly GurtAbility[] gurtAbilities = Enum.GetValues(typeof(GurtAbility))
        .Cast<GurtAbility>()
        .ToArray();

    [HideInInspector] public Ability attachedAbility = Ability.None;
    [HideInInspector] public GurtAbility attachedGurtAbility = GurtAbility.None;
    [HideInInspector] public bool hasBeenRolled;
    [HideInInspector] public bool hasBeenChosen;

    [Header("Roll Weights")]
    [Tooltip("Base weight for every player (Yo) ability.")]
    [SerializeField] float playerBaseWeight = 1f;
    [Tooltip("Multiplier applied to a player ability Yo does not own yet.")]
    [SerializeField] float unownedPlayerMultiplier = 3f;
    [SerializeField] float gurtSpitWeight = 2.5f;
    [SerializeField] float gurtCloneWeight = 2.5f;
    [SerializeField] float gurtSpeedWeight = 1f;
    [SerializeField] float gurtJumpWeight = 1f;
    [SerializeField] float gurtNoneWeight = 0.5f;
    [Tooltip("Multiplier applied to a Gurt ability he does not own yet.")]
    [SerializeField] float unownedGurtMultiplier = 3f;

    private BoxCollider boxCollider;
    
    private LevelComplete levelcomplete;
    private LevelComplete endlessIntroOwner;
    private bool isEndlessIntroCard;

    /// <summary>Marks this card instance as the Endless Mode starting card pick.</summary>
    public void ConfigureAsEndlessIntro(LevelComplete owner)
    {
        isEndlessIntroCard = true;
        endlessIntroOwner = owner;
    }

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
    [Header("Visuals")]
    [SerializeField] CardLibrary cardLibrary;
    [SerializeField] private TextMeshPro playerText;
    [SerializeField] private TextMeshPro gurtTextMesh;
    [SerializeField] private TextMeshPro playerTitle;
    [SerializeField] private TextMeshPro gurtTitle;
    private MeshRenderer rend;
    
    //Camera
    private ThirdPersonCam camScript;
    private CinemachineOrbitalFollow orbitalFollow;
    private CinemachineDecollider decollider;
    private CinemachineRotationComposer rotationComposer;
    private CinemachineInputAxisController axisController;
    private GameManager gm;
    internal BoxCollider CardCollider => boxCollider;
    internal TextMeshPro PlayerTitleText => playerTitle;
    internal TextMeshPro GurtTitleText => gurtTitle;

    private void Start()
    {
        gm = GameManager.instance;
        boxCollider = GetComponent<BoxCollider>();
        rend = GetComponentInChildren<MeshRenderer>();
        camera = FindAnyObjectByType<CinemachineCamera>();
        mainCam = Camera.main;

        parent = transform.parent.gameObject;
        if (parent != null && parent.GetComponent<CardUpgradeController>() == null)
        {
            parent.AddComponent<CardUpgradeController>();
        }

        if (!hasBeenRolled)
        {
            RollGroup();
        }

        GurtGrabCard = GameObject.Find("GurtCardGrab");
        gurt = null;
        
        camScript = camera.GetComponent<ThirdPersonCam>();
        
        orbitalFollow = camera.GetComponent<CinemachineOrbitalFollow>();

        decollider = camera.GetComponent<CinemachineDecollider>();

        rotationComposer = camera.GetComponent<CinemachineRotationComposer>();
        
        axisController = camera.GetComponent<CinemachineInputAxisController>();

        levelcomplete = endlessIntroOwner != null ? endlessIntroOwner : FindAnyObjectByType<LevelComplete>();
        thirdpersonCamPos = levelcomplete != null ? levelcomplete.camPosStore : null;

        SetCardVisuals();
        
        
    }

    private bool? lastVisualGamepad;
    private GamepadBrand lastVisualBrand = GamepadBrand.None;
    private int lastVisualBindingsVersion = -1;

    void Update()
    {
        if (Time.timeScale <= 0f || hasBeenChosen) return;

        if (lastVisualGamepad != GameInput.LastUsedGamepad ||
            lastVisualBrand != GameInput.LastGamepadBrand ||
            lastVisualBindingsVersion != GameInput.BindingsVersion)
        {
            SetCardVisuals();
        }

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && mainCam != null)
        {
            Ray ray = mainCam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (gameObject.layer == CardUpgradeController.OverlayLayer)
            {
                if (Physics.Raycast(ray, out RaycastHit hit, 200f, 1 << CardUpgradeController.OverlayLayer))
                {
                    if (hit.collider.gameObject == this.gameObject || hit.transform.IsChildOf(transform))
                    {
                        SelectCard();
                    }
                }
            }
            else if (boxCollider != null && boxCollider.enabled && boxCollider.Raycast(ray, out _, 200f))
            {
                SelectCard();
            }
        }
    }

    public void SelectCard()
    {
        if (hasBeenChosen) return;
        hasBeenChosen = true;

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
                if (gm.HasAbility(Ability.Dash)) gm.IncreaseDash(1); // add future Dash increase?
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
                if (gm.HasAbility(Ability.Sprint)) gm.IncreaseSprint(.5f);
                gm.Unlock(Ability.Sprint);
                break;
            case Ability.WallRun:
                if (gm.HasAbility(Ability.WallRun)) gm.IncreaseWallRun(1); // add future wallrun increase?
                gm.Unlock(Ability.WallRun);
                break;
            default:
                break;
        }
        gm.RecordMoveSelected(attachedAbility);
        gm.RecordUpgradeCollected();

        List<CardUpgrade> siblings = new List<CardUpgrade>();
        foreach (Transform child in parent.transform)
        {
            if (child == this.transform) continue;
            if (child.TryGetComponent<CardUpgrade>(out CardUpgrade sibling)) siblings.Add(sibling);
        }

        if (siblings.Count == 0)
        {
            UnityEngine.Debug.LogWarning("CardUpgrade: no sibling cards found for Gurt to choose from.");
            return;
        }

        CardUpgrade gurtsChosenCard = DrawWithoutReplacement(new List<CardUpgrade>(siblings),
            c => GurtWeight(c.attachedGurtAbility));
        Transform gurtCard = gurtsChosenCard.transform;

        switch (gurtsChosenCard.attachedGurtAbility)
        {
            case GurtAbility.None:
                gm.GurtIncreaseJump(1); 
                gm.GurtIncreaseSpeed(1);
                UnityEngine.Debug.Log("Gurt chose: Jump++, Speed++");
                break;
            case GurtAbility.Clone:
                if (gm.GurtHasAbility(GurtAbility.Clone)) gm.GurtIncreaseClones(1);
                gm.GurtUnlock(GurtAbility.Clone);
                UnityEngine.Debug.Log("Gurt chose: Clone");
                break;
            case GurtAbility.Jump:
                if (gm.GurtHasAbility(GurtAbility.Jump)) gm.GurtIncreaseJump(1);
                gm.GurtUnlock(GurtAbility.Jump);
                UnityEngine.Debug.Log("Gurt chose: Jump");
                break;
            case GurtAbility.Speed:
                if (gm.GurtHasAbility(GurtAbility.Speed)) gm.GurtIncreaseSpeed(.5f);
                gm.GurtUnlock(GurtAbility.Speed);
                UnityEngine.Debug.Log("Gurt chose: Speed");
                break;
            case GurtAbility.Spit:
                if (gm.GurtHasAbility(GurtAbility.Spit)) gm.GurtIncreaseSpit(3);
                gm.GurtUnlock(GurtAbility.Spit);
                UnityEngine.Debug.Log("Gurt chose: Spit");
                break;
            default:
                break;
        }
        
        if (this.TryGetComponent<Animator>(out animator))
        {
            animator.SetTrigger("selected");
        }
        

        //Should always be true, but just to make sure it only does this once
        if (gurt == null)
        {
            Vector3 gurtSpawn = gurtCard.TransformPoint(new Vector3(0f, 0f, -0.333f));
            GameObject gurt = Instantiate(GurtGrabCard, gurtSpawn, gurtCard.rotation);
            CardUpgradeController.ApplyOverlayLayerRecursively(gurt);
            VoiceDirector.PlayGurtSelect(gurt.transform);
            
            GameObject sibling = gurtCard.gameObject;
        
            StartCoroutine(AnimateCardRisingThenDestroy(gurt, sibling));
        
            //Get Gurt's and Card's Animators, then trigger them. Hopefully it lines up
            gurtCard.TryGetComponent<Animator>(out siblingAnimator);
            gurt.TryGetComponent<Animator>(out gurtAnimator);
        
            gurtAnimator.SetTrigger("GrabCard");
            siblingAnimator.SetTrigger("CardGrabbed");
            
            
        }
    }
    void RollGroup()
    {
        List<CardUpgrade> group = new List<CardUpgrade>(parent.GetComponentsInChildren<CardUpgrade>());
        if (!group.Contains(this)) group.Add(this);

        List<Ability> playerPool = new List<Ability>(abilities);
        List<GurtAbility> gurtPool = new List<GurtAbility>(gurtAbilities);

        foreach (CardUpgrade card in group)
        {
            if (playerPool.Count == 0) playerPool.AddRange(abilities);
            if (gurtPool.Count == 0) gurtPool.AddRange(gurtAbilities);

            card.attachedAbility = DrawWithoutReplacement(playerPool, PlayerWeight);
            card.attachedGurtAbility = DrawWithoutReplacement(gurtPool, GurtWeight);
            card.hasBeenRolled = true;
        }
    }

    float PlayerWeight(Ability ability)
    {
        return playerBaseWeight * (gm.HasAbility(ability) ? 1f : unownedPlayerMultiplier);
    }

    float GurtWeight(GurtAbility ability)
    {
        float baseWeight = ability switch
        {
            GurtAbility.Spit => gurtSpitWeight,
            GurtAbility.Clone => gurtCloneWeight,
            GurtAbility.Speed => gurtSpeedWeight,
            GurtAbility.Jump => gurtJumpWeight,
            _ => gurtNoneWeight,
        };
        bool unowned = ability != GurtAbility.None && !gm.GurtHasAbility(ability);
        return baseWeight * (unowned ? unownedGurtMultiplier : 1f);
    }

    static T DrawWithoutReplacement<T>(List<T> pool, Func<T, float> weightOf)
    {
        float total = 0f;
        foreach (T item in pool) total += Mathf.Max(0f, weightOf(item));

        float roll = Random.Range(0f, total);
        for (int i = 0; i < pool.Count; i++)
        {
            roll -= Mathf.Max(0f, weightOf(pool[i]));
            if (roll < 0f)
            {
                T chosen = pool[i];
                pool.RemoveAt(i);
                return chosen;
            }
        }

        T last = pool[pool.Count - 1];
        pool.RemoveAt(pool.Count - 1);
        return last;
    }

    private void SetCardVisuals()
    {
        lastVisualGamepad = GameInput.LastUsedGamepad;
        lastVisualBrand = GameInput.LastGamepadBrand;
        lastVisualBindingsVersion = GameInput.BindingsVersion;

        string crouchBtn = GameInput.GetCrouchLabel();
        string sprintBtn = GameInput.GetSprintLabel();
        string diveBtn = GameInput.GetDiveLabel();
        string jumpBtn = GameInput.GetJumpLabel();

        string yoTitleText = "";
        string gurtTitleText = "";
        string text = "";
        string gurtText = "";
        switch (attachedAbility) 
        {
            case Ability.Crouch:
                text = gm.HasAbility(Ability.Crouch) ? "Increase crouch speed" : $"{crouchBtn} to crouch+";
                yoTitleText = "Knee Surgery";
                rend.materials[0].mainTexture = cardLibrary.crouchCard;
                break;
            case Ability.Dash:
                text = gm.HasAbility(Ability.Dash) ? "Increase dash distance" : $"Tap {sprintBtn} x2 to dash";
                yoTitleText = "Gassy";
                rend.materials[0].mainTexture = cardLibrary.dashCard;
                break;
            case Ability.Dive:
                text = gm.HasAbility(Ability.Dive) ? "Increase dive distance" : $"{diveBtn} to dive";
                yoTitleText = "Ballsy";
                rend.materials[0].mainTexture = cardLibrary.diveCard;
                break;
            case Ability.DoubleJump:
                text = gm.HasAbility(Ability.DoubleJump) ? "Increase jump height" : $"Double/triple jump ({jumpBtn})";
                yoTitleText = "Lightweight";
                rend.materials[0].mainTexture = cardLibrary.doubleJumpCard;
                break;
            case Ability.Sprint:
                text = gm.HasAbility(Ability.Sprint) ? "Increase sprint speed" : $"{sprintBtn} to sprint";
                yoTitleText = "New Shoes";
                rend.materials[0].mainTexture = cardLibrary.sprintCard;
                break;
            case Ability.WallRun:
                text = gm.HasAbility(Ability.WallRun) ? "Increase wall run speed" : "Run on certain walls";
                yoTitleText = "Parkour";
                rend.materials[0].mainTexture = cardLibrary.wallRunCard;
                break;
            default:
                text = "???";
                break;
        }
        switch (attachedGurtAbility) 
        {
            case GurtAbility.None:
                gurtText = "More speed, more jump";
                gurtTitleText = "Steroids";
                rend.materials[2].mainTexture = cardLibrary.jumpDistanceGurtCard;
                break;
            case GurtAbility.Clone:
                gurtText = gm.GurtHasAbility(GurtAbility.Clone) ? "Max clones increase" : "Gurt can clone himself";
                gurtTitleText = "Breed";
                rend.materials[2].mainTexture = cardLibrary.cloneGurtCard;
                break;
            case GurtAbility.Jump:
                gurtText = gm.GurtHasAbility(GurtAbility.Jump) ? "Jump distance increase" : "Jump distance x1.5";
                gurtTitleText = "Leg Day";
                rend.materials[2].mainTexture = cardLibrary.jumpDistanceGurtCard;
                break;
            case GurtAbility.Speed:
                gurtText = gm.GurtHasAbility(GurtAbility.Speed) ? "Speed increase" : "Speed x2";
                gurtTitleText = "Goblin Mode";
                rend.materials[2].mainTexture = cardLibrary.speedGurtCard;
                break;
            case GurtAbility.Spit:
                gurtText = gm.GurtHasAbility(GurtAbility.Spit) ? "Spit velocity increase" : "Gurt can spit";
                gurtTitleText = "Congestion";
                rend.materials[2].mainTexture = cardLibrary.spitGurtCard;
                break;
            default:
                gurtText = "???";
                break;
        }

        playerText.text = text;
        playerTitle.text = yoTitleText;
        gurtTitle.text = gurtTitleText;
        gurtTextMesh.text = gurtText;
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
        
        UnityEngine.Debug.Log("Camera Enabled");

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

        if (isEndlessIntroCard && endlessIntroOwner != null)
        {
            movement.movementEnabled = false;
            endlessIntroOwner.FinishEndlessIntroCardSelection();
            yield return new WaitForSeconds(1.5f);
            Destroy(gameObject);
            yield break;
        }

        //Just forcing the next scene manually
   
        int sceneIndex = SceneManager.GetActiveScene().buildIndex;
        if (gm.LevelsFinished >= gm.levelsNeededToWin && !gm.endlessMode)
        {
            if (LoadingScreenManager.Instance)
            {
                LoadingScreenManager.Instance.LoadScene("OutroCutscene");
            }
            else
            {
                SceneManager.LoadScene("OutroCutscene");
            }
        }
        else if (LoadingScreenManager.Instance != null) 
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
