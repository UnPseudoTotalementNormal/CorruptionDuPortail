using System.Collections.Generic;
using Diagnostics.Logs;
using UnityEngine;
using UnityEngine.UIElements;

namespace UI.RoleBook
{
    /// <summary>
    /// The two faces of one sheet of the book, drawn once into a texture by a panel of their own. The strips of a turning
    /// sheet then show pieces of that image instead of forty live copies of a page (words laid out one by one): those cost
    /// a fifth of a second before the first image, half of the quick opening they were made for.
    ///
    /// Created in a frame's Update, drawn at that frame's end: <see cref="Freeze"/> it from the next one, <see
    /// cref="Dispose"/> it once its sheet has landed.
    /// </summary>
    internal sealed class RoleBookPagePrint
    {
        private readonly Vector2 _faceSize;
        private GameObject _host;
        private PanelSettings _panel;
        private RenderTexture _texture;

        /// <param name="book">An element of the book: its style sheets and its scale on screen are the print's.</param>
        /// <param name="source">The book's panel settings (theme, text).</param>
        /// <param name="recto">The full page copy on the side the sheet leaves.</param>
        /// <param name="verso">The one on the side it lands.</param>
        /// <param name="faceSize">The size of each, in the book's units.</param>
        public RoleBookPagePrint(VisualElement book, PanelSettings source, VisualElement recto, VisualElement verso, Vector2 faceSize)
        {
            _faceSize = faceSize;
            float scale = Mathf.Max(0.1f, book.scaledPixelsPerPoint);
            int width = Mathf.CeilToInt(2f * faceSize.x * scale), height = Mathf.CeilToInt(faceSize.y * scale);
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "RT_RoleBookPagePrint" };
            _texture.Create();

            _panel = Object.Instantiate(source);
            _panel.name = source.name + " (role book page print)";
            _panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panel.scale = scale;
            _panel.clearColor = true;
            _panel.colorClearValue = Color.clear;
            _panel.targetTexture = _texture;
            _panel.SetScreenToPanelSpaceFunction(_ => new Vector2(float.NaN, float.NaN)); // never under the pointer

            _host = new GameObject("RoleBookPagePrint");
            var document = _host.AddComponent<UIDocument>();
            document.panelSettings = _panel;
            VisualElement root = document.rootVisualElement;
            if (root == null)
            {
                GameLog.Warn("ui", "ui.rolebook.print.no-root");
                return;
            }
            // The book's own sheets, outermost first; the theme comes with the panel settings.
            var owners = new List<VisualElement>();
            for (VisualElement e = book; e.parent != null; e = e.parent) owners.Insert(0, e);
            foreach (VisualElement owner in owners)
                for (var i = 0; i < owner.styleSheets.count; i++) root.styleSheets.Add(owner.styleSheets[i]);

            root.pickingMode = PickingMode.Ignore;
            recto.style.left = 0f;
            verso.style.left = faceSize.x;
            root.Add(recto);
            root.Add(verso);
        }

        /// <summary>One face, whole: placed by its left edge like the live copy it stands for.</summary>
        public VisualElement Face(bool verso)
        {
            var face = new VisualElement { pickingMode = PickingMode.Ignore };
            face.style.position = Position.Absolute;
            face.style.top = 0f;
            face.style.width = 2f * _faceSize.x;
            face.style.height = _faceSize.y;
            face.style.marginLeft = verso ? -_faceSize.x : 0f;
            face.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_texture));
            face.style.backgroundSize = new BackgroundSize(Length.Percent(100f), Length.Percent(100f));
            return face;
        }

        /// <summary>Drawn: its panel goes, the image stays.</summary>
        public void Freeze()
        {
            if (_panel != null) _panel.targetTexture = null;
            Destroy(_host);
            Destroy(_panel);
            _host = null;
            _panel = null;
        }

        public void Dispose()
        {
            Freeze();
            if (_texture == null) return;
            _texture.Release();
            Destroy(_texture);
            _texture = null;
        }

        // At the frame's end in play, at once in the editor's tests.
        private static void Destroy(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }
    }
}
