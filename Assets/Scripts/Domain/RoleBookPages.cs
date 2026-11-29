using System;
using System.Collections.Generic;
using Characters;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Page order and navigation of the main menu's role book, kept pure so it is EditMode-testable without UI
    /// Toolkit. One page per role, grouped in chapters by faction (anomalies, then élus, then marginaux, like the
    /// lobby tablet); inside a chapter the roles keep the pool's order. Roles of an unknown faction are left out.
    /// </summary>
    public static class RoleBookPages
    {
        public static readonly FactionType[] ChapterOrder = { FactionType.anomaly, FactionType.chosen, FactionType.marginal };

        public static List<T> Order<T>(IEnumerable<T> roles, Func<T, FactionType> factionOf)
        {
            var pages = new List<T>();
            foreach (FactionType chapter in ChapterOrder)
                foreach (T role in roles)
                    if (role != null && factionOf(role) == chapter) pages.Add(role);
            return pages;
        }

        /// <summary>Index of the chapter's first page (a faction tab opens there), or -1 when the chapter is empty.</summary>
        public static int FirstPageOf<T>(IReadOnlyList<T> pages, Func<T, FactionType> factionOf, FactionType chapter)
        {
            for (var i = 0; i < pages.Count; i++)
                if (factionOf(pages[i]) == chapter) return i;
            return -1;
        }

        /// <summary>Turn <paramref name="delta"/> pages; a book stops at its covers (no wrap).</summary>
        public static int Turn(int current, int delta, int pageCount)
        {
            if (pageCount <= 0) return -1;
            int next = current + delta;
            return next < 0 ? 0 : next >= pageCount ? pageCount - 1 : next;
        }

        /// <summary>
        /// The spreads each turning sheet lands on, going from <paramref name="from"/> to <paramref name="to"/>: one per
        /// spread when close, at most <paramref name="maxSheets"/> spread evenly for a far jump (a riffle). Ends on
        /// <paramref name="to"/>; empty when there is nothing to turn.
        /// </summary>
        public static List<int> RiffleSteps(int from, int to, int maxSheets)
        {
            var steps = new List<int>();
            int distance = Math.Abs(to - from);
            if (distance == 0 || maxSheets <= 0) return steps;
            int count = Math.Min(distance, maxSheets);
            for (var k = 1; k <= count; k++)
            {
                int step = from + (int)Math.Round((to - from) * (double)k / count, MidpointRounding.AwayFromZero);
                if (steps.Count == 0 || steps[steps.Count - 1] != step) steps.Add(step);
            }
            return steps;
        }
    }
}
