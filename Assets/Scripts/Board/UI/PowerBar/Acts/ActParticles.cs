using System.Collections.Generic;
using CorruptionDuPortail.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace Board.UI.PowerBar.Acts
{
    /// <summary>
    /// The sparks, smoke and glows of the power objects (shader Corruption/Act Particles): every frame each one is added
    /// again where it is at that instant, then all are drawn at once. An object of its own, never under the power object,
    /// whose renderers are outlined, coated in slime and hovered.
    /// </summary>
    public class ActParticles : MonoBehaviour
    {
        public enum Look { Spark, Smoke, Glow }

        // Over the cards (their canvases are at -1 and 0) and what is laid on them.
        private const int SortingOrder = 20;
        private const float Faintest = 0.004f;

        private readonly List<Vector3> _centres = new();
        private readonly List<Vector2> _corners = new();
        private readonly List<Vector3> _looks = new();
        private readonly List<Color> _colours = new();
        private readonly List<int> _triangles = new();
        private Mesh _mesh;
        private MeshRenderer _renderer;

        public int Count => _centres.Count / 4;

        public static ActParticles Create(string _name, Material _material, int _layer)
        {
            var _object = new GameObject(_name) { layer = _layer };
            var _particles = _object.AddComponent<ActParticles>();
            _particles._mesh = new Mesh { name = _name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt16 };
            _particles._mesh.MarkDynamic();
            _object.AddComponent<MeshFilter>().sharedMesh = _particles._mesh;
            _particles._renderer = _object.AddComponent<MeshRenderer>();
            _particles._renderer.sharedMaterial = _material;
            _particles._renderer.shadowCastingMode = ShadowCastingMode.Off;
            _particles._renderer.receiveShadows = false;
            _particles._renderer.sortingOrder = SortingOrder;
            return _particles;
        }

        private void OnDestroy()
        {
            if (Application.isPlaying)
            {
                Destroy(_mesh);
            }
            else
            {
                DestroyImmediate(_mesh);
            }
        }

        public void Begin()
        {
            _centres.Clear();
            _corners.Clear();
            _looks.Clear();
            _colours.Clear();
            _triangles.Clear();
        }

        public void Add(Vector3 _position, float _size, float _strength, Look _look, Color _colour)
        {
            if (_strength <= Faintest || _size <= 0f)
            {
                return;
            }
            int _first = _centres.Count;
            for (int _i = 0; _i < 4; _i++)
            {
                _centres.Add(_position);
                _corners.Add(new Vector2(_i == 0 || _i == 3 ? -1f : 1f, _i < 2 ? -1f : 1f));
                _looks.Add(new Vector3(_size, _strength, (float)_look));
                _colours.Add(_colour);
            }
            _triangles.Add(_first);
            _triangles.Add(_first + 1);
            _triangles.Add(_first + 2);
            _triangles.Add(_first);
            _triangles.Add(_first + 2);
            _triangles.Add(_first + 3);
        }

        public void End()
        {
            _renderer.enabled = _centres.Count > 0;
            _mesh.Clear();
            if (_centres.Count == 0)
            {
                return;
            }
            _mesh.SetVertices(_centres);
            _mesh.SetUVs(0, _corners);
            _mesh.SetUVs(1, _looks);
            _mesh.SetColors(_colours);
            _mesh.SetTriangles(_triangles, 0, false);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f); // the quads are opened on the GPU, and they are few
        }

        /// <summary>A puff around <paramref name="_origin"/>, <paramref name="_since"/> seconds after it went off.</summary>
        public void Puff(int _count, float _since, Vector3 _origin, Look _look, Color _colour, float _speed, float _height, float _length,
            float _size, float _strength)
        {
            for (int _i = 0; _i < _count; _i++)
            {
                float _angle = ActCurves.Hash(_i + 3) * Mathf.PI * 2f;
                float _q = _since / (_length * (0.6f + 0.6f * ActCurves.Hash(_i + 80)));
                if (_q <= 0f || _q >= 1f)
                {
                    continue;
                }
                float _reach = _speed * (0.35f + ActCurves.Hash(_i + 20)) * ActCurves.Out(_q);
                Vector3 _offset = new Vector3(Mathf.Cos(_angle) * _reach, _height * ActCurves.Hash(_i + 50) * Mathf.Sin(Mathf.PI * _q),
                    Mathf.Sin(_angle) * _reach);
                Add(_origin + _offset, _size * (0.6f + ActCurves.Hash(_i + 9)), _strength * (1f - _q), _look, _colour);
            }
        }
    }
}
