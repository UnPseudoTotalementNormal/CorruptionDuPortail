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

        // ---- The lead follows the cuts (2026-12-15, « ça coupe »: a frame of 90 ms on the listener's PC, the 80 ms of
        // lead ran dry in the middle of a word and a hole of 96 ms was heard; scenario voice-sound hears it) ----

        private const int Second = 1000; // bytes of one second in these tests
        private const int MaxPrebuffer = 400;

        private static VoiceRingCursor Adaptive() => new(Ring, 120, 800, 1, MaxPrebuffer, Second);

        // The voice plays everything written and a little more: it ran dry.
        private static void RunDry(VoiceRingCursor _ring)
        {
            int _position = (int)((_ring.Written + 10) % Ring);
            _ring.Advance(_position, out _, out _);
            Assert.IsTrue(_ring.Starved);
        }

        [Test]
        public void AVoiceCutInTheMiddleOfASentence_StartsAgainWithALeadThatWouldHaveHeld()
        {
            VoiceRingCursor _ring = Adaptive();
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            RunDry(_ring);

            // the next packet of the sentence came 250 ms after the previous one, with 60 ms of voice
            Assert.IsTrue(_ring.TryPrepareWrite(60, out _, 250));

            Assert.AreEqual(1, _ring.Cuts);
            Assert.AreEqual(250 - 60 + 40, _ring.PrebufferBytes);
            Assert.AreEqual(_ring.Played + _ring.PrebufferBytes, _ring.Written);
        }

        [Test]
        public void ASpeakerWhoStopped_IsNotACut_AndTheLeadStays()
        {
            VoiceRingCursor _ring = Adaptive();
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            RunDry(_ring);

            Assert.IsTrue(_ring.TryPrepareWrite(60, out _, 2 * Second));

            Assert.AreEqual(0, _ring.Cuts);
            Assert.AreEqual(120, _ring.PrebufferBytes);
        }

        [Test]
        public void AVoiceThatKeepsCutting_NeverGetsALeadOverItsMaximum()
        {
            VoiceRingCursor _ring = Adaptive();
            for (int i = 0; i < 30; i++)
            {
                Assert.IsTrue(_ring.TryPrepareWrite(60, out _, i == 0 ? -1 : 290));
                _ring.Commit(60);
                RunDry(_ring);
            }

            Assert.AreEqual(MaxPrebuffer, _ring.PrebufferBytes);
        }

        [Test]
        public void ASmallCut_StillMakesTheLeadOneStepLonger()
        {
            VoiceRingCursor _ring = Adaptive();
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            RunDry(_ring);

            _ring.TryPrepareWrite(60, out _, 70); // would have held on paper, and yet it ran dry

            Assert.AreEqual(120 + 20, _ring.PrebufferBytes);
        }

        [Test]
        public void AfterALongWhileWithoutACut_TheLeadComesBackDown_OneStepPerPause()
        {
            VoiceRingCursor _ring = Adaptive();
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            RunDry(_ring);
            _ring.TryPrepareWrite(60, out _, 250); // cut: lead 230
            _ring.Commit(60);
            int _raised = _ring.PrebufferBytes;

            // 25 s of voice played without a cut, in sentences of half a second
            for (int i = 0; i < 50; i++)
            {
                RunDry(_ring);
                Assert.IsTrue(_ring.TryPrepareWrite(500, out _, 2 * Second));
                _ring.Commit(500);
            }

            Assert.Less(_ring.PrebufferBytes, _raised);
            Assert.GreaterOrEqual(_ring.PrebufferBytes, 120);
            Assert.AreEqual(1, _ring.Cuts);
        }

        [Test]
        public void TheLeadThatFollowsTheCuts_StaysOnWholeSamples()
        {
            VoiceRingCursor _ring = VoiceSystem.VoicePlayback.NewCursor(48000);
            _ring.TryPrepareWrite(5760, out _, -1);
            _ring.Commit(5760);
            _ring.Advance((int)((_ring.Written + 3334) % 96000), out _, out _);

            Assert.IsTrue(_ring.TryPrepareWrite(5760, out int _offset, 20001)); // an odd wait, 208 ms
            Assert.AreEqual(1, _ring.Cuts);
            Assert.AreEqual(0, _ring.PrebufferBytes % 2);
            Assert.AreEqual(0, _offset % 2);
        }

        [Test]
        public void WithoutAMaximum_TheLeadNeverChanges()
        {
            _cursor.TryPrepareWrite(60, out _, -1);
            _cursor.Commit(60);
            _cursor.Advance(300, out _, out _);

            _cursor.TryPrepareWrite(60, out _, 250);

            Assert.AreEqual(Prebuffer, _cursor.PrebufferBytes);
            Assert.AreEqual(0, _cursor.Cuts);
        }

        // ---- The delay comes back (lab 2026-12-17: after each frozen frame the voice stayed 0.2 to 0.5 s later for
        // as long as the speaker went on, and two sentences 0.2 s apart counted as a cut) ----

        [Test]
        public void TheFirstPacketOfSomethingSaid_IsNeverACut()
        {
            VoiceRingCursor _ring = Adaptive();
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            RunDry(_ring);

            // 200 ms after the previous packet, but the speaker says it opens a new sentence
            Assert.IsTrue(_ring.TryPrepareWrite(60, out _, 200, startOfSpeech: true));

            Assert.AreEqual(0, _ring.Cuts);
            Assert.AreEqual(120, _ring.PrebufferBytes);
        }

        // The reader of these tests: plays `ms` of real time at the speed the cursor asks for.
        private static void Play(VoiceRingCursor _ring, ref double _position, double _ms)
        {
            _position += _ms * _ring.Speed;
            _ring.Advance((int)_position % Ring, out _, out _);
        }

        [Test]
        public void AVoicePlayingLaterThanItsLead_IsPlayedFaster_UntilItIsBack()
        {
            VoiceRingCursor _ring = Adaptive();
            double _position = 0;
            // a frozen frame's worth of voice comes at once: 400 ms
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(_ring.TryPrepareWrite(100, out _, i == 0 ? -1 : 0));
                _ring.Commit(100);
            }
            double _fastest = 1.0;
            long _leadAfterBurst = _ring.Written - _ring.Played;
            for (int i = 0; i < 600; i++) // 36 s of voice, a packet of 60 ms every 60 ms
            {
                Play(_ring, ref _position, 60);
                Assert.IsFalse(_ring.Starved);
                Assert.IsTrue(_ring.TryPrepareWrite(60, out _, 60));
                _ring.Commit(60);
                _fastest = System.Math.Max(_fastest, _ring.Speed);
            }

            Assert.AreEqual(1.0 + 2 * VoiceRingCursor.CatchUp, _fastest, 0.001, "far behind: twice the catch-up");
            Assert.AreEqual(1.0, _ring.Speed, "back at its own rate once caught up");
            Assert.Less(_ring.Written - _ring.Played, _leadAfterBurst - 250, "the delay of the burst is gone");
            Assert.AreEqual(0, _ring.Cuts);
        }

        [Test]
        public void AVoiceRunningShort_IsPlayedSlower_AndNeverRunsDry()
        {
            VoiceRingCursor _ring = Adaptive();
            double _position = 0;
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            double _slowest = 1.0;
            for (int i = 0; i < 3000; i++) // the listener's sound card plays 2 % faster than the speaker's records
            {
                Play(_ring, ref _position, 60 * 1.02);
                Assert.IsFalse(_ring.Starved, $"ran dry at packet {i}");
                Assert.IsTrue(_ring.TryPrepareWrite(60, out _, 60));
                _ring.Commit(60);
                _slowest = System.Math.Min(_slowest, _ring.Speed);
            }

            Assert.AreEqual(1.0 - VoiceRingCursor.CatchUp, _slowest, 0.001);
            Assert.AreEqual(0, _ring.Cuts);
        }

        [Test]
        public void AVoiceOnItsLead_KeepsItsOwnRate()
        {
            VoiceRingCursor _ring = Adaptive();
            double _position = 0;
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            for (int i = 0; i < 1000; i++) // packets of 60 and 80 ms, frames that come 10 ms early or late
            {
                int _count = i % 3 == 0 ? 80 : 60;
                Play(_ring, ref _position, _count + (i % 2 == 0 ? 10 : -10));
                Assert.IsTrue(_ring.TryPrepareWrite(_count, out _, _count));
                _ring.Commit(_count);
                Assert.AreEqual(1.0, _ring.Speed, $"packet {i}");
            }
        }

        [Test]
        public void TheLeadComesBackDown_AlsoWhileTheSpeakerGoesOn()
        {
            VoiceRingCursor _ring = Adaptive();
            double _position = 0;
            _ring.TryPrepareWrite(60, out _, -1);
            _ring.Commit(60);
            RunDry(_ring);
            _position = _ring.Played;
            _ring.TryPrepareWrite(60, out _, 250); // cut: lead 230
            _ring.Commit(60);
            Assert.AreEqual(230, _ring.PrebufferBytes);

            for (int i = 0; i < 1500; i++) // 90 s of an open microphone: the voice never stops
            {
                Play(_ring, ref _position, 60);
                Assert.IsFalse(_ring.Starved);
                Assert.IsTrue(_ring.TryPrepareWrite(60, out _, 60));
                _ring.Commit(60);
            }

            Assert.AreEqual(120, _ring.PrebufferBytes);
            // (within the 50 ms from which it speeds up)
            Assert.Less(_ring.Written - _ring.Played, 120 + 60 + 50, "and the reader caught up with the shorter lead");
            Assert.AreEqual(1, _ring.Cuts);
        }
    }
}
