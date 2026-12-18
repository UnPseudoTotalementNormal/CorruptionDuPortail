using Characters;
using CorruptionDuPortail.Domain;
using NUnit.Framework;
using Lotus = CorruptionDuPortail.Domain.CardPseudoMarks.Lotus;

namespace Tests.Editor
{
    public class CardPseudoMarksTests
    {
        [Test]
        public void KnownFaction_IsTheRevealedRoles()
        {
            Assert.AreEqual(FactionType.anomaly, CardPseudoMarks.KnownFaction(true, FactionType.anomaly, false));
            Assert.AreEqual(FactionType.marginal, CardPseudoMarks.KnownFaction(true, FactionType.marginal, true));
        }

        [Test]
        public void KnownFaction_HiddenCard_IsInnocentOnlyWhenPubliclyKnown()
        {
            Assert.AreEqual(FactionType.chosen, CardPseudoMarks.KnownFaction(false, FactionType.anomaly, true));
            Assert.AreEqual(FactionType.unknown, CardPseudoMarks.KnownFaction(false, FactionType.chosen, false));
        }

        [Test]
        public void Lotus_NothingWhenTheCorruptionIsNotKnown()
        {
            Assert.AreEqual(Lotus.None, CardPseudoMarks.LotusFor(false, true, FactionType.chosen, FactionType.unknown));
        }

        [Test]
        public void Lotus_InnocentOrLoner_FollowsTheCorruption()
        {
            Assert.AreEqual(Lotus.Corrupted, CardPseudoMarks.LotusFor(true, true, FactionType.chosen, FactionType.unknown));
            Assert.AreEqual(Lotus.Healthy, CardPseudoMarks.LotusFor(true, false, FactionType.chosen, FactionType.chosen));
            Assert.AreEqual(Lotus.Corrupted, CardPseudoMarks.LotusFor(true, true, FactionType.marginal, FactionType.marginal));
        }

        [Test]
        public void Lotus_KnownAnomaly_HasNone()
        {
            Assert.AreEqual(Lotus.None, CardPseudoMarks.LotusFor(true, true, FactionType.anomaly, FactionType.anomaly));
        }

        [Test]
        public void Lotus_UnknownAnomaly_AppearsHealthy()
        {
            // Always corrupted, but a missing or rotten lotus would tell its camp.
            Assert.AreEqual(Lotus.Healthy, CardPseudoMarks.LotusFor(true, true, FactionType.anomaly, FactionType.unknown));
        }

        [Test]
        public void LotusInLogo_ForAKnownInnocentOrLonerWithAKnownCorruption()
        {
            Assert.IsTrue(CardPseudoMarks.LotusInLogo(FactionType.chosen, Lotus.Healthy));
            Assert.IsTrue(CardPseudoMarks.LotusInLogo(FactionType.chosen, Lotus.Corrupted));
            Assert.IsFalse(CardPseudoMarks.LotusInLogo(FactionType.chosen, Lotus.None));
            Assert.IsTrue(CardPseudoMarks.LotusInLogo(FactionType.marginal, Lotus.Corrupted));
            Assert.IsTrue(CardPseudoMarks.LotusInLogo(FactionType.marginal, Lotus.Healthy));
            Assert.IsFalse(CardPseudoMarks.LotusInLogo(FactionType.marginal, Lotus.None));
            Assert.IsFalse(CardPseudoMarks.LotusInLogo(FactionType.anomaly, Lotus.Healthy));
            Assert.IsFalse(CardPseudoMarks.LotusInLogo(FactionType.unknown, Lotus.Healthy));
        }

        [Test]
        public void UnknownCampMedallion_OnlyWhenTheCorruptionIsKnownButNotTheCamp()
        {
            Assert.IsTrue(CardPseudoMarks.UnknownCampMedallion(FactionType.unknown, Lotus.Healthy));
            Assert.IsTrue(CardPseudoMarks.UnknownCampMedallion(FactionType.unknown, Lotus.Corrupted));
            Assert.IsFalse(CardPseudoMarks.UnknownCampMedallion(FactionType.unknown, Lotus.None));
            Assert.IsFalse(CardPseudoMarks.UnknownCampMedallion(FactionType.chosen, Lotus.Healthy));
            Assert.IsFalse(CardPseudoMarks.UnknownCampMedallion(FactionType.marginal, Lotus.Corrupted));
            Assert.IsFalse(CardPseudoMarks.UnknownCampMedallion(FactionType.anomaly, Lotus.None));
        }
    }
}
