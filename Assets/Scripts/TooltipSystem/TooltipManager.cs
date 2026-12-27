using System.Collections.Generic;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using Extensions;
using UnityEngine;
using UnityEngine.Serialization;

namespace TooltipSystem
{
    /// <summary>
    /// The hover bubble (mockups infobulles v1: A1 parchment, T1 timing, K2 keyword cards, P0 beside the trigger).
    /// One bubble and a few keyword cards, made once and reused. Triggers report the pointer
    /// (<see cref="HoverTooltipComponent"/>); <see cref="TooltipHoverTimeline"/> decides when it opens and closes; each
    /// link of the description gets its card beside the bubble, opened with it.
    /// </summary>
    public class TooltipManager : MonoBehaviour
    {
        public static TooltipManager instance;

        [field: FormerlySerializedAs("<tooltipLinkReferenceHolder>k__BackingField")] [field:SerializeField] public TooltipLinkParser tooltipLinkParser { get; private set; }

        [SerializeField] private TooltipWindow tooltipPrefab;

        [SerializeField] private Transform tooltipCanvas;

        private const string LINK_COLOR_HEX = "7a1f12";
        private const float FADE_IN = 0.12f;
        private const float FADE_OUT = 0.1f;
        private const float SLIDE = 6f;
        private const float KEYWORD_GAP = 12f;

        private readonly TooltipLinkFormatter _linkFormatter = new();
        private readonly TooltipHoverTimeline _timeline = new();
        private readonly List<TooltipWindow> _keywordCards = new();
        // A2 (maquettes livre-personnages v1): the slips that lead to the role book, and the one(s) under the pointer.
        private readonly Dictionary<string, string> _linkWords = new();
        private readonly HashSet<TooltipBookLink> _bookLinksHovered = new();
        private readonly Vector3[] _corners = new Vector3[4];
        private Vector2[] _cardSizes = new Vector2[0];

        private Canvas _canvas;
        private TooltipWindow _bubble;
        private int _keywordCount;

        private HoverTooltipComponent _hovered;
        private HoverTooltipComponent _shown;
        private HoverTooltipComponent _dismissed;
        private RectTransform _anchorOverride;
        private RectTransform[] _anchorRects;
        private Renderer[] _anchorRenderers;
        private bool _keptOnScreenLogged;

        /// <summary>A word of a tooltip was clicked: the role book opens on it (its id in RoleBookGlossary). A scene
        /// without a book leaves it unheard, and its slips stay transparent to the pointer.</summary>
        public event System.Action<string> BookWordClicked;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            _canvas = tooltipCanvas != null ? tooltipCanvas.GetComponentInParent<Canvas>() : null;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        internal void PointerEntered(HoverTooltipComponent _trigger)
        {
            _hovered = _trigger;
        }

        internal void PointerExited(HoverTooltipComponent _trigger)
        {
            if (_hovered == _trigger) _hovered = null;
            if (_dismissed == _trigger) _dismissed = null;
        }

        internal void TriggerGone(HoverTooltipComponent _trigger)
        {
            PointerExited(_trigger);
            if (_shown == _trigger) Hide("trigger.gone");
        }

        internal void ContentChanged(HoverTooltipComponent _trigger)
        {
            if (_shown == _trigger && _trigger.HasContent) Fill(_trigger);
        }

        public bool IsTooltipOpenForGameObject(GameObject _linkedGameObject)
        {
            return _shown != null && _shown.gameObject == _linkedGameObject;
        }

        /// <summary>Where the open bubble is on the screen, null when none (autoplay: it must not move by itself).</summary>
        public Vector2? BubblePlace => _shown != null && _bubble != null ? (Vector2)_bubble.Rect.position : (Vector2?)null;

        /// <summary>
        /// A card picker's blur veil is up (or down). Under it, the board behind the veil keeps its pointer events: a
        /// pointer crossing a blurred card opened its bubble over the role fan and its instruction (autoplay
        /// role-fan-portal, 2026-11-21). While the veil is up only what is drawn above it (the picker's cards, the
        /// lifted and pinned cards) and the screen-space interface show a bubble.
        /// </summary>
        public void SetPickerVeil(bool _on)
        {
            _veilLayer = _on ? LayerMask.NameToLayer(ABOVE_VEIL_LAYER) : -1;
            if (_shown != null && IsBehindVeil(_shown))
            {
                Hide("veil");
            }
        }

        private const string ABOVE_VEIL_LAYER = "AboveBlur";
        private int _veilLayer = -1;

