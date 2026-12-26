using System.Reflection;
using Avatars;
using NUnit.Framework;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// Whose Escape it is once the pause menu is open (Poyo, 2026-12-22: the night recap arriving under the open menu kept
    /// Escape from closing it). Everything of the game sits under the menu and leaves it its key; only an overlay declared
    /// above the pause (the playtest report window) takes it first. The whole path in a game: autoplay `pause-over-recap`.
    /// </summary>
    public class PauseMenuEscapeTests
    {
        private GameObject _go;
        private AvatarCameraArbiter _arbiter;

        [SetUp]
        public void SetUp()
        {
            // Inactive: no Awake, only the overlay bookkeeping is under test.
            _go = new GameObject("Arbiter");
            _go.SetActive(false);
            _arbiter = _go.AddComponent<AvatarCameraArbiter>();
            typeof(AvatarCameraArbiter).GetField("_embodiedCamera", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(_arbiter, _go.AddComponent<AvatarEmbodiedCamera>());
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        // Poyo, 2026-12-24: the arrows turned the book's pages and slid the tablet (or the night view) behind it.
        [Test]
        public void Arrows_AreTheGamesOnly_WithNoMenuNorBookOverIt()
        {
            Assert.That(InputManager.ArrowRefusal(false, false), Is.Null);
            Assert.That(InputManager.ArrowRefusal(false, true), Is.EqualTo("book-open"));
            Assert.That(InputManager.ArrowRefusal(true, false), Is.EqualTo("paused"));
            Assert.That(InputManager.ArrowRefusal(false, false, true), Is.EqualTo("typing"), "the chat is written with the night view behind it");
        }

        [Test]
        public void RecapUnderTheOpenMenu_HoldsTheCursorButNotEscape()
        {
            object _menu = new(), _recap = new();
            _arbiter.SetOverlayOpen(_menu, true);
            _arbiter.SetOverlayOpen(_recap, true);

            Assert.That(_arbiter.IsOverlayOpenBesides(_menu), Is.True, "the recap still frees the cursor once the menu closes");
            Assert.That(_arbiter.IsOverlayOpenAbovePause, Is.False);
        }

        [Test]
        public void ReportWindowOverTheMenu_TakesEscapeUntilItCloses()
        {
            object _menu = new(), _recap = new(), _report = new();
            _arbiter.SetOverlayOpen(_menu, true);
            _arbiter.SetOverlayOpen(_recap, true);
            _arbiter.SetOverlayOpen(_report, true, _abovePause: true);
            Assert.That(_arbiter.IsOverlayOpenAbovePause, Is.True);

            _arbiter.SetOverlayOpen(_recap, false);
            Assert.That(_arbiter.IsOverlayOpenAbovePause, Is.True, "the recap ending does not release the window's Escape");

            _arbiter.SetOverlayOpen(_report, false);
            Assert.That(_arbiter.IsOverlayOpenAbovePause, Is.False);
            Assert.That(_arbiter.IsOverlayOpenBesides(_menu), Is.False);
        }
    }
}
