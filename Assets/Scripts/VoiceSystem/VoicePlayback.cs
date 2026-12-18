#region

using System;
using System.Runtime.InteropServices;
using CorruptionDuPortail.Domain;
using FMOD;
using FMODUnity;
using Debug = UnityEngine.Debug;

#endregion

namespace VoiceSystem
{
    /// <summary>
    /// One remote player's voice played through FMOD (never an AudioSource): a looping one-second PCM16 mono user
    /// sound on the master bus, fed by <see cref="Push"/> and cleared behind the mixer by <see cref="Tick"/>
    /// (<see cref="VoiceRingCursor"/> keeps the accounts). The channel pauses when the speaker stops and starts
    /// again on the next packet, a short prebuffer ahead. <see cref="Level"/> measures the voice where the mixer
    /// plays it (the speaker's cat opens its mouth with it). Created by <see cref="VoiceChatManager"/> (lane B).
    /// </summary>
    public sealed class VoicePlayback : IDisposable
    {
        // The lead on the mixer: 120 ms holds a frame of 100 ms on either PC; a voice that still cuts gets up to 400 ms
        // (VoiceRingCursor), and a burst that comes after a frozen frame is kept as long as the ring can hold it.
        private const double PrebufferSeconds = 0.12;
        private const double MaxPrebufferSeconds = 0.4;
        private const double MaxLeadSeconds = 0.9;
        private const double LevelBlockSeconds = 0.02;
        private const int SampleBytes = sizeof(short); // PCM16 mono

        private readonly VoiceRingCursor _cursor;
        private readonly VoiceLevelTrack _levels;
        private readonly int _ringBytes;
        private readonly int _sampleRate;
        private double _appliedSpeed = 1.0;
        private readonly byte[] _silence;
        private Sound _sound;
        private Channel _channel;
        private bool _paused = true;
        private readonly System.Diagnostics.Stopwatch _sincePush = new();

        public ulong Seat { get; }

        /// <summary>Audio is coming out for this player right now.</summary>
        public bool IsSpeaking => !_paused;

        /// <summary>How open the speaker's mouth is right now, 0..1 (0 when silent), from what the mixer is playing.</summary>
        public float Level { get; private set; }

        private VoicePlayback(ulong seat, int sampleRate, Sound sound, Channel channel)
        {
            Seat = seat;
            _ringBytes = sampleRate * SampleBytes;
            _sampleRate = sampleRate;
            _cursor = NewCursor(sampleRate);
            _silence = new byte[_ringBytes];
            _levels = new VoiceLevelTrack((int)Math.Round(sampleRate * LevelBlockSeconds) * SampleBytes);
            _sound = sound;
            _channel = channel;
            Write(0, _silence, _ringBytes); // a user sound starts with undefined memory
        }

        /// <summary>The ring's accounts at this rate, in whole samples: a byte count worked out from seconds in floating
        /// point came out odd (96000 × 0.08f = 7679), and every voice was written one byte off, so played as noise.</summary>
        internal static VoiceRingCursor NewCursor(int sampleRate) =>
            VoiceRingCursor.ForSeconds(sampleRate, SampleBytes, PrebufferSeconds, MaxLeadSeconds, MaxPrebufferSeconds);

        /// <summary>Bytes of voice thrown away since the start because they came too late in a burst (logs).</summary>
        public long DroppedBytes { get; private set; }

        /// <summary>Times this voice ran dry in the middle of a sentence since the start: a hole was heard (logs).</summary>
        public int Cuts => _cursor.Cuts;

        /// <summary>The lead this voice starts again with now, in milliseconds: longer while it keeps cutting (logs).</summary>
        public int PrebufferMs => (int)(_cursor.PrebufferBytes * 1000L / _ringBytes);

        /// <summary>How much later than its lead this voice plays now, in milliseconds, smoothed (logs).</summary>
        public int LateMs => (int)(_cursor.ExcessBytes * 1000L / _ringBytes);

