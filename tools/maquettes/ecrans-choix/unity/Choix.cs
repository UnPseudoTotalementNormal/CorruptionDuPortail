using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Avatars;
using Avatars.Cosmetics;
using CorruptionDuPortail.Domain;
using FX;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Plates of the choice screens, from the game itself: the night's table with nothing on it (my turn's lamp lit, half lit, out),
// the cork board seen from the front, and the cats one by one (lit, in the dark, and their outline). Nothing is saved.
public static class Choix
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static T Find<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().First(x => x.gameObject.scene.IsValid());
    private static object Get(object o, string f, Type t = null) => (t ?? o.GetType()).GetField(f, Any).GetValue(o);
    private static void Set(object o, string f, object v, Type t = null) => (t ?? o.GetType()).GetField(f, Any).SetValue(o, v);
    private static object Call(object o, string m, Type t = null, params object[] a) => (t ?? o.GetType()).GetMethod(m, Any).Invoke(o, a);

    public static string Open()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
        QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, "PC"), true);
        foreach (Light l in Resources.FindObjectsOfTypeAll<Light>().Where(l => l.gameObject.scene.IsValid() && l.name != "MainLight")) l.enabled = false;
        Call(Find<DayLamp>(), "Show", null, false);
        var stand = Find<MessageStationStand>();
        Call(stand, "Awake");
        Transform pedestal = stand.transform.Find("Stand");
        pedestal.GetComponent<MeshFilter>().sharedMesh = (Mesh)Get(stand, "_nightMesh");
        pedestal.localPosition = new Vector3(0f, ((Transform)Get(stand, "_floor")).position.y - stand.transform.position.y, 0f);
        foreach (FramedLamp lamp in new FramedLamp[] { Find<LetterLamp>(), Find<CorkBoardLamp>() })
        {
            Call(lamp, "Frame", typeof(FramedLamp));
            var light = (Light)Get(lamp, "_light", typeof(FramedLamp));
            light.enabled = true;
            light.intensity = (float)Get(lamp, "_litIntensity", typeof(FramedLamp));
        }
        var main = Resources.FindObjectsOfTypeAll<Light>().First(l => l.name == "MainLight" && l.gameObject.scene.IsValid());
        main.color = new Color(.461f, .474f, .585f);
        Call(Find<AwakeningLight>(), "ReadBases");
        return "open";
    }

    public static string Plates(string folder)
    {
        try
        {
            Open();
            var turn = Find<AwakeningLight>();
            foreach ((string name, float t) in new[] { ("table_allumee", 6f), ("table_nuit", -1f) })
            {
                Set(turn, "isTurnedOn", t >= 0f); Set(turn, "levelWhenLeft", 1f);
                Set(turn, "sinceSwitch", Mathf.Max(0f, t)); Set(turn, "sinceLit", Mathf.Max(0f, t));
                Call(turn, "Advance", null, 0f);
                Shot(folder + "/" + name + ".png", Vector3.zero, Quaternion.Euler(90f, 0f, 0f), 70f, 1600, 900, Color.black, true);
            }
            Transform cork = Resources.FindObjectsOfTypeAll<Transform>().First(t => t.name == "DetectiveWall" && t.gameObject.scene.IsValid());
            Bounds b = cork.GetComponentInChildren<Renderer>().bounds;
            string axes = "cork " + b.center + " " + b.size + " up " + cork.up + " fwd " + cork.forward + " right " + cork.right;
            return axes;
        }
        catch (Exception e) { return "ERROR " + e; }
    }

    public static string View(string path, float x, float y, float z, float pitch, float fov)
    {
        try { Shot(path, new Vector3(x, y, z), Quaternion.Euler(pitch, 0f, 0f), fov, 1600, 900, Color.black, true); return "ok"; }
        catch (Exception e) { return "ERROR " + e; }
    }

    private static readonly CatLook[] Looks =
    {
        new CatLook(2, 2, 2, 1), new CatLook(0, 0, 0, 6), new CatLook(3, 3, 3, 2), new CatLook(1, 1, 1, 0),
        new CatLook(0, 5, 4, 6), new CatLook(2, 0, 5, 5), new CatLook(1, 4, 2, 1), new CatLook(3, 0, 6, 3),
    };

    public static string Cats(string folder)
    {
        try
        {
            if (!EditorSceneManager.GetActiveScene().path.EndsWith("GameScene.unity")) Open();
            foreach (Light l in Resources.FindObjectsOfTypeAll<Light>().Where(l => l.gameObject.scene.IsValid())) l.enabled = false;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Avatars/PlayerAvatar.prefab");
            AnimationClip idle = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/Cat_Animations_v2.fbx").OfType<AnimationClip>().First(c => c.name == "Idle");
            Light template = Resources.FindObjectsOfTypeAll<Light>().First(l => l.name == "CatSpotlightTemplate" && l.gameObject.scene.IsValid());
            for (int i = 0; i < Looks.Length; i++)
            {
                var cat = (GameObject)UnityEngine.Object.Instantiate(prefab);
                cat.transform.SetPositionAndRotation(new Vector3(900f, 0f, 0f), Quaternion.identity);
                foreach (Transform t in cat.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Nameplate").ToArray()) t.gameObject.SetActive(false);
                Transform visual = cat.transform.Find("CatVisual");
                visual.GetComponent<CatAppearance>().Apply(Looks[i]);
                idle.SampleAnimation(visual.gameObject, i * .61f % idle.length);
                foreach (var skinned in cat.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skinned.forceMatrixRecalculationPerRender = true;
                Vector3 eye = cat.transform.Find("Eye").position + Vector3.down * .3f;
                Pose pose = CatSpotlightPose.Compute(eye, cat.transform.forward, 40f, 30f);
                Light light = UnityEngine.Object.Instantiate(template, cat.transform);
                light.transform.SetPositionAndRotation(pose.position, pose.rotation);
                light.intensity = 1500f; light.color = new Color(1f, .84f, .7f);
                Vector3 from = eye + cat.transform.forward * 26f + Vector3.up * 1.5f, at = eye + Vector3.down * 1.2f;
                Quaternion look = Quaternion.LookRotation(at - from);
                light.enabled = true;
                Shot(folder + "/chat" + i + "_lit.png", from, look, 47f, 900, 900, Color.black, true);
                Shot(folder + "/chat" + i + "_b.png", from, look, 47f, 900, 900, Color.black, false);
                Shot(folder + "/chat" + i + "_w.png", from, look, 47f, 900, 900, Color.white, false);
                light.enabled = false;
                Shot(folder + "/chat" + i + "_nuit.png", from, look, 47f, 900, 900, Color.black, true);
                UnityEngine.Object.DestroyImmediate(cat);
            }
            return "cats";
        }
        catch (Exception e) { return "ERROR " + e; }
    }

    private static void Shot(string path, Vector3 from, Quaternion look, float fov, int width, int height, Color back, bool post)
    {
        var holder = new GameObject("StudioCamera");
        try
        {
            LampAirFeature.IntoTextures = post;
            Camera camera = holder.AddComponent<Camera>();
            var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = post; data.volumeLayerMask = 1; data.requiresDepthTexture = true;
            camera.allowHDR = true; camera.cullingMask = ~(1 << 5 | 1 << 8 | 1 << 9 | 1 << 10); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = back;
            camera.fieldOfView = fov; camera.nearClipPlane = .1f; camera.farClipPlane = 500f;
            camera.transform.SetPositionAndRotation(from, look);
            var target = new RenderTexture(width * 2, height * 2, 32, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear };
            camera.targetTexture = target;
            camera.Render();
            var screen = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(target, screen);
            RenderTexture.active = screen;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(image);
            screen.Release(); UnityEngine.Object.DestroyImmediate(screen); target.Release(); UnityEngine.Object.DestroyImmediate(target);
        }
        finally { LampAirFeature.IntoTextures = false; UnityEngine.Object.DestroyImmediate(holder); }
    }
}
