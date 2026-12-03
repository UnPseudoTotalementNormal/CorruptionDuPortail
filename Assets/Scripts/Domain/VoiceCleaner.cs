using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>How hard <see cref="VoiceCleaner"/> removes the noise around a voice (the Vocal menu's noise reduction).</summary>
    public enum NoiseReduction
    {
        /// <summary>Only the repairs that never touch a clean voice: clipped peaks rebuilt, rumble under 90 Hz cut.</summary>
        Off = 0,
        /// <summary>The noise model, with a little of the original kept under it (<see cref="VoiceCleaner.NormalResidue"/>).</summary>
        Normal = 1,
        /// <summary>The noise model alone: the most silence between words, at the risk of eating a damaged voice.</summary>
        Strong = 2,
    }

    /// <summary>A noise suppressor working on 10 ms frames at 48 kHz (RNNoise in the game, a fake in the tests).</summary>
    public interface IFrameDenoiser : IDisposable
    {
        /// <summary>Denoises <see cref="VoiceCleaner.DenoiseFrame"/> samples, PCM16 scale (±32768). Returns how sure it is
        /// that the frame holds a voice, 0..1.</summary>
        float Process(float[] output, float[] input);
    }

    /// <summary>
    /// Cleans one remote player's decoded voice before <see cref="VoiceLeveler"/> evens it out (playtest 2026-11-28: Wouh's
    /// voice arrived as hiss, the third « saturé » report). Bench on a French voice through Opus 24 kb/s, intelligibility
    /// (STOI) of the result: a hissing microphone 0.96 → 0.97, a fan 0.96 → 0.98 with the noise model; but a clipped
    /// microphone fell 0.92 → 0.70 with it, the model taking the distortion for noise, unless the clipped peaks are
    /// rebuilt first (→ 0.93). So, in order:
    /// <list type="bullet">
    /// <item>declipper: a run of samples stuck at full scale is redrawn with a cubic through the samples around it
    /// (never lower than what arrived); <see cref="DeclipHold"/> samples are held back so a run across two packets is
    /// seen whole;</item>
    /// <item>high-pass at <see cref="HighPassHz"/>: rumble, desk knocks, the 50 Hz hum;</item>
    /// <item>noise model (<see cref="IFrameDenoiser"/>) at 48 kHz, unless <see cref="NoiseReduction.Off"/>: the voice is
    /// resampled to it and back, and comes out <see cref="DenoiseDelay"/> + one frame late (~30 ms).</item>
    /// </list>
    /// Output stays float, unclamped: a rebuilt peak may pass full scale, the leveler's limiter brings it back. Pure.
    /// </summary>
    public sealed class VoiceCleaner : IDisposable
    {
        public const int DenoiseRate = 48000;
        public const int DenoiseFrame = 480;
        /// <summary>RNNoise v0.2 hands a frame's voice back this many samples later (measured: 20 ms).</summary>
        public const int DenoiseDelay = 960;
        public const double HighPassHz = 90;
        /// <summary>What Normal keeps of the original under the model (-16 dB): the noise is far down, and a word the
        /// model mistook for noise stays faintly there instead of vanishing.</summary>
        public const double NormalResidue = 0.16;
        /// <summary>A sample at or above this (of full scale) is clipped.</summary>
        public const double ClipLevel = 0.985;
        /// <summary>Samples held back by the declipper (~2.7 ms at 48 kHz).</summary>
        public const int DeclipHold = 128;
        // A longer run is a square wave or a burst of saturation no cubic can redraw: left as it is.
        private const int MaxClipRun = DeclipHold - 4;
        private const double SpeechFloorRms = 0.005;

        private readonly int _rate;
        private readonly IFrameDenoiser _denoiser;
        private readonly Biquad _highPass;

        // declipper: the last two samples handed out, then the held-back ones
        private readonly double[] _held = new double[DeclipHold];
        private double _history0, _history1;
        private double[] _work = Array.Empty<double>();

        // noise model: 48 kHz in, 48 kHz out, back at the voice's rate
        private readonly Resampler _toModel;
        private readonly Resampler _fromModel;
        private readonly FloatQueue _modelIn = new();
        private readonly FloatQueue _modelOut = new();
        private readonly FloatQueue _out = new();
        private readonly float[] _frameIn = new float[DenoiseFrame];
        private readonly float[] _frameOut = new float[DenoiseFrame];
        private readonly float[] _dry = new float[DenoiseDelay + DenoiseFrame];
        private int _dryWrite;
        private NoiseReduction _active = NoiseReduction.Off;

        /// <summary>What arrived and what was done since the last <see cref="ResetBurst"/>.</summary>
        public CleanStats Burst;

        public struct CleanStats
        {
            public int Samples;
            /// <summary>Samples at full scale as they arrived.</summary>
            public int Clipped;
            /// <summary>Samples the declipper redrew.</summary>
            public int Repaired;
            public double Squares, StepSquares;
            public double VoiceSum;
            public int Frames;
            /// <summary>Samples padded with silence because the model had not handed enough back (should stay 0).</summary>
            public int Underflow;

            /// <summary>Same measure as <see cref="VoiceLeveler.BurstStats.Roughness"/>, as the voice arrived (10 ms
            /// blocks above -46 dBFS).</summary>
            public double Roughness => Squares > 0 ? StepSquares / Squares : 0;
            /// <summary>Mean voice probability of the model's frames, 0..1 (-1 when the model did not run).</summary>
            public double Voice => Frames > 0 ? VoiceSum / Frames : -1;
        }

        /// <param name="denoiser">Null = no noise model on this PC (the native library failed to load): the repairs still run.</param>
        public VoiceCleaner(int sampleRate, IFrameDenoiser denoiser)
        {
            _rate = sampleRate;
            _denoiser = denoiser;
            _highPass = Biquad.HighPass(sampleRate, HighPassHz);
            _toModel = new Resampler(sampleRate, DenoiseRate);
            _fromModel = new Resampler(DenoiseRate, sampleRate);
        }

        public NoiseReduction Strength { get; set; } = NoiseReduction.Normal;

        /// <summary>The noise model runs (a strength above Off and a model on this PC).</summary>
        public bool Denoising => Strength != NoiseReduction.Off && _denoiser != null;

        /// <summary>Samples the voice comes out late by, at its own rate.</summary>
        public int Latency => DeclipHold + (_active == NoiseReduction.Off ? 0 : PrefillSamples + (int)Math.Round(DenoiseDelay * (double)_rate / DenoiseRate));

        private int PrefillSamples => (int)Math.Ceiling(DenoiseFrame * (double)_rate / DenoiseRate) + 2;

        public void ResetBurst() => Burst = default;

        /// <summary>The speaker went quiet: what is still inside the model (his last ~30 ms) is dropped, so it does not
        /// open his next sentence.</summary>
        public void Flush() => Restart(_active);

        /// <summary>Cleans <paramref name="count"/> bytes of PCM16 mono into <paramref name="output"/> (as many samples,
        /// ±1.0 = full scale, may pass it).</summary>
        public void Process(byte[] pcm, int count, double[] output)
        {
            int n = count / 2;
            NoiseReduction _wanted = Denoising ? Strength : NoiseReduction.Off;
            if (_wanted != _active)
            {
                Restart(_wanted);
            }
            Declip(pcm, n, output);
            for (int i = 0; i < n; i++)
            {
                output[i] = _highPass.Run(output[i]);
            }
            if (_active != NoiseReduction.Off)
            {
                Denoise(output, n);
            }
        }

        // ---- declipper ----

        private void Declip(byte[] pcm, int n, double[] output)
        {
            int _length = 2 + DeclipHold + n;
            if (_work.Length < _length)
            {
                _work = new double[_length];
            }
            _work[0] = _history0;
            _work[1] = _history1;
            Array.Copy(_held, 0, _work, 2, DeclipHold);
            double _blockSum = 0, _blockSteps = 0, _previous = _held[DeclipHold - 1];
            int _blockCount = 0, _block = Math.Max(1, _rate / 100);
            for (int i = 0; i < n; i++)
            {
                double s = (short)(pcm[2 * i] | pcm[2 * i + 1] << 8) / 32768.0;
                _work[2 + DeclipHold + i] = s;
                if (Math.Abs(s) >= ClipLevel)
                {
                    Burst.Clipped++;
                }
                _blockSum += s * s;
                double _step = s - _previous;
                _blockSteps += _step * _step;
                _previous = s;
                if (++_blockCount == _block || i == n - 1)
                {
                    if (Math.Sqrt(_blockSum / _blockCount) >= SpeechFloorRms)
                    {
                        Burst.Squares += _blockSum;
                        Burst.StepSquares += _blockSteps;
                    }
                    _blockSum = _blockSteps = 0;
                    _blockCount = 0;
                }
            }
            Burst.Samples += n;

            // Runs fully inside the window, with two samples on each side; one touching the end waits for the next packet.
            for (int i = 2; i < _length - 2; i++)
            {
                if (Math.Abs(_work[i]) < ClipLevel)
                {
                    continue;
                }
                int _end = i;
                while (_end < _length && Math.Abs(_work[_end]) >= ClipLevel)
                {
                    _end++;
                }
                if (_end <= _length - 2 && _end - i <= MaxClipRun)
                {
                    Burst.Repaired += Redraw(_work, i, _end);
                }
                i = _end;
            }
            Array.Copy(_work, 2, output, 0, n);
            Array.Copy(_work, 2 + n, _held, 0, DeclipHold);
            _history0 = _work[n];
            _history1 = _work[n + 1];
        }

        // Cubic Hermite from the sample before the run to the one after it, with their slopes; a clipped sample is only
        // ever pushed further out, never pulled in.
        private static int Redraw(double[] w, int from, int to)
        {
            int a = from - 1;
            double p0 = w[a], m0 = w[a] - w[a - 1], p1 = w[to], m1 = w[to + 1] - w[to];
            double _span = to - a;
            int _changed = 0;
            for (int k = from; k < to; k++)
            {
                double t = (k - a) / _span, t2 = t * t, t3 = t2 * t;
                double v = (2 * t3 - 3 * t2 + 1) * p0 + (t3 - 2 * t2 + t) * _span * m0 + (-2 * t3 + 3 * t2) * p1
                           + (t3 - t2) * _span * m1;
                double _old = w[k];
                if (Math.Abs(v) > Math.Abs(_old) && Math.Sign(v) == Math.Sign(_old))
                {
                    w[k] = v;
                    _changed++;
                }
            }
            return _changed;
        }

        // ---- noise model ----

        private void Restart(NoiseReduction _mode)
        {
            _active = _mode;
            _modelIn.Clear();
            _modelOut.Clear();
            _out.Clear();
            _toModel.Reset();
            _fromModel.Reset();
            Array.Clear(_dry, 0, _dry.Length);
            _dryWrite = 0;
            if (_mode != NoiseReduction.Off)
            {
                // A frame's worth of silence ahead: the model hands a frame back only once a whole one came in.
                _out.AddZeros(PrefillSamples);
            }
        }

        private void Denoise(double[] samples, int n)
        {
            double _residue = _active == NoiseReduction.Normal ? NormalResidue : 0;
            _toModel.Run(samples, n, _modelIn);
            while (_modelIn.Count >= DenoiseFrame)
            {
                _modelIn.Take(_frameIn, DenoiseFrame);
                for (int i = 0; i < DenoiseFrame; i++)
                {
                    _frameIn[i] *= 32768f;
                }
                float _voice = _denoiser.Process(_frameOut, _frameIn);
                Burst.VoiceSum += _voice;
                Burst.Frames++;
                for (int i = 0; i < DenoiseFrame; i++)
                {
                    // the original, as late as the model's output, kept faintly under it
                    _dry[_dryWrite] = _frameIn[i];
                    int _read = (_dryWrite + _dry.Length - DenoiseDelay) % _dry.Length;
                    _dryWrite = (_dryWrite + 1) % _dry.Length;
                    _modelOut.Add((float)((_frameOut[i] + _residue * _dry[_read]) / 32768.0));
                }
            }
            _fromModel.Run(_modelOut, _out);
            Burst.Underflow += _out.Take(samples, n);
        }

        public void Dispose() => _denoiser?.Dispose();

        // ---- small DSP pieces ----

        /// <summary>RBJ biquad, Butterworth Q (direct form I).</summary>
        private sealed class Biquad
        {
            private readonly double _b0, _b1, _b2, _a1, _a2;
            private double _x1, _x2, _y1, _y2;

            private Biquad(double b0, double b1, double b2, double a0, double a1, double a2)
            {
                _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0;
            }

            public static Biquad HighPass(double rate, double hz) => Make(rate, hz, true);
            public static Biquad LowPass(double rate, double hz) => Make(rate, hz, false);

            private static Biquad Make(double rate, double hz, bool high)
            {
                double w = 2 * Math.PI * hz / rate, c = Math.Cos(w), alpha = Math.Sin(w) / (2 * Math.Sqrt(0.5));
                return high
                    ? new Biquad((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + alpha, -2 * c, 1 - alpha)
                    : new Biquad((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + alpha, -2 * c, 1 - alpha);
            }

            public double Run(double x)
            {
                double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
                return y;
            }

            public void Reset() => _x1 = _x2 = _y1 = _y2 = 0;
        }

        /// <summary>Linear resampler with a 4th-order low-pass at 45 % of the lower rate (anti-image on the way up,
        /// anti-alias on the way down): plenty for a voice.</summary>
        private sealed class Resampler
        {
            private readonly double _step;
            private readonly bool _same;
            private readonly Biquad _lp1, _lp2;
            private readonly bool _filterAfter;
            private double _phase;
            private double _last;
            private bool _primed;

            public Resampler(int from, int to)
            {
                _same = from == to;
                _step = (double)from / to;
                double _cut = 0.45 * Math.Min(from, to);
                _filterAfter = to > from;
                int _filterRate = _filterAfter ? to : from;
                _lp1 = Biquad.LowPass(_filterRate, _cut);
                _lp2 = Biquad.LowPass(_filterRate, _cut);
            }

            public void Reset()
            {
                _phase = 0;
                _last = 0;
                _primed = false;
                _lp1.Reset();
                _lp2.Reset();
            }

            public void Run(double[] input, int n, FloatQueue output)
            {
                for (int i = 0; i < n; i++)
                {
                    Push(input[i], output);
                }
            }

            public void Run(FloatQueue input, FloatQueue output)
            {
                while (input.Count > 0)
                {
                    Push(input.TakeOne(), output);
                }
            }

            // One input sample in; the output samples that fall between the previous one and it come out.
            private void Push(double x, FloatQueue output)
            {
                if (_same)
                {
                    output.Add((float)x);
                    return;
                }
                if (!_filterAfter)
                {
                    x = _lp2.Run(_lp1.Run(x));
                }
                if (!_primed)
                {
                    _last = x;
                    _primed = true;
                    return;
                }
                while (_phase < 1.0)
                {
                    double y = _last + (x - _last) * _phase;
                    output.Add((float)(_filterAfter ? _lp2.Run(_lp1.Run(y)) : y));
                    _phase += _step;
                }
                _phase -= 1.0;
                _last = x;
            }
        }

        /// <summary>A growable FIFO of floats.</summary>
        private sealed class FloatQueue
        {
            private float[] _items = new float[4096];
            private int _head, _count;

            public int Count => _count;

            public void Clear() => _head = _count = 0;

            public void Add(float v)
            {
                if (_count == _items.Length)
                {
                    var _bigger = new float[_items.Length * 2];
                    for (int i = 0; i < _count; i++)
                    {
                        _bigger[i] = _items[(_head + i) % _items.Length];
                    }
                    _items = _bigger;
                    _head = 0;
                }
                _items[(_head + _count) % _items.Length] = v;
                _count++;
            }

            public void AddZeros(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    Add(0f);
                }
            }

            public float TakeOne()
            {
                float v = _items[_head];
                _head = (_head + 1) % _items.Length;
                _count--;
                return v;
            }

            public void Take(float[] into, int n)
            {
                for (int i = 0; i < n; i++)
                {
                    into[i] = TakeOne();
                }
            }

            /// <summary>Takes <paramref name="n"/> samples, silence past the end. Returns how many were missing.</summary>
            public int Take(double[] into, int n)
            {
                int _missing = 0;
                for (int i = 0; i < n; i++)
                {
                    if (_count > 0)
                    {
                        into[i] = TakeOne();
                    }
                    else
                    {
                        into[i] = 0;
                        _missing++;
                    }
                }
                return _missing;
            }
        }
    }
}
