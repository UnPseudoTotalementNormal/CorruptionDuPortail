using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>One instant of the letter being written, in pixels of a 1600 x 900 screen (y down).</summary>
    public readonly struct LetterWritingFrame
    {
        /// <summary>0 = the envelope lies on the small table, 1 = it is before the player.</summary>
        public readonly double Front;
        /// <summary>0 = before the player, 1 = at the candle.</summary>
        public readonly double Candle;
        /// <summary>Middle of the envelope, once before the player.</summary>
        public readonly double EnvelopeY;
        /// <summary>The flap: 0 closed, a little over pi wide open (radians).</summary>
        public readonly double Flap;
        /// <summary>Top edge of the sheet.</summary>
        public readonly double SheetY;
        /// <summary>0 = the sheet is flat, 1 = folded in two over its text.</summary>
        public readonly double Fold;
        /// <summary>False while the closed envelope holds it.</summary>
        public readonly bool SheetSeen;
        /// <summary>The blur over the rest of the game.</summary>
        public readonly double Veil;
        /// <summary>« Envoyer » and the back.</summary>
        public readonly double Controls;

        public LetterWritingFrame(double front, double candle, double envelopeY, double flap, double sheetY, double fold, bool sheetSeen,
            double veil, double controls)
        {
            Front = front;
            Candle = candle;
            EnvelopeY = envelopeY;
            Flap = flap;
            SheetY = sheetY;
            Fold = fold;
            SheetSeen = sheetSeen;
            Veil = veil;
            Controls = controls;
        }
    }

    /// <summary>
    /// The anonymous letter as Poyo chose it on 2026-12-26 (maquettes message-anonyme v1, F1): the envelope comes from the small
    /// table and opens, the sheet comes out and unfolds before the player; sent, it folds over its text, slides back in, the
    /// envelope closes and leaves for the candle, where it burns (maquettes lettre-brule v1, A1). The sheet slides by itself
    /// on « Envoyer » (G1) or under the player's own hand (G2). Every number is the page's (v1-scene.js, FORME.F1).
    /// </summary>
    public static class LetterWritingTimeline
    {
        public const double ScreenWidth = 1600, ScreenHeight = 900;
        public const double MiddleX = 800, EnvelopeHeight = 390, SheetWidth = 620, SheetHeight = 450, SheetTop = 105;

        /// <summary>From the click on the envelope to the sheet ready to be written on.</summary>
        public const double OpenSeconds = 1.2;
        /// <summary>The sheet is all the way in: what the player's hand drives ends here.</summary>
        public const double SlideSeconds = 0.84;
        /// <summary>The envelope is closed and leaves.</summary>
        public const double LeaveSeconds = 1.16;
        /// <summary>It reaches the candle: the burning letter takes over.</summary>
        public const double CandleSeconds = 1.72;
        /// <summary>How far the sheet is pulled down to go all the way in.</summary>
        public const double PullPixels = 270;
        /// <summary>Let go past this share of the way, it goes in; before, it comes back.</summary>
        public const double PullEnough = 0.82;

        private const double WideOpen = 3.36, ShutAt = 1.12;
        private const double ArrivesY = 600, WritingY = 780, SendingY = 610;
        private const double InsideFromMiddle = -172; // top edge of the folded sheet once in, from the envelope's middle

        /// <summary><paramref name="t"/> seconds after the click on the envelope. Played backwards, the sheet is put away.</summary>
        public static LetterWritingFrame Opening(double t)
        {
            return new LetterWritingFrame(
                front: Smooth(t, 0, 0.52),
                candle: 0,
                envelopeY: Mix(ArrivesY, WritingY, Smooth(t, 0.70, 1.10)),
                flap: WideOpen * Smooth(t, 0.38, 0.66),
                sheetY: Mix(ArrivesY + InsideFromMiddle, SheetTop, 1 - Math.Pow(1 - Part(t, 0.60, 0.92), 3)),
                fold: 1 - Smooth(t, 0.82, 1.20),
                sheetSeen: t > 0.50,
                veil: Smooth(t, 0.15, 0.70),
                controls: Part(t, 1.0, 1.2));
        }

        public static LetterWritingFrame Writing => Opening(OpenSeconds);

        /// <summary><paramref name="t"/> seconds after the letter is sent.</summary>
        public static LetterWritingFrame Sending(double t)
        {
            double y = Mix(WritingY, SendingY, Smooth(t, 0.22, 0.62));
            return new LetterWritingFrame(
                front: 1,
                candle: Smooth(t, LeaveSeconds, CandleSeconds),
                envelopeY: y,
                flap: WideOpen * (1 - Smooth(t, 0.82, 1.10)),
                sheetY: Mix(SheetTop, y + InsideFromMiddle, Smooth(t, 0.46, SlideSeconds)),
                fold: Smooth(t, 0, 0.46),
                sheetSeen: t < ShutAt,
                veil: 1 - Smooth(t, 1.0, 1.6),
                controls: 1 - Part(t, 0, 0.2));
        }

        /// <summary>The same slide under the player's hand: 0 = untouched, 1 = all the way in.</summary>
        public static LetterWritingFrame Pulled(double share) => Sending(Clamp(share) * SlideSeconds);

        private static double Clamp(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
        private static double Part(double t, double from, double to) => Clamp((t - from) / (to - from));

        private static double Smooth(double t, double from, double to)
        {
            double k = Part(t, from, to);
            return k * k * (3 - 2 * k);
        }

        private static double Mix(double a, double b, double k) => a + (b - a) * k;
    }
}
