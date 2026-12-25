using System.IO;
using System.Linq;
using Board.CardComponents;
using TMPro;
using UI.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Writes the voted settings (reglages-graphiques v1 : R1 + O1 + P2) into the assets, from the headless editor (unity command run_script).
public static class GfxSetup
{
    private static void Set(Object target, params (string path, object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (path, value) in values)
        {
            SerializedProperty p = so.FindProperty(path) ?? throw new System.Exception(target.name + " has no " + path);
            if (value is bool b) { if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = b; else p.intValue = b ? 1 : 0; }
            else if (value is int i) { if (p.propertyType == SerializedPropertyType.Enum) p.intValue = i; else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = i; else p.intValue = i; }
            else if (value is float f) p.floatValue = f;
            else p.objectReferenceValue = (Object)value;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }

    private static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

    /// <summary>The three levels: one URP asset and one renderer each (the renderers differ by their ambient occlusion only).</summary>
    public static string Levels()
    {
        const string s = "Assets/Settings/";
        var high = Load<UniversalRenderPipelineAsset>(s + "PC_RPAsset.asset");
        var rich = Load<UniversalRendererData>(s + "PC_Renderer.asset");
        Set(rich.rendererFeatures.First(f => f is LateAntialiasingFeature), ("m_Active", true));
        Set(rich.rendererFeatures.First(f => f.GetType().Name == "ScreenSpaceAmbientOcclusion"), ("m_Settings.Intensity", 1.6f), ("m_Settings.Radius", 0.5f));
        Set(high, ("m_MSAA", 4), ("m_HDRColorBufferPrecision", 1), ("m_ColorGradingMode", 1), ("m_RequireOpaqueTexture", false), ("m_ShadowCascadeCount", 1),
            ("m_MainLightShadowmapResolution", 2048), ("m_SupportDataDrivenLensFlare", false), ("m_SupportScreenSpaceLensFlare", false));
        AssetDatabase.SaveAssets();
        foreach (var (name, down, on) in new[] { ("PC_Normal", true, true), ("PC_Light", true, false) })
        {
            AssetDatabase.DeleteAsset(s + name + "_RPAsset.asset"); AssetDatabase.DeleteAsset(s + name + "_Renderer.asset");
            if (!AssetDatabase.CopyAsset(s + "PC_Renderer.asset", s + name + "_Renderer.asset") || !AssetDatabase.CopyAsset(s + "PC_RPAsset.asset", s + name + "_RPAsset.asset")) return "copy failed";
            var renderer = Load<UniversalRendererData>(s + name + "_Renderer.asset");
            Set(renderer.rendererFeatures.First(f => f.GetType().Name == "ScreenSpaceAmbientOcclusion"), ("m_Settings.Downsample", down), ("m_Active", on));
            var asset = Load<UniversalRenderPipelineAsset>(s + name + "_RPAsset.asset");
            Set(asset, ("m_RendererDataList.Array.data[0]", renderer), ("m_MSAA", 1), ("m_HDRColorBufferPrecision", 0), ("m_ColorGradingMode", 0), ("m_AdditionalLightsShadowmapResolution", 2048));
            if (!on) Set(asset, ("m_AdditionalLightsShadowmapResolution", 1024), ("m_SoftShadowQuality", 1), ("m_RenderScale", 0.75f), ("m_UpscalingFilter", (int)UpscalingFilterSelection.FSR), ("m_MainLightShadowmapResolution", 1024));
        }
        AssetDatabase.SaveAssets();
        var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        SerializedProperty levels = quality.FindProperty("m_QualitySettings");
        int pc = Enumerable.Range(0, levels.arraySize).First(i => levels.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == "PC");
        while (levels.arraySize > pc + 1) levels.DeleteArrayElementAtIndex(levels.arraySize - 1);
        foreach (var (name, asset) in new[] { ("PC Normal", "PC_Normal"), ("PC Light", "PC_Light") })
        {
            levels.InsertArrayElementAtIndex(levels.arraySize - 1);
            SerializedProperty level = levels.GetArrayElementAtIndex(levels.arraySize - 1);
            level.FindPropertyRelative("name").stringValue = name;
            level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = Load<UniversalRenderPipelineAsset>(s + asset + "_RPAsset.asset");
        }
        quality.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        return string.Join(", ", QualitySettings.names);
    }

    /// <summary>The cards' pictures: 1024 at most, mipmaps a touch sharper, their edges blended instead of cut.</summary>
    public static string Pictures()
    {
        int n = 0; long before = 0, after = 0;
        string[] folders = { "Assets/Art/Sprites/Cards", "Assets/Art/Sprites/Cards(tarot)", "Assets/Art/Sprites/Portraits", "Assets/Art/Sprites/T9" };
        string[] alone = { "ChainedOverlay", "MeIcon", "OrphelineTargetedIcon", "OrphelineVisitIcon", "Symbole_Corruption", "RondFlou" };
        foreach (string path in AssetDatabase.FindAssets("t:Texture2D", folders).Select(AssetDatabase.GUIDToAssetPath)
            .Concat(alone.Select(a => "Assets/Art/Sprites/" + a + ".png").Where(File.Exists)).Distinct())
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            before += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(Load<Texture2D>(path));
            importer.mipmapEnabled = true; importer.mipmapFilter = TextureImporterMipFilter.KaiserFilter; importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4; importer.mipMapBias = -0.6f; importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
            after += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(Load<Texture2D>(path));
            n++;
        }
        var cut = Load<Material>("Assets/Art/Materials/UI_LitImageShader_Transparent.mat");
        cut.DisableKeyword("_ALPHATEST_ON"); cut.SetFloat("_AlphaClip", 0f);
        EditorUtility.SetDirty(cut); AssetDatabase.SaveAssets();
        return $"{n} pictures, {before >> 20} MB then {after >> 20} MB";
    }

