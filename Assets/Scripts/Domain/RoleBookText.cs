using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CorruptionDuPortail.Domain
{
    /// <summary>A run of one word with one style; <see cref="EntryId"/> = the vocabulary word it is part of.</summary>
    public sealed class BookSegment
    {
        public string Text;
        public bool Italic;
        public bool Bold;
        /// <summary>The glossary entry this run belongs to, null for plain text.</summary>
        public string EntryId;
        /// <summary>Last run of its keyword (the corruption lotus goes after it).</summary>
        public bool EndsKeyword;
        /// <summary>A space precedes this run inside its word (French « : », « ; » glued to the word before).</summary>
        public bool GapBefore;
    }

    public enum BookBreak
    {
        None,
        Line,
        Paragraph
    }

    /// <summary>A word that never wraps inside itself: its runs, and the line break before it.</summary>
    public sealed class BookWord
    {
        public readonly List<BookSegment> Segments = new();
        public BookBreak BreakBefore;

        public string Plain => string.Concat(Segments.Select(s => (s.GapBefore ? " " : "") + s.Text));
    }

    /// <summary>
    /// Cuts a page text into words for the role book's flowing text (maquettes livre-personnages v1, M1 + M2): the
    /// words of the vocabulary become their own runs, so the page can underline them, show their card on hover and
    /// open the vocabulary on a click. Reads the rich text the game's texts carry (&lt;i&gt;, &lt;b&gt;; any other tag is
    /// dropped), line breaks (one = new line, two = new paragraph) and French spacing (« : » stays on its word's line).
    /// Decision only: the UI builds the labels.
    /// </summary>
    public static class RoleBookText
    {
        private const string GluedToPrevious = ":;!?»"; // loc-ok
        private const string GluedToNext = "«"; // loc-ok

        public static List<BookWord> Split(string text, IReadOnlyList<GlossaryEntry> entries, bool english, string skipEntryId = null)
        {
            var words = new List<BookWord>();
            if (string.IsNullOrEmpty(text)) return words;

            // 1. Plain text + style of each character.
            var plain = new StringBuilder();
            var italic = new List<bool>();
            var bold = new List<bool>();
            bool i = false, b = false;
            for (var c = 0; c < text.Length; c++)
            {
                char ch = text[c];
                if (ch == '\r') continue;
                if (ch == '<')
                {
                    int close = text.IndexOf('>', c);
                    if (close > c)
                    {
                        string tag = text.Substring(c + 1, close - c - 1).Trim().ToLowerInvariant();
                        if (tag == "i") i = true;
                        else if (tag == "/i") i = false;
                        else if (tag == "b") b = true;
                        else if (tag == "/b") b = false;
                        c = close;
                        continue;
                    }
                }
                plain.Append(ch);
                italic.Add(i);
                bold.Add(b);
            }

            // 2. Keywords: longest form first, whole words, no overlap.
            string source = plain.ToString();
            string lower = source.ToLowerInvariant();
            var keyword = new string[source.Length];
            var keywordEnd = new bool[source.Length];
            var forms = new List<(string form, string id)>();
            if (entries != null)
                foreach (GlossaryEntry entry in entries)
                    if (entry.Id != skipEntryId)
                        foreach (string form in entry.Forms(english))
                            forms.Add((form.ToLowerInvariant(), entry.Id));
            foreach ((string form, string id) in forms.OrderByDescending(f => f.form.Length))
            {
                for (int at = lower.IndexOf(form, System.StringComparison.Ordinal); at >= 0; at = lower.IndexOf(form, at + 1, System.StringComparison.Ordinal))
                {
                    int end = at + form.Length;
                    if (at > 0 && char.IsLetter(lower[at - 1])) continue;
                    if (end < lower.Length && char.IsLetter(lower[end])) continue;
                    var free = true;
                    for (int k = at; k < end && free; k++) free = keyword[k] == null;
                    if (!free) continue;
                    for (int k = at; k < end; k++) keyword[k] = id;
                    keywordEnd[end - 1] = true;
                }
            }

            // 3. Words and runs.
            BookWord word = null;
            BookSegment run = null;
            var newlines = 0;
            for (var c = 0; c < source.Length; c++)
            {
                char ch = source[c];
                if (char.IsWhiteSpace(ch))
                {
                    if (ch == '\n') newlines++;
                    word = null;
                    run = null;
                    continue;
                }
                if (word == null)
                {
                    word = new BookWord { BreakBefore = newlines >= 2 ? BookBreak.Paragraph : newlines == 1 ? BookBreak.Line : BookBreak.None };
                    newlines = 0;
                    words.Add(word);
                }
                if (run == null || run.Italic != italic[c] || run.Bold != bold[c] || run.EntryId != keyword[c] || (c > 0 && keywordEnd[c - 1]))
                {
                    run = new BookSegment { Text = "", Italic = italic[c], Bold = bold[c], EntryId = keyword[c] };
                    word.Segments.Add(run);
                }
                run.Text += ch;
                if (keywordEnd[c]) run.EndsKeyword = true;
            }

            return Glue(words);
        }

        // « Balise : » : the colon (and ; ! ? ») joins the word before, after a space; « opens on the word after it.
        private static List<BookWord> Glue(List<BookWord> words)
        {
            var glued = new List<BookWord>();
            BookWord opener = null;
            foreach (BookWord word in words)
            {
                string plain = word.Plain;
                if (word.BreakBefore == BookBreak.None && glued.Count > 0 && plain.Length > 0 && GluedToPrevious.IndexOf(plain[0]) >= 0 && !plain.Any(char.IsLetterOrDigit))
                {
                    word.Segments[0].GapBefore = true;
                    glued[glued.Count - 1].Segments.AddRange(word.Segments);
                    continue;
                }
                if (opener != null)
                {
                    word.Segments[0].GapBefore = true;
                    word.Segments.InsertRange(0, opener.Segments);
                    word.BreakBefore = opener.BreakBefore;
                    opener = null;
                }
                if (plain.Length > 0 && plain.All(ch => GluedToNext.IndexOf(ch) >= 0))
                {
                    opener = word;
                    continue;
                }
                glued.Add(word);
            }
            if (opener != null) glued.Add(opener);
            return glued;
        }
    }
}
