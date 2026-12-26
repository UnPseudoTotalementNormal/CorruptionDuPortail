using System.Collections.Generic;
using Board;
using CorruptionDuPortail.Domain;
using TMPro;
using UI.CardUI;
using UnityEngine;
using UnityEngine.UI;

namespace Presentation
{
    /// <summary>
    /// The shadows the day rows cast on the room behind them (mockups ui-jour-ombre v2 O6, Poyo 2026-12-16: the day UI
    /// seemed to float). Under the framed cork, a tight dark halo all around plus a soft shadow falling down, as if lit from
    /// above. Under a card, a soft dark edge all around its body and nothing more (mockups ombre-cartes-jour v1 A3, Poyo
    /// 2026-12-26: chosen on a black room, the cork's shadow was a black block around the cards once the day's lamp lit the
    /// floor); the words outside the card ("Moi", "N'a pas voté") get a light veil of their own to be read. The counters
    /// have no body of their own, only an icon and a number: theirs follows that shape (<see cref="ShapeShadow"/>), a
    /// rectangle there was an opaque black box on the lit floor. Drawn on a world canvas a few centimetres behind the rows,
    /// under them (sorting order), each shadow the screen rectangle of its element as the camera sees it, every frame: it
    /// follows the slides (keys 1 / 2), the raised card and the flights to and from the table by itself. An element far
    /// from the camera (a card on the table, flying, or gone to its cat's front, T19) casts none: the shadow belongs to the
    /// screen plane. Local presentation only.
    /// </summary>
    [DefaultExecutionOrder(330)] // after the rows and their tweens have placed everything for this frame
    public class DayRowShadows : MonoBehaviour
    {
        // The layers, in screen pixels of a 900-pixel-high screen (the mockups' numbers): offset down, blur, strength.
        private static readonly (float down, float blur, float alpha)[] CorkLayers =
        {
            (0f, 5f, 1f),      // the halo, tight, all around
            (16f, 12f, 0.95f), // the shadow falling under it
            (34f, 30f, 0.85f), // and its wide soft end
        };
        private static readonly (float down, float blur, float alpha)[] CardLayers =
        {
            (0f, 9f, 0.95f), // the edge, against the card
            (0f, 22f, 0.9f), // fading into the room
        };
        private static readonly (float down, float blur, float alpha)[] WordsLayers = { (0f, 11f, 0.85f) };
        private const float ScreenPixels = 900f;
        // Under everything the rows draw on the ScreenUI layer: the cork's backdrop (-2), the roles' row (-1), the cards, and the card's vote line
        // ("N'a pas voté", Card.prefab VoteCanvas at -100), which a shadow drawn after it would cover.
        private const int SortingOrder = -110;

        private readonly List<Target> _targets = new();
        private readonly List<SoftShadowGraphic> _pool = new();
        private readonly List<CounterShadow> _counterShadows = new();
        private readonly Vector3[] _corners = new Vector3[4];
        private Canvas _canvas;
        private Camera _camera;
        private float _distance;
        private float _fade;
        private int _used;

        private sealed class Target
        {
            public Transform Root;
            public Transform Model;      // a card's 3D body
            public Graphic[] Words;      // what a card shows outside its body, on the bare room
            public RectTransform Box;    // a box drawn whole (the framed cork)
        }

        private sealed class CounterShadow
        {
            public RectTransform Counter;
            public ShapeShadow Shape;
            public RawImage Image;
        }

        /// <summary>Hidden/UI/ShapeShadowBake, which draws the counters' shadows.</summary>
        public Shader ShapeShader { get; set; }

        /// <summary>0 to 1: how much the rows are on screen (the rows' light share, eased while they fly).</summary>
        public float Fade
        {
            get => _fade;
            set => _fade = Mathf.Clamp01(value);
        }

