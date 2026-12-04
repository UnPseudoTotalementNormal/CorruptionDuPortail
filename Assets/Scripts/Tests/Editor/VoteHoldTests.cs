using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// "Valider pour voter" (mockups valider-vote v1 G2): the vote goes out only after a one-second hold on its target;
    /// a click in passing, letting go early or looking away sends nothing.
    /// </summary>
    [Category("Vote")]
    public class VoteHoldTests
    {
        [Test]
        public void NoHold_IsIdle()
        {
            var _hold = new VoteHold();
            Assert.AreEqual(VoteHoldStep.Idle, _hold.Tick(0.1f, true, true));
            Assert.AreEqual(0f, _hold.Progress);
            Assert.IsNull(_hold.Target);
        }

        [Test]
        public void HeldOneSecond_OnTarget_Votes()
        {
            var _hold = new VoteHold();
            _hold.Begin(3);
            for (int _i = 0; _i < 9; _i++)
            {
                Assert.AreEqual(VoteHoldStep.Holding, _hold.Tick(0.1f, true, true), $"frame {_i}");
            }
            Assert.AreEqual(0.9f, _hold.Progress, 1e-4f);
            Assert.AreEqual(VoteHoldStep.Done, _hold.Tick(0.1001f, true, true));
            Assert.IsNull(_hold.Target, "a finished hold does not vote twice");
            Assert.AreEqual(VoteHoldStep.Idle, _hold.Tick(0.1f, true, true));
        }

        [Test]
        public void QuickClick_SendsNothing()
        {
            var _hold = new VoteHold();
            _hold.Begin(3);
            Assert.AreEqual(VoteHoldStep.Holding, _hold.Tick(0.016f, true, true));
            Assert.AreEqual(VoteHoldStep.Released, _hold.Tick(0.016f, false, true));
            Assert.AreEqual(0f, _hold.Progress);
        }

        [Test]
        public void LetGoAtNinetyPercent_SendsNothing()
        {
            var _hold = new VoteHold();
            _hold.Begin(3);
            Assert.AreEqual(VoteHoldStep.Holding, _hold.Tick(0.9f, true, true));
            Assert.AreEqual(VoteHoldStep.Released, _hold.Tick(0.05f, false, true));
        }

        [Test]
        public void LookingAway_SendsNothing()
        {
            var _hold = new VoteHold();
            _hold.Begin(3);
            Assert.AreEqual(VoteHoldStep.Holding, _hold.Tick(0.5f, true, true));
            Assert.AreEqual(VoteHoldStep.AimLost, _hold.Tick(0.1f, true, false));
            Assert.IsNull(_hold.Target);
        }

        [Test]
        public void NewPress_RestartsFromZero()
        {
            var _hold = new VoteHold();
            _hold.Begin(3);
            _hold.Tick(0.8f, true, true);
            _hold.Begin(5);
            Assert.AreEqual(5UL, _hold.Target);
            Assert.AreEqual(0f, _hold.Progress);
            Assert.AreEqual(VoteHoldStep.Holding, _hold.Tick(0.5f, true, true));
        }

        [Test]
        public void Cancel_DropsTheHold()
        {
            var _hold = new VoteHold();
            _hold.Begin(3);
            _hold.Tick(0.5f, true, true);
            _hold.Cancel();
            Assert.AreEqual(VoteHoldStep.Idle, _hold.Tick(0.9f, true, true));
        }
    }
}
