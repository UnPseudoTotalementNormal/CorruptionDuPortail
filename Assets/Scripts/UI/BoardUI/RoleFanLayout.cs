using System;
using UnityEngine;

namespace UI.BoardUI
{
    /// <summary>
    /// Where each card of the role picker's fan goes, and which card the pointer is on.
    /// Maquettes eventail-roles: v1 A1, the fan tightens so that every role stays on screen whatever their number (9
    /// roles used to push Luma and Ugës off screen, report of 2026-11-20); v2 H2 + Z1, the hovered card rises out of
    /// the fan along its own slant and grows a little while the others never move, and the card under the pointer is
    /// the one whose place AT REST is under it (sliding along the fan goes card by card, even under the risen card);
    /// going up onto the risen card keeps it.
    /// Local space of the picker's centre: x = right on screen, z = up on screen, y = towards the camera.
    /// </summary>
    public static class RoleFanLayout
    {
        [Serializable]
        public struct Settings
        {
            [Tooltip("Écart entre deux cartes quand il y a la place (centre à centre).")]
            public float spacing;
            [Tooltip("Rotation entre deux cartes quand il y a la place (degrés).")]
            public float spacingAngle;
            [Tooltip("Largeur max de l'éventail, du centre de la première carte au centre de la dernière : au-delà, les cartes se resserrent.")]
            public float maxSpan;
            [Tooltip("Rotation max entre la première et la dernière carte (degrés).")]
            public float maxTotalAngle;
            [Tooltip("De combien les cartes du bord descendent à l'écran.")]
            public float edgeDrop;
            [Tooltip("Hauteur ajoutée par carte vers la caméra : la carte de droite passe sur celle de gauche.")]
            public float heightStep;
            [Tooltip("Largeur d'une carte.")]
            public float cardWidth;
            [Tooltip("Hauteur d'une carte.")]
            public float cardHeight;
            [Tooltip("Échelle donnée par l'éventail à la carte survolée (s'ajoute à celle de son propre survol).")]
            public float hoverScale;
            [Tooltip("Échelle que le survol de la carte lui donne déjà (CardRoleAnimation).")]
            public float cardHoverScale;
            [Tooltip("De combien la carte survolée monte à l'écran le long de sa pente, en tout.")]
            public float hoverLift;
            [Tooltip("La part de cette montée que le survol de la carte fait déjà (CardRoleAnimation).")]
            public float cardHoverLift;
            [Tooltip("De combien la carte survolée passe au-dessus de la plus haute des autres, vers la caméra.")]
            public float hoverRaise;
            [Tooltip("De combien la carte survolée reste en deçà du bord droit de l'éventail : la place de la carte épinglée.")]
            public float rightMargin;
        }

        public struct Slot
        {
            public Vector3 position;
            public float yaw;
            public float scale;
        }

        /// <summary>Centre-to-centre distance between two neighbours of a fan of <paramref name="_count"/> cards.</summary>
        public static float Step(int _count, Settings _s) =>
            _count > 1 ? Mathf.Min(_s.spacing, _s.maxSpan / (_count - 1)) : 0f;

        /// <summary>A card's "up" on screen (along its slant) in the fan's plane (x, z), for a yaw in degrees.</summary>
        public static Vector2 Up(float _yaw) => new(Mathf.Sin(_yaw * Mathf.Deg2Rad), Mathf.Cos(_yaw * Mathf.Deg2Rad));

        /// <summary>A card's "right" on screen in the fan's plane (x, z), for a yaw in degrees.</summary>
        public static Vector2 Right(float _yaw) => new(Mathf.Cos(_yaw * Mathf.Deg2Rad), -Mathf.Sin(_yaw * Mathf.Deg2Rad));

        /// <param name="_count">number of cards.</param>
        /// <param name="_hovered">index of the hovered card, -1 for none.</param>
        /// <param name="_center">the fan's centre (local position of the picker's centre, plus any offset).</param>
        public static Slot[] Compute(int _count, int _hovered, Vector3 _center, Settings _s)
        {
            Slot[] _slots = new Slot[Mathf.Max(0, _count)];
            if (_count <= 0)
            {
                return _slots;
            }

            float _c = (_count - 1) / 2f;
            float _step = Step(_count, _s);
            float _yawStep = _count > 1 ? Mathf.Min(_s.spacingAngle, _s.maxTotalAngle / (_count - 1)) : 0f;

            for (int _i = 0; _i < _count; _i++)
            {
                float _d = _i - _c;
                float _drop = _c > 0f ? _s.edgeDrop * (_d / _c) * (_d / _c) : 0f;
                _slots[_i] = new Slot
                {
                    position = _center + new Vector3(_d * _step, _i * _s.heightStep, -_drop),
                    yaw = _d * _yawStep,
                    scale = 1f,
                };
            }

            if (_hovered < 0 || _hovered >= _count)
            {
                return _slots;
            }

            // The hovered card rises along its own slant, keeps its angle and comes on top. Nothing else moves: the
            // pointer finds every other card where it was. Where it APPEARS stays within the fan's width (the screen's
            // edge, the pinned card on the right).
            Slot _h = _slots[_hovered];
            Vector2 _up = Up(_h.yaw);
            float _halfWidth = (_count - 1) * _step / 2f + _s.cardWidth * (1f - _s.hoverScale * _s.cardHoverScale) / 2f;
            float _x = _h.position.x + _up.x * _s.hoverLift;
            if (_halfWidth >= 0f)
            {
                _x = Mathf.Clamp(_x, _center.x - _halfWidth, Mathf.Max(_center.x - _halfWidth, _center.x + _halfWidth - _s.rightMargin));
            }

            // Its own hover does most of the rise by itself: the fan places it that much lower (DrawnHovered adds it back).
            _h.position.x = _x - _up.x * _s.cardHoverLift;
            _h.position.z += _up.y * (_s.hoverLift - _s.cardHoverLift);
            _h.position.y = _center.y + (_count - 1) * Mathf.Abs(_s.heightStep) + _s.hoverRaise;
            _h.scale = _s.hoverScale;
            _slots[_hovered] = _h;
            return _slots;
        }

