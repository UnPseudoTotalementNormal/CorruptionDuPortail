using System.Collections.Generic;
using CorruptionDuPortail.Domain.Localization;

namespace CorruptionDuPortail.Domain.Powers
{
    /// <summary>
    /// Buff du Robot (Wouh, board task): the powers that only work on another Innocent (Dr Gloubi's heal, the Dryade's
    /// blessing, Luma's guess) cannot target an Innocent the Robot hacked this night. The refusal shows only when one of
    /// them tries: the owner discovers the target was hacked (its card glitches for him, the Robot's mark in its bubble)
    /// and a line tells him to pick another target. The use is not spent. Pure: the effects of that refusal.
    /// </summary>
    public static class HackRefusal
    {
        public const string Message = "{0} est piraté par le Robot : vous ne pouvez pas le cibler cette nuit. Choisissez une autre cible."; // loc

        public static IReadOnlyList<EffectDescriptor> Effects(int ownerSlot, int targetSlot, string targetPseudo, int markCardEffectId) =>
            new EffectDescriptor[]
            {
                new RevealInfo(targetSlot, RevealField.Hacked, RevealVisibility.Personal, ownerSlot, true),
                new AddCardEffect(markCardEffectId, targetSlot, true, ownerSlot),
                new ChatBroadcast(Loc.Token(Message, targetPseudo), ChatWindows.Server, PowerEffectAudience.Specific(ownerSlot)),
            };
    }
}
