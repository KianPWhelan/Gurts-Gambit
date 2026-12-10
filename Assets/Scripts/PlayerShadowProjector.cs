using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Standalone Super Mario Odyssey-style grounded drop shadow (plumb-line blob shadow).
/// Projects strictly straight down (Vector3.down) from the player's center of mass onto
/// walkable surfaces using URP DecalProjector (preferred) or an Unlit Quad fallback.
/// Completely decoupled from all camera scripts.
/// </summary>
[DisallowMultipleComponent]
public class PlayerShadowProjector : MonoBehaviour
{
    public enum ProjectionRenderMode
    {
        AutoPreferURPDecal,
        ForceURPDecal,
        ForceUnlitQuad
    }

    [Header("Target & Layer Filtering")]
    [Tooltip("Defaults to this Transform if left unset.")]
    [SerializeField] private Transform playerTransform;

    [Tooltip("Layers considered solid/walkable for drop shadow projection (excludes triggers, Ignore Raycast, UI, OccludableProp).")]
    [SerializeField] private LayerMask groundLayerMask;

    [Tooltip("Disables standard directional shadow casting on Yo's meshes so only this plumb-line drop shadow renders.")]
    [SerializeField] private bool disablePlayerShadowCasting = true;

    [Header("Projection & Spatial Metrics (1.8m - 2.0m Humanoid)")]
    [Min(1f)]
    [SerializeField] private float maxProjectionDistance = 30.0f;

    [Tooltip("Diameter (m) of the drop shadow when standing directly on a surface (distance = 0m).")]
    [Range(0.5f, 2.0f)]
    [SerializeField] private float baseGroundedDiameter = 1.25f;

    [Tooltip("Diameter (m) of the drop shadow at Max Projection Distance.")]
    [Range(0.2f, 1.5f)]
    [SerializeField] private float minAirborneDiameter = 0.65f;

    [Tooltip("Shadow opacity when grounded.")]
    [Range(0f, 1f)]
    [SerializeField] private float baseOpacity = 0.98f;

    [Tooltip("Minimum shadow opacity at Max Projection Distance before fading to 0 over abyss/void.")]
    [Range(0f, 1f)]
    [SerializeField] private float minOpacityAtMaxDistance = 0.45f;

    [Tooltip("Offset above hit surface along hit.normal when rendering the independent drop-shadow entity.")]
    [SerializeField] private float surfaceNormalOffset = 0.04f;

    [Tooltip("Projection volume depth (Z size) used by the URP DecalProjector so it wraps over steps and ledges.")]
    [Min(0.2f)]
    [SerializeField] private float decalProjectionDepth = 1.6f;

    [Header("Module A: Straight-Down Surface Detection")]
    [Tooltip("Height above playerTransform.position where downward casts begin.")]
    [SerializeField] private float castOriginHeightOffset = 0.5f;

    [Tooltip("Small SphereCast radius used alongside center Raycast so shadows do not flicker on narrow ledge edges.")]
    [Range(0.02f, 0.4f)]
    [SerializeField] private float ledgeSphereCastRadius = 0.15f;

    [Tooltip("Speed at which opacity fades to 0 when no surface exists beneath the player (void/abyss).")]
    [Min(1f)]
    [SerializeField] private float voidFadeOutSpeed = 12f;

    [Header("Module B: Altitude Curves & Slope Filtering")]
    [Tooltip("Normalized height ratio t [0 = grounded, 1 = maxProjectionDistance] -> scale lerp weight [1 = base, 0 = min].")]
    [SerializeField] private AnimationCurve scaleOverHeightCurve = new AnimationCurve(
        new Keyframe(0f, 1f),
        new Keyframe(0.5f, 0.48f),
        new Keyframe(1f, 0f)
    );

    [Tooltip("Normalized height ratio t [0 = grounded, 1 = maxProjectionDistance] -> opacity lerp weight [1 = baseOpacity, 0 = minOpacity].")]
    [SerializeField] private AnimationCurve alphaOverHeightCurve = new AnimationCurve(
        new Keyframe(0f, 1f),
        new Keyframe(0.55f, 0.78f),
        new Keyframe(1f, 0f)
    );

