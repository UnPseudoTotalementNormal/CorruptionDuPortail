using System;
using System.Collections.Generic;

namespace CorruptionDuPortail.Domain
{
    /// <summary>A role's print on the board: the nail it hangs from (its top centre) and how crooked it hangs.</summary>
    public readonly struct RolePrintSlot
    {
        public readonly float X;
        public readonly float Y;
        /// <summary>Degrees, counter-clockwise.</summary>
        public readonly float Tilt;

        public RolePrintSlot(float x, float y, float tilt)
        {
            X = x;
            Y = y;
            Tilt = tilt;
        }
    }

    /// <summary>The centre of a camp's badge.</summary>
    public readonly struct RoleBadgeSlot
    {
        public readonly float X;
        public readonly float Y;

        public RoleBadgeSlot(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>Where everything on the board goes, in the board's own units, from its centre, y up.</summary>
    public sealed class RoleBoardPlan
    {
        /// <summary>One unit of the mockup (the cork is 110 of them high).</summary>
        public readonly float Unit;
        /// <summary>Side of a print, its paper edge included.</summary>
        public readonly float PrintSize;
        /// <summary>How far under the print's top its nail is.</summary>
        public readonly float NailInset;
        public readonly float BadgeSize;
        /// <summary>One per role, in the order of the groups.</summary>
        public readonly RolePrintSlot[] Prints;
        /// <summary>One per group.</summary>
        public readonly RoleBadgeSlot[] Badges;

        public RoleBoardPlan(float unit, float printSize, float nailInset, float badgeSize, RolePrintSlot[] prints, RoleBadgeSlot[] badges)
        {
            Unit = unit;
            PrintSize = printSize;
            NailInset = nailInset;
            BadgeSize = badgeSize;
            Prints = prints;
            Badges = badges;
        }
    }

    /// <summary>
    /// The board of the game's roles as an investigation board (mockups barre-roles v1, F1 + P2, Poyo 2026-12-26: his bar,
    /// improved): the same cork, each camp's badge above its roles, a red thread from the badge to each print. Consecutive
    /// roles of one camp make a group; the groups keep the night's order. Every number is the voted mockup's, drawn on a
    /// cork 734 by 110.
    /// </summary>
    public static class RoleBoardLayout
    {
        public const float BoardHeight = 110f;
        /// <summary>Cork left bare at each end.</summary>
        private const float SideMargin = 15f;
        /// <summary>Room between two groups, in prints.</summary>
        private const float GroupGap = 0.42f;
        private const float MaxStep = 60f;
        private const float MaxPrint = 55f;
        /// <summary>Under this size the prints of a full table overlap a little rather than shrink with their step.</summary>
        private const float CrowdedPrint = 44.5f;
        private const float NailHeight = 6f;
        private const float NailInset = 5f;
        private const float BadgeHeight = 36.5f;
        private const float MaxBadge = 33f;

        /// <summary>The plan of a board <paramref name="width"/> by <paramref name="height"/> for these groups of roles.</summary>
        public static RoleBoardPlan For(IReadOnlyList<int> groups, float width, float height)
        {
            float unit = height / BoardHeight;
            int count = 0;
            for (int g = 0; g < groups.Count; g++) count += groups[g];
            if (count == 0 || unit <= 0f)
            {
                return new RoleBoardPlan(Math.Max(unit, 0f), 0f, 0f, 0f, Array.Empty<RolePrintSlot>(), Array.Empty<RoleBadgeSlot>());
            }

            float steps = count + (groups.Count - 1) * GroupGap;
            float step = Math.Min(MaxStep, (width / unit - 2f * SideMargin) / (steps + GroupGap));
            float print = Math.Min(MaxPrint, Math.Max(step * 0.97f, Math.Min(step * 1.18f, CrowdedPrint)));

            var prints = new RolePrintSlot[count];
            var badges = new RoleBadgeSlot[groups.Count];
            float x = -steps * step / 2f;
            int i = 0;
            for (int g = 0; g < groups.Count; g++)
            {
                float centre = x + groups[g] * step / 2f;
                badges[g] = new RoleBadgeSlot(centre * unit, BadgeHeight * unit);
                for (int k = 0; k < groups[g]; k++, i++)
                {
                    float at = x + (k + 0.5f) * step;
                    float aside = (at - centre) / 70f;
                    // The prints of a group hang in a slight arc under their badge, each a little crooked.
                    float y = NailHeight + Math.Min(5f, aside * aside * 3f);
                    prints[i] = new RolePrintSlot(at * unit, y * unit, (-aside * 0.035f + Crooked(i)) * 180f / (float)Math.PI);
                }
                x += (groups[g] + GroupGap) * step;
            }
            return new RoleBoardPlan(unit, print * unit, NailInset * unit, Math.Min(MaxBadge, step * 1.05f) * unit, prints, badges);
        }

        // The same print always hangs the same way (radians, the mockup's own draw): nothing moves when the bar is rebuilt.
        private static float Crooked(int index)
        {
            double draw = Math.Sin(((index + 3) * 3 + 1) * 127.1 + 11.7) * 43758.5453;
            return (float)((draw - Math.Floor(draw)) * 2.0 - 1.0) * 0.055f;
        }
    }
}
