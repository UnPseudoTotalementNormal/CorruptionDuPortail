using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>The tablet's notes (maquettes bloc-notes v1): kept the whole game, back after a reconnection, wiped by the next game.</summary>
    [Category("Notes")]
    public class PlayerNotesTests
    {
        [Test]
        public void Lobby_NoGame_NothingTouched()
        {
            Assert.AreEqual(PlayerNotes.Decision.NoGame, PlayerNotes.For("20261211-1000-ab12", ""));
            Assert.AreEqual(PlayerNotes.Decision.NoGame, PlayerNotes.For("20261211-1000-ab12", null));
        }

        [Test]
        public void SameGame_Reconnection_NotesComeBack()
        {
            Assert.AreEqual(PlayerNotes.Decision.Keep, PlayerNotes.For("20261211-1000-ab12", "20261211-1000-ab12"));
        }

        [Test]
        public void NextGame_NotesWiped()
        {
            Assert.AreEqual(PlayerNotes.Decision.Wipe, PlayerNotes.For("20261211-1000-ab12", "20261211-1030-cd34"));
            Assert.AreEqual(PlayerNotes.Decision.Wipe, PlayerNotes.For("", "20261211-1030-cd34"));
            Assert.AreEqual(PlayerNotes.Decision.Wipe, PlayerNotes.For(null, "20261211-1030-cd34"));
        }

        [Test]
        public void Clean_DropsTabs_CapsLength()
        {
            Assert.AreEqual("ab", PlayerNotes.Clean("a\tb"));
            Assert.AreEqual(string.Empty, PlayerNotes.Clean(null));
            Assert.AreEqual(PlayerNotes.MaxLength, PlayerNotes.Clean(new string('x', PlayerNotes.MaxLength + 50)).Length);
            Assert.AreEqual("ligne 1\nligne 2", PlayerNotes.Clean("ligne 1\nligne 2"));
        }

        [Test]
        public void KeyHints_NotesKeyWithTheTabletKeys()
        {
            var _hints = new System.Collections.Generic.List<KeyHintAction>();
            CorruptionDuPortail.Domain.KeyHints.For(
                new KeyHintContext(true, false, false, false, true, false, true, false, roleSheetAvailable: true,
                    notesAvailable: true), _hints);
            CollectionAssert.AreEqual(
                new[] { KeyHintAction.OpenTablet, KeyHintAction.Notes, KeyHintAction.RoleSheet, KeyHintAction.Speak,
                    KeyHintAction.Menu }, _hints);
            Assert.AreEqual(KeyHintGroup.Other, CorruptionDuPortail.Domain.KeyHints.GroupOf(KeyHintAction.Notes));
            Assert.AreEqual("N", CorruptionDuPortail.Domain.KeyHints.Label("N", "n"));
        }
    }
}