    [Tooltip("Surfaces steeper than this angle (deg) from world up hide the drop shadow to prevent vertical wall smearing.")]
    [Range(15f, 89f)]
    [SerializeField] private float maxSlopeAngle = 65f;

    [Header("Module C: Rendering Implementation")]
    [SerializeField] private ProjectionRenderMode renderMode = ProjectionRenderMode.ForceUnlitQuad;

    [Tooltip("Optional URP Decal material (Shader Graphs/Decal). Auto-generated at runtime if left null.")]
    [SerializeField] private Material decalMaterial;

    [Tooltip("Optional Unlit Quad fallback material (Custom/DropShadow). Auto-generated at runtime if left null.")]
    [SerializeField] private Material fallbackQuadMaterial;

    [SerializeField] private Color shadowColor = new Color(0f, 0f, 0f, 1f);

    // Runtime visual objects
    private GameObject decalHost;
    private DecalProjector decalProjector;
    private Material runtimeDecalMaterial;

    private GameObject quadHost;
    private MeshRenderer quadRenderer;
    private MeshFilter quadMeshFilter;
    private Mesh generatedDiscMesh;
    private Material runtimeQuadMaterial;

    private Texture2D generatedShadowTexture;

    // Cast & fade state
    private Transform cachedPlayerRoot;
    private Collider cachedPlayerCollider;
    private readonly RaycastHit[] castBuffer = new RaycastHit[24];
    private float currentAlphaFactor;
    private float lastKnownDiameter;
    private Vector3 lastHitPoint;
    private Vector3 lastHitNormal = Vector3.up;
    private bool hasValidLastHit;
    private bool useDecalThisSession;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int DecalBaseMapId = Shader.PropertyToID("Base_Map");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

    private void Awake()
    {
        if (playerTransform == null) playerTransform = transform;
        cachedPlayerRoot = playerTransform != null ? playerTransform.root : transform.root;
        cachedPlayerCollider = playerTransform != null ? playerTransform.GetComponentInChildren<Collider>() : GetComponentInChildren<Collider>();

        InitializeDefaultGroundMaskIfUnset();
        ApplyPlayerShadowCastingSetting();
        ResolveActiveRenderMode();
        EnsureShadowVisuals();

        lastKnownDiameter = baseGroundedDiameter;
    }

    private void Reset()
    {
        playerTransform = transform;
        InitializeDefaultGroundMaskIfUnset();
    }

    private void OnEnable()
    {
        ApplyPlayerShadowCastingSetting();
        EnsureShadowVisuals();
    }

    private void OnDisable()
    {
        HideVisuals();
    }

    private void OnDestroy()
    {
        if (decalHost != null) Destroy(decalHost);
        if (quadHost != null) Destroy(quadHost);
        if (generatedDiscMesh != null) Destroy(generatedDiscMesh);
        if (runtimeDecalMaterial != null) Destroy(runtimeDecalMaterial);
        if (runtimeQuadMaterial != null) Destroy(runtimeQuadMaterial);
        if (generatedShadowTexture != null) Destroy(generatedShadowTexture);
    }

