namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Book-keeping of one player's voice in a looping PCM ring (T22): the mixer reads the ring on its own clock while
    /// network packets arrive in bursts. Counts are absolute bytes (never wrapped), offsets are ring positions.
    /// The writer keeps a small lead on the reader: on a starvation (the speaker paused, a packet was lost) the next
    /// packet starts again <c>prebuffer</c> ahead, and a packet that would push the lead past <c>maxLead</c> (late
    /// burst) is dropped so the delay never grows. Every byte the reader passed must be cleared by the caller, so a
    /// region not written yet is always silence.
    /// Every write starts on a whole sample (<c>frameBytes</c>): a PCM16 voice written one byte off plays as loud white
    /// noise in place of the voice (the « ça sature » of every playtest from 2026-11-14 to 2026-12-15: the prebuffer was
    /// an odd number of bytes at every sample rate).
    /// The lead follows what the line and the two PCs really do (<c>bytesPerSecond</c> given): a voice that ran dry
    /// between two packets of the same sentence (a frozen frame on either PC, a late packet: a hole of silence in the
    /// middle of a word, the « ça coupe » of 2026-12-15) starts again with a lead long enough for that wait, up to
    /// <c>maxPrebuffer</c>; after a while without a hole the lead comes back down, one step at a time.
    /// A voice that plays later than its lead asks for (the burst that follows a frozen frame, a lead that came back
    /// down, a speaker whose sound card counts the second a little faster than the listener's) is caught up by playing
    /// it a few percent faster (<see cref="Speed"/>), and slowed as little when it runs short: the delay of a
    /// conversation stayed 0.2 to 0.5 s longer after each frozen frame, for as long as the speaker went on (lab
    /// 2026-12-17). The first packet of something said (<c>startOfSpeech</c>) is never a cut: two sentences 0.2 s apart
    /// used to count as one, and the lead grew to its maximum in a normal conversation.
    /// </summary>
    public sealed class VoiceRingCursor
    {
        private readonly int _ringBytes;
        private readonly int _basePrebufferBytes;
        private readonly int _maxPrebufferBytes;
        private readonly int _maxLeadBytes;
        private readonly int _frameBytes;
        private readonly int _bytesPerSecond;
        private int _prebufferBytes;
        private int _lastPosition;
        private long _playedAtLastChange;

        // A packet that comes this soon after the previous one belongs to the same sentence: the voice that ran dry
        // before it was cut, the speaker had not stopped.
        private const double SameSentenceSeconds = 0.3;
        private const double MarginSeconds = 0.04;
        private const double StepSeconds = 0.02;
        private const double CalmSeconds = 8;
        // The voice plays this much later than its lead asks for, smoothed over a second: the reader speeds up, until it
        // is back within BackSeconds. FarSeconds late (a long frozen frame), it speeds up twice as much.
        private const double LateSeconds = 0.05;
        private const double BackSeconds = 0.015;
        private const double FarSeconds = 0.2;
        private const double ExcessSmoothing = 0.1;
        /// <summary>How much faster or slower the reader plays to come back to its lead (3 %: half a semitone, not heard
        /// on a voice).</summary>
        public const double CatchUp = 0.03;
        // The speed glides: 3 % in a tenth of a second of sound.
        private const double SpeedPerSecond = 0.3;
        private double _excessBytes;
        private double _speedTarget = 1.0;

        /// <param name="frameBytes">Bytes of one sample of every channel (2 for PCM16 mono): the prebuffer, the lead and
        /// every write offset are whole multiples of it.</param>
        /// <param name="maxPrebufferBytes">The longest lead a voice that keeps cutting may start again with (0 or under
        /// the prebuffer: the lead never changes).</param>
        /// <param name="bytesPerSecond">Bytes of one second of sound, to tell a cut from the end of a sentence.</param>
        public VoiceRingCursor(int ringBytes, int prebufferBytes, int maxLeadBytes, int frameBytes = 1,
            int maxPrebufferBytes = 0, int bytesPerSecond = 0)
        {
            _frameBytes = frameBytes < 1 ? 1 : frameBytes;
            _ringBytes = ringBytes;
            _basePrebufferBytes = Whole(prebufferBytes);
            _prebufferBytes = _basePrebufferBytes;
            _maxLeadBytes = Whole(maxLeadBytes < ringBytes ? maxLeadBytes : ringBytes);
            _bytesPerSecond = bytesPerSecond;
            maxPrebufferBytes = maxPrebufferBytes < _maxLeadBytes ? maxPrebufferBytes : _maxLeadBytes;
            _maxPrebufferBytes = bytesPerSecond > 0 && maxPrebufferBytes > _basePrebufferBytes
                ? Whole(maxPrebufferBytes)
                : _basePrebufferBytes;
        }

        private int Whole(int bytes) => bytes - bytes % _frameBytes;

        /// <summary>The cursor of a ring holding one second of PCM at <paramref name="sampleRate"/>, its prebuffer and
        /// its longest lead given in seconds and counted in whole samples.</summary>
        public static VoiceRingCursor ForSeconds(int sampleRate, int frameBytes, double prebufferSeconds, double maxLeadSeconds,
            double maxPrebufferSeconds = 0) =>
            new(sampleRate * frameBytes,
                (int)System.Math.Round(sampleRate * prebufferSeconds) * frameBytes,
                (int)System.Math.Round(sampleRate * maxLeadSeconds) * frameBytes,
                frameBytes,
                (int)System.Math.Round(sampleRate * maxPrebufferSeconds) * frameBytes,
                sampleRate * frameBytes);

        /// <summary>The lead a voice starts again with after a silence, in bytes (whole samples): the one given at first,
        /// longer while the voice keeps cutting.</summary>
        public int PrebufferBytes => _prebufferBytes;

        /// <summary>Times a voice ran dry in the middle of a sentence since the start (a hole of silence was heard).</summary>
        public int Cuts { get; private set; }

        /// <summary>Bytes the reader consumed since the start.</summary>
        public long Played { get; private set; }

        /// <summary>Bytes written since the start (the write head, may lag behind <see cref="Played"/> when starved).</summary>
        public long Written { get; private set; }

        /// <summary>Nothing left to play: the caller may pause the reader.</summary>
        public bool Starved => Written <= Played;

        /// <summary>The speed the reader must play at now (1 = the sound's own rate), gliding to <see cref="CatchUp"/>
        /// faster or slower while the voice is late or short on its lead.</summary>
        public double Speed { get; private set; } = 1.0;

        /// <summary>How much later than its lead the voice plays, in bytes, smoothed (under 0: it runs short).</summary>
        public long ExcessBytes => (long)_excessBytes;

        /// <summary>
        /// The reader is at ring <paramref name="position"/>. Returns the region it passed since the last call, to clear.
        /// </summary>
        public void Advance(int position, out int clearOffset, out int clearLength)
        {
            int _delta = ((position - _lastPosition) % _ringBytes + _ringBytes) % _ringBytes;
            clearOffset = (int)(Played % _ringBytes);
            clearLength = _delta;
            Played += _delta;
            _lastPosition = position;
            if (_bytesPerSecond > 0 && Speed != _speedTarget)
            {
                double _step = (double)_delta / _bytesPerSecond * SpeedPerSecond;
                Speed = Speed < _speedTarget ? System.Math.Min(_speedTarget, Speed + _step) : System.Math.Max(_speedTarget, Speed - _step);
            }
        }

        /// <summary>
        /// Where to write <paramref name="count"/> bytes. False = drop the packet (it would make the delay grow).
        /// </summary>
        /// <param name="sincePreviousBytes">The time since the previous packet came, in bytes of sound (under 0: unknown).
        /// It tells a voice that was cut from a speaker who stopped, and how long a lead would have held.</param>
        /// <param name="startOfSpeech">The speaker says this packet opens something said: the silence before it was his.</param>
        public bool TryPrepareWrite(int count, out int offset, long sincePreviousBytes = -1, bool startOfSpeech = false)
        {
            if (Starved)
            {
                AdaptLead(count, startOfSpeech ? -1 : sincePreviousBytes);
                Written = Played - Played % _frameBytes + _prebufferBytes;
                _excessBytes = 0;
                _speedTarget = 1.0;
                Speed = 1.0; // a change of speed across a silence is not heard
            }
            else if (_prebufferBytes > _basePrebufferBytes && Played - _playedAtLastChange >= (long)(_bytesPerSecond * CalmSeconds))
            {
                LowerLead(); // also while the speaker goes on (an open microphone): the reader catches up with it
            }
            offset = (int)(Written % _ringBytes);
            return Written + count - Played <= _maxLeadBytes;
        }

        // The voice starts again after running dry. In the middle of a sentence: it was cut, the lead grows to what this
        // wait asked for. After a real pause: one step back down once the voice played long enough without a cut.
        private void AdaptLead(int count, long sincePreviousBytes)
        {
            if (_maxPrebufferBytes <= _basePrebufferBytes)
            {
                return;
            }
            bool _cut = sincePreviousBytes >= 0 && sincePreviousBytes < (long)(_bytesPerSecond * SameSentenceSeconds);
            if (_cut)
            {
                Cuts++;
                long _needed = sincePreviousBytes - count + (long)(_bytesPerSecond * MarginSeconds);
                long _oneStepMore = _prebufferBytes + (long)(_bytesPerSecond * StepSeconds);
                long _lead = _needed > _oneStepMore ? _needed : _oneStepMore;
                _prebufferBytes = Whole((int)(_lead < _maxPrebufferBytes ? _lead : _maxPrebufferBytes));
                _playedAtLastChange = Played;
            }
            else if (_prebufferBytes > _basePrebufferBytes && Played - _playedAtLastChange >= (long)(_bytesPerSecond * CalmSeconds))
            {
                LowerLead();
            }
        }

        private void LowerLead()
        {
            int _lower = _prebufferBytes - (int)(_bytesPerSecond * StepSeconds);
            _prebufferBytes = Whole(_lower > _basePrebufferBytes ? _lower : _basePrebufferBytes);
            _playedAtLastChange = Played;
        }

        /// <summary>The bytes prepared by <see cref="TryPrepareWrite"/> were written.</summary>
        public void Commit(int count)
        {
            Written += count;
            if (_bytesPerSecond <= 0)
            {
                return;
            }
            // right after a packet the voice should be one lead and that packet ahead of the reader
            double _excess = Written - Played - _prebufferBytes - count;
            _excessBytes += (_excess - _excessBytes) * ExcessSmoothing;
            double _late = _excessBytes / _bytesPerSecond;
            if (_speedTarget > 1.0)
            {
                _speedTarget = _late < BackSeconds ? 1.0 : _late > FarSeconds ? 1.0 + 2 * CatchUp : _speedTarget;
            }
            else if (_speedTarget < 1.0)
            {
                _speedTarget = _late > -BackSeconds ? 1.0 : _speedTarget;
            }
            else if (_late > LateSeconds)
            {
                _speedTarget = _late > FarSeconds ? 1.0 + 2 * CatchUp : 1.0 + CatchUp;
            }
            else if (_late < -LateSeconds)
            {
                _speedTarget = 1.0 - CatchUp;
            }
        }
    }
}
