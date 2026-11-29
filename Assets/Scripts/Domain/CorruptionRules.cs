using Characters;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Who the corruption touches, per Wouh's definition of « Corrompu » (thread « Changement du terme de Corruption »,
    /// 2026-11-22; vote D1 of 2026-11-28: the game follows the role book). Innocents and Loners start healthy and are
    /// corrupted by the Anomalies. The Anomalies are always corrupted (Poyo, 2026-11-29): they do not need to be
    /// corrupted for their win, do not appear corrupted (healers and beacons see the Innocents only) and cannot be healed.
    /// </summary>
    public static class CorruptionRules
    {
        /// <summary>True for the camp that is corrupted by nature, from the start (the Anomalies).</summary>
        public static bool IsAlwaysCorrupted(FactionType faction) => faction == FactionType.anomaly;

        /// <summary>True when a player of this camp must be corrupted for the Anomalies to win (Innocents, Loners).</summary>
        public static bool CountsForAnomalyWin(FactionType faction) => !IsAlwaysCorrupted(faction);

        /// <summary>False for the Anomalies: a heal aimed at one has no effect.</summary>
        public static bool CanBeHealed(FactionType faction) => !IsAlwaysCorrupted(faction);
    }
}