    private void LateUpdate()
    {
        if (playerTransform == null)
        {
            HideVisuals();
            return;
        }

        if (disablePlayerShadowCasting)
        {
            // Keep disabled even if cosmetics/child meshes activate mid-run.
            ApplyPlayerShadowCastingSetting();
        }

        bool foundSurface = TryDetectGroundDirectlyBelow(out RaycastHit hit);

        if (foundSurface)
        {
            float slopeAngle = Vector3.Angle(hit.normal, Vector3.up);
            if (slopeAngle <= maxSlopeAngle)
            {
                float centerToFeet = cachedPlayerCollider != null
                    ? Mathf.Max(0f, playerTransform.position.y - cachedPlayerCollider.bounds.min.y)
                    : 0f;
                float verticalDistance = Mathf.Max(0f, hit.distance - (castOriginHeightOffset + centerToFeet));
                float t = Mathf.Clamp01(verticalDistance / Mathf.Max(0.01f, maxProjectionDistance));

                float scaleWeight = scaleOverHeightCurve != null ? Mathf.Clamp01(scaleOverHeightCurve.Evaluate(t)) : (1f - t);
                float alphaWeight = alphaOverHeightCurve != null ? Mathf.Clamp01(alphaOverHeightCurve.Evaluate(t)) : (1f - t);

                float diameter = Mathf.Lerp(minAirborneDiameter, baseGroundedDiameter, scaleWeight);
                float targetAlpha = Mathf.Lerp(minOpacityAtMaxDistance, baseOpacity, alphaWeight);

                // Smooth fade out toward 0 at the bottom of the 30m limit
                if (t > 0.90f)
                {
                    targetAlpha *= Mathf.InverseLerp(1f, 0.90f, t);
                }

                // Soft feather near the maxSlopeAngle cutoff
                float softSlopeStart = Mathf.Max(0f, maxSlopeAngle - 8f);
                if (slopeAngle > softSlopeStart)
                {
                    targetAlpha *= Mathf.InverseLerp(maxSlopeAngle, softSlopeStart, slopeAngle);
                }

                lastHitPoint = hit.point;
                lastHitNormal = hit.normal;
                lastKnownDiameter = diameter;
                currentAlphaFactor = targetAlpha;
                hasValidLastHit = true;

                ApplyShadowTransformAndOpacity(hit.point, hit.normal, diameter, currentAlphaFactor);
                return;
            }
        }

        // Void / Abyss / Sheer-Slope Behavior: fade smoothly to 0 then disable visual
        if (hasValidLastHit && currentAlphaFactor > 0.005f)
        {
            currentAlphaFactor = Mathf.MoveTowards(currentAlphaFactor, 0f, voidFadeOutSpeed * Time.deltaTime);
            if (currentAlphaFactor > 0.005f)
            {
                ApplyShadowTransformAndOpacity(lastHitPoint, lastHitNormal, lastKnownDiameter, currentAlphaFactor);
                return;
            }
        }

        currentAlphaFactor = 0f;
        hasValidLastHit = false;
        HideVisuals();
    }

    private bool TryDetectGroundDirectlyBelow(out RaycastHit bestHit)
    {
        Vector3 origin = playerTransform.position + Vector3.up * castOriginHeightOffset;
        float totalCastDist = maxProjectionDistance + castOriginHeightOffset;

        // 1. Primary strict downward raycast directly below center of mass (exact spatial plumb-line)
        int rayCount = Physics.RaycastNonAlloc(
            origin,
            Vector3.down,
            castBuffer,
            totalCastDist,
            groundLayerMask,
            QueryTriggerInteraction.Ignore);

        if (SelectValidGroundHit(rayCount, out bestHit))
        {
            return true;
        }

        // 2. Fallback small SphereCast (radius = 0.15m) so narrow ledges don't flicker prematurely
        int sphereCount = Physics.SphereCastNonAlloc(
            origin,
            ledgeSphereCastRadius,
            Vector3.down,
            castBuffer,
            totalCastDist,
            groundLayerMask,
            QueryTriggerInteraction.Ignore);

        if (SelectValidGroundHit(sphereCount, out bestHit))
        {
            return true;
        }

        bestHit = default;
        return false;
    }

    private bool SelectValidGroundHit(int hitCount, out RaycastHit bestHit)
    {
        bestHit = default;
        float closestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = castBuffer[i];
            if (h.collider == null) continue;
            if (IsIgnoredShadowReceiver(h.collider)) continue;

            // Ignore upward-facing backface / ceiling artifacts
            if (h.normal.y <= 0.05f) continue;

            if (h.distance < closestDist)
            {
                closestDist = h.distance;
                bestHit = h;
                found = true;
            }
        }

