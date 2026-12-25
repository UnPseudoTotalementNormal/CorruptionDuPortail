using System.Collections.Generic;
using CorruptionDuPortail.Domain;
using UnityEngine;

namespace Presentation
{
    /// <summary>What the phone and its shelf are made of, wired on the <see cref="InkCallPhone"/>.</summary>
    [System.Serializable]
    public class PhoneShelfKit
    {
        [Tooltip("The old phone (PowerObject_Phone, the Messager's power object): its handset is the child named « Combine », its origin at the middle of the handle. Holds the place of Alex's phone.")]
        public GameObject phone;
        [Tooltip("The coiled cord, of the handset and along the table.")]
        public Material cord;
        [Tooltip("The plug at the other player's card.")]
        public Material brass;
    }

    /// <summary>
    /// The Messager's phone on the small table (maquettes messager-appel v1 to v3: F1, T3, L1, A1): a second round top folded
    /// under the table, which turns half round to bring an old phone beside it, its lamp lit once it is there; the bell shakes
    /// the handset, which lies down in front of the dial while the line is open; the cord then runs between the two rows of
    /// cards to the other player's card. It shows what it is told, instant by instant, and decides nothing.
    /// </summary>
    public class PhoneShelf : MonoBehaviour
    {
        /// <summary>Everything the picture depends on, at one instant, except the lines.</summary>
        public struct View
        {
            public PhoneShelfMotion.Pose pose;
            /// <summary>The lamp over the phone, 0 to 1.</summary>
            public float lamp;
            /// <summary>The bell, 0 silent to 1 in the middle of a ring.</summary>
            public float ring;
            /// <summary>Handset: 0 on its cradle, 1 lying in front of the dial.</summary>
            public float lifted;
            public float time;
        }

        /// <summary>One cord along the table, to the card of a player on the line.</summary>
        public struct Line
        {
            /// <summary>How much of it has run out, 0 to 1.</summary>
            public float share;
            /// <summary>His voice, 0 to 1: it shakes the cord.</summary>
            public float voice;
            /// <summary>Where it plugs in, on the edge of his card (world).</summary>
            public Vector3 plug;
            /// <summary>It comes in by the card's left edge instead of the edge along the lane.</summary>
            public bool fromLeft;
            /// <summary>The empty lane between the two rows of cards (world z) and the big table's left edge (world x).</summary>
            public float lane, tableEdge;
        }

        private const float ShelfThickness = 0.3f;
        private const float CardHalfPlug = 0.27f;
        // The night's camera hangs over the middle of the big table, far to the right: the phone leans that way to show its dial.
        private static readonly Quaternion PhoneLean = Quaternion.Euler(0f, (float)PhoneShelfPlace.PhoneYaw, -11f);
        // The model's dial looks away from the player: everything is posed in front of him, then turned.
        private static readonly Quaternion HalfTurn = Quaternion.Euler(0f, 180f, 0f);
        private static readonly Vector3 HandsetHome = new Vector3(0f, 1.62f, 0.22f);
        private static readonly Vector3 HandsetDown = new Vector3(0.06f, 0.24f, -1.36f);
        private static readonly Quaternion HandsetDownTurn = Quaternion.Euler(196f, 7f, 0f);

        private float _topY;
        private Transform _swing;
        private Transform _phone;
        private Transform _own;
        private Transform _model;
        private Transform _handset;
        private Light _light;
        private float _lightFull;
        private CordMesh _handsetCord;
        private Material _cordMaterial;
        private Material _plugMaterial;
        private Mesh _plugMesh;
        private Mesh _shelfMesh;
        private readonly List<(CordMesh cord, Transform root, Transform plug)> _lines = new();
        private readonly List<Vector3> _path = new();
        private readonly List<Vector3> _short = new();

        /// <summary>The phone's place on the shelf: its click target goes there.</summary>
        public Transform Phone => _phone;

        /// <summary>Where a power object of the bar stands in for the phone (it is made for a canvas lying on the table).</summary>
        public Transform DockPoint { get; private set; }

