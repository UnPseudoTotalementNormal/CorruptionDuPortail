using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Prepares the trial build in the headless editor (unity command run_script).
public static class GfxSetup
{
    /// <summary>The late antialiasing on both renderers (off on the shipped one, the bench switches it).</summary>
    public static string Feature()
    {
        string said = "";
        foreach (string path in new[] { "Assets/Settings/PC_Renderer.asset", "Assets/Settings/Trial_Renderer.asset" })
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (data.rendererFeatures.Any(f => f is LateAntialiasingFeature)) { said += path + " had it; "; continue; }
            var feature = ScriptableObject.CreateInstance<LateAntialiasingFeature>();
            feature.name = "Late Antialiasing";
            var so = new SerializedObject(feature);
            so.FindProperty("shader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/LateAntialiasing.shader");
            so.ApplyModifiedPropertiesWithoutUndo();
            feature.SetActive(false);
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
            var r = new SerializedObject(data);
            SerializedProperty list = r.FindProperty("m_RendererFeatures"), map = r.FindProperty("m_RendererFeatureMap");
            list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            r.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            said += path + " added; ";
        }
        return said;
    }

    /// <summary>Mipmaps on the pictures drawn in the room (cards, portraits, marks), which are shown ten times smaller than drawn.</summary>
    public static string Mips()
    {
        int n = 0;
        string[] folders = { "Assets/Art/Sprites/Cards", "Assets/Art/Sprites/Cards(tarot)", "Assets/Art/Sprites/Portraits", "Assets/Art/Sprites/T9" };
        string[] alone = { "ChainedOverlay", "MeIcon", "OrphelineTargetedIcon", "OrphelineVisitIcon", "Symbole_Corruption", "RondFlou" };
        var paths = AssetDatabase.FindAssets("t:Texture2D", folders).Select(AssetDatabase.GUIDToAssetPath)
            .Concat(alone.Select(a => "Assets/Art/Sprites/" + a + ".png").Where(File.Exists)).Distinct();
        foreach (string path in paths)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer || importer.mipmapEnabled) continue;
            importer.mipmapEnabled = true;
            importer.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
            n++;
        }
        return n + " pictures";
    }
}
