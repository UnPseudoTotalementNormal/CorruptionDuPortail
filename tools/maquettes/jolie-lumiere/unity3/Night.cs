using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FX;
using Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Stills of the night's table in the headless editor: the scene's own lamps, side table and camera, the lamp of my turn (T1) at
// any moment of its timeline. Nothing is saved.
public static class Night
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
        foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid() && t.name == "VoteCandle").ToArray())
        {
            t.Find("Visual")?.gameObject.SetActive(true);
            Light flame = t.GetComponentsInChildren<Light>(true).First();
            flame.enabled = true; flame.intensity = 16f;
        }
        Call(Find<AwakeningLight>(), "ReadBases");
        // Cards of the right size where the game deals eight of them.
        var black = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.06f, .055f, .05f) };
        for (int i = 0; i < 8; i++)
        {
            var card = GameObject.CreatePrimitive(PrimitiveType.Cube);
            card.name = "STUDIO card";
            card.transform.localScale = new Vector3(2.75f, .06f, 3.8f);
            card.transform.position = i < 6 ? new Vector3(-7.55f + 3.02f * i, -14.98f, 1.75f) : new Vector3(-1.5f + 3.02f * (i - 6), -14.98f, -3.55f);
            card.GetComponent<Renderer>().sharedMaterial = black;
        }
        return "open";
    }

    /// <summary>"seconds|seconds|…" since my turn started (negative: another one plays; from 100: seconds since it ended).</summary>
    public static string Shots(string path, string moments, bool fresh, string changes, int width, int height)
    {
        try
        {
            if (fresh || GameObject.Find("STUDIO card") == null) Open();
            var turn = Find<AwakeningLight>();
            var light = (Light)Get(turn, "lightComponent");
            var air = (LampAir)Get(turn, "air");
            foreach (string change in changes.Split(';').Where(c => c.Contains("=")))
            {
                string name = change.Split('=')[0].Trim();
                float[] v = change.Split('=')[1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (name == "intensity") Set(turn, "baseIntensity", v[0]);
                else if (name == "color") light.color = new Color(v[0], v[1], v[2]);
                else if (name == "angle") light.spotAngle = v[0];
                else if (name == "inner") light.innerSpotAngle = v[0];
                else if (name == "height") { Vector3 rest = (Vector3)Get(turn, "rest"); rest.y = v[0]; Set(turn, "rest", rest); }
                else if (name == "bias") { light.shadowBias = v[0]; light.shadowNormalBias = v[1]; }
                else if (name == "left") Set(turn, "roomLeft", v[0]);
                else if (name == "tier") { var data = light.GetComponent<UniversalAdditionalLightData>(); data.additionalLightsShadowResolutionTier = (int)v[0]; data.usePipelineSettings = false; data.softShadowQuality = (SoftShadowQuality)(int)v[1]; }
                else
                {
                    FieldInfo field = typeof(LampAir).GetField(name) ?? throw new Exception("no " + name);
                    field.SetValue(air, field.FieldType == typeof(float) ? v[0] : field.FieldType == typeof(int) ? (int)v[0] : field.FieldType == typeof(Vector3) ? new Vector3(v[0], v[1], v[2])
                        : field.FieldType == typeof(Color) ? new Color(v[0], v[1], v[2]) : (object)new Vector4(v[0], v[1], v[2], v[3]));
                }
            }
            int n = 0;
            foreach (string moment in moments.Split('|'))
            {
                float t = float.Parse(moment, System.Globalization.CultureInfo.InvariantCulture);
                Set(turn, "isTurnedOn", t < 100f);
                Set(turn, "levelWhenLeft", 1f);
                Set(turn, "sinceSwitch", t < 0f ? 0f : t % 100f);
                Set(turn, "sinceLit", t < 0f ? 0f : t < 100f ? t : t - 100f + 8f);
                Call(turn, "Advance", null, 0f);
                Shot(path.Replace("#", (n++).ToString()), width, height);
            }
            Set(turn, "isTurnedOn", false); Set(turn, "levelWhenLeft", 0f);
            Call(turn, "Advance", null, 0f);
            return n + " pictures";
        }
        catch (Exception e) { return "ERROR " + e; }
    }

    private static void Shot(string path, int width, int height)
    {
        var holder = new GameObject("StudioCamera");
        try
        {
            LampAirFeature.IntoTextures = true;
            Camera camera = holder.AddComponent<Camera>();
            var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.volumeLayerMask = 1; data.requiresDepthTexture = true;
            camera.allowHDR = true; camera.cullingMask = ~(1 << 5 | 1 << 8 | 1 << 9 | 1 << 10); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.fieldOfView = 70f; camera.nearClipPlane = .1f; camera.farClipPlane = 500f;
            camera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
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
            File.WriteAllBytes(path, path.EndsWith(".png") ? image.EncodeToPNG() : image.EncodeToJPG(92));
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(image);
            screen.Release(); UnityEngine.Object.DestroyImmediate(screen); target.Release(); UnityEngine.Object.DestroyImmediate(target);
        }
        finally { LampAirFeature.IntoTextures = false; UnityEngine.Object.DestroyImmediate(holder); }
    }
}
