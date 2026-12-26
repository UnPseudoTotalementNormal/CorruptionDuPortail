using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>Where a call of the Messager stands.</summary>
    public enum InkCallPhase
    {
        /// <summary>Nobody is being called.</summary>
        None,
        /// <summary>It rings at the other player's; nobody hears anybody yet.</summary>
        Ringing,
        /// <summary>The other player picked up: both hear each other until the morning.</summary>
        Open,
    }

    /// <summary>
    /// One night's call of the Messager (« Lié par l'encre »; Wouh, 2026-12-25: « un appel la nuit, avec le vocal in game »;
    /// maquettes messager-appel v1, R1: the other player picks up or lets it ring, and after a while the call of the night is
    /// lost). Pure: the power feeds it the server's time and applies what it answers.
    /// </summary>
    public sealed class InkCall
    {
        /// <summary>How long it rings before it is lost.</summary>
        public const double RingSeconds = 20;

        public InkCallPhase Phase { get; private set; } = InkCallPhase.None;

        /// <summary>The seat called, meaningful while the phase is not <see cref="InkCallPhase.None"/>.</summary>
        public ulong Called { get; private set; }

        /// <summary>Seconds since it started ringing, then since it was answered.</summary>
        public double Elapsed { get; private set; }

        /// <summary>Starts ringing at a player's. False when a call is already going on.</summary>
        public bool Ring(ulong called)
        {
            if (Phase != InkCallPhase.None) return false;
            Phase = InkCallPhase.Ringing;
            Called = called;
            Elapsed = 0;
            return true;
        }

        /// <summary>Time goes by. True once, when nobody picked up in time: the call is over.</summary>
        public bool Tick(double seconds)
        {
            if (Phase == InkCallPhase.None || !(seconds > 0)) return false;
            Elapsed += seconds;
            if (Phase != InkCallPhase.Ringing || Elapsed < RingSeconds) return false;
            Phase = InkCallPhase.None;
            return true;
        }

        /// <summary>The player called picks up. False when it does not ring at his place (too late, or somebody else).</summary>
        public bool Answer(ulong seat)
        {
            if (Phase != InkCallPhase.Ringing || seat != Called) return false;
            Phase = InkCallPhase.Open;
            Elapsed = 0;
            return true;
        }

        /// <summary>The night is over, or the game. Returns the phase it was in.</summary>
        public InkCallPhase End()
        {
            InkCallPhase was = Phase;
            Phase = InkCallPhase.None;
            return was;
        }
    }

    /// <summary>The bell of the old phone: a long ring, a short silence, over and over.</summary>
    public static class PhoneBell
    {
        public const double Period = 1.9;
        public const double RingFor = 1.1;

        /// <summary>Which ring it is, from 0: each one is heard as it starts, so the bell never drifts from what trembles.</summary>
        public static int Round(double elapsed) => elapsed < 0 ? -1 : (int)(elapsed / Period);

        /// <summary>How hard it rings, 0 to 1, seconds after the call came in.</summary>
        public static double Level(double elapsed)
        {
            if (elapsed < 0) return 0;
            double at = elapsed % Period;
            return Math.Min(1, at / 0.07) * Math.Min(1, Math.Max(0, (RingFor - at) / 0.16));
        }
    }
}
