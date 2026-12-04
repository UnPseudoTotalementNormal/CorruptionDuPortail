namespace CorruptionDuPortail.Domain
{
    /// <summary>What a tick of <see cref="VoteHold"/> decided.</summary>
    public enum VoteHoldStep
    {
        Idle,       // no hold running
        Holding,    // still filling
        Done,       // held long enough: the vote goes out now
        Released,   // the button came up before the end: nothing goes out
        AimLost,    // the reticle left the target: nothing goes out
    }

    /// <summary>
    /// "Valider pour voter" (Wouh's list, point 2; mockups valider-vote v1 G2): a vote goes out only after the button is
    /// held on its target for <see cref="Seconds"/>. A click in passing never votes; letting go or looking away before
    /// the end drops it. Nothing goes out before the end, so the others see nothing (A1) and a hold cut by the end of
    /// the vote counts for nothing (F1). Pure: the caller says each frame whether the button is down and the target aimed.
    /// </summary>
    public sealed class VoteHold
    {
        public const float Seconds = 1f;

        private float _elapsed;

        /// <summary>The target held, or null when no hold runs.</summary>
        public ulong? Target { get; private set; }

        /// <summary>0 → 1 while a hold runs; 0 otherwise.</summary>
        public float Progress => Target == null ? 0f : System.Math.Min(1f, _elapsed / Seconds);

        /// <summary>The button went down on <paramref name="_target"/>: a hold starts (a new one replaces a running one).</summary>
        public void Begin(ulong _target)
        {
            Target = _target;
            _elapsed = 0f;
        }

        /// <summary>Drops a running hold (the vote closed, the target can no longer be voted for).</summary>
        public void Cancel()
        {
            Target = null;
            _elapsed = 0f;
        }

        /// <summary>One frame: <paramref name="_held"/> = the button is still down, <paramref name="_aimed"/> = the target is
        /// still under the reticle (or the pointer). Done / Released / AimLost end the hold.</summary>
        public VoteHoldStep Tick(float _deltaSeconds, bool _held, bool _aimed)
        {
            if (Target == null)
            {
                return VoteHoldStep.Idle;
            }
            if (!_held)
            {
                Cancel();
                return VoteHoldStep.Released;
            }
            if (!_aimed)
            {
                Cancel();
                return VoteHoldStep.AimLost;
            }
            _elapsed += System.Math.Max(0f, _deltaSeconds);
            if (_elapsed >= Seconds)
            {
                Cancel();
                return VoteHoldStep.Done;
            }
            return VoteHoldStep.Holding;
        }
    }
}
