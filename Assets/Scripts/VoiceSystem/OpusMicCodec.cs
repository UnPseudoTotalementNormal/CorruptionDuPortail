#region

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Concentus.Enums;
using Concentus.Structs;
using CorruptionDuPortail.Domain;
using FMOD;
using FMODUnity;
using UnityEngine;
using Debug = UnityEngine.Debug;

#endregion

namespace VoiceSystem
{
    /// <summary>
    /// The player's microphone (mockups micro v1 C4; bruit-vocal v1 A2: the only input, Steam's own was dropped): FMOD
    /// records the microphone picked in the options (the PC's default one when none is), Opus (Concentus, pure C#)
    /// compresses it in 20 ms frames, a few frames per packet. Before Opus the voice is cleaned on the speaker's side, at
    /// his own setting (<see cref="VoiceCleaner"/>: clipped peaks, rumble, noise), then limited (<see cref="VoiceLeveler"/>
    /// limiter only: a rebuilt peak back under full scale; each listener's leveler evens the voices out): everyone hears it cleaned as he chose. Decoding needs
    /// neither Steam nor a microphone. Packet: one byte = frame count, then per frame one byte = its length and its bytes.
    /// The device may stay open between two things said (<see cref="KeepOpen"/>): opening one takes 0.2 to 0.3 s on a
    /// common sound card, during which the game is frozen and the start of the sentence is lost (measured 2026-12-17).
    /// </summary>
    public sealed class OpusMicCodec : IVoiceCodec, IVoiceConcealer, IDisposable
    {
        public const int OpusRate = 48000;
        private const int FrameSamples = OpusRate / 50; // 20 ms
        private const int Bitrate = 24000;
        private const int MaxFrameBytes = 250;
        private const int MaxFramesPerPacket = 8;
        // A packet stays under one datagram (VoiceChatManager.MaxPacketBytes): a frame that would pass this waits for
        // the next packet.
        internal const int MaxPacketBytes = 900;
        // The voice waiting to be sent after a frozen frame: all of it goes, over the next packets (it used to be thrown
        // away past one packet: a piece of the sentence missing for everyone). Past this the oldest is dropped.
        private const int MaxPendingSamples = OpusRate;
        // A longer loss is not made up: the decoder only fades what it was doing.
        private const int MaxConcealedFrames = 10;
        // A sample above this (int16) is sound: a live microphone always hisses a little, a dead one gives exact zeros.
        private const int SoundThreshold = 3;
        // A microphone kept open: what it heard just before the key went down is sent too (the cleaning hands the voice
        // out ~30 ms late, and a word often starts as the finger moves).
        private const int PreRollSamples = OpusRate / 50;
        // What is said starts and ends on a short slope: a wave that starts or stops in mid-air clicks.
        private const int FadeInSamples = OpusRate / 200;
        private const int FadeOutSamples = OpusRate / 100;
        // An open device that hands out nothing for this long was unplugged or taken away: it is opened again.
        private const float StalledSeconds = 1.5f;
        private const float RetrySeconds = 5f;

        private readonly IMicSource _source;
        // The speaker's noise reduction (null = the voice is sent as recorded: tests, the menu's dead-microphone watch).
        private readonly Func<NoiseReduction> _strength;
        private VoiceCleaner _cleaner;
        private VoiceLeveler _leveler;
        private readonly List<short> _resampled = new();
        private byte[] _cleanIn = Array.Empty<byte>();
        private double[] _cleanOut = Array.Empty<double>();
        private OpusEncoder _encoder;
        // One decoder per voice: Opus predicts each frame from the previous ones of the same voice.
        private readonly Dictionary<ulong, OpusDecoder> _decoders = new();
        private readonly List<short> _pending = new();
        private readonly short[] _frame = new short[FrameSamples];
        private readonly byte[] _frameBytes = new byte[MaxFrameBytes];
        private readonly short[] _decoded = new short[FrameSamples];
        // A frame already compressed that did not fit in the last packet (the encoder cannot take it back).
        private readonly byte[] _carriedFrame = new byte[MaxFrameBytes];
        private int _carriedBytes;
        private readonly List<short> _decodedAll = new();

