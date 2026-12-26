using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// The movement of the phone's shelf (maquettes messager-appel v2 T3 « une sous-table qui rotate pour sortir », v3 A1): a
    /// second round top under the small table that carries the bag and the letter. Called, it steps back a little, turns half
    /// round a pivot hidden under the table, goes slightly past its place, comes back and climbs beside the table; when it is
    /// over, it sinks and turns back under. Pure: the presenter feeds it seconds.
    /// </summary>
    public static class PhoneShelfMotion
    {
        /// <summary>From here the shelf is out and still: its lamp may be lit (Poyo, v3: « allume que lorsqu'elle est installée »).</summary>
        public const double OutSeconds = 1.9;

        /// <summary>From here it is folded again, out of sight.</summary>
        public const double FoldSeconds = 1.2;

        public readonly struct Pose
        {
            /// <summary>0 folded under the table, 1 out (a little less, then a little more, on the way).</summary>
            public readonly double Turn;
            /// <summary>0 low enough for the phone to pass under the table's top, 1 beside it.</summary>
            public readonly double Climb;

            public Pose(double turn, double climb)
            {
                Turn = turn;
                Climb = climb;
            }
        }

        /// <summary>Where the shelf is, seconds after it was called.</summary>
        public static Pose Opening(double elapsed)
        {
            if (elapsed <= 0) return new Pose(0, 0);
            if (elapsed >= OutSeconds) return new Pose(1, 1);
            double back = -0.022 * Bump(elapsed / 0.36);
            return new Pose(back + Overshoot((elapsed - 0.18) / 1.35), Settle((elapsed - 1.04) / 0.78));
        }

        /// <summary>Where the shelf is, seconds after it was sent away: down first, before the phone meets the table's edge.</summary>
        public static Pose Folding(double elapsed)
        {
            if (elapsed <= 0) return new Pose(1, 1);
            if (elapsed >= FoldSeconds) return new Pose(0, 0);
            return new Pose(1 - Smoother((elapsed - 0.34) / 0.86), 1 - Smoother(elapsed / 0.44));
        }

        private static double Clamp(double x) => x < 0 ? 0 : x > 1 ? 1 : x;

        private static double Smoother(double x)
        {
            x = Clamp(x);
            return x * x * x * (x * (x * 6 - 15) + 10);
        }

        private static double Bump(double x) => x <= 0 || x >= 1 ? 0 : Math.Sin(Math.PI * x);

        // Slow to leave, past its place by 4 %, back to it.
        private static double Overshoot(double x)
        {
            const double arrive = 0.74;
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            if (x < arrive) return 1.04 * Smoother(x / arrive);
            double v = (x - arrive) / (1 - arrive);
            return 1 + 0.02 * (1 + Math.Cos(Math.PI * v));
        }

        // Up fast, one small bounce as it locks.
        private static double Settle(double x)
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            return x < 0.62 ? Smoother(x / 0.62) : 1 - 0.05 * Math.Sin(Math.PI * (x - 0.62) / 0.38);
        }
    }

    public enum PhoneShelfState { Folded, Opening, Out, Folding }

    /// <summary>Which of its movements the shelf is in: out as soon as it is wanted, back once nothing keeps it out.</summary>
    public sealed class PhoneShelfMover
    {
        private double _since;

        public PhoneShelfState State { get; private set; } = PhoneShelfState.Folded;

        /// <summary>Moves on. True when the state changed. <paramref name="cleared"/>: the handset is back on its cradle, the
        /// cord wound in and the lamp out, so the shelf may leave.</summary>
        public bool Step(bool wanted, bool cleared, double now)
        {
            double elapsed = now - _since;
            switch (State)
            {
                case PhoneShelfState.Folded when wanted: return Turn(PhoneShelfState.Opening, now);
                case PhoneShelfState.Opening when elapsed >= PhoneShelfMotion.OutSeconds: return Turn(PhoneShelfState.Out, now);
                case PhoneShelfState.Out when !wanted && cleared: return Turn(PhoneShelfState.Folding, now);
                case PhoneShelfState.Folding when elapsed >= PhoneShelfMotion.FoldSeconds: return Turn(PhoneShelfState.Folded, now);
                default: return false;
            }
        }

        /// <summary>At once under the table (the day takes it).</summary>
        public void Put(double now) => Turn(PhoneShelfState.Folded, now);

        public PhoneShelfMotion.Pose PoseAt(double now)
        {
            switch (State)
            {
                case PhoneShelfState.Opening: return PhoneShelfMotion.Opening(now - _since);
                case PhoneShelfState.Folding: return PhoneShelfMotion.Folding(now - _since);
                case PhoneShelfState.Out: return new PhoneShelfMotion.Pose(1, 1);
                default: return new PhoneShelfMotion.Pose(0, 0);
            }
        }

        private bool Turn(PhoneShelfState next, double now)
        {
            State = next;
            _since = now;
            return true;
        }
    }

    /// <summary>
    /// Where the phone's shelf stands at night, in metres from the axis of the small table (x to the right of the screen, z up
    /// the screen, heights from the table's top). Out: the place and the size Poyo gave it (messager-appel v2, T3 at x 202, y 619,
    /// 0.93). Folded: not under the table's axis but further from the night's camera, the table being far to its left: shelf and
    /// phone are then wholly behind the table's top and nobody sees them appear (v3: « on le voit apparaître c'est nul »).
    /// </summary>
    public static class PhoneShelfPlace
    {
        public const double TableRadius = 2.8;
        public const double TopThickness = 0.38;
        public const double ShelfRadius = 2.25;

        public const double OutX = 0.68, OutZ = 3.63, OutDrop = 0.44;
        public const double FoldedX = -2.1, FoldedZ = -0.5, FoldedDrop = 2.85;

        /// <summary>The phone on its shelf, once out: its middle, how much it is turned towards the camera, its size.</summary>
        public const double PhoneX = 0.1, PhoneZ = 0.62, PhoneYaw = -14;
        public const double PhoneHeight = 2.2, PhoneHalfWidth = 1.43, PhoneNear = 1.0, PhoneFar = 0.9;

        /// <summary>How far under the table's top the shelf's own top is.</summary>
        public static double Drop(double climb) => FoldedDrop + (OutDrop - FoldedDrop) * climb;

        /// <summary>The middle of the shelf: half a turn around the middle of the way.</summary>
        public static void Middle(double turn, out double x, out double z)
        {
            double pivotX = (OutX + FoldedX) / 2, pivotZ = (OutZ + FoldedZ) / 2;
            Turned(OutX - pivotX, OutZ - pivotZ, YawDegrees(turn), out x, out z);
            x += pivotX;
            z += pivotZ;
        }

        /// <summary>How much the shelf itself is turned (degrees, clockwise seen from above): upright once out.</summary>
        public static double YawDegrees(double turn) => -180 * (1 - turn);

        /// <summary>How close to the table's axis the phone comes, wherever the shelf is.</summary>
        public static double PhoneToAxis(double turn)
        {
            Middle(turn, out double x, out double z);
            double yaw = YawDegrees(turn), nearest = double.MaxValue;
            for (int i = 0; i <= 8; i++)
            {
                for (int j = 0; j <= 8; j++)
                {
                    Turned(-PhoneHalfWidth + PhoneHalfWidth * i / 4, -PhoneNear + (PhoneNear + PhoneFar) * j / 8, PhoneYaw, out double px, out double pz);
                    Turned(px + PhoneX, pz + PhoneZ, yaw, out px, out pz);
                    nearest = Math.Min(nearest, Math.Sqrt((x + px) * (x + px) + (z + pz) * (z + pz)));
                }
            }
            return nearest;
        }

        private static void Turned(double x, double z, double degrees, out double tx, out double tz)
        {
            double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
            tx = x * cos + z * sin;
            tz = -x * sin + z * cos;
        }
    }
}
