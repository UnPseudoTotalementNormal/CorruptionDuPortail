using System.Collections.Generic;
using System.Linq;
using Board.CardComponents;
using NUnit.Framework;
using UI.BoardUI;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// The role picker's fan. Maquettes eventail-roles v1 (A1): with 9 roles the fixed spacing put Luma and Ugës off
    /// screen (report of 2026-11-20). v2 (H2 + Z1): the cards moved aside on hover, so sliding the mouse to the next
    /// card landed on another one that had moved (Poyo, 2026-11-21): now nothing moves but the hovered card, and the
    /// places at rest decide which card is under the pointer. 2026-12-25: going up onto the risen card lost it to a
    /// neighbour (L'Orpheline taken for the card on her right), it keeps it now.
    /// </summary>
    public class RoleFanLayoutTests
    {
        // The GameScene values, and what CardRoleAnimation does to the hovered card.
        private static RoleFanLayout.Settings Scene(bool _pinned = false) => new()
        {
            spacing = 5f, spacingAngle = 8f, maxSpan = _pinned ? 19f : 24f, maxTotalAngle = 36f, edgeDrop = 2f, heightStep = 0.15f,
            cardWidth = 6.3f, cardHeight = 8.8f, hoverSize = 1.22f, eyeHeight = Eye.y, hoverLift = 4f, hoverRaise = 0.3f,
            cardHoverScale = CardRoleAnimation.HOVER_ZOOM, cardHoverLift = CardRoleAnimation.HOVER_LIFT,
        };

        // The picker's centre in GameScene, seen by a camera 30 above the board looking straight down (measured in game on
        // 2026-12-25), and the pointer as CardPickerManager drives it: the hover, and from where it climbs.
        private static readonly Vector3 Eye = new(0f, 30.3f, 0f);
        private const float HALF_SCREEN = 1.2195f; // half the screen's width seen 1 away from the eye
        private const float PinnedEdge = (17f - 6.3f / 2f) / (30.3f - 9.5f);
        private static Vector3 Centre(bool _pinned = false) => new(_pinned ? -3f : 0f, 13.5f, -5.28f);

        private sealed class Pointer
        {
            public readonly RoleFanLayout.Settings settings;
            public readonly RoleFanLayout.Slot[] rest;
            private readonly Vector3 centre;
            private Vector2 climbFrom;
            public int hovered = -1;

            public Pointer(int _n, bool _pinned)
            {
                settings = Scene(_pinned);
                centre = Centre(_pinned);
                // A 16:9 screen, 1 % of it left free at its edges and before the pinned card (17, 9.5 in the scene).
                float _far = Eye.y - (centre.y + (_n - 1) * settings.heightStep + settings.hoverRaise);
                settings.minX = -HALF_SCREEN * 0.98f * _far;
                settings.maxX = (_pinned ? PinnedEdge - HALF_SCREEN * 0.02f : HALF_SCREEN * 0.98f) * _far;
                rest = RoleFanLayout.Compute(_n, -1, centre, settings);
            }

            public RoleFanLayout.Slot Drawn(int _i) =>
                RoleFanLayout.DrawnHovered(RoleFanLayout.Compute(rest.Length, _i, centre, settings)[_i], settings);

            /// <summary>A point of the screen, as the point of the plane at height 0 the eye sees there.</summary>
            public static Vector2 Seen(Vector3 _world) =>
                new Vector2(_world.x, _world.z) * (Eye.y / (Eye.y - _world.y));

            /// <summary>On a card of the fan at rest: <paramref name="_right"/> and <paramref name="_up"/> from its middle.</summary>
            public Vector2 On(int _i, float _right, float _up)
            {
                Vector2 _p = RoleFanLayout.Right(rest[_i].yaw) * _right + RoleFanLayout.Up(rest[_i].yaw) * _up;
                return Seen(rest[_i].position + new Vector3(_p.x, 0f, _p.y));
            }

            /// <summary>The middle of a card's visible strip at rest (the last one: the middle of the card).</summary>
            public Vector2 Strip(int _i, float _up = 0f) => On(_i,
                _i == rest.Length - 1 ? 0f : (-settings.cardWidth + rest[_i + 1].position.x - rest[_i].position.x) / 2f, _up);

            public void MoveTo(Vector2 _screen)
            {
                Vector2 PointAt(float _y) => _screen * ((Eye.y - _y) / Eye.y);
                bool _climbed = hovered >= 0 && RoleFanLayout.Climbed(climbFrom, PointAt(rest[hovered].position.y), rest[hovered].yaw);
                int _hit = RoleFanLayout.HitTest(rest, PointAt, settings, hovered, hovered >= 0 ? Drawn(hovered) : default, _climbed);
                bool _new = _hit != hovered;
                hovered = _hit;
                if (hovered < 0) return;
                Vector2 _point = PointAt(rest[hovered].position.y);
                climbFrom = _new ? _point : RoleFanLayout.Lowest(climbFrom, _point, rest[hovered].yaw);
            }

            public void Slide(Vector2 _from, Vector2 _to, List<int> _seen = null)
            {
                int _steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(_from, _to) / 0.1f));
                for (int _k = 0; _k <= _steps; _k++)
                {
                    int _before = hovered;
                    MoveTo(Vector2.Lerp(_from, _to, (float)_k / _steps));
                    if (hovered >= 0 && hovered != _before) _seen?.Add(hovered);
                }
            }
        }

        [Test]
        public void EveryCountFitsTheMaxSpan()
        {
            RoleFanLayout.Settings _s = Scene();
            for (int _n = 1; _n <= 18; _n++)
            {
                RoleFanLayout.Slot[] _slots = RoleFanLayout.Compute(_n, -1, Vector3.zero, _s);
                Assert.AreEqual(_n, _slots.Length);
                foreach (RoleFanLayout.Slot _slot in _slots)
                {
                    Assert.LessOrEqual(Mathf.Abs(_slot.position.x), _s.maxSpan / 2f + 1e-4f, $"{_n} roles");
                    Assert.LessOrEqual(Mathf.Abs(_slot.yaw), _s.maxTotalAngle / 2f + 1e-4f, $"{_n} roles");
                    Assert.IsFalse(float.IsNaN(_slot.position.x) || float.IsNaN(_slot.yaw), $"{_n} roles");
                }
            }
        }

        [Test]
        public void NineRolesTightenInsteadOfLeavingTheScreen()
        {
            RoleFanLayout.Settings _s = Scene();
            RoleFanLayout.Slot[] _slots = RoleFanLayout.Compute(9, -1, Vector3.zero, _s);
            float _span = _slots[8].position.x - _slots[0].position.x;
            Assert.AreEqual(_s.maxSpan, _span, 1e-3f, "9 cards at spacing 5 would span 40, more than the screen");
            Assert.Less(RoleFanLayout.Step(9, _s), _s.spacing);
        }

        [Test]
        public void FewRolesKeepTheirSpacing()
        {
            RoleFanLayout.Settings _s = Scene();
            Assert.AreEqual(_s.spacing, RoleFanLayout.Step(4, _s), 1e-4f);
        }

        [Test]
        public void HoveringACardMovesNoOtherOne([Values(3, 9, 11, 18)] int _n)
        {
            RoleFanLayout.Settings _s = Scene();
            RoleFanLayout.Slot[] _rest = RoleFanLayout.Compute(_n, -1, Vector3.zero, _s);
            for (int _h = 0; _h < _n; _h++)
            {
                RoleFanLayout.Slot[] _slots = RoleFanLayout.Compute(_n, _h, Vector3.zero, _s);
                for (int _i = 0; _i < _n; _i++)
                {
                    if (_i == _h) continue;
                    Assert.AreEqual(_rest[_i].position, _slots[_i].position, $"{_n} roles, card {_h} hovered: card {_i} moved");
                    Assert.AreEqual(_rest[_i].yaw, _slots[_i].yaw, 1e-5f);
                }
            }
        }

        [Test]
        public void TheHoveredCardIsDrawnAlongItsSlantAndInsideTheFan([Values(3, 9, 11, 18)] int _n, [Values] bool _pinned)
        {
            var _pointer = new Pointer(_n, _pinned);
            RoleFanLayout.Settings _s = _pointer.settings;
            for (int _h = 0; _h < _n; _h++)
            {
                RoleFanLayout.Slot _rest = _pointer.rest[_h], _drawn = _pointer.Drawn(_h);
                Vector2 _up = RoleFanLayout.Up(_rest.yaw);
                string _at = $"{_n} roles, card {_h} hovered";
                Assert.AreEqual(_rest.yaw, _drawn.yaw, 1e-5f, $"{_at}: keeps its angle");
                Assert.AreEqual(_rest.position.z + _up.y * _s.hoverLift, _drawn.position.z, 1e-3f, $"{_at}: rises");
                float _reach = _drawn.scale * (_s.cardWidth * _up.y + _s.cardHeight * Mathf.Abs(_up.x)) / 2f;
                Assert.GreaterOrEqual(_drawn.position.x - _reach, _s.minX - 1e-3f, $"{_at}: whole on the screen's left");
                Assert.LessOrEqual(_drawn.position.x + _reach, _s.maxX + 1e-3f, $"{_at}: before the screen's right edge, or the pinned card");
                float _free = _rest.position.x + _up.x * _s.hoverLift;
                if (_free - _reach >= _s.minX && _free + _reach <= _s.maxX)
                {
                    Assert.AreEqual(_free, _drawn.position.x, 1e-3f, $"{_at}: along its slant");
                }
                for (int _i = 0; _i < _n; _i++)
                {
                    if (_i != _h) Assert.Greater(_drawn.position.y, _pointer.rest[_i].position.y, $"{_at}: drawn over card {_i}");
                }
            }
        }

        [Test]
        public void GoingUpOntoTheRisenCardKeepsIt([Values(2, 3, 7, 8, 9, 10, 11, 14, 18)] int _n, [Values] bool _pinned)
        {
            // From the card's strip, straight to the middle of the card where it is drawn. Past 11 roles the strips are so
            // narrow that from low on a card, that line first crosses the neighbour where it SHOWS, under the risen card:
            // it takes the neighbour, rightly. Nor the last card of those pushed left by a pinned card: from high on it,
            // the way to its middle is a slide.
            for (int _i = 0; _i < _n; _i++)
            {
                foreach (float _height in _n > 11 ? (_pinned && _i == _n - 1 ? new[] { 0f } : new[] { 0f, 1f }) : new[] { -1.5f, 0f, 1f })
                {
                    var _pointer = new Pointer(_n, _pinned);
                    Vector2 _strip = _pointer.Strip(_i, _height), _middle = Pointer.Seen(_pointer.Drawn(_i).position);
                    _pointer.MoveTo(_strip);
                    Assert.AreEqual(_i, _pointer.hovered, $"{_n} roles: the strip of card {_i}");
                    _pointer.Slide(_strip, _middle);
                    Assert.AreEqual(_i, _pointer.hovered, $"{_n} roles: card {_i}, climbed from {_height}");
                }
            }
        }

        [Test]
        public void TheRisenCardShowsAtTheVotedSize([Values(3, 8, 11, 18)] int _n)
        {
            // Maquette H2: every card x1.22 on screen, against the same card at rest (risen, it is nearer to the eye).
            var _pointer = new Pointer(_n, false);
            for (int _i = 0; _i < _n; _i++)
            {
                RoleFanLayout.Slot _drawn = _pointer.Drawn(_i);
                float _nearer = (Eye.y - _pointer.rest[_i].position.y) / (Eye.y - _drawn.position.y);
                Assert.AreEqual(1.22f, _drawn.scale * _nearer, 1e-3f, $"card {_i}");
            }
        }

        [Test]
        public void TheReportedCase_UgesKeepsThePointerFromTheOrphan()
        {
            // 7 roles, L'Orpheline 6th, Ugës last: the mouse goes from the middle of Ugës to the middle of Ugës risen.
            var _pointer = new Pointer(7, false);
            _pointer.MoveTo(_pointer.On(6, 0f, 0f));
            _pointer.Slide(_pointer.On(6, 0f, 0f), Pointer.Seen(_pointer.Drawn(6).position));
            Assert.AreEqual(6, _pointer.hovered);
        }

        [Test]
        public void SlidingAlongTheFanGoesCardByCard([Values(3, 7, 9, 11, 18)] int _n, [Values] bool _pinned, [Values] bool _backwards,
            [Values(-3.5f, -1f, 0f, 2f, 3.8f)] float _height)
        {
            // Along the strips, from low on the cards to their names: every card is hovered once, in order, even under the
            // risen card.
            var _pointer = new Pointer(_n, _pinned);
            List<int> _order = Enumerable.Range(0, _n).ToList();
            if (_backwards) _order.Reverse();
            var _seen = new List<int>();
            for (int _k = 0; _k + 1 < _n; _k++)
            {
                _pointer.Slide(_pointer.Strip(_order[_k], _height), _pointer.Strip(_order[_k + 1], _height), _seen);
            }
            CollectionAssert.AreEqual(_order, _seen, $"{_n} roles: {string.Join(",", _seen)}");
        }

        [Test]
        public void EachCardIsLookedForAtItsOwnHeight()
        {
            // The last cards are stacked 1.5 higher than the first: in one plane, the pointer came out one card off.
            var _pointer = new Pointer(11, false);
            for (int _i = 0; _i < 11; _i++)
            {
                _pointer.hovered = -1;
                _pointer.MoveTo(_pointer.On(_i, -_pointer.settings.cardWidth / 2f + 0.4f, 0f)); // just inside its left edge
                Assert.AreEqual(_i, _pointer.hovered, $"card {_i}");
            }
        }

        [Test]
        public void AboveTheFanOnlyTheRisenCardTakesThePointer()
        {
            var _pointer = new Pointer(11, false);
            Vector2 _above = Pointer.Seen(_pointer.Drawn(5).position + new Vector3(0f, 0f, 3f));
            _pointer.MoveTo(_above);
            Assert.AreEqual(-1, _pointer.hovered, "nothing hovered: nothing there");
            _pointer.MoveTo(_pointer.Strip(5));
            _pointer.MoveTo(_above);
            Assert.AreEqual(5, _pointer.hovered);
        }
    }
}
