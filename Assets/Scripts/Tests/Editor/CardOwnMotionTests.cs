using NUnit.Framework;
using UI.CardUI;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// « Moi » over the player's own card hides only when the card leaves its place (Poyo, 2026-12-26). By day the row of
    /// cards hangs under the camera (DayScreenRows): the head's turn moves the cards in the room, not on screen. A card
    /// lifted under the pointer stirs where it is. Rig and values as in the game: Card.prefab's thresholds, a row 2 m in
    /// front of the eye, a card 8.8 units high, the hover's lift and the raised card of a vote.
    /// </summary>
    public class CardOwnMotionTests
    {
        private const float Frame = 1f / 60f;
        private const float HoverLift = 0.35f;            // CardPlayerAnimation
        private const float VoteRaise = 0.14f * 8.8f;     // ScreenRowLayout.RaisedShare of a card
        private const float RowAway = 10f;                // about what a card slides when key 1 puts the row away

        private GameObject _camera;
        private Transform _row;
        private Transform _table;
        private Transform _card;
        private CardOwnMotion _motion;

        [SetUp]
        public void SetUp()
        {
            _camera = new GameObject("Camera");
            _camera.transform.position = new Vector3(0.4f, -9f, -11f);
            _row = new GameObject("DayCardRow").transform;
            _row.SetParent(_camera.transform, false);
            _row.localPosition = new Vector3(0f, 0f, 2f);
            _row.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            _row.localScale = Vector3.one * 0.1f;
            _table = new GameObject("Board").transform;
            _card = new GameObject("Card").transform;
            _motion = new CardOwnMotion(0.4f, 20f, 0.5f, 1.5f, 25f);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_card.gameObject);
            Object.DestroyImmediate(_table.gameObject);
            Object.DestroyImmediate(_camera);
        }

        private bool Step() => _motion.Step(_card, Frame);

        // Lies on its carrier, still for long enough to be at its place.
        private void SettleOn(Transform _carrier)
        {
            _card.SetParent(_carrier, false);
            _motion.Restart(_card);
            Assert.That(_motion.Away, Is.True, "a card just met waits to be still");
            StayStill(0.6f);
            Assert.That(_motion.Away, Is.False, "at its place");
        }

        private void StayStill(float _seconds)
        {
            for (float _t = 0f; _t < _seconds; _t += Frame) Step();
        }

        // The card taken by _offset (its carrier's units) in _seconds, eased out like the game's tweens; the head may turn
        // meanwhile. Whether it was away at any frame.
        private bool Slide(Vector3 _offset, float _seconds, float _headTurn = 0f)
        {
            Vector3 _from = _card.localPosition;
            bool _away = false;
            for (float _t = Frame; _t <= _seconds + Frame; _t += Frame)
            {
                float _left = 1f - Mathf.Clamp01(_t / _seconds);
                _card.localPosition = _from + _offset * (1f - _left * _left * _left * _left * _left);
                _camera.transform.Rotate(0f, _headTurn, 0f, Space.World);
                _away |= Step();
            }
            return _away;
        }

        [Test]
        public void InTheRow_TheHeadTurning_LeavesTheCardAtItsPlace()
        {
            SettleOn(_row);
            Vector3 _start = _card.position;
            for (int _i = 0; _i < 120; _i++)
            {
                _camera.transform.rotation = Quaternion.Euler(-5f + _i * 0.2f, _i * 1.5f, 0f);
                _camera.transform.position += new Vector3(0.01f, 0.002f, 0f);
                Assert.That(Step(), Is.False, $"frame {_i}");
            }
            Assert.That(Vector3.Distance(_start, _card.position), Is.GreaterThan(1f), "the card did cross the room");
        }

        [Test]
        public void InTheRow_TheFieldOfViewChanging_LeavesTheCardAtItsPlace()
        {
            SettleOn(_row);
            _card.localPosition = new Vector3(20f, 0f, -5f);
            StayStill(0.6f);
            for (int _i = 0; _i < 30; _i++)
            {
                _row.localScale *= 1.02f;
                Assert.That(Step(), Is.False, $"frame {_i}");
            }
        }

        [Test]
        public void UnderThePointer_LiftedAndLetDown_AgainAndAgain_StaysAtItsPlace([Values] bool _byDay)
        {
            SettleOn(_byDay ? _row : _table);
            for (int _i = 0; _i < 5; _i++)
            {
                Assert.That(Slide(new Vector3(0f, HoverLift, 0f), 0.35f), Is.False, "lifted");
                Assert.That(Slide(new Vector3(0f, -HoverLift, 0f), 0.35f), Is.False, "let down");
            }
        }

        [Test]
        public void RaisedByAVote_StaysAtItsPlace()
        {
            SettleOn(_row);
            Assert.That(Slide(new Vector3(0f, 0f, VoteRaise), 0.35f), Is.False);
            StayStill(0.6f);
            Assert.That(Slide(new Vector3(0f, 0f, -VoteRaise), 0.35f), Is.False);
        }

        [Test]
        public void TheRowPutAway_Leaves_ThenIsBackOnceStill([Values(0f, 3f)] float _headTurn)
        {
            SettleOn(_row);
            Assert.That(Slide(new Vector3(0f, 0f, -RowAway), 0.35f, _headTurn), Is.True);
            Assert.That(_motion.Away, Is.True, "not still for long enough yet");
            StayStill(0.6f);
            Assert.That(_motion.Away, Is.False);
        }

        [Test]
        public void OnTheTable_DealtElsewhere_OrTurnedOver_Leaves()
        {
            SettleOn(_table);
            Assert.That(Slide(new Vector3(6f, 0f, 3f), 0.5f), Is.True, "dealt elsewhere");
            StayStill(0.6f);
            Assert.That(_motion.Away, Is.False);
            for (int _i = 0; _i < 40; _i++)
            {
                _card.Rotate(0f, 0f, 4.5f);
                Step();
            }
            Assert.That(_motion.Away, Is.True, "turned over");
        }

        [Test]
        public void ASlowDrift_NeverAddsUpToLeaving()
        {
            SettleOn(_table);
            for (int _i = 0; _i < 1200; _i++)
            {
                _card.position += new Vector3(0.3f * Frame, 0f, 0f);
                Assert.That(Step(), Is.False, $"frame {_i}");
            }
        }

        [Test]
        public void HeldInTheRoom_WhileTheHeadTurns_StaysAtItsPlace()
        {
            // The chained player's card, kept in front of its cat by DayScreenRows while the row goes with the eyes.
            SettleOn(_row);
            Vector3 _position = _card.position;
            Quaternion _rotation = _card.rotation;
            for (int _i = 0; _i < 60; _i++)
            {
                _camera.transform.rotation = Quaternion.Euler(0f, _i, 0f);
                _card.SetPositionAndRotation(_position, _rotation);
                Assert.That(Step(), Is.False, $"frame {_i}");
            }
        }

        [Test]
        public void HandedToTheRowWhereItLies_IsStill_ThenItsFlightLeaves()
        {
            SettleOn(_table);
            _card.SetParent(_row, true);
            Assert.That(Step(), Is.False, "same place in the room");
            Assert.That(Slide(-_card.localPosition, 0.8f), Is.True);
        }

        [Test]
        public void APausedFrame_ChangesNothing()
        {
            SettleOn(_table);
            _card.position += new Vector3(9f, 0f, 0f);
            Assert.That(_motion.Step(_card, 0f), Is.False);
        }
    }
}
