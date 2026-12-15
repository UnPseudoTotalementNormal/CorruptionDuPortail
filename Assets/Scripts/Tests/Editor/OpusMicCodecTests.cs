using System;
using System.IO;
using NUnit.Framework;
using VoiceSystem;

namespace Tests.Editor
{
    /// <summary>
    /// The microphone picked in the options (mockups micro v1 C4, v2 O1 + V1): a PC microphone's voice, compressed by
    /// Opus, comes back out at the playback's rate with its loudness; « Ma voix » scales what the listeners play.
    /// </summary>
    [Category("Voice")]
    public class OpusMicCodecTests
    {
        // Interleaved PCM16 sine of the given amplitude (0..1), the same on every channel.
        private static short[] Sine(int rate, int channels, double seconds, double amplitude, double hz = 300)
        {
            int _n = (int)(rate * seconds);
            var _raw = new short[_n * channels];
            for (int i = 0; i < _n; i++)
            {
                short v = (short)(amplitude * 32767 * Math.Sin(2 * Math.PI * hz * i / rate));
                for (int c = 0; c < channels; c++)
                {
                    _raw[i * channels + c] = v;
                }
            }
            return _raw;
        }

        private static double Rms(MemoryStream pcm, int skipSamples)
        {
            byte[] b = pcm.ToArray();
            double s = 0;
            int n = 0;
            for (int i = skipSamples * 2; i + 1 < b.Length; i += 2)
            {
                double v = (short)(b[i] | (b[i + 1] << 8)) / 32768.0;
                s += v * v;
                n++;
            }
            return n == 0 ? 0 : Math.Sqrt(s / n);
        }

        [TestCase(48000, 1, 48000)]
        [TestCase(44100, 2, 44100)]
        [TestCase(16000, 1, 48000)]
        [TestCase(48000, 2, 24000)]
        public void Voice_RoundTrips_AtThePlaybackRate_WithItsLoudness(int deviceRate, int channels, int playbackRate)
        {
            var codec = new OpusMicCodec(() => "", playbackRate);
            codec.StartEncoderForTests();
            codec.Feed(Sine(deviceRate, channels, 0.16, 0.3), channels, deviceRate);

            var packet = new MemoryStream();
            int bytes = codec.EncodePending(packet);
            Assert.That(bytes, Is.GreaterThan(0).And.LessThan(VoiceChatManager.MaxPacketBytes), "one datagram");

            var pcm = new MemoryStream();
            int decoded = codec.Decode(packet.ToArray(), bytes, pcm);
            int frames = packet.ToArray()[0];
            int expectedSamples = (int)Math.Round(frames * 0.02 * playbackRate);
            Assert.That(decoded / 2, Is.InRange(expectedSamples - 2, expectedSamples + 2), "20 ms frames at the playback rate");
            // a 0.3 sine has an RMS of 0.21; Opus' start-up eats the first few ms
            Assert.That(Rms(pcm, playbackRate / 50), Is.InRange(0.15, 0.27));
        }

        // Opus predicts each frame from the previous ones: two voices through one decoder garble each other (the decoder
        // was shared by every speaker and by the speaker's own measure until 2026-11-28).
        [Test]
        public void TwoVoicesInterleaved_DecodeAsIfEachWereAlone()
        {
            byte[][] Packets(double amplitude, double hz)
            {
                var encoder = new OpusMicCodec(() => "");
                encoder.StartEncoderForTests();
                var packets = new System.Collections.Generic.List<byte[]>();
                for (int p = 0; p < 6; p++)
                {
                    encoder.Feed(Sine(48000, 1, 0.06, amplitude, hz), 1, 48000);
                    var packet = new MemoryStream();
                    encoder.EncodePending(packet);
                    packets.Add(packet.ToArray());
                }
                return packets.ToArray();
            }

            byte[][] a = Packets(0.3, 300), b = Packets(0.05, 700);
            var alone = new MemoryStream();
            var aloneCodec = new OpusMicCodec(() => "");
            var mixed = new MemoryStream();
            var mixedCodec = new OpusMicCodec(() => "");
            var pcm = new MemoryStream();
            for (int p = 0; p < a.Length; p++)
            {
                aloneCodec.Decode(a[p], a[p].Length, pcm, 1);
                alone.Write(pcm.ToArray(), 0, (int)pcm.Length);
                mixedCodec.Decode(a[p], a[p].Length, pcm, 1);
                mixed.Write(pcm.ToArray(), 0, (int)pcm.Length);
                mixedCodec.Decode(b[p], b[p].Length, pcm, 2);
            }
            CollectionAssert.AreEqual(alone.ToArray(), mixed.ToArray());
        }

