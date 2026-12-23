using System;
using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// The lamp over the table on my turn at night (maquettes jolie-lumiere v2, T1): its bulb catches, hesitates, then holds;
    /// it swings and comes to rest; at the end of the turn it crackles and dies.
    /// </summary>
    [Category("Awakening")]
    public class TurnLampTimelineTests
    {
        [Test]
        public void TheBulb_StartsOut_AndHoldsAtItsTunedLight()
        {
            Assert.AreEqual(0, TurnLampTimeline.Catching(-1));
            Assert.AreEqual(0, TurnLampTimeline.Catching(0));
            Assert.AreEqual(1, TurnLampTimeline.Catching(TurnLampTimeline.LitSeconds));
            Assert.AreEqual(1, TurnLampTimeline.Catching(60));
        }

        [Test]
        public void TheBulb_HesitatesBeforeItHolds()
        {
            Assert.Greater(TurnLampTimeline.Catching(0.05), 0.5, "It catches a first time.");
            Assert.Less(TurnLampTimeline.Catching(0.22), 0.05, "And dies.");
            Assert.Greater(TurnLampTimeline.Catching(0.27), 0.7, "It catches again.");
            Assert.Less(TurnLampTimeline.Catching(0.44), 0.15);
            for (double _t = 0.51; _t < 3; _t += 0.01)
            {
                Assert.Greater(TurnLampTimeline.Catching(_t), 0.9, $"It holds from there on ({_t:F2} s).");
            }
        }

        // Three flashes a second at most: what is held safe for people sensitive to them (WCAG 2.3.1).
        [Test]
        public void TheBulb_FlashesNoMoreThanThreeTimes()
        {
            int _flashes = 0;
            bool _bright = false;
            for (double _t = 0; _t <= 1.2; _t += 0.005)
            {
                double _level = TurnLampTimeline.Catching(_t);
                if (!_bright && _level > 0.4)
                {
                    _bright = true;
                    _flashes++;
                }
                else if (_bright && _level < 0.25)
                {
                    _bright = false;
                }
            }
            Assert.AreEqual(3, _flashes);
        }

        [Test]
        public void AtTheEndOfTheTurn_ItCracklesAndGoesOut()
        {
            Assert.AreEqual(1, TurnLampTimeline.Dying(0));
            Assert.Greater(TurnLampTimeline.Dying(0.1), TurnLampTimeline.Dying(0.05), "A last spark.");
            Assert.AreEqual(0, TurnLampTimeline.Dying(TurnLampTimeline.OutSeconds));
            Assert.AreEqual(0, TurnLampTimeline.Dying(60));
        }

        [Test]
        public void TheLamp_SwingsLessAndLess_ThenHangsStill()
        {
            Assert.AreEqual(0, TurnLampTimeline.Swing(0));
            double _early = Reach(0, 1), _later = Reach(2, 3.5);
            Assert.Greater(_early, 0.5);
            Assert.Less(_early, 1);
            Assert.Less(_later, _early / 2);
            Assert.Less(Reach(TurnLampTimeline.StillSeconds - 0.5, TurnLampTimeline.StillSeconds), 0.01, "It must not jump when it stops.");
            Assert.AreEqual(0, TurnLampTimeline.Swing(TurnLampTimeline.StillSeconds));
        }

        private static double Reach(double _from, double _to)
        {
            double _most = 0;
            for (double _t = _from; _t < _to; _t += 0.01) _most = Math.Max(_most, Math.Abs(TurnLampTimeline.Swing(_t)));
            return _most;
        }
    }
}
