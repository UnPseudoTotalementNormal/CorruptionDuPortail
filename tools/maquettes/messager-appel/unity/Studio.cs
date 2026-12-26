using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FX;
using Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// The night's table in the headless editor (from jolie-lumiere/unity3/Night.cs): the scene's own lamps, side table and camera,
// the lamp of my turn on. Nothing is saved.
public static class Studio
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    public static T Find<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().First(x => x.gameObject.scene.IsValid());
    public static object Get(object o, string f, Type t = null) => (t ?? o.GetType()).GetField(f, Any).GetValue(o);
    public static void Set(object o, string f, object v, Type t = null) => (t ?? o.GetType()).GetField(f, Any).SetValue(o, v);
    public static object Call(object o, string m, Type t = null, params object[] a) => (t ?? o.GetType()).GetMethod(m, Any).Invoke(o, a);

    public static string Open(bool myTurn)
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
        var candle = Find<FX.Candle.VoteCandle>();
        Call(candle, "Awake"); ((GameObject)Get(candle, "_visual")).SetActive(true);
        candle.transform.localScale = Vector3.one * .79f;
        Call(candle, "Melt", null, .35f); Call(candle, "DriveFlame", null, myTurn ? 1f : 0f, 0f, 0f);
        var turn = Find<AwakeningLight>();
        Call(turn, "ReadBases");
        Set(turn, "isTurnedOn", myTurn); Set(turn, "levelWhenLeft", myTurn ? 1f : 0f);
        Set(turn, "sinceSwitch", 6f); Set(turn, "sinceLit", 6f);
        Call(turn, "Advance", null, 0f);
        var black = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.black } /* the real cards are laid over by compose.py */;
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

    public static Vector3 FlameBase() => (Vector3)Call(Find<FX.Candle.VoteCandle>(), "FlameBase");
    public static void Flame(float strength, float pulse) => Call(Find<FX.Candle.VoteCandle>(), "DriveFlame", null, strength, 0f, pulse);

    public static string Still(string path, float px, float py, float pz, float ex, float ey, float ez, float fov, int width, int height)
    {
        try { Shot(path, new Vector3(px, py, pz), Quaternion.Euler(ex, ey, ez), fov, width, height); return "ok"; }
        catch (Exception e) { return "ERROR " + e; }
    }

    public static void Shot(string path, Vector3 eye, Quaternion look, float fov, int width, int height)
    {
        var holder = new GameObject("StudioCamera");
        try
        {
            LampAirFeature.IntoTextures = true;
            Camera camera = holder.AddComponent<Camera>();
            var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.volumeLayerMask = 1; data.requiresDepthTexture = true;
            camera.allowHDR = true; camera.cullingMask = ~(1 << 5 | 1 << 8 | 1 << 9 | 1 << 10); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.fieldOfView = fov; camera.nearClipPlane = .1f; camera.farClipPlane = 500f;
            camera.transform.SetPositionAndRotation(eye, look);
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
