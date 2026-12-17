using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CorruptionDuPortail.Domain;
using UnityEngine;
using VoiceSystem;

namespace Tests.Editor
{
    /// <summary>One situation of the voice lab: who speaks into what, on which PCs, over which line.</summary>
    [Serializable]
    public class VoiceLabCase
    {
        public string name = "case";
        /// <summary>What the microphone records, PCM16, at the device's own rate and channel count. The person speaks it
        /// in a loop from the first second, whether the key is held or not.</summary>
        public string wav;
        public double seconds = 20;
        /// <summary>The speaker's « Bruit »: Off, Normal or Strong.</summary>
        public string noise = "Normal";
        /// <summary>The speaker's « Ma voix » as a gain (1 = unchanged).</summary>
        public double ownGain = 1;
        /// <summary>Rate of the listener's playback (Steam's on his PC).</summary>
        public int playRate = 48000;
        public double speakerFps = 60;
        public double listenerFps = 60;
        /// <summary>Frozen frames, as pairs: when (s), how long (s).</summary>
        public double[] speakerHitches = Array.Empty<double>();
        public double[] listenerHitches = Array.Empty<double>();
        /// <summary>The push-to-talk key, as pairs: pressed at (s), released at (s). Empty = held all along.</summary>
        public double[] keys = Array.Empty<double>();
        public double delayMs = 30;
        public double jitterMs;
        public double lossPct;
        public int seed = 1;
        /// <summary>How far the microphone's clock and the listener's sound card are from the real second, in parts per million.</summary>
        public double micPpm;
        public double outPpm;
        /// <summary>The device hands out nothing for this long after it was opened.</summary>
        public double openDelayMs;
        /// <summary>False: the listener's leveler is skipped (to tell what it does from what the speaker's side does).</summary>
        public bool leveler = true;
        /// <summary>The game keeps the microphone open between two things said (false: opened at each press, as before
        /// 2026-12-17).</summary>
        public bool keepOpen = true;
        /// <summary>Opening the device freezes the speaker's game this long (a Realtek card: 200 ms).</summary>
        public double openFreezeMs;
        /// <summary>The first sound the device hands out after it opened is this much silence (a Realtek card: 90 ms).</summary>
        public double openDeadMs;
        /// <summary>Where the result goes: <c>&lt;out&gt;.wav</c> (what the listener's mixer plays) and <c>&lt;out&gt;_direct.wav</c>
        /// (every packet decoded in order, no line and no playback ring: the chain alone).</summary>
        public string @out;
    }

    [Serializable]
    public class VoiceLabBatch
    {
        public VoiceLabCase[] cases = Array.Empty<VoiceLabCase>();
    }

    public class VoiceLabResult
    {
        public short[] Heard = Array.Empty<short>();
        public short[] Direct = Array.Empty<short>();
        public int Packets, Lost, LateIgnored, CaptureDropped, MaxPacketBytes, MaxPendingMs;
        public int Dry, DroppedBytes, ConcealedUnits, MaxLeadMs;
        public double FastSeconds, SlowSeconds;
        public readonly List<string> Events = new();

        public string Line(string name) =>
            $"{name}: packets={Packets} lostOnLine={Lost} lateIgnored={LateIgnored} captureDropped={CaptureDropped} " +
            $"maxPacketBytes={MaxPacketBytes} maxPendingMs={MaxPendingMs} dry={Dry} droppedBytes={DroppedBytes} " +
            $"concealedUnits={ConcealedUnits} maxLeadMs={MaxLeadMs} fastS={FastSeconds:F1} slowS={SlowSeconds:F1}";
    }

