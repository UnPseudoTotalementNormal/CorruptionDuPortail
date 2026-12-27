using NUnit.Framework;
using Presentation;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Tests.Editor
{
    /// <summary>
    /// The day counters' shadow (Poyo, 2026-12-23: two opaque black boxes on the lit floor): it follows the icon and the
    /// number, the room stays visible between and around them, and it is baked again when the number changes. It is the
    /// cards' own shadow (Poyo, 2026-12-26: « faut que ce soit les mêmes ombres que les cartes »).
    /// </summary>
    [Category("Rendering")]
    public class ShapeShadowTests
    {
        private const string ShaderPath = "Assets/Shaders/UIShapeShadowBake.shader";
        private const string FontPath = "Assets/UI/Fonts/EBGaramond/EBGaramond-Regular.ttf";
        private const float UnitsPerPixel = 104.5f / 55f; // a counter in its place in the day's row

        private GameObject _canvas;
        private RectTransform _counter;
        private Image _icon;
        private TextMeshProUGUI _number;
        private Texture2D _disc;
        private Sprite _sprite;
        private TMP_FontAsset _font;
        private ShapeShadow _shadow;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            _canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            _canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            _counter = Child("Counter", _canvas.transform, Vector2.zero, new Vector2(200f, 104.5f));

            _disc = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                bool inside = new Vector2(x - 31.5f, y - 31.5f).magnitude < 30f;
                _disc.SetPixel(x, y, inside ? Color.white : Color.clear);
            }
            _disc.Apply();
            _sprite = Sprite.Create(_disc, new Rect(0, 0, 64, 64), Vector2.one / 2f);
            _icon = Child("Icon", _counter, new Vector2(-52f, 0f), new Vector2(84f, 84f)).gameObject.AddComponent<Image>();
            _icon.sprite = _sprite;
            _number = Child("Text", _counter, new Vector2(48f, -2f), new Vector2(104f, 90f)).gameObject.AddComponent<TextMeshProUGUI>();
            // A font asset of its own, in memory: the game's is dynamic, drawing digits here would write them into its file.
            _font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(FontPath));
            _number.font = _font;
            _number.fontSize = 66f;
            _number.alignment = TextAlignmentOptions.Left;
            _number.text = "0";

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            Assert.That(shader, Is.Not.Null, ShaderPath);
            _shadow = new ShapeShadow(_counter, new Graphic[] { _icon, _number }, shader, UnitsPerPixel);
        }

        [TearDown]
        public void TearDown()
        {
            _shadow?.Dispose();
            _shadow = null;
            if (_canvas != null) Object.DestroyImmediate(_canvas);
            if (_font != null)
            {
                foreach (Texture2D atlas in _font.atlasTextures) if (atlas != null) Object.DestroyImmediate(atlas);
                Object.DestroyImmediate(_font.material);
                Object.DestroyImmediate(_font);
            }
            if (_sprite != null) Object.DestroyImmediate(_sprite);
            if (_disc != null) Object.DestroyImmediate(_disc);
        }

        [Test]
        public void Shadow_FollowsTheShape_AndLetsTheRoomThrough()
        {
            Color32[] pixels = Bake(out int width, out int height);

            Assert.That(At(pixels, width, height, _icon.rectTransform.localPosition), Is.GreaterThan(0.85f), "behind the icon, as behind a card");
            float number = At(pixels, width, height, new Vector2(4f, -14f));
            Assert.That(number, Is.GreaterThan(0.6f), "around the number: dark enough to read it");
            // The box used to be opaque black up to its corners.
            foreach (Vector2 corner in new[] { new Vector2(98f, 50f), new Vector2(98f, -50f) })
            {
                Assert.That(At(pixels, width, height, corner), Is.LessThan(0.35f), $"the empty corner of the box {corner}");
            }
            float above = At(pixels, width, height, new Vector2(-52f, 62f)), below = At(pixels, width, height, new Vector2(-52f, -62f));
            Assert.That(below, Is.EqualTo(above).Within(0.05f), "no direction, like the cards'");
        }

        [Test]
        public void Shadow_OfABox_IsAsStrongAsACards([Values(1f, 5f, 12f)] float pixelsAway)
        {
            _number.enabled = false;
            _icon.sprite = null; // a plain box, as a card
            _icon.rectTransform.anchoredPosition = Vector2.zero;
            _icon.rectTransform.sizeDelta = new Vector2(200f, 104.5f);
            Color32[] pixels = Bake(out int width, out int height);

            float clear = 1f;
            foreach (var layer in DayRowShadows.Layers)
            {
                // SoftShadowGraphic's steps: the distance from the grown edge, in blur radii.
                float steps = Mathf.Clamp((pixelsAway - DayRowShadows.Grow) / layer.blur, -1f, 1f) * 2f + 2f;
                float[] strength = { 0.977f, 0.841f, 0.5f, 0.159f, 0f };
                int step = Mathf.Min((int)steps, 3);
                clear *= 1f - layer.alpha * Mathf.Lerp(strength[step], strength[step + 1], steps - step);
            }
            Color32 seen = pixels[Index(width, height, new Vector2(100f + pixelsAway * UnitsPerPixel, 0f))];
            Assert.That(seen.a / 255f, Is.EqualTo(1f - clear).Within(0.06f));
        }

        [Test]
        public void Shadow_FadesToNothing_BeforeItsTextureEnds()
        {
            Color32[] pixels = Bake(out int width, out int height);
            int strongest = 0;
            for (int x = 0; x < width; x++) strongest = Mathf.Max(strongest, pixels[x].a, pixels[(height - 1) * width + x].a);
            for (int y = 0; y < height; y++) strongest = Mathf.Max(strongest, pixels[y * width].a, pixels[y * width + width - 1].a);
            Assert.That(strongest, Is.LessThanOrEqualTo(6), "a visible edge would draw the box again");
        }

        [Test]
        public void Shadow_IsBakedAgain_OnlyWhenTheNumberChanges()
        {
            Color32[] before = Bake(out int width, out int height);
            Assert.That(_shadow.Refresh(), Is.False, "nothing changed");

            _number.text = "4/6";
            Color32[] after = Bake(out _, out _);
            var end = new Vector2(80f, -10f); // where only "4/6" reaches
            Assert.That(At(after, width, height, end), Is.GreaterThan(At(before, width, height, end) + 0.1f));
            // Thin digits get a dark ground too, not only the icon, and it goes away as fast as around a card.
            float right = _number.rectTransform.localPosition.x + _number.textBounds.max.x;
            Assert.That(At(after, width, height, new Vector2(right, -6f)), Is.GreaterThan(0.3f), "against the last digit");
            Assert.That(At(after, width, height, new Vector2(right + 20f * UnitsPerPixel, -6f)), Is.LessThan(0.1f), "20 pixels away");
        }

        private Color32[] Bake(out int width, out int height)
        {
            Canvas.ForceUpdateCanvases();
            Assert.That(_shadow.Refresh(), Is.False, "the changed graphic's mesh is built at the end of the frame");
            Canvas.ForceUpdateCanvases();
            Assert.That(_shadow.Refresh(), Is.True);
            var texture = (RenderTexture)_shadow.Texture;
            width = texture.width;
            height = texture.height;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            Color32[] pixels = copy.GetPixels32();
            Object.DestroyImmediate(copy);
            return pixels;
        }

        // The shadow's strength at a point of the counter, as the eye sees it (the alpha is made for linear light).
        private float At(Color32[] pixels, int width, int height, Vector2 point)
        {
            float alpha = pixels[Index(width, height, point)].a / 255f;
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f - Mathf.Pow(1f - alpha, 1f / 2.2f) : alpha;
        }

        private int Index(int width, int height, Vector2 point)
        {
            Rect region = _shadow.Region;
            int x = Mathf.Clamp((int)((point.x - region.xMin) / region.width * width), 0, width - 1);
            int y = Mathf.Clamp((int)((point.y - region.yMin) / region.height * height), 0, height - 1);
            return y * width + x;
        }

        private static RectTransform Child(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }
    }
}
