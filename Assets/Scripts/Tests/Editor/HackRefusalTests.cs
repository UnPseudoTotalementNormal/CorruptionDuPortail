using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using CorruptionDuPortail.Domain.Powers;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>Buff du Robot: what the owner of Gloubi / Dryade / Luma learns when the hacked target is refused.</summary>
    public class HackRefusalTests
    {
        [Test]
        public void Refusal_RevealsTheHackToTheOwnerOnly_AndTellsHimToPickAnother()
        {
            CollectionAssert.AreEqual(new EffectDescriptor[]
            {
                new RevealInfo(4, RevealField.Hacked, RevealVisibility.Personal, 2, true),
                new AddCardEffect(6, 4, true, 2),
                new ChatBroadcast(Loc.Token(HackRefusal.Message, "Bob"), ChatWindows.Server, PowerEffectAudience.Specific(2)),
            }, HackRefusal.Effects(2, 4, "Bob", 6));
        }
    }
}
