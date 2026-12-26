using System.Collections.Generic;
using Diagnostics.Logs;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.UIElements;

namespace UI.RoleCard
{
    /// <summary>
    /// Puts the night role sheet at the back of the screen, in front of nothing (Poyo, 2026-12-16: « elle est devant rien
    /// normalement »). A screen-space UI Toolkit panel is drawn after every camera, so the sheet sat over the selection
    /// blur, over the cards to pick above it and over the tablet. Its panel is rendered into a RenderTexture shown by the
    /// scene camera itself, on the ScreenUI layer (<see cref="Presentation.ScreenUiLayer"/>: after the 3D world, flames
    /// and halos included) and first of that layer: the blur captures it (blurred like the table), and the cards, the
    /// tablet, the pause menu and every interface draw over it.
    ///
    /// The mouse follows the picture: the sheet takes a pointer only where nothing is drawn over it (no blur up, no pause,
    /// no canvas or other panel under the pointer). Plain class (lane B), created by <see cref="NightRoleSheetController"/>.
    /// </summary>
    public sealed class NightRoleSheetBackdrop
    {
        /// <summary>First of the ScreenUI layer (the cork of the day is at -2, the cards at -1 and above).</summary>
        public const int CanvasSortingOrder = -32000;

        /// <summary>The panel's own order: below every screen panel and overlay canvas for the event system too.</summary>
        public const int PanelSortingOrder = -1000;

        private readonly UIDocument _document;
        private readonly Camera _camera;
        private readonly Shader _shader;
        private readonly CanvasGroup _frost;

        private PanelSettings _sourcePanel;
        private PanelSettings _runtimePanel;
        private RenderTexture _rt;
        private GameObject _canvasObject;
        private RawImage _image;
        private Material _material;

        private readonly List<RaycastResult> _hits = new();
        private PointerEventData _pointer;
        private bool _checking;
        private int _cacheFrame = -1;
        private Vector2 _cachePosition;
        private string _cacheReason;
        private string _loggedReason;
        private string _lastReason;
        private string _cover;
        private float _loggedAt = float.NegativeInfinity;
        private int _changes;

        public NightRoleSheetBackdrop(UIDocument document, Camera camera, Shader shader, CanvasGroup frost)
        {
            _document = document;
            _camera = camera;
            _shader = shader;
            _frost = frost;
        }

        /// <summary>True once the sheet is drawn through the scene camera.</summary>
        public bool IsInstalled => _runtimePanel != null;

        /// <summary>The canvas that shows the sheet (autoplay checks).</summary>
        public Canvas Canvas => _canvasObject != null ? _canvasObject.GetComponent<Canvas>() : null;

        /// <summary>The panel's texture (autoplay checks).</summary>
        public RenderTexture Texture => _rt;

        public void Install()
        {
            if (IsInstalled) return;
            if (_document == null || _camera == null || _shader == null)
            {
                GameLog.Warn("ui", "ui.nightrole.backdrop.unwired", "document", _document != null, "camera", _camera != null,
                    "shader", _shader != null);
                return;
            }
            _sourcePanel = _document.panelSettings;
            if (_sourcePanel == null)
            {
                GameLog.Warn("ui", "ui.nightrole.backdrop.unwired", "panel", false);
                return;
            }

            // A clone: the shared screen panel (role card, book, emote wheel…) stays on top of everything.
            _runtimePanel = Object.Instantiate(_sourcePanel);
            _runtimePanel.name = _sourcePanel.name + " (night role sheet)";
            _runtimePanel.sortingOrder = PanelSortingOrder;
            _runtimePanel.clearColor = true;
            _runtimePanel.colorClearValue = Color.clear;
            CreateTexture();
            _runtimePanel.SetScreenToPanelSpaceFunction(ScreenToPanel);
            _document.panelSettings = _runtimePanel;

            _canvasObject = new GameObject("NightRoleSheetBackdrop");
            int screenLayer = Presentation.ScreenUiLayer.Index;
            if (screenLayer < 0) GameLog.Warn("ui", "ui.nightrole.backdrop.no-layer", "layer", Presentation.ScreenUiLayer.Name);
            _canvasObject.layer = screenLayer >= 0 ? screenLayer : _document.gameObject.layer;
            var canvas = _canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            // Right past the near plane: no table, cat or candle stands in front of it.
            canvas.planeDistance = _camera.nearClipPlane + 0.02f;
            canvas.sortingOrder = CanvasSortingOrder;

            var imageObject = new GameObject("Sheet", typeof(RectTransform));
            imageObject.layer = _canvasObject.layer;
            imageObject.transform.SetParent(_canvasObject.transform, false);
            var rect = (RectTransform)imageObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            _material = new Material(_shader) { name = "NightRoleSheet (premultiplied)" };
            _image = imageObject.AddComponent<RawImage>();
            _image.material = _material;
            _image.raycastTarget = false;
            _image.texture = _rt;

            GameLog.Info("ui", "ui.nightrole.backdrop.install", "width", _rt.width, "height", _rt.height,
                "canvasOrder", CanvasSortingOrder, "layer", _canvasObject.layer, "camera", _camera.name);
        }

