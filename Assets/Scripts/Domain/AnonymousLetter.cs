using System;
using System.Text;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// What an anonymous letter may hold (maquettes message-anonyme v1, « Sans question »): never blank (2 of the 52 real
    /// messages of the online games were), never longer than what travels to the other players, and typing stops when the
    /// sheet is full instead of a refusal nobody sees.
    /// </summary>
    public static class AnonymousLetter
    {
        /// <summary>Room for text in the FixedString512Bytes that carries it: 512 bytes less its length (2) and its end (1).</summary>
        public const int MaxBytes = 509;

        public static int BytesOf(string text) => string.IsNullOrEmpty(text) ? 0 : Encoding.UTF8.GetByteCount(text);

        /// <summary>Nothing to read: empty, spaces, line breaks.</summary>
        public static bool IsBlank(string text) => string.IsNullOrWhiteSpace(text);

        /// <summary>The text as it is sent: the line breaks and spaces left around it stay on the sheet.</summary>
        public static string ToSend(string text) => (text ?? string.Empty).Trim();

        /// <summary>
        /// What was just typed or pasted made the text too long: keeps what stands after the cursor and as much as possible
        /// before it. <paramref name="holds"/> says whether the sheet has room for a text (its bytes are checked here).
        /// </summary>
        /// <returns>The text kept and where the cursor stands in it.</returns>
        public static (string text, int cursor) Cut(string text, int cursor, Func<string, bool> holds)
        {
            text ??= string.Empty;
            cursor = Math.Max(0, Math.Min(cursor, text.Length));
            if (Holds(text, holds))
            {
                return (text, cursor);
            }
            string after = text.Substring(cursor);
            int least = 0, most = cursor; // `least` characters before the cursor hold (or nothing does), `most` do not
            while (most - least > 1)
            {
                int middle = (least + most) / 2;
                if (Holds(text.Substring(0, middle) + after, holds)) least = middle;
                else most = middle;
            }
            if (least > 0 && char.IsHighSurrogate(text[least - 1]))
            {
                least--; // never half of an emoji
            }
            string kept = text.Substring(0, least) + after;
            return Holds(kept, holds) ? (kept, least) : (string.Empty, 0);
        }

        private static bool Holds(string text, Func<string, bool> holds) => BytesOf(text) <= MaxBytes && (holds == null || holds(text));
    }
}
