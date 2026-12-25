using System.Linq;
using FX.Letter;
using NUnit.Framework;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>The burning letter: the fire crosses the whole paper from its corner, the letter leaves from where it lay.</summary>
    public class LetterBurnTests
    {
        private static readonly Vector2 Corner = new Vector2(0.995f, 0.01f);
        private static readonly LetterFlight.View TopView = new LetterFlight.View(Vector3.zero, Quaternion.Euler(90f, 0f, 0f), 70f);
        private static readonly Vector3 Rest = new Vector3(-13.34f, -14.48f, -3.79f);
        private static readonly Vector3 Flame = new Vector3(5.3f, -12f, -4.7f);

        [Test]
        public void TheFireStartsAtItsCorner_AndReachesEveryPoint()
        {
            var _field = new LetterBurnField(Corner, 2f);
            Assert.AreEqual(0f, _field.ArrivalAt(Corner), 0.02f);
            Assert.AreEqual(1f, _field.Pixels.Max(_p => _p.r), 1e-4f);
            Assert.IsTrue(_field.Pixels.All(_p => _p.r >= 0f && _p.r <= 1f && !float.IsNaN(_p.g) && !float.IsNaN(_p.b)));
            Assert.Greater(_field.ArrivalAt(new Vector2(0.02f, 0.98f)), 0.8f, "the far corner goes among the last");
        }

        [Test]
        public void NothingBurnsBeforeNorAfter()
        {
            var _field = new LetterBurnField(Corner, 2f);
            Assert.AreEqual(0f, _field.Burning(-0.1f));
            Assert.AreEqual(0f, _field.Burning(1.2f), 1e-3f);
            Assert.Greater(_field.Burning(0.5f), 0.3f);
        }

        [TestCase(LetterStage.Candle)]
        [TestCase(LetterStage.Front)]
        [TestCase(LetterStage.Table)]
        public void TheLetterLeavesFromWhereItLay_WithoutAJump(LetterStage _stage)
        {
            Quaternion _lying = Quaternion.Euler(90f, 0f, 0f);
            var _flight = new LetterFlight(_stage, TopView, Rest, _lying, Flame);
            LetterFlight.Pose _pose = _flight.At(0f);
            Assert.Less((_pose.at - Rest).magnitude, 1e-3f);
            Assert.Less(Quaternion.Angle(_pose.turn, _lying), 0.1f);
            Assert.AreEqual(1f, _pose.scale, 1e-4f);
            for (float t = 0f; t < 4f; t += 1f / 60f)
            {
                LetterFlight.Pose _next = _flight.At(t + 1f / 60f);
                Assert.Less((_next.at - _pose.at).magnitude, 1.6f, $"{_stage} at {t:0.00} s");
                Assert.Less(Quaternion.Angle(_next.turn, _pose.turn), 9f, $"{_stage} at {t:0.00} s");
                _pose = _next;
            }
        }

        [Test]
        public void AtTheCandle_ItsCornerIsInTheFlame()
        {
            var _flight = new LetterFlight(LetterStage.Candle, TopView, Rest, Quaternion.Euler(90f, 0f, 0f), Flame);
            LetterFlight.Pose _pose = _flight.At(_flight.LitAt);
            Vector3 _corner = _pose.at + _pose.turn * new Vector3(LetterFlight.Size.x * 0.485f, -LetterFlight.Size.y * 0.47f, 0f) * _pose.scale;
            Assert.Less((_corner - Flame).magnitude, 0.05f);
        }
    }
}
