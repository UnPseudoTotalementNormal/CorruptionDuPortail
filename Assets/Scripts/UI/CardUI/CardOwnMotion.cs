using UnityEngine;

namespace UI.CardUI
{
    /// <summary>
    /// Whether a card has left its place (dealt, shuffled, turned over, flown between the table and the day's row), so that
    /// « Moi » over it hides. Two things are not that (Poyo, 2026-12-26, « trop sensible »):
    /// - being carried along: by day the row of cards hangs under the camera, the head turning takes every card through the
    ///   room while none moves on screen. A card moves when it moves in the room AND against what carries it (its parent);
    /// - stirring where it is: lifted under the pointer, pressed, raised by a vote. It leaves beyond a distance or a turn,
    ///   then has a new place once it has been still for a moment.
    /// Distances are in the carrier's units, a card is 8.8 high in them on the table as in the row.
    /// </summary>
    public sealed class CardOwnMotion
    {
        private struct Pose
        {
            public Vector3 Room;
            public Quaternion RoomTurn;
            public Vector3 Carried;
            public Quaternion CarriedTurn;
        }

        private readonly float moveSpeed;
        private readonly float turnSpeed;
        private readonly float settleSeconds;
        private readonly float leaveDistance;
        private readonly float leaveAngle;

        private Transform carrier;
        private Pose last;
        private Pose place;
        private float stillFor;

        /// <summary>Slower than the speeds (units / s, degrees / s) is still; a place is taken after
        /// <paramref name="_settleSeconds"/> of it, and left beyond the distance or the angle.</summary>
        public CardOwnMotion(float _moveSpeed, float _turnSpeed, float _settleSeconds, float _leaveDistance, float _leaveAngle)
        {
            moveSpeed = _moveSpeed;
            turnSpeed = _turnSpeed;
            settleSeconds = _settleSeconds;
            leaveDistance = _leaveDistance;
            leaveAngle = _leaveAngle;
        }

        /// <summary>The card is on its way: true from the moment it leaves its place until it is still at another.</summary>
        public bool Away { get; private set; } = true;

        /// <summary>Starts over from where the card is now: away until it has been still.</summary>
        public void Restart(Transform _card)
        {
            carrier = _card.parent;
            last = place = Read(_card.position, _card.rotation);
            stillFor = 0f;
            Away = true;
        }

        /// <summary>One frame; returns <see cref="Away"/>.</summary>
        public bool Step(Transform _card, float _seconds)
        {
            if (_seconds <= 0f)
            {
                return Away;
            }
            if (_card.parent != carrier)
            {
                // Handed from the table to the row or back, where it lies: the same poses, told from the new carrier.
                carrier = _card.parent;
                last = Read(last.Room, last.RoomTurn);
                place = Read(place.Room, place.RoomTurn);
            }
            Pose _now = Read(_card.position, _card.rotation);
            stillFor = Apart(last, _now, moveSpeed * _seconds, turnSpeed * _seconds) ? 0f : stillFor + _seconds;
            last = _now;
            if (stillFor >= settleSeconds)
            {
                place = _now;
                Away = false;
            }
            else if (Apart(place, _now, leaveDistance, leaveAngle))
            {
                Away = true;
            }
            return Away;
        }

        // Apart in the room and against the carrier both.
        private bool Apart(in Pose _from, in Pose _to, float _distance, float _angle)
        {
            float _unit = carrier != null ? Mathf.Max(1e-5f, Mathf.Abs(carrier.lossyScale.x)) : 1f;
            return (Vector3.Distance(_from.Room, _to.Room) > _distance * _unit || Quaternion.Angle(_from.RoomTurn, _to.RoomTurn) > _angle)
                   && (Vector3.Distance(_from.Carried, _to.Carried) > _distance || Quaternion.Angle(_from.CarriedTurn, _to.CarriedTurn) > _angle);
        }

        private Pose Read(Vector3 _position, Quaternion _rotation) => new Pose
        {
            Room = _position,
            RoomTurn = _rotation,
            Carried = carrier != null ? carrier.InverseTransformPoint(_position) : _position,
            CarriedTurn = carrier != null ? Quaternion.Inverse(carrier.rotation) * _rotation : _rotation,
        };
    }
}
