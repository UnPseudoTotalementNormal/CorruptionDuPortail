using Characters;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Who the corruption touches, per Wouh's definition of « Corrompu » (thread « Changement du terme de Corruption »,
    /// 2026-11-22; vote D1 of 2026-11-28: the game follows the role book). Innocents and Loners start healthy and are
    /// corrupted by the Anomalies; the Anomalies never are, do not appear corrupted, and do not count for their win.
    /// </summary>
    public static class CorruptionRules
    {
        /// <summary>True when a player of this camp can be corrupted (and so counts for the Anomalies' win).</summary>
        public static bool CanBeCorrupted(FactionType faction) => faction != FactionType.anomaly;
    }
}