    /// <summary>The body under each card that only casts its thin shadow.</summary>
    public static string CardShadow()
    {
        const string path = "Assets/Prefabs/Card.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            Transform body = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "3DModel");
            if (body.Find("TableShadow") is { } old) Object.DestroyImmediate(old.gameObject);
            var caster = new GameObject("TableShadow", typeof(MeshFilter), typeof(MeshRenderer)) { layer = body.gameObject.layer };
            caster.transform.SetParent(body, false);
            caster.transform.localScale = new Vector3(1f, 0.4f, 1f);
            caster.GetComponent<MeshFilter>().sharedMesh = body.GetComponent<MeshFilter>().sharedMesh;
            var renderer = caster.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = body.GetComponent<MeshRenderer>().sharedMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            CardTableShadow shadow = root.GetComponent<CardTableShadow>() ?? root.AddComponent<CardTableShadow>();
            if (shadow == null) shadow = root.AddComponent<CardTableShadow>();
            Set(shadow, ("_card", root.GetComponent<CardVisualComponents>()), ("_body", body), ("_caster", renderer));
            PrefabUtility.SaveAsPrefabAsset(root, path);
            return "card done";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// <summary>« Qualité de l'image » under the mouse sensitivity, made like the language line.</summary>
    public static string OptionsLine()
    {
        const string path = "Assets/Prefabs/Settings/AudioPanel.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            Transform layout = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "Layout" && t.Find("Language") != null);
            if (layout.Find("ImageQuality") is { } old) Object.DestroyImmediate(old.gameObject);
            Transform language = layout.Find("Language"), mouse = layout.Find("MouseSensitivity");
            string parts = string.Join(" ", language.GetComponentsInChildren<Component>(true).Select(c => c.GetType().Name + "@" + c.name));
            GameObject line = Object.Instantiate(language.gameObject, layout);
            line.name = "ImageQuality";
            line.transform.SetSiblingIndex(mouse.GetSiblingIndex() + 1);
            foreach (LanguagePanelSettings l in line.GetComponentsInChildren<LanguagePanelSettings>(true)) Object.DestroyImmediate(l);
            TMP_Text title = line.transform.Find("Text").GetComponent<TMP_Text>(), value = line.transform.Find("Value").GetComponent<TMP_Text>();
            title.text = "Qualité de l'image"; value.text = "‹ Automatique ›";
            Button button = line.GetComponentInChildren<Button>(true);
            Set(line.AddComponent<ImageQualitySettings>(), ("_button", button), ("_label", value));
            var tabs = new SerializedObject(root.GetComponentInChildren<OptionsTabs>(true));
            SerializedProperty list = tabs.FindProperty("_tabs");
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty rows = list.GetArrayElementAtIndex(i).FindPropertyRelative("rows");
                if (!Enumerable.Range(0, rows.arraySize).Any(k => rows.GetArrayElementAtIndex(k).objectReferenceValue == mouse.gameObject)) continue;
                for (int k = rows.arraySize - 1; k >= 0; k--)
                {
                    Object row = rows.GetArrayElementAtIndex(k).objectReferenceValue;
                    if (row == null || row == line) { rows.GetArrayElementAtIndex(k).objectReferenceValue = null; rows.DeleteArrayElementAtIndex(k); }
                }
                rows.arraySize++;
                rows.GetArrayElementAtIndex(rows.arraySize - 1).objectReferenceValue = line;
            }
            tabs.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
            return "line done; " + parts;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
