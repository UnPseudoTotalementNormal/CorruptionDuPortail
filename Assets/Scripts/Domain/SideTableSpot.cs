using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Where the small table stands by day beside the player's chair. Poyo put it there himself with 6 players (maquettes
    /// jolie-lumiere v2, G1): on their left, a little ahead, low. From 8 players on the chairs stand side by side and that
    /// place is inside the neighbour's: the table then turns around the player's own chair toward the middle of the circle,
    /// just enough to stand clear. It keeps its distance and its height, so it stays within reach and out of the resting view.
    /// Seen from above, metres, in the player's own frame: x to their right, z ahead. Pure: testable in EditMode.
    /// </summary>
    public static class SideTableSpot
    {
        // The neighbour, measured on the seated cat (x4.5) in its own frame: its chair, down to the floor, then at the height of
        // the table's top the cat itself, its arms hanging on both sides.
        private const float ChairHalfWidth = 6.9f;
        private const float ChairHalfDepth = 6.2f;
        private const float ArmsHalfWidth = 7.4f;
        private const float CatBack = -2f;
        private const float CatFront = 3.4f;

        /// <summary>The table's foot on the floor (MessageStationStand.StandMesh).</summary>
        public const float FootRadius = 1.75f;

        /// <summary>Room kept between the table and the neighbour.</summary>
        public const float Gap = 0.3f;

        /// <summary>
        /// By how many degrees the table turns around the player's chair, toward the middle of the circle, from the asked place
        /// (<paramref name="x"/>, <paramref name="z"/>) to stand clear of both neighbours. 0 = the asked place, also when no
        /// place is free.
        /// </summary>
        /// <param name="seats">Players around the circle, the player included.</param>
        /// <param name="radius">The circle everyone sits on.</param>
        /// <param name="topRadius">The table's round top.</param>
        public static float TurnToClear(float x, float z, int seats, float radius, float topRadius)
        {
            if (seats < 3)
            {
                return 0f; // alone, or the other player across the circle
            }
            double away = Math.Sqrt(x * x + z * z);
            double asked = Math.Atan2(Math.Abs(x), z); // from straight ahead
            double side = x < 0f ? -1 : 1;
            for (int degrees = 0; degrees * Math.PI / 180 <= asked; degrees++)
            {
                double angle = asked - degrees * Math.PI / 180;
                double atX = side * away * Math.Sin(angle), atZ = away * Math.Cos(angle);
                if (IsClear(atX, atZ, 1, seats, radius, topRadius) && IsClear(atX, atZ, seats - 1, seats, radius, topRadius))
                {
                    return degrees;
                }
            }
            return 0f;
        }

        // Whether a table there stands clear of the player so many seats further round the circle (1 = the one on the left).
        private static bool IsClear(double x, double z, int seat, int seats, double radius, double topRadius)
        {
            double turn = 2 * Math.PI * seat / seats;
            double fromX = x + radius * Math.Sin(turn), fromZ = z - radius * (1 - Math.Cos(turn));
            // Into the neighbour's own frame: it faces the middle too.
            double sideways = fromX * Math.Cos(turn) - fromZ * Math.Sin(turn);
            double ahead = fromX * Math.Sin(turn) + fromZ * Math.Cos(turn);
            return Away(sideways, ahead, ChairHalfWidth, -ChairHalfDepth, ChairHalfDepth) >= FootRadius + Gap
                   && Away(sideways, ahead, ArmsHalfWidth, CatBack, CatFront) >= topRadius + Gap;
        }

        private static double Away(double x, double z, double halfWidth, double back, double front)
        {
            double dx = Math.Max(Math.Abs(x) - halfWidth, 0), dz = Math.Max(Math.Max(back - z, z - front), 0);
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
