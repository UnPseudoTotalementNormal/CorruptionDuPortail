// Second studio of the "jolie lumière" mockups: the day's lamp itself (Assets/Prefabs/DayLamp.prefab), the game's own
// renderer, cameras and post-processing, in GameScene opened in a headless editor. Setup = the assets and the scene, once.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Avatars;
using Avatars.Cosmetics;
using CorruptionDuPortail.Domain;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class Setup
{
    public const string LampPath = "Assets/Prefabs/DayLamp.prefab";
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    public static readonly Vector3 Middle = new Vector3(0f, -31.93f, -.8f);   // the middle of the circle, on the floor
    public const float RimHeight = 29.6f;                                     // the lamp's rim above the floor

    /// <summary>The air of the lamp in the PC renderer.</summary>
    public static string Renderer()
    {
        var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>("Assets/Settings/PC_Renderer.asset");
        var feature = data.rendererFeatures.OfType<LampAirFeature>().FirstOrDefault();
        if (feature == null)
        {
            feature = ScriptableObject.CreateInstance<LampAirFeature>();
            feature.name = "Lamp Air";
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
            var so = new SerializedObject(data);
            SerializedProperty list = so.FindProperty("m_RendererFeatures"), map = so.FindProperty("m_RendererFeatureMap");
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        var a = new SerializedObject(feature);
        a.FindProperty("shader").objectReferenceValue = Shader.Find("Hidden/CdP/Lamp Air");
        a.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return "features: " + string.Join(", ", data.rendererFeatures.Select(f => f.name + (f.isActive ? "" : " (off)")));
    }

    private static Material Mat(string name, string shader, Action<Material> set)
    {
        string path = $"Assets/Art/Materials/DayLamp/DayLamp_{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) { material = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(material, path); }
        material.shader = Shader.Find(shader);
        set(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Light Spot(Transform parent, string name, Vector3 at, Color colour, float candela, float angle, float inner, float range, bool shadows, uint layers, int tier)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(90f, 0f, 0f));
        Light light = go.AddComponent<Light>();
        light.type = LightType.Spot; light.spotAngle = angle; light.innerSpotAngle = inner;
        light.color = colour; light.intensity = candela; light.range = range;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        light.shadowNearPlane = .6f; light.shadowBias = .1f; light.shadowNormalBias = .8f;
        var data = go.AddComponent<UniversalAdditionalLightData>();
        data.usePipelineSettings = false;
        data.renderingLayers = layers;
        data.softShadowQuality = SoftShadowQuality.Medium;
        typeof(UniversalAdditionalLightData).GetField("m_AdditionalLightsShadowResolutionTier", Any).SetValue(data, tier);
        light.enabled = false; // the lamp lights them by day
        return light;
    }

    public static void Wire(UnityEngine.Object target, params (string field, object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (field, value) in values)
        {
            SerializedProperty p = so.FindProperty(field) ?? throw new Exception(target.GetType().Name + "." + field);
            if (value is UnityEngine.Object o) p.objectReferenceValue = o;
            else if (value is float f) p.floatValue = f;
            else if (value is Vector2 v2) p.vector2Value = v2;
            else if (value == null) p.objectReferenceValue = null;
            else throw new Exception("type " + value.GetType());
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>Makes DayLamp.prefab: the lamp's shape, its two lights, its component.</summary>
    public static string Lamp()
    {
        const string model = "Assets/Art/Models/DayLamp/DayLamp.obj";
        var importer = (ModelImporter)AssetImporter.GetAtPath(model);
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importAnimation = false;
        importer.useFileScale = false; importer.globalScale = 1f;
        importer.SaveAndReimport();
        var texture = (TextureImporter)AssetImporter.GetAtPath("Assets/Art/Textures/DayLamp/DayLamp_Inside.png");
        texture.wrapMode = TextureWrapMode.Clamp; texture.SaveAndReimport();

        var materials = new Dictionary<string, Material>
        {
            ["Shade"] = Mat("Shade", "Universal Render Pipeline/Lit", m => { m.SetColor("_BaseColor", new Color(.035f, .03f, .028f)); m.SetFloat("_Smoothness", .5f); m.SetFloat("_Metallic", .2f); m.SetFloat("_Cull", 0f); }),
            ["Inside"] = Mat("Inside", "Corruption/Lamp Glow", m => { m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/DayLamp/DayLamp_Inside.png")); m.SetColor("_Light", new Color(1f, .44f, .15f) * 5f); m.SetFloat("_Rest", .012f); m.SetFloat("_Cull", 0f); }),
            ["Bulb"] = Mat("Bulb", "Corruption/Lamp Glow", m => { m.SetColor("_Light", new Color(1f, .74f, .42f) * 9f); m.SetFloat("_Edge", .35f); m.SetFloat("_Rest", .006f); m.SetFloat("_Cull", 0f); }),
            ["Cord"] = Mat("Cord", "Universal Render Pipeline/Lit", m => { m.SetColor("_BaseColor", new Color(.02f, .018f, .016f)); m.SetFloat("_Smoothness", .1f); }),
        };
        AssetDatabase.SaveAssets();

        var root = new GameObject("DayLamp");
        try
        {
            var lamp = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model), root.transform);
            lamp.name = "Lamp";
            lamp.transform.localPosition = Vector3.up * RimHeight;
            foreach (MeshRenderer part in lamp.GetComponentsInChildren<MeshRenderer>(true))
            {
                part.sharedMaterial = materials[part.name];
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.renderingLayerMask = part.name == "Shade" ? 1u << 2 : DayLamp.CircleLayer; // the bulb is inside the shade: no light of the lamp on it
            }
            Vector3 bulb = Vector3.up * (RimHeight + .3f);
            Light circle = Spot(root.transform, "Light on the circle", bulb, new Color(1f, .78f, .56f), 750f, 132f, 44f, 100f, true, DayLamp.CircleLayer, 2);
            Light near = Spot(root.transform, "Light under it", bulb, new Color(1f, .85f, .68f), 300f, 150f, 50f, 48f, false, 1u, 0);
            Wire(root.AddComponent<DayLamp>(), ("_lamp", lamp.transform), ("_circleLight", circle), ("_nearLight", near));
            PrefabUtility.SaveAsPrefabAsset(root, LampPath);
            return "DayLamp.prefab : " + string.Join(", ", lamp.GetComponentsInChildren<MeshRenderer>().Select(r => r.name + " " + r.GetComponent<MeshFilter>().sharedMesh.vertexCount));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    /// <summary>The cats and their chairs take the lamp's light as well as their own.</summary>
    public static string Avatar()
    {
        const string path = "Assets/Prefabs/Avatars/PlayerAvatar.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        int n = 0;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            if (r is SkinnedMeshRenderer || r is MeshRenderer && r.GetComponent<TMPro.TMP_Text>() == null) { r.renderingLayerMask |= DayLamp.CircleLayer; EditorUtility.SetDirty(r); n++; }
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        return n + " parts of the cat";
    }

    private static T One<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().First(x => x.gameObject.scene.IsValid());

    private static GameObject Find(string path)
    {
        string[] parts = path.Split('/');
        Transform t = EditorSceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == parts[0]).transform;
        foreach (string p in parts.Skip(1)) t = t.Find(p) ?? throw new Exception("no " + path);
        return t.gameObject;
    }

    private static void Layers(Light light, uint layers, bool ownShadows, int tier)
    {
        var data = light.GetComponent<UniversalAdditionalLightData>();
        if (data == null) data = light.gameObject.AddComponent<UniversalAdditionalLightData>();
        data.renderingLayers = layers;
        if (ownShadows) { data.customShadowLayers = true; data.shadowRenderingLayers = layers; }
        var so = new SerializedObject(data);
        if (tier >= 0) so.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue = tier;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data); EditorUtility.SetDirty(light);
    }

    /// <summary>Puts the lamp in GameScene and wires what follows it. Saves the scene.</summary>
    public static string Scene()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
        var old = Resources.FindObjectsOfTypeAll<DayLamp>().FirstOrDefault(x => x.gameObject.scene.IsValid());
        if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
        var lamp = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(LampPath), Find("---GameVisuals---").transform);
        lamp.transform.SetPositionAndRotation(Middle, Quaternion.identity);
        var day = lamp.GetComponent<DayLamp>();
        Wire(day, ("_day", One<DayTableTransition>()), ("_catSpotlights", One<CatSpotlights>()), ("_tableLight", Find("---GameVisuals---/MainLight").GetComponent<Light>()));
        Wire(One<FX.Candle.VoteCandle>(), ("_dayLamp", day));

        Light template = Find("---GameVisuals---/CatSpotlights/CatSpotlightTemplate").GetComponent<Light>();
        template.intensity = 600f;
        template.color = new Color(1f, .84f, .7f);
        Layers(template, 1u, true, 1);
        Wire(One<CatSpotlights>(), ("_elevation", 40f));
        Layers(Find("---GameVisuals---/ChainRevealDirector/ChainLight").GetComponent<Light>(), 3u, false, -1);
        Layers(Find("---GameVisuals---/VoteCandle/Visual/FlameLight").GetComponent<Light>(), 3u, false, -1);
        Renderer floor = Find("---GameVisuals---/SeatedSurroundings/SeatedFloor").GetComponent<Renderer>();
        floor.renderingLayerMask = DayLamp.CircleLayer;
        floor.receiveShadows = true;
        EditorUtility.SetDirty(floor);
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), "Assets/Scenes/GameScene.unity");
        return "scene wired: floor " + floor.sharedMaterial.name + " layer " + floor.renderingLayerMask;
    }

    /// <summary>Changes values of the prefab ("Light on the circle.intensity=700;DayLamp._rimPower=5;…").</summary>
    public static string Tune(string changes)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(LampPath);
        try { Studio.Change(root, changes); PrefabUtility.SaveAsPrefabAsset(root, LampPath); return "tuned " + changes; }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}