        /// <summary>Takes everything for noise.</summary>
        private sealed class Silencer : CorruptionDuPortail.Domain.IFrameDenoiser
        {
            public float Process(float[] output, float[] input)
            {
                Array.Clear(output, 0, output.Length);
                return 0f;
            }

            public void Dispose() { }
        }

        // Mockups bruit-vocal v1 A2: the speaker's setting cleans his voice before Opus, so every listener hears it so.
        [TestCase(CorruptionDuPortail.Domain.NoiseReduction.Off, false)]
        [TestCase(CorruptionDuPortail.Domain.NoiseReduction.Strong, true)]
        public void TheVoiceSent_IsCleanedAtTheSpeakersSetting(CorruptionDuPortail.Domain.NoiseReduction strength, bool removed)
        {
            var codec = new OpusMicCodec(() => "", 48000, () => strength);
            codec.StartEncoderForTests(new Silencer());
            var all = new MemoryStream();
            var pcm = new MemoryStream();
            for (int p = 0; p < 10; p++)
            {
                codec.Feed(Sine(48000, 1, 0.06, 0.3), 1, 48000);
                var packet = new MemoryStream();
                int bytes = codec.EncodePending(packet);
                if (bytes > 0 && codec.Decode(packet.ToArray(), bytes, pcm) > 0)
                {
                    all.Write(pcm.ToArray(), 0, (int)pcm.Length);
                }
            }
            double rms = Rms(all, 48000 / 5); // past the cleaner's delay and the leveler's attack
            if (removed)
            {
                Assert.That(rms, Is.LessThan(0.005), "the model took it all for noise: nothing is sent");
            }
            else
            {
                Assert.That(rms, Is.GreaterThan(0.03), "Gardé: the voice goes out");
            }
        }

        [Test]
        public void ACorruptPacket_DecodesToNothing_WithoutThrowing()
        {
            var codec = new OpusMicCodec(() => "");
            var pcm = new MemoryStream();
            Assert.That(codec.Decode(new byte[] { 3, 200, 1, 2 }, 4, pcm), Is.EqualTo(0));
            Assert.That(codec.Decode(new byte[0], 0, pcm), Is.EqualTo(0));
        }

        [Test]
        public void MaVoix_ScalesTheVoice_AndNeverWrapsAround()
        {
            var pcm = new byte[] { 0x10, 0x27, 0xF0, 0xD8, 0xFF, 0x7F }; // 10000, -10000, 32767
            VoiceGain.Apply(pcm, pcm.Length, VoiceGain.FromByte(VoiceGain.ToByte(1.4f)));
            short a = (short)(pcm[0] | (pcm[1] << 8)), b = (short)(pcm[2] | (pcm[3] << 8)), c = (short)(pcm[4] | (pcm[5] << 8));
            Assert.That(a, Is.InRange(13900, 14100));
            Assert.That(b, Is.InRange(-14100, -13900));
            Assert.That(c, Is.EqualTo(short.MaxValue), "clamped, not wrapped to a negative sample");
        }

