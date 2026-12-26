using System.Collections.Generic;
using UnityEngine;

namespace FX.Letter
{
    /// <summary>
    /// The burning letter's sparks and scraps: torn off where the front passes (<see cref="LetterBurnField"/>), carried up by
    /// the fire's air, gone within a second. One small mesh rebuilt each frame, drawn by LetterAsh.shader.
    /// </summary>
    public sealed class LetterAshes
    {
        private struct Bit
        {
            public Vector3 at, speed;
            public float age, life, size, heat, seed, turn, spin, tumble;
            public bool spark;
        }

        private struct Due
        {
            public float when;
            public Vector2 place;
            public bool spark;
        }

        public Mesh Mesh { get; } = new Mesh { name = "LetterAshes", hideFlags = HideFlags.DontSave };
        public int Alive => _bits.Count;

        private readonly List<Bit> _bits = new List<Bit>();
        private readonly List<Due> _due = new List<Due>();
        private readonly System.Random _dice;
        private readonly List<Vector3> _positions = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<Vector4> _data = new List<Vector4>();
        private readonly List<int> _triangles = new List<int>();
        private int _next;

        /// <param name="_lag">How long after the flame a scrap lets go (0 to 1 of the burn).</param>
        public LetterAshes(LetterBurnField _field, int _sparks, int _scraps, float _lag, int _seed)
        {
            _dice = new System.Random(_seed);
            Mesh.MarkDynamic();
            for (int i = 0; i < _sparks + _scraps; i++)
            {
                bool _spark = i < _sparks;
                var _place = new Vector2(Roll(0.02f, 0.98f), Roll(0.02f, 0.98f));
                float _later = _spark ? Roll(0f, 0.10f) : _lag * Roll(0.7f, 1.5f);
                _due.Add(new Due { when = _field.ArrivalAt(_place) + _later, place = _place, spark = _spark });
            }
            _due.Sort((a, b) => a.when.CompareTo(b.when));
        }

        private float Roll(float _from, float _to) => Mathf.Lerp(_from, _to, (float)_dice.NextDouble());

        public void Step(float _dt, float _now, float _width, Vector3 _corner, Vector3 _side, Vector3 _top, Vector3 _rise, Vector3 _eye, float _clock)
        {
            Vector3 _toEye = (_eye - (_corner + 0.5f * _side + 0.5f * _top)).normalized, _across = _side.normalized;
            for (; _next < _due.Count && _due[_next].when <= _now; _next++)
            {
                Tear(_due[_next], _width, _corner + _side * _due[_next].place.x + _top * _due[_next].place.y, _across, _rise, _toEye);
            }

            Vector3 _depth = Vector3.Cross(_rise, _across);
            for (int i = _bits.Count - 1; i >= 0; i--)
            {
                Bit b = _bits[i];
                b.age += _dt;
                if (b.age >= b.life)
                {
                    _bits.RemoveAt(i);
                    continue;
                }
                Vector3 q = b.at / _width * 3.1f;
                float s = b.seed * 40f;
                float _swirlX = Mathf.PerlinNoise(q.x + q.y + s, q.z * 1.1f + _clock * 1.3f) - 0.5f;
                float _swirlY = Mathf.PerlinNoise(q.z - q.y + 31f + s, q.x * 1.1f - _clock * 1.1f) - 0.5f;
                Vector3 _wind = (_rise * (b.spark ? 1.15f : 0.52f)
                                 + (_across * _swirlX + _rise * (_swirlY * 0.6f) + _depth * (_swirlY * 0.3f)) * (b.spark ? 3.0f : 1.9f)) * _width;
                b.speed += (_wind - b.speed) * (1f - Mathf.Exp(-_dt * (b.spark ? 3.2f : 2.4f)));
                b.at += b.speed * _dt;
                b.turn += b.spin * _dt;
                b.tumble += _dt * (2.5f + 4f * b.seed);
                b.heat = b.spark
                    ? Mathf.Pow(1f - b.age / b.life, 0.8f) * (0.75f + 0.5f * Mathf.PerlinNoise(_clock * 14f, s))
                    : Mathf.Exp(-b.age / 0.28f);
                _bits[i] = b;
            }
            Rebuild(_eye);
        }

