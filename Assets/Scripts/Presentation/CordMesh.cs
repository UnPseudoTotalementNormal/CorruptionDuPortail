using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    /// <summary>
    /// A telephone cord: a thin tube wound along a path, its two ends straight so they run into what they hang from. The mesh is
    /// rewritten in place (<see cref="Write"/>), so the cord can run out along the table and shake with a voice.
    /// </summary>
    internal sealed class CordMesh
    {
        private const int Sides = 6;
        private const int StepsPerTurn = 10;

        private readonly Mesh _mesh;
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<int> _triangles = new();
        private readonly List<Vector3> _line = new();
        private readonly List<float> _length = new();

        public CordMesh(string _name)
        {
            _mesh = new Mesh { name = _name };
            _mesh.MarkDynamic();
            _mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        }

        public Mesh Mesh => _mesh;

        /// <param name="_through">The points the cord goes through.</param>
        /// <param name="_wire">Radius of the wire itself.</param>
        /// <param name="_coil">Radius of its turns.</param>
        /// <param name="_pitch">Length along the path of one turn.</param>
        /// <param name="_share">How much of it has run out, 0 to 1.</param>
        /// <param name="_shake">How far the whole cord swings sideways (a voice), and where it is in that swing.</param>
        public void Write(IReadOnlyList<Vector3> _through, float _wire, float _coil, float _pitch, float _share = 1f, float _shake = 0f, float _phase = 0f)
        {
            Follow(_through);
            _vertices.Clear();
            _normals.Clear();
            _triangles.Clear();
            float _total = _length[_length.Count - 1];
            float _end = _total * Mathf.Clamp01(_share);
            float _step = _pitch / StepsPerTurn;
            int _count = Mathf.Max(2, Mathf.CeilToInt(_end / _step) + 1);
            int _at = 0;
            Vector3 _before = Vector3.zero;
            var _points = new Vector3[_count];
            for (int _i = 0; _i < _count; _i++)
            {
                float _s = Mathf.Min(_i * _step, _end);
                while (_at < _length.Count - 2 && _length[_at + 1] < _s) _at++;
                float _span = Mathf.Max(1e-5f, _length[_at + 1] - _length[_at]);
                Vector3 _along = (_line[_at + 1] - _line[_at]) / _span;
                Vector3 _side = Vector3.Cross(Vector3.up, _along).normalized;
                Vector3 _up = Vector3.Cross(_along, _side);
                float _ends = Mathf.Clamp01(Mathf.Min(_s, _total - _s) / (_pitch * 2.5f));
                float _angle = _s / _pitch * 2f * Mathf.PI;
                _points[_i] = Vector3.Lerp(_line[_at], _line[_at + 1], (_s - _length[_at]) / _span)
                              + (_side * Mathf.Cos(_angle) + _up * Mathf.Sin(_angle)) * (_coil * _ends)
                              + _side * (_shake * _ends * Mathf.Sin(_s * 1.7f - _phase));
            }
            for (int _i = 0; _i < _count; _i++)
            {
                Vector3 _along = (_points[Mathf.Min(_i + 1, _count - 1)] - _points[Mathf.Max(_i - 1, 0)]).normalized;
                // Carried along from one ring to the next, so the tube never twists on itself.
                Vector3 _side = _i == 0 ? Vector3.Cross(_along, Mathf.Abs(_along.y) > 0.9f ? Vector3.right : Vector3.up) : _before - _along * Vector3.Dot(_before, _along);
                _side.Normalize();
                _before = _side;
                Vector3 _up = Vector3.Cross(_along, _side);
                for (int _k = 0; _k < Sides; _k++)
                {
                    float _a = _k * 2f * Mathf.PI / Sides;
                    Vector3 _out = _side * Mathf.Cos(_a) + _up * Mathf.Sin(_a);
                    _vertices.Add(_points[_i] + _out * _wire);
                    _normals.Add(_out);
                    if (_i == 0) continue;
                    int _b = (_i - 1) * Sides, _c = _i * Sides, _n = (_k + 1) % Sides;
                    _triangles.Add(_b + _k); _triangles.Add(_b + _n); _triangles.Add(_c + _k);
                    _triangles.Add(_c + _k); _triangles.Add(_b + _n); _triangles.Add(_c + _n);
                }
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
        }

        // A smooth line through the points (Catmull-Rom), with its length at each step.
        private void Follow(IReadOnlyList<Vector3> _through)
        {
            _line.Clear();
            _length.Clear();
            for (int _i = 0; _i < _through.Count - 1; _i++)
            {
                Vector3 _a = _through[Mathf.Max(_i - 1, 0)], _b = _through[_i], _c = _through[_i + 1], _d = _through[Mathf.Min(_i + 2, _through.Count - 1)];
                for (int _k = 0; _k < 24; _k++)
                {
                    float _u = _k / 24f, _u2 = _u * _u, _u3 = _u2 * _u;
                    _line.Add(0.5f * (2f * _b + (_c - _a) * _u + (2f * _a - 5f * _b + 4f * _c - _d) * _u2 + (3f * _b - _a - 3f * _c + _d) * _u3));
                }
            }
            _line.Add(_through[_through.Count - 1]);
            _length.Add(0f);
            for (int _i = 1; _i < _line.Count; _i++) _length.Add(_length[_i - 1] + Vector3.Distance(_line[_i - 1], _line[_i]));
        }
    }
}
