using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class WednesdayAtmosphere : MonoBehaviour
{
    [SerializeField] private string levelSceneName = "Main";

    [Header("Directional Light")]
    [SerializeField] private Color lightTint = new Color(1f, 0.35f, 0.3f);
    [SerializeField, Range(0f, 1f)] private float lightTintAmount = 0.3f;
    [SerializeField, Range(0.5f, 1f)] private float lightIntensityMultiplier = 0.8f;

    [Header("Ambient Light (switches to Flat ambient while active)")]
    [SerializeField] private Color ambientTint = new Color(0.35f, 0.02f, 0.04f);
    [SerializeField, Range(0f, 1f)] private float ambientTintAmount = 0.35f;

    [Header("Fog (exponential squared)")]
    [SerializeField] private Color fogColor = new Color(0.22f, 0.02f, 0.03f);
    [SerializeField, Min(0f)] private float fogDensity = 0.008f;

    [Header("Post Processing (URP Global Volume)")]
    [SerializeField] private int volumePriority = 100;
    [SerializeField, Range(0f, 1f)] private float vignetteIntensity = 0.25f;
    [SerializeField] private Color vignetteColor = new Color(0.3f, 0f, 0.02f);
    [SerializeField, Range(0f, 1f)] private float vignetteSmoothness = 0.4f;
    [SerializeField] private Color colorFilter = new Color(1f, 0.9f, 0.86f);
    [SerializeField, Range(-100f, 100f)] private float contrast = 8f;

    private const float CameraScanInterval = 0.25f;

    private bool applied;
    private float nextCameraScanTime;

    private Light sunLight;
    private Color originalLightColor;
    private float originalLightIntensity;

    private AmbientMode originalAmbientMode;
    private Color originalAmbientLight;

    private bool originalFog;
    private FogMode originalFogMode;
    private Color originalFogColor;
    private float originalFogDensity;

    private Volume volume;
    private VolumeProfile profile;
    private readonly Dictionary<UniversalAdditionalCameraData, bool> originalPostProcessing = new Dictionary<UniversalAdditionalCameraData, bool>();

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        Refresh(SceneManager.GetActiveScene().name);
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Restore();
    }

    private void Update()
    {
        if (!applied || Time.unscaledTime < nextCameraScanTime) return;
        nextCameraScanTime = Time.unscaledTime + CameraScanInterval;
        HookCameras();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Refresh(scene.name);
    }

    private void Refresh(string sceneName)
    {
        if (GameManager.WednesdayMode && sceneName == levelSceneName)
        {
            Apply();
        }
        else
        {
            Restore();
        }
    }

    private void Apply()
    {
        if (applied) return;
        applied = true;

        sunLight = FindSunLight();
        if (sunLight != null)
        {
            originalLightColor = sunLight.color;
            originalLightIntensity = sunLight.intensity;
            sunLight.color = Color.Lerp(originalLightColor, lightTint, lightTintAmount);
            sunLight.intensity = originalLightIntensity * lightIntensityMultiplier;
        }

        originalAmbientMode = RenderSettings.ambientMode;
        originalAmbientLight = RenderSettings.ambientLight;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.Lerp(originalAmbientLight, ambientTint, ambientTintAmount);

        originalFog = RenderSettings.fog;
        originalFogMode = RenderSettings.fogMode;
        originalFogColor = RenderSettings.fogColor;
        originalFogDensity = RenderSettings.fogDensity;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = fogDensity;

        CreateVolume();
        HookCameras();
        nextCameraScanTime = Time.unscaledTime + CameraScanInterval;
    }

    private void Restore()
    {
        if (!applied) return;
        applied = false;

        if (sunLight != null)
        {
            sunLight.color = originalLightColor;
            sunLight.intensity = originalLightIntensity;
        }
        sunLight = null;

        RenderSettings.ambientMode = originalAmbientMode;
        RenderSettings.ambientLight = originalAmbientLight;

        RenderSettings.fog = originalFog;
        RenderSettings.fogMode = originalFogMode;
        RenderSettings.fogColor = originalFogColor;
        RenderSettings.fogDensity = originalFogDensity;

        foreach (var pair in originalPostProcessing)
        {
            if (pair.Key != null) pair.Key.renderPostProcessing = pair.Value;
        }
        originalPostProcessing.Clear();

        DestroyVolume();
    }

    private void CreateVolume()
    {
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "WednesdayAtmosphereProfile";

        Vignette vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(vignetteIntensity);
        vignette.color.Override(vignetteColor);
        vignette.smoothness.Override(vignetteSmoothness);

        ColorAdjustments colorAdjustments = profile.Add<ColorAdjustments>(true);
        colorAdjustments.colorFilter.Override(colorFilter);
        colorAdjustments.contrast.Override(contrast);

        GameObject volumeObject = new GameObject("WednesdayAtmosphereVolume");
        volumeObject.transform.SetParent(transform, false);
        volume = volumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = volumePriority;
        volume.weight = 1f;
        volume.sharedProfile = profile;
    }

    private void DestroyVolume()
    {
        if (volume != null) Destroy(volume.gameObject);
        volume = null;

        if (profile != null) Destroy(profile);
        profile = null;
    }

    private void HookCameras()
    {
        foreach (Camera cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (cam.cameraType != CameraType.Game) continue;

            if (!cam.TryGetComponent(out UniversalAdditionalCameraData cameraData))
            {
                cameraData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }

            if (originalPostProcessing.ContainsKey(cameraData)) continue;

            originalPostProcessing.Add(cameraData, cameraData.renderPostProcessing);
            cameraData.renderPostProcessing = true;
        }
    }

    private static Light FindSunLight()
    {
        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type == LightType.Directional) return light;
        }
        return null;
    }
}