        private int _driverRate;
        private int _driverChannels;
        private double _resamplePhase;
        private double _resampleCarry;
        private bool _open;
        private bool _recording;
        private bool _keepOpen;
        private int _fadeIn;
        private bool _closed;
        private int _stalls;
        private float _lastAdvanceAt;
        private float _retryAt;

        /// <summary>The clock of the stalled-device watch and of <see cref="LastSoundAt"/> (the lab runs on its own).</summary>
        internal Func<float> Clock = () => Time.unscaledTime;

        /// <param name="_deviceName">The microphone's name; a name no longer plugged in falls back to the default one.</param>
        /// <param name="_outputRate">Rate of the PCM <see cref="Decode"/> hands out (the playback's).</param>
        /// <param name="_strength">The noise reduction of the voice sent (null = sent as recorded).</param>
        public OpusMicCodec(Func<string> _deviceName, int _outputRate = OpusRate, Func<NoiseReduction> _strength = null)
            : this(new FmodMicSource(_deviceName), _outputRate, _strength)
        {
        }

        /// <summary>The same codec on another device than FMOD's (the lab, the tests).</summary>
        internal OpusMicCodec(IMicSource _source, int _outputRate, Func<NoiseReduction> _strength)
        {
            this._source = _source;
            this._strength = _strength;
            SampleRate = _outputRate;
        }

        /// <summary>What the cleaning did to the voice sent since the last <see cref="VoiceCleaner.ResetBurst"/> (logs);
        /// null while closed or without cleaning.</summary>
        public VoiceCleaner Cleaner => _cleaner;

        /// <summary>The leveler of the voice sent (logs: how loud the microphone gave it); null like <see cref="Cleaner"/>.</summary>
        public VoiceLeveler Leveler => _leveler;

        /// <summary>Samples of voice (48 kHz) waiting for the next packets (tests).</summary>
        internal int PendingSamples => _pending.Count;

        /// <summary>FMOD sees at least one microphone.</summary>
        public bool IsAvailable => FmodMicSource.Devices().Count > 0;

        /// <summary>Rate of the PCM <see cref="Decode"/> hands out.</summary>
        public int SampleRate { get; set; }

        /// <summary>The device actually opened (after a fallback), null when closed.</summary>
        public string OpenedDevice { get; private set; }

        /// <summary><see cref="Time.unscaledTime"/> of the last sample that was not silence (opening counts as sound).</summary>
        public float LastSoundAt { get; private set; }

        /// <summary>The device stays open between two things said: nothing is encoded meanwhile, the microphone is only
        /// read (<see cref="ReadCaptured"/> must still be called) so that the next thing said starts at once, with what
        /// was heard just before. Opening a device freezes the game 0.2 to 0.3 s on a common sound card and its first
        /// 0.1 s is silence: opened at each press of the key, every sentence lost its start and every voice being
        /// heard was cut by the frozen frame (measured 2026-12-17, tools/voice/open_latency.cs).</summary>
        public bool KeepOpen
        {
            get => _keepOpen;
            set
            {
                if (value == _keepOpen)
                {
                    return;
                }
                _keepOpen = value;
                if (value)
                {
                    if (!_open)
                    {
                        Open();
                    }
                }
                else if (!_recording)
                {
                    Close();
                }
            }
        }

        /// <summary>The next <see cref="ReadCaptured"/> is the last of what is being said: its end is faded out.</summary>
        public bool Ending { get; set; }

        /// <summary>The voice is being encoded (the device is open, or being opened again after it stalled).</summary>
        public bool Recording
        {
            get => _recording;
            set
            {
                if (value == _recording)
                {
                    return;
                }
                if (value)
                {
                    if (!_open)
                    {
                        Open();
                    }
                    if (!_open)
                    {
                        return;
                    }
                    StartSpeaking();
                    _recording = true;
                }
                else
                {
                    _recording = false;
                    Ending = false;
                    _closed = false;
                    _carriedBytes = 0;
                    if (!_keepOpen)
                    {
                        Close();
                    }
                }
            }
        }

