using System;
using System.Text.RegularExpressions;

namespace CorruptionDuPortail.Domain
{
    /// <summary>How finely the picture is drawn, the finest first.</summary>
    public enum ImageQualityLevel
    {
        High,
        Normal,
        Light,
    }

    /// <summary>What the player picked in the options: the game chooses, or one level for good.</summary>
    public enum ImageQualityChoice
    {
        Automatic,
        High,
        Normal,
        Light,
    }

    /// <summary>
    /// Which level a graphics card gets when the game chooses (maquettes reglages-graphiques v1, P2, Poyo 2026-12-25). The
    /// bounds come from the testers' own games, three weeks of logs at today's settings: Intel UHD 9 images per second,
    /// Intel Arc in a laptop 35, GTX 960M (2 GB) 41, GTX 1650 (4 GB) 59, larger cards more than their screen shows.
    /// </summary>
    public static class ImageQualityRules
    {
        private const int HighFromMb = 5000;
        private const int NormalFromMb = 1500;

        // The Arc cards that are cards (A370M, A770, B580), not the graphics inside a processor (« Arc(TM) Graphics », « Arc 140V »).
        private static readonly Regex ArcCard = new(@"arc(\(tm\))?\s+(pro\s+)?[ab]\d{2,3}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // AMD graphics inside a processor: « Radeon(TM) Graphics », « Radeon 780M », « Vega 8 ».
        private static readonly Regex RadeonInside = new(@"radeon(\(tm\))?\s+(graphics|\d{3}m\b|(rx\s+)?vega\s+\d{1,2}\s+graphics)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The level of a card the first time it draws the game. Graphics inside a processor borrow the PC's memory,
        /// so their name counts, not the amount they announce.</summary>
        public static ImageQualityLevel ForCard(string card, int memoryMb)
        {
            card ??= "";
            if (card.IndexOf("intel", StringComparison.OrdinalIgnoreCase) >= 0 && !ArcCard.IsMatch(card))
            {
                return card.IndexOf("arc", StringComparison.OrdinalIgnoreCase) >= 0 ? ImageQualityLevel.Normal : ImageQualityLevel.Light;
            }
            if (RadeonInside.IsMatch(card) || card.IndexOf("apple", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ImageQualityLevel.Normal;
            }
            return memoryMb >= HighFromMb ? ImageQualityLevel.High : memoryMb >= NormalFromMb ? ImageQualityLevel.Normal : ImageQualityLevel.Light;
        }

        /// <summary>The level a choice gives, <paramref name="automatic"/> being what the game itself would take.</summary>
        public static ImageQualityLevel LevelOf(ImageQualityChoice choice, ImageQualityLevel automatic) => choice switch
        {
            ImageQualityChoice.High => ImageQualityLevel.High,
            ImageQualityChoice.Normal => ImageQualityLevel.Normal,
            ImageQualityChoice.Light => ImageQualityLevel.Light,
            _ => automatic,
        };

        /// <summary>The next choice of the options' line, round and round.</summary>
        public static ImageQualityChoice Next(ImageQualityChoice choice) =>
            (ImageQualityChoice)(((int)choice + 1) % Enum.GetValues(typeof(ImageQualityChoice)).Length);

        /// <summary>One level lighter (the lightest stays).</summary>
        public static ImageQualityLevel Lighter(ImageQualityLevel level) => level == ImageQualityLevel.High ? ImageQualityLevel.Normal : ImageQualityLevel.Light;
    }

    /// <summary>
    /// Says when a game is slow because of its picture: under <see cref="SlowFps"/> images per second for two windows in a
    /// row, the graphics card being what the image waits for. A slow processor or a screen at 30 Hz would not be helped by a
    /// lighter picture, so they do not count. Pure: fed with each frame's seconds.
    /// </summary>
    public sealed class SlowPictureWatch
    {
        public const double SlowFps = 45;
        public const double WindowSeconds = 5;
        public const int Windows = 2;
        /// <summary>A longer frame is a hitch (a phase coming up, a load), not a slow game.</summary>
        public const double LongestFrame = 0.25;
        /// <summary>The part of the frame the graphics card must take to be the culprit.</summary>
        public const double CardShare = 0.6;

        private double _seconds;
        private double _cardSeconds;
        private int _frames;
        private int _slowWindows;

        /// <summary>Images per second over the last full window.</summary>
        public double Fps { get; private set; }

        public void Restart()
        {
            _slowWindows = 0;
            ClearWindow();
        }

        /// <summary>One more frame. <paramref name="cardSeconds"/>: what the graphics card spent on it (0 when the system does not
        /// tell). True once, when the picture must be made lighter.</summary>
        public bool Step(double frameSeconds, double cardSeconds)
        {
            if (frameSeconds <= 0 || frameSeconds > LongestFrame)
            {
                return false;
            }
            _seconds += frameSeconds;
            _cardSeconds += Math.Min(cardSeconds, frameSeconds);
            _frames++;
            if (_seconds < WindowSeconds)
            {
                return false;
            }
            Fps = _frames / _seconds;
            bool _slow = Fps < SlowFps && _cardSeconds >= CardShare * _seconds;
            _slowWindows = _slow ? _slowWindows + 1 : 0;
            ClearWindow();
            if (_slowWindows < Windows)
            {
                return false;
            }
            _slowWindows = 0;
            return true;
        }

        private void ClearWindow()
        {
            _seconds = 0;
            _cardSeconds = 0;
            _frames = 0;
        }
    }
}