        public void Build(float _tableTop, Material _dark, Material _wood, PhoneShelfKit _kit, float _candelas)
        {
            _topY = _tableTop;
            _cordMaterial = _kit.cord;
            _plugMaterial = _kit.brass;
            _swing = Child("Shelf", transform);
            float _radius = (float)PhoneShelfPlace.ShelfRadius;
            var _round = new TurnedMesh(2, 72);
            _round.AddFrustum(0, _radius - 0.32f, -ShelfThickness - 0.16f, _radius - 0.14f, -ShelfThickness);
            _round.AddFrustum(1, _radius - 0.07f, -ShelfThickness, _radius, 0f);
            _shelfMesh = _round.ToMesh("PhoneShelf");
            Draw(_swing.gameObject, _shelfMesh, _dark, _wood);

            _phone = Child("Phone", _swing);
            _phone.localPosition = new Vector3((float)PhoneShelfPlace.PhoneX, 0f, (float)PhoneShelfPlace.PhoneZ);
            _phone.localRotation = PhoneLean;
            DockPoint = Child("Dock", _phone);
            DockPoint.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _own = Instantiate(_kit.phone, DockPoint, false).transform;
            _own.localPosition = Vector3.zero;
            foreach (Collider _collider in _own.GetComponentsInChildren<Collider>(true)) _collider.enabled = false;
            Use(null);

            _handsetCord = new CordMesh("PhoneCord");
            Draw(Child("Cord", _phone).gameObject, _handsetCord.Mesh, _cordMaterial);
            var _pin = new TurnedMesh(1, 20);
            _pin.AddFrustum(0, 0.13f, 0f, 0.11f, 0.12f);
            _plugMesh = _pin.ToMesh("PhonePlug");

            _light = Child("Lamp", _swing).gameObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = new Color(1f, 0.83f, 0.62f);
            _light.range = 7.5f;
            _light.shadows = LightShadows.None;
            _light.transform.localPosition = _phone.localPosition + new Vector3(0.5f, 1.75f, -1.7f);
            _lightFull = _candelas;
            Hide();
        }

        private void OnDestroy()
        {
            if (_shelfMesh != null) Destroy(_shelfMesh);
            if (_plugMesh != null) Destroy(_plugMesh);
            if (_handsetCord != null) Destroy(_handsetCord.Mesh);
            foreach (var (_cord, _root, _) in _lines)
            {
                Destroy(_cord.Mesh);
                if (_root != null) Destroy(_root.gameObject);
            }
        }

        /// <summary>The phone shown: a power object of the bar standing at <see cref="DockPoint"/>, or this shelf's own (null).</summary>
        public void Use(Transform _docked)
        {
            Transform _next = _docked != null ? _docked : _own;
            _own.gameObject.SetActive(_docked == null);
            if (_model == _next && _handset != null) return;
            _model = _next;
            _handset = null;
            foreach (Transform _part in _model.GetComponentsInChildren<Transform>(true))
            {
                if (_part.name == "Combine") _handset = _part;
            }
        }

        /// <summary>Nothing beside the table: by day, and at night while nobody needs the phone.</summary>
        public void Hide()
        {
            _swing.gameObject.SetActive(false);
            foreach (var (_, _root, _) in _lines) _root.gameObject.SetActive(false);
        }

        public void Show(in View _view, IReadOnlyList<Line> _calls)
        {
            _swing.gameObject.SetActive(true);
            PhoneShelfPlace.Middle(_view.pose.Turn, out double _x, out double _z);
            _swing.localPosition = new Vector3((float)_x, _topY - (float)PhoneShelfPlace.Drop(_view.pose.Climb), (float)_z);
            float _tremble = _view.ring * Mathf.Sin(_view.time * 77f);
            _swing.localRotation = Quaternion.Euler(0f, (float)PhoneShelfPlace.YawDegrees(_view.pose.Turn) + _tremble * 0.5f, 0f);

            PoseHandset(_view, _tremble);
            _light.intensity = _lightFull * _view.lamp * (0.6f + 0.4f * _view.ring);
            _light.enabled = _view.lamp > 0.001f;

            for (int _i = 0; _i < Mathf.Max(_calls.Count, _lines.Count); _i++)
            {
                if (_i >= _lines.Count) _lines.Add(NewLine());
                bool _open = _i < _calls.Count && _calls[_i].share > 0.001f;
                _lines[_i].root.gameObject.SetActive(_open);
                if (_open) Run(_lines[_i], _calls[_i], _view.time);
            }
        }

