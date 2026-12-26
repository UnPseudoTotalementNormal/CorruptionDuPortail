namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// How the board's cards are arranged (Poyo, 2026-10-08: no card, vote button or vote count may be hidden, in the
    /// top view or seated first person, hovered or not; three arrangements to choose from, all measured by the
    /// autoplay card visibility probe at every table size from 5 to 14).
    /// </summary>
    public enum CardGridPreset
    {
        /// <summary>Lines aligned on the board's left edge, the grid raised towards the characters bar.</summary>
        RaisedLeft = 0,
        /// <summary>Each line centred on the board; a single line sits full size a little lower than the first of two.</summary>
        Centred = 1,
        /// <summary>Each line centred on the board; a single line sits full size at the top, like the first line of two.</summary>
        CentredTop = 2,
    }

    /// <summary>One table size's grid: cards per line, card scale, line spacing and first line z (board units).</summary>
    public readonly struct CardGrid
    {
        public readonly int Columns;
        public readonly float Scale;
        public readonly float LineSpacing;
        public readonly float FirstLineZ;
        public readonly bool Centred;

        public CardGrid(int columns, float scale, float lineSpacing, float firstLineZ, bool centred)
        {
            Columns = columns;
            Scale = scale;
            LineSpacing = lineSpacing;
            FirstLineZ = firstLineZ;
            Centred = centred;
        }
    }

    /// <summary>
    /// Pure board card-placement layout (Story 11.2, reworked 2026-10-08). No engine types: the adapter
    /// (<c>BoardManager</c>) passes the board's anchors as plain floats and wraps the result into a <c>Vector3</c>.
    /// Board units (the board's local space): a full-size card is 6.3 × 8.8; its vote panel hangs below it and, when the
    /// card is hovered (which also enlarges it), slides further down (vote count text down to 6.89 × scale × ~1.1 under
    /// the card's centre); the "Moi" tag stands up to 2.6 × scale above the local player's card. What a grid must fit,
    /// measured in game (1600 × 900, autoplay probe): between the characters bar (z ≈ +9.8 from the first line's
    /// historical origin) and the bottom HUD / skip button (z ≈ −13.6). Two lines can only fit that with the hovered
    /// vote text clear of the next line at about 0.86 scale; a single line keeps full size.
    /// </summary>
    public sealed class CardLayout
    {
        // Full-size card in board units, and the historical spacings.
        public const float CardWidth = 6.3f;
        public const float CardDepth = 8.8f;
        public const float ColumnSpacing = 7f;

        /// <summary>The grid for <paramref name="cardCount"/> cards in <paramref name="preset"/>.</summary>
        public CardGrid GridFor(int cardCount, CardGridPreset preset)
        {
            bool _centred = preset != CardGridPreset.RaisedLeft;
            if (cardCount == 6)
            {
                // Six full-size cards in one line stuck out of the table about 0.4 m on each side (2026-12-16): two lines
                // of 3 instead (Poyo: « fais une autre rangée »), at the two-line size, the largest two lines can take.
                return new CardGrid(3, 0.86f, 10.6f, 3.6f, _centred);
            }
            if (cardCount <= 5)
            {
                // One line, full size. Top = where the first of two lines sits; Centred = lower, but not below 0.8:
                // closer to the seated player, a hovered card's vote button edge went under its neighbour (UI raycast:
                // the neighbour's face canvas outranks the vote panel), measured 2026-10-08.
                float _z = preset == CardGridPreset.Centred ? 1.2f : 2.8f;
                return new CardGrid(6, 1f, 0f, _z, _centred);
            }
            if (cardCount <= 12)
            {
                // Two lines of 6: the far line's hovered vote text must clear the near line (spacing), the near line's
                // must stay above the bottom HUD (scale), the "Moi" tag under the characters bar (first line z).
                return new CardGrid(6, 0.86f, 10.6f, 3.6f, _centred);
            }
            // 13-14 seats: two lines of 7, at 0.78 so a line of 7 stays on the table (at 0.84 it stuck out about 0.6 m on
            // each side, Poyo's capture of 2026-12-16). Beyond (no preset ships it), more columns and smaller cards.
            int _columns = System.Math.Max(7, (cardCount + 1) / 2);
            return new CardGrid(_columns, 0.78f * 7f / _columns, 10.4f * 7f / _columns, 3.5f, _centred);
        }

        /// <summary>
        /// Local placement of card <paramref name="cardIndex"/> of <paramref name="cardCount"/> in <paramref name="grid"/>.
        /// Lines fill left to right, then the next line one <c>LineSpacing</c> further along −z. Left-aligned: the
        /// first column's left edge stays on the full-size first column's left edge (<paramref name="originX"/> −
        /// half a card). Centred: each line is centred on <paramref name="centreX"/>. y is never modified.
        /// </summary>
        public CardPlacement Place(int cardIndex, int cardCount, CardGrid grid, float originX, float originY, float originZ,
            float centreX)
        {
            if (cardIndex < 0)
            {
                cardIndex = 0;
            }
            int _line = cardIndex / grid.Columns;
            int _column = cardIndex % grid.Columns;
            float _spacing = ColumnSpacing * grid.Scale;
            float _x;
            if (grid.Centred)
            {
                int _inLine = System.Math.Min(grid.Columns, System.Math.Max(1, cardCount - _line * grid.Columns));
                _x = centreX + (_column - (_inLine - 1) / 2f) * _spacing;
            }
            else
            {
                _x = originX - CardWidth / 2f * (1f - grid.Scale) + _column * _spacing;
            }
            return new CardPlacement(_x, originY, originZ + grid.FirstLineZ - _line * grid.LineSpacing);
        }

        /// <summary>
        /// Where the Messager's phone cord plugs into a card, and the empty lane it follows to get there (maquettes
        /// messager-appel v2, L1: it never passes over another card): between the two lines, or just under a single one. A card
        /// of the far line takes it by its near edge; one of the near line by its far edge, or by its left edge when it is the
        /// first of a line that leaves room beside it.
        /// </summary>
        public CordPlug PlugFor(int cardIndex, int cardCount, CardGrid grid, float originX, float originY, float originZ, float centreX)
        {
            CardPlacement _card = Place(cardIndex, cardCount, grid, originX, originY, originZ, centreX);
            float _halfDepth = CardDepth / 2f * grid.Scale, _halfWidth = CardWidth / 2f * grid.Scale;
            float _firstNearEdge = originZ + grid.FirstLineZ - _halfDepth;
            bool _single = cardCount <= grid.Columns;
            float _lane = _single ? _firstNearEdge - CordRoom : (_firstNearEdge + originZ + grid.FirstLineZ - grid.LineSpacing + _halfDepth) / 2f;
            if (cardIndex < grid.Columns)
            {
                return new CordPlug(_card.X, _card.Z - _halfDepth, _lane, false);
            }
            CardPlacement _corner = Place(0, cardCount, grid, originX, originY, originZ, centreX);
            bool _roomBeside = cardIndex % grid.Columns == 0 && _card.X - _corner.X > ColumnSpacing * grid.Scale;
            return _roomBeside
                ? new CordPlug(_card.X - _halfWidth, _card.Z, _lane, true)
                : new CordPlug(_card.X, _card.Z + _halfDepth, _lane, false);
        }

        private const float CordRoom = 1.6f;
    }

    /// <summary>The end of the Messager's phone cord on a card, and the z of the lane it comes by (board units).</summary>
    public readonly struct CordPlug
    {
        public readonly float X;
        public readonly float Z;
        public readonly float LaneZ;
        public readonly bool FromLeft;

        public CordPlug(float x, float z, float laneZ, bool fromLeft)
        {
            X = x;
            Z = z;
            LaneZ = laneZ;
            FromLeft = fromLeft;
        }
    }

    /// <summary>Plain-float local placement returned by <see cref="CardLayout"/> (adapter wraps it into a Vector3).</summary>
    public readonly struct CardPlacement
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public CardPlacement(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }
}
