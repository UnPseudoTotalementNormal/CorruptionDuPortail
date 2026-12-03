using System;
using CorruptionDuPortail.Domain;
using NUnit.Framework;
using VoiceSystem;

namespace Tests.Editor
{
    /// <summary>
    /// <see cref="VoiceCleaner"/> (playtest 2026-11-28, a voice arriving as hiss): every packet comes back whole at its
    /// own rate, clipped peaks are rebuilt, the rumble is cut, and the noise model (RNNoise) removes noise but not a voice.
    /// </summary>
    [Category("Voice")]
    public class VoiceCleanerTests
    {
        /// <summary>Hands the voice back as it came, as late as RNNoise does: the cleaner's plumbing alone.</summary>
        private sealed class Identity : IFrameDenoiser
        {
            private readonly float[] _line = new float[VoiceCleaner.DenoiseDelay];
            private int _at;

            public float Process(float[] output, float[] input)
            {
                for (int i = 0; i < input.Length; i++)
                {
                    output[i] = _line[_at];
                    _line[_at] = input[i];
                    _at = (_at + 1) % _line.Length;
                }
                return 1f;
            }

            public void Dispose() { }
        }

        /// <summary>Takes everything for noise.</summary>
        private sealed class Silencer : IFrameDenoiser
        {
            public float Process(float[] output, float[] input)
            {
                Array.Clear(output, 0, output.Length);
                return 0f;
            }

            public void Dispose() { }
        }

        private static double[] Sine(int rate, double seconds, double amplitude, double hz)
        {
            var s = new double[(int)(rate * seconds)];
            for (int i = 0; i < s.Length; i++)
            {
                s[i] = amplitude * Math.Sin(2 * Math.PI * hz * i / rate);
            }
            return s;
        }

        private static byte[] Pcm(double[] s, int from, int count)
        {
            var b = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                int v = (int)Math.Round(Math.Clamp(s[from + i], -1.0, 1.0) * 32767);
                b[2 * i] = (byte)(v & 0xFF);
                b[2 * i + 1] = (byte)((v >> 8) & 0xFF);
            }
            return b;
        }

        // Runs the whole signal through the cleaner in packets of uneven sizes (Steam's reads vary), returns the output.
        private static double[] Run(VoiceCleaner cleaner, double[] signal, int rate)
        {
            var output = new double[signal.Length];
            int[] sizes = { rate / 50 * 3, rate / 100 * 7, rate / 50 * 2 + 17, rate / 50 * 4 };
            var chunk = new double[rate];
            int p = 0, k = 0;
            while (p < signal.Length)
            {
                int n = Math.Min(sizes[k++ % sizes.Length], signal.Length - p);
                byte[] pcm = Pcm(signal, p, n);
                cleaner.Process(pcm, pcm.Length, chunk);
                Array.Copy(chunk, 0, output, p, n);
                p += n;
            }
            return output;
        }

        private static double Rms(double[] s, int from, int to)
        {
            double sum = 0;
            for (int i = from; i < to; i++)
            {
                sum += s[i] * s[i];
            }
            return Math.Sqrt(sum / Math.Max(1, to - from));
        }

        [TestCase(24000, NoiseReduction.Strong)]
        [TestCase(44100, NoiseReduction.Strong)]
        [TestCase(48000, NoiseReduction.Normal)]
        [TestCase(24000, NoiseReduction.Off)]
        public void EveryPacketComesBackWhole_AVoiceToneKeepsItsLevel(int rate, NoiseReduction strength)
        {
            var cleaner = new VoiceCleaner(rate, new Identity()) { Strength = strength };
            double[] tone = Sine(rate, 2.0, 0.3, 440);
            double[] output = Run(cleaner, tone, rate);

            Assert.That(cleaner.Burst.Underflow, Is.EqualTo(0), "the model never runs dry");
            double expected = strength == NoiseReduction.Normal ? 0.3 * (1 + VoiceCleaner.NormalResidue) : 0.3;
            double rms = Rms(output, rate / 2, output.Length) * Math.Sqrt(2);
            Assert.That(rms, Is.EqualTo(expected).Within(expected * 0.06), "a 440 Hz tone keeps its amplitude");
            Assert.That(cleaner.Burst.Repaired, Is.EqualTo(0), "nothing clipped, nothing redrawn");
        }

        [Test]
        public void TheLatency_IsWhatItSays()
        {
            const int rate = 24000;
            var cleaner = new VoiceCleaner(rate, new Identity()) { Strength = NoiseReduction.Strong };
            var click = new double[rate];
            click[rate / 4] = 0.5;
            double[] output = Run(cleaner, click, rate);
            int peak = 0;
            for (int i = 1; i < output.Length; i++)
            {
                if (Math.Abs(output[i]) > Math.Abs(output[peak])) peak = i;
            }
            int expected = rate / 4 + cleaner.Latency;
            Assert.That(peak, Is.InRange(expected - 8, expected + 8));
        }