    /// <summary>
    /// The voice from the microphone to what the listener's mixer plays, offline and on a clock of its own (2026-12-17,
    /// « sûr à 30000 % »): the game's real cleaning, limiter, Opus, packet numbering, loss filling, leveler, « Ma voix » and
    /// playback accounts (<see cref="VoiceRingCursor"/>), on two simulated PCs (frame rate, frozen frames, sound card
    /// clocks) and a simulated line (delay, jitter, loss). The glue mirrors <c>VoiceChatManager</c> (capture every 60 ms,
    /// tail, sequence) and <c>VoicePlayback</c> (ring, pause when dry) with a mixer reading in blocks as FMOD's does.
    /// A real game stays the last word (autoplay scenarios <c>voice-sound*</c>): the lab is there for the hundred
    /// situations a four-minute game cannot each replay. Driven by <c>tools/voice/lab.py</c>.
    /// </summary>
    public static class VoiceLab
    {
        private const double SendInterval = 0.06;   // VoiceChatManager.SendInterval
        private const double TailSeconds = 0.15;    // VoiceChatManager.TailSeconds
        private const int MixerBlock = 1024;        // FMOD's DSP block at 48 kHz
        private const ulong Stream = 1;

        /// <summary>Runs every case of a JSON batch file and writes their WAVs; returns one line of counters per case.</summary>
        public static string RunBatch(string jsonPath)
        {
            var _batch = JsonUtility.FromJson<VoiceLabBatch>(File.ReadAllText(jsonPath));
            var _report = new StringBuilder();
            foreach (VoiceLabCase _case in _batch.cases)
            {
                try
                {
                    VoiceLabResult _result = Run(_case);
                    if (!string.IsNullOrEmpty(_case.@out))
                    {
                        WriteWav(_case.@out + ".wav", _result.Heard, _case.playRate);
                        WriteWav(_case.@out + "_direct.wav", _result.Direct, _case.playRate);
                        File.WriteAllLines(_case.@out + "_events.txt", _result.Events);
                    }
                    _report.AppendLine(_result.Line(_case.name));
                }
                catch (Exception e)
                {
                    _report.AppendLine($"{_case.name}: ERROR {e}");
                }
            }
            return _report.ToString();
        }

        public static VoiceLabResult Run(VoiceLabCase c)
        {
            ReadWav(c.wav, out short[] _file, out int _channels, out int _rate);
            return Run(c, _file, _channels, _rate);
        }

        public static VoiceLabResult Run(VoiceLabCase c, short[] file, int channels, int rate)
        {
            var _result = new VoiceLabResult();
            List<Packet> _sent = Speak(c, file, channels, rate, _result);
            var _random = new System.Random(c.seed);
            var _arriving = new List<Packet>();
            foreach (Packet p in _sent)
            {
                if (_random.NextDouble() * 100.0 < c.lossPct)
                {
                    _result.Lost++;
                    continue;
                }
                p.Arrival = p.SentAt + (c.delayMs + _random.NextDouble() * c.jitterMs) / 1000.0;
                _arriving.Add(p);
            }
            _arriving.Sort((a, b) => a.Arrival.CompareTo(b.Arrival));
            Listen(c, _arriving, _result);
            _result.Direct = DecodeInOrder(c, _sent);
            return _result;
        }

        private sealed class Packet
        {
            public byte[] Bytes;
            public ushort Sequence;
            public bool Start;
            public double SentAt, Arrival;
        }

        private static List<double> Frames(double fps, double[] hitches, double seconds)
        {
            var _times = new List<double>();
            int _hitch = 0;
            for (double t = 0; t < seconds;)
            {
                _times.Add(t);
                if (_hitch + 1 < hitches.Length && t >= hitches[_hitch])
                {
                    t += hitches[_hitch + 1];
                    _hitch += 2;
                }
                else
                {
                    t += 1.0 / fps;
                }
            }
            return _times;
        }

        private static bool KeyHeld(VoiceLabCase c, double t)
        {
            if (c.keys.Length == 0)
            {
                return true;
            }
            for (int i = 0; i + 1 < c.keys.Length; i += 2)
            {
                if (t >= c.keys[i] && t < c.keys[i + 1])
                {
                    return true;
                }
            }
            return false;
        }

        // ---- The speaker's PC: VoiceChatManager.Update (KeepMicrophoneOpen, SetTransmitting, Capture, CloseCaptureWhenTailSent) ----

