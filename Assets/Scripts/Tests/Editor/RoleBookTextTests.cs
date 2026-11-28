using System.Collections.Generic;
using System.Linq;
using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// The role book's flowing text (<see cref="RoleBookText"/>) and vocabulary (<see cref="RoleBookGlossary"/>):
    /// vocabulary words found whole-word in both languages, the game's rich text read, French spacing kept on one line.
    /// </summary>
    [Category("RoleBook")]
    public class RoleBookTextTests
    {
        private static IReadOnlyList<GlossaryEntry> Glossary => RoleBookGlossary.Entries;

        private static List<(string text, string id)> Keywords(List<BookWord> words) =>
            words.SelectMany(w => w.Segments).Where(s => s.EntryId != null).Select(s => (s.Text, s.EntryId)).ToList();

        [Test]
        public void FindsTheWords_InFlectedForms_AndNotInsideOtherWords()
        {
            List<BookWord> words = RoleBookText.Split("Il voit quels joueurs sont corrompus. Incorruptible, il enchaîne.", Glossary, false);

            Assert.That(Keywords(words), Is.EqualTo(new[] { ("corrompus", "corrompu"), ("enchaîne", "enchaine") }));
        }

        [Test]
        public void TwoWordKeyword_WinsOverItsParts_AndEndsOnItsLastWord()
        {
            List<BookWord> words = RoleBookText.Split("Les Anomalies connaissent des rôles factices.", Glossary, false);

            List<BookSegment> runs = words.SelectMany(w => w.Segments).Where(s => s.EntryId == "factice").ToList();
            Assert.That(runs.Select(r => r.Text), Is.EqualTo(new[] { "rôles", "factices" }));
            Assert.IsFalse(runs[0].EndsKeyword);
            Assert.IsTrue(runs[1].EndsKeyword);
            Assert.AreEqual(".", words.Last().Segments.Last().Text, "the full stop stays with its word, outside the keyword");
        }

        [Test]
        public void EnChaine_IsNotEnchaine()
        {
            List<BookWord> words = RoleBookText.Split("En chaîne : il peut être enchaîné.", Glossary, false);

            Assert.That(Keywords(words).Select(k => k.id), Is.EqualTo(new[] { "en-chaine", "en-chaine", "enchaine" }));
        }

        [Test]
        public void English_UsesTheEnglishForms()
        {
            List<BookWord> words = RoleBookText.Split("Beacons detect corrupted Chosen.", Glossary, true);

            Assert.That(Keywords(words).Select(k => k.id), Is.EqualTo(new[] { "balise", "corrompu" }));
        }

        [Test]
        public void RichText_IsRead_AndUnknownTagsDropped()
        {
            List<BookWord> words = RoleBookText.Split("Chaque soir, il pose une <i>balise</i> sur <color=#fff>un</color> joueur.", Glossary, false);

            BookSegment balise = words.SelectMany(w => w.Segments).Single(s => s.EntryId == "balise");
            Assert.IsTrue(balise.Italic);
            Assert.That(words.Select(w => w.Plain), Is.EqualTo(new[] { "Chaque", "soir,", "il", "pose", "une", "balise", "sur", "un", "joueur." }));
        }

        [Test]
        public void LineBreaks_OneIsALine_TwoAreAParagraph()
        {
            List<BookWord> words = RoleBookText.Split("Un\nDeux\n\nTrois", null, false);

            Assert.That(words.Select(w => w.BreakBefore), Is.EqualTo(new[] { BookBreak.None, BookBreak.Line, BookBreak.Paragraph }));
        }

        [Test]
        public void FrenchSpacing_ColonAndQuotes_StayOnTheirWord()
        {
            List<BookWord> words = RoleBookText.Split("Balise : elles n'apparaissent pas « corrompues ».", Glossary, false);

            Assert.That(words.Select(w => w.Plain), Is.EqualTo(new[] { "Balise :", "elles", "n'apparaissent", "pas", "« corrompues »." }));
        }

        [Test]
        public void TheEntryItself_IsNotLinkedInItsOwnDefinition()
        {
            GlossaryEntry corrupted = RoleBookGlossary.Find(RoleBookGlossary.Corrupted);
            List<BookWord> words = RoleBookText.Split(corrupted.Definition, Glossary, false, corrupted.Id);

            Assert.IsFalse(Keywords(words).Any(k => k.id == corrupted.Id));
            Assert.IsTrue(Keywords(words).Any(k => k.id == "balise"), "the other words of the book stay linked");
        }

        [Test]
        public void Glossary_IdsAreUnique_AndEveryEntryHasFormsInBothLanguages()
        {
            Assert.AreEqual(Glossary.Count, Glossary.Select(e => e.Id).Distinct().Count());
            foreach (GlossaryEntry entry in Glossary)
            {
                Assert.IsNotEmpty(entry.FrenchForms, entry.Id);
                Assert.IsNotEmpty(entry.EnglishForms, entry.Id);
                Assert.IsNotEmpty(entry.Definition, entry.Id);
            }
        }

        [Test]
        public void TooltipKeyword_MapsToTheBookWord()
        {
            Assert.AreEqual("corrompu", RoleBookGlossary.FromTooltipKeyword("corruption", "Corruption"));
            Assert.AreEqual("en-chaine", RoleBookGlossary.FromTooltipKeyword("powercomponent_1_2_0", "En chaîne"));
            Assert.IsNull(RoleBookGlossary.FromTooltipKeyword("powercomponent_1_2_0", "Usage unique"));
        }
    }
}