        [Test]
        public void TheRumbleIsCut_TheVoiceIsNot()
        {
            const int rate = 48000;
            var hum = new VoiceCleaner(rate, null) { Strength = NoiseReduction.Off };
            double[] humOut = Run(hum, Sine(rate, 1.0, 0.3, 30), rate);
            var voice = new VoiceCleaner(rate, null) { Strength = NoiseReduction.Off };
            double[] voiceOut = Run(voice, Sine(rate, 1.0, 0.3, 300), rate);
            Assert.That(Rms(humOut, rate / 2, rate), Is.LessThan(0.3 / Math.Sqrt(2) * 0.15), "30 Hz down by more than 16 dB");
            Assert.That(Rms(voiceOut, rate / 2, rate), Is.GreaterThan(0.3 / Math.Sqrt(2) * 0.95), "300 Hz kept");
        }

        [Test]
        public void ClippedPeaks_AreRedrawn_CloserToTheTrueWave_EvenAcrossPackets()
        {
            const int rate = 48000;
            double[] truth = Sine(rate, 1.0, 1.6, 200); // a voice 4 dB too hot for the microphone
            var clipped = new double[truth.Length];
            for (int i = 0; i < truth.Length; i++) clipped[i] = Math.Clamp(truth[i], -1.0, 1.0);

            var cleaner = new VoiceCleaner(rate, null) { Strength = NoiseReduction.Off };
            double[] output = Run(cleaner, clipped, rate);
            Assert.That(cleaner.Burst.Clipped, Is.GreaterThan(0));
            Assert.That(cleaner.Burst.Repaired, Is.GreaterThan(cleaner.Burst.Clipped / 2));

            // compare with the same high-pass on the truth and on the clipped wave, the hold accounted for
            var plainTruth = new VoiceCleaner(rate, null) { Strength = NoiseReduction.Off };
            double[] truthOut = Run(plainTruth, Scale(truth, 0.5), rate);
            double errRepaired = 0, errClipped = 0;
            for (int i = rate / 2; i < rate; i++)
            {
                double t = truthOut[i] * 2;
                errRepaired += (output[i] - t) * (output[i] - t);
                errClipped += (Hpf(clipped, i, rate) - t) * (Hpf(clipped, i, rate) - t);
            }
            Assert.That(errRepaired, Is.LessThan(errClipped * 0.25), "the redrawn wave is at least 6 dB closer to the truth");
            double peak = 0;
            foreach (double v in output) peak = Math.Max(peak, Math.Abs(v));
            Assert.That(peak, Is.GreaterThan(1.2), "the peaks go back above full scale (the leveler's limiter handles them)");
        }

        private static double[] Scale(double[] s, double k)
        {
            var r = new double[s.Length];
            for (int i = 0; i < s.Length; i++) r[i] = s[i] * k;
            return r;
        }

        // The clipped wave through the same path without its repair: the reference error.
        private static double[] _hpfCache;
        private static double Hpf(double[] clipped, int i, int rate)
        {
            if (_hpfCache == null || _hpfCache.Length != clipped.Length)
            {
                // a cleaner whose threshold is never reached: the same hold and high-pass, no redraw
                var c = new VoiceCleaner(rate, null) { Strength = NoiseReduction.Off };
                _hpfCache = Run(c, Scale(clipped, 0.9), rate);
                for (int k = 0; k < _hpfCache.Length; k++) _hpfCache[k] /= 0.9;
            }
            return _hpfCache[i];
        }

        [Test]
        public void Normal_KeepsAFaintTraceOfWhatTheModelRemoved_StrongKeepsNothing()
        {
            const int rate = 48000;
            double[] tone = Sine(rate, 1.0, 0.3, 440);
            var normal = new VoiceCleaner(rate, new Silencer()) { Strength = NoiseReduction.Normal };
            var strong = new VoiceCleaner(rate, new Silencer()) { Strength = NoiseReduction.Strong };
            double n = Rms(Run(normal, tone, rate), rate / 2, rate);
            double s = Rms(Run(strong, tone, rate), rate / 2, rate);
            Assert.That(n, Is.EqualTo(0.3 / Math.Sqrt(2) * VoiceCleaner.NormalResidue).Within(0.005));
            Assert.That(s, Is.LessThan(1e-4));
        }

        [Test]
        public void RNNoise_Loads_AndRemovesHiss()
        {
            RnNoiseDenoiser model = RnNoiseDenoiser.Create();
            Assert.That(model, Is.Not.Null, "native rnnoise: " + RnNoiseDenoiser.LastError);
            const int rate = 24000; // Steam's rate: the model works at 48 kHz, resampled both ways
            var random = new Random(3);
            var hiss = new double[rate * 2];
            for (int i = 0; i < hiss.Length; i++) hiss[i] = (random.NextDouble() * 2 - 1) * 0.03;
            var cleaner = new VoiceCleaner(rate, model) { Strength = NoiseReduction.Strong };
            double[] output = Run(cleaner, hiss, rate);
            double before = Rms(hiss, rate, hiss.Length), after = Rms(output, rate, output.Length);
            Assert.That(20 * Math.Log10(after / before), Is.LessThan(-15), "hiss down by more than 15 dB");
            Assert.That(cleaner.Burst.Voice, Is.LessThan(0.3), "the model does not take hiss for a voice");
            cleaner.Dispose();
        }
    }
}