        /// <summary>The microphone of the lab: the file spoken in a loop in the real world, sampled on the device's own
        /// clock from the moment it was opened.</summary>
        private sealed class LabMicSource : IMicSource
        {
            private readonly VoiceLabCase _case;
            private readonly short[] _file;
            private readonly int _channels, _rate, _frames;
            private readonly double _deviceRate;
            private readonly VoiceLabResult _result;
            private double _openedAt;
            private long _read;
            private bool _open;
            public double Now;
            /// <summary>Seconds the game stays frozen in the frame that opened the device.</summary>
            public double Freeze;

            public LabMicSource(VoiceLabCase c, short[] file, int channels, int rate, VoiceLabResult result)
            {
                _case = c;
                _file = file;
                _channels = channels;
                _rate = rate;
                _frames = file.Length / channels;
                _deviceRate = rate * (1.0 + c.micPpm * 1e-6);
                _result = result;
            }

            public bool Open(out string name, out int rate, out int channels)
            {
                name = "lab";
                rate = _rate;
                channels = _channels;
                _openedAt = Now;
                _read = 0;
                _open = true;
                Freeze += _case.openFreezeMs / 1000.0;
                _result.Events.Add($"{Now:F3} mic open");
                return true;
            }

            public void Close()
            {
                _open = false;
                _result.Events.Add($"{Now:F3} mic closed");
            }

            public short[] Pull()
            {
                double _start = _openedAt + _case.openDelayMs / 1000.0;
                long _position = (long)Math.Floor((Now - _start) * _deviceRate);
                if (!_open || _position <= _read)
                {
                    return Array.Empty<short>();
                }
                int _count = (int)(_position - _read);
                var _raw = new short[_count * _channels];
                long _dead = (long)(_case.openDeadMs / 1000.0 * _deviceRate);
                for (int i = 0; i < _count; i++)
                {
                    if (_read + i < _dead)
                    {
                        continue; // the device is not giving sound yet
                    }
                    // the sample taken at this instant of the real world, where the person speaks the file
                    double _at = (_start + (_read + i) / _deviceRate) * _rate;
                    for (int ch = 0; ch < _channels; ch++)
                    {
                        _raw[i * _channels + ch] = Sample(_file, _channels, _frames, _at, ch, _case.micPpm != 0);
                    }
                }
                _read = _position;
                return _raw;
            }
        }

        private static List<Packet> Speak(VoiceLabCase c, short[] file, int channels, int rate, VoiceLabResult result)
        {
            var _packets = new List<Packet>();
            NoiseReduction _strength = (NoiseReduction)Enum.Parse(typeof(NoiseReduction), c.noise);
            var _source = new LabMicSource(c, file, channels, rate, result);
            var _mic = new OpusMicCodec(_source, OpusMicCodec.OpusRate, () => _strength) { Clock = () => (float)_source.Now };
            bool _transmitting = false, _start = false;
            double _lastReadAt = double.NegativeInfinity, _closeAt = double.PositiveInfinity;
            ushort _sequence = 0;
            var _stream = new MemoryStream();

            void Capture(double t)
            {
                if (t - _lastReadAt < SendInterval)
                {
                    return;
                }
                _lastReadAt = t;
                _stream.SetLength(0);
                int _read = _mic.ReadCaptured(_stream);
                result.MaxPendingMs = Math.Max(result.MaxPendingMs, _mic.PendingSamples * 1000 / OpusMicCodec.OpusRate);
                if (_read <= 0)
                {
                    return;
                }
                if (_read > VoiceChatManager.MaxPacketBytes)
                {
                    result.CaptureDropped++;
                    return;
                }
                result.MaxPacketBytes = Math.Max(result.MaxPacketBytes, _read);
                byte[] _bytes = _stream.ToArray();
                _packets.Add(new Packet { Bytes = _bytes, Sequence = _sequence, SentAt = t, Start = _start });
                _start = false;
                _sequence += (ushort)_mic.UnitsIn(_bytes);
            }

            int _hitch = 0;
            for (double t = 0; t < c.seconds;)
            {
                _source.Now = t;
                _mic.KeepOpen = c.keepOpen;
                bool _wants = KeyHeld(c, t);
                if (_wants != _transmitting)
                {
                    _transmitting = _wants;
                    if (_wants)
                    {
                        bool _stillOpen = _mic.Recording;
                        _mic.Recording = true;
                        _closeAt = double.PositiveInfinity;
                        _start |= !_stillOpen;
                    }
                    else
                    {
                        _closeAt = t + TailSeconds;
                    }
                }
                Capture(t);
                if (!_transmitting && _mic.Recording && t >= _closeAt)
                {
                    _lastReadAt = double.NegativeInfinity;
                    _mic.Ending = true;
                    Capture(t);
                    _mic.Recording = false;
                    _closeAt = double.PositiveInfinity;
                }
                double _next = 1.0 / c.speakerFps;
                if (_hitch + 1 < c.speakerHitches.Length && t >= c.speakerHitches[_hitch])
                {
                    _next = c.speakerHitches[_hitch + 1];
                    _hitch += 2;
                }
                t += _next + _source.Freeze;
                _source.Freeze = 0;
            }
            _mic.Dispose();
            result.Packets = _packets.Count;
            return _packets;
        }

