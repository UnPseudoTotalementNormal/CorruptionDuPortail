using System;
using System.Collections.Generic;
using System.Linq;
using Avatars;
using FX.Letter;
using GameLogic;
using TMPro;
using UI;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

// Installs the written letter in GameScene: its font, its three materials, the screen's part under SendMessagePanel (the old black
// panel goes) and every reference. Run once (run.sh Install.All), then again after a change of layout: it starts from nothing.
public static class Install
{
    const string Font = "Assets/UI/Fonts/LaBelleAurore/", Papers = "Assets/Art/Models/stamp-envelope/", Mats = "Assets/Art/Materials/Letter/";

    public static string All()
    {
        try { return Textures() + " | " + FontAsset() + " | " + Materials() + " | " + Scene(); }
        catch (Exception e) { return "ERROR " + e; }
    }

    static string Textures()
    {
        foreach (string name in new[] { "LetterEnvelopePlain", "LetterSheet" })
        {
            var t = (TextureImporter)AssetImporter.GetAtPath(Papers + name + ".png");
            t.textureType = TextureImporterType.Default; t.sRGBTexture = true; t.mipmapEnabled = true; t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear; t.anisoLevel = 4; t.maxTextureSize = 2048; t.npotScale = TextureImporterNPOTScale.None;
            t.textureCompression = TextureImporterCompression.CompressedHQ; t.alphaSource = TextureImporterAlphaSource.None;
            t.SaveAndReimport();
        }
        return "textures";
    }

    static string FontAsset()
    {
        string path = Font + "LaBelleAurore SDF.asset";
        var old = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (old != null)
        {
            old.ClearFontAssetData(true); // the letters met while trying it are not the font's: it finds them again in the game
            EditorUtility.SetDirty(old); AssetDatabase.SaveAssets();
            return "font kept";
        }
        var ttf = AssetDatabase.LoadAssetAtPath<Font>(Font + "LaBelleAurore-Regular.ttf");
        TMP_FontAsset made = TMP_FontAsset.CreateFontAsset(ttf, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        made.name = "LaBelleAurore SDF";
        AssetDatabase.CreateAsset(made, path);
        made.atlasTexture.name = "LaBelleAurore SDF Atlas"; made.material.name = "LaBelleAurore SDF Material";
        AssetDatabase.AddObjectToAsset(made.atlasTexture, made);
        AssetDatabase.AddObjectToAsset(made.material, made);
        // A letter this hand never wrote (Cyrillic, a symbol) is lent by the game's other font.
        made.fallbackFontAssetTable = new List<TMP_FontAsset> { AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Fonts/EBGaramond/EBGaramond SDF.asset") };
        made.material.SetFloat("_FaceDilate", 0.12f);
        EditorUtility.SetDirty(made); EditorUtility.SetDirty(made.material);
        AssetDatabase.SaveAssets();
        return "font made, line " + made.faceInfo.lineHeight + " / " + made.faceInfo.pointSize + ", ascent " + made.faceInfo.ascentLine;
    }

    static Material Made(string name)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(Mats + name + ".mat");
        if (m == null) { m = new Material(Shader.Find("Corruption/Letter Stage")); AssetDatabase.CreateAsset(m, Mats + name + ".mat"); }
        m.shader = Shader.Find("Corruption/Letter Stage");
        return m;
    }

    static Material Dark()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(Mats + "LetterStageDark.mat");
        if (m == null) { m = new Material(Shader.Find("Corruption/Letter Veil")); AssetDatabase.CreateAsset(m, Mats + "LetterStageDark.mat"); }
        return m;
    }

    static Color Hex(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1f);

