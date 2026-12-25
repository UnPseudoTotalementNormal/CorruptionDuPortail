using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>What a power's object on the table does when the power is used.</summary>
    public enum PowerActKind
    {
        None,
        /// <summary>The Occult Mage's two corruptors: one dives into the card, or bumps into it.</summary>
        Corruptors,
        /// <summary>The arcane cube pours its embers on the card.</summary>
        Cube,
        /// <summary>The Repentant's skull sends its ghost through the card.</summary>
        Skull,
    }

    /// <summary>
    /// Timing of the power objects' animations (maquettes objets-animes v1: A1, B2, C2, D1, E1, F1, G2, H1, J1, Poyo
    /// 2026-12-25), in seconds since the player picked the target. Pure, and only ever used by the screen of the player who
    /// used the power: the objects draw them, the card's flip and the verdict wait for <see cref="Reveal"/>, his lamp for
    /// <see cref="LookAwake"/>. The server knows nothing of them.
    /// </summary>
    public static class PowerActTimeline
    {
        /// <summary>The corruptor has gone through the card.</summary>
        public const float CorruptorImpact = 1.80f;
        /// <summary>The corruptor bumps into a card that does not open.</summary>
        public const float CorruptorBump = 1.77f;
        /// <summary>One loop of the skull begging to be used.</summary>
        public const float BeggingLoop = 5.8f;

        /// <summary>When what the player learnt shows: the card turns, its marks appear, the verdict flashes.</summary>
        public static float Reveal(PowerActKind _kind, bool _success) => _kind switch
        {
            // Missed: once they flee. The big cross is in the middle of the screen, it hid the dizzy corruptor.
            PowerActKind.Corruptors => _success ? 2.75f : 3.2f,
            PowerActKind.Cube => 2.4f,
            PowerActKind.Skull => 3.7f,
            _ => 0f,
        };

        /// <summary>When the object is back to its idle state (or gone).</summary>
        public static float Length(PowerActKind _kind, bool _success) => _kind switch
        {
            PowerActKind.Corruptors => _success ? 5.3f : 5.0f,
            PowerActKind.Cube => 4.6f,
            PowerActKind.Skull => 4.7f,
            _ => 0f,
        };

        /// <summary>When the power's success or failure sound plays.</summary>
        public static float Impact(PowerActKind _kind, bool _success) => _kind switch
        {
            PowerActKind.Corruptors => _success ? CorruptorImpact : CorruptorBump,
            _ => 0f,
        };

        /// <summary>
        /// How long the player's own screen still shows him awake after his last power, so his lamp does not die and the
        /// parchment does not unroll over the animation. He really sleeps at once: the night does not wait for him.
        /// </summary>
        public static float LookAwake(PowerActKind _kind) => _kind switch
        {
            PowerActKind.Corruptors => 4.2f,
            PowerActKind.Cube => 3.6f,
            PowerActKind.Skull => 4.6f,
            _ => 0f,
        };
    }

    /// <summary>The curves the objects move on: pure functions of a time or of a 0-1 share.</summary>
    public static class ActCurves
    {
        public static float Clamp01(float _x) => _x < 0f ? 0f : _x > 1f ? 1f : _x;
        /// <summary>How far <paramref name="_t"/> is between the two times, 0 to 1.</summary>
        public static float Share(float _t, float _from, float _to) => Clamp01((_t - _from) / (_to - _from));
        public static float Ease(float _x) => _x * _x * (3f - 2f * _x);
        /// <summary>0 to 1 between the two times, slow at both ends.</summary>
        public static float Smooth(float _t, float _from, float _to) => Ease(Share(_t, _from, _to));
        public static float Out(float _x) => 1f - (1f - _x) * (1f - _x) * (1f - _x);
        public static float In(float _x) => _x * _x * _x;
        /// <summary>0, up to 1 halfway, back to 0.</summary>
        public static float Bump(float _t, float _from, float _to) => (float)Math.Sin(Math.PI * Share(_t, _from, _to));
        public static float Mix(float _a, float _b, float _k) => _a + (_b - _a) * _k;

        /// <summary>A bite: the mouth opens slowly, then snaps shut.</summary>
        public static float Bite(float _t, float _start, float _length)
        {
            float _x = (_t - _start) / _length;
            return _x < 0f || _x > 1f ? 0f : _x < 0.62f ? Out(_x / 0.62f) : 1f - In((_x - 0.62f) / 0.38f);
        }

        /// <summary>A number between 0 and 1 that is always the same for the same index.</summary>
        public static float Hash(float _n)
        {
            double _x = Math.Sin(_n * 127.1 + 11.7) * 43758.5453;
            return (float)(_x - Math.Floor(_x));
        }
    }
}