        private bool IsBehindVeil(HoverTooltipComponent _trigger)
        {
            if (_veilLayer < 0 || _trigger == null || _trigger.gameObject.layer == _veilLayer)
            {
                return false;
            }
            Canvas _parentCanvas = _trigger.GetComponentInParent<Canvas>();
            return _parentCanvas == null || _parentCanvas.renderMode == RenderMode.WorldSpace;
        }

        private void Update()
        {
            if (!ReferenceEquals(_shown, null) && _shown == null)
            {
                Hide("trigger.destroyed");
            }

            // A click on what the bubble describes (using a power opens its target picker) puts the bubble away until
            // the pointer leaves that trigger.
            var _pointer = UnityEngine.InputSystem.Pointer.current;
            bool _onBookLink = _shown != null && _bookLinksHovered.Count > 0;
            if (_shown != null && _pointer != null && _pointer.press.wasPressedThisFrame && !_onBookLink)
            {
                _dismissed = _shown;
                Hide("click");
            }

            HoverTooltipComponent _candidate = _hovered != null && _hovered.isActiveAndEnabled && _hovered != _dismissed
                                               && _hovered.HasContent && !IsBehindVeil(_hovered) ? _hovered : null;
            // The pointer left the trigger for a slip that leads to the book: the bubble stays.
            if (_candidate == null && _onBookLink) _candidate = _shown;
            switch (_timeline.Tick(_candidate != null ? _candidate.GetHashCode() : 0, Time.unscaledTime))
            {
                case TooltipAction.Show:
                    Show(_candidate);
                    break;
                case TooltipAction.Hide:
                    HideVisuals("left");
                    break;
            }
        }

        private void LateUpdate()
        {
            if (_shown != null)
            {
                Place();
            }
        }

        private void Show(HoverTooltipComponent _trigger)
        {
            if (_shown != null && _shown != _trigger)
            {
                GameLog.Info("ui", "ui.tooltip.close", "target", _shown.name, "reason", "switch");
            }
            _shown = _trigger;
            _anchorOverride = UsableOverride(_trigger);
            bool _still = _anchorOverride == null && _trigger.StillBox != null;
            _anchorRects = _anchorOverride == null && !_still && _trigger.GetComponent<RectTransform>() != null
                ? _trigger.GetComponentsInChildren<RectTransform>() : null;
            _anchorRenderers = _anchorOverride == null && !_still && _anchorRects == null
                ? ModelRenderers(_trigger) : null;
            _keptOnScreenLogged = false;

            Fill(_trigger);
            Place();
            _bubble.FadeIn(FADE_IN, SLIDE);
            for (int _i = 0; _i < _keywordCount; _i++) _keywordCards[_i].FadeIn(FADE_IN, SLIDE);

            GameLog.Info("ui", "ui.tooltip.open", "target", _trigger.name, "title", _trigger.SourceTitle, "keywords", _keywordCount,
                "anchor", _anchorOverride != null ? "rect" : _still ? "still" : _anchorRects != null ? "rects" : "model");
        }

        private void Fill(HoverTooltipComponent _trigger)
        {
            string _description = _trigger.Description;
            Bubble().SetContent(_trigger.Title,
                string.IsNullOrEmpty(_description) ? null : _linkFormatter.WrapLinksWithColor(_description, LINK_COLOR_HEX), false);

            int _previous = _keywordCount;
            _keywordCount = 0;
            foreach (string _id in _linkFormatter.ExtractLinkIds(_description))
            {
                TooltipReference _reference = tooltipLinkParser != null ? tooltipLinkParser.GetTooltipReference(_id) : null;
                if (_reference == null)
                {
                    GameLog.Warn("ui", "ui.tooltip.keyword.missing", "target", _trigger.name, "link", _id);
                    continue;
                }
                TooltipWindow _card = KeywordCard(_keywordCount++);
                _card.SetContent(_reference.title,
                    string.IsNullOrEmpty(_reference.description) ? null : _linkFormatter.WrapLinksWithColor(_reference.description, LINK_COLOR_HEX), true);
                if (_bubble.gameObject.activeSelf && _keywordCount > _previous) _card.FadeIn(FADE_IN, 0f);
            }
            for (int _i = _keywordCount; _i < _previous; _i++) if (_keywordCards[_i] != null) _keywordCards[_i].FadeOut(FADE_OUT);
            LinkToBook(_description);
        }