    static string Materials()
    {
        Material e = Made("LetterStageEnvelope"), w = Made("LetterStageWax"), s = Made("LetterStageSheet");
        e.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Papers + "LetterEnvelopePlain.png"));
        e.SetColor("_BaseColor", Hex(0xf2f4ea)); e.SetColor("_BackColor", Hex(0xcfc6ae)); e.SetFloat("_Lip", 1f);
        w.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Papers + "pict_BaseColor.png"));
        w.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Papers + "pict_Normal.png"));
        w.SetFloat("_Bump", 1f); w.SetFloat("_Gloss", 0.35f); w.SetFloat("_Cull", 2f);
        s.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Papers + "LetterSheet.png"));
        foreach (Material m in new[] { e, w, s }) EditorUtility.SetDirty(m);
        Dark();
        AssetDatabase.SaveAssets();
        return "materials";
    }

    static T Find<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().First(x => x.gameObject.scene.IsValid());

    static RectTransform Child(string name, Transform parent, float x, float y, float w, float h, params Type[] parts)
    {
        var go = new GameObject(name, parts.Prepend(typeof(RectTransform)).ToArray()) { layer = 5 };
        var r = (RectTransform)go.transform; r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
        r.anchoredPosition = new Vector2(x + w / 2 - 800, 450 - y - h / 2); r.sizeDelta = new Vector2(w, h); // from the mockup's top left corner
        return r;
    }

    static void Fill(RectTransform r, float left, float top, float right, float bottom)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(-right, -top);
    }

    static TextMeshProUGUI Words(RectTransform r, TMP_FontAsset font, float size, Color color)
    {
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font; t.fontSize = size; t.color = color; t.raycastTarget = false; t.richText = false;
        t.alignment = TextAlignmentOptions.TopLeft; t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Overflow;
        t.lineSpacing = (1.24f - font.faceInfo.lineHeight / font.faceInfo.pointSize) * 100f;
        return t;
    }

    static string Scene()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
        var panel = Find<SendMessagePanel>();
        for (int i = panel.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(panel.transform.GetChild(i).gameObject);
        var letter = panel.GetComponent<LetterWriting>() ?? panel.gameObject.AddComponent<LetterWriting>();
        if (letter == null) letter = panel.gameObject.AddComponent<LetterWriting>();
        var screen = panel.GetComponent<CanvasGroup>();
        screen.alpha = 1f; screen.interactable = true; screen.blocksRaycasts = false;

        var hand = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Font + "LaBelleAurore SDF.asset");
        var skip = Find<Board.UI.SkipButton>();
        var plankImage = skip.GetComponentsInChildren<Image>(true).First();
        var plankWords = skip.GetComponentInChildren<TMP_Text>(true);

        // Everything on it is at the mockup's pixels, 1600 x 900.
        var stage = new GameObject("Stage", typeof(RectTransform)) { layer = 5 }.GetComponent<RectTransform>();
        stage.SetParent(panel.transform, false);
        stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(.5f, .5f); stage.sizeDelta = new Vector2(1600, 900); stage.anchoredPosition = Vector2.zero;

        var stop = Child("ClickStop", stage, -1600, -900, 4800, 2700, typeof(CanvasRenderer), typeof(Image));
        stop.GetComponent<Image>().color = Color.clear;

        var sheet = Child("Sheet", stage, 490, 105, 620, 450, typeof(CanvasRenderer), typeof(Image));
        var hit = sheet.GetComponent<Image>(); hit.color = Color.clear;
        var field = sheet.gameObject.AddComponent<LetterField>();
        var area = Child("TextArea", sheet, 0, 0, 10, 10); Fill(area, 40, 24, 40, 24);
        Color ink = Color.white;
        float down = 6f; // the first line where the mockup writes it: this hand rises high above its line
        var invite = Child("Placeholder", area, 0, 0, 10, 10); Fill(invite, 6, down, 6, 0);
        var text = Child("Text", area, 0, 0, 10, 10); Fill(text, 6, down, 6, 0);
        var measure = Child("Measure", sheet, 0, 0, 10, 10); Fill(measure, 46, 46, 46, 0);
        TextMeshProUGUI inviteWords = Words(invite, hand, 53, new Color(1, 1, 1, .6f)), words = Words(text, hand, 62, ink), measured = Words(measure, hand, 62, ink);
        var cursor = Child("Cursor", area, 0, 0, 3, 57, typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>(); cursor.color = Hex(0x5a1d12); cursor.raycastTarget = false; cursor.enabled = false;
        inviteWords.text = "Écrivez votre message anonyme…";
        // The letters are drawn in the paper (LetterInk): these only feed it.
        foreach (RectTransform r in new[] { invite, text, measure }) { var g = r.gameObject.AddComponent<CanvasGroup>(); g.alpha = 0; g.blocksRaycasts = false; g.interactable = false; }
        invite.gameObject.AddComponent<Localization.LocalizedLabel>();
        field.targetGraphic = hit; field.transition = Selectable.Transition.None; field.navigation = new Navigation { mode = Navigation.Mode.None };
        field.textViewport = area; field.textComponent = words; field.placeholder = inviteWords; field.fontAsset = hand;
        field.lineType = TMP_InputField.LineType.MultiLineNewline; field.richText = false; field.characterLimit = 0;
        field.onFocusSelectAll = false; field.resetOnDeActivation = false; field.restoreOriginalTextOnEscape = false; field.isRichTextEditingAllowed = false;
        field.customCaretColor = true; field.caretColor = Color.clear; field.caretWidth = 1; field.caretBlinkRate = .85f; field.selectionColor = new Color(.45f, .25f, .08f, .28f);
        field.scrollSensitivity = 0f; field.text = string.Empty;
        words.fontSize = 62; inviteWords.fontSize = 53;

        var send = Child("SendButton", stage, 1286 - 107, 800 - 35.5f, 214, 71, typeof(CanvasRenderer), typeof(CanvasGroup), typeof(Image));
        var plank = send.GetComponent<Image>(); plank.sprite = plankImage.sprite; plank.color = plankImage.color; plank.type = plankImage.type; plank.preserveAspect = false;
        var button = send.gameObject.AddComponent<CustomButton>();
        // The same sounds and colours as « Fin de tour ».
        SerializedObject from = new SerializedObject(skip.GetComponent<CustomButton>()), to = new SerializedObject(button);
        foreach (string p in new[] { "hoverColor", "disabledColor", "clickSound", "hoverSound", "unHoverSound" }) to.CopyFromSerializedProperty(from.FindProperty(p));
        to.FindProperty("panelImage").objectReferenceValue = plank; to.ApplyModifiedPropertiesWithoutUndo();
        var label = Child("Text (TMP)", send, 0, 0, 10, 10); Fill(label, 0, 0, 0, 0);
        var labelWords = label.gameObject.AddComponent<TextMeshProUGUI>();
        labelWords.font = plankWords.font; labelWords.fontSharedMaterial = plankWords.fontSharedMaterial; labelWords.color = plankWords.color; labelWords.fontSize = 31;
        labelWords.alignment = TextAlignmentOptions.Center; labelWords.raycastTarget = false; labelWords.text = "Envoyer";
        label.gameObject.AddComponent<Localization.LocalizedLabel>();

        var frost = Resources.FindObjectsOfTypeAll<CanvasGroup>().First(c => c.name == "FrostCanvas" && c.gameObject.scene.IsValid());
        Wire(letter, "_gameManager", Find<GameManager>()); Wire(letter, "_arbiter", Find<AvatarCameraArbiter>()); Wire(letter, "_sendOff", Find<LetterSendOff>()); Wire(letter, "_frost", frost);
        Wire(letter, "_stage", stage); Wire(letter, "_screen", screen); Wire(letter, "_controls", send.GetComponent<CanvasGroup>()); Wire(letter, "_sendButton", button);
        Wire(letter, "_field", field); Wire(letter, "_sheetArea", sheet); Wire(letter, "_measure", measured); Wire(letter, "_cursor", cursor);
        Wire(letter, "_envelopePaper", Made("LetterStageEnvelope")); Wire(letter, "_wax", Made("LetterStageWax")); Wire(letter, "_sheetPaper", Made("LetterStageSheet")); Wire(letter, "_dark", Dark());
        Wire(letter, "_burningLetter", AssetDatabase.LoadAssetAtPath<Mesh>(Papers + "LetterBurn.asset"));
        Wire(panel, "letter", letter);
        Wire(Find<UI.KeyHints.KeyHintsHud>(), "_letter", letter);
        stage.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        return "scene saved " + EditorSceneManager.SaveScene(scene);
    }

    static void Wire(UnityEngine.Object on, string field, UnityEngine.Object value)
    {
        var s = new SerializedObject(on); SerializedProperty p = s.FindProperty(field);
        if (p == null) throw new Exception(on.name + "." + field + " not found");
        if (value == null) throw new Exception(on.name + "." + field + ": nothing to wire");
        p.objectReferenceValue = value; s.ApplyModifiedPropertiesWithoutUndo();
        if (new SerializedObject(on).FindProperty(field).objectReferenceValue != value) throw new Exception(field + " not kept");
    }
}
