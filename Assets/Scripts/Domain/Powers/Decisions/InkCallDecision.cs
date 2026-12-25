namespace CorruptionDuPortail.Domain.Powers.Decisions
{
    /// <summary>
    /// PBoundByInk, the moment the Messager calls (maquettes messager-appel v1, R1): the player he picked is targeted, and that
    /// is all. The link itself (the private channel, so the voice, and the marks) waits for the answer:
    /// <see cref="BoundByInkDecision"/>.
    /// </summary>
    public sealed class InkCallDecision : IPowerDecision
    {
        public PowerId Id => PowerId.BoundByInk;
        public bool IsPassive => false;

        public PowerOutcome Decide(in PowerContext ctx) => PowerOutcome.Accept(new NewTargeting(ctx.OwnerSlot, ctx.TargetSlot));
    }
}