        // A2: each card whose word the book defines takes the pointer and opens the book on a click; the bubble too
        // (a click on one of those words in its text) as soon as one card does.
        private void LinkToBook(string _description)
        {
            _linkWords.Clear();
            bool _book = BookWordClicked != null;
            int _index = 0;
            foreach (string _id in _linkFormatter.ExtractLinkIds(_description))
            {
                TooltipReference _reference = tooltipLinkParser != null ? tooltipLinkParser.GetTooltipReference(_id) : null;
                if (_reference == null) continue;
                string _word = _book ? RoleBookGlossary.FromTooltipKeyword(_id, _reference.sourceTitle) : null;
                if (_word != null) _linkWords[_id] = _word;
                TooltipWindow _card = _keywordCards[_index++];
                BookLink(_card).Set(this, _word, null);
                _card.SetClickable(_word != null);
            }
            bool _bubbleLeads = _linkWords.Count > 0;
            BookLink(_bubble).Set(this, null, _bubbleLeads ? _bubble.DescriptionText : null);
            _bubble.SetClickable(_bubbleLeads);
            if (_bubbleLeads)
            {
                GameLog.Info("ui", "ui.tooltip.book.links", "target", _shown != null ? _shown.name : "none", "words", string.Join(",", _linkWords.Values));
            }
        }

        private static TooltipBookLink BookLink(TooltipWindow _slip) =>
            _slip.TryGetComponent(out TooltipBookLink _link) ? _link : _slip.gameObject.AddComponent<TooltipBookLink>();

        internal string BookWordOfLink(string _linkId) => _linkId != null && _linkWords.TryGetValue(_linkId, out string _word) ? _word : null;

        internal void BookLinkHovered(TooltipBookLink _link, bool _on)
        {
            if (_on) _bookLinksHovered.Add(_link);
            else _bookLinksHovered.Remove(_link);
        }

        internal void BookLinkClicked(string _word, string _from)
        {
            if (_word == null)
            {
                // A click on the bubble beside its words: nothing to open.
                GameLog.Info("ui", "ui.tooltip.book.refused", "from", _from, "reason", "no-word");
                return;
            }
            GameLog.Info("ui", "ui.tooltip.book.click", "word", _word, "from", _from, "target", _shown != null ? _shown.name : "none");
            Hide("book");
            BookWordClicked?.Invoke(_word);
        }

        private void Hide(string _reason)
        {
            if (_timeline.Hide(Time.unscaledTime) == TooltipAction.Hide)
            {
                HideVisuals(_reason);
            }
        }

        private void HideVisuals(string _reason)
        {
            if (!ReferenceEquals(_shown, null))
            {
                GameLog.Info("ui", "ui.tooltip.close", "target", _shown != null ? _shown.name : "destroyed", "reason", _reason);
            }
            _shown = null;
            _anchorOverride = null;
            _anchorRects = null;
            _anchorRenderers = null;
            _bookLinksHovered.Clear();
            if (_bubble != null) _bubble.FadeOut(FADE_OUT);
            for (int _i = 0; _i < _keywordCount; _i++) if (_keywordCards[_i] != null) _keywordCards[_i].FadeOut(FADE_OUT);
            _keywordCount = 0;
        }

        private TooltipWindow Bubble()
        {
            if (_bubble == null)
            {
                _bubble = Instantiate(tooltipPrefab, tooltipCanvas);
                _bubble.name = "TooltipBubble";
                _bubble.gameObject.SetActive(false);
            }
            return _bubble;
        }

        private TooltipWindow KeywordCard(int _index)
        {
            while (_keywordCards.Count <= _index)
            {
                TooltipWindow _card = Instantiate(tooltipPrefab, tooltipCanvas);
                _card.name = "TooltipKeyword" + _keywordCards.Count;
                _card.gameObject.SetActive(false);
                _keywordCards.Add(_card);
            }
            return _keywordCards[_index];
        }

        private void Place()
        {
            float _scale = _canvas != null ? _canvas.scaleFactor : 1f;
            Vector2 _screen = new Vector2(Screen.width, Screen.height);
            (Vector2 _triggerSize, Vector2 _triggerCentre) = TriggerScreenBox();
            Vector2 _bubbleSize = _bubble.Rect.rect.size * _scale;
            Vector2 _direction = _shown.tooltipOffsetDirection.sqrMagnitude > 0f ? _shown.tooltipOffsetDirection.normalized : Vector2.up;

            (Vector2 _placed, bool _flipped) = KeepOnScreen(_triggerCentre, _triggerSize, _bubbleSize, _direction,
                _shown.tooltipPixelOffset, _screen);
            if (_flipped && !_keptOnScreenLogged)
            {
                _keptOnScreenLogged = true;
                GameLog.Info("ui", "ui.tooltip.kept.on.screen", "target", _shown.name, "to", _placed);
            }
            _bubble.Rect.position = _placed + Vector2.down * (_bubble.Slide * _scale);

            if (_keywordCount == 0)
            {
                return;
            }
            if (_cardSizes.Length < _keywordCount) _cardSizes = new Vector2[_keywordCount];
            for (int _i = 0; _i < _keywordCount; _i++) _cardSizes[_i] = _keywordCards[_i].Rect.rect.size * _scale;
            Vector2[] _centres = KeywordCardCentres(_placed, _bubbleSize, _cardSizes, _keywordCount, KEYWORD_GAP * _scale, _screen, _direction.x < 0f);
            for (int _i = 0; _i < _keywordCount; _i++)
            {
                _keywordCards[_i].Rect.position = _centres[_i] + Vector2.down * (_keywordCards[_i].Slide * _scale);
            }
        }

