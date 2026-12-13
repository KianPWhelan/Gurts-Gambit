using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Manages controller, keyboard, and mouse-hover selection across a group of 3D <see cref="CardUpgrade"/> cards.
/// Automatically attached to the cards' parent object at runtime.
/// </summary>
public class CardUpgradeController : MonoBehaviour
{
    private const float FocusScaleMultiplier = 1.12f;
    private const float FocusPopDistance = 0.28f;
    private const float StickDeadzone = 0.5f;
    private const float RepeatInitialDelay = 0.35f;
    private const float RepeatInterval = 0.18f;
    public const int OverlayLayer = 15;
    private static readonly Color HighlightTitleColor = new Color(1f, 0.88f, 0.25f, 1f);
    private static readonly Color PromptColor = new Color(1f, 0.92f, 0.45f, 1f);

    private class CardEntry
    {
        public CardUpgrade card;
        public BoxCollider collider;
        public Vector3 baseLocalPos;
        public Vector3 baseLocalScale;
        public Color basePlayerTitleColor;
        public Color baseGurtTitleColor;
    }

    private readonly List<CardEntry> entries = new List<CardEntry>();
    private Camera mainCam;
    private Camera cardOverlayCam;
    private int savedMainCullingMask;
    private bool hasSavedMainCullingMask;
    private bool initializedCards;
    private bool selectionFinished;
    private int selectedIndex = -1;
    private int prevNavDir;
    private float nextRepeatTime;

    // Screen-space prompt positioned beneath the focused 3D card
    private GameObject overlayCanvasObj;
    private RectTransform promptRoot;
    private TMP_Text prefixLabel;
    private TMP_Text suffixLabel;
    private Image leftClickIcon;
    private Texture2D leftClickTexture;
    private Sprite leftClickSprite;
    private bool? lastPromptGamepadState;
    private GamepadBrand lastPromptBrand = GamepadBrand.None;
    private int lastPromptBindingsVersion = -1;

    private void Update()
    {
        if (selectionFinished) return;

        if (!initializedCards)
        {
            TryInitializeReadyCards();
            if (!initializedCards) return;
        }

        if (AnyCardChosen())
        {
            FinishSelection();
            return;
        }

        if (!GameInput.IsGameplayInputSuppressed())
        {
            HandleNavigationInput();
            HandleMouseHoverSync();
            HandleConfirmInput();
        }

        UpdateCardVisuals();
        UpdatePromptOverlay();
    }

    private void LateUpdate()
    {
        if (cardOverlayCam != null && mainCam != null)
        {
            cardOverlayCam.fieldOfView = mainCam.fieldOfView;
            cardOverlayCam.nearClipPlane = mainCam.nearClipPlane;
            cardOverlayCam.farClipPlane = mainCam.farClipPlane;
        }
    }

    private void OnDestroy()
    {
        DestroyOverlay();
        CleanupCardOverlayCamera();
    }

    private void TryInitializeReadyCards()
    {
        mainCam = Camera.main;
        if (mainCam == null) return;

        CardUpgrade[] found = GetComponentsInChildren<CardUpgrade>();
        if (found == null || found.Length == 0) return;

        bool anyReady = false;
        for (int i = 0; i < found.Length; i++)
        {
            BoxCollider col = found[i].CardCollider != null ? found[i].CardCollider : found[i].GetComponent<BoxCollider>();
            if (col != null && col.enabled && !found[i].hasBeenChosen)
            {
                anyReady = true;
                break;
            }
        }

        if (!anyReady) return;

        entries.Clear();
        for (int i = 0; i < found.Length; i++)
        {
            CardUpgrade c = found[i];
            if (c == null) continue;

            entries.Add(new CardEntry
            {
                card = c,
                collider = c.CardCollider != null ? c.CardCollider : c.GetComponent<BoxCollider>(),
                baseLocalPos = c.transform.localPosition,
                baseLocalScale = c.transform.localScale,
                basePlayerTitleColor = c.PlayerTitleText != null ? c.PlayerTitleText.color : Color.white,
                baseGurtTitleColor = c.GurtTitleText != null ? c.GurtTitleText.color : Color.white,
            });
        }

        // Sort left-to-right in screen space so Left/Right input always matches visual order.
        entries.Sort((a, b) =>
        {
            float ax = mainCam.WorldToScreenPoint(a.card.transform.position).x;
            float bx = mainCam.WorldToScreenPoint(b.card.transform.position).x;
            return ax.CompareTo(bx);
        });

        initializedCards = true;

        if (GameInput.LastUsedGamepad && entries.Count > 0)
        {
            selectedIndex = entries.Count / 2;
        }

        ApplyOverlayLayerRecursively(gameObject);
        SetupCardOverlayCamera();
        BuildOverlay();
    }

