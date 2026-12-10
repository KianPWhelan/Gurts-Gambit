using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class Button : MonoBehaviour
{
    MeshRenderer mesh;
    MeshRenderer wireMesh;
    Material myMat;
    ButtonDoor door;

    private float buttonDuration = 10f;
    private float remainingTime = 0f;
    private bool timerActive = false;
    private float lastRetriggerTime = float.NegativeInfinity;
    public bool isPressed = false;

    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;

    [Header("World Timer Display")]
    [SerializeField] private float timerHoverHeight = 1.35f;
    [SerializeField] private float openedBannerDuration = 1.2f;
    [SerializeField] private float retriggerCooldown = 0.25f;

    private Canvas worldTimerCanvas;
    private Image timerBackdrop;
    private TextMeshProUGUI timerLabel;
    private float openBannerHideTime = float.NegativeInfinity;
    private bool doorWasOpenVisual;

    public float RemainingTime => remainingTime;
    public bool IsTimerActive => timerActive;

    private void Start()
    {
        mesh = GetComponentInChildren<MeshRenderer>();
        WireRouter wireRouter = GetComponentInChildren<WireRouter>();
        wireMesh = wireRouter != null ? wireRouter.GetComponent<MeshRenderer>() : null;
        if (mesh != null) myMat = mesh.material;
        door = GetComponentInParent<ButtonDoor>();

        if (door != null) buttonDuration = door.timer;
        BuildWorldTimerDisplay();
    }

    private void Update()
    {
        if (door != null && door.isOpen)
        {
            if (timerActive)
            {
                timerActive = false;
                remainingTime = 0f;
            }
            return;
        }

        if (timerActive && isPressed)
        {
            remainingTime = Mathf.Max(0f, remainingTime - Time.deltaTime);
            UpdateCountdownVisual();

            if (remainingTime <= 0f)
            {
                timerActive = false;
                Reset();
                if (door != null) door.RefreshDoorAudioAndVisuals();
            }
        }
    }

    private void LateUpdate()
    {
        if (worldTimerCanvas == null) return;

        if (doorWasOpenVisual && Time.time >= openBannerHideTime && worldTimerCanvas.gameObject.activeSelf)
        {
            worldTimerCanvas.gameObject.SetActive(false);
        }

        if (!worldTimerCanvas.gameObject.activeSelf) return;

        Camera cam = Camera.main;
        if (cam != null)
        {
            Transform t = worldTimerCanvas.transform;
            Vector3 toCam = t.position - cam.transform.position;
            if (toCam.sqrMagnitude > 0.001f)
            {
                t.rotation = Quaternion.LookRotation(toCam.normalized, cam.transform.up);
            }
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        if (door != null && door.isOpen) return;

        float fullDuration = door != null ? door.timer : buttonDuration;

        if (!isPressed)
        {
            if (myMat != null) myMat.color = Color.green;
            if (wireMesh != null) wireMesh.material.color = Color.green;
            isPressed = true;
            lastRetriggerTime = Time.time;

            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);

            if (door != null)
            {
                // Activating a fresh button syncs its timer to existing active buttons (if any), else full duration.
                if (door.TryGetSiblingActiveTime(this, out float syncedRemaining))
                {
                    remainingTime = syncedRemaining;
                }
                else
                {
                    remainingTime = fullDuration;
                }
                timerActive = true;

                door.CheckButtons();
                if (!door.isOpen)
                {
                    UpdateCountdownVisual();
                }
            }
            else
            {
                remainingTime = fullDuration;
                timerActive = true;
                UpdateCountdownVisual();
            }
        }
        else if (Time.time - lastRetriggerTime >= retriggerCooldown)
        {
            // Already activated: stepping on this button refreshes ONLY its own timer without resetting other buttons.
            lastRetriggerTime = Time.time;
            remainingTime = fullDuration;
            timerActive = true;
            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
            UpdateCountdownVisual();
            if (door != null) door.RefreshDoorAudioAndVisuals();
        }
    }

    public void OnDoorOpenedPermanent()
    {
        timerActive = false;
        remainingTime = 0f;
        isPressed = true;
        if (myMat != null) myMat.color = Color.green;
        if (wireMesh != null) wireMesh.material.color = Color.green;

        if (worldTimerCanvas == null) BuildWorldTimerDisplay();
        if (worldTimerCanvas != null && timerLabel != null)
        {
            doorWasOpenVisual = true;
            openBannerHideTime = Time.time + openedBannerDuration;
            worldTimerCanvas.gameObject.SetActive(true);
            timerLabel.text = "OPEN!";
            timerLabel.color = new Color(0.32f, 1f, 0.45f, 1f);
            if (timerBackdrop != null) timerBackdrop.color = new Color(0.05f, 0.16f, 0.08f, 0.88f);
        }
    }

    public void Reset()
    {
        if (door != null && door.isOpen) return;

        if (myMat != null) myMat.color = Color.red;
        if (wireMesh != null) wireMesh.material.color = Color.red;
        isPressed = false;
        timerActive = false;
        remainingTime = 0f;
        doorWasOpenVisual = false;
        if (worldTimerCanvas != null) worldTimerCanvas.gameObject.SetActive(false);
        AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
    }

    private void UpdateCountdownVisual()
    {
        if (worldTimerCanvas == null) BuildWorldTimerDisplay();
        if (worldTimerCanvas == null || timerLabel == null) return;

        doorWasOpenVisual = false;
        worldTimerCanvas.gameObject.SetActive(true);

        float total = Mathf.Max(0.01f, door != null ? door.timer : buttonDuration);
        float ratio = Mathf.Clamp01(remainingTime / total);

        int totalBtns = door != null ? door.ButtonCount : 1;
        int pressedBtns = door != null ? door.PressedButtonCount : 1;

        timerLabel.text = totalBtns > 1
            ? $"{remainingTime:0.0}s ({pressedBtns}/{totalBtns})"
            : $"{remainingTime:0.0}s";

        timerLabel.color = Color.Lerp(new Color(1f, 0.25f, 0.22f, 1f), new Color(1f, 0.92f, 0.28f, 1f), ratio);
        if (timerBackdrop != null) timerBackdrop.color = new Color(0.06f, 0.07f, 0.10f, 0.84f);
    }

    private void BuildWorldTimerDisplay()
    {
        if (worldTimerCanvas != null) return;

        GameObject canvasObj = new GameObject("ButtonWorldTimer", typeof(RectTransform), typeof(Canvas));
        canvasObj.transform.SetParent(transform, false);
        canvasObj.transform.position = transform.position + Vector3.up * timerHoverHeight;
        canvasObj.transform.localScale = Vector3.one * 0.012f;

        worldTimerCanvas = canvasObj.GetComponent<Canvas>();
        worldTimerCanvas.renderMode = RenderMode.WorldSpace;
        worldTimerCanvas.sortingOrder = 25;

        RectTransform canvasRt = canvasObj.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(180f, 52f);

        GameObject bgObj = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
        bgObj.transform.SetParent(canvasObj.transform, false);
        RectTransform bgRt = bgObj.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        timerBackdrop = bgObj.GetComponent<Image>();
        timerBackdrop.color = new Color(0.06f, 0.07f, 0.10f, 0.84f);
        timerBackdrop.raycastTarget = false;

        GameObject textObj = new GameObject("TimerText", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObj.transform.SetParent(canvasObj.transform, false);
        RectTransform textRt = textObj.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(8f, 4f);
        textRt.offsetMax = new Vector2(-8f, -4f);

        timerLabel = textObj.GetComponent<TextMeshProUGUI>();
        timerLabel.alignment = TextAlignmentOptions.Center;
        timerLabel.fontSize = 30f;
        timerLabel.fontStyle = FontStyles.Bold;
        timerLabel.enableAutoSizing = true;
        timerLabel.fontSizeMin = 16f;
        timerLabel.fontSizeMax = 32f;
        timerLabel.textWrappingMode = TextWrappingModes.NoWrap;
        timerLabel.raycastTarget = false;

        canvasObj.SetActive(false);
    }
}
