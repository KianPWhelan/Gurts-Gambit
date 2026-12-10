using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// URP ScriptableRendererFeature that renders a stencil self-masked, depth-tested (ZTest Greater)
/// silhouette of the player through thin/dynamic OccludableProp obstacles when activated by OdysseyCameraRig.
/// </summary>
public class PlayerSilhouetteRenderFeature : ScriptableRendererFeature
{
    [Header("Silhouette Appearance")]
    public RenderPassEvent renderPassEvent = RenderPassEvent.AfterRenderingTransparents;

    [Tooltip("Assign Custom/PlayerSilhouette shader so it is always included in builds.")]
    public Shader silhouetteShader;

    public Color defaultSilhouetteColor = new Color(0.16f, 0.68f, 1.0f, 0.55f);
    public Color defaultRimColor = new Color(0.78f, 0.95f, 1.0f, 0.92f);
    [Range(0.5f, 6.0f)] public float rimPower = 1.85f;
    public int stencilRef = 47;

    // Runtime coordination state driven by OdysseyCameraRig.
    private static readonly List<Renderer> RegisteredRenderers = new List<Renderer>(16);
    public static bool IsSilhouetteActive { get; private set; }
    private static bool hasRuntimeColorOverride;
    private static Color runtimeColorOverride;

    private Material silhouetteMaterial;
    private PlayerSilhouettePass renderPass;

    private static readonly int SilhouetteColorId = Shader.PropertyToID("_SilhouetteColor");
    private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
    private static readonly int StencilRefId = Shader.PropertyToID("_StencilRef");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        RegisteredRenderers.Clear();
        IsSilhouetteActive = false;
        hasRuntimeColorOverride = false;
    }

    public static void RegisterPlayerRenderers(Renderer[] renderers)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r != null && !RegisteredRenderers.Contains(r))
            {
                RegisteredRenderers.Add(r);
            }
        }
    }

    public static void ClearPlayerRenderers()
    {
        RegisteredRenderers.Clear();
    }

    public static void SetSilhouetteActive(bool active, Color? colorOverride = null)
    {
        IsSilhouetteActive = active;
        if (colorOverride.HasValue)
        {
            hasRuntimeColorOverride = true;
            runtimeColorOverride = colorOverride.Value;
        }
        else if (!active)
        {
            hasRuntimeColorOverride = false;
        }
    }

    public override void Create()
    {
        EnsureMaterial();
        renderPass = new PlayerSilhouettePass
        {
            renderPassEvent = renderPassEvent
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (silhouetteMaterial != null)
        {
            CoreUtils.Destroy(silhouetteMaterial);
            silhouetteMaterial = null;
        }
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (!IsSilhouetteActive || RegisteredRenderers.Count == 0) return;

        // Only run on main Game cameras (avoid UI/Preview/Reflection cameras).
        CameraType camType = renderingData.cameraData.cameraType;
        if (camType != CameraType.Game) return;

        if (!EnsureMaterial()) return;

        Color coreColor = hasRuntimeColorOverride ? runtimeColorOverride : defaultSilhouetteColor;
        silhouetteMaterial.SetColor(SilhouetteColorId, coreColor);
        silhouetteMaterial.SetColor(RimColorId, defaultRimColor);
        silhouetteMaterial.SetFloat(RimPowerId, rimPower);
        silhouetteMaterial.SetInt(StencilRefId, stencilRef);

        renderPass.renderPassEvent = renderPassEvent;
        renderPass.Setup(silhouetteMaterial);
        renderer.EnqueuePass(renderPass);
    }

    private bool EnsureMaterial()
    {
        if (silhouetteShader == null)
        {
            silhouetteShader = Shader.Find("Custom/PlayerSilhouette");
        }

        if (silhouetteShader == null || !silhouetteShader.isSupported)
        {
            return false;
        }

        if (silhouetteMaterial == null || silhouetteMaterial.shader != silhouetteShader)
        {
            if (silhouetteMaterial != null) CoreUtils.Destroy(silhouetteMaterial);
            silhouetteMaterial = CoreUtils.CreateEngineMaterial(silhouetteShader);
        }

        return silhouetteMaterial != null;
    }

    private sealed class PlayerSilhouettePass : ScriptableRenderPass
    {
        private Material material;
        private readonly List<Renderer> drawQueue = new List<Renderer>(16);

        private class PassData
        {
            public Material Material;
            public List<Renderer> Renderers;
        }

        public void Setup(Material mat)
        {
            material = mat;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null || RegisteredRenderers.Count == 0) return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.activeColorTexture.IsValid() || !resourceData.activeDepthTexture.IsValid())
            {
                return;
            }

            drawQueue.Clear();
            for (int i = RegisteredRenderers.Count - 1; i >= 0; i--)
            {
                Renderer r = RegisteredRenderers[i];
                if (r == null)
                {
                    RegisteredRenderers.RemoveAt(i);
                    continue;
                }

                if (r.enabled && r.gameObject.activeInHierarchy)
                {
                    drawQueue.Add(r);
                }
            }

            if (drawQueue.Count == 0) return;

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("OdysseyPlayerSilhouette", out PassData passData))
            {
                passData.Material = material;
                passData.Renderers = drawQueue;

                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    for (int i = 0; i < data.Renderers.Count; i++)
                    {
                        Renderer r = data.Renderers[i];
                        if (r == null) continue;

                        int submeshCount = 1;
                        if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                        {
                            submeshCount = Mathf.Max(1, smr.sharedMesh.subMeshCount);
                        }
                        else if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                        {
                            submeshCount = Mathf.Max(1, mf.sharedMesh.subMeshCount);
                        }

                        for (int s = 0; s < submeshCount; s++)
                        {
                            context.cmd.DrawRenderer(r, data.Material, s, 0);
                        }
                    }
                });
            }
        }
    }
}
