using System;
using UnityEngine;

namespace FX.Letter
{
    /// <summary>
    /// The path of the fire over the envelope: when the flame reaches each point (0 to 1), from one corner, faster along the
    /// edges and upwards, held back by the paper's uneven thickness. The paper (LetterPaper.shader), the flames
    /// (LetterFire.compute), the scraps and the light all read this one map, so everything follows the same front.
    /// </summary>
    public sealed class LetterBurnField
    {
        public const int Width = 192, Height = 108;
        private const float Never = 1e6f;

        /// <summary>r: arrival (0 to 1). gb: the way the fire travels there, packed. a: how slow it goes (half).</summary>
        public Color[] Pixels { get; }
        /// <summary>Every arrival, sorted: how much of the letter is on fire at a given moment.</summary>
        private readonly float[] _sorted;

        public LetterBurnField(Vector2 _start, float _seed)
        {
            Pixels = Pack(Arrivals(_start, _seed));
            _sorted = new float[Pixels.Length];
            for (int i = 0; i < _sorted.Length; i++) _sorted[i] = Pixels[i].r;
            Array.Sort(_sorted);
        }

        public float ArrivalAt(Vector2 _place) =>
            Pixels[Mathf.Clamp((int)(_place.y * Height), 0, Height - 1) * Width + Mathf.Clamp((int)(_place.x * Width), 0, Width - 1)].r;

        /// <summary>Share of the letter crossed by the front per unit of time around now (1 = its average pace).</summary>
        public float Burning(float _now)
        {
            const float _window = 0.12f;
            return (Reached(_now) - Reached(_now - _window)) / (float)_sorted.Length / _window;
        }

        /// <summary>The middle of what burns now, on the letter (0 to 1); false when nothing does.</summary>
        public bool Middle(float _now, out Vector2 _middle)
        {
            _middle = Vector2.zero;
            int _count = 0;
            for (int i = 0; i < Pixels.Length; i += 7)
            {
                if (Pixels[i].r < _now && Pixels[i].r > _now - 0.14f)
                {
                    _middle += new Vector2(i % Width / (float)Width, i / Width / (float)Height);
                    _count++;
                }
            }
            if (_count == 0) return false;
            _middle /= _count;
            return true;
        }

        public Texture2D ToTexture()
        {
            var _texture = new Texture2D(Width, Height, TextureFormat.RGBAHalf, true, true)
            {
                name = "LetterBurnField", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave,
            };
            _texture.SetPixels(Pixels);
            _texture.Apply(true);
            return _texture;
        }

        private int Reached(float _now)
        {
            int _index = Array.BinarySearch(_sorted, _now);
            return _index < 0 ? ~_index : _index;
        }

        private static float[] Arrivals(Vector2 _start, float _seed)
        {
            const float _cell = 1f / Width;
            var _slow = new float[Width * Height];
            var _time = new float[Width * Height];
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    float u = (x + 0.5f) / Width, v = (y + 0.5f) / Height, px = u * 1.78f;
                    float _paper = Noise(px * 2.6f + _seed, v * 2.6f) * 0.55f + Noise(px * 6.1f + 3f, v * 6.1f + _seed) * 0.30f + Noise(px * 14f, v * 14f + _seed) * 0.15f;
                    float _edge = Mathf.Min(Mathf.Min(u, 1 - u) * 1.78f, Mathf.Min(v, 1 - v));
                    float _speed = Mathf.Lerp(0.45f, 1.75f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.25f, 0.75f, _paper)))
                                   * (1f + 0.55f * Mathf.Exp(-_edge / 0.05f)) * Mathf.Lerp(0.85f, 1.2f, v);
                    _slow[y * Width + x] = _cell / _speed;
                    _time[y * Width + x] = Never;
                }
            }
            _time[Mathf.Clamp((int)(_start.y * Height), 0, Height - 1) * Width + Mathf.Clamp((int)(_start.x * Width), 0, Width - 1)] = 0f;
            // Fast sweeping: the first arrival at each cell from its neighbours, swept from the four corners in turn.
            for (int _pass = 0; _pass < 12; _pass++)
            {
                bool _right = (_pass & 1) == 0, _up = (_pass & 2) == 0;
                for (int a = 0; a < Height; a++)
                {
                    int y = _up ? a : Height - 1 - a;
                    for (int b = 0; b < Width; b++)
                    {
                        int x = _right ? b : Width - 1 - b, k = y * Width + x;
                        float _side = Mathf.Min(x > 0 ? _time[k - 1] : Never, x < Width - 1 ? _time[k + 1] : Never);
                        float _along = Mathf.Min(y > 0 ? _time[k - Width] : Never, y < Height - 1 ? _time[k + Width] : Never);
                        float s = _slow[k], d = _side - _along;
                        float _first = Mathf.Abs(d) >= s ? Mathf.Min(_side, _along) + s : 0.5f * (_side + _along + Mathf.Sqrt(2 * s * s - d * d));
                        if (_first < _time[k]) _time[k] = _first;
                    }
                }
            }
            return _time;
        }

        private static Color[] Pack(float[] _time)
        {
            float _last = Mathf.Max(_time);
            var _pixels = new Color[_time.Length];
            for (int y = 0; y < Height; y++)
            {
                int _down = Mathf.Max(y - 1, 0), _up = Mathf.Min(y + 1, Height - 1);
                for (int x = 0; x < Width; x++)
                {
                    int _left = Mathf.Max(x - 1, 0), _right = Mathf.Min(x + 1, Width - 1), k = y * Width + x;
                    float gx = (_time[y * Width + _right] - _time[y * Width + _left]) / _last * Width / (_right - _left);
                    float gy = (_time[_up * Width + x] - _time[_down * Width + x]) / _last * Width / (_up - _down);
                    float g = Mathf.Sqrt(gx * gx + gy * gy) + 1e-5f;
                    _pixels[k] = new Color(_time[k] / _last, gx / g * 0.5f + 0.5f, gy / g * 0.5f + 0.5f, Mathf.Min(g * 0.5f, 2f));
                }
            }
            return _pixels;
        }

        private static float Hash(float x, float y)
        {
            double v = Math.Sin(x * 127.1 + y * 311.7) * 43758.5453;
            return (float)(v - Math.Floor(v));
        }

        private static float Noise(float x, float y)
        {
            float i = Mathf.Floor(x), j = Mathf.Floor(y), f = x - i, g = y - j;
            f = f * f * (3 - 2 * f);
            g = g * g * (3 - 2 * g);
            return Mathf.Lerp(Mathf.Lerp(Hash(i, j), Hash(i + 1, j), f), Mathf.Lerp(Hash(i, j + 1), Hash(i + 1, j + 1), f), g);
        }
    }
}