        /// <summary>The camera the rows hang under and their distance in front of it.</summary>
        public void Attach(Camera _cam, float _rowDistance)
        {
            _camera = _cam;
            _distance = _rowDistance;
            if (_canvas == null)
            {
                var _go = new GameObject("DayRowShadows", typeof(RectTransform), typeof(Canvas));
                _canvas = _go.GetComponent<Canvas>();
                _canvas.renderMode = RenderMode.WorldSpace;
                _canvas.sortingOrder = SortingOrder;
                // Drawn with the rows after the whole world (ScreenUI), so no flame, halo or outline crosses the shadow.
                if (ScreenUiLayer.Index >= 0) _go.layer = ScreenUiLayer.Index;
            }
            _canvas.worldCamera = _cam;
            var _rect = (RectTransform)_canvas.transform;
            _rect.SetParent(_cam.transform, false);
            // A little behind the rows, so a card's own body (opaque, depth tested) hides its shadow where it stands.
            _rect.localPosition = new Vector3(0f, 0f, ShadowDepth);
            _rect.localRotation = Quaternion.identity;
            _rect.sizeDelta = Vector2.zero;
        }

        private float ShadowDepth => _distance * 1.03f;

        /// <summary>What casts a shadow, called once attached: the cards of the row, the cork (or the bar), the counters.</summary>
        public void SetTargets(IReadOnlyList<Card> _cards, RectTransform _roles, IReadOnlyList<RectTransform> _counters)
        {
            _targets.Clear();
            int _cardCount = 0, _wordsCount = 0;
            foreach (Card _card in _cards)
            {
                if (_card == null) continue;
                Transform _model = FindDeep(_card.transform, "3DModel");
                Graphic[] _words = CardWords(_card);
                _targets.Add(new Target { Root = _card.transform, Model = _model, Words = _words });
                _cardCount++;
                _wordsCount += _words.Length;
            }
            if (_roles != null)
            {
                _targets.Add(new Target { Root = _roles, Box = _roles });
            }
            foreach (RectTransform _counter in _counters)
            {
                if (_counter != null) AddCounter(_counter);
            }
            Diagnostics.Logs.GameLog.Info("ui", "day.rows.shadows", "cards", _cardCount, "words", _wordsCount, "roles", _roles != null, "counters", _counterShadows.Count);
        }

