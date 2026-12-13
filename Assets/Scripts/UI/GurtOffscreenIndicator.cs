using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays a directional HUD arrow at the edge of the screen whenever Gurt is outside the
/// camera's field of view, shifting color and intensity as Gurt gets closer.
/// Automatically disabled in Sandbox mode, during menus/loading, or while Gurt is in view.
/// </summary>
public class GurtOffscreenIndicator : MonoBehaviour
{
    private const float EdgeMargin = 64f;
    private const float MaxIntensityDistance = 55f;
    private const float MinIntensityDistance = 8f;

    private static readonly Color FarColor = new Color(1.00f, 0.85f, 0.30f, 0.65f);
    private static readonly Color MidColor = new Color(1.00f, 0.45f, 0.08f, 0.88f);
    private static readonly Color NearColor = new Color(1.00f, 0.08f, 0.08f, 1.00f);

    private GameObject canvasObj;
    private RectTransform canvasRt;
    private GameObject markerRoot;
    private RectTransform markerRt;
    private RectTransform arrowRt;
    private Image arrowImage;
    private Image glowImage;
    private RectTransform labelRt;
    private TextMeshProUGUI distanceLabel;

    private Texture2D arrowTexture;
    private Sprite arrowSprite;
    private Texture2D glowTexture;
    private Sprite glowSprite;

    private TMP_FontAsset referenceFont;
    private GameManager gm;
    private InputsUI inputsUI;
    private PlayerMovement player;
    private Camera cachedCam;
    private GoblinAI[] cachedGurts;
    private float nextGurtScanTime;

    public void Initialize(TMP_FontAsset font)
    {
        referenceFont = font;
        EnsureBuilt();
        SetMarkerVisible(false);
    }

    private void Start()
    {
        gm = GameManager.instance;
        inputsUI = FindAnyObjectByType<InputsUI>();
        EnsureBuilt();
        SetMarkerVisible(false);
    }

    private void LateUpdate()
    {
        UpdateIndicator();
    }

    private void OnDestroy()
    {
        if (canvasObj != null)
        {
            Destroy(canvasObj);
            canvasObj = null;
        }
        if (arrowSprite != null) Destroy(arrowSprite);
        if (arrowTexture != null) Destroy(arrowTexture);
        if (glowSprite != null) Destroy(glowSprite);
        if (glowTexture != null) Destroy(glowTexture);
    }