public static class SetupStand
{
    /// <summary>The side table's place by day, and the small light over its top. Saves the scene.</summary>
    public static string Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
        var stand = Resources.FindObjectsOfTypeAll<MessageStationStand>().First(x => x.gameObject.scene.IsValid());
        Transform old = stand.transform.Find("DayLight");
        if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
        var go = new GameObject("DayLight");
        go.transform.SetParent(stand.transform, false);
        Vector3 from = new Vector3(2f, 15f, -4f), to = new Vector3(0f, .7f, 0f);
        go.transform.SetLocalPositionAndRotation(from, Quaternion.LookRotation(to - from));
        Light light = go.AddComponent<Light>();
        light.type = LightType.Spot; light.spotAngle = 26f; light.innerSpotAngle = 8f; light.range = 30f;
        light.color = new Color(1f, .85f, .68f); light.intensity = 190f; light.shadows = LightShadows.None; light.enabled = false;
        go.AddComponent<UniversalAdditionalLightData>();
        Setup.Wire(stand, ("_dayLight", light), ("_dayDrop", 1.7f), ("_dayFromChair", new Vector2(-9f, 11f)));
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), "Assets/Scenes/GameScene.unity");
        return "stand ok";
    }
}

public static class SetupNear
{
    /// <summary>The lamp's near light shines all around (the names over the cats take it), the cats' own a little lower for it.</summary>
    public static string Run()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(Setup.LampPath);
        Light near = root.transform.Find("Light under it").GetComponent<Light>();
        near.name = "Light around it";
        near.type = LightType.Point; near.intensity = 200f; near.range = 60f;
        PrefabUtility.SaveAsPrefabAsset(root, Setup.LampPath);
        PrefabUtility.UnloadPrefabContents(root);
        return "near light: point";
    }
}
