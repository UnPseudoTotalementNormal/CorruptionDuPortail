using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FX.Letter;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// The letter burning in the studio, with the game's own classes: film(path with #, stage, from, to, every nth 60th of a second,
// crop "x,y,w,h" in 1600 x 900, output width, material settings "name=value;…")
public static class Film
{
    public static string Roll(string path, string stage, float from, float to, int every, string crop, int outWidth, string settings)
    {
        LetterBurn burn = null; GameObject envelope = null;
        try
        {
            if (GameObject.Find("STUDIO card") == null) Studio.Open(true);
            foreach (var old in Resources.FindObjectsOfTypeAll<GameObject>().Where(g => g && (g.name == "BurningLetter" || g.name == "StudioCamera")).ToArray()) if (old) UnityEngine.Object.DestroyImmediate(old);
            MeshFilter paper = Resources.FindObjectsOfTypeAll<MeshFilter>().First(m => m.gameObject.scene.IsValid() && m.name == "envelope_low");
            envelope = paper.transform.parent.gameObject; envelope.SetActive(true);
            Material M(string n) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Letter/" + n + ".mat");
            var kit = new LetterBurnKit { mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art/Models/stamp-envelope/LetterBurn.asset"), fluid = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Art/Shaders/LetterFire.compute"), paper = M("LetterPaper"), seal = M("LetterSeal"), fire = M("LetterFire"), ash = M("LetterAsh") };
            foreach (string set in settings.Split(';').Where(x => x.Contains("="))) Apply(kit, set.Split('=')[0].Trim(), set.Split('=')[1].Trim());
            var view = new LetterFlight.View(Vector3.zero, Quaternion.Euler(90, 0, 0), 70f);
            var flight = new LetterFlight((LetterStage)Enum.Parse(typeof(LetterStage), stage, true), view, paper.GetComponent<Renderer>().bounds.center, Quaternion.Euler(90, 0, 0), Studio.Find<FX.Candle.VoteCandle>().FlameHeart);
            burn = new LetterBurn(kit, flight, new LetterBurnField(new Vector2(.995f, .01f), 2f), Vector3.zero, null, true);
            envelope.SetActive(false);
            int frame = 0, saved = 0; float[] c = crop.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            using var shots = new Shots(outWidth, c);
            while (burn.Clock < to + 1e-4f && !burn.IsOver)
            {
                burn.Step(1f / 60f);
                if (burn.Clock >= from - 1e-4f && frame % every == 0) shots.Take(path.Replace("#", (saved++).ToString("0000")));
                frame++;
            }
            return saved + " pictures, ends at " + burn.Clock.ToString("0.00", CultureInfo.InvariantCulture);
        }
        catch (Exception x) { return "ERROR " + x; }
        finally { burn?.Dispose(); if (envelope) envelope.SetActive(true); }
    }

    static void Apply(LetterBurnKit kit, string name, string value)
    {
        float[] v = value.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        var f = typeof(LetterFireSim.Tuning).GetField(name); if (f != null) { f.SetValue(kit.flames, v[0]); return; }
        f = typeof(LetterBurnKit).GetField(name); if (f != null) { f.SetValue(kit, v[0]); return; }
        kit.paper = new Material(kit.paper); kit.seal = new Material(kit.seal); kit.fire = new Material(kit.fire); kit.ash = new Material(kit.ash);
        foreach (Material m in new[] { kit.paper, kit.seal, kit.fire, kit.ash }) { if (!m.HasProperty(name)) continue; if (v.Length > 1) m.SetVector(name, new Vector4(v[0], v[1], v[2], v.Length > 3 ? v[3] : 1)); else m.SetFloat(name, v[0]); }
    }

    sealed class Shots : IDisposable
    {
        readonly GameObject holder = new GameObject("StudioCamera"); readonly Camera camera; readonly RenderTexture target, screen; readonly Texture2D image; readonly Rect part;
        public Shots(int width, float[] crop)
        {
            LampAirFeature.IntoTextures = true;
            camera = holder.AddComponent<Camera>(); var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.volumeLayerMask = 1; data.requiresDepthTexture = true;
            camera.allowHDR = true; camera.cullingMask = ~(1 << 5 | 1 << 8 | 1 << 9 | 1 << 10); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.fieldOfView = 70f; camera.nearClipPlane = .1f; camera.farClipPlane = 500f; camera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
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
