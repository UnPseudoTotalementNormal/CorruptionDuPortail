using UnityEngine;
using UnityEngine.UI;

namespace Presentation
{
    /// <summary>
    /// A soft shadow of this rect (mockups ui-jour-ombre v2 O6: the day rows cast it on the room behind them): its colour
    /// inside, fading to nothing across <see cref="Blur"/> on each side of the rect's edge (half its strength on the edge,
    /// a Gaussian blur of deviation Blur / 2 in steps, like a CSS drop-shadow of radius Blur). Vertex colours only, no
    /// texture, so any UI material that reads the vertex colour draws it.
    /// </summary>
    public class SoftShadowGraphic : MaskableGraphic
    {
        // Distance from the edge in blur radii (inside < 0) and the shadow's strength there (the Gaussian's tail).
        private static readonly float[] Steps = { -1f, -0.5f, 0f, 0.5f, 1f };
        private static readonly float[] Strength = { 0.977f, 0.841f, 0.5f, 0.159f, 0f };

        [Tooltip("Blur radius, in this rect's units: the shadow fades from full to nothing over twice this, across the edge.")]
        [SerializeField] private float _blur = 10f;

        public float Blur
        {
            get => _blur;
            set
            {
                if (Mathf.Approximately(_blur, value)) return;
                _blur = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper _vh)
        {
            _vh.Clear();
            Rect _r = GetPixelAdjustedRect();
            float _b = Mathf.Max(0f, _blur);
            // The inner ring cannot cross the middle of a small rect.
            float _inset = Mathf.Min(_b, Mathf.Min(_r.width, _r.height) / 2f);
            Color32 _colour = color;
            for (int _k = 0; _k < Steps.Length; _k++)
            {
                float _d = Steps[_k] < 0f ? Steps[_k] * _inset : Steps[_k] * _b;
                Color32 _c = _colour;
                _c.a = (byte)Mathf.RoundToInt(_colour.a * Strength[_k]);
                // Ring k, corners clockwise from the bottom left: vertices 4k..4k+3.
                _vh.AddVert(new Vector3(_r.xMin - _d, _r.yMin - _d), _c, Vector2.zero);
                _vh.AddVert(new Vector3(_r.xMin - _d, _r.yMax + _d), _c, Vector2.zero);
                _vh.AddVert(new Vector3(_r.xMax + _d, _r.yMax + _d), _c, Vector2.zero);
                _vh.AddVert(new Vector3(_r.xMax + _d, _r.yMin - _d), _c, Vector2.zero);
            }
            _vh.AddTriangle(0, 1, 2);
            _vh.AddTriangle(0, 2, 3);
            for (int _k = 0; _k < Steps.Length - 1; _k++)
            {
                int _in = 4 * _k, _out = 4 * (_k + 1);
                for (int _s = 0; _s < 4; _s++)
                {
                    int _n = (_s + 1) % 4;
                    _vh.AddTriangle(_out + _s, _out + _n, _in + _n);
                    _vh.AddTriangle(_out + _s, _in + _n, _in + _s);
                }
            }
        }
    }
}