        return found;
    }

    private bool IsIgnoredShadowReceiver(Collider col)
    {
        Transform t = col.transform;
        if (cachedPlayerRoot != null && (t == transform || t.IsChildOf(transform) || t == playerTransform || t.IsChildOf(playerTransform)))
        {
            return true;
        }

        // Exclude enemies, spit projectiles, cards, and collectible pickups cleanly
        if (col.GetComponentInParent<GoblinAI>() != null ||
            col.GetComponentInParent<MiniGurtAI>() != null ||
            col.GetComponentInParent<SpitProjectile>() != null ||
            col.GetComponentInParent<KeyPickup>() != null ||
            col.GetComponentInParent<CardUpgrade>() != null)
        {
            return true;
        }

        return false;
    }

    private void ApplyShadowTransformAndOpacity(Vector3 point, Vector3 normal, float diameter, float alpha)
    {
        EnsureShadowVisuals();

        // Surface alignment using Quaternion.FromToRotation(Vector3.up, hit.normal).
        // Multiplying by Euler(90, 0, 0) aligns DecalProjector +Z downward into -normal AND Quad -Z face upward along +normal.
        Quaternion surfaceAlignment = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(90f, 0f, 0f);

        if (useDecalThisSession && decalProjector != null && decalHost != null)
        {
            if (quadHost != null && quadHost.activeSelf) quadHost.SetActive(false);

            if (!decalHost.activeSelf) decalHost.SetActive(true);
            decalHost.transform.SetPositionAndRotation(point + normal * (decalProjectionDepth * 0.25f), surfaceAlignment);
            decalProjector.size = new Vector3(diameter, diameter, decalProjectionDepth);
            decalProjector.fadeFactor = Mathf.Clamp01(alpha);
        }
        else if (quadHost != null && quadRenderer != null)
        {
            if (decalHost != null && decalHost.activeSelf) decalHost.SetActive(false);

            if (!quadHost.activeSelf) quadHost.SetActive(true);
            quadHost.transform.SetPositionAndRotation(point + normal * surfaceNormalOffset, surfaceAlignment);
            quadHost.transform.localScale = new Vector3(diameter, diameter, 1f);

            Color c = shadowColor;
            c.a = Mathf.Clamp01(alpha);
            if (runtimeQuadMaterial != null)
            {
                if (runtimeQuadMaterial.HasProperty(ColorId)) runtimeQuadMaterial.SetColor(ColorId, c);
                if (runtimeQuadMaterial.HasProperty(BaseColorId)) runtimeQuadMaterial.SetColor(BaseColorId, c);
            }
        }
    }

    private void HideVisuals()
    {
        if (decalHost != null && decalHost.activeSelf) decalHost.SetActive(false);
        if (quadHost != null && quadHost.activeSelf) quadHost.SetActive(false);
    }

    private void ResolveActiveRenderMode()
    {
        if (renderMode == ProjectionRenderMode.ForceUnlitQuad)
        {
            useDecalThisSession = false;
            return;
        }

        bool isUrp = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset;
        bool decalFeatureSupported = CheckURPDecalRendererSupported();
        bool hasDecalShaderOrMat = decalMaterial != null || Shader.Find("Shader Graphs/Decal") != null;

        if (renderMode == ProjectionRenderMode.ForceURPDecal)
        {
            useDecalThisSession = isUrp && hasDecalShaderOrMat;
        }
        else
        {
            useDecalThisSession = isUrp && decalFeatureSupported && hasDecalShaderOrMat;
        }
    }

    private static bool CheckURPDecalRendererSupported()
    {
        PropertyInfo prop = typeof(DecalProjector).GetProperty("isSupported", BindingFlags.Static | BindingFlags.NonPublic);
        if (prop != null && prop.GetValue(null) is bool supported)
        {
            return supported;
        }
        return false;
    }

    private void EnsureShadowVisuals()
    {
        if (generatedShadowTexture == null)
        {
            generatedShadowTexture = CreateCrispRadialShadowTexture(256);
        }

        if (useDecalThisSession)
        {
            EnsureDecalObject();
        }
        else
        {
            EnsureQuadObject();
        }
    }

    private void EnsureDecalObject()
    {
        if (decalHost != null && decalProjector != null) return;

        decalHost = new GameObject("OdysseyDropShadowDecal");
        decalHost.layer = 2; // Ignore Raycast

        decalProjector = decalHost.AddComponent<DecalProjector>();
        decalProjector.scaleMode = DecalScaleMode.ScaleInvariant;
        decalProjector.drawDistance = 120f;
        decalProjector.fadeScale = 0.95f;
        decalProjector.size = new Vector3(baseGroundedDiameter, baseGroundedDiameter, decalProjectionDepth);

        if (decalMaterial != null)
        {
            runtimeDecalMaterial = new Material(decalMaterial);
        }
        else
        {
            Shader decalShader = Shader.Find("Shader Graphs/Decal");
            runtimeDecalMaterial = new Material(decalShader);
        }

        runtimeDecalMaterial.name = "OdysseyDropShadowDecalRuntimeMat";
        if (runtimeDecalMaterial.HasProperty(DecalBaseMapId)) runtimeDecalMaterial.SetTexture(DecalBaseMapId, generatedShadowTexture);
        if (runtimeDecalMaterial.HasProperty(BaseMapId)) runtimeDecalMaterial.SetTexture(BaseMapId, generatedShadowTexture);
        if (runtimeDecalMaterial.HasProperty(BaseColorId)) runtimeDecalMaterial.SetColor(BaseColorId, shadowColor);

        decalProjector.material = runtimeDecalMaterial;
        decalHost.SetActive(false);
    }

    private void EnsureQuadObject()
    {
        if (quadHost != null && quadRenderer != null) return;

        quadHost = new GameObject("OdysseyDropShadowEntity", typeof(MeshFilter), typeof(MeshRenderer));
        quadHost.layer = 2; // Ignore Raycast

        quadMeshFilter = quadHost.GetComponent<MeshFilter>();
        generatedDiscMesh = BuildCrispDiscMesh(segments: 40, solidCoreRadiusNormalized: 0.78f);
        quadMeshFilter.sharedMesh = generatedDiscMesh;

        quadRenderer = quadHost.GetComponent<MeshRenderer>();
        quadRenderer.shadowCastingMode = ShadowCastingMode.Off;
        quadRenderer.receiveShadows = false;
        quadRenderer.lightProbeUsage = LightProbeUsage.Off;

        // Always build a clean runtime Custom/DropShadow material unless fallbackQuadMaterial uses Custom/DropShadow
        Shader sh = Shader.Find("Custom/DropShadow");
        if (fallbackQuadMaterial != null && fallbackQuadMaterial.shader != null && fallbackQuadMaterial.shader.name == "Custom/DropShadow")
        {
            runtimeQuadMaterial = new Material(fallbackQuadMaterial);
        }
        else
        {
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            runtimeQuadMaterial = new Material(sh);

            if (sh != null && sh.name.Contains("Universal Render Pipeline"))
            {
                runtimeQuadMaterial.SetFloat("_Surface", 1f);
                runtimeQuadMaterial.SetFloat("_Blend", 0f);
                runtimeQuadMaterial.SetFloat("_ZWrite", 0f);
                runtimeQuadMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                runtimeQuadMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                runtimeQuadMaterial.SetOverrideTag("RenderType", "Transparent");
                runtimeQuadMaterial.renderQueue = (int)RenderQueue.Transparent + 5;
                runtimeQuadMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
        }

        runtimeQuadMaterial.name = "OdysseyDropShadowEntityRuntimeMat";
        // Use Texture2D.whiteTexture on the procedural vertex-alpha disc mesh so mip/compression artifacts never wash out opacity.
        runtimeQuadMaterial.mainTexture = Texture2D.whiteTexture;
        if (runtimeQuadMaterial.HasProperty(BaseMapId)) runtimeQuadMaterial.SetTexture(BaseMapId, Texture2D.whiteTexture);
        if (runtimeQuadMaterial.HasProperty(MainTexId)) runtimeQuadMaterial.SetTexture(MainTexId, Texture2D.whiteTexture);
        if (runtimeQuadMaterial.HasProperty(ColorId)) runtimeQuadMaterial.SetColor(ColorId, shadowColor);
        if (runtimeQuadMaterial.HasProperty(BaseColorId)) runtimeQuadMaterial.SetColor(BaseColorId, shadowColor);

        quadRenderer.sharedMaterial = runtimeQuadMaterial;
        quadHost.SetActive(false);
    }

    private static Mesh BuildCrispDiscMesh(int segments, float solidCoreRadiusNormalized)
    {
        // Quad space lies in XY with front normal along -Z so existing surfaceAlignment matches both Quad & DecalProjector.
        int ringVerts = segments + 1;
        Vector3[] verts = new Vector3[1 + ringVerts * 2];
        Color[] colors = new Color[verts.Length];
        Vector2[] uvs = new Vector2[verts.Length];
        int[] tris = new int[segments * 3 + segments * 6];

        float outerRadius = 0.5f;
        float coreRadius = outerRadius * Mathf.Clamp01(solidCoreRadiusNormalized);

        verts[0] = Vector3.zero;
        colors[0] = new Color(1f, 1f, 1f, 1f);
        uvs[0] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i <= segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            int innerIdx = 1 + i;
            verts[innerIdx] = new Vector3(cos * coreRadius, sin * coreRadius, 0f);
            colors[innerIdx] = new Color(1f, 1f, 1f, 1f);
            uvs[innerIdx] = new Vector2(0.5f + cos * coreRadius, 0.5f + sin * coreRadius);

            int outerIdx = 1 + ringVerts + i;
            verts[outerIdx] = new Vector3(cos * outerRadius, sin * outerRadius, 0f);
            colors[outerIdx] = new Color(1f, 1f, 1f, 0f);
            uvs[outerIdx] = new Vector2(0.5f + cos * outerRadius, 0.5f + sin * outerRadius);
        }

        int t = 0;
        for (int i = 0; i < segments; i++)
        {
            // Inner fan (facing -Z)
            tris[t++] = 0;
            tris[t++] = 1 + i + 1;
            tris[t++] = 1 + i;

            // Feathered outer ring (facing -Z)
            int i0 = 1 + i;
            int i1 = 1 + i + 1;
            int o0 = 1 + ringVerts + i;
            int o1 = 1 + ringVerts + i + 1;

            tris[t++] = i0;
            tris[t++] = i1;
            tris[t++] = o1;

            tris[t++] = i0;
            tris[t++] = o1;
            tris[t++] = o0;
        }

        Mesh mesh = new Mesh { name = "OdysseyDropShadowDisc" };
        mesh.vertices = verts;
        mesh.colors = colors;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void ApplyPlayerShadowCastingSetting()
    {
        if (!disablePlayerShadowCasting) return;

        Transform rootTarget = playerTransform != null ? playerTransform : transform;
        Renderer[] renderers = rootTarget.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r == quadRenderer) continue;
            if (r.shadowCastingMode != ShadowCastingMode.Off)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }
    }

    private void InitializeDefaultGroundMaskIfUnset()
    {
        if (groundLayerMask.value != 0) return;

        int ignoreMask = (1 << 2) | (1 << 5); // Ignore Raycast & UI
        int occludable = LayerMask.NameToLayer("OccludableProp");
        if (occludable >= 0) ignoreMask |= (1 << occludable);
        groundLayerMask = ~ignoreMask;
    }

    /// <summary>
    /// Generates a crisp, dark high-contrast circular drop-shadow texture with a solid core and slightly feathered edge.
    /// </summary>
    public static Texture2D CreateCrispRadialShadowTexture(int size = 256)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        float invHalf = 2f / (size - 1);
        for (int y = 0; y < size; y++)
        {
            float ny = y * invHalf - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * invHalf - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);

                // Crisp high-contrast jet-black inner plateau (0..0.76) with clean anti-aliased rim (0.76..0.98)
                float edge = 1f - Mathf.SmoothStep(0.76f, 0.98f, r);
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, edge));
            }
        }
        tex.Apply(true, false);
        return tex;
    }
}
