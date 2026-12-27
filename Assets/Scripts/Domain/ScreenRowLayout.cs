using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>A card's centre on the screen, in screen half-heights (see <see cref="ScreenRowLayout"/>).</summary>
    public readonly struct ScreenRowSlot
    {
        public readonly float X;
        public readonly float Y;

        public ScreenRowSlot(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Where the day's cards and roles sit on the screen (T23; mockups infos-jour v1 P3 + C0, Poyo 2026-12-27: "y'a beaucoup
    /// trop de trucs en bas"): the players' cards (key 1) in columns against the right edge, the roles of the game with
    /// their two counters (key 2) alone at the bottom. Each goes out by its nearest edge when it is closed, and neither
    /// moves for the other.
    ///
    /// Every length is in SCREEN HALF-HEIGHTS: the screen spans y in [-1, 1] (bottom to top) and x in
    /// [-aspect, aspect], origin at its centre. The presenter turns them into world units with the camera's field of
    /// view (one half-height = distance × tan(fov / 2)), so they keep their size whatever the window.
    /// Defaults = the mockup at 1600 × 900 (one half-height = 450 px).
    /// </summary>
    public static class ScreenRowLayout
    {
        /// <summary>Gap under the roles row (mockup 22 px).</summary>
        public const float BottomMargin = 22f / 450f;
        /// <summary>Height of the roles row (mockup 110 px).</summary>
        public const float RolesHeight = 110f / 450f;
        /// <summary>Card height when they all fit (C0: the size they had in the row, 184 px).</summary>
        public const float CardHeight = 184f / 450f;
        /// <summary>Up to this many cards, two columns; three beyond.</summary>
        public const int TwoColumnsUpTo = 8;
        /// <summary>Above the first cards: "Moi" stands over the player's own, always the first one (54 px, measured in game).</summary>
        public const float ColumnsTop = 54f / 450f;
        /// <summary>Between the last column and the screen's edge (mockup 14 px): more than a card grows under the pointer.</summary>
        public const float ColumnsRight = 14f / 450f;
        /// <summary>Under each card, its vote line ("A voté") and some air (27.5 px), and what the air may take when there is room.</summary>
        public const float VoteLine = 27.5f / 450f;
        public const float SpareGap = 10f / 450f;
        /// <summary>Between two columns, as a share of a card's width: the raised card moves into it (<see cref="RaisedOut"/>).</summary>
        public const float ColumnGapRatio = 26f / 132f;
        /// <summary>Widest the columns may be (352 px): beyond, they would reach the roles row of a 16:9 screen.</summary>
        public const float ColumnsMaxWidth = 352f / 450f;
        /// <summary>The written chat's corner, bottom left (359 px, see ChatHud): the roles row never goes over it.</summary>
        public const float ChatWidth = 359f / 450f;
        /// <summary>Between the roles row and the columns when they get close (narrow screens).</summary>
        public const float RolesGap = 14f / 450f;
        /// <summary>What is closed waits this far past the edge.</summary>
        public const float HiddenMargin = 0.08f;
        /// <summary>My vote (anonymous or not) keeps my voted player's card out of its column, toward the room, by this share
        /// of a card's width: as far as it rose in the row, and as the gap between two columns allows. Upward it would cover the vote line of the card above.</summary>
        public const float RaisedOut = 24f / 132f;

        /// <summary>How many columns <paramref name="count"/> cards take.</summary>
        public static int ColumnsFor(int count) => count <= TwoColumnsUpTo ? 2 : 3;

        /// <summary>
        /// The card height for <paramref name="count"/> cards <paramref name="cardAspect"/> wide (width / height): their full
        /// size, smaller when a column would be taller than the screen or the columns wider than they may be.
        /// </summary>
        public static float CardHeightFor(int count, float cardAspect)
        {
            if (count <= 0 || cardAspect <= 0f)
            {
                return CardHeight;
            }
            float tall = (2f - ColumnsTop) / RowsFor(count) - VoteLine;
            float wide = ColumnsMaxWidth / (WidthInCards(ColumnsFor(count)) * cardAspect);
            return Math.Min(CardHeight, Math.Min(tall, wide));
        }

        /// <summary>The centres of <paramref name="count"/> cards, line by line from the top left one.</summary>
        public static ScreenRowSlot[] CardSlots(int count, float aspect, float cardAspect, bool cardsOpen)
        {
            if (count <= 0)
            {
                return Array.Empty<ScreenRowSlot>();
            }
            int columns = ColumnsFor(count), rows = RowsFor(count);
            float height = CardHeightFor(count, cardAspect);
            float width = height * cardAspect;
            float stepX = width * (1f + ColumnGapRatio);
            float stepY = Math.Min((2f - ColumnsTop) / rows, height + VoteLine + SpareGap);
            float left = CardsLeft(count, aspect, cardAspect) + width / 2f;
            float top = 1f - ColumnsTop - height / 2f;
            // Closed: the whole block past the right edge.
            float away = cardsOpen ? 0f : WidthInCards(columns) * width + ColumnsRight + HiddenMargin;
            var slots = new ScreenRowSlot[count];
            for (int i = 0; i < count; i++)
            {
                slots[i] = new ScreenRowSlot(left + away + i % columns * stepX, top - i / columns * stepY);
            }
            return slots;
        }

        /// <summary>How far up a card centred at <paramref name="y"/> goes when it grows under the pointer, so that its vote line
        /// (23 px under it) stays on the screen: the last line of cards only.</summary>
        public static float HoverRise(float y, float height, float zoom) =>
            Math.Max(0f, (height / 2f + 23f / 450f) * zoom - (y + 1f));

        /// <summary>The left edge of the columns (open).</summary>
        public static float CardsLeft(int count, float aspect, float cardAspect) =>
            aspect - ColumnsRight - WidthInCards(ColumnsFor(count)) * CardHeightFor(count, cardAspect) * cardAspect;

        /// <summary>Vertical centre of the roles row (open: at the bottom; closed: under the screen).</summary>
        public static float RolesCentreY(bool rolesOpen) =>
            rolesOpen ? -1f + BottomMargin + RolesHeight / 2f : -1f - RolesHeight / 2f - HiddenMargin;

        /// <summary>
        /// The roles row, <paramref name="width"/> wide at full size, between the written chat and the columns of
        /// <paramref name="count"/> cards: in the middle of the screen when it is clear of both, else moved aside, else smaller.
        /// Its place does not depend on what is open: closing one never moves the other.
        /// </summary>
        public static void RolesPlace(float width, int count, float aspect, float cardAspect, out float centreX, out float scale)
        {
            float left = -aspect + ChatWidth;
            float right = (count > 0 ? CardsLeft(count, aspect, cardAspect) : aspect) - RolesGap;
            scale = width > 0f ? Math.Max(0.1f, Math.Min(1f, (right - left) / width)) : 1f;
            float half = width * scale / 2f;
            centreX = Math.Max(left + half, Math.Min(right - half, 0f));
        }

        /// <summary>The first card of the last line.</summary>
        public static int LastLineFrom(int count) => count <= 0 ? 0 : (RowsFor(count) - 1) * ColumnsFor(count);

        private static int RowsFor(int count) => (count + ColumnsFor(count) - 1) / ColumnsFor(count);

        // The columns' width, counted in cards: the cards and the gaps between them.
        private static float WidthInCards(int columns) => columns + (columns - 1) * ColumnGapRatio;
    }
}
