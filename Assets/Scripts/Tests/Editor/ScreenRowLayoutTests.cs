using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>Mockups infos-jour v1, P3 + C0 (Poyo, 2026-12-27): the day's cards in columns on the right, the roles at the bottom.</summary>
    public class ScreenRowLayoutTests
    {
        private const float Wide = 16f / 9f;
        private const float Deck = 16f / 10f;
        private const float Old = 4f / 3f;
        private const float Card = 6.3f / 8.8f;
        // The roles' board and its two counters, measured in the game (854 px on a 1600 x 900 screen).
        private const float Roles = 854f / 450f;
        private const float CardShare = 1.15f; // Card.prefab's hoverZoom

        [Test]
        public void EightCards_KeepTheirSize_InTwoColumnsOfFour()
        {
            ScreenRowSlot[] slots = ScreenRowLayout.CardSlots(8, Wide, Card, true);

            Assert.AreEqual(ScreenRowLayout.CardHeight, ScreenRowLayout.CardHeightFor(8, Card), 0.002f);
            for (int i = 0; i < 8; i++)
            {
                Assert.AreEqual(slots[i % 2].X, slots[i].X, 1e-5f, $"card {i}: its column");
                Assert.AreEqual(slots[i / 2 * 2].Y, slots[i].Y, 1e-5f, $"card {i}: its line");
            }
            Assert.Greater(slots[1].X, slots[0].X);
            Assert.Less(slots[2].Y, slots[0].Y);
        }

        // Every table the game seats: on screen, one under the other with room for the vote line, no two on each other.
        [Test]
        public void EveryTable_StaysOnScreen_WithItsVoteLines([Range(1, 18)] int count, [Values(Wide, Deck, Old, 21f / 9f)] float aspect)
        {
            ScreenRowSlot[] slots = ScreenRowLayout.CardSlots(count, aspect, Card, true);
            float height = ScreenRowLayout.CardHeightFor(count, Card), width = height * Card;

            Assert.LessOrEqual(height, ScreenRowLayout.CardHeight + 1e-5f);
            for (int i = 0; i < count; i++)
            {
                Assert.LessOrEqual(slots[i].X + width * CardShare / 2f, aspect, $"card {i} grows past the right edge under the pointer");
                Assert.LessOrEqual(slots[i].Y + height / 2f, 1f - ScreenRowLayout.ColumnsTop + 1e-5f, $"card {i}: no room for \"Moi\"");
                Assert.GreaterOrEqual(slots[i].Y - height / 2f - ScreenRowLayout.VoteLine, -1f - 1e-5f, $"card {i}: its vote line leaves the screen");
                for (int k = 0; k < i; k++)
                {
                    bool beside = System.Math.Abs(slots[i].X - slots[k].X) >= width * (1f + ScreenRowLayout.RaisedOut);
                    bool under = slots[k].Y - slots[i].Y >= height + ScreenRowLayout.VoteLine - 1e-5f;
                    Assert.IsTrue(beside || under, $"cards {k} and {i} meet, or hide a vote line, or a raised one would");
                }
            }
        }

        [Test]
        public void FullTable_KeepsAboutTheSizeItHadInTheRow([Values(12, 13, 14)] int count)
        {
            Assert.GreaterOrEqual(ScreenRowLayout.CardHeightFor(count, Card), 138f / 450f);
        }

        [Test]
        public void Roles_NeverMeetTheChatNorTheCards([Values(4, 8, 9, 12, 14, 18)] int count, [Values(Wide, Deck, Old, 21f / 9f)] float aspect)
        {
            ScreenRowLayout.RolesPlace(Roles, count, aspect, Card, out float centre, out float scale);

            Assert.GreaterOrEqual(centre - Roles * scale / 2f, -aspect + ScreenRowLayout.ChatWidth - 1e-5f, "over the written chat");
            Assert.LessOrEqual(centre + Roles * scale / 2f, ScreenRowLayout.CardsLeft(count, aspect, Card), "over the cards");
        }

        [Test]
        public void Roles_AtSixteenNine_KeepTheirSize_AndTheMiddleAtEight([Values(8, 12, 14)] int count)
        {
            ScreenRowLayout.RolesPlace(Roles, count, Wide, Card, out float centre, out float scale);

            Assert.AreEqual(1f, scale, 0.02f);
            Assert.AreEqual(0f, centre, count == 8 ? 1e-5f : 20f / 450f);
        }

        [Test]
        public void Closed_TheCardsWaitPastTheRightEdge_TheRolesUnderTheScreen([Values(3, 8, 14)] int count)
        {
            float width = ScreenRowLayout.CardHeightFor(count, Card) * Card;
            ScreenRowSlot[] open = ScreenRowLayout.CardSlots(count, Wide, Card, true);
            ScreenRowSlot[] closed = ScreenRowLayout.CardSlots(count, Wide, Card, false);

            for (int i = 0; i < count; i++)
            {
                Assert.Greater(closed[i].X - width / 2f, Wide, $"card {i} still shows");
                Assert.AreEqual(open[i].Y, closed[i].Y, 1e-5f, $"card {i} goes straight out");
            }
            Assert.Less(ScreenRowLayout.RolesCentreY(false) + ScreenRowLayout.RolesHeight / 2f, -1f);
            Assert.Greater(ScreenRowLayout.RolesCentreY(true) - ScreenRowLayout.RolesHeight / 2f, -1f);
        }

        [Test]
        public void UnderThePointer_TheLastLineGoesUp_TheOthersStay([Range(1, 18)] int count)
        {
            float height = ScreenRowLayout.CardHeightFor(count, Card);
            ScreenRowSlot[] slots = ScreenRowLayout.CardSlots(count, Wide, Card, true);
            for (int i = 0; i < count; i++)
            {
                float rise = ScreenRowLayout.HoverRise(slots[i].Y, height, CardShare);
                Assert.GreaterOrEqual(slots[i].Y + rise - (height / 2f + 23f / 450f) * CardShare, -1f - 1e-5f, $"card {i}: its vote line is cut");
                Assert.IsTrue(rise == 0f || i >= ScreenRowLayout.LastLineFrom(count), $"card {i} moves for nothing");
            }
        }

        [Test]
        public void NoCards_NoSlots()
        {
            Assert.IsEmpty(ScreenRowLayout.CardSlots(0, Wide, Card, true));
        }
    }
}
