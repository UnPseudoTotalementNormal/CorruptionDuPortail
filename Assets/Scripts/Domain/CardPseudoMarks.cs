using Characters;

namespace CorruptionDuPortail.Domain
{
    /// <summary>What a card's pseudo says about its player, to the local viewer (Wouh's idea of 2026-11-22, mockups
    /// lotus-pseudo v1: L1 in the top-right corner, C2, S2, A2 without the drop). The colour of the pseudo tells the camp
    /// the viewer knows; the lotus tells the corruption the viewer knows (rotten lotus = corrupted, green lotus = healthy).
    /// </summary>
    public static class CardPseudoMarks
    {
        public enum Lotus
        {
            None,
            Healthy,
            Corrupted,
        }

        /// <summary>The camp the viewer knows: the revealed role's, else Innocent when everyone learnt it (Dr Gloubi's
        /// public heal), else unknown.</summary>
        public static FactionType KnownFaction(bool roleRevealed, FactionType revealedFaction, bool knownInnocent)
        {
            if (roleRevealed) return revealedFaction;
            return knownInnocent ? FactionType.chosen : FactionType.unknown;
        }

        /// <summary>The lotus on the card. Nothing when the viewer does not know the corruption, nor on an Anomaly the viewer
        /// knows (its red pseudo says it). An Anomaly the viewer does not know appears healthy: the Anomalies are always
        /// corrupted but never appear so (PR #240), and a missing lotus would give it away.</summary>
        public static Lotus LotusFor(bool corruptionKnown, bool isCorrupted, FactionType trueFaction, FactionType knownFaction)
        {
            if (!corruptionKnown || knownFaction == FactionType.anomaly) return Lotus.None;
            if (CorruptionRules.IsAlwaysCorrupted(trueFaction)) return Lotus.Healthy;
            return isCorrupted ? Lotus.Corrupted : Lotus.Healthy;
        }

        /// <summary>On the card of a camp whose logo tells the corruption, the lotus is not drawn beside the logo: the logo
        /// itself tells it, one medallion as on Wouh's card drawings. Innocent (mockups icones-factions v1, I2): the logo is
        /// the lotus, green when healthy, rotten when corrupted. Loner (v2, R3): its triangle, rusted when corrupted.
        /// Anomalies show no lotus at all.</summary>
        public static bool LotusInLogo(FactionType knownFaction, Lotus lotus) =>
            (knownFaction == FactionType.chosen || knownFaction == FactionType.marginal) && lotus != Lotus.None;

        /// <summary>A lotus on the card of a player whose camp the viewer does not know: a "?" medallion holds the logo's
        /// place and the lotus goes beside it, as on a Loner's card (mockups icones-factions v3, D1 with a question mark).
        /// Without it, a lone green lotus in the logo's corner read as the Innocent logo (v1, I2).</summary>
        public static bool UnknownCampMedallion(FactionType knownFaction, Lotus lotus) =>
            knownFaction == FactionType.unknown && lotus != Lotus.None;
    }
}
