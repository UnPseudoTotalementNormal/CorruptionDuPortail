using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>The anonymous letter on the small table: burnt once sent, back only for who still has messages.</summary>
    public class LetterOnTableTests
    {
        [Test]
        public void NotSent_TheLetterWaitsOnTheTable()
        {
            Assert.IsTrue(LetterOnTable.IsThere(1, false, false));
            Assert.IsTrue(LetterOnTable.IsThere(1, false, true), "by day too");
        }

        [Test]
        public void LastMessageSent_NeverComesBack()
        {
            Assert.IsFalse(LetterOnTable.IsThere(0, true, false), "tonight");
            Assert.IsFalse(LetterOnTable.IsThere(0, true, true), "the day after");
            Assert.IsFalse(LetterOnTable.IsThere(0, false, false), "the next night, when the server clears the flag");
        }

        [Test]
        public void TheRobot_FindsANewOneOnceTheNightTableIsOutOfSight()
        {
            Assert.IsFalse(LetterOnTable.IsThere(int.MaxValue - 1, true, false), "it has just burnt before his eyes");
            Assert.IsTrue(LetterOnTable.IsThere(int.MaxValue - 1, true, true));
            Assert.IsTrue(LetterOnTable.IsThere(int.MaxValue - 1, false, false));
        }
    }
}
