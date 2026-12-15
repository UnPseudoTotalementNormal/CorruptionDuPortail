using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// T22 voice playback ring: the write head keeps a short lead on the mixer, restarts a prebuffer ahead after a
    /// silence, drops late bursts instead of growing the delay, and reports what the mixer passed so it is cleared.
    /// </summary>
    [Category("Voice")]
    public class VoiceRingCursorTests
    {
        private const int Ring = 1000;
        private const int Prebuffer = 80;
        private const int MaxLead = 400;

        private VoiceRingCursor _cursor;

        [SetUp]
        public void SetUp() => _cursor = new VoiceRingCursor(Ring, Prebuffer, MaxLead);

        // Playtests 2026-11-14 → 2026-12-15, « ça sature »: at every rate the prebuffer was an odd number of bytes, each
        // PCM16 voice was written one byte off and played as white noise (scenario voice-sound hears it).
        [TestCase(48000)]
        [TestCase(44100)]
        [TestCase(32000)]
        [TestCase(24000)]
        [TestCase(22050)]
        [TestCase(16000)]
        [TestCase(11025)]
        public void ThePlaybackRing_AlwaysWritesOnAWholeSample(int _rate)
        {
            VoiceRingCursor _ring = VoiceSystem.VoicePlayback.NewCursor(_rate);
            int _position = 0;
            for (int _packet = 0; _packet < 200; _packet++)
            {
                // the mixer moves on by whole samples, sometimes past everything written (the speaker paused)
                _position = (_position + 2 * (_packet % 7 == 0 ? 9001 : 1437)) % (_rate * 2);
                _ring.Advance(_position, out _, out _);
                if (_ring.TryPrepareWrite(5760, out int _offset))
                {
                    Assert.AreEqual(0, _offset % 2, $"packet {_packet} written at byte {_offset}");
                    _ring.Commit(5760);
                }
            }
        }

        [Test]
        public void AFrameSize_RoundsThePrebufferAndTheRestartToWholeFrames()
        {
            var _ring = new VoiceRingCursor(1000, 81, 401, 2);
            _ring.Advance(7, out _, out _); // a reader reported in the middle of a sample
            Assert.IsTrue(_ring.TryPrepareWrite(100, out int _offset));
            Assert.AreEqual(6 + 80, _offset);
        }

        [Test]
        public void FirstPacket_IsWrittenOnePrebufferAheadOfTheReader()
        {
            Assert.IsTrue(_cursor.Starved);
            Assert.IsTrue(_cursor.TryPrepareWrite(100, out int _offset));
            Assert.AreEqual(Prebuffer, _offset);
            _cursor.Commit(100);
            Assert.IsFalse(_cursor.Starved);
        }

        [Test]
        public void FollowingPackets_AreWrittenRightAfterThePreviousOne()
        {
            _cursor.TryPrepareWrite(100, out _);
            _cursor.Commit(100);

            Assert.IsTrue(_cursor.TryPrepareWrite(100, out int _offset));
            Assert.AreEqual(Prebuffer + 100, _offset);
        }

        [Test]
        public void Advance_ReportsThePlayedRegion_AcrossTheRingEnd()
        {
            _cursor.Advance(900, out int _offset, out int _length);
            Assert.AreEqual(0, _offset);
            Assert.AreEqual(900, _length);

            _cursor.Advance(50, out _offset, out _length);
            Assert.AreEqual(900, _offset);
            Assert.AreEqual(150, _length, "900 -> 1000 then 0 -> 50");
            Assert.AreEqual(1050, _cursor.Played);
        }

        [Test]
        public void WriteOffsets_WrapAroundTheRing()
        {
            _cursor.Advance(950, out _, out _);

            Assert.IsTrue(_cursor.TryPrepareWrite(100, out int _offset));
            Assert.AreEqual((950 + Prebuffer) % Ring, _offset);
        }

        [Test]
        public void AfterTheReaderCaughtUp_TheNextPacketRestartsOnePrebufferAhead()
        {
            _cursor.TryPrepareWrite(100, out _);
            _cursor.Commit(100);
            _cursor.Advance(300, out _, out _); // played past the 180 written bytes

            Assert.IsTrue(_cursor.Starved);
            Assert.IsTrue(_cursor.TryPrepareWrite(100, out int _offset));
            Assert.AreEqual(300 + Prebuffer, _offset);
        }

        [Test]
        public void ALateBurst_OverTheMaximumLead_IsDropped()
        {
            _cursor.TryPrepareWrite(300, out _);
            _cursor.Commit(300); // lead 380

            Assert.IsFalse(_cursor.TryPrepareWrite(100, out _), "lead would reach 480 > 400");
            Assert.IsTrue(_cursor.TryPrepareWrite(20, out _), "lead 400 is still fine");
        }
    }
}
