using System.Collections.Generic;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace UI.RoleBook
{
    /// <summary>What the book does when a vocabulary word of a page is hovered or clicked.</summary>
    public interface IRoleBookKeywordHost
    {
        void KeywordEntered(string entryId, VisualElement word);
        void KeywordLeft(string entryId);
        void KeywordClicked(string entryId);
    }

    /// <summary>
    /// A page text of the role book as flowing words (maquettes livre-personnages v1): each word is its own label, so
    /// the vocabulary words can be underlined, show their card on hover (M1) and open the vocabulary on a click (M2),
    /// and the corruption lotus sits right after « corrompu » (Wouh's list, point 11). The words come from
    /// <see cref="RoleBookText"/>; the text is already in the player's language.
    /// </summary>
    public static class RoleBookTextFlow
    {
        public const string FlowClass = "role-book-text";
        public const string WordClass = "role-book-text__word";
        public const string RunClass = "role-book-text__run";
        public const string KeywordClass = "role-book-text__keyword";
        public const string LotusClass = "role-book-text__lotus";
        private const string LineClass = "role-book-text__line";
        private const string ParagraphClass = "role-book-text__paragraph";
        private const string ItalicClass = "role-sheet__italic";
        private const float Space = 5f;

        public static VisualElement Build(string text, float fontSize, IRoleBookKeywordHost host, bool centered = false,
            bool italic = false, string skipEntryId = null)
        {
            var flow = new VisualElement();
            flow.AddToClassList(FlowClass);
            if (centered) flow.style.justifyContent = Justify.Center;

            List<BookWord> words = RoleBookText.Split(text, RoleBookGlossary.Entries, Loc.Language == GameLanguage.English, skipEntryId);
            foreach (BookWord word in words)
            {
                if (word.BreakBefore != BookBreak.None && flow.childCount > 0)
                {
                    var line = new VisualElement { pickingMode = PickingMode.Ignore };
                    line.AddToClassList(word.BreakBefore == BookBreak.Paragraph ? ParagraphClass : LineClass);
                    flow.Add(line);
                }

                var wordElement = new VisualElement { pickingMode = PickingMode.Ignore };
                wordElement.AddToClassList(WordClass);
                wordElement.style.marginRight = Space;
                foreach (BookSegment segment in word.Segments)
                {
                    var run = new Label(segment.Bold ? "<b>" + segment.Text + "</b>" : segment.Text) { enableRichText = segment.Bold };
                    run.AddToClassList(RunClass);
                    run.style.fontSize = fontSize;
                    if (segment.Italic || italic) run.AddToClassList(ItalicClass);
                    if (segment.GapBefore) run.style.marginLeft = Space;
                    run.pickingMode = PickingMode.Ignore;
                    if (segment.EntryId != null && host != null) MakeKeyword(run, segment.EntryId, host);
                    wordElement.Add(run);

                    if (segment.EndsKeyword && segment.EntryId == RoleBookGlossary.Corrupted)
                    {
                        var lotus = new VisualElement { pickingMode = PickingMode.Ignore };
                        lotus.AddToClassList(LotusClass);
                        lotus.style.width = Mathf.Round(fontSize * 1.3f);
                        lotus.style.height = Mathf.Round(fontSize * 1.3f);
                        wordElement.Add(lotus);
                    }
                }
                flow.Add(wordElement);
            }
            return flow;
        }

        private static void MakeKeyword(Label run, string entryId, IRoleBookKeywordHost host)
        {
            run.AddToClassList(KeywordClass);
            run.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
            run.pickingMode = PickingMode.Position;
            run.RegisterCallback<PointerEnterEvent>(_ => host.KeywordEntered(entryId, run));
            run.RegisterCallback<PointerLeaveEvent>(_ => host.KeywordLeft(entryId));
            run.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                host.KeywordClicked(entryId);
            });
        }
    }
}
