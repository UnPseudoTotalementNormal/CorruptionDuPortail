using System;
using CorruptionDuPortail.Domain;
using UnityEngine;

namespace FX.Letter
{
    /// <summary>
    /// The sheet the player writes on: hand-cut edges, a slight wave, and a soft fold in its middle that brings its lower half
    /// up over the text. In pixels, from the middle of its top edge (x right, y up, -z to the reader).
    /// </summary>
    public sealed class LetterSheet : IDisposable
    {
        private const int Across = 26, Down = 70;
        private const float FoldRadius = 5.5f, Lag = 0.75f;
        private const float Width = (float)LetterWritingTimeline.SheetWidth, Height = (float)LetterWritingTimeline.SheetHeight;

        private readonly Mesh _mesh;
        private readonly Vector3[] _points = new Vector3[(Across + 1) * (Down + 1)];
        private float _fold = float.NaN;

        public Transform Root { get; }
        /// <summary>The points of the sheet, row by row downwards (tests).</summary>
        public Vector3[] Points => _points;
        public static int Columns => Across + 1;
        public static int Rows => Down + 1;
        /// <summary>The half that moves: how high it stands above the other, and where it is (left, bottom, right, top), from the top edge.</summary>
        public float FoldLift { get; private set; }
        public Vector4 FoldArea { get; private set; }

        public LetterSheet(Transform _parent, Material _paper, int _layer)
        {
            Root = LetterParts.Child("Sheet", _parent, _layer);
            _mesh = LetterParts.NewMesh("LetterSheet");
            _mesh.MarkDynamic();
            var _uv = new Vector2[_points.Length];
            for (int j = 0; j <= Down; j++)
            {
                for (int i = 0; i <= Across; i++) _uv[j * (Across + 1) + i] = new Vector2(i / (float)Across, 1f - j / (float)Down);
            }
            _mesh.vertices = _points;
            _mesh.uv = _uv;
            _mesh.triangles = LetterParts.Grid(Across, Down);
            LetterParts.Draw("Paper", Root, _mesh, _paper, _layer);
            SetFold(0f);
        }

        public void Dispose()
        {
            LetterFireSim.Discard(_mesh);
            if (Root != null) LetterFireSim.Discard(Root.gameObject);
        }

        /// <summary>0 = flat, 1 = folded in two.</summary>
        public void SetFold(float _share)
        {
            if (_share == _fold)
            {
                return;
            }
            _fold = _share;
            const float _middle = Height * 0.5f, _step = Height / Down;
            float _flat = 1f - _share, y = 0f, z = 0f, _top = float.MinValue, _bottom = float.MaxValue, _lift = 0f;
            for (int j = 0; j <= Down; j++)
            {
                float d = j * _step;
                for (int i = 0; i <= Across; i++)
                {
                    float u = i / (float)Across, _side = Mathf.Abs(2f * u - 1f);
                    float x = (u - 0.5f) * Width + (i == 0 ? Cut(j) : i == Across ? Cut(j + 90) : 0f);
                    float _wave = _flat * (5f * Mathf.Sin(u * 4.2f + 0.6f) * Mathf.Sin(d / Height * 3.4f + 0.5f) + 7f * _side * _side * _side);
                    _points[j * (Across + 1) + i] = new Vector3(x, y + (j == 0 ? Cut(i + 200) : j == Down ? Cut(i + 260) : 0f), -(z + _wave));
                }
                if (d > _middle + FoldRadius)
                {
                    _top = Mathf.Max(_top, y);
                    _bottom = Mathf.Min(_bottom, y);
                    _lift = Mathf.Max(_lift, z);
                }
                // The angle turns around the middle ; the end of the sheet lags behind.
                float m = d + _step * 0.5f;
                float a = _share * Mathf.PI * Mathf.InverseLerp(_middle - FoldRadius, _middle + FoldRadius, m);
                if (m > _middle) a -= Lag * Mathf.Sin(Mathf.PI * _share) * (m - _middle) / _middle;
                y -= Mathf.Cos(a) * _step;
                z += Mathf.Sin(a) * _step;
            }
            FoldLift = _lift * 0.5f;
            FoldArea = new Vector4(-Width * 0.5f, _bottom, Width * 0.5f, _top);
            _mesh.vertices = _points;
            _mesh.RecalculateNormals();
        }

        // A fixed noise along the border, one or two pixels: cut by hand.
        private static float Cut(int i) => 1.5f * Mathf.Sin(i * 0.55f) * Mathf.Sin(i * 0.17f + 2f) + 0.5f * Mathf.Sin(i * 1.3f + 1f);
    }
}