        /// <summary>Where the hovered card is DRAWN, from the place the fan gives it: its own hover
        /// (<c>CardRoleAnimation</c>) slides it further along its slant and scales it. Taken for a move towards the camera
        /// until 2026-12-25, a perspective that does not exist was compensated: the risen card was drawn over its
        /// neighbour, whose place then took the pointer (L'Orpheline instead of the card on her right).</summary>
        public static Slot DrawnHovered(Slot _slot, Settings _s)
        {
            Vector2 _up = Up(_slot.yaw) * _s.cardHoverLift;
            _slot.position += new Vector3(_up.x, 0f, _up.y);
            _slot.scale = _s.hoverScale * _s.cardHoverScale;
            return _slot;
        }

        /// <summary>The pointer went up onto the risen card rather than along the fan: from <paramref name="_from"/> (where
        /// it came onto the card, or its lowest point since) to <paramref name="_to"/>, further along the card's slant than
        /// sideways.</summary>
        public static bool Climbed(Vector2 _from, Vector2 _to, float _yaw)
        {
            Vector2 _d = _to - _from;
            return Vector2.Dot(_d, Up(_yaw)) > Mathf.Abs(Vector2.Dot(_d, Right(_yaw)));
        }

        /// <summary>The lower of two points along a card's slant: from where a climb is measured.</summary>
        public static Vector2 Lowest(Vector2 _a, Vector2 _b, float _yaw) =>
            Vector2.Dot(_b - _a, Up(_yaw)) < 0f ? _b : _a;

        /// <summary>Whether <paramref name="_point"/> (x, z in the fan's plane) is on a card drawn at <paramref name="_slot"/>,
        /// grown by <paramref name="_scale"/>.</summary>
        public static bool Contains(Slot _slot, Vector2 _point, Settings _s, float _scale = 1f)
        {
            Vector2 _d = _point - new Vector2(_slot.position.x, _slot.position.z);
            float _lx = Vector2.Dot(_d, Right(_slot.yaw)), _lz = Vector2.Dot(_d, Up(_slot.yaw));
            return Mathf.Abs(_lx) <= _s.cardWidth * _scale / 2f && Mathf.Abs(_lz) <= _s.cardHeight * _scale / 2f;
        }

        /// <summary>
        /// The card under the pointer, -1 for none (maquettes eventail-roles v2, Z1). The places at rest decide, the
        /// topmost first (the right card is drawn over the left one), so sliding along the fan goes card by card under the
        /// risen card. The risen card keeps the pointer where it is drawn when the pointer climbed onto it, or when no
        /// place at rest is there.
        /// </summary>
        /// <param name="_rest">the fan at rest (<see cref="Compute"/> with no card hovered).</param>
        /// <param name="_pointAtHeight">where the pointer's ray crosses the plane at a given height (y, towards the
        /// camera): each card is looked for at its own height (the fan is stacked towards the camera, and seen in
        /// perspective a single plane put the last cards' pointer one card off: autoplay calibration, 2026-11-21).</param>
        /// <param name="_hovered">the card hovered now, -1 for none.</param>
        /// <param name="_drawn">where the hovered card is drawn now (<see cref="DrawnHovered"/>).</param>
        /// <param name="_climbed">the pointer went up onto the hovered card (<see cref="Climbed"/>).</param>
        public static int HitTest(Slot[] _rest, Func<float, Vector2> _pointAtHeight, Settings _s, int _hovered, Slot _drawn, bool _climbed)
        {
            int _hit = -1;
            float _top = float.MinValue;
            for (int _i = 0; _i < _rest.Length; _i++)
            {
                if (_rest[_i].position.y >= _top && Contains(_rest[_i], _pointAtHeight(_rest[_i].position.y), _s))
                {
                    _hit = _i;
                    _top = _rest[_i].position.y;
                }
            }
            if (_hovered < 0 || _hovered >= _rest.Length || _hit == _hovered || (_hit >= 0 && !_climbed))
            {
                return _hit;
            }
            return Contains(_drawn, _pointAtHeight(_drawn.position.y), _s, _drawn.scale) ? _hovered : _hit;
        }
    }
}
