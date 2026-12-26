using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FX.Letter
{
    /// <summary>
    /// The envelope of the small table with a flap that really opens: a back, a pocket cut in a V, a flap that bends on its
    /// hinge and the seal stuck to its tip. The model on the table is a closed block with its flap painted on. In the letter's
    /// own space (<see cref="LetterFlight.Size"/>, x right, y up, -z to the reader), closed it covers that model.
    /// </summary>
    public sealed class LetterEnvelope : IDisposable
    {
        private const int Across = 40, Down = 22, Steps = 48;
        private const float FlapReach = 0.66f, SealAt = 0.585f; // in heights of the envelope, from the hinge
        private const float Thickness = 0.022f;

        private readonly Mesh _backMesh, _pocketMesh, _flapMesh, _sealMesh;
        private readonly Transform _seal;
        private readonly Vector3[] _flapPoints = new Vector3[(Across + 1) * (Down + 1)];
        private readonly float[] _profileY = new float[Steps + 1], _profileZ = new float[Steps + 1];
        private float _flap = float.NaN;

        public Transform Root { get; }
        public Transform Seal => _seal;

        /// <param name="_inside">The same paper, darker: the bottom of the envelope.</param>
        /// <param name="_burning">The burning letter's mesh: its second part is the seal.</param>
        public LetterEnvelope(Transform _parent, Material _paper, Material _inside, Material _wax, Mesh _burning, int _layer)
        {
            Root = LetterParts.Child("Envelope", _parent, _layer);
            _backMesh = Back();
            _pocketMesh = Pocket();
            _flapMesh = Flap();
            _sealMesh = SealMesh(_burning);
            LetterParts.Draw("Back", Root, _backMesh, _inside, _layer);
            LetterParts.Draw("Pocket", Root, _pocketMesh, _paper, _layer);
            LetterParts.Draw("Flap", Root, _flapMesh, _paper, _layer);
            _seal = LetterParts.Draw("Seal", Root, _sealMesh, _wax, _layer).transform;
            SetFlap(0f);
        }

        public void Dispose()
        {
            foreach (Object _made in new Object[] { _backMesh, _pocketMesh, _flapMesh, _sealMesh }) LetterFireSim.Discard(_made);
            if (Root != null) LetterFireSim.Discard(Root.gameObject);
        }

        /// <summary>Opens the flap: 0 closed, about pi wide open behind the envelope (radians).</summary>
        public void SetFlap(float _angle)
        {
            if (_angle == _flap)
            {
                return;
            }
            _flap = _angle;
            float _lag = Bend(_angle), _stuck = Mathf.Max(0f, Mathf.Cos(_angle));
            for (int j = 0; j <= Down; j++)
            {
                for (int i = 0; i <= Across; i++)
                {
                    float u = i / (float)Across;
                    Vector3 _point = FlapPoint(FlapEdge(u) * j / Down, _stuck);
                    _point.x = (u - 0.5f) * LetterFlight.Size.x;
                    _flapPoints[j * (Across + 1) + i] = _point;
                }
            }
            _flapMesh.vertices = _flapPoints;
            _flapMesh.RecalculateNormals();
            float _tip = _angle + _lag * SealAt / FlapReach;
            Quaternion _turn = Quaternion.Euler(_tip * Mathf.Rad2Deg, 0f, 0f);
            _seal.localRotation = _turn;
            _seal.localPosition = FlapPoint(SealAt, _stuck);
        }

        // The flap's section from hinge to tip: its tip lags behind the hinge while it turns.
        private float Bend(float _angle)
        {
            float _lag = -0.42f * Mathf.Sin(_angle), _step = FlapReach / Steps;
            _profileY[0] = 0.5f;
            _profileZ[0] = -Thickness;
            for (int i = 0; i < Steps; i++)
            {
                float a = _angle + _lag * (i + 0.5f) / Steps;
                _profileY[i + 1] = _profileY[i] - Mathf.Cos(a) * _step;
                _profileZ[i + 1] = _profileZ[i] + Mathf.Sin(a) * _step;
            }
            return _lag;
        }

        // A point of the flap, `_from` heights away from its hinge. Closed, it lies over the pocket.
        private Vector3 FlapPoint(float _from, float _stuck)
        {
            float x = Mathf.Clamp01(_from / FlapReach) * Steps;
            int i = Mathf.Min(Steps - 1, (int)x);
            float y = Mathf.Lerp(_profileY[i], _profileY[i + 1], x - i), z = Mathf.Lerp(_profileZ[i], _profileZ[i + 1], x - i);
            z += _stuck * 0.084f * (1f - Mathf.Exp(-_from * 22f));
            return new Vector3(0f, y, -z) * LetterFlight.Size.y;
        }

        // How far down the flap and the opening of the pocket reach across the envelope: two rounded Vs, the flap covers the other.
        private static float FlapEdge(float u) => 0.10f + 0.56f * Vee(u, 0.006f);
        private static float PocketEdge(float u) => 0.025f + 0.40f * Vee(u, 0.012f);

        private static float Vee(float u, float _round)
        {
            float x = 2f * u - 1f;
            return (1f - Mathf.Sqrt(x * x + _round)) / (1f - Mathf.Sqrt(_round));
        }

        private static Mesh Back()
        {
            Vector2 _half = LetterFlight.Size * 0.5f;
            float z = Thickness * LetterFlight.Size.y;
            var _mesh = LetterParts.NewMesh("LetterEnvelopeBack");
            _mesh.vertices = new[] { new Vector3(-_half.x, _half.y, z), new Vector3(_half.x, _half.y, z), new Vector3(-_half.x, -_half.y, z), new Vector3(_half.x, -_half.y, z) };
            _mesh.uv = new[] { new Vector2(0f, 1f), Vector2.one, Vector2.zero, new Vector2(1f, 0f) };
            _mesh.uv3 = new[] { Vector2.one, Vector2.one, Vector2.one, Vector2.one };
            // Seen from inside the envelope: the reader sees its other face.
            _mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            _mesh.RecalculateNormals();
            return _mesh;
        }

        private static Mesh Pocket()
        {
            const int _across = 48, _down = 10;
            var _points = new Vector3[(_across + 1) * (_down + 1)];
            var _uv = new Vector2[_points.Length];
            var _edge = new Vector2[_points.Length];
            for (int j = 0; j <= _down; j++)
            {
                for (int i = 0; i <= _across; i++)
                {
                    float u = i / (float)_across, _top = 0.5f - PocketEdge(u), y = Mathf.Lerp(_top, -0.5f, j / (float)_down);
                    float z = 0.034f + 0.014f * Mathf.Sin(Mathf.PI * u) * Mathf.Sin(Mathf.PI * Mathf.Min(1f, j / 8f));
                    int k = j * (_across + 1) + i;
                    _points[k] = new Vector3((u - 0.5f) * LetterFlight.Size.x, y * LetterFlight.Size.y, -z * LetterFlight.Size.y);
                    _uv[k] = new Vector2(u, y + 0.5f);
                    _edge[k] = new Vector2(_top - y, 0f);
                }
            }
            var _mesh = LetterParts.NewMesh("LetterEnvelopePocket");
            _mesh.vertices = _points;
            _mesh.uv = _uv;
            _mesh.uv3 = _edge;
            _mesh.triangles = LetterParts.Grid(_across, _down);
            _mesh.RecalculateNormals();
            return _mesh;
        }

        private static Mesh Flap()
        {
            var _uv = new Vector2[(Across + 1) * (Down + 1)];
            var _edge = new Vector2[_uv.Length];
            for (int j = 0; j <= Down; j++)
            {
                for (int i = 0; i <= Across; i++)
                {
                    float u = i / (float)Across, _from = FlapEdge(u) * j / Down;
                    _uv[j * (Across + 1) + i] = new Vector2(u, 1f - _from);
                    _edge[j * (Across + 1) + i] = new Vector2(FlapEdge(u) - _from, 0f);
                }
            }
            var _mesh = LetterParts.NewMesh("LetterEnvelopeFlap");
            _mesh.MarkDynamic();
            _mesh.vertices = new Vector3[_uv.Length];
            _mesh.uv = _uv;
            _mesh.uv3 = _edge;
            _mesh.triangles = LetterParts.Grid(Across, Down);
            return _mesh;
        }

        private static Mesh SealMesh(Mesh _burning)
        {
            var _mesh = LetterParts.NewMesh("LetterSeal");
            _mesh.CombineMeshes(new[] { new CombineInstance { mesh = _burning, subMeshIndex = 1 } }, true, false);
            // Around its own middle, lying on the flap that carries it.
            _mesh.RecalculateBounds();
            Bounds _box = _mesh.bounds;
            Vector3[] _points = _mesh.vertices;
            var _foot = new Vector3(_box.center.x, _box.center.y, _box.max.z);
            for (int i = 0; i < _points.Length; i++) _points[i] -= _foot;
            _mesh.vertices = _points;
            return _mesh;
        }
    }

    /// <summary>What the envelope and the sheet are both made with.</summary>
    internal static class LetterParts
    {
        /// <summary>The parts move in their shader's space and their mesh: never culled, they are only there while shown.</summary>
        internal static readonly Bounds Everywhere = new Bounds(Vector3.zero, Vector3.one * 5000f);

        internal static Mesh NewMesh(string _name) => new Mesh { name = _name, hideFlags = HideFlags.DontSave, bounds = Everywhere };

        internal static Transform Child(string _name, Transform _parent, int _layer)
        {
            Transform _child = new GameObject(_name) { hideFlags = HideFlags.DontSave, layer = _layer }.transform;
            _child.SetParent(_parent, false);
            return _child;
        }

        internal static MeshRenderer Draw(string _name, Transform _parent, Mesh _mesh, Material _material, int _layer)
        {
            GameObject _part = Child(_name, _parent, _layer).gameObject;
            _part.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var _renderer = _part.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _mesh.bounds = Everywhere;
            return _renderer;
        }

        /// <summary>Two triangles per cell of a grid laid row by row downwards, facing the reader.</summary>
        internal static int[] Grid(int _across, int _down)
        {
            var _triangles = new int[_across * _down * 6];
            int t = 0;
            for (int j = 0; j < _down; j++)
            {
                for (int i = 0; i < _across; i++)
                {
                    int a = j * (_across + 1) + i, b = a + _across + 1;
                    _triangles[t++] = a;
                    _triangles[t++] = a + 1;
                    _triangles[t++] = b;
                    _triangles[t++] = a + 1;
                    _triangles[t++] = b + 1;
                    _triangles[t++] = b;
                }
            }
            return _triangles;
        }
    }
}
