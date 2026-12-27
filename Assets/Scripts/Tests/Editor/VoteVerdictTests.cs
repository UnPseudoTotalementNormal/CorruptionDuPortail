using System.Collections.Generic;
using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// What the recap tells the players (maquettes enchainement v5): the chained player's votes in big, or a parchment when
    /// nobody is. It must always agree with <see cref="VoteTally"/>, which decides who is chained.
    /// </summary>
    public class VoteVerdictTests
    {
        private const ulong Skip = 999;

        private static List<VoteCount> Votes(int first, int second, int third, int skip) => new List<VoteCount>
        {
            new VoteCount(0, first), new VoteCount(1, second), new VoteCount(2, third), new VoteCount(Skip, skip),
        };

        [TestCase(3, 1, 0, 0, VoteVerdict.Chained)]
        [TestCase(1, 0, 0, 0, VoteVerdict.Chained)]
        [TestCase(3, 3, 0, 0, VoteVerdict.Tie)]
        [TestCase(2, 0, 0, 2, VoteVerdict.Tie)]
        [TestCase(1, 1, 1, 0, VoteVerdict.Tie)]
        [TestCase(1, 0, 0, 4, VoteVerdict.Nobody)]
        [TestCase(0, 0, 0, 0, VoteVerdict.Nobody)]
        public void Read_NamesTheOutcome(int first, int second, int third, int skip, VoteVerdict expected)
        {
            List<VoteCount> votes = Votes(first, second, third, skip);
            Assert.That(VoteVerdictReader.Read(votes, Skip), Is.EqualTo(expected));
            Assert.That(new VoteTally().Resolve(votes, Skip) != Skip, Is.EqualTo(expected == VoteVerdict.Chained), "same rule as the tally");
        }

        [Test]
        public void Read_WithNoVoteAtAll_IsNobody()
        {
            Assert.That(VoteVerdictReader.Read(null, Skip), Is.EqualTo(VoteVerdict.Nobody));
            Assert.That(VoteVerdictReader.Read(new List<VoteCount>(), Skip), Is.EqualTo(VoteVerdict.Nobody));
        }
    }
}
