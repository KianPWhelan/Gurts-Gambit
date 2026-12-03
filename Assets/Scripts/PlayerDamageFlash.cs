using System.Collections.Generic;
using UnityEngine;

// Flashes Yo while PlayerMovement reports invincibility (white) or a slow (booger green). Added automatically by PlayerMovement.
// Invincibility always wins when both are active; when it ends while still slowed the flash switches to green.
//
// Yo's materials use the URP Unlit shader graph "VertexWarp" (exposes _BaseColor, no emission), so the flash
// tints _BaseColor through a MaterialPropertyBlock instead of emission. A property block never instantiates or
// edits materials (nothing to leak, the shared assets are untouched) and clearing it restores the originals.
// Renderers whose shaders expose neither _BaseColor nor _Color get a shared unlit material swapped in.
public class PlayerDamageFlash : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private enum FlashState { None, Invincible, Slowed }

    [Header("Invincibility Flash")]
    [Tooltip("Seconds per white/normal phase (0.12 = a full flash cycle every 0.24s).")]
    [SerializeField] private float flashInterval = 0.12f;
    [SerializeField] private Color flashColor = Color.white;

    [Header("Slow Flash")]
    [Tooltip("Seconds per green/normal phase. Slower than the invincibility flash.")]
    [SerializeField] private float slowFlashInterval = 0.22f;
    [SerializeField] private Color slowFlashColor = new Color(0.55f, 0.78f, 0.18f, 1f);
    [Tooltip("0 = no tint, 1 = solid slow color. Each material's original color is blended toward slowFlashColor by this amount (opaque materials, so alpha can't do it).")]
    [Range(0f, 1f)] public float slowFlashBlend = 0.5f;

    [Header("Fallback")]
    [Tooltip("Optional unlit material used only for renderers that have no _BaseColor/_Color property. Its color is used for the white flash; the slow flash uses a runtime copy tinted with slowFlashColor.")]
    [SerializeField] private Material fallbackMaterial;

    private class Target
    {
        public Renderer renderer;
        public MaterialPropertyBlock original;
        public bool hadOriginalBlock;
        public Material[] originalMaterials;
        public bool swapMaterials;
        // Per material slot: the color property to tint (-1 if none) and its original value.
        public int[] colorIds;
        public Color[] originalColors;
    }

    private PlayerMovement player;
    private readonly List<Target> targets = new List<Target>();
    private MaterialPropertyBlock flashBlock;
    private MaterialPropertyBlock slowBlock;
    private Material createdWhiteFallback;
    private Material createdSlowFallback;
    private FlashState state = FlashState.None;
    private bool tinted;
    private float phaseTimer;

    private void Awake()
    {
        flashBlock = new MaterialPropertyBlock();
        slowBlock = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        player = GetComponentInParent<PlayerMovement>();
        if (player != null) player.OnDeath += HandleDeath;
    }

    private void OnDisable()
    {
        if (player != null) player.OnDeath -= HandleDeath;
        StopFlash();
    }

    private void OnDestroy()
    {
        StopFlash();
        if (createdWhiteFallback != null) Destroy(createdWhiteFallback);
        if (createdSlowFallback != null) Destroy(createdSlowFallback);
    }

    private void HandleDeath()
    {
        StopFlash();
    }

    // Scaled time on purpose: the flash freezes with the game when the pause menu sets timeScale to 0.
    // IsInvincible/IsSlowed are time-based properties without events, so the state is polled each frame.
    private void Update()
    {
        if (player == null) return;

        FlashState desired = FlashState.None;
        if (!player.IsDead)
        {
            if (player.IsInvincible) desired = FlashState.Invincible;
            else if (player.IsSlowed) desired = FlashState.Slowed;
        }

        if (desired != state)
        {
            if (desired == FlashState.None)
            {
                StopFlash();
            }
            else
            {
                BeginState(desired);
            }
            return;
        }

        if (state == FlashState.None) return;

        float interval = state == FlashState.Invincible ? flashInterval : slowFlashInterval;
        phaseTimer += Time.deltaTime;
        if (phaseTimer < Mathf.Max(0.02f, interval)) return;

        phaseTimer = 0f;
        SetTinted(!tinted);
    }

    private void BeginState(FlashState next)
    {
        // Put every renderer back first so a white->green switch always starts from the exact originals.
        if (state != FlashState.None) SetTinted(false);
        else if (!CollectTargets()) return;

        state = next;
        phaseTimer = 0f;
        SetTinted(true);
    }

    private void StopFlash()
    {
        if (state == FlashState.None && targets.Count == 0) return;

        SetTinted(false);
        state = FlashState.None;
        targets.Clear();
    }

    private bool CollectTargets()
    {
        targets.Clear();
        Transform root = player != null && player.playerModel != null ? player.playerModel : transform.root;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;

            Target t = new Target { renderer = r, original = new MaterialPropertyBlock() };
            r.GetPropertyBlock(t.original);
            t.hadOriginalBlock = !t.original.isEmpty;

            Material[] mats = r.sharedMaterials;
            t.colorIds = new int[mats.Length];
            t.originalColors = new Color[mats.Length];
            bool tintable = false;
            for (int i = 0; i < mats.Length; i++)
            {
                t.colorIds[i] = -1;
                Material m = mats[i];
                if (m == null) continue;

                int id = m.HasProperty(BaseColorId) ? BaseColorId : (m.HasProperty(ColorId) ? ColorId : -1);
                if (id == -1) continue;

                tintable = true;
                t.colorIds[i] = id;
                t.originalColors[i] = t.hadOriginalBlock && t.original.HasColor(id) ? t.original.GetColor(id) : m.GetColor(id);
            }
            if (!tintable) PrepareSwap(t);

            targets.Add(t);
        }
        return targets.Count > 0;
    }

    private void PrepareSwap(Target t)
    {
        if (GetFallbackMaterial(state == FlashState.Slowed) == null && GetFallbackMaterial(false) == null) return;

        t.swapMaterials = true;
        t.originalMaterials = t.renderer.sharedMaterials;
    }

    private Material GetFallbackMaterial(bool slow)
    {
        if (!slow && fallbackMaterial != null) return fallbackMaterial;
        if (!slow && createdWhiteFallback != null) return createdWhiteFallback;
        if (slow && createdSlowFallback != null) return createdSlowFallback;

        Shader shader = fallbackMaterial != null ? fallbackMaterial.shader : Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return null;

        Material created = new Material(shader)
        {
            name = slow ? "YoFlashSlow (runtime)" : "YoFlashWhite (runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        if (slow) createdSlowFallback = created;
        else createdWhiteFallback = created;
        UpdateFallbackColors();
        return created;
    }

    // Fallback renderers have no known original color, so the slow tint blends from white.
    private void UpdateFallbackColors()
    {
        if (createdWhiteFallback != null) SetMaterialColor(createdWhiteFallback, flashColor);
        if (createdSlowFallback != null) SetMaterialColor(createdSlowFallback, Color.Lerp(Color.white, slowFlashColor, slowFlashBlend));
    }

    private static void SetMaterialColor(Material m, Color c)
    {
        m.SetColor(BaseColorId, c);
        m.SetColor(ColorId, c);
    }

    private void SetTinted(bool on)
    {
        tinted = on;
        bool perMaterial = on && state == FlashState.Slowed;

        if (on)
        {
            flashBlock.Clear();
            flashBlock.SetColor(BaseColorId, flashColor);
            flashBlock.SetColor(ColorId, flashColor);
        }

        foreach (Target t in targets)
        {
            if (t.renderer == null) continue;

            if (t.swapMaterials)
            {
                if (on)
                {
                    t.renderer.sharedMaterials = FlashMaterialsFor(t);
                }
                else
                {
                    t.renderer.sharedMaterials = t.originalMaterials;
                }
                continue;
            }

            // Clear any per-material slow blocks before restoring or switching to the white flash.
            for (int i = 0; i < t.colorIds.Length; i++) t.renderer.SetPropertyBlock(null, i);

            if (perMaterial)
            {
                // Opaque materials can't use alpha, so each slot's own original color is lerped toward the slow color.
                for (int i = 0; i < t.colorIds.Length; i++)
                {
                    if (t.colorIds[i] == -1) continue;
                    Color orig = t.originalColors[i];
                    Color blended = Color.Lerp(orig, slowFlashColor, slowFlashBlend);
                    blended.a = orig.a;
                    slowBlock.Clear();
                    slowBlock.SetColor(t.colorIds[i], blended);
                    t.renderer.SetPropertyBlock(slowBlock, i);
                }
                continue;
            }

            // Restoring puts back the renderer's own block (or clears it), so the original colors return exactly.
            t.renderer.SetPropertyBlock(on ? flashBlock : (t.hadOriginalBlock ? t.original : null));
        }
    }

    private Material[] FlashMaterialsFor(Target t)
    {
        UpdateFallbackColors();
        Material flash = GetFallbackMaterial(state == FlashState.Slowed);
        Material[] result = new Material[t.originalMaterials.Length];
        for (int i = 0; i < result.Length; i++) result[i] = flash;
        return result;
    }
}