        [Test]
        public void MaVoix_AtItsDefault_LeavesTheVoiceAsItIs()
        {
            Assert.That(VoiceGain.FromByte(VoiceGain.ToByte(VoiceOptions.OwnVolumeUnity / VoiceOptions.OwnVolumeUnity)),
                Is.EqualTo(1f).Within(0.01f));
            Assert.That(VoiceGain.FromByte(VoiceGain.ToByte(1f / VoiceOptions.OwnVolumeUnity)), Is.EqualTo(1.43f).Within(0.02f),
                "the slider's top: +3 dB");
        }

        // ---- « ça coupe » (2026-12-15) ----

        // Each read of the microphone used to skip the sample at its seam: about 16 tiny jumps a second in the voice sent.
        [TestCase(48000, 0)]
        [TestCase(44100, 2)]
        [TestCase(16000, 3)]
        public void ReadsOfTheMicrophone_AreJoinedWithoutSkippingASample(int deviceRate, int tolerance)
        {
            var _codec = new OpusMicCodec(() => null);
            _codec.StartEncoderForTests();
            const int Reads = 100;
            int _perRead = deviceRate / 100; // 10 ms
            for (int i = 0; i < Reads; i++)
            {
                _codec.Feed(Sine(deviceRate, 1, 0.01, 0.2), 1, deviceRate);
            }

            // everything that came in, less the last sample (kept to be joined to the next read)
            int _expected = (int)((Reads * _perRead - 1) * (long)OpusMicCodec.OpusRate / deviceRate);
            Assert.AreEqual(_expected, _codec.PendingSamples, tolerance);
        }

        // A frozen frame leaves more voice than a packet holds: it used to be thrown away, a piece of the sentence missing.
        [Test]
        public void TheVoiceOfAFrozenFrame_AllGoesOut_OverSeveralPackets()
        {
            var _codec = new OpusMicCodec(() => null);
            _codec.StartEncoderForTests();
            _codec.Feed(Sine(48000, 1, 0.5, 0.2), 1, 48000);

            int _frames = 0, _packets = 0;
            var _packet = new MemoryStream();
            var _pcm = new MemoryStream();
            while (true)
            {
                _packet.SetLength(0);
                int _bytes = _codec.EncodePending(_packet);
                if (_bytes == 0)
                {
                    break;
                }
                Assert.LessOrEqual(_bytes, OpusMicCodec.MaxPacketBytes);
                Assert.LessOrEqual(_bytes, VoiceChatManager.MaxPacketBytes);
                _packets++;
                _frames += _codec.Decode(_packet.ToArray(), _bytes, _pcm) / (2 * 960);
            }

            Assert.AreEqual(24, _frames, "0.5 s less one sample = 24 whole frames of 20 ms");
            Assert.AreEqual(3, _packets);
        }

        // The voice is sent unreliable: the place of a lost packet is filled by the decoder, the sentence keeps its pace.
        [Test]
        public void ALostPacket_IsFilledWithAsMuchSoundAsItCarried()
        {
            var _codec = new OpusMicCodec(() => null);
            _codec.StartEncoderForTests();
            var _packet = new MemoryStream();
            var _pcm = new MemoryStream();
            Assert.AreEqual(0, _codec.Conceal(3, _pcm, 7), "nothing known of this voice yet");

            _codec.Feed(Sine(48000, 1, 0.0602, 0.2), 1, 48000);
            int _bytes = _codec.EncodePending(_packet);
            int _decoded = _codec.Decode(_packet.ToArray(), _bytes, _pcm, 7);
            Assert.AreEqual(3 * 960 * 2, _decoded);

            Assert.AreEqual(3, _codec.UnitsIn(_packet.ToArray()), "three frames of 20 ms in this packet");

            Assert.AreEqual(_decoded, _codec.Conceal(3, _pcm, 7));
            Assert.Greater(Rms(_pcm, 0), 0.01, "the filling goes on from the voice, it is not a hole");
            Assert.AreEqual(4 * 960 * 2, _codec.Conceal(4, _pcm, 7), "a lost packet of four frames is filled with four");
            Assert.AreEqual(10 * 960 * 2, _codec.Conceal(500, _pcm, 7), "a long loss is not made up");
        }
    }
}