        private void Tear(Due _what, float _width, Vector3 _at, Vector3 _across, Vector3 _rise, Vector3 _toEye)
        {
            bool _spark = _what.spark;
            _bits.Add(new Bit
            {
                at = _at + _toEye * (0.03f * _width),
                speed = (_rise * Roll(0.45f, 1.25f) + _across * Roll(-0.35f, 0.35f) + _toEye * Roll(-0.05f, 0.22f)) * (_width * (_spark ? 1.15f : 0.6f)),
                life = _spark ? Roll(0.35f, 1.05f) * (Roll(0f, 1f) < 0.12f ? 1.5f : 1f) : Roll(0.55f, 1.15f),
                size = _width * (_spark ? Roll(0.0045f, 0.0095f) : Mathf.Lerp(0.010f, 0.042f, Mathf.Pow(Roll(0f, 1f), 2.2f))),
                heat = 1f, seed = Roll(0f, 1f), turn = Roll(0f, 6.28f), spin = Roll(-3f, 3f), tumble = Roll(0f, 6.28f), spark = _spark,
            });
        }

        private void Rebuild(Vector3 _eye)
        {
            _positions.Clear();
            _uvs.Clear();
            _data.Clear();
            _triangles.Clear();
            foreach (Bit b in _bits)
            {
                Vector3 _toEye = (_eye - b.at).normalized, x, y;
                float _seen = 1f;
                if (b.spark)
                {
                    // A spark draws itself out along its way.
                    Vector3 _way = b.speed - Vector3.Dot(b.speed, _toEye) * _toEye;
                    float _pace = _way.magnitude;
                    y = _pace > 1e-4f ? _way / _pace : Vector3.Cross(_toEye, Vector3.right).normalized;
                    x = Vector3.Cross(y, _toEye) * b.size;
                    y *= b.size * Mathf.Clamp(1f + _pace / Mathf.Max(b.size, 1e-4f) * 0.006f, 1f, 3.2f);
                }
                else
                {
                    // A scrap turns on itself, seen now flat now from the edge, and shrinks as it goes to ash.
                    Vector3 a = Vector3.Cross(_toEye, Mathf.Abs(_toEye.x) < 0.9f ? Vector3.right : Vector3.up).normalized, c = Vector3.Cross(_toEye, a);
                    float _shrink = b.size * Mathf.Lerp(1f, 0.35f, b.age / b.life);
                    x = (a * Mathf.Cos(b.turn) + c * Mathf.Sin(b.turn)) * _shrink;
                    y = (c * Mathf.Cos(b.turn) - a * Mathf.Sin(b.turn)) * (_shrink * Mathf.Lerp(0.25f, 1f, Mathf.Abs(Mathf.Cos(b.tumble))));
                    _seen = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.55f, 1f, b.age / b.life));
                }
                int k = _positions.Count;
                _positions.Add(b.at - x - y);
                _positions.Add(b.at - x + y);
                _positions.Add(b.at + x + y);
                _positions.Add(b.at + x - y);
                _uvs.Add(new Vector2(0, 0));
                _uvs.Add(new Vector2(0, 1));
                _uvs.Add(new Vector2(1, 1));
                _uvs.Add(new Vector2(1, 0));
                var _bitData = new Vector4(b.heat, _seen, b.seed, b.spark ? 1f : 0f);
                for (int i = 0; i < 4; i++) _data.Add(_bitData);
                _triangles.Add(k);
                _triangles.Add(k + 1);
                _triangles.Add(k + 2);
                _triangles.Add(k);
                _triangles.Add(k + 2);
                _triangles.Add(k + 3);
            }
            Mesh.Clear();
            if (_positions.Count == 0) return;
            Mesh.SetVertices(_positions);
            Mesh.SetUVs(0, _uvs);
            Mesh.SetUVs(1, _data);
            Mesh.SetTriangles(_triangles, 0);
            Mesh.bounds = new Bounds(_eye, Vector3.one * 200f);
        }
    }
}
