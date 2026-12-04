using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// The microphone shown next to the name of someone you hear (mockups logo-micro v1: A1 after the name above the cat,
    /// B3 while they speak with waves following their voice, N1 on their card at night, L1 next to their lobby label).
    /// Fed every frame with the speaker's voice level (0..1, the openness of their cat's mouth); answers whether the
    /// microphone shows and how far its two pairs of waves are lit. It stays <see cref="HoldSeconds"/> after the last sound
    /// so it does not blink between two words.
    /// </summary>
    public sealed class MicCue
    {
        /// <summary>The microphone stays this long after the last sound.</summary>
        public const double HoldSeconds = 0.3;

        /// <summary>Below this level the speaker is taken as silent (breathing, the leveler's floor).</summary>
        public const double SpeakingLevel = 0.04;

        // The waves fall back in this long, so they follow the voice without flickering at each packet.
        private const double ReleaseSeconds = 0.12;

        private double _sinceSound = double.PositiveInfinity;
        private double _near;
        private double _far;

        /// <summary>The microphone is shown.</summary>
        public bool Visible { get; private set; }

        /// <summary>Opacity of the waves nearest the microphone, 0..1.</summary>
        public double Near => Visible ? _near : 0.0;

        /// <summary>Opacity of the outer waves, lit only by a loud voice, 0..1.</summary>
        public double Far => Visible ? _far : 0.0;

        /// <summary>Advances by <paramref name="deltaSeconds"/> with the speaker's current level. True when
        /// <see cref="Visible"/> changed.</summary>
        public bool Update(double level, double deltaSeconds)
        {
            if (double.IsNaN(level))
            {
                level = 0.0;
            }
            level = Math.Max(0.0, Math.Min(1.0, level));
            deltaSeconds = Math.Max(0.0, deltaSeconds);

            _sinceSound = level >= SpeakingLevel ? 0.0 : _sinceSound + deltaSeconds;
            bool visible = _sinceSound <= HoldSeconds;

            double nearTarget = level >= SpeakingLevel ? Math.Min(1.0, level * 1.4) : 0.0;
            double farTarget = Math.Max(0.0, Math.Min(1.0, (level - 0.45) * 1.8));
            double fall = deltaSeconds / ReleaseSeconds;
            _near = nearTarget >= _near ? nearTarget : Math.Max(nearTarget, _near - fall);
            _far = farTarget >= _far ? farTarget : Math.Max(farTarget, _far - fall);
            if (!visible)
            {
                _near = 0.0;
                _far = 0.0;
            }

            bool changed = visible != Visible;
            Visible = visible;
            return changed;
        }

        /// <summary>Back to silent at once (the surface was hidden, the speaker left).</summary>
        public void Reset()
        {
            _sinceSound = double.PositiveInfinity;
            _near = 0.0;
            _far = 0.0;
            Visible = false;
        }
    }
}
