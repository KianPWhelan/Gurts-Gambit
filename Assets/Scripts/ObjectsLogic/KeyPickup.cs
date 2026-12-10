using UnityEngine;

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class KeyPickup : MonoBehaviour
{
    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;

    public float height = 0.25f;   // how far up/down it moves
    public float speed = 2f;       // how fast it bobs
    public float spinSpeed = 90f; // degrees per second (set to 0 for no spin)

    [Header("Visibility Glow")]
    [SerializeField] private Color glowColor = new Color(1f, 0.8f, 0.25f, 1f);
    [SerializeField] private float glowEmissionIntensity = 1.15f;
    [SerializeField] private float glowPulseSpeed = 2.5f;
    [SerializeField] private bool enablePointLight = true;
    [SerializeField] private float glowLightIntensity = 1.6f;
    [SerializeField] private float glowLightRange = 5f;

    [Header("Through-Wall Outline")]
    [SerializeField] private Color outlineColor = new Color(0.22f, 0.68f, 1f, 0.92f);
    [Tooltip("Maximum distance (meters) at which the key outline can be seen through walls.")]
    [SerializeField] private float outlineMaxDistance = 24f;
    [Tooltip("Distance at which the through-wall outline begins smoothly fading out.")]
    [SerializeField] private float outlineFadeStartDistance = 18f;
    [SerializeField] private float outlineWorldExpand = 0.018f;
    [SerializeField] private Shader outlineShaderOverride;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

    private Vector3 startPos;
    private readonly List<Material> glowMaterials = new List<Material>();
    private readonly List<Renderer> outlineRenderers = new List<Renderer>();
    private Material outlineMaterialInstance;
    private Light glowLight;
    private Transform viewerTransform;

    void Start()
    {
        startPos = transform.localPosition;
        SetupGlow();
        SetupWallOutline();
        UpdateWallOutlineVisibility();
    }

    void Update()
    {
        float offset = Mathf.Sin(Time.time * speed) * height;
        transform.localPosition = startPos + Vector3.up * offset;
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);

        UpdateGlowPulse();
        UpdateWallOutlineVisibility();
    }

    private void SetupGlow()
    {
        glowMaterials.Clear();
        foreach (MeshRenderer rend in GetComponentsInChildren<MeshRenderer>(true))
        {
            if (rend == null || rend.gameObject.name == "KeyWallOutlineOverlay") continue;
            Material[] mats = rend.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material mat = mats[i];
                if (mat == null) continue;
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, glowColor * glowEmissionIntensity);
                glowMaterials.Add(mat);
            }
        }

        if (enablePointLight && GetComponentInChildren<Light>(true) == null)
        {
            GameObject lightObj = new GameObject("KeyGlowLight");
            lightObj.transform.SetParent(transform, false);
            lightObj.transform.localPosition = Vector3.zero;
            glowLight = lightObj.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = glowColor;
            glowLight.intensity = glowLightIntensity;
            glowLight.range = glowLightRange;
            glowLight.shadows = LightShadows.None;
        }
    }

    private void SetupWallOutline()
    {
        outlineRenderers.Clear();
        Shader shader = outlineShaderOverride != null ? outlineShaderOverride : Shader.Find("Custom/KeyWallOutline");
        if (shader == null) return;

        outlineMaterialInstance = new Material(shader);
        outlineMaterialInstance.SetColor(OutlineColorId, outlineColor);
        outlineMaterialInstance.SetFloat(OutlineWidthId, outlineWorldExpand);

        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null || mf.gameObject.name == "KeyWallOutlineOverlay") continue;

            GameObject overlay = new GameObject("KeyWallOutlineOverlay");
            overlay.layer = mf.gameObject.layer;
            overlay.transform.SetParent(mf.transform, false);
            overlay.transform.localPosition = Vector3.zero;
            overlay.transform.localRotation = Quaternion.identity;
            overlay.transform.localScale = Vector3.one;

            MeshFilter overlayFilter = overlay.AddComponent<MeshFilter>();
            overlayFilter.sharedMesh = mf.sharedMesh;

            MeshRenderer overlayRenderer = overlay.AddComponent<MeshRenderer>();
            overlayRenderer.sharedMaterial = outlineMaterialInstance;
            overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;
            overlayRenderer.lightProbeUsage = LightProbeUsage.Off;
            overlayRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            outlineRenderers.Add(overlayRenderer);
        }
    }

    private void UpdateGlowPulse()
    {
        float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * glowPulseSpeed);
        Color emitted = glowColor * (glowEmissionIntensity * pulse);
        for (int i = 0; i < glowMaterials.Count; i++)
        {
            if (glowMaterials[i] != null)
            {
                glowMaterials[i].SetColor(EmissionColorId, emitted);
            }
        }
        if (glowLight != null)
        {
            glowLight.intensity = glowLightIntensity * pulse;
        }
    }

    private void UpdateWallOutlineVisibility()
    {
        if (outlineRenderers.Count == 0 || outlineMaterialInstance == null) return;

        if (viewerTransform == null)
        {
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) viewerTransform = pm.transform;
            else if (Camera.main != null) viewerTransform = Camera.main.transform;
        }

        if (viewerTransform == null)
        {
            SetOutlineRenderersActive(false);
            return;
        }

        float playerDist = Vector3.Distance(transform.position, viewerTransform.position);
        if (playerDist > outlineMaxDistance)
        {
            SetOutlineRenderersActive(false);
            return;
        }

        if (!IsOccludedFromCamera())
        {
            SetOutlineRenderersActive(false);
            return;
        }

        SetOutlineRenderersActive(true);

        float fadeStart = Mathf.Clamp(outlineFadeStartDistance, 0f, outlineMaxDistance);
        float alphaFactor = outlineMaxDistance > fadeStart
            ? 1f - Mathf.SmoothStep(fadeStart, outlineMaxDistance, playerDist)
            : 1f;

        Color c = outlineColor;
        c.a *= alphaFactor;
        outlineMaterialInstance.SetColor(OutlineColorId, c);
    }

    private bool IsOccludedFromCamera()
    {
        Camera cam = Camera.main;
        Vector3 eyePos = cam != null ? cam.transform.position : (viewerTransform.position + Vector3.up * 1.4f);
        Vector3 keyPos = transform.position;
        Vector3 toKey = keyPos - eyePos;
        float distToKey = toKey.magnitude;
        if (distToKey <= 0.1f) return false;

        RaycastHit[] hits = Physics.RaycastAll(eyePos, toKey / distToKey, distToKey, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(transform)) continue;
            if (viewerTransform != null && col.transform.IsChildOf(viewerTransform)) continue;
            if (hits[i].distance < distToKey - 0.12f)
            {
                return true;
            }
        }

        return false;
    }

    private void SetOutlineRenderersActive(bool active)
    {
        for (int i = 0; i < outlineRenderers.Count; i++)
        {
            if (outlineRenderers[i] != null && outlineRenderers[i].enabled != active)
            {
                outlineRenderers[i].enabled = active;
            }
        }
    }

    private void OnDestroy()
    {
        if (outlineMaterialInstance != null)
        {
            Destroy(outlineMaterialInstance);
            outlineMaterialInstance = null;
        }
        for (int i = 0; i < glowMaterials.Count; i++)
        {
            if (glowMaterials[i] != null) Destroy(glowMaterials[i]);
        }
        glowMaterials.Clear();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.tag == "Player")
        {
            GameManager.instance.Score += 10;
            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
            Destroy(gameObject);
        }
    }
}
