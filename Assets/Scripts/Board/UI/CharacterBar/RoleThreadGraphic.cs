using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Board.UI.CharacterBar
{
    /// <summary>
    /// Threads stretched on the roles' board, in this rect's own space: each one a ribbon along its curve, the texture (a
    /// twisted thread seen from the side) running with it. Never a raycast target.
    /// </summary>
    public class RoleThreadGraphic : MaskableGraphic
    {
        /// <summary>One thread: its two ends, how low its middle hangs, its width, how far it trembles sideways.</summary>
        public readonly struct Strand
        {
            public readonly Vector2 From;
            public readonly Vector2 To;
            public readonly float Sag;
            public readonly float Width;
            public readonly float Shake;

            public Strand(Vector2 _from, Vector2 _to, float _sag, float _width, float _shake = 0f)
            {
                From = _from;
                To = _to;
                Sag = _sag;
                Width = _width;
                Shake = _shake;
            }

            /// <summary>The curve, 0 at one end, 1 at the other.</summary>
            public Vector2 At(float _t)
            {
                Vector2 _point = Vector2.LerpUnclamped(From, To, _t);
                _point.y += -Sag * 4f * _t * (1f - _t) + Shake * Mathf.Sin(Mathf.PI * _t);
                return _point;
            }
        }

        private const int Steps = 14;
        private readonly List<Strand> _strands = new();
        private Texture _texture;
        private float _widthScale = 1f;
        private Vector2 _offset;

        public override Texture mainTexture => _texture != null ? _texture : s_WhiteTexture;
        public int StrandCount => _strands.Count;

        /// <summary>What the ribbons are drawn with; a shadow is the same threads, wider and moved.</summary>
        public void Dress(Texture _picture, float _wider, Vector2 _moved)
        {
            _texture = _picture;
            _widthScale = _wider;
            _offset = _moved;
            raycastTarget = false;
            SetAllDirty();
        }

        public void Show(IReadOnlyList<Strand> _all)
        {
            _strands.Clear();
            for (int _i = 0; _i < _all.Count; _i++) _strands.Add(_all[_i]);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper _vh)
        {
            _vh.Clear();
            Color32 _colour = color;
            foreach (Strand _strand in _strands)
            {
                // A straight thread needs its two ends only.
                int _steps = Mathf.Approximately(_strand.Sag, 0f) && Mathf.Approximately(_strand.Shake, 0f) ? 1 : Steps;
                float _half = _strand.Width * _widthScale * 0.5f;
                float _perLength = 1f / Mathf.Max(0.001f, 2f * _strand.Width); // the texture is twice as long as it is wide
                float _length = 0f;
                int _first = _vh.currentVertCount;
                Vector2 _previous = _strand.At(0f);
                for (int _i = 0; _i <= _steps; _i++)
                {
                    float _t = _i / (float)_steps;
                    Vector2 _point = _strand.At(_t);
                    Vector2 _along = _strand.At(Mathf.Min(1f, _t + 0.01f)) - _strand.At(Mathf.Max(0f, _t - 0.01f));
                    Vector2 _side = _along.sqrMagnitude > 1e-8f ? new Vector2(-_along.y, _along.x).normalized * _half : Vector2.up * _half;
                    _length += Vector2.Distance(_previous, _point);
                    _previous = _point;
                    _vh.AddVert(_point + _side + _offset, _colour, new Vector4(_length * _perLength, 1f));
                    _vh.AddVert(_point - _side + _offset, _colour, new Vector4(_length * _perLength, 0f));
                    if (_i == 0) continue;
                    int _k = _first + 2 * _i;
                    _vh.AddTriangle(_k - 2, _k, _k + 1);
                    _vh.AddTriangle(_k - 2, _k + 1, _k - 1);
                }
            }
        }
    }
}
