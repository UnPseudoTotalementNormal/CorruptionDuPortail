using System.Collections.Generic;
using Characters;

namespace CorruptionDuPortail.Domain.Powers
{
    /// <summary>
    /// Pure read-only view of the character roster for roster-reading power decisions: the logical
    /// slots in play, plus per-slot faction and display pseudo. The runtime holder builds it from the
    /// live characters; EditMode tests supply a plain fake. No engine types leak (FactionType is a
    /// Domain enum).
    /// </summary>
    public interface IRosterView
    {
        IReadOnlyList<int> Slots { get; }
        FactionType FactionOf(int slot);
        /// <summary>
        /// The camp the roles that READ a camp see (Repenti, Traqueuse, Orpheline): the real faction, except an Innocent
        /// the Robot hacked this night, seen as a Solitaire until dawn (Wouh, board « Buff du Robot »). The anomalies'
        /// powers and the win conditions keep <see cref="FactionOf"/>.
        /// </summary>
        FactionType PerceivedFactionOf(int slot) => HackPerception.Seen(FactionOf(slot), IsHackedTonight(slot));
        /// <summary>Whether the slot's character is an Innocent hacked by the Robot this night (until dawn).</summary>
        bool IsHackedTonight(int slot) => false;
        string PseudoOf(int slot);
        /// <summary>True if the two slots' characters have the same role (role-match powers).</summary>
        bool SameRole(int slotA, int slotB);
        /// <summary>True if the slot's character has the Robot role (HighPriorityBounty).</summary>
        bool IsRobot(int slot);
        /// <summary>Whether the slot's character is currently healed (Blessing skips re-heal).</summary>
        bool IsHealed(int slot);
        /// <summary>Whether the slot's character is currently corrupted (DroolyHealing only heals a corrupted/healed target).</summary>
        bool IsCorrupted(int slot);
        /// <summary>Whether the slot's character is currently chained (ChainedByShadows "sole anomaly still in play" count).</summary>
        bool IsChained(int slot);
        /// <summary>Whether the slot's character is currently eliminated (ChainedByShadows "sole anomaly still in play" count).</summary>
        bool IsEliminated(int slot);
        /// <summary>Whether the slot's character is a fake one (an unassigned role of the composition, no player).</summary>
        bool IsFake(int slot);
        /// <summary>The slot's character's role display name (message composition).</summary>
        string RoleNameOf(int slot);
    }

    /// <summary>Buff du Robot (Wouh, board): the camp a camp-reading role sees for a player.</summary>
    public static class HackPerception
    {
        public static FactionType Seen(FactionType real, bool hackedTonight) =>
            real == FactionType.chosen && hackedTonight ? FactionType.marginal : real;
    }
}