        // It jumps on its cradle with the bell, then lies down in front of the dial.
        private void PoseHandset(in View _view, float _tremble)
        {
            float _lift = Mathf.Clamp01(_view.lifted), _over = Mathf.Sin(_lift * Mathf.PI);
            Vector3 _home = HandsetHome + new Vector3(_tremble * 0.03f, _view.ring * 0.1f + Mathf.Abs(_tremble) * 0.05f, 0f);
            Vector3 _at = Vector3.Lerp(_home, HandsetDown, Smooth(_lift)) + new Vector3(0.1f, 1.1f, 0f) * _over;
            Quaternion _turn = Quaternion.Slerp(Quaternion.Euler(0f, 0f, _tremble * 3.2f), HandsetDownTurn, Smooth(_lift));
            if (_handset != null)
            {
                _handset.localPosition = HalfTurn * _at;
                _handset.localRotation = HalfTurn * _turn;
            }

            // From the phone's flank to the end of the handset, lying on the shelf in between.
            float _side = _lift < 0.5f ? -1f : 1f;
            Vector3 _from = new Vector3(1.05f * _side, 0.24f, 0.2f);
            Vector3 _ear = _at + _turn * new Vector3(_lift < 0.5f ? -1.08f : 1.12f, -0.12f, 0f);
            _short.Clear();
            _short.Add(_from);
            _short.Add(Vector3.Lerp(_from, _ear, 0.33f) + new Vector3(0.52f * _side, -0.02f, 0f));
            _short.Add(Vector3.Lerp(_from, _ear, 0.7f) + new Vector3(0.44f * _side, 0f, 0f));
            _short.Add(_ear);
            for (int _i = 1; _i < 3; _i++)
            {
                _short[_i] = new Vector3(_short[_i].x, Mathf.Max(0.12f, _short[_i].y * (0.25f + 0.75f * _over)), _short[_i].z);
            }
            _handsetCord.Write(_short, 0.026f, 0.072f, 0.13f);
        }

        // Out of the phone's back, over the big table's edge, along the empty lane between the rows, up to the card.
        private void Run((CordMesh cord, Transform root, Transform plug) _cord, in Line _line, float _time)
        {
            Vector3 _start = _phone.TransformPoint(new Vector3(0.95f, 0.3f, 0.55f));
            float _y = _line.plug.y, _lane = _line.lane, _edge = _line.tableEdge;
            float _last = _line.plug.x - (_line.fromLeft ? 2.1f : 1.05f);
            _path.Clear();
            _path.Add(_start);
            _path.Add(new Vector3((_start.x + _edge) * 0.5f, Mathf.Min(_start.y, _y) + 0.1f, Mathf.Lerp(_start.z, _lane, 0.5f)));
            _path.Add(new Vector3(_edge + 0.5f, _y, _lane + 0.3f));
            for (float _x = _edge + 1.7f; _x < _last - 0.9f; _x += 1.4f) _path.Add(new Vector3(_x, _y, _lane + 0.04f * Mathf.Sin(_x * 2.1f)));
            _path.Add(new Vector3(_last, _y, _lane));
            _path.Add(_line.fromLeft
                ? new Vector3(_line.plug.x - 0.9f, _y, Mathf.Lerp(_lane, _line.plug.z, 0.5f))
                : new Vector3(_line.plug.x - CardHalfPlug, _y, Mathf.Lerp(_lane, _line.plug.z, 0.3f)));
            _path.Add(_line.plug);
            _cord.cord.Write(_path, 0.055f, 0.125f, 0.22f, _line.share, 0.1f * _line.voice, _time * 22f);
            _cord.plug.gameObject.SetActive(_line.share > 0.995f);
            _cord.plug.position = _line.plug;
        }

        private (CordMesh cord, Transform root, Transform plug) NewLine()
        {
            var _cord = new CordMesh("PhoneLine");
            // In world space: the cord lies on the big table, not on the shelf.
            Transform _root = Child("PhoneLine", null);
            _root.gameObject.layer = gameObject.layer;
            Draw(_root.gameObject, _cord.Mesh, _cordMaterial);
            Transform _plug = Child("Plug", _root);
            Draw(_plug.gameObject, _plugMesh, _plugMaterial);
            return (_cord, _root, _plug);
        }

        private static float Smooth(float _x) => _x * _x * (3f - 2f * _x);

        private static Transform Child(string _name, Transform _parent)
        {
            Transform _child = new GameObject(_name).transform;
            _child.SetParent(_parent, false);
            return _child;
        }

        private static void Draw(GameObject _object, Mesh _mesh, params Material[] _materials)
        {
            _object.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _object.AddComponent<MeshRenderer>().sharedMaterials = _materials;
        }
    }
}