        /// <summary>Creates the FMOD sound and its paused channel. Null when FMOD is not running.</summary>
        public static VoicePlayback Create(ulong seat, int sampleRate)
        {
            try
            {
                var _info = new CREATESOUNDEXINFO
                {
                    cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)),
                    numchannels = 1,
                    format = SOUND_FORMAT.PCM16,
                    defaultfrequency = sampleRate,
                    length = (uint)(sampleRate * sizeof(short)),
                };
                FMOD.System _core = RuntimeManager.CoreSystem;
                RESULT _result = _core.createSound("", MODE.OPENUSER | MODE.LOOP_NORMAL | MODE._2D, ref _info, out Sound _sound);
                if (_result != RESULT.OK)
                {
                    Debug.LogError($"[VOICE] FMOD createSound failed for seat {seat}: {_result}");
                    Diagnostics.Logs.GameLog.Error("voice", "voice.playback.fmod", "seat", seat, "step", "createSound", "result", _result.ToString());
                    return null;
                }
                _result = _core.playSound(_sound, default, true, out Channel _channel);
                if (_result != RESULT.OK)
                {
                    Debug.LogError($"[VOICE] FMOD playSound failed for seat {seat}: {_result}");
                    Diagnostics.Logs.GameLog.Error("voice", "voice.playback.fmod", "seat", seat, "step", "playSound", "result", _result.ToString());
                    _sound.release();
                    return null;
                }
                var _playback = new VoicePlayback(seat, sampleRate, _sound, _channel);
                // once per voice: an odd prebuffer here is a voice played one byte off, as noise (2026-12-15)
                Diagnostics.Logs.GameLog.Info("voice", "voice.playback.open", "seat", seat, "rate", sampleRate,
                    "prebufferBytes", _playback._cursor.PrebufferBytes, "sampleBytes", SampleBytes);
                return _playback;
            }
            catch (Exception e)
            {
                Debug.LogError($"[VOICE] FMOD unavailable, seat {seat} stays silent: {e.Message}");
                Diagnostics.Logs.GameLog.Error("voice", "voice.playback.fmod", "seat", seat, "step", "unavailable", "result", e.Message);
                return null;
            }
        }

        /// <summary>Queues decoded PCM16 mono samples (bytes 0..<paramref name="count"/>).</summary>
        /// <param name="startOfSpeech">This packet opens something said (the silence before it was the speaker's own).</param>
        public void Push(byte[] pcm, int count, bool startOfSpeech = false)
        {
            count -= count % SampleBytes; // whole samples only: half a sample would shift everything after it
            if (count <= 0)
            {
                return;
            }
            Tick();
            // the real clock: every packet of a frame that froze carries the time of that frame
            long _sincePrevious = _sincePush.IsRunning ? (long)(_sincePush.Elapsed.TotalSeconds * _ringBytes) : -1;
            _sincePush.Restart();
            if (!_cursor.TryPrepareWrite(count, out int _offset, _sincePrevious, startOfSpeech))
            {
                DroppedBytes += count;
                return; // a late burst: dropping it keeps the delay short
            }
            Write(_offset, pcm, count);
            _levels.Add(_cursor.Written, pcm, count);
            _cursor.Commit(count);
            ApplySpeed();
            if (_paused)
            {
                _channel.setPaused(false);
                _paused = false;
            }
        }

        /// <summary>Volume of this voice: 0..1, up to 2 with a player's own volume turned up (the master bus still applies).</summary>
        public void SetVolume(float volume) => _channel.setVolume(volume);

        /// <summary>Every frame: clears what the mixer played and pauses once the speaker went quiet.</summary>
        public void Tick()
        {
            if (_channel.getPosition(out uint _position, TIMEUNIT.PCMBYTES) != RESULT.OK)
            {
                return;
            }
            _cursor.Advance((int)_position, out int _clearOffset, out int _clearLength);
            if (_clearLength > 0)
            {
                Write(_clearOffset, _silence, _clearLength);
            }
            ApplySpeed();
            if (!_paused && _cursor.Starved)
            {
                _channel.setPaused(true);
                _paused = true;
            }
            Level = _paused ? 0f : (float)VoiceLevelTrack.Openness(_levels.LevelAt(_cursor.Played));
        }

        // The reader plays a little faster while the voice is late on its lead, a little slower while it runs short.
        private void ApplySpeed()
        {
            double _speed = _cursor.Speed;
            if (Math.Abs(_speed - _appliedSpeed) < 0.0005)
            {
                return;
            }
            if ((_appliedSpeed == 1.0) != (_speed == 1.0))
            {
                // edges only: the voice starts catching up, or is back on its lead
                Diagnostics.Logs.GameLog.Info("voice", "voice.pace", "seat", Seat, "catchingUp", _speed != 1.0,
                    "faster", _speed > 1.0, "lateMs", LateMs, "leadMs", PrebufferMs);
            }
            _appliedSpeed = _speed;
            _channel.setFrequency((float)(_sampleRate * _speed));
        }

        private void Write(int offset, byte[] source, int count)
        {
            if (_sound.@lock((uint)offset, (uint)count, out IntPtr _first, out IntPtr _second, out uint _firstLength,
                    out uint _secondLength) != RESULT.OK)
            {
                return;
            }
            Marshal.Copy(source, 0, _first, (int)_firstLength);
            if (_second != IntPtr.Zero && _secondLength > 0)
            {
                Marshal.Copy(source, (int)_firstLength, _second, (int)_secondLength);
            }
            _sound.unlock(_first, _second, _firstLength, _secondLength);
        }

        public void Dispose()
        {
            if (_channel.hasHandle())
            {
                _channel.stop();
                _channel.clearHandle();
            }
            if (_sound.hasHandle())
            {
                _sound.release();
                _sound.clearHandle();
            }
        }
    }
}