    private void EnsureBuilt()
    {
        if (canvasObj != null) return;

        canvasObj = new GameObject("GurtOffscreenIndicatorCanvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 115;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasRt = canvasObj.GetComponent<RectTransform>();

        arrowSprite = CreateArrowSprite(64);
        glowSprite = CreateGlowSprite(64);

        markerRoot = new GameObject("GurtMarker", typeof(RectTransform));
        markerRoot.transform.SetParent(canvasObj.transform, false);
        markerRt = markerRoot.GetComponent<RectTransform>();
        markerRt.anchorMin = new Vector2(0.5f, 0.5f);
        markerRt.anchorMax = new Vector2(0.5f, 0.5f);
        markerRt.pivot = new Vector2(0.5f, 0.5f);
        markerRt.sizeDelta = new Vector2(72f, 72f);

        GameObject glowObj = new GameObject("Glow", typeof(RectTransform), typeof(Image));
        glowObj.transform.SetParent(markerRoot.transform, false);
        RectTransform glowRt = glowObj.GetComponent<RectTransform>();
        glowRt.anchorMin = new Vector2(0.5f, 0.5f);
        glowRt.anchorMax = new Vector2(0.5f, 0.5f);
        glowRt.sizeDelta = new Vector2(88f, 88f);
        glowImage = glowObj.GetComponent<Image>();
        glowImage.sprite = glowSprite;
        glowImage.raycastTarget = false;

        GameObject arrowObj = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
        arrowObj.transform.SetParent(markerRoot.transform, false);
        arrowRt = arrowObj.GetComponent<RectTransform>();
        arrowRt.anchorMin = new Vector2(0.5f, 0.5f);
        arrowRt.anchorMax = new Vector2(0.5f, 0.5f);
        arrowRt.sizeDelta = new Vector2(48f, 48f);
        arrowImage = arrowObj.GetComponent<Image>();
        arrowImage.sprite = arrowSprite;
        arrowImage.raycastTarget = false;

        GameObject labelObj = new GameObject("DistanceLabel", typeof(RectTransform));
        labelObj.transform.SetParent(markerRoot.transform, false);
        labelRt = labelObj.GetComponent<RectTransform>();
        labelRt.anchorMin = new Vector2(0.5f, 0.5f);
        labelRt.anchorMax = new Vector2(0.5f, 0.5f);
        labelRt.sizeDelta = new Vector2(110f, 38f);

        distanceLabel = labelObj.AddComponent<TextMeshProUGUI>();
        if (referenceFont != null) distanceLabel.font = referenceFont;
        distanceLabel.text = "GURT";
        distanceLabel.fontSize = 16f;
        distanceLabel.fontStyle = FontStyles.Bold;
        distanceLabel.color = Color.white;
        distanceLabel.alignment = TextAlignmentOptions.Center;
        distanceLabel.textWrappingMode = TextWrappingModes.NoWrap;
        distanceLabel.raycastTarget = false;

        Shadow shadow = labelObj.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private void UpdateIndicator()
    {
        if (markerRoot == null || canvasRt == null) return;
        if (gm == null) gm = GameManager.instance;
        if (inputsUI == null) inputsUI = FindAnyObjectByType<InputsUI>();
        if (player == null) player = FindAnyObjectByType<PlayerMovement>();

        bool suppressed = (gm != null && gm.sandboxMode) ||
                          Time.timeScale <= 0f ||
                          LoadingScreenManager.IsLoadingActive ||
                          (gm != null && gm.IsEndlessIntroCardSelectActive) ||
                          (player != null && !player.movementEnabled) ||
                          (inputsUI != null && (inputsUI.IsPausedOrSettingsOpen ||
                                                (inputsUI.winScreen != null && inputsUI.winScreen.enabled) ||
                                                (inputsUI.loseScreen != null && inputsUI.loseScreen.enabled)));
        if (suppressed)
        {
            SetMarkerVisible(false);
            return;
        }

        if (cachedCam == null || !cachedCam.isActiveAndEnabled) cachedCam = Camera.main;
        if (cachedCam == null)
        {
            SetMarkerVisible(false);
            return;
        }

        Vector3 referencePos = player != null ? player.transform.position : cachedCam.transform.position;
        GoblinAI targetGurt = FindClosestGurt(referencePos);
        if (targetGurt == null)
        {
            SetMarkerVisible(false);
            return;
        }

        Vector3 targetWorldPos = targetGurt.transform.position + Vector3.up * 1.4f;
        Vector3 vp = cachedCam.WorldToViewportPoint(targetWorldPos);

        bool inFront = vp.z > 0f;
        bool insideFov = inFront && vp.x >= 0.03f && vp.x <= 0.97f && vp.y >= 0.03f && vp.y <= 0.97f;
        if (insideFov)
        {
            SetMarkerVisible(false);
            return;
        }

        SetMarkerVisible(true);

        Vector2 dir;
        if (inFront)
        {
            dir = new Vector2(vp.x - 0.5f, vp.y - 0.5f);
        }
        else
        {
            Vector3 camLocal = cachedCam.transform.InverseTransformPoint(targetWorldPos);
            dir = new Vector2(camLocal.x, camLocal.y);
            if (dir.sqrMagnitude < 0.001f)
            {
                dir = Vector2.down;
            }
        }
        dir.Normalize();

        Vector2 canvasSize = canvasRt.rect.size;
        float halfW = Mathf.Max(80f, canvasSize.x * 0.5f - EdgeMargin);
        float halfH = Mathf.Max(80f, canvasSize.y * 0.5f - EdgeMargin);
        float tx = Mathf.Abs(dir.x) > 0.0001f ? halfW / Mathf.Abs(dir.x) : float.MaxValue;
        float ty = Mathf.Abs(dir.y) > 0.0001f ? halfH / Mathf.Abs(dir.y) : float.MaxValue;
        float t = Mathf.Min(tx, ty);
        markerRt.anchoredPosition = dir * t;

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
        arrowRt.localRotation = Quaternion.Euler(0f, 0f, angle);
        labelRt.anchoredPosition = -dir * 40f;

        float dist = Vector3.Distance(referencePos, targetGurt.transform.position);
        float closeness = Mathf.Clamp01(1f - (dist - MinIntensityDistance) / Mathf.Max(1f, MaxIntensityDistance - MinIntensityDistance));

        Color indicatorColor = closeness < 0.5f
            ? Color.Lerp(FarColor, MidColor, closeness * 2f)
            : Color.Lerp(MidColor, NearColor, (closeness - 0.5f) * 2f);

        float pulse = closeness > 0.5f
            ? 1f + 0.10f * Mathf.Sin(Time.unscaledTime * Mathf.Lerp(8f, 18f, closeness))
            : 1f;
        float scale = Mathf.Lerp(0.85f, 1.30f, closeness) * pulse;
        markerRt.localScale = new Vector3(scale, scale, 1f);

        if (arrowImage != null) arrowImage.color = indicatorColor;
        if (glowImage != null)
        {
            Color glowCol = indicatorColor;
            glowCol.a = Mathf.Lerp(0.20f, 0.65f, closeness);
            glowImage.color = glowCol;
        }
        if (distanceLabel != null)
        {
            distanceLabel.text = $"GURT\n{Mathf.RoundToInt(dist)}m";
            distanceLabel.color = Color.Lerp(Color.white, indicatorColor, closeness * 0.55f);
        }
    }

    private GoblinAI FindClosestGurt(Vector3 referencePos)
    {
        if (Time.unscaledTime >= nextGurtScanTime || cachedGurts == null)
        {
            nextGurtScanTime = Time.unscaledTime + 0.5f;
            cachedGurts = FindObjectsByType<GoblinAI>();
        }

        GoblinAI best = null;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < cachedGurts.Length; i++)
        {
            GoblinAI g = cachedGurts[i];
            if (g == null || !g.isActiveAndEnabled) continue;
            float sqr = (g.transform.position - referencePos).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = g;
            }
        }
        return best;
    }