        private static short Sample(short[] file, int channels, int frames, double at, int channel, bool interpolate)
        {
            long i = (long)Math.Floor(at);
            if (!interpolate)
            {
                return file[(int)(i % frames) * channels + channel];
            }
            double t = at - i;
            double p0 = file[(int)((i - 1 + frames) % frames) * channels + channel];
            double p1 = file[(int)(i % frames) * channels + channel];
            double p2 = file[(int)((i + 1) % frames) * channels + channel];
            double p3 = file[(int)((i + 2) % frames) * channels + channel];
            double v = p1 + 0.5 * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)));
            return (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(v)));
        }

        // ---- The listener's PC: VoiceChatManager.ReceiveVoiceRpc + Play, VoicePlayback.Push / Tick ----

        private sealed class SimPlayback
        {
            public readonly VoiceRingCursor Cursor;
            private readonly byte[] _ring;
            private readonly byte[] _silence;
            private readonly int _ringBytes, _ringSamples;
            private double _mixerPosition;   // in samples, as FMOD's resampler keeps it
            private double _speed = 1.0, _mixerSpeed = 1.0;
            private bool _paused = true;
            private bool _mixerPaused = true;
            private double _lastPushAt = double.NaN;
            public long DroppedBytes;
            public double FastSeconds, SlowSeconds;

            public SimPlayback(int rate)
            {
                _ringBytes = rate * 2;
                _ringSamples = rate;
                Cursor = VoicePlayback.NewCursor(rate);
                _ring = new byte[_ringBytes];
                _silence = new byte[_ringBytes];
            }

            public bool IsSpeaking => !_paused;
            public int PrebufferMs => (int)(Cursor.PrebufferBytes * 1000L / _ringBytes);

            private short At(int sample) => (short)(_ring[2 * sample] | _ring[2 * sample + 1] << 8);

            // FMOD's mixer thread: one block read from the ring wherever it stands, whatever the game is doing, at the
            // frequency the channel was last given (linear resampling, as FMOD's default).
            public void Mix(List<short> output, int samples)
            {
                if (_mixerPaused)
                {
                    for (int i = 0; i < samples; i++)
                    {
                        output.Add(0);
                    }
                }
                else
                {
                    for (int i = 0; i < samples; i++)
                    {
                        int _at = (int)_mixerPosition;
                        double _t = _mixerPosition - _at;
                        double a = At(_at % _ringSamples), b = At((_at + 1) % _ringSamples);
                        output.Add((short)Math.Round(a + (b - a) * _t));
                        _mixerPosition += _mixerSpeed;
                        if (_mixerPosition >= _ringSamples)
                        {
                            _mixerPosition -= _ringSamples;
                        }
                    }
                    if (_mixerSpeed > 1.0) FastSeconds += samples / (double)_ringSamples;
                    if (_mixerSpeed < 1.0) SlowSeconds += samples / (double)_ringSamples;
                }
                _mixerPaused = _paused; // setPaused and setFrequency are taken by the next block
                _mixerSpeed = _speed;
            }

            public void Push(byte[] pcm, int count, double now, bool startOfSpeech)
            {
                count -= count % 2;
                if (count <= 0)
                {
                    return;
                }
                Tick();
                long _sincePrevious = double.IsNaN(_lastPushAt) ? -1 : (long)((now - _lastPushAt) * _ringBytes);
                _lastPushAt = now;
                if (!Cursor.TryPrepareWrite(count, out int _offset, _sincePrevious, startOfSpeech))
                {
                    DroppedBytes += count;
                    return;
                }
                Write(_offset, pcm, count);
                Cursor.Commit(count);
                _speed = Cursor.Speed;
                _paused = false;
            }

            public void Tick()
            {
                Cursor.Advance((int)_mixerPosition * 2, out int _clearOffset, out int _clearLength);
                if (_clearLength > 0)
                {
                    Write(_clearOffset, _silence, _clearLength);
                }
                _speed = Cursor.Speed;
                if (!_paused && Cursor.Starved)
                {
                    _paused = true;
                }
            }

            private void Write(int offset, byte[] source, int count)
            {
                int _first = Math.Min(count, _ringBytes - offset);
                Buffer.BlockCopy(source, 0, _ring, offset, _first);
                if (count > _first)
                {
                    Buffer.BlockCopy(source, _first, _ring, 0, count - _first);
                }
            }
        }

        private static void Listen(VoiceLabCase c, List<Packet> arriving, VoiceLabResult result)
        {
            var _decoder = new OpusMicCodec(() => "", c.playRate);
            var _leveler = new VoiceLeveler(c.playRate);
            var _playback = new SimPlayback(c.playRate);
            var _pcm = new MemoryStream();
            var _heard = new List<short>();
            float _gain = VoiceGain.FromByte(VoiceGain.ToByte((float)c.ownGain));
            bool _hasLast = false, _hasExpected = false;
            ushort _last = 0, _expected = 0;
            int _next = 0;
            int _blockSamples = MixerBlock * c.playRate / 48000;
            double _blockSeconds = MixerBlock / (48000.0 * (1.0 + c.outPpm * 1e-6));
            double _mixedUntil = 0;

            void Play(int decoded, double t, bool start)
            {
                if (decoded <= 0)
                {
                    return;
                }
                if (c.leveler)
                {
                    _leveler.Process(_pcm.GetBuffer(), decoded);
                }
                VoiceGain.Apply(_pcm.GetBuffer(), decoded, _gain);
                _playback.Push(_pcm.GetBuffer(), decoded, t, start);
            }

            foreach (double t in Frames(c.listenerFps, c.listenerHitches, c.seconds))
            {
                while (_mixedUntil + _blockSeconds <= t)
                {
                    _playback.Mix(_heard, _blockSamples);
                    _mixedUntil += _blockSeconds;
                }
                while (_next < arriving.Count && arriving[_next].Arrival <= t)
                {
                    Packet p = arriving[_next++];
                    int _lost = 0;
                    if (_playback.IsSpeaking && _hasLast)
                    {
                        if (!VoiceRouting.IsNewerSequence(p.Sequence, _last))
                        {
                            result.LateIgnored++;
                            continue;
                        }
                        if (_hasExpected)
                        {
                            _lost = VoiceRouting.LostBetween(_expected, p.Sequence);
                        }
                    }
                    _last = p.Sequence;
                    _hasLast = true;
                    _expected = (ushort)(p.Sequence + _decoder.UnitsIn(p.Bytes));
                    _hasExpected = true;
                    int _cutsBefore = _playback.Cursor.Cuts;
                    long _droppedBefore = _playback.DroppedBytes;
                    if (_lost > 0)
                    {
                        result.ConcealedUnits += _lost;
                        Play(_decoder.Conceal(_lost, _pcm, Stream), t, false);
                    }
                    int _decoded = _decoder.Decode(p.Bytes, p.Bytes.Length, _pcm, Stream);
                    if (_decoded <= 0)
                    {
                        result.Events.Add($"{t:F3} decode failed");
                        continue;
                    }
                    Play(_decoded, t, p.Start);
                    if (_playback.Cursor.Cuts > _cutsBefore)
                    {
                        result.Dry++;
                        result.Events.Add($"{t:F3} cut dry leadMs={_playback.PrebufferMs}");
                    }
                    if (_playback.DroppedBytes > _droppedBefore)
                    {
                        result.Events.Add($"{t:F3} cut dropped bytes={_playback.DroppedBytes - _droppedBefore}");
                    }
                    if (_lost > 0)
                    {
                        result.Events.Add($"{t:F3} lost units={_lost}");
                    }
                    result.MaxLeadMs = Math.Max(result.MaxLeadMs,
                        (int)((_playback.Cursor.Written - _playback.Cursor.Played) * 1000L / (c.playRate * 2)));
                }
                _playback.Tick();
            }
            result.DroppedBytes = (int)_playback.DroppedBytes;
            result.FastSeconds = _playback.FastSeconds;
            result.SlowSeconds = _playback.SlowSeconds;
            result.Heard = _heard.ToArray();
        }

        private static short[] DecodeInOrder(VoiceLabCase c, List<Packet> sent)
        {
            var _decoder = new OpusMicCodec(() => "", c.playRate);
            var _leveler = new VoiceLeveler(c.playRate);
            var _pcm = new MemoryStream();
            var _all = new List<short>();
            float _gain = VoiceGain.FromByte(VoiceGain.ToByte((float)c.ownGain));
            foreach (Packet p in sent)
            {
                int _decoded = _decoder.Decode(p.Bytes, p.Bytes.Length, _pcm, Stream);
                if (_decoded <= 0)
                {
                    continue;
                }
                if (c.leveler)
                {
                    _leveler.Process(_pcm.GetBuffer(), _decoded);
                }
                VoiceGain.Apply(_pcm.GetBuffer(), _decoded, _gain);
                byte[] b = _pcm.GetBuffer();
                for (int i = 0; i + 1 < _decoded; i += 2)
                {
                    _all.Add((short)(b[i] | b[i + 1] << 8));
                }
            }
            return _all.ToArray();
        }

        // ---- WAV ----

        public static void ReadWav(string path, out short[] samples, out int channels, out int rate)
        {
            byte[] _file = File.ReadAllBytes(path);
            int p = 12;
            channels = 1;
            rate = 48000;
            samples = Array.Empty<short>();
            while (p + 8 <= _file.Length)
            {
                string _id = Encoding.ASCII.GetString(_file, p, 4);
                int _size = BitConverter.ToInt32(_file, p + 4);
                if (_id == "fmt ")
                {
                    channels = BitConverter.ToInt16(_file, p + 10);
                    rate = BitConverter.ToInt32(_file, p + 12);
                }
                else if (_id == "data")
                {
                    _size = Math.Min(_size, _file.Length - p - 8);
                    samples = new short[_size / 2];
                    Buffer.BlockCopy(_file, p + 8, samples, 0, samples.Length * 2);
                    return;
                }
                p += 8 + _size + (_size & 1);
            }
        }

        public static void WriteWav(string path, short[] samples, int rate)
        {
            using var _file = new FileStream(path, FileMode.Create);
            using var w = new BinaryWriter(_file);
            int _bytes = samples.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + _bytes);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(_bytes);
            var _body = new byte[_bytes];
            Buffer.BlockCopy(samples, 0, _body, 0, _bytes);
            w.Write(_body);
        }
    }
}