        /// <summary>Follows the window's size (the panel lays out at the texture's size).</summary>
        public void Tick()
        {
            if (!IsInstalled || _rt == null) return;
            if (_rt.width == Screen.width && _rt.height == Screen.height) return;
            int oldWidth = _rt.width, oldHeight = _rt.height;
            ReleaseTexture();
            CreateTexture();
            if (_image != null) _image.texture = _rt;
            GameLog.Info("ui", "ui.nightrole.backdrop.resize", "from", $"{oldWidth}x{oldHeight}", "to", $"{_rt.width}x{_rt.height}");
        }

        public void Uninstall()
        {
            if (!IsInstalled) return;
            _runtimePanel.SetScreenToPanelSpaceFunction(null);
            _runtimePanel.targetTexture = null;
            if (_document != null && _sourcePanel != null) _document.panelSettings = _sourcePanel;
            ReleaseTexture();
            Dispose(_canvasObject);
            Dispose(_material);
            Dispose(_runtimePanel);
            _runtimePanel = null;
            _canvasObject = null;
            _image = null;
            _material = null;
            GameLog.Info("ui", "ui.nightrole.backdrop.uninstall");
        }

        private void CreateTexture()
        {
            int width = Mathf.Max(1, Screen.width), height = Mathf.Max(1, Screen.height);
            _rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "RT_NightRoleSheet" };
            _rt.Create();
            _runtimePanel.targetTexture = _rt;
        }

        private void ReleaseTexture()
        {
            if (_rt == null) return;
            if (_runtimePanel != null) _runtimePanel.targetTexture = null;
            _rt.Release();
            Dispose(_rt);
            _rt = null;
        }

        // Destroy in play, at once in the editor's tests.
        private static void Dispose(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }

        // UI Toolkit hands a top-left screen position; the texture is the screen's size, so the panel point is the same
        // point. Nowhere (NaN) while something is drawn over the sheet there.
        private Vector2 ScreenToPanel(Vector2 screenTopLeft)
        {
            var nowhere = new Vector2(float.NaN, float.NaN);
            if (_rt == null) return nowhere;
            if (BlockedReason(screenTopLeft) != null) return nowhere;
            return new Vector2(screenTopLeft.x * _rt.width / Mathf.Max(1, Screen.width),
                screenTopLeft.y * _rt.height / Mathf.Max(1, Screen.height));
        }

        // The scene camera draws it, and not on the ScreenUI layer: it is in the world, under the sheet.
        private bool IsDrawnWithTheWorld(RaycastResult hit) =>
            hit.module.eventCamera != null && hit.gameObject != null && hit.gameObject.layer != Presentation.ScreenUiLayer.Index
            && (_camera.cullingMask & (1 << hit.gameObject.layer)) != 0;

        /// <summary>What covered the sheet at the last point asked, null when nothing did (autoplay checks).</summary>
        public string LastCover => _cacheReason == null ? null : _cover ?? _cacheReason;

        /// <summary>
        /// What is drawn over the sheet at this top-left screen point, null when nothing is: the blur, the pause menu, a
        /// canvas or another panel that takes the pointer there (cards, tablet, buttons).
        /// </summary>
        public string BlockedReason(Vector2 screenTopLeft)
        {
            // The event system's own raycast below asks this panel again: it answers "nowhere" while checking.
            if (_checking) return "self";
            if (_cacheFrame == Time.frameCount && _cachePosition == screenTopLeft) return _cacheReason;

            string reason = null;
            _cover = null;
            if (UI.KeyHints.PauseMenuInput.GamePaused) reason = "paused";
            else if (_frost != null && _frost.alpha > 0.01f) reason = "blur";
            else
            {
                EventSystem events = EventSystem.current;
                if (events != null)
                {
                    _pointer ??= new PointerEventData(events);
                    _pointer.position = new Vector2(screenTopLeft.x, Screen.height - screenTopLeft.y);
                    _hits.Clear();
                    _checking = true;
                    try { events.RaycastAll(_pointer, _hits); }
                    finally { _checking = false; }
                    foreach (RaycastResult hit in _hits)
                    {
                        // Never over itself. While a button is held Unity answers with the panel that took the press without
                        // asking where the pointer is: the sheet then counted as its own cover, the release fell nowhere and
                        // the click on a red word was lost, though its hover worked (Poyo, 2026-12-26).
                        if (hit.module is PanelRaycaster own && own.panel == _document.rootVisualElement?.panel) continue;
                        // 3D objects are under the sheet; canvases and the other panels are over it, except what lies on the
                        // table (cards, cork, the power bar and its invisible background): drawn with the world, before it.
                        if (IsDrawnWithTheWorld(hit)) continue;
                        if (hit.module is GraphicRaycaster || hit.module is PanelRaycaster)
                        {
                            reason = "ui";
                            _cover = hit.gameObject != null ? hit.gameObject.name : hit.module.name;
                            break;
                        }
                    }
                }
            }

            _cacheFrame = Time.frameCount;
            _cachePosition = screenTopLeft;
            _cacheReason = reason;
            if (reason != _lastReason)
            {
                _lastReason = reason;
                _changes++;
            }
            if (reason != _loggedReason)
            {
                // Several readers ask at different points in the same frame (the event system, the cat paw cursor): a
                // change is logged at most once a second, with how many were folded into it.
                if (Time.unscaledTime - _loggedAt >= 1f)
                {
                    GameLog.Info("ui", "ui.nightrole.backdrop.covered", "by", reason ?? "none", "what", _cover ?? "-", "changes", _changes);
                    _loggedReason = reason;
                    _loggedAt = Time.unscaledTime;
                    _changes = 0;
                }
            }
            return reason;
        }
    }
}
