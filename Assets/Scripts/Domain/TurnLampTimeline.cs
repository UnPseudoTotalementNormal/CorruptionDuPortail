using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Timing of the lamp over the table on the local player's turn at night (maquettes jolie-lumiere v2, T1 « la lampe du
    /// jour se rallume », Poyo 2026-12-23): an old bulb that catches, dies, catches again and holds, while the lamp swings
    /// and comes to rest; when the turn ends it crackles and dies. Pure: the presenter feeds it the seconds since the turn
    /// started or ended.
    /// </summary>
    public static class TurnLampTimeline
    {
        /// <summary>From here the bulb holds: it no longer changes until the turn ends.</summary>
        public const double LitSeconds = 1.1;

        /// <summary>From here the bulb is out.</summary>
        public const double OutSeconds = 0.6;

        /// <summary>From here the lamp hangs still (what is left of its swing would not show).</summary>
        public const double StillSeconds = 7;

        private static readonly double[] CatchTimes = { 0, 0.05, 0.11, 0.22, 0.27, 0.34, 0.44, 0.51, 0.72, LitSeconds };
        private static readonly double[] CatchLevels = { 0, 0.55, 0.06, 0.02, 0.78, 0.2, 0.1, 1.12, 0.94, 1 };
        private static readonly double[] DieTimes = { 0, 0.05, 0.1, 0.18, 0.34, OutSeconds };
        private static readonly double[] DieLevels = { 1, 0.42, 0.66, 0.2, 0.06, 0 };

        /// <summary>How lit the bulb is (1 = as tuned, a little more the instant it holds), seconds after the turn started.</summary>
        public static double Catching(double elapsed) => Follow(CatchTimes, CatchLevels, elapsed);

        /// <summary>What is left of its light, 1 to 0, seconds after the turn ended.</summary>
        public static double Dying(double elapsed) => Follow(DieTimes, DieLevels, elapsed);

        /// <summary>Where the lamp is on its swing, between -1 and 1 of its reach, seconds after it was lit.</summary>
        public static double Swing(double elapsed) =>
            elapsed <= 0 || elapsed >= StillSeconds ? 0 : Math.Exp(-elapsed / 1.2) * Math.Sin(elapsed * 3.2);

        // Straight from one point to the next, still before the first and after the last.
        private static double Follow(double[] times, double[] levels, double at)
        {
            if (at <= times[0]) return levels[0];
            for (int i = 1; i < times.Length; i++)
            {
                if (at < times[i])
                {
                    return levels[i - 1] + (levels[i] - levels[i - 1]) * (at - times[i - 1]) / (times[i] - times[i - 1]);
                }
            }
            return levels[levels.Length - 1];
        }
    }
}