        /// <summary>
        /// Centre of a tooltip placed beside its trigger, kept inside the screen. A trigger near a screen edge (the
        /// robot counter in the top-right corner, playtest 2026-10-29) pushed its tooltip out of the screen: the
        /// tooltip flips to the other side on each axis where it does not fit, then the whole box is clamped inside.
        /// </summary>
        public static (Vector2 centre, bool flipped) KeepOnScreen(Vector2 _triggerCentre, Vector2 _triggerSize,
            Vector2 _tooltipSize, Vector2 _direction, Vector2 _pixelOffset, Vector2 _screen)
        {
            Vector2 _gap = _triggerSize / 2f + _tooltipSize / 2f;
            Vector2 _half = _tooltipSize / 2f;
            Vector2 _centre = _triggerCentre + _direction * _gap + _pixelOffset;

            bool _flipped = false;
            for (int _axis = 0; _axis < 2; _axis++)
            {
                bool _out = _centre[_axis] - _half[_axis] < 0f || _centre[_axis] + _half[_axis] > _screen[_axis];
                if (_out && !Mathf.Approximately(_direction[_axis], 0f))
                {
                    _direction[_axis] = -_direction[_axis];
                    _flipped = true;
                }
            }
            if (_flipped)
            {
                _centre = _triggerCentre + _direction * _gap + _pixelOffset;
            }
            return (new Vector2(
                Mathf.Clamp(_centre.x, _half.x, Mathf.Max(_half.x, _screen.x - _half.x)),
                Mathf.Clamp(_centre.y, _half.y, Mathf.Max(_half.y, _screen.y - _half.y))), _flipped);
        }

        /// <summary>
        /// Centres (screen pixels, y up) of the keyword cards beside a bubble: right of it, tops aligned with the
        /// bubble's top and stacked down; on its left when the right side of the screen has no room; each kept inside
        /// the screen vertically. <paramref name="_leftFirst"/>: the bubble opened on the left of its trigger, its keywords go
        /// on that side too when they fit, or they would cover the trigger.
        /// </summary>
        public static Vector2[] KeywordCardCentres(Vector2 _bubbleCentre, Vector2 _bubbleSize, Vector2[] _cardSizes,
            int _count, float _gap, Vector2 _screen, bool _leftFirst = false)
        {
            var _centres = new Vector2[_count];
            float _widest = 0f;
            for (int _i = 0; _i < _count; _i++) _widest = Mathf.Max(_widest, _cardSizes[_i].x);
            bool _right = _bubbleCentre.x + _bubbleSize.x / 2f + _gap + _widest <= _screen.x
                && !(_leftFirst && _bubbleCentre.x - _bubbleSize.x / 2f - _gap - _widest >= 0f);

            float _top = _bubbleCentre.y + _bubbleSize.y / 2f;
            for (int _i = 0; _i < _count; _i++)
            {
                Vector2 _size = _cardSizes[_i];
                float _x = _right
                    ? _bubbleCentre.x + _bubbleSize.x / 2f + _gap + _size.x / 2f
                    : _bubbleCentre.x - _bubbleSize.x / 2f - _gap - _size.x / 2f;
                float _y = Mathf.Clamp(_top - _size.y / 2f, _size.y / 2f, Mathf.Max(_size.y / 2f, _screen.y - _size.y / 2f));
                _centres[_i] = new Vector2(_x, _y);
                _top -= _size.y + _gap;
            }
            return _centres;
        }

