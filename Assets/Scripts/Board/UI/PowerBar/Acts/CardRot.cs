using TransformComposition;
using UnityEngine;
using UnityEngine.Rendering;

namespace Board.UI.PowerBar.Acts
{
    /// <summary>
    /// What a corrupting power does to its target's card (maquettes objets-animes v1): veins that spread, a hole that opens, a
    /// tremor. Two sheets laid on the card's two faces (shader Corruption/Card Rot), so they turn over with it, and a layer
    /// of the card's transform compositor for the tremor. The flip itself is the card's own, when what was learnt shows.
    /// </summary>
    [RequireComponent(typeof(Card))]
    public class CardRot : MonoBehaviour
    {
        /// <summary>The card at one instant.</summary>
        public struct Look
        {
            public float Veins, Fade, Hole, Heat;
            /// <summary>World units.</summary>
            public Vector3 Offset;
            /// <summary>Radians.</summary>
            public float TiltX, TiltZ;
            /// <summary>Added to its size: -0.07 = 7 % smaller.</summary>
            public float Growth;
        }

        private const string LayerName = "Act";
        private const float OverTheFace = 0.03f; // the faces are 0.1 from the card's middle
        private const float FaceHeight = 0.1f;
        private const int SortingOrder = 2; // the card's canvases are at -1, 0 when it is hovered

        private static readonly int VeinsId = Shader.PropertyToID("_Veins");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int HoleId = Shader.PropertyToID("_Hole");
        private static readonly int HeatId = Shader.PropertyToID("_Heat");
        private static readonly int ClockId = Shader.PropertyToID("_Clock");
        private static readonly int RatioId = Shader.PropertyToID("_Ratio");

        private Card _card;
        private Material _material;
        private MeshRenderer[] _sheets;
        private Mesh _mesh;

        /// <summary>The card's middle, on the table.</summary>
        public Vector3 Middle => _rest;
        /// <summary>The card's size on the table (world units).</summary>
        public Vector2 Size { get; private set; }

        /// <summary>How far the act moves the card from its place right now (0 = not at all).</summary>
        public float Displacement
        {
            get
            {
                TransformLayer _layer = Tremor();
                return _layer.localPosition.magnitude + Quaternion.Angle(_layer.localRotation, Quaternion.identity) + (_layer.localScale - Vector3.one).magnitude;
            }
        }

        private Vector3 _rest;

        /// <summary>The rot of this card, clean, ready to be driven.</summary>
        public static CardRot On(Card _card, Material _source)
        {
            if (!_card.TryGetComponent(out CardRot _rot))
            {
                _rot = _card.gameObject.AddComponent<CardRot>();
                _rot.Build(_card, _source);
            }
            _rot.Measure();
            _rot.Clear();
            return _rot;
        }

        private void Build(Card _owner, Material _source)
        {
            _card = _owner;
            _material = new Material(_source) { hideFlags = HideFlags.DontSave };
            Rect _face = _card.FaceRect.rect;
            float _unit = _card.FaceRect.localScale.x;
            float _x = _face.width * _unit * 0.5f, _z = _face.height * _unit * 0.5f;
            _material.SetFloat(RatioId, _face.height / _face.width);
            _mesh = new Mesh { name = "CardRot", hideFlags = HideFlags.DontSave };
            _mesh.vertices = new[] { new Vector3(-_x, 0f, -_z), new Vector3(-_x, 0f, _z), new Vector3(_x, 0f, _z), new Vector3(_x, 0f, -_z) };
            _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();
            _sheets = new[] { Sheet("RotFront", 0f), Sheet("RotBack", 180f) };
        }

        private MeshRenderer Sheet(string _name, float _turn)
        {
            var _object = new GameObject(_name);
            _object.transform.SetParent(_card.FaceRect.parent, false);
            _object.transform.localRotation = Quaternion.Euler(0f, 0f, _turn);
            _object.transform.localPosition = Vector3.up * ((FaceHeight + OverTheFace) * (_turn > 0f ? -1f : 1f));
            _object.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var _sheet = _object.AddComponent<MeshRenderer>();
            _sheet.sharedMaterial = _material;
            _sheet.shadowCastingMode = ShadowCastingMode.Off;
            _sheet.receiveShadows = false;
            _sheet.sortingOrder = SortingOrder;
            _sheet.enabled = false;
            return _sheet;
        }

        // The card's place without its hover, its flip or the picker's lift: its Transform layer, where the board put it.
        private void Measure()
        {
            Transform _root = _card.transform;
            TransformLayer _place = _card.visualComponents.compositor.GetLayer(TransformCompositorComponent.BASE_TRANSFORM_LAYER_NAME);
            _rest = _root.parent ? _root.parent.TransformPoint(_place.localPosition) : _place.localPosition;
            Vector3 _scale = Vector3.Scale(_place.localScale, _root.parent ? _root.parent.lossyScale : Vector3.one);
            Rect _face = _card.FaceRect.rect;
            float _unit = _card.FaceRect.localScale.x;
            Size = new Vector2(_face.width * _unit * _scale.x, _face.height * _unit * _scale.z);
        }

        public void Pose(in Look _look, float _clock)
        {
            bool _seen = (_look.Veins > 0.001f && _look.Fade > 0.001f) || _look.Hole > 0.002f || _look.Heat > 0.002f;
            foreach (MeshRenderer _sheet in _sheets)
            {
                _sheet.enabled = _seen;
                _sheet.gameObject.layer = _card.gameObject.layer; // the picker moves the card to its own layer and back
            }
            if (_seen)
            {
                _material.SetFloat(VeinsId, _look.Veins);
                _material.SetFloat(FadeId, _look.Fade);
                _material.SetFloat(HoleId, _look.Hole);
                _material.SetFloat(HeatId, _look.Heat);
                _material.SetFloat(ClockId, _clock);
            }

            Vector3 _parentScale = _card.transform.parent ? _card.transform.parent.lossyScale : Vector3.one;
            TransformLayer _layer = Tremor();
            _layer.localPosition = new Vector3(_look.Offset.x / _parentScale.x, _look.Offset.y / _parentScale.y, _look.Offset.z / _parentScale.z);
            _layer.localRotation = Quaternion.Euler(_look.TiltX * Mathf.Rad2Deg, 0f, _look.TiltZ * Mathf.Rad2Deg);
            _layer.localScale = Vector3.one * (1f + _look.Growth);
        }

        // In the table's axes, whichever side the card shows.
        private TransformLayer Tremor()
        {
            TransformLayer _layer = _card.visualComponents.compositor.GetLayer(LayerName);
            _layer.compositeMode = CompositeMode.Global;
            return _layer;
        }

        /// <summary>The card as if nothing had happened to it.</summary>
        public void Clear()
        {
            if (!_card || _sheets == null)
            {
                return;
            }
            Pose(new Look { Fade = 1f }, 0f);
        }

        private void OnDestroy()
        {
            if (Application.isPlaying)
            {
                Destroy(_material);
                Destroy(_mesh);
            }
            else
            {
                DestroyImmediate(_material);
                DestroyImmediate(_mesh);
            }
        }
    }
}
