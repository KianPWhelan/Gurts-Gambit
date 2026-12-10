#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Automatically wires URP Renderer Features (PlayerSilhouetteRenderFeature + DecalRendererFeature),
/// generates circular drop-shadow assets (OdysseyDropShadow.png + DropShadowDecal.mat + DropShadowQuad.mat),
/// and ensures PlayerShadowProjector is attached directly to Player prefabs.
/// </summary>
[InitializeOnLoad]
public static class OdysseyCameraSetupUtility
{
    private const string RendererFolder = "Assets/Settings";
    private const string SilhouetteShaderPath = "Assets/Shaders/PlayerSilhouette.shader";
    private const string DropShadowShaderPath = "Assets/Shaders/DropShadow.shader";
    private const string PlayerTranslucentShaderPath = "Assets/Shaders/PlayerTranslucent.shader";
    private const string ShadowTexturePath = "Assets/Textures/OdysseyDropShadow.png";
    private const string ShadowDecalMatPath = "Assets/Materials/DropShadowDecal.mat";
    private const string ShadowQuadMatPath = "Assets/Materials/DropShadowQuad.mat";
    private const string SessionKey = "OdysseyCameraAndShadowSetup_V4";

    private static readonly string[] PlayerPrefabPaths =
    {
        "Assets/Prefabs/Player&Cam.prefab",
        "Assets/Prefabs/Use The Player&Cam.prefab"
    };

    static OdysseyCameraSetupUtility()
    {
        if (SessionState.GetBool(SessionKey, false)) return;
        SessionState.SetBool(SessionKey, true);
        EditorApplication.delayCall += RunAllSetup;
    }

    [MenuItem("Tools/Odyssey Camera/Ensure URP Features and Drop Shadow Assets")]
    public static void RunAllSetup()
    {
        EnsureURPFeatures();
        EnsureDropShadowAssets(out Material decalMat, out Material quadMat);
        EnsurePlayerPrefabsHaveDropShadow(decalMat, quadMat);
    }

    public static void EnsureURPFeatures()
    {
        Shader silhouetteShader = AssetDatabase.LoadAssetAtPath<Shader>(SilhouetteShaderPath);
        if (silhouetteShader == null) silhouetteShader = Shader.Find("Custom/PlayerSilhouette");

        string[] guids = AssetDatabase.FindAssets("t:UniversalRendererData", new[] { RendererFolder });
        if (guids == null || guids.Length == 0) return;

        bool anyModified = false;
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (rendererData == null) continue;

            PlayerSilhouetteRenderFeature silhouetteFeature = FindFeature<PlayerSilhouetteRenderFeature>(rendererData);
            if (silhouetteFeature == null)
            {
                silhouetteFeature = ScriptableObject.CreateInstance<PlayerSilhouetteRenderFeature>();
                silhouetteFeature.name = nameof(PlayerSilhouetteRenderFeature);
                silhouetteFeature.silhouetteShader = silhouetteShader;
                silhouetteFeature.SetActive(true);

                AssetDatabase.AddObjectToAsset(silhouetteFeature, rendererData);
                AddFeatureToRendererData(rendererData, silhouetteFeature);
                EditorUtility.SetDirty(silhouetteFeature);
                EditorUtility.SetDirty(rendererData);
                anyModified = true;
            }
            else if (silhouetteShader != null && silhouetteFeature.silhouetteShader != silhouetteShader)
            {
                silhouetteFeature.silhouetteShader = silhouetteShader;
                EditorUtility.SetDirty(silhouetteFeature);
                EditorUtility.SetDirty(rendererData);
                anyModified = true;
            }

            DecalRendererFeature decalFeature = FindFeature<DecalRendererFeature>(rendererData);
            if (decalFeature == null)
            {
                decalFeature = ScriptableObject.CreateInstance<DecalRendererFeature>();
                decalFeature.name = nameof(DecalRendererFeature);
                decalFeature.SetActive(true);

                AssetDatabase.AddObjectToAsset(decalFeature, rendererData);
                AddFeatureToRendererData(rendererData, decalFeature);
                EditorUtility.SetDirty(decalFeature);
                EditorUtility.SetDirty(rendererData);
                anyModified = true;
            }
            else if (!decalFeature.isActive)
            {
                decalFeature.SetActive(true);
                EditorUtility.SetDirty(decalFeature);
                EditorUtility.SetDirty(rendererData);
                anyModified = true;
            }
        }

