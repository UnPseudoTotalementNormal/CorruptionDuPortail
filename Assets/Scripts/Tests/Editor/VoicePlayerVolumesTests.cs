using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// The volume of each player's voice (mockups reglages-vocal v1 R2): muted to twice as loud, kept by account from
    /// one game to the next.
    /// </summary>
    [Category("Voice")]
    public class VoicePlayerVolumesTests
    {
        [Test]
        public void UnknownPlayer_IsAtNormalVolume()
        {
            var _volumes = new VoicePlayerVolumes();
            Assert.AreEqual(1f, _volumes.Get("steam:42"));
            Assert.AreEqual(1f, _volumes.Get(""));
            Assert.AreEqual(1f, _volumes.Get(null));
        }

        [Test]
        public void Set_ClampsFromMutedToDouble()
        {
            var _volumes = new VoicePlayerVolumes();
            _volumes.Set("a", 5f);
            _volumes.Set("b", -1f);
            Assert.AreEqual(2f, _volumes.Get("a"));
            Assert.AreEqual(0f, _volumes.Get("b"));
        }

        [Test]
        public void Set_SaysWhetherItChanged()
        {
            var _volumes = new VoicePlayerVolumes();
            Assert.IsTrue(_volumes.Set("a", 0.5f));
            Assert.IsFalse(_volumes.Set("a", 0.5f));
            Assert.IsFalse(_volumes.Set("", 0.5f), "an unknown player keeps nothing");
            Assert.IsFalse(_volumes.Set("b", 1f), "normal is what he already had");
        }

        [Test]
        public void BackToNormal_ForgetsThePlayer()
        {
            var _volumes = new VoicePlayerVolumes();
            _volumes.Set("a", 0.5f);
            Assert.IsTrue(_volumes.Set("a", 1f));
            Assert.AreEqual(0, _volumes.Count);
            Assert.AreEqual("", _volumes.Serialize());
        }

        [Test]
        public void Snap_CatchesOnNormal_AndKeepsTheRest()
        {
            Assert.AreEqual(1f, VoicePlayerVolumes.Snap(0.95f));
            Assert.AreEqual(1f, VoicePlayerVolumes.Snap(1.07f));
            Assert.AreEqual(0.8f, VoicePlayerVolumes.Snap(0.8f), 0.0001f);
            Assert.AreEqual(2f, VoicePlayerVolumes.Snap(3f));
            Assert.AreEqual(0f, VoicePlayerVolumes.Snap(-0.2f));
            Assert.AreEqual(1f, VoicePlayerVolumes.Snap(float.NaN));
        }

        [Test]
        public void SavedText_ComesBackTheSame()
        {
            var _volumes = new VoicePlayerVolumes();
            _volumes.Set("steam:76561198000000001", 0.4f);
            _volumes.Set("name:hat kid", 1.75f);
            _volumes.Set("name:muted", 0f);

            VoicePlayerVolumes _read = VoicePlayerVolumes.Parse(_volumes.Serialize());

            Assert.AreEqual(3, _read.Count);
            Assert.AreEqual(0.4f, _read.Get("steam:76561198000000001"), 0.001f);
            Assert.AreEqual(1.75f, _read.Get("name:hat kid"), 0.001f);
            Assert.AreEqual(0f, _read.Get("name:muted"), 0.001f);
        }

        [Test]
        public void Parse_SkipsBrokenLines()
        {
            VoicePlayerVolumes _read = VoicePlayerVolumes.Parse("garbage\nname:a\t0.5\nname:b\tnot-a-number\n\t0.3\n");
            Assert.AreEqual(1, _read.Count);
            Assert.AreEqual(0.5f, _read.Get("name:a"), 0.001f);
        }

        [Test]
        public void FullList_DropsTheOldestFirst()
        {
            var _volumes = new VoicePlayerVolumes();
            for (int i = 0; i < VoicePlayerVolumes.Capacity + 5; i++)
            {
                _volumes.Set("name:p" + i, 0.5f);
            }
            Assert.AreEqual(VoicePlayerVolumes.Capacity, _volumes.Count);
            Assert.AreEqual(1f, _volumes.Get("name:p0"), "the oldest went");
            Assert.AreEqual(0.5f, _volumes.Get("name:p" + (VoicePlayerVolumes.Capacity + 4)));
        }

        [Test]
        public void ATouchedPlayer_IsNoLongerTheOldest()
        {
            var _volumes = new VoicePlayerVolumes();
            _volumes.Set("name:first", 0.5f);
            for (int i = 0; i < VoicePlayerVolumes.Capacity - 1; i++)
            {
                _volumes.Set("name:p" + i, 0.5f);
            }
            _volumes.Set("name:first", 0.6f);
            _volumes.Set("name:new", 0.5f);
            Assert.AreEqual(0.6f, _volumes.Get("name:first"), 0.001f);
            Assert.AreEqual(1f, _volumes.Get("name:p0"));
        }

        [Test]
        public void Key_IsTheSteamAccount_ElseThePseudo()
        {
            Assert.AreEqual("steam:76561198000000001", VoicePlayerVolumes.KeyOf(76561198000000001UL, "Hat Kid"));
            Assert.AreEqual("name:hat kid", VoicePlayerVolumes.KeyOf(0, "  Hat Kid "));
            Assert.AreEqual("name:a b", VoicePlayerVolumes.KeyOf(0, "A\tB"));
            Assert.AreEqual("", VoicePlayerVolumes.KeyOf(0, ""));
            Assert.AreEqual("", VoicePlayerVolumes.KeyOf(0, null));
        }
    }
}
