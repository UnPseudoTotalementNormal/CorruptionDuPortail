using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using CorruptionDuPortail.Domain;
using Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// The Messager's phone in the real night scene of the headless editor, posed by the game's own classes (PhoneShelf,
// PhoneShelfMotion, PhoneBell). Run with run.sh; the scene is never saved. (Rounds v1 to v3 were filmed before the vote, with
// the three movements: see v3.html and its captures.)
public static class Phone
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static PhoneShelf shelf;

    private static void Ready()
    {
        var stand = Studio.Find<MessageStationStand>();
        foreach (var old in Resources.FindObjectsOfTypeAll<GameObject>().Where(g => g && g.scene.IsValid() && (g.name == "STUDIO shelf" || g.name == "PhoneLine")).ToArray()) if (old) UnityEngine.Object.DestroyImmediate(old);
        var o = new GameObject("STUDIO shelf"); o.transform.SetParent(stand.transform, false);
        shelf = o.AddComponent<PhoneShelf>();
        var call = Studio.Find<InkCallPhone>();
        shelf.Build((float)Studio.Get(stand, "_topLocalY"), (Material)Studio.Get(stand, "_darkMaterial"), (Material)Studio.Get(stand, "_woodMaterial"),
            (PhoneShelfKit)Studio.Get(call, "_kit"), (float)Studio.Get(call, "_lampCandelas"));
    }

    // The mockups' voice.
    public static float Voice(float s)
    {
        float phrase = Mathf.Clamp01(4f * Mathf.Sin(s * 1.15f + .4f) + 1.6f);
        return phrase * Mathf.Clamp01(.25f + .55f * Mathf.Abs(Mathf.Sin(s * 8.3f)) * (.6f + .4f * Mathf.Sin(s * 3.1f)) + .2f * Mathf.Sin(s * 19f));
    }

    // Film(path with #, from, to, pictures a second, width, card "x,z", first number, answered, over): the call from its first ring (0 s);
    // « over »: the shelf leaves, everything back in place just before.
    public static string Film(string path, float from, float to, float rate, int width, string card, int first, float answered, float over)
    {
        try
        {
            Ready();
            float[] k = card.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            var lines = new List<PhoneShelf.Line>();
            using var lens = new Lens(width, new[] { 0f, 0f, 1600f, 900f });
            int n = 0;
            for (; from + n / rate < to - 1e-4f; n++)
            {
                float t = from + n / rate;
                if (t <= 0f || t >= over + PhoneShelfMotion.FoldSeconds) shelf.Hide();
                else
                {
                    float back = Mathf.Clamp01((t - over + .8f) / .6f);
                    lines.Clear();
                    lines.Add(new PhoneShelf.Line { share = Mathf.SmoothStep(0f, 1f, (t - answered - .35f) / .85f) * Mathf.SmoothStep(1f, 0f, back), voice = t > answered + 1.1f && back <= 0f ? Voice(t + 1.1f) : 0f, plug = new Vector3(k[0], -14.9f, k[1]), lane = -.88f, tableEdge = -10.7f });
                    shelf.Show(new PhoneShelf.View
                    {
                        pose = t < over ? PhoneShelfMotion.Opening(t) : PhoneShelfMotion.Folding(t - over),
                        lamp = Mathf.Clamp01((t - (float)PhoneShelfMotion.OutSeconds) / .12f) * (1f - Mathf.Clamp01((t - over + .12f) / .12f)),
                        ring = t < answered ? (float)PhoneBell.Level(t) : 0f,
                        lifted = Mathf.Clamp01((t - answered) / .62f) * (1f - back),
                        time = t,
                    }, lines);
                }
                lens.Take(path.Replace("#", (first + n).ToString("0000")));
            }
            return n + " pictures";
        }
        catch (Exception e) { return "ERROR " + e; }
    }

    public sealed class Lens : IDisposable
    {
        readonly GameObject holder = new GameObject("StudioCamera"); readonly Camera camera; readonly RenderTexture target, screen; readonly Texture2D image; readonly Rect part;
        public Lens(int width, float[] crop) : this(width, crop, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), 70f) { }
        public Lens(int width, float[] crop, Vector3 eye, Quaternion look, float fov)
        {
            LampAirFeature.IntoTextures = true;
            camera = holder.AddComponent<Camera>(); var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.volumeLayerMask = 1; data.requiresDepthTexture = true;
            camera.allowHDR = true; camera.cullingMask = ~(1 << 5 | 1 << 8 | 1 << 9 | 1 << 10); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.fieldOfView = fov; camera.nearClipPlane = .1f; camera.farClipPlane = 500f; camera.transform.SetPositionAndRotation(eye, look);
            target = new RenderTexture(3200, 1800, 32, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear }; camera.targetTexture = target;
            int height = Mathf.RoundToInt(width * crop[3] / crop[2] / 2f) * 2; screen = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); image = new Texture2D(width, height, TextureFormat.RGB24, false);
            part = new Rect(crop[0] / 1600f, 1f - (crop[1] + crop[3]) / 900f, crop[2] / 1600f, crop[3] / 900f);
        }
        public void Take(string path)
        {
            camera.Render(); Graphics.Blit(target, screen, part.size, part.position);
            RenderTexture.active = screen; image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0); image.Apply(); RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, image.EncodeToJPG(94));
        }
        public void Dispose()
        {
            LampAirFeature.IntoTextures = false; camera.targetTexture = null; UnityEngine.Object.DestroyImmediate(holder); UnityEngine.Object.DestroyImmediate(image);
            screen.Release(); UnityEngine.Object.DestroyImmediate(screen); target.Release(); UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