        if (anyModified)
        {
            AssetDatabase.SaveAssets();
        }
    }

    private static void EnsureDropShadowAssets(out Material decalMat, out Material quadMat)
    {
        EnsureDirectory(Path.GetDirectoryName(ShadowTexturePath));
        EnsureDirectory(Path.GetDirectoryName(ShadowDecalMatPath));

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ShadowTexturePath);
        if (tex == null || !SessionState.GetBool(SessionKey + "_TexRefreshed", false))
        {
            SessionState.SetBool(SessionKey + "_TexRefreshed", true);
            Texture2D procedural = PlayerShadowProjector.CreateCrispRadialShadowTexture(256);
            byte[] png = procedural.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(procedural);
            File.WriteAllBytes(ShadowTexturePath, png);
            AssetDatabase.ImportAsset(ShadowTexturePath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(ShadowTexturePath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ShadowTexturePath);
        }

        decalMat = AssetDatabase.LoadAssetAtPath<Material>(ShadowDecalMatPath);
        if (decalMat == null)
        {
            Shader decalShader = Shader.Find("Shader Graphs/Decal");
            if (decalShader != null)
            {
                decalMat = new Material(decalShader);
                if (tex != null)
                {
                    if (decalMat.HasProperty("Base_Map")) decalMat.SetTexture("Base_Map", tex);
                    if (decalMat.HasProperty("_BaseMap")) decalMat.SetTexture("_BaseMap", tex);
                }
                AssetDatabase.CreateAsset(decalMat, ShadowDecalMatPath);
            }
        }

        quadMat = AssetDatabase.LoadAssetAtPath<Material>(ShadowQuadMatPath);
        if (quadMat == null)
        {
            Shader quadShader = AssetDatabase.LoadAssetAtPath<Shader>(DropShadowShaderPath);
            if (quadShader == null) quadShader = Shader.Find("Custom/DropShadow");
            if (quadShader != null)
            {
                quadMat = new Material(quadShader);
                if (tex != null)
                {
                    quadMat.mainTexture = tex;
                    if (quadMat.HasProperty("_BaseMap")) quadMat.SetTexture("_BaseMap", tex);
                }
                AssetDatabase.CreateAsset(quadMat, ShadowQuadMatPath);
            }
        }

        AssetDatabase.SaveAssets();
    }

    private static void EnsurePlayerPrefabsHaveDropShadow(Material decalMat, Material quadMat)
    {
        for (int i = 0; i < PlayerPrefabPaths.Length; i++)
        {
            string prefabPath = PlayerPrefabPaths[i];
            if (!File.Exists(prefabPath)) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null) continue;

            bool dirty = false;
            PlayerMovement pm = root.GetComponentInChildren<PlayerMovement>(true);
            if (pm != null)
            {
                PlayerShadowProjector projector = pm.GetComponent<PlayerShadowProjector>();
                if (projector == null)
                {
                    projector = pm.gameObject.AddComponent<PlayerShadowProjector>();
                    dirty = true;
                }

                SerializedObject so = new SerializedObject(projector);
                SerializedProperty playerProp = so.FindProperty("playerTransform");
                SerializedProperty decalProp = so.FindProperty("decalMaterial");
                SerializedProperty quadProp = so.FindProperty("fallbackQuadMaterial");
                SerializedProperty renderModeProp = so.FindProperty("renderMode");
                SerializedProperty baseDiamProp = so.FindProperty("baseGroundedDiameter");
                SerializedProperty minDiamProp = so.FindProperty("minAirborneDiameter");
                SerializedProperty baseOpProp = so.FindProperty("baseOpacity");
                SerializedProperty minOpProp = so.FindProperty("minOpacityAtMaxDistance");
                SerializedProperty offsetProp = so.FindProperty("surfaceNormalOffset");
                SerializedProperty colorProp = so.FindProperty("shadowColor");

                if (playerProp != null && playerProp.objectReferenceValue != pm.transform)
                {
                    playerProp.objectReferenceValue = pm.transform;
                    dirty = true;
                }
                if (decalProp != null && decalMat != null && decalProp.objectReferenceValue != decalMat)
                {
                    decalProp.objectReferenceValue = decalMat;
                    dirty = true;
                }
                if (quadProp != null && quadMat != null && quadProp.objectReferenceValue != quadMat)
                {
                    quadProp.objectReferenceValue = quadMat;
                    dirty = true;
                }
                if (renderModeProp != null && renderModeProp.enumValueIndex != (int)PlayerShadowProjector.ProjectionRenderMode.ForceUnlitQuad)
                {
                    renderModeProp.enumValueIndex = (int)PlayerShadowProjector.ProjectionRenderMode.ForceUnlitQuad;
                    dirty = true;
                }
                if (baseDiamProp != null && baseDiamProp.floatValue < 1.2f) { baseDiamProp.floatValue = 1.25f; dirty = true; }
                if (minDiamProp != null && minDiamProp.floatValue < 0.6f) { minDiamProp.floatValue = 0.65f; dirty = true; }
                if (baseOpProp != null && baseOpProp.floatValue < 0.95f) { baseOpProp.floatValue = 0.98f; dirty = true; }
                if (minOpProp != null && minOpProp.floatValue < 0.4f) { minOpProp.floatValue = 0.45f; dirty = true; }
                if (offsetProp != null && offsetProp.floatValue < 0.03f) { offsetProp.floatValue = 0.04f; dirty = true; }
                if (colorProp != null) { colorProp.colorValue = new Color(0f, 0f, 0f, 1f); dirty = true; }

                if (dirty) so.ApplyModifiedPropertiesWithoutUndo();

                Renderer[] renderers = pm.GetComponentsInChildren<Renderer>(true);
                for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
                {
                    Renderer r = renderers[rIdx];
                    if (r != null && r.shadowCastingMode != ShadowCastingMode.Off)
                    {
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        dirty = true;
                    }
                }
            }

            if (dirty)
            {
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        // Also wire Custom/PlayerTranslucent onto any serialized OdysseyCameraRig in Player prefabs
        Shader translucentShader = AssetDatabase.LoadAssetAtPath<Shader>(PlayerTranslucentShaderPath);
        if (translucentShader == null) translucentShader = Shader.Find("Custom/PlayerTranslucent");
        if (translucentShader != null)
        {
            for (int i = 0; i < PlayerPrefabPaths.Length; i++)
            {
                string prefabPath = PlayerPrefabPaths[i];
                if (!File.Exists(prefabPath)) continue;
                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                if (root == null) continue;
                bool dirty = false;
                foreach (OdysseyCameraRig rig in root.GetComponentsInChildren<OdysseyCameraRig>(true))
                {
                    SerializedObject rso = new SerializedObject(rig);
                    SerializedProperty sp = rso.FindProperty("playerTranslucentShader");
                    if (sp != null && sp.objectReferenceValue != translucentShader)
                    {
                        sp.objectReferenceValue = translucentShader;
                        rso.ApplyModifiedPropertiesWithoutUndo();
                        dirty = true;
                    }
                }
                if (dirty) PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }

    private static T FindFeature<T>(UniversalRendererData rendererData) where T : ScriptableRendererFeature
    {
        if (rendererData.rendererFeatures == null) return null;
        for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
        {
            if (rendererData.rendererFeatures[i] is T found) return found;
        }
        return null;
    }

    private static void EnsureDirectory(string dir)
    {
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    private static void AddFeatureToRendererData(UniversalRendererData rendererData, ScriptableRendererFeature feature)
    {
        SerializedObject so = new SerializedObject(rendererData);
        SerializedProperty featuresProp = so.FindProperty("m_RendererFeatures");
        SerializedProperty mapProp = so.FindProperty("m_RendererFeatureMap");

        if (featuresProp != null && featuresProp.isArray)
        {
            int idx = featuresProp.arraySize;
            featuresProp.InsertArrayElementAtIndex(idx);
            featuresProp.GetArrayElementAtIndex(idx).objectReferenceValue = feature;

            if (mapProp != null && mapProp.isArray && mapProp.arraySize == idx)
            {
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId))
                {
                    mapProp.InsertArrayElementAtIndex(idx);
                    mapProp.GetArrayElementAtIndex(idx).longValue = localId;
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        rendererData.SetDirty();
    }
}
#endif