        // Made once per counter: its baked shadow is kept from one day to the next.
        private void AddCounter(RectTransform _counter)
        {
            if (ShapeShader == null || _canvas == null) return;
            foreach (CounterShadow _known in _counterShadows) if (_known.Counter == _counter) return;
            var _parts = new List<Graphic>();
            foreach (Graphic _g in _counter.GetComponentsInChildren<Graphic>(true))
            {
                // The counter's own box is a transparent hover zone: its icon and number make its shape.
                if (_g.transform != _counter && _g.transform.parent == _counter) _parts.Add(_g);
            }
            var _go = new GameObject("Shadow " + _counter.name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            _go.transform.SetParent(_canvas.transform, false);
            _go.layer = _canvas.gameObject.layer;
            var _image = _go.GetComponent<RawImage>();
            _image.raycastTarget = false;
            _image.enabled = false;
            _image.rectTransform.anchorMin = _image.rectTransform.anchorMax = _image.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            // In place, a counter is half the roles row high (DayScreenRows.PlaceRoles).
            float _pixels = ScreenRowLayout.RolesHeight * 0.5f * ScreenPixels * 0.5f;
            _counterShadows.Add(new CounterShadow
            {
                Counter = _counter,
                Shape = new ShapeShadow(_counter, _parts.ToArray(), ShapeShader, _counter.rect.height / _pixels),
                Image = _image,
            });
        }

        // The "me" mark over the card and the vote line under it: the card's own faces are on its body.
        private static Graphic[] CardWords(Card _card)
        {
            var _list = new List<Graphic>();
            MeIconCard _me = _card.GetComponentInChildren<MeIconCard>(true);
            if (_me != null) _list.AddRange(_me.GetComponentsInChildren<Graphic>(true));
            if (_card.voteCanvas != null && _card.voteCanvas.votesText != null) _list.Add(_card.voteCanvas.votesText);
            return _list.ToArray();
        }

        private static Transform FindDeep(Transform _root, string _name)
        {
            foreach (Transform _t in _root.GetComponentsInChildren<Transform>(true))
            {
                if (_t.name == _name) return _t;
            }
            return null;
        }

        private void LateUpdate()
        {
            _used = 0;
            if (_canvas != null && _camera != null && _fade > 0.001f)
            {
                float _halfHeight = ShadowDepth * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                _canvas.transform.localScale = Vector3.one * _halfHeight;
                float _unit = 2f / ScreenPixels; // one mockup pixel, in canvas units (screen half-heights)
                foreach (Target _target in _targets)
                {
                    if (!TryScreenRect(_target, out Rect _rect, out float _depth)) continue;
                    // Full on the screen plane, none once the element is far into the room.
                    float _alpha = _fade * Nearness(_depth);
                    if (_alpha <= 0.001f) continue;
                    Draw(_target.Model != null ? CardLayers : CorkLayers, _rect, _alpha, _unit);
                    if (_target.Words == null) continue;
                    foreach (Graphic _word in _target.Words)
                    {
                        if (!TryWordRect(_word, out Rect _wordRect)) continue;
                        Draw(WordsLayers, _wordRect, _alpha * _word.canvasRenderer.GetInheritedAlpha(), _unit);
                    }
                }
            }
            foreach (CounterShadow _counter in _counterShadows) PlaceCounterShadow(_counter);
            for (int _i = _used; _i < _pool.Count; _i++)
            {
                if (_pool[_i].enabled) _pool[_i].enabled = false;
            }
        }

        private void Draw((float down, float blur, float alpha)[] _layers, Rect _rect, float _alpha, float _unit)
        {
            foreach (var _layer in _layers)
            {
                SoftShadowGraphic _shadow = Next();
                RectTransform _r = _shadow.rectTransform;
                _r.anchoredPosition = new Vector2(_rect.center.x, _rect.center.y - _layer.down * _unit);
                _r.sizeDelta = _rect.size;
                _shadow.Blur = _layer.blur * _unit;
                _shadow.color = new Color(0f, 0f, 0f, _layer.alpha * _alpha);
            }
        }

        private float Nearness(float _depth) => Mathf.InverseLerp(_distance * 2.5f, _distance * 1.3f, _depth);

        private void PlaceCounterShadow(CounterShadow _shadow)
        {
            float _alpha = 0f;
            Rect _rect = default;
            if (_canvas != null && _camera != null && _fade > 0.001f && _shadow.Counter != null
                && _shadow.Counter.gameObject.activeInHierarchy && _shadow.Shape.Visible)
            {
                if (_shadow.Shape.Refresh())
                {
                    _shadow.Image.texture = _shadow.Shape.Texture;
                    Diagnostics.Logs.GameLog.Info("ui", "day.counter.shadow", "counter", _shadow.Counter.name);
                }
                if (_shadow.Shape.Texture != null && TryRegionRect(_shadow, out _rect, out float _depth))
                {
                    _alpha = _fade * Nearness(_depth);
                }
            }
            bool _shown = _alpha > 0.001f;
            if (_shadow.Image.enabled != _shown) _shadow.Image.enabled = _shown;
            if (!_shown) return;
            _shadow.Image.rectTransform.anchoredPosition = _rect.center;
            _shadow.Image.rectTransform.sizeDelta = _rect.size;
            _shadow.Image.color = new Color(0f, 0f, 0f, _alpha);
        }

        // Where the counter's baked shadow goes on the shadow plane: what its texture covers, seen from the camera.
        private bool TryRegionRect(CounterShadow _shadow, out Rect _rect, out float _depth)
        {
            Rect _region = _shadow.Shape.Region;
            Vector2 _min = new Vector2(float.MaxValue, float.MaxValue), _max = new Vector2(float.MinValue, float.MinValue);
            float _depthSum = 0f;
            int _count = 0;
            for (int _i = 0; _i < 4; _i++)
            {
                Vector3 _local = new Vector3((_i & 1) == 0 ? _region.xMin : _region.xMax, (_i & 2) == 0 ? _region.yMin : _region.yMax, 0f);
                Add(_shadow.Counter.TransformPoint(_local), ref _min, ref _max, ref _depthSum, ref _count);
            }
            _rect = _count == 4 ? Rect.MinMaxRect(_min.x, _min.y, _max.x, _max.y) : default;
            _depth = _count == 4 ? _depthSum / _count : 0f;
            return _count == 4;
        }

        private SoftShadowGraphic Next()
        {
            if (_used == _pool.Count)
            {
                var _go = new GameObject("Shadow", typeof(RectTransform), typeof(CanvasRenderer), typeof(SoftShadowGraphic));
                _go.transform.SetParent(_canvas.transform, false);
                _go.layer = _canvas.gameObject.layer;
                var _g = _go.GetComponent<SoftShadowGraphic>();
                _g.raycastTarget = false;
                _g.rectTransform.anchorMin = _g.rectTransform.anchorMax = _g.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                _pool.Add(_g);
            }
            SoftShadowGraphic _next = _pool[_used++];
            if (!_next.enabled) _next.enabled = true;
            return _next;
        }

        // The element's bounding rectangle on the shadow plane (canvas units, centred on the view), and how far it is.
        private bool TryScreenRect(Target _target, out Rect _rect, out float _depth)
        {
            _rect = default;
            _depth = 0f;
            if (_target.Root == null || !_target.Root.gameObject.activeInHierarchy) return false;
            Vector2 _min = new Vector2(float.MaxValue, float.MaxValue), _max = new Vector2(float.MinValue, float.MinValue);
            float _depthSum = 0f;
            int _count = 0;
            if (_target.Model != null && _target.Model.gameObject.activeInHierarchy)
            {
                // The card body: a box of unit size scaled by its transform, flat on its local y.
                for (int _i = 0; _i < 4; _i++)
                {
                    Vector3 _local = new Vector3((_i & 1) == 0 ? -0.5f : 0.5f, 0f, (_i & 2) == 0 ? -0.5f : 0.5f);
                    Add(_target.Model.TransformPoint(_local), ref _min, ref _max, ref _depthSum, ref _count);
                }
            }
            if (_target.Box != null)
            {
                _target.Box.GetWorldCorners(_corners);
                foreach (Vector3 _corner in _corners)
                {
                    Add(_corner, ref _min, ref _max, ref _depthSum, ref _count);
                }
            }
            if (_count == 0) return false;
            _rect = Rect.MinMaxRect(_min.x, _min.y, _max.x, _max.y);
            _depth = _depthSum / _count;
            return _depth > 0.01f;
        }

        // Where a word or a mark is seen on the shadow plane: what is written, not the wider box it is written in.
        private bool TryWordRect(Graphic _word, out Rect _rect)
        {
            _rect = default;
            if (_word == null || !_word.isActiveAndEnabled) return false;
            if (_word.color.a < 0.05f || _word.canvasRenderer.GetInheritedAlpha() < 0.05f) return false;
            Bounds _bounds = _word is TMP_Text _text
                ? _text.textBounds
                : new Bounds(_word.rectTransform.rect.center, _word.rectTransform.rect.size);
            if (_bounds.size.x <= 0f || _bounds.size.y <= 0f) return false; // nothing written
            Vector2 _min = new Vector2(float.MaxValue, float.MaxValue), _max = new Vector2(float.MinValue, float.MinValue);
            float _depthSum = 0f;
            int _count = 0;
            for (int _i = 0; _i < 4; _i++)
            {
                Vector3 _local = new Vector3((_i & 1) == 0 ? _bounds.min.x : _bounds.max.x, (_i & 2) == 0 ? _bounds.min.y : _bounds.max.y, 0f);
                Add(_word.transform.TransformPoint(_local), ref _min, ref _max, ref _depthSum, ref _count);
            }
            if (_count < 4) return false;
            _rect = Rect.MinMaxRect(_min.x, _min.y, _max.x, _max.y);
            return true;
        }

        // A world point projected on the shadow plane, in its canvas units.
        private void Add(Vector3 _world, ref Vector2 _min, ref Vector2 _max, ref float _depthSum, ref int _count)
        {
            Vector3 _p = _camera.transform.InverseTransformPoint(_world);
            if (_p.z <= 0.01f) return;
            float _halfHeight = _p.z * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector2 _s = new Vector2(_p.x / _halfHeight, _p.y / _halfHeight);
            _min = Vector2.Min(_min, _s);
            _max = Vector2.Max(_max, _s);
            _depthSum += _p.z;
            _count++;
        }

        private void OnDestroy()
        {
            foreach (CounterShadow _counter in _counterShadows) _counter.Shape.Dispose();
            _counterShadows.Clear();
            if (_canvas != null) Destroy(_canvas.gameObject);
        }
    }
}
