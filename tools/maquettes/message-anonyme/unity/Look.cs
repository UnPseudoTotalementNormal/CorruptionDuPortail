using System;
using System.IO;
using System.Linq;
using System.Reflection;
using CorruptionDuPortail.Domain;
using FX.Letter;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Stills of the written letter in the headless editor: the scene's own LetterWriting at a given instant, drawn by a camera like the
// night's (70 degrees, from above) that sees only the AboveBlur layer, on the mockup's blurred picture. Nothing is saved.
public static class Look
{
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    static T Find<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().First(x => x.gameObject.scene.IsValid());
    static object Get(object o, string f) => o.GetType().GetField(f, Any).GetValue(o);
    static void Set(object o, string f, object v) => o.GetType().GetField(f, Any).SetValue(o, v);
    static object Call(object o, string m, params object[] a) => o.GetType().GetMethod(m, Any, null, a.Select(x => x.GetType()).ToArray(), null).Invoke(o, a);

    // moments: "o0.9" opening at 0.9 s, "w" writing, "s0.46" sending ; joined by commas, one picture each: <dir>/<moment>.png
    public static string Stills(string dir, string moments, string text, int height)
    {
        try
        {
            if (EditorSceneManager.GetActiveScene().path != "Assets/Scenes/GameScene.unity") EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            var letter = Find<LetterWriting>();
            var field = (LetterField)Get(letter, "_field");
            var stage = (RectTransform)Get(letter, "_stage");
            Set(letter, "_canvas", stage.GetComponentInParent<Canvas>(true).rootCanvas);
            stage.gameObject.SetActive(true);
            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>().Where(t => t && t.name == "WrittenLetter" && t.parent == null)) UnityEngine.Object.DestroyImmediate(t.gameObject);
            Set(letter, "_root", null); // a recompilation keeps half of it
            Call(letter, "Build");
            field.SetTextWithoutNotify(text.Replace('|', '\n'));
            foreach (TMP_Text t in stage.GetComponentsInChildren<TMP_Text>(true)) t.ForceMeshUpdate(true);
            float size = (float)Call(letter, "SizeFor", field.text);
            field.textComponent.fontSize = size;
            field.textComponent.text = field.text + "\u200B";
            field.textComponent.ForceMeshUpdate(true);
            var root = (Transform)Get(letter, "_root");
            root.gameObject.SetActive(true);
            var holder = new GameObject("LookCamera");
            Camera camera = holder.AddComponent<Camera>();
            var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            camera.cullingMask = 1 << LayerMask.NameToLayer("AboveBlur"); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            camera.fieldOfView = 70f; camera.nearClipPlane = .3f; camera.transform.SetPositionAndRotation(new Vector3(0, 3.7f, -1.6f), Quaternion.Euler(90, 0, 0));
            int width = height * 16 / 9;
            Set(letter, "_inkScale", LetterInk.PixelsPerUnit(height));
            var ink = (LetterInk)Get(letter, "_ink");
            TMP_Text shown = field.text.Length == 0 ? (TMP_Text)field.placeholder : field.textComponent;
            shown.ForceMeshUpdate(true);
            ink.Draw((RectTransform)Get(letter, "_sheetArea"), shown, LetterInk.PixelsPerUnit(height));
            ((Material)Get(letter, "_page")).SetTexture("_Ink", ink.Page);
            Directory.CreateDirectory(dir);
            foreach (string moment in moments.Split(','))
            {
                float at = moment.Length > 1 ? float.Parse(moment.Substring(1), System.Globalization.CultureInfo.InvariantCulture) : 0f;
                LetterWritingFrame frame = moment[0] == 'o' ? LetterWritingTimeline.Opening(at) : moment[0] == 's' ? LetterWritingTimeline.Sending(at) : LetterWritingTimeline.Writing;
                Put(letter, camera, frame);
                Shot(camera, Path.Combine(dir, moment + ".png"), width, height);
            }
            File.WriteAllBytes(Path.Combine(dir, "ink.png"), Read((RenderTexture)ink.Page));
            UnityEngine.Object.DestroyImmediate(holder);
            root.gameObject.SetActive(false); stage.gameObject.SetActive(false);
            return $"size {size}, lines {field.textComponent.textInfo.lineCount}, ink {ink.Page.width}x{ink.Page.height}";
        }
        catch (Exception e) { return "ERROR " + e; }
    }

    static void Put(LetterWriting letter, Camera camera, LetterWritingFrame frame)
    {
        var view = new LetterStageView(camera);
        var root = (Transform)Get(letter, "_root");
        var envelope = (LetterEnvelope)Get(letter, "_envelope"); var sheet = (LetterSheet)Get(letter, "_sheet");
        view.Hold(root);
        var table = new LetterStagePose { at = new Vector3(-592, -167, 0), turn = Quaternion.identity, pixels = 39f / LetterFlight.Size.y };
        var candle = new LetterStagePose { at = new Vector3(143, -196, 0), turn = Quaternion.Euler(0, 0, 15.3f), pixels = 82f / LetterFlight.Size.y };
        var front = new LetterStagePose { at = new Vector3(0, 450f - (float)frame.EnvelopeY, 0), turn = Quaternion.identity, pixels = 390f / LetterFlight.Size.y };
        float way = frame.Candle > 0 ? (float)frame.Candle : (float)frame.Front, over = Mathf.Sin(Mathf.PI * way);
        LetterStagePose pose = frame.Candle > 0 ? LetterStagePose.Lerp(front, candle, way) : LetterStagePose.Lerp(table, front, way);
        pose.at.y += (frame.Candle > 0 ? 40 : 60) * over; pose.turn *= Quaternion.Euler(25.8f * over, -20f * over, 0);
        envelope.Root.localPosition = pose.at; envelope.Root.localRotation = pose.turn; envelope.Root.localScale = Vector3.one * pose.pixels;
        envelope.SetFlap((float)frame.Flap);
        float top = 450f - (float)frame.SheetY;
        sheet.Root.gameObject.SetActive(frame.SheetSeen); sheet.Root.localPosition = new Vector3(0, top, 2.5f); sheet.SetFold((float)frame.Fold);
        ((Material)Get(letter, "_around")).SetFloat("_Level", (float)frame.Veil);
        typeof(LetterWriting).GetMethod("Light", Any).Invoke(letter, new object[] { frame, top, 0f });
    }

    static void Shot(Camera camera, string path, int width, int height)
    {
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
        camera.targetTexture = target; camera.Render(); camera.targetTexture = null;
        File.WriteAllBytes(path, Read(target));
        target.Release(); UnityEngine.Object.DestroyImmediate(target);
    }

    static byte[] Read(RenderTexture target)
    {
        RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply();
        RenderTexture.active = null;
        byte[] png = image.EncodeToPNG(); UnityEngine.Object.DestroyImmediate(image);
        return png;
    }
}
