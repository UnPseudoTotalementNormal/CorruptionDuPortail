using Avatars;
using CorruptionDuPortail.Domain;
using NUnit.Framework;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// The small table by day (maquettes jolie-lumiere v2, G1): where Poyo put it, 9 to the left of the chair, 4 ahead, low;
    /// turned around the chair only when the neighbour sits there, and always within the seated look's reach.
    /// </summary>
    [Category("DayLamp")]
    public class SideTableSpotTests
    {
        private const float X = -9f, Ahead = 4f, Top = 2.8f;

        // The day's circle for that many players, as the game lays it out (avatar.dayring.size).
        private static float Radius(int _seats) => _seats <= 10 ? 24f : _seats == 11 ? 27.25f : _seats == 12 ? 32.25f : _seats == 13 ? 37.5f : 43.5f;

        private static float Turn(int _seats, float _x = X) => SideTableSpot.TurnToClear(_x, Ahead, _seats, Radius(_seats), Top);

        [Test]
        public void UpToSixPlayers_ItStandsWhereItWasPut([NUnit.Framework.Range(1, 6)] int _seats)
        {
            Assert.AreEqual(0f, Turn(_seats));
        }

        [Test]
        public void AtAnyNumber_NothingOfItIsInTheNeighbour([NUnit.Framework.Range(2, 14)] int _seats)
        {
            Assert.IsTrue(StandsClear(_seats, Turn(_seats)), $"{_seats} players, turned by {Turn(_seats)} degrees");
        }

        [Test]
        public void ItTurnsNoMoreThanItMust([NUnit.Framework.Range(8, 14)] int _seats)
        {
            float _turn = Turn(_seats);
            Assert.IsFalse(StandsClear(_seats, 0f), "The neighbour sits there: the asked place cannot be free.");
            Assert.Less(_turn, 40f, "It would come in front of the player.");
            Assert.IsFalse(StandsClear(_seats, _turn - 6f), "It could have stayed nearer its own place."); // 6 degrees: the gap it keeps
        }

        [Test]
        public void EverythingOnIt_StaysWithinTheSeatedLook([NUnit.Framework.Range(2, 14)] int _seats)
        {
            // MessageStationStand's props, the eye 23.2 above the floor, the top 13.4 (AvatarEmbodiedCamera: 75 sideways, 60 down).
            foreach (Vector2 _thing in new[] { new Vector2(-1f, -0.6f), new Vector2(1.05f, -1f), new Vector2(-0.2f, 1.2f), new Vector2(1.2f, 0.9f) })
            {
                Vector3 _at = Quaternion.Euler(0f, Turn(_seats), 0f) * new Vector3(X + _thing.x, 0f, Ahead + _thing.y);
                Assert.Less(Mathf.Abs(Mathf.Atan2(_at.x, _at.z)) * Mathf.Rad2Deg, 73f, $"{_thing} is too far to the side.");
                Assert.Less(Mathf.Atan2(23.2f - 13.4f, _at.magnitude) * Mathf.Rad2Deg, 57f, $"{_thing} is too low.");
            }
        }

        [Test]
        public void OnTheOtherSide_ItTurnsTheOtherWayAsMuch([Values(6, 9, 12)] int _seats)
        {
            Assert.AreEqual(Turn(_seats), Turn(_seats, -X));
        }

        // Worked out apart from the code under test: the game's own seats, the rims of the table's foot and top against the
        // neighbours' chair and cat (a little smaller than what the code keeps clear of).
        private static bool StandsClear(int _seats, float _turn)
        {
            SeatPose _me = Seat(_seats, 0);
            Quaternion _facing = _me.Rotation * Quaternion.Euler(0f, _turn, 0f);
            Vector3 _table = _me.Position + _facing * new Vector3(X, 0f, Ahead);
            for (int _other = 1; _other < _seats; _other++)
            {
                SeatPose _seat = Seat(_seats, _other);
                for (int _degrees = 0; _degrees < 360; _degrees += 10)
                {
                    Vector3 _out = Quaternion.Euler(0f, _degrees, 0f) * Vector3.forward;
                    Vector3 _foot = Quaternion.Inverse(_seat.Rotation) * (_table + _out * SideTableSpot.FootRadius - _seat.Position);
                    Vector3 _rim = Quaternion.Inverse(_seat.Rotation) * (_table + _out * Top - _seat.Position);
                    if (Mathf.Abs(_foot.x) < 6.8f && Mathf.Abs(_foot.z) < 6.1f || Mathf.Abs(_rim.x) < 7.3f && _rim.z > -1.9f && _rim.z < 3.3f)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static SeatPose Seat(int _seats, int _index) =>
            SeatRingGeometry.Compute(_seats, 0, _index, new Vector3(0f, -20f, -0.8f), Vector3.forward, Radius(_seats), 180f);
    }
}
