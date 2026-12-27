using System.Collections.Generic;
using CorruptionDuPortail.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Board.UI.CharacterBar
{
    /// <summary>
    /// What is stretched and pinned over the roles' prints (mockups barre-roles v1, F1): the camps' badges, the red threads
    /// from each badge to its roles and from badge to badge, and the light on the roles that are awake while the others step
    /// back. The prints themselves are the bar's objects (<see cref="CharactersBarObject"/>). The threads follow the nails:
    /// a print that lifts under the pointer takes its thread with it, and at rest nothing is drawn again. Built by
    /// <see cref="CharactersBar"/> under its layout, so it lies on the cork at night and flies to the screen with it by day.
    /// </summary>
    public class RoleBoard : MonoBehaviour
    {
        /// <summary>A camp on the board: its badge's picture and the prints of its roles.</summary>
        public readonly struct Group
        {
            public readonly Sprite Badge;
            public readonly IReadOnlyList<CharactersBarObject> Prints;

            public Group(Sprite _badge, IReadOnlyList<CharactersBarObject> _prints)
            {
                Badge = _badge;
                Prints = _prints;
            }
        }

        // The prints are nested canvases at order -1 (CharacterBarObject): the threads over them, the light under them. By
        // day the cork's backdrop is at -2 too, but nobody is awake then. Nothing here takes the pointer.
        private const int ThreadOrder = 0;
        private const int GlowOrder = -2;
        private const float LinkSag = 5f;
        // The thread of the role that wakes up trembles, then settles (mockup: 3 units, gone in half a second).
        private const float ShakeSize = 3f;
        private const float ShakeFade = 3.8f;
        private const float ShakeSpeed = 47f;
        private const float ShakeSeconds = 1.6f;
        private const float AwakeGrowth = 0.1f;
        private const float AwakeRise = 3f;

        private readonly List<Pinned> _prints = new();
        private readonly List<Vector2> _badges = new();
        private readonly List<RoleThreadGraphic.Strand> _strands = new();
        private RoleBoardArt _art;
        private RoleBoardPlan _plan;
        private RectTransform _over;
        private Canvas _overCanvas;
        private Canvas _glowCanvas;
        private RoleThreadGraphic _threads;
        private RoleThreadGraphic _threadShadows;
        private bool _drawn;

        private sealed class Pinned
        {
            public CharactersBarObject Object;
            public RectTransform Root;
            public RolePrintSlot Slot;
            public Vector2 Badge;
            public RectTransform Nail;
            public Image Glow;
            public Vector2 NailAt;
            public float NailScale;
            public bool Awake;
            public float AwakeSince;
            public float AwakeShare;
            public float Shaded;
        }

        public IReadOnlyList<Vector2> Badges => _badges;
        public int ThreadCount => _threads != null ? _threads.StrandCount : 0;

        /// <summary>Hangs the prints where <paramref name="_boardPlan"/> says, with their badges and threads.</summary>
        public void Build(RoleBoardArt _boardArt, RoleBoardPlan _boardPlan, IReadOnlyList<Group> _groups)
        {
            Clear();
            _art = _boardArt;
            _plan = _boardPlan;
            _glowCanvas = NewCanvas("RoleGlow", GlowOrder);
            _overCanvas = NewCanvas("RoleThreads", ThreadOrder);
            _over = (RectTransform)_overCanvas.transform;
            _threadShadows = NewThreads("ThreadShadows", _art.threadShadow, 2.4f, new Vector2(0.6f, -2.2f) * _plan.Unit, new Color(0f, 0f, 0f, 0.5f));
            _threads = NewThreads("Threads", _art.thread, 1f, Vector2.zero, _art.threadColour);

            int _index = 0;
            for (int _g = 0; _g < _groups.Count; _g++)
            {
                var _badgeAt = new Vector2(_plan.Badges[_g].X, _plan.Badges[_g].Y);
                _badges.Add(_badgeAt);
                foreach (CharactersBarObject _object in _groups[_g].Prints)
                {
                    RolePrintSlot _slot = _plan.Prints[_index++];
                    _object.DressAsPrint(_art, _plan);
                    var _root = (RectTransform)_object.transform;
                    _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
                    _root.anchoredPosition3D = new Vector3(_slot.X, _slot.Y, 0f);
                    _root.localRotation = Quaternion.Euler(0f, 0f, _slot.Tilt);
                    Image _nail = NewImage(_over, "Nail", _art.nail, _art.material);
                    _nail.rectTransform.sizeDelta = Vector2.one * NailPictureSize(_art, _plan);
                    Image _glow = NewImage(_glowCanvas.transform, "Glow", _art.glow, null);
                    _glow.enabled = false;
                    _glow.rectTransform.anchoredPosition = new Vector2(_slot.X, _slot.Y + _plan.NailInset - _plan.PrintSize * 0.5f);
                    _glow.rectTransform.sizeDelta = new Vector2(_plan.PrintSize * 2.5f, _plan.PrintSize * 2f);
                    _prints.Add(new Pinned { Object = _object, Root = _root, Slot = _slot, Badge = _badgeAt, Nail = _nail.rectTransform, Glow = _glow });
                }
            }
            for (int _g = 0; _g < _groups.Count; _g++) AddBadge(_groups[_g].Badge, _badges[_g]);
            _drawn = false;
            Refresh(0f);
        }

        /// <summary>Takes everything off the board; the prints belong to the bar.</summary>
        public void Clear()
        {
            _prints.Clear();
            _badges.Clear();
            _strands.Clear();
            Drop(_overCanvas);
            Drop(_glowCanvas);
            _overCanvas = _glowCanvas = null;
            _over = null;
            _threads = _threadShadows = null;
        }

        private static void Drop(Canvas _canvas)
        {
            if (_canvas == null) return;
            if (Application.isPlaying) Destroy(_canvas.gameObject);
            else DestroyImmediate(_canvas.gameObject);
        }

        /// <summary>Side of a nail's picture, its head and shadow included, in the board's units.</summary>
        public static float NailPictureSize(RoleBoardArt _art, RoleBoardPlan _plan) => _art.nailHead * _plan.Unit / 0.56f;

        private void LateUpdate()
        {
            if (_over != null) Refresh(Time.deltaTime);
        }

        private void Refresh(float _seconds)
        {
            // Unity ignores overrideSorting on a canvas that is not active yet (the bar is built under a hidden parent).
            KeepOrder(_overCanvas, ThreadOrder);
            KeepOrder(_glowCanvas, GlowOrder);

            bool _anyAwake = false;
            foreach (Pinned _print in _prints)
            {
                if (_print.Object == null) return; // the bar is being taken down
                bool _awake = _print.Object.IsAwakeShown;
                if (_awake && !_print.Awake) _print.AwakeSince = Time.time;
                _print.Awake = _awake;
                _anyAwake |= _awake;
            }

            bool _moved = !_drawn;
            foreach (Pinned _print in _prints)
            {
                LightPrint(_print, _anyAwake, _seconds);
                _moved |= FollowNail(_print) || Shake(_print) != 0f;
            }
            if (_moved) DrawThreads();
            _drawn = !_moved || !AnyShaking();
        }

        private bool AnyShaking()
        {
            foreach (Pinned _print in _prints) if (Shake(_print) != 0f) return true;
            return false;
        }

        private static float Shake(Pinned _print)
        {
            float _since = Time.time - _print.AwakeSince;
            if (!_print.Awake || _since > ShakeSeconds) return 0f;
            return ShakeSize * Mathf.Exp(-_since * ShakeFade) * Mathf.Sin(_since * ShakeSpeed + 0.4f);
        }

        // The print of a role that is awake (several can be at once) comes forward, hangs straight and is lit from behind; the
        // others lose some light.
        private void LightPrint(Pinned _print, bool _anyAwake, float _seconds)
        {
            _print.AwakeShare = Ease(_print.AwakeShare, _print.Awake ? 1f : 0f, 6f, _seconds);
            _print.Shaded = Ease(_print.Shaded, _anyAwake && !_print.Awake && !_print.Object.IsHovered ? 1f : 0f, 5f, _seconds);
            _print.Root.localScale = Vector3.one * (1f + AwakeGrowth * _print.AwakeShare);
            _print.Root.anchoredPosition = new Vector2(_print.Slot.X, _print.Slot.Y + AwakeRise * _plan.Unit * _print.AwakeShare);
            _print.Root.localRotation = Quaternion.Euler(0f, 0f, _print.Slot.Tilt * (1f - _print.AwakeShare));
            _print.Object.SetLight(Mathf.Lerp(1f, _art.othersShade, _print.Shaded));
            Color _light = _art.glowColour;
            _light.a *= _print.AwakeShare;
            _print.Glow.enabled = _light.a > 0f;
            _print.Glow.color = _light;
        }

        private static float Ease(float _from, float _to, float _speed, float _seconds)
        {
            float _next = Mathf.Lerp(_from, _to, Mathf.Clamp01(_seconds * _speed));
            return Mathf.Abs(_next - _to) < 0.002f ? _to : _next;
        }

        // The nail drawn over the thread's end stays on the print's own. True when it moved.
        private bool FollowNail(Pinned _print)
        {
            Camera _camera = Camera.main;
            float _nearer = 1f;
            Vector3 _nail = _print.Object.NailWorldPosition;
            if (_camera != null) _nail = SeenOnBoard(_over, _camera.transform.position, _nail, out _nearer);
            Vector2 _at = _over.InverseTransformPoint(_nail);
            float _scale = _print.Object.NailWorldScale * _nearer / Mathf.Max(1e-6f, _over.lossyScale.x);
            if ((_at - _print.NailAt).sqrMagnitude < 1e-4f && Mathf.Abs(_scale - _print.NailScale) < 1e-3f) return false;
            _print.NailAt = _at;
            _print.NailScale = _scale;
            _print.Nail.anchoredPosition = _at;
            _print.Nail.localScale = Vector3.one * _scale;
            return true;
        }

        /// <summary>
        /// The point of the board that <paramref name="_eye"/> sees behind <paramref name="_point"/>: a print lifted off the
        /// board is nearer, and its thread, drawn on the board, must still end at its nail on the screen.
        /// <paramref name="_ratio"/>: how much farther that point is, so how much bigger to draw there.
        /// </summary>
        public static Vector3 SeenOnBoard(Transform _board, Vector3 _eye, Vector3 _point, out float _ratio)
        {
            _ratio = 1f;
            Vector3 _way = _point - _eye;
            float _facing = Vector3.Dot(_way, _board.forward);
            if (Mathf.Abs(_facing) < 1e-5f) return _point; // seen edge on
            float _far = Vector3.Dot(_board.position - _eye, _board.forward) / _facing;
            if (_far <= 0f) return _point;
            _ratio = _far;
            return _eye + _way * _far;
        }

        private void DrawThreads()
        {
            _strands.Clear();
            for (int _g = 1; _g < _badges.Count; _g++)
            {
                _strands.Add(new RoleThreadGraphic.Strand(_badges[_g - 1], _badges[_g], LinkSag * _plan.Unit, _art.linkWidth * _plan.Unit));
            }
            foreach (Pinned _print in _prints)
            {
                _strands.Add(new RoleThreadGraphic.Strand(_print.Badge, _print.NailAt, 0f, _art.threadWidth * _plan.Unit, Shake(_print) * _plan.Unit));
            }
            _threadShadows.Show(_strands);
            _threads.Show(_strands);
        }

        // ---- building

        private void AddBadge(Sprite _picture, Vector2 _at)
        {
            float _size = _plan.BadgeSize;
            Image _shadow = NewImage(_over, "BadgeShadow", _art.badgeShadow, _art.material);
            Put(_shadow, _at, _size * 2f);
            Image _edge = NewImage(_over, "BadgeEdge", _art.badgeEdge, _art.material);
            Put(_edge, _at + new Vector2(0f, -1.1f * _plan.Unit), _size);
            Image _badge = NewImage(_over, "Badge", _picture, _art.material);
            _badge.preserveAspect = true;
            _badge.enabled = _picture != null;
            Put(_badge, _at, _size);
        }

        private static void Put(Image _image, Vector2 _at, float _size)
        {
            _image.rectTransform.anchoredPosition = _at;
            _image.rectTransform.sizeDelta = new Vector2(_size, _size);
        }

        private Canvas NewCanvas(string _name, int _order)
        {
            var _go = new GameObject(_name, typeof(RectTransform), typeof(Canvas), typeof(LayoutElement));
            _go.layer = gameObject.layer;
            _go.GetComponent<LayoutElement>().ignoreLayout = true;
            var _rect = (RectTransform)_go.transform;
            _rect.SetParent(transform, false);
            _rect.anchorMin = _rect.anchorMax = _rect.pivot = new Vector2(0.5f, 0.5f);
            _rect.anchoredPosition = Vector2.zero;
            _rect.sizeDelta = Vector2.zero;
            var _canvas = _go.GetComponent<Canvas>();
            // The lit UI shader reads the normal.
            _canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            KeepOrder(_canvas, _order);
            return _canvas;
        }

        private static void KeepOrder(Canvas _canvas, int _order)
        {
            if (_canvas.overrideSorting && _canvas.sortingOrder == _order) return;
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = _order;
        }

        private RoleThreadGraphic NewThreads(string _name, Texture _picture, float _wider, Vector2 _moved, Color _colour)
        {
            var _go = new GameObject(_name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RoleThreadGraphic));
            _go.layer = gameObject.layer;
            _go.transform.SetParent(_over, false);
            var _graphic = _go.GetComponent<RoleThreadGraphic>();
            _graphic.rectTransform.sizeDelta = Vector2.zero;
            _graphic.material = _art.material;
            _graphic.color = _colour;
            _graphic.Dress(_picture, _wider, _moved);
            return _graphic;
        }

        private static Image NewImage(Transform _parent, string _name, Sprite _sprite, Material _material)
        {
            var _go = new GameObject(_name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _go.layer = _parent.gameObject.layer;
            _go.transform.SetParent(_parent, false);
            var _image = _go.GetComponent<Image>();
            _image.sprite = _sprite;
            if (_material != null) _image.material = _material;
            _image.raycastTarget = false;
            return _image;
        }
    }
}