    private void SetMarkerVisible(bool visible)
    {
        if (markerRoot != null && markerRoot.activeSelf != visible)
        {
            markerRoot.SetActive(visible);
        }
    }

    private Sprite CreateArrowSprite(int size)
    {
        arrowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            float ny = y / (float)(size - 1); // 0 bottom, 1 top
            for (int x = 0; x < size; x++)
            {
                float nx = (x / (float)(size - 1)) * 2f - 1f; // -1..1
                float halfWidth = Mathf.Lerp(0.75f, 0f, Mathf.Clamp01((ny - 0.12f) / 0.78f));
                bool insideOuter = ny >= 0.12f && ny <= 0.90f && Mathf.Abs(nx) <= halfWidth;
                // Notch out bottom center for a crisp chevron silhouette
                bool insideNotch = ny < (0.34f - Mathf.Abs(nx) * 0.35f);
                float alpha = (insideOuter && !insideNotch) ? 1f : 0f;
                arrowTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        arrowTexture.Apply();
        return Sprite.Create(arrowTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private Sprite CreateGlowSprite(int size)
    {
        glowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxDist = size * 0.48f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxDist;
                float alpha = Mathf.Pow(Mathf.Clamp01(1f - d), 2f);
                glowTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        glowTexture.Apply();
        return Sprite.Create(glowTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