        // ---- The microphones of this PC ----

        /// <summary>FMOD's record drivers that are plugged in, loopbacks (what the PC plays) left out. The system's
        /// default microphone comes first.</summary>
        public static List<string> DeviceNames() => FmodMicSource.DeviceNames();

        private void Open()
        {
            _retryAt = Clock() + RetrySeconds;
            if (!_source.Open(out string name, out int rate, out int channels))
            {
                return;
            }
            _driverRate = rate;
            _driverChannels = channels;
            _resamplePhase = 0;
            _carriedBytes = 0;
            _fadeIn = 0;
            _pending.Clear();
            _resampled.Clear();
            _encoder = OpusEncoder.Create(OpusRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
            _encoder.Bitrate = Bitrate;
            StartCleaning(_strength != null ? RnNoiseDenoiser.Create() : null);
            _open = true;
            OpenedDevice = name;
            LastSoundAt = Clock();
            _lastAdvanceAt = Clock();
            Diagnostics.Logs.GameLog.Info("voice", "voice.input.open", "device", name, "rate", rate, "channels", channels,
                "kept", _keepOpen);
        }

        private void Close()
        {
            CloseDevice();
            _recording = false;
            _pending.Clear();
            _resampled.Clear();
            _cleaner?.Dispose();
            _cleaner = null;
            _leveler = null;
        }

        private void CloseDevice()
        {
            if (_open)
            {
                _source.Close();
            }
            _open = false;
            OpenedDevice = null;
        }

        // Something starts being said on an open device: from what the microphone heard just before, on a short slope.
        private void StartSpeaking()
        {
            PullFromDevice();
            if (_pending.Count > PreRollSamples)
            {
                _pending.RemoveRange(0, _pending.Count - PreRollSamples);
            }
            _carriedBytes = 0;
            _fadeIn = FadeInSamples;
            Ending = false;
            _closed = false;
            _encoder.ResetState();
            _cleaner?.ResetBurst();
            _leveler?.ResetBurst();
        }

        private void StartCleaning(IFrameDenoiser _model)
        {
            _cleaner?.Dispose();
            _cleaner = null;
            _leveler = null;
            if (_strength == null)
            {
                return;
            }
            if (_model == null)
            {
                // No noise model on this PC: the voice still gets its clipped peaks rebuilt and its rumble cut.
                Diagnostics.Logs.GameLog.Warn("voice", "voice.denoise.unavailable", "error", RnNoiseDenoiser.LastError);
            }
            _cleaner = new VoiceCleaner(OpusRate, _model);
            _leveler = new VoiceLeveler(OpusRate, limitOnly: true);
        }

        public void Dispose() => Close();

        // ---- Capture ----

        public int ReadCaptured(MemoryStream into)
        {
            if (!_open)
            {
                if ((_keepOpen || _recording) && Clock() >= _retryAt)
                {
                    Open(); // it stalled, or there was no microphone yet
                    if (_open && _recording)
                    {
                        StartSpeaking();
                    }
                }
                if (!_open)
                {
                    return 0;
                }
            }
            PullFromDevice();
            if (!_recording)
            {
                // kept open, nothing being said: only the last moment is kept, for the start of the next sentence
                if (_pending.Count > PreRollSamples)
                {
                    _pending.RemoveRange(0, _pending.Count - PreRollSamples);
                }
                return 0;
            }
            int _written = EncodePending(into);
            if (_pending.Count > MaxPendingSamples)
            {
                int _dropped = _pending.Count - MaxPendingSamples;
                _pending.RemoveRange(0, _dropped);
                Diagnostics.Logs.GameLog.Warn("voice", "voice.capture.overflow", "droppedMs", _dropped * 1000 / OpusRate);
            }
            return _written;
        }

        // Copies what the device recorded since the last read, mono, resampled to 48 kHz.
        private void PullFromDevice()
        {
            if (!_open)
            {
                return;
            }
            short[] _raw = _source.Pull();
            float _now = Clock();
            if (_raw == null || _raw.Length == 0)
            {
                if (_now - _lastAdvanceAt > StalledSeconds)
                {
                    // unplugged, or Windows took it away: without this the microphone stayed dead until the next press
                    Diagnostics.Logs.GameLog.Warn("voice", "voice.input.stalled", "device", OpenedDevice, "speaking", _recording,
                        "stalls", _stalls + 1);
                    CloseDevice();
                    // opening a device freezes the game: one that stays dead is tried less and less often (at once, then
                    // after 3 s, 6 s… up to a minute)
                    _retryAt = _now + Math.Min(60f, StalledSeconds * 2 * ((1 << Math.Min(_stalls, 6)) - 1));
                    _stalls++;
                }
                return;
            }
            _lastAdvanceAt = _now;
            _stalls = 0;
            Feed(_raw, _driverChannels, _driverRate);
        }

        /// <summary>Adds raw interleaved PCM16 of the device (any rate, any channel count) to the voice to encode:
        /// mono, resampled to 48 kHz. Public for the tests.</summary>
        public void Feed(short[] _raw, int _channels, int _rate)
        {
            _driverChannels = _channels;
            int _count = _raw.Length / _channels;
            if (_count < 1)
            {
                return;
            }
            double _step = (double)_rate / OpusRate;
            // Linear resampling. The phase and the last sample are carried from one read to the next (a phase under 0 is
            // between that sample and the first of this read): every sample of the microphone is used once, where the
            // sample at each seam used to be skipped (about 16 tiny jumps a second in the voice sent).
            for (; _resamplePhase < _count - 1; _resamplePhase += _step)
            {
                double a, b, t;
                if (_resamplePhase < 0)
                {
                    a = _resampleCarry;
                    b = Mono(_raw, 0);
                    t = _resamplePhase + 1;
                }
                else
                {
                    int i = (int)_resamplePhase;
                    a = Mono(_raw, i);
                    b = Mono(_raw, i + 1);
                    t = _resamplePhase - i;
                }
                _resampled.Add((short)(a + (b - a) * t));
            }
            _resamplePhase -= _count;
            _resampleCarry = Mono(_raw, _count - 1);
            Clean();
            bool _heard = false;
            for (int i = 0; i < _raw.Length && !_heard; i++)
            {
                _heard = Math.Abs((int)_raw[i]) > SoundThreshold;
            }
            if (_heard)
            {
                LastSoundAt = Clock();
            }
        }

        // The resampled voice goes to the encoder cleaned and limited at the speaker's setting (same length: the
        // cleaner's delay is filled with silence at the start).
        private void Clean()
        {
            int n = _resampled.Count;
            if (_cleaner == null)
            {
                _pending.AddRange(_resampled);
                _resampled.Clear();
                return;
            }
            if (_cleanOut.Length < n)
            {
                _cleanIn = new byte[n * 2];
                _cleanOut = new double[n];
            }
            for (int i = 0; i < n; i++)
            {
                short v = _resampled[i];
                _cleanIn[2 * i] = (byte)(v & 0xFF);
                _cleanIn[2 * i + 1] = (byte)((v >> 8) & 0xFF);
            }
            _cleaner.Strength = _strength();
            _cleaner.Process(_cleanIn, n * 2, _cleanOut);
            _leveler.Process(_cleanOut, n, _cleanIn);
            for (int i = 0; i < n; i++)
            {
                _pending.Add((short)(_cleanIn[2 * i] | (_cleanIn[2 * i + 1] << 8)));
            }
            _resampled.Clear();
        }

        /// <summary>Tests: encodes what <see cref="Feed"/> got without a device, cleaned with <paramref name="_model"/>
        /// when the codec was given a strength.</summary>
        internal void StartEncoderForTests(IFrameDenoiser _model = null)
        {
            _encoder = OpusEncoder.Create(OpusRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
            _encoder.Bitrate = Bitrate;
            _resamplePhase = 0;
            _carriedBytes = 0;
            StartCleaning(_model);
            _recording = true;
            _fadeIn = 0;
        }

        internal int EncodePending(MemoryStream into)
        {
            CloseWhatIsSaid();
            int _available = _pending.Count / FrameSamples;
            if (_available == 0 && _carriedBytes == 0)
            {
                return 0;
            }
            long _start = into.Position;
            into.WriteByte(0); // the frame count, known at the end
            int _frames = 0, _taken = 0;
            if (_carriedBytes > 0)
            {
                into.WriteByte((byte)_carriedBytes);
                into.Write(_carriedFrame, 0, _carriedBytes);
                _carriedBytes = 0;
                _frames++;
            }
            while (_frames < MaxFramesPerPacket && _taken < _available)
            {
                _pending.CopyTo(_taken * FrameSamples, _frame, 0, FrameSamples);
                _taken++;
                Slope();
                int _bytes = _encoder.Encode(_frame, 0, FrameSamples, _frameBytes, 0, MaxFrameBytes);
                if (into.Position - _start + 1 + _bytes > MaxPacketBytes)
                {
                    Buffer.BlockCopy(_frameBytes, 0, _carriedFrame, 0, _bytes);
                    _carriedBytes = _bytes;
                    break;
                }
                into.WriteByte((byte)_bytes);
                into.Write(_frameBytes, 0, _bytes);
                _frames++;
            }
            _pending.RemoveRange(0, _taken * FrameSamples);
            long _end = into.Position;
            into.Position = _start;
            into.WriteByte((byte)_frames);
            into.Position = _end;
            return (int)(_end - _start);
        }

        // The end of what is said falls back to silence on a short slope, then one frame of silence follows it: Opus
        // hands a sound out 6.5 ms late, so the last packet stopped in mid-air on the listener's side, and what was left
        // in his decoder came out at the start of the next thing said (a click at each end and each start, lab
        // 2026-12-17).
        private void CloseWhatIsSaid()
        {
            if (!Ending || _closed)
            {
                return;
            }
            _closed = true;
            int _fade = Math.Min(FadeOutSamples, _pending.Count);
            for (int i = 0; i < _fade; i++)
            {
                int _at = _pending.Count - _fade + i;
                _pending[_at] = (short)(_pending[_at] * (1.0 - (i + 1.0) / _fade));
            }
            int _toFullFrame = (FrameSamples - _pending.Count % FrameSamples) % FrameSamples;
            for (int i = 0; i < _toFullFrame + FrameSamples; i++)
            {
                _pending.Add(0);
            }
        }

        // The first frame of what is said rises from silence.
        private void Slope()
        {
            for (int i = 0; i < FrameSamples && _fadeIn > 0; i++, _fadeIn--)
            {
                _frame[i] = (short)(_frame[i] * (1.0 - (double)_fadeIn / FadeInSamples));
            }
        }

        private double Mono(short[] _raw, int i)
        {
            if (_driverChannels == 1)
            {
                return _raw[i];
            }
            double _sum = 0;
            for (int c = 0; c < _driverChannels; c++)
            {
                _sum += _raw[i * _driverChannels + c];
            }
            return _sum / _driverChannels;
        }

        // ---- Decoding (any player, with or without a microphone) ----

        public int Decode(byte[] compressed, int length, MemoryStream pcm, ulong stream = 0)
        {
            pcm.SetLength(0);
            if (length < 1)
            {
                return 0;
            }
            if (!_decoders.TryGetValue(stream, out OpusDecoder _decoder))
            {
                _decoder = OpusDecoder.Create(OpusRate, 1);
                _decoders[stream] = _decoder;
            }
            _decodedAll.Clear();
            int p = 0;
            int _frames = compressed[p++];
            try
            {
                for (int f = 0; f < _frames && p < length; f++)
                {
                    int _bytes = compressed[p++];
                    if (p + _bytes > length)
                    {
                        break;
                    }
                    int _samples = _decoder.Decode(compressed, p, _bytes, _decoded, 0, FrameSamples, false);
                    p += _bytes;
                    for (int i = 0; i < _samples; i++)
                    {
                        _decodedAll.Add(_decoded[i]);
                    }
                }
            }
            catch (Exception)
            {
                return 0; // a corrupt packet: VoiceChatManager logs the failed decode
            }
            WriteResampled(pcm);
            return (int)pcm.Length;
        }

        public int UnitsIn(byte[] packet) => packet != null && packet.Length > 0 && packet[0] > 0 ? packet[0] : 1;

        public int Conceal(int units, MemoryStream pcm, ulong stream = 0)
        {
            pcm.SetLength(0);
            if (units <= 0 || !_decoders.TryGetValue(stream, out OpusDecoder _decoder))
            {
                return 0;
            }
            _decodedAll.Clear();
            try
            {
                int _missing = Math.Min(units, MaxConcealedFrames);
                for (int f = 0; f < _missing; f++)
                {
                    // no data: Opus goes on from the frames before (its packet loss concealment)
                    int _samples = _decoder.Decode(null, 0, 0, _decoded, 0, FrameSamples, false);
                    for (int i = 0; i < _samples; i++)
                    {
                        _decodedAll.Add(_decoded[i]);
                    }
                }
            }
            catch (Exception)
            {
                return 0;
            }
            WriteResampled(pcm);
            return (int)pcm.Length;
        }

        private void WriteResampled(MemoryStream pcm)
        {
            if (_decodedAll.Count == 0)
            {
                return;
            }
            double _step = (double)OpusRate / SampleRate;
            for (double s = 0; s < _decodedAll.Count; s += _step)
            {
                int i = (int)s;
                double t = s - i;
                double a = _decodedAll[i], b = i + 1 < _decodedAll.Count ? _decodedAll[i + 1] : a;
                short v = (short)(a + (b - a) * t);
                pcm.WriteByte((byte)(v & 0xFF));
                pcm.WriteByte((byte)((v >> 8) & 0xFF));
            }
        }
    }

    /// <summary>The device <see cref="OpusMicCodec"/> records from: a microphone of the PC through FMOD in the game, a
    /// recording on a clock in the lab and the tests.</summary>
    internal interface IMicSource
    {
        /// <summary>Opens the device. False: nothing could be opened (it logs why).</summary>
        bool Open(out string name, out int rate, out int channels);

        void Close();

        /// <summary>The interleaved PCM16 recorded since the last call (empty: nothing new).</summary>
        short[] Pull();
    }

    /// <summary>A microphone of this PC recorded by FMOD into a looping one-second sound.</summary>
    internal sealed class FmodMicSource : IMicSource
    {
        private static readonly short[] Nothing = Array.Empty<short>();

        private readonly Func<string> _deviceName;
        private Sound _sound;
        private int _driver = -1;
        private int _channels;
        private uint _soundSamples;
        private uint _readPosition;

        public FmodMicSource(Func<string> _deviceName) => this._deviceName = _deviceName;

        // A microphone kept open is tried again every few seconds while there is none: the same failure is said once.
        private string _lastFailure;

        private bool Failed(string _why)
        {
            bool _new = _why != _lastFailure;
            _lastFailure = _why;
            return _new;
        }

        public static List<string> DeviceNames()
        {
            var _names = new List<string>();
            foreach ((int _, string name, int _, int _) in Devices())
            {
                _names.Add(name);
            }
            return _names;
        }

        public static List<(int id, string name, int rate, int channels)> Devices()
        {
            var _list = new List<(int, string, int, int)>();
            try
            {
                FMOD.System _core = RuntimeManager.CoreSystem;
                if (_core.getRecordNumDrivers(out int _count, out _) != RESULT.OK)
                {
                    return _list;
                }
                for (int i = 0; i < _count; i++)
                {
                    if (_core.getRecordDriverInfo(i, out string _name, 256, out _, out int _rate, out _, out int _channels,
                            out DRIVER_STATE _state) != RESULT.OK)
                    {
                        continue;
                    }
                    if ((_state & DRIVER_STATE.CONNECTED) == 0 || _name.Contains("[loopback]"))
                    {
                        continue;
                    }
                    _list.Add((i, _name, _rate, Math.Max(1, _channels)));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[VOICE] FMOD record drivers unavailable: {e.Message}");
            }
            return _list;
        }

        public bool Open(out string name, out int rate, out int channels)
        {
            name = null;
            rate = 0;
            channels = 0;
            List<(int id, string name, int rate, int channels)> _devices = Devices();
            if (_devices.Count == 0)
            {
                if (Failed("none"))
                {
                    Diagnostics.Logs.GameLog.Warn("voice", "voice.input.none");
                }
                return false;
            }
            string _wanted = _deviceName?.Invoke();
            int _pick = _devices.FindIndex(d => d.name == _wanted);
            if (_pick < 0)
            {
                _pick = 0; // FMOD lists the system's default microphone first
                if (!string.IsNullOrEmpty(_wanted))
                {
                    // the microphone picked in the options is no longer plugged in
                    Diagnostics.Logs.GameLog.Warn("voice", "voice.input.fallback", "wanted", _wanted, "opened", _devices[0].name);
                }
            }
            int _id;
            (_id, name, rate, channels) = _devices[_pick];
            try
            {
                FMOD.System _core = RuntimeManager.CoreSystem;
                var _info = new CREATESOUNDEXINFO
                {
                    cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)),
                    numchannels = channels,
                    format = SOUND_FORMAT.PCM16,
                    defaultfrequency = rate,
                    length = (uint)(rate * channels * sizeof(short)), // one second
                };
                var _watch = System.Diagnostics.Stopwatch.StartNew();
                RESULT _result = _core.createSound("", MODE.OPENUSER | MODE.LOOP_NORMAL | MODE._2D, ref _info, out _sound);
                if (_result == RESULT.OK)
                {
                    _result = _core.recordStart(_id, _sound, true);
                }
                if (_result != RESULT.OK)
                {
                    if (Failed(name + _result))
                    {
                        Diagnostics.Logs.GameLog.Error("voice", "voice.input.open", "device", name, "result", _result.ToString());
                    }
                    ReleaseSound();
                    return false;
                }
                // how long the game was frozen by it: 200 to 300 ms on a Realtek card (2026-12-17)
                Diagnostics.Logs.GameLog.Info("voice", "voice.input.opening", "device", name, "ms", _watch.ElapsedMilliseconds);
                _driver = _id;
                _lastFailure = null;
                _channels = channels;
                _soundSamples = (uint)rate;
                _readPosition = 0;
                return true;
            }
            catch (Exception e)
            {
                if (Failed(name + e.Message))
                {
                    Diagnostics.Logs.GameLog.Error("voice", "voice.input.open", "device", name, "result", e.Message);
                }
                ReleaseSound();
                return false;
            }
        }

        public void Close()
        {
            if (_driver >= 0)
            {
                try
                {
                    RuntimeManager.CoreSystem.recordStop(_driver);
                }
                catch (Exception)
                {
                    // FMOD already gone (quitting)
                }
            }
            ReleaseSound();
            _driver = -1;
        }

        public short[] Pull()
        {
            if (_driver < 0 || RuntimeManager.CoreSystem.getRecordPosition(_driver, out uint _position) != RESULT.OK)
            {
                return Nothing;
            }
            uint _available = (_position + _soundSamples - _readPosition) % _soundSamples;
            if (_available == 0)
            {
                return Nothing;
            }
            int _bytesPerSample = _channels * sizeof(short);
            if (_sound.@lock(_readPosition * (uint)_bytesPerSample, _available * (uint)_bytesPerSample, out IntPtr _p1,
                    out IntPtr _p2, out uint _l1, out uint _l2) != RESULT.OK)
            {
                return Nothing;
            }
            var _raw = new short[(_l1 + _l2) / sizeof(short)];
            Marshal.Copy(_p1, _raw, 0, (int)(_l1 / sizeof(short)));
            if (_p2 != IntPtr.Zero && _l2 > 0)
            {
                Marshal.Copy(_p2, _raw, (int)(_l1 / sizeof(short)), (int)(_l2 / sizeof(short)));
            }
            _sound.unlock(_p1, _p2, _l1, _l2);
            _readPosition = _position;
            return _raw;
        }

        private void ReleaseSound()
        {
            if (_sound.hasHandle())
            {
                _sound.release();
                _sound.clearHandle();
            }
        }
    }
}
