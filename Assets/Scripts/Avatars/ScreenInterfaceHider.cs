#if UNITY_EDITOR || CDP_PLAYTEST_LOGS
using System.Collections.Generic;
using Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Avatars
{
    /// <summary>
    /// Takes the whole interface out of the picture (uGUI overlay canvases, UI Toolkit screen panels, and what floats over
    /// the board: « Fin de tour » and the two counters) and gives it back exactly as it was. It never touches what the game
    /// itself drives (a canvas' <c>enabled</c>, a group's alpha, a screen's own style): a banner that ends meanwhile would
    /// come back on. A canvas goes to a display nobody has, a panel's root turns transparent, the board's graphics are culled
    /// one by one (they share the canvas of the roles pinned on the cork, and a canvas is drawn on its own layer whatever its
    /// children's).
    /// </summary>
    public sealed class ScreenInterfaceHider
    {
        private const int NoDisplay = 7; // the last display Unity knows

        private readonly Dictionary<Canvas, int> _canvases = new();
        private readonly HashSet<VisualElement> _panels = new();
        private readonly HashSet<CanvasRenderer> _culled = new();
        private readonly List<CanvasRenderer> _buffer = new();
        private Component[] _board;

        public int CanvasCount => _canvases.Count;
        public int PanelCount => _panels.Count;

        /// <summary>Hides what is on screen now. Called again every frame: the game opens screens meanwhile.</summary>
        public void Hide()
        {
            _board ??= new Component[]
            {
                Object.FindAnyObjectByType<Board.UI.SkipButton>(FindObjectsInactive.Include),
                Object.FindAnyObjectByType<Board.UI.CorruptionBoardInfo>(FindObjectsInactive.Include),
                Object.FindAnyObjectByType<Board.UI.RobotBoardInfo>(FindObjectsInactive.Include),
            };
            foreach (Component _piece in _board)
            {
                if (_piece == null) continue;
                _piece.GetComponentsInChildren(false, _buffer);
                foreach (CanvasRenderer _graphic in _buffer)
                {
                    if (_graphic.cull) continue;
                    _graphic.cull = true;
                    _culled.Add(_graphic);
                }
            }
            foreach (Canvas _canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (_canvas.targetDisplay == NoDisplay || !_canvas.isRootCanvas || !IsOnScreen(_canvas))
                {
                    continue;
                }
                _canvases[_canvas] = _canvas.targetDisplay;
                _canvas.targetDisplay = NoDisplay;
            }
            foreach (UIDocument _document in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement _root = _document.rootVisualElement?.panel?.visualTree;
                if (_root == null || _document.panelSettings == null || _document.panelSettings.targetTexture != null || !_panels.Add(_root))
                {
                    continue;
                }
                _root.style.opacity = 0f;
            }
        }

        public void Restore()
        {
            foreach (KeyValuePair<Canvas, int> _entry in _canvases)
            {
                if (_entry.Key != null) _entry.Key.targetDisplay = _entry.Value;
            }
            foreach (VisualElement _root in _panels)
            {
                _root.style.opacity = StyleKeyword.Null;
            }
            foreach (CanvasRenderer _graphic in _culled)
            {
                if (_graphic != null) _graphic.cull = false;
            }
            _culled.Clear();
            _canvases.Clear();
            _panels.Clear();
            _board = null;
        }

        // The day's black is not interface: the table leaves and the cats move under it.
        private static bool IsOnScreen(Canvas _canvas)
            => _canvas.renderMode == RenderMode.ScreenSpaceOverlay
               && _canvas.GetComponentInParent<DayTableTransition>() == null;
    }
}
#endif
