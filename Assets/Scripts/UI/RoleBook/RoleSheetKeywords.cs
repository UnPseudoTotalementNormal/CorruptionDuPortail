using System;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using Diagnostics.Logs;
using UnityEngine;
using UnityEngine.UIElements;

namespace UI.RoleBook
{
    /// <summary>
    /// The card of a vocabulary word (maquettes livre-personnages v1, M1): its term, its mark, its definition. One look
    /// for the book and the night's role sheet (maquettes mots-livre v1, S1: « comme dans le livre, si on modifie le
    /// livre ça modifie ici aussi »).
    /// </summary>
    public static class RoleBookKeywordCard
    {
        public const string CardClass = "role-book__keyword-card";
        public const float Width = 380f;
        public const float Gap = 10f;

        /// <summary>A new, hidden card: the parchment slip, laid out by RoleSheet.uss.</summary>
        public static VisualElement Create(string name)
        {
            var card = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            card.AddToClassList(CardClass);
            card.AddToClassList("role-sheet");
            card.AddToClassList("role-sheet__page");
            card.style.display = DisplayStyle.None;
            return card;
        }

        /// <summary>Writes the entry into the card (its words are not links: a card does not open another).</summary>
        public static void Fill(VisualElement card, GlossaryEntry entry)
        {
            card.Clear();
            var head = new VisualElement();
            head.AddToClassList("role-book__title-row");
            var term = new Label(Loc.Tr(entry.Term));
            term.AddToClassList("role-book__keyword-card-term");
            term.AddToClassList("role-sheet__sc");
            head.Add(term);
            var icon = new VisualElement();
            icon.AddToClassList("role-book__entry-icon");
            icon.AddToClassList("role-book__entry-icon--" + entry.Id);
            head.Add(icon);
            card.Add(head);
            card.Add(RoleBookTextFlow.Build(Loc.Tr(entry.Definition), 18f, null));
        }

        /// <summary>
        /// Where the card goes in <paramref name="layer"/> (local coordinates): on the left of <paramref name="anchor"/>
        /// when there is room (the night sheet on the right of the screen, maquettes mots-livre C2), else above the
        /// word, or under it near the top (the book's rule).
        /// </summary>
        public static Vector2 Place(VisualElement layer, Rect word, Rect? anchor, float cardHeight)
        {
            if (float.IsNaN(cardHeight)) cardHeight = 200f;
            float width = layer.resolvedStyle.width, height = layer.resolvedStyle.height;
            Vector2 topLeft = layer.WorldToLocal(word.position);
            float x, y;
            float anchorLeft = anchor.HasValue ? layer.WorldToLocal(anchor.Value.position).x : 0f;
            if (anchor.HasValue && anchorLeft - Gap - Width >= 10f)
            {
                x = anchorLeft - Gap - Width;
                y = topLeft.y - 24f;
            }
            else
            {
                x = Mathf.Clamp(topLeft.x - 40f, 20f, Mathf.Max(20f, width - Width - 20f));
                y = topLeft.y - cardHeight - Gap;
                if (y < 10f) y = topLeft.y + word.height + Gap;
            }
            y = Mathf.Clamp(y, 10f, Mathf.Max(10f, height - cardHeight - 10f));
            return new Vector2(x, y);
        }
    }

    /// <summary>
    /// The vocabulary words of an in-game role sheet (maquettes mots-livre v1, Poyo's vote: S1 red underlined ink like
    /// the book, C2 the word's card on hover and the book on a click, W1: the night sheet; the role overlay it also named
    /// is now the book itself). A click asks the book to open on the word (<see cref="BookWordRequested"/>, heard by
    /// <see cref="PauseRoleBookEntry"/>, which opens it during a game).
    /// </summary>
    public sealed class RoleSheetKeywords : IRoleBookKeywordHost
    {
        /// <summary>A word of a sheet was clicked: (entry id, sheet).</summary>
        public static event Action<string, string> BookWordRequested;

        private readonly VisualElement _layer;
        private readonly VisualElement _anchor;
        private readonly string _source;
        private readonly Func<bool> _active;
        private readonly VisualElement _card;
        private string _shown;

        /// <param name="layer">The full-screen root of the sheet's panel: the card goes there, over the sheet.</param>
        /// <param name="anchor">The sheet: the card sits on its left when there is room. Null: above the word.</param>
        /// <param name="source">The sheet's name in the logs.</param>
        /// <param name="active">False while the sheet is going away: no card then.</param>
        public RoleSheetKeywords(VisualElement layer, VisualElement anchor, string source, Func<bool> active = null)
        {
            _layer = layer;
            _anchor = anchor;
            _source = source;
            _active = active;
            _card = RoleBookKeywordCard.Create(source + "-keyword-card");
            _layer.Add(_card);
        }

        /// <summary>The sheet's text builder (RoleSheet.TextBuilder) with these words as links.</summary>
        public VisualElement Text(string text, float size, bool centered, bool italic) =>
            RoleBookTextFlow.Build(text, size, this, centered, italic);

        /// <summary>Takes the card away (the sheet closes, slides off, is rewritten).</summary>
        public void Hide()
        {
            _shown = null;
            _card.style.display = DisplayStyle.None;
        }

        void IRoleBookKeywordHost.KeywordEntered(string entryId, VisualElement word)
        {
            if (_active != null && !_active()) return;
            GlossaryEntry entry = RoleBookGlossary.Find(entryId);
            if (entry == null) return;
            if (_shown != entryId)
            {
                RoleBookKeywordCard.Fill(_card, entry);
                _shown = entryId;
                GameLog.Info("ui", "ui.sheetword.hover", "word", entryId, "sheet", _source);
            }
            _card.BringToFront();
            _card.style.display = DisplayStyle.Flex;
            _card.style.visibility = Visibility.Hidden; // placed once laid out, to know its height
            Rect bound = word.worldBound;
            Rect? anchor = _anchor != null ? _anchor.worldBound : (Rect?)null;
            _card.schedule.Execute(() =>
            {
                if (_shown == null) return;
                Vector2 at = RoleBookKeywordCard.Place(_layer, bound, anchor, _card.resolvedStyle.height);
                _card.style.left = at.x;
                _card.style.top = at.y;
                _card.style.visibility = Visibility.Visible;
            });
        }

        void IRoleBookKeywordHost.KeywordLeft(string entryId)
        {
            if (_shown == entryId) Hide();
        }

        void IRoleBookKeywordHost.KeywordClicked(string entryId)
        {
            Hide();
            bool heard = BookWordRequested != null;
            GameLog.Info("ui", "ui.sheetword.click", "word", entryId, "sheet", _source, "book", heard);
            if (!heard)
            {
                GameLog.Warn("ui", "ui.sheetword.refused", "word", entryId, "sheet", _source, "reason", "no-book");
                return;
            }
            BookWordRequested.Invoke(entryId, _source);
        }
    }
}