        /// <summary>
        /// The rect a trigger asks its bubble to sit beside, unless it is empty: a 0x0 rect (the card root, fil « bulle
        /// des cartes », 2026-11-28) put the bubble on the middle of the card instead of above it. An empty one is
        /// dropped for the trigger's own bounds, with a warning so the wrong wiring shows in the logs.
        /// </summary>
        private static RectTransform UsableOverride(HoverTooltipComponent _trigger)
        {
            RectTransform _override = _trigger.TooltipBoundsOverride;
            if (_override == null || !IsEmptyAnchor(_override.rect.size))
            {
                return _override;
            }
            GameLog.Warn("ui", "ui.tooltip.anchor.empty", "target", _trigger.name, "rect", _override.name);
            return null;
        }

        /// <summary>A rect too small to sit a bubble beside (its centre would be the only anchor).</summary>
        public static bool IsEmptyAnchor(Vector2 _rectSize) => _rectSize.x < 1f || _rectSize.y < 1f;

        /// <summary>
        /// The renderers the bubble sits beside: the object's model only. A particle or trail renderer's bounds follow
        /// its particles: the slime drips of a copied power (Ugës's copies, bottom row) grew the box every frame and the
        /// bubble crept up by itself (Liste en vrac n°7).
        /// </summary>
        private static Renderer[] ModelRenderers(HoverTooltipComponent _trigger)
        {
            Renderer[] _all = _trigger.GetComponentsInChildren<Renderer>();
            Renderer[] _model = System.Array.FindAll(_all, _r => _r is not ParticleSystemRenderer && _r is not TrailRenderer);
            if (_model.Length != _all.Length)
            {
                GameLog.Info("ui", "ui.tooltip.anchor.model.only", "target", _trigger.name, "skipped", _all.Length - _model.Length);
            }
            return _model.Length > 0 ? _model : _all;
        }

        private (Vector2 size, Vector2 centre) TriggerScreenBox()
        {
            Camera _camera = Camera.main;
            if (_anchorOverride != null)
            {
                // Anchor to a fixed rect (e.g. a resting slot) so animated visuals don't drag the tooltip.
                return RectsScreenBox(_anchorOverride, null, _camera);
            }
            if (_anchorRects != null)
            {
                return RectsScreenBox(null, _anchorRects, _camera);
            }

            // 3D object: project all 8 world-AABB corners so the screen box matches the on-screen silhouette.
            Bounds _worldBounds = _anchorRenderers == null && _shown.StillBox is Bounds _box
                ? _box.TransformedBy(_shown.transform.localToWorldMatrix)
                : RenderersBounds();
            if (!_worldBounds.TryGetScreenBounds(_camera, out Vector2 _size, out Vector2 _centre))
            {
                // Fully behind the camera (or no camera) - fall back to the bounds-centre projection.
                return (Vector2.zero, RectTransformUtility.WorldToScreenPoint(_camera, _worldBounds.center));
            }
            return (_size, _centre);
        }

        private Bounds RenderersBounds()
        {
            var _bounds = new Bounds(_shown.transform.position, Vector3.zero);
            bool _first = true;
            foreach (Renderer _renderer in _anchorRenderers)
            {
                if (_renderer == null) continue;
                if (_first) { _bounds = _renderer.bounds; _first = false; }
                else _bounds.Encapsulate(_renderer.bounds);
            }
            return _bounds;
        }

        private (Vector2 size, Vector2 centre) RectsScreenBox(RectTransform _single, RectTransform[] _rects, Camera _camera)
        {
            RectTransform _firstRect = _single != null ? _single : _rects.Length > 0 ? _rects[0] : null;
            Canvas _parentCanvas = _firstRect != null ? _firstRect.GetComponentInParent<Canvas>() : null;
            if (_parentCanvas == null)
            {
                return (Vector2.zero, Vector2.zero);
            }
            Camera _projection = _parentCanvas.renderMode == RenderMode.WorldSpace ? _camera
                : _parentCanvas.renderMode == RenderMode.ScreenSpaceCamera ? _parentCanvas.worldCamera : null;

            Vector2 _min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 _max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            int _count = _single != null ? 1 : _rects.Length;
            for (int _r = 0; _r < _count; _r++)
            {
                RectTransform _rect = _single != null ? _single : _rects[_r];
                if (_rect == null) continue;
                _rect.GetWorldCorners(_corners);
                for (int _c = 0; _c < 4; _c++)
                {
                    Vector2 _point = RectTransformUtility.WorldToScreenPoint(_projection, _corners[_c]);
                    _min = Vector2.Min(_min, _point);
                    _max = Vector2.Max(_max, _point);
                }
            }
            return float.IsInfinity(_min.x) ? (Vector2.zero, Vector2.zero) : (_max - _min, (_min + _max) / 2f);
        }
    }
}
