using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>The power objects' animations (maquettes objets-animes v1): what waits for what.</summary>
    public class PowerActTimelineTests
    {
        private static readonly PowerActKind[] Kinds = { PowerActKind.Corruptors, PowerActKind.Cube, PowerActKind.Skull };

        [Test]
        public void WhatWasLearnt_ShowsBeforeTheObjectIsDone_AndAfterItReachedTheCard()
        {
            foreach (PowerActKind _kind in Kinds)
            {
                foreach (bool _success in new[] { true, false })
                {
                    float _reveal = PowerActTimeline.Reveal(_kind, _success);
                    Assert.Greater(_reveal, PowerActTimeline.Impact(_kind, _success), $"{_kind} {_success}");
                    Assert.Less(_reveal, PowerActTimeline.Length(_kind, _success), $"{_kind} {_success}");
                }
            }
        }

        [Test]
        public void ThePlayersScreen_ShowsHimAwake_UntilTheCardHasTurned()
        {
            const float CardFlip = 0.75f; // CardVisualComponents.rotateTime x 0.75
            foreach (PowerActKind _kind in Kinds)
            {
                Assert.GreaterOrEqual(PowerActTimeline.LookAwake(_kind), PowerActTimeline.Reveal(_kind, true) + CardFlip, _kind.ToString());
                Assert.LessOrEqual(PowerActTimeline.LookAwake(_kind), PowerActTimeline.Length(_kind, true), $"{_kind}: nothing left to watch");
            }
        }

        [Test]
        public void APowerWhoseObjectStaysStill_HoldsNothing()
        {
            Assert.AreEqual(0f, PowerActTimeline.Reveal(PowerActKind.None, true));
            Assert.AreEqual(0f, PowerActTimeline.LookAwake(PowerActKind.None));
        }

        [Test]
        public void TheSounds_AreInOrder_AndStartBeforeTheObjectIsDone()
        {
            foreach (PowerActKind _kind in Kinds)
            {
                foreach (bool _success in new[] { true, false })
                {
                    float _last = 0f;
                    foreach (PowerActCue _cue in PowerActTimeline.Cues(_kind, _success))
                    {
                        Assert.GreaterOrEqual(_cue.At, _last, $"{_kind} {_success} {_cue.Sound}: played in this order, one after the other");
                        Assert.Less(_cue.At, PowerActTimeline.Length(_kind, _success), $"{_kind} {_success} {_cue.Sound}");
                        _last = _cue.At;
                    }
                    Assert.Greater(_last, 0f, $"{_kind} {_success} is silent");
                }
            }
            Assert.IsEmpty(PowerActTimeline.Cues(PowerActKind.None, true));
        }

        [Test]
        public void Curves_StartAndEndWhereTheyShould()
        {
            Assert.AreEqual(0f, ActCurves.Smooth(1f, 1f, 2f), 1e-5f);
            Assert.AreEqual(1f, ActCurves.Smooth(2f, 1f, 2f), 1e-5f);
            Assert.AreEqual(0f, ActCurves.Bump(3f, 1f, 2f), 1e-5f);
            Assert.AreEqual(1f, ActCurves.Bump(1.5f, 1f, 2f), 1e-5f);
            Assert.AreEqual(0f, ActCurves.Bite(0f, 1f, 0.5f), 1e-5f);
            Assert.AreEqual(ActCurves.Hash(12f), ActCurves.Hash(12f));
            Assert.That(ActCurves.Hash(12f), Is.InRange(0f, 1f));
        }
    }
}
