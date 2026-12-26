using CorruptionDuPortail.Domain;
using NUnit.Framework;
using Unity.Collections;

namespace Tests.Editor
{
    /// <summary>What an anonymous letter may hold: never blank, never longer than what travels, typing stops when it is full.</summary>
    [Category("Letter")]
    public class AnonymousLetterTests
    {
        [TestCase("", true)]
        [TestCase("  \n\n ", true)]
        [TestCase(null, true)]
        [TestCase(" c'est pas dexen \n", false)]
        public void ABlankSheet_IsNotSent(string text, bool blank)
        {
            Assert.That(AnonymousLetter.IsBlank(text), Is.EqualTo(blank));
        }

        [Test]
        public void ToSend_LeavesTheEmptyLinesOnTheSheet() =>
            Assert.That(AnonymousLetter.ToSend("\n Kiwi ment.\nMéfiez-vous. \n\n"), Is.EqualTo("Kiwi ment.\nMéfiez-vous."));

        [Test]
        public void TheLongestLetter_TravelsWhole()
        {
            // The string that carries it throws or cuts past its room: the limit is that room, not 512.
            Assert.That(AnonymousLetter.MaxBytes, Is.EqualTo(FixedString512Bytes.UTF8MaxLengthInBytes));
            string longest = AnonymousLetter.Cut(new string('é', 400), 400, null).text;
            Assert.That(new FixedString512Bytes(longest).ToString(), Is.EqualTo(longest));
            Assert.That(longest.Length, Is.EqualTo(254));
        }

        [Test]
        public void Typing_OnAFullSheet_ChangesNothing()
        {
            string full = new string('a', AnonymousLetter.MaxBytes);
            Assert.That(AnonymousLetter.Cut(full + "b", full.Length + 1, null), Is.EqualTo((full, full.Length)));
        }

        [Test]
        public void Pasting_KeepsWhatFollowsTheCursor()
        {
            string typed = "début " + new string('x', 600) + " fin";
            (string text, int cursor) = AnonymousLetter.Cut(typed, typed.Length - 4, null);
            Assert.That(text, Does.StartWith("début xxx"));
            Assert.That(text, Does.EndWith("x fin"));
            Assert.That(AnonymousLetter.BytesOf(text), Is.EqualTo(AnonymousLetter.MaxBytes));
            Assert.That(text.Substring(cursor), Is.EqualTo(" fin"));
        }

        [Test]
        public void AnEmoji_IsNeverCutInHalf()
        {
            string typed = new string('a', AnonymousLetter.MaxBytes - 2) + "😀"; // 4 bytes, 2 left
            (string text, int cursor) = AnonymousLetter.Cut(typed, typed.Length, null);
            Assert.That(text, Is.EqualTo(new string('a', AnonymousLetter.MaxBytes - 2)));
            Assert.That(cursor, Is.EqualTo(text.Length));
        }

        [Test]
        public void TheSheetItself_MayBeFullFirst()
        {
            (string text, _) = AnonymousLetter.Cut("a\n\n\n\n\n\nb", 7, candidate => candidate.Split('\n').Length <= 4);
            Assert.That(text, Is.EqualTo("a\n\n\nb"));
        }
    }
}
