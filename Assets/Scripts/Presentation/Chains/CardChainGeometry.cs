using System.Collections.Generic;
using UnityEngine;

namespace Presentation.Chains
{
    /// <summary>
    /// The chains of a chained player's card (maquettes enchainement v5: Q2, a cross under the portrait's face): two turns of
    /// the artist's links laid round the card, over its face, round its edges and under it. Card space, inside its scaler:
    /// x = its width, z = its height, y = out of its face. Built once into an asset (<c>CardChainsAssetBuilder</c>).
    /// </summary>
    public static class CardChainGeometry
    {
        private const float HalfWidth = 3.15f;
        private const float HalfHeight = 4.4f;
        private const float Face = 0.1f;

        // Thinner than the cat's, beside the card's own size.
        private static readonly ChainGeometry.LinkSize Size = new(0.205f, 0.36f, 0.088f);

        // The links lie on alternate slants, like a chain put down on a table: how high their middle is.
        private const float Lying = Face + 0.215f;
        private const float EdgeRadius = 0.24f;

        /// <summary>A link of the winding: where it is, and when it comes (0 = first, 1 = last).</summary>
        public readonly struct WoundLink
        {
            public readonly ChainGeometry.LinkFrame Frame;
            public readonly float Order;

            public WoundLink(ChainGeometry.LinkFrame _frame, float _order)
            {
                Frame = _frame;
                Order = _order;
            }
        }

        public static ChainGeometry.LinkSize LinkSize => Size;

        /// <summary>The whole cross, link by link, one turn after the other.</summary>
        public static List<WoundLink> Cross()
        {
            var _links = new List<WoundLink>();
            const float _top = 0.35f, _bottom = -2.55f;
            Add(_links, Turn(new Vector2(-HalfWidth, _top), new Vector2(HalfWidth, _bottom), 0f, default), 0f, 0.45f);
            // The second one passes over the first where they cross.
            Add(_links, Turn(new Vector2(HalfWidth, _top), new Vector2(-HalfWidth, _bottom), 0.38f, new Vector2(0f, (_top + _bottom) * 0.5f)), 0.55f, 1f);
            return _links;
        }

        private static void Add(List<WoundLink> _links, List<Vector3> _path, float _from, float _to)
        {
            List<ChainGeometry.LinkFrame> _frames = Lay(_path);
            for (int _i = 0; _i < _frames.Count; _i++)
            {
                _links.Add(new WoundLink(_frames[_i], Mathf.Lerp(_from, _to, _i / (float)(_frames.Count - 1))));
            }
        }

        // One closed turn: over the face from a to b, round the edge, back under the card, round the other edge.
        private static List<Vector3> Turn(Vector2 _a, Vector2 _b, float _over, Vector2 _overAt)
        {
            var _path = new List<Vector3>();
            for (int _i = 0; _i <= 24; _i++)
            {
                Vector2 _p = Vector2.Lerp(_a, _b, _i / 24f);
                _path.Add(new Vector3(_p.x, Lying + _over * Mathf.Exp(-(_p - _overAt).sqrMagnitude / 0.55f), _p.y));
            }
            Edge(_path, _b, (_b - _a).normalized, 1f);
            _path.Add(new Vector3(_a.x, -Lying, _a.y));
            Edge(_path, _a, (_a - _b).normalized, -1f);
            _path.Add(_path[0]);
            return _path;
        }

        // Round an edge, from the face to the back (1) or from the back to the face (-1): half a circle outside the card.
        private static void Edge(List<Vector3> _path, Vector2 _at, Vector2 _out, float _side)
        {
            for (int _i = 1; _i < 8; _i++)
            {
                float _angle = Mathf.PI * (_i / 8f);
                Vector2 _p = _at + _out * (EdgeRadius * Mathf.Sin(_angle));
                _path.Add(new Vector3(_p.x, Lying * Mathf.Cos(_angle) * _side, _p.y));
            }
        }

        // A whole, even number of links along a closed path: no gap where the turn closes.
        private static List<ChainGeometry.LinkFrame> Lay(List<Vector3> _path)
        {
            var _sum = new float[_path.Count];
            for (int _i = 1; _i < _path.Count; _i++)
            {
                _sum[_i] = _sum[_i - 1] + Vector3.Distance(_path[_i - 1], _path[_i]);
            }
            float _total = _sum[_path.Count - 1];
            int _count = Mathf.Max(2, Mathf.RoundToInt(_total / Size.Pitch / 2f) * 2);
            float _pitch = _total / _count;
            Vector3 At(float _s)
            {
                _s = Mathf.Clamp(_s, 0f, _total);
                int _k = 0;
                while (_k < _path.Count - 2 && _sum[_k + 1] < _s)
                {
                    _k++;
                }
                return Vector3.Lerp(_path[_k], _path[_k + 1], (_s - _sum[_k]) / Mathf.Max(1e-6f, _sum[_k + 1] - _sum[_k]));
            }
            var _links = new List<ChainGeometry.LinkFrame>(_count);
            for (int _l = 0; _l < _count; _l++)
            {
                float _s = (_l + 0.5f) * _pitch;
                Vector3 _centre = At(_s);
                Vector3 _forward = (At(_s + 0.45f * _pitch) - At(_s - 0.45f * _pitch)).normalized;
                Vector3 _across = Vector3.Cross(Outward(_centre), _forward).normalized;
                // One slants one way, the next the other; a little uneven, like iron that fell there.
                float _slant = ((_l & 1) == 0 ? 42f : -48f) + 9f * Mathf.Sin(_l * 2.7f);
                _links.Add(new ChainGeometry.LinkFrame(_centre, _forward, Quaternion.AngleAxis(_slant, _forward) * _across));
            }
            return _links;
        }

        // Away from the card: up over its face, down under it, sideways along its edges.
        private static Vector3 Outward(Vector3 _p)
        {
            float _flat = Mathf.Clamp01(Mathf.Abs(_p.y) / Lying);
            Vector3 _edge = new(Mathf.Max(0f, Mathf.Abs(_p.x) - HalfWidth) * Mathf.Sign(_p.x), 0f,
                Mathf.Max(0f, Mathf.Abs(_p.z) - HalfHeight) * Mathf.Sign(_p.z));
            Vector3 _normal = Vector3.up * (Mathf.Sign(_p.y) * _flat);
            if (_edge.sqrMagnitude > 1e-8f)
            {
                _normal += _edge.normalized * (1f - _flat);
            }
            return _normal.sqrMagnitude > 1e-6f ? _normal.normalized : Vector3.up;
        }
    }
}