    public static void ApplyOverlayLayerRecursively(GameObject root)
    {
        if (root == null) return;
        root.layer = OverlayLayer;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child != null) child.gameObject.layer = OverlayLayer;
        }
    }

    private void SetupCardOverlayCamera()
    {
        if (mainCam == null || cardOverlayCam != null) return;

        UniversalAdditionalCameraData baseData = mainCam.GetUniversalAdditionalCameraData();
        if (baseData == null) return;

        if (!hasSavedMainCullingMask)
        {
            savedMainCullingMask = mainCam.cullingMask;
            hasSavedMainCullingMask = true;
        }
        mainCam.cullingMask = savedMainCullingMask & ~(1 << OverlayLayer);

        GameObject camObj = new GameObject("CardOverlayCamera");
        camObj.transform.SetParent(mainCam.transform, false);
        camObj.transform.localPosition = Vector3.zero;
        camObj.transform.localRotation = Quaternion.identity;

        cardOverlayCam = camObj.AddComponent<Camera>();
        cardOverlayCam.fieldOfView = mainCam.fieldOfView;
        cardOverlayCam.nearClipPlane = mainCam.nearClipPlane;
        cardOverlayCam.farClipPlane = mainCam.farClipPlane;
        cardOverlayCam.cullingMask = 1 << OverlayLayer;
        cardOverlayCam.depth = mainCam.depth + 1f;

        UniversalAdditionalCameraData overlayData = cardOverlayCam.GetUniversalAdditionalCameraData();
        if (overlayData != null)
        {
            overlayData.renderType = CameraRenderType.Overlay;
            overlayData.renderShadows = false;
            overlayData.renderPostProcessing = false;
        }

        if (!baseData.cameraStack.Contains(cardOverlayCam))
        {
            baseData.cameraStack.Add(cardOverlayCam);
        }
    }

    private void CleanupCardOverlayCamera()
    {
        if (mainCam != null)
        {
            UniversalAdditionalCameraData baseData = mainCam.GetUniversalAdditionalCameraData();
            if (baseData != null && cardOverlayCam != null)
            {
                baseData.cameraStack.Remove(cardOverlayCam);
            }
            if (hasSavedMainCullingMask)
            {
                mainCam.cullingMask = savedMainCullingMask;
                hasSavedMainCullingMask = false;
            }
        }

        if (cardOverlayCam != null)
        {
            Destroy(cardOverlayCam.gameObject);
            cardOverlayCam = null;
        }
    }

    private bool AnyCardChosen()
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].card != null && entries[i].card.hasBeenChosen)
            {
                return true;
            }
        }
        return false;
    }

    private void HandleNavigationInput()
    {
        if (entries.Count == 0) return;

        int dir = ReadHorizontalNavDirection();
        if (dir == 0)
        {
            prevNavDir = 0;
            return;
        }

        float now = Time.unscaledTime;
        bool step = dir != prevNavDir || now >= nextRepeatTime;
        if (step)
        {
            if (selectedIndex < 0)
            {
                selectedIndex = entries.Count / 2;
            }
            else
            {
                selectedIndex = Mathf.Clamp(selectedIndex + dir, 0, entries.Count - 1);
            }

            nextRepeatTime = now + (dir != prevNavDir ? RepeatInitialDelay : RepeatInterval);
        }

        prevNavDir = dir;
    }

    private void HandleMouseHoverSync()
    {
        if (Mouse.current == null || mainCam == null) return;
        if (GameInput.LastUsedGamepad && Mouse.current.delta.ReadValue().sqrMagnitude < 2f) return;

        Ray ray = mainCam.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (Physics.Raycast(ray, out RaycastHit hit, 200f, 1 << OverlayLayer))
        {
            for (int i = 0; i < entries.Count; i++)
            {
                CardUpgrade c = entries[i].card;
                if (c != null && (hit.collider.gameObject == c.gameObject || hit.transform.IsChildOf(c.transform)))
                {
                    selectedIndex = i;
                    return;
                }
            }
        }
        else if (!GameInput.LastUsedGamepad && prevNavDir == 0 && Mouse.current.delta.ReadValue().sqrMagnitude > 0.5f)
        {
            selectedIndex = -1;
        }
    }

    private void HandleConfirmInput()
    {
        if (selectedIndex < 0 || selectedIndex >= entries.Count) return;

        if (GameInput.WasUISubmitPressedThisFrame())
        {
            CardEntry chosen = entries[selectedIndex];
            if (chosen.card != null && !chosen.card.hasBeenChosen &&
                (chosen.collider == null || chosen.collider.enabled))
            {
                ResetCardTransformsAndTitles();
                chosen.card.SelectCard();
                FinishSelection();
            }
        }
    }

    private int ReadHorizontalNavDirection()
    {
        float x = 0f;

        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            float stickX = pad.leftStick.x.ReadValue();
            float dpadX = pad.dpad.x.ReadValue();
            if (Mathf.Abs(dpadX) >= StickDeadzone) x = dpadX;
            else if (Mathf.Abs(stickX) >= StickDeadzone) x = stickX;
        }

        Keyboard kb = Keyboard.current;
        if (Mathf.Abs(x) < StickDeadzone && kb != null)
        {
            if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) x -= 1f;
            if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) x += 1f;
        }

        if (x <= -StickDeadzone) return -1;
        if (x >= StickDeadzone) return 1;
        return 0;
    }

    private void UpdateCardVisuals()
    {
        Vector3 localPopOffset = Vector3.zero;
        if (mainCam != null)
        {
            Vector3 worldTowardCam = -mainCam.transform.forward * FocusPopDistance;
            localPopOffset = transform.InverseTransformVector(worldTowardCam);
        }

        float t = Mathf.Clamp01(Time.deltaTime * 12f);
        for (int i = 0; i < entries.Count; i++)
        {
            CardEntry e = entries[i];
            if (e.card == null) continue;

            bool focused = i == selectedIndex;
            Vector3 targetScale = focused ? e.baseLocalScale * FocusScaleMultiplier : e.baseLocalScale;
            Vector3 targetPos = focused ? e.baseLocalPos + localPopOffset : e.baseLocalPos;

            e.card.transform.localScale = Vector3.Lerp(e.card.transform.localScale, targetScale, t);
            e.card.transform.localPosition = Vector3.Lerp(e.card.transform.localPosition, targetPos, t);

            if (e.card.PlayerTitleText != null)
                e.card.PlayerTitleText.color = focused ? HighlightTitleColor : e.basePlayerTitleColor;
            if (e.card.GurtTitleText != null)
                e.card.GurtTitleText.color = focused ? HighlightTitleColor : e.baseGurtTitleColor;
        }
    }

    private void ResetCardTransformsAndTitles()
    {
        for (int i = 0; i < entries.Count; i++)
        {
            CardEntry e = entries[i];
            if (e.card == null) continue;

            e.card.transform.localScale = e.baseLocalScale;
            e.card.transform.localPosition = e.baseLocalPos;

            if (e.card.PlayerTitleText != null) e.card.PlayerTitleText.color = e.basePlayerTitleColor;
            if (e.card.GurtTitleText != null) e.card.GurtTitleText.color = e.baseGurtTitleColor;
        }
    }

    private void FinishSelection()
    {
        if (selectionFinished) return;
        selectionFinished = true;
        ResetCardTransformsAndTitles();
        DestroyOverlay();
    }

    private void BuildOverlay()
    {
        if (overlayCanvasObj != null) return;

        overlayCanvasObj = new GameObject("CardSelectionOverlay");
        Canvas canvas = overlayCanvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = overlayCanvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

        GameObject promptObj = new GameObject("SelectPromptRow");
        promptObj.transform.SetParent(overlayCanvasObj.transform, false);
        promptRoot = promptObj.AddComponent<RectTransform>();
        promptRoot.anchorMin = Vector2.zero;
        promptRoot.anchorMax = Vector2.zero;
        promptRoot.pivot = new Vector2(0.5f, 1f);

        HorizontalLayoutGroup layout = promptObj.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 6f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = promptObj.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TMP_FontAsset font = (entries.Count > 0 && entries[0].card != null && entries[0].card.PlayerTitleText != null)
            ? entries[0].card.PlayerTitleText.font
            : null;

        prefixLabel = CreatePromptText("PrefixText", promptRoot, font, "Press ");

        GameObject iconObj = new GameObject("LeftClickIcon");
        iconObj.transform.SetParent(promptRoot, false);
        LayoutElement iconLayout = iconObj.AddComponent<LayoutElement>();
        iconLayout.preferredWidth = 22f;
        iconLayout.preferredHeight = 28f;

        leftClickIcon = iconObj.AddComponent<Image>();
        leftClickIcon.preserveAspect = true;
        leftClickIcon.raycastTarget = false;
        leftClickSprite = CreateLeftClickIconSprite();
        leftClickIcon.sprite = leftClickSprite;

        suffixLabel = CreatePromptText("SuffixText", promptRoot, font, "A to select");

        lastPromptGamepadState = null;
        lastPromptBrand = GamepadBrand.None;
        lastPromptBindingsVersion = -1;
        RefreshPromptMode(GameInput.LastUsedGamepad, GameInput.LastGamepadBrand);
        promptRoot.gameObject.SetActive(false);
    }

    private static TMP_Text CreatePromptText(string name, RectTransform parent, TMP_FontAsset font, string text)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        TMP_Text label = obj.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 22f;
        label.fontStyle = FontStyles.Bold;
        label.color = PromptColor;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.text = text;
        return label;
    }

    private void RefreshPromptMode(bool usingGamepad, GamepadBrand brand)
    {
        if (lastPromptGamepadState.HasValue &&
            lastPromptGamepadState.Value == usingGamepad &&
            (!usingGamepad || lastPromptBrand == brand) &&
            lastPromptBindingsVersion == GameInput.BindingsVersion)
        {
            return;
        }

        lastPromptGamepadState = usingGamepad;
        lastPromptBrand = brand;
        lastPromptBindingsVersion = GameInput.BindingsVersion;

        if (usingGamepad)
        {
            string buttonLabel = GameInput.GetUISubmitLabel();
            if (prefixLabel != null) prefixLabel.text = "Press";
            if (leftClickIcon != null) leftClickIcon.gameObject.SetActive(false);
            if (suffixLabel != null) suffixLabel.text = $"{buttonLabel} to select";
        }
        else
        {
            string kbmSubmit = GameInput.GetUISubmitLabel();
            bool hasCustomKey = kbmSubmit != "Click" && kbmSubmit != "Enter";
            if (prefixLabel != null) prefixLabel.text = "Press";
            if (leftClickIcon != null) leftClickIcon.gameObject.SetActive(true);
            if (suffixLabel != null) suffixLabel.text = hasCustomKey ? $"/ {kbmSubmit} to select" : "to select";
        }
    }

    private Sprite CreateLeftClickIconSprite()
    {
        const int w = 32;
        const int h = 42;
        leftClickTexture = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color clear = new Color(0f, 0f, 0f, 0f);
        Color outline = PromptColor;
        Color bodyFill = new Color(0.12f, 0.12f, 0.14f, 0.78f);
        Color leftButtonFill = PromptColor;

        float cx = (w - 1) * 0.5f;
        float cy = (h - 1) * 0.5f;
        float rx = 12.5f;
        float ry = 18.0f;
        float buttonSplitY = cy + 3.0f;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                // Superellipse for a clean rounded mouse silhouette.
                float nx = Mathf.Abs(x - cx) / rx;
                float ny = Mathf.Abs(y - cy) / ry;
                float dist = Mathf.Pow(nx, 2.8f) + Mathf.Pow(ny, 2.8f);

                if (dist > 1.08f)
                {
                    leftClickTexture.SetPixel(x, y, clear);
                    continue;
                }

                bool isOuterBorder = dist >= 0.76f;
                bool isHorizDivider = Mathf.Abs(y - buttonSplitY) <= 1.1f;
                bool isCenterDivider = y > buttonSplitY && Mathf.Abs(x - cx) <= 1.1f;

                if (isOuterBorder || isHorizDivider || isCenterDivider)
                {
                    leftClickTexture.SetPixel(x, y, outline);
                }
                else if (y > buttonSplitY && x < cx)
                {
                    leftClickTexture.SetPixel(x, y, leftButtonFill);
                }
                else
                {
                    leftClickTexture.SetPixel(x, y, bodyFill);
                }
            }
        }

        leftClickTexture.Apply();
        return Sprite.Create(leftClickTexture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private void UpdatePromptOverlay()
    {
        if (promptRoot == null) return;

        if (Time.timeScale <= 0f || selectedIndex < 0 || selectedIndex >= entries.Count || mainCam == null)
        {
            promptRoot.gameObject.SetActive(false);
            return;
        }

        CardEntry focused = entries[selectedIndex];
        if (focused.collider == null)
        {
            promptRoot.gameObject.SetActive(false);
            return;
        }

        Bounds b = focused.collider.bounds;
        Vector3 min = b.min;
        Vector3 max = b.max;

        Vector2 screenMin = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 screenMax = new Vector2(float.MinValue, float.MinValue);
        bool anyInFront = false;

        for (int ix = 0; ix < 2; ix++)
        {
            for (int iy = 0; iy < 2; iy++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    Vector3 corner = new Vector3(
                        ix == 0 ? min.x : max.x,
                        iy == 0 ? min.y : max.y,
                        iz == 0 ? min.z : max.z);
                    Vector3 sp = mainCam.WorldToScreenPoint(corner);
                    if (sp.z > 0f) anyInFront = true;
                    screenMin = Vector2.Min(screenMin, new Vector2(sp.x, sp.y));
                    screenMax = Vector2.Max(screenMax, new Vector2(sp.x, sp.y));
                }
            }
        }

        if (!anyInFront)
        {
            promptRoot.gameObject.SetActive(false);
            return;
        }

        RefreshPromptMode(GameInput.LastUsedGamepad, GameInput.LastGamepadBrand);
        promptRoot.gameObject.SetActive(true);
        promptRoot.position = new Vector3((screenMin.x + screenMax.x) * 0.5f, screenMin.y - 10f, 0f);
    }

    private void DestroyOverlay()
    {
        if (overlayCanvasObj != null)
        {
            Destroy(overlayCanvasObj);
            overlayCanvasObj = null;
            promptRoot = null;
            prefixLabel = null;
            suffixLabel = null;
            leftClickIcon = null;
        }

        if (leftClickSprite != null)
        {
            Destroy(leftClickSprite);
            leftClickSprite = null;
        }

        if (leftClickTexture != null)
        {
            Destroy(leftClickTexture);
            leftClickTexture = null;
        }
    }
}
