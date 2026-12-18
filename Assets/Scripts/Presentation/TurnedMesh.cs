using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    /// <summary>
    /// Builds round shapes turned around the Y axis (frustums with their caps, flat quads), one submesh per material:
    /// the day's skip table (T27) and the message stand (vrac 09/12 M2) are turned with it.
    /// </summary>
    internal sealed class TurnedMesh
    {
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int>[] _triangles;

        private readonly int Segments; // around the axis

        public TurnedMesh(int _submeshes, int _segments = 48)
        {
            Segments = _segments;
            _triangles = new List<int>[_submeshes];
            for (int _i = 0; _i < _submeshes; _i++)
            {
                _triangles[_i] = new List<int>();
            }
        }

        public void AddFrustum(int _submesh, float _bottomRadius, float _bottomY, float _topRadius, float _topY)
        {
            Vector2 _slope = new Vector2(_topY - _bottomY, _bottomRadius - _topRadius).normalized;
            int _side = _vertices.Count;
            for (int _i = 0; _i <= Segments; _i++)
            {
                float _turn = (float)_i / Segments;
                Vector3 _out = Around(_turn);
                AddVertex(_out * _bottomRadius + Vector3.up * _bottomY, _out * _slope.x + Vector3.up * _slope.y, new Vector2(_turn * 3f, 0f));
                AddVertex(_out * _topRadius + Vector3.up * _topY, _out * _slope.x + Vector3.up * _slope.y, new Vector2(_turn * 3f, (_topY - _bottomY) / 7f));
            }
            for (int _i = 0; _i < Segments; _i++)
            {
                int _a = _side + _i * 2;
                // Wound to face outwards (vrac 09/12: the sides faced inwards, back-culled, the column read black).
                Triangle(_submesh, _a, _a + 3, _a + 1);
                Triangle(_submesh, _a, _a + 2, _a + 3);
            }
            AddCap(_submesh, _topRadius, _topY, true);
            AddCap(_submesh, _bottomRadius, _bottomY, false);
        }

        public void AddQuad(int _submesh, float _half, float _y)
        {
            int _start = _vertices.Count;
            AddVertex(new Vector3(-_half, _y, -_half), Vector3.up, new Vector2(0f, 0f));
            AddVertex(new Vector3(-_half, _y, _half), Vector3.up, new Vector2(0f, 1f));
            AddVertex(new Vector3(_half, _y, _half), Vector3.up, new Vector2(1f, 1f));
            AddVertex(new Vector3(_half, _y, -_half), Vector3.up, new Vector2(1f, 0f));
            Triangle(_submesh, _start, _start + 1, _start + 2);
            Triangle(_submesh, _start, _start + 2, _start + 3);
        }

        public Mesh ToMesh(string _name)
        {
            var _mesh = new Mesh { name = _name, subMeshCount = _triangles.Length };
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            for (int _i = 0; _i < _triangles.Length; _i++)
            {
                _mesh.SetTriangles(_triangles[_i], _i);
            }
            _mesh.RecalculateBounds();
            return _mesh;
        }

        private void AddCap(int _submesh, float _radius, float _y, bool _up)
        {
            int _centre = _vertices.Count;
            Vector3 _normal = _up ? Vector3.up : Vector3.down;
            AddVertex(Vector3.up * _y, _normal, new Vector2(0.5f, 0.5f));
            for (int _i = 0; _i <= Segments; _i++)
            {
                Vector3 _out = Around((float)_i / Segments);
                AddVertex(_out * _radius + Vector3.up * _y, _normal, new Vector2(0.5f + _out.x * 0.5f, 0.5f + _out.z * 0.5f));
            }
            for (int _i = 0; _i < Segments; _i++)
            {
                int _a = _centre + 1 + _i;
                if (_up) Triangle(_submesh, _centre, _a, _a + 1);
                else Triangle(_submesh, _centre, _a + 1, _a);
            }
        }

        private static Vector3 Around(float _turn)
        {
            float _angle = _turn * Mathf.PI * 2f;
            return new Vector3(Mathf.Sin(_angle), 0f, Mathf.Cos(_angle));
        }

        private void AddVertex(Vector3 _position, Vector3 _normal, Vector2 _uv)
        {
            _vertices.Add(_position);
            _normals.Add(_normal);
            _uvs.Add(_uv);
        }

        private void Triangle(int _submesh, int _a, int _b, int _c)
        {
            _triangles[_submesh].Add(_a);
            _triangles[_submesh].Add(_b);
            _triangles[_submesh].Add(_c);
        }
    }
}
