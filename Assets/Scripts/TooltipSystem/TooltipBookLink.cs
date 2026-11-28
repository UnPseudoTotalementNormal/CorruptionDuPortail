using TMPro;
using UI.CatPaw;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TooltipSystem
{
    /// <summary>
    /// Makes a tooltip slip lead to the role book (maquettes livre-personnages v1, A2): on a keyword card whose word the
    /// book defines, a click opens the book on that word; on the bubble, a click on one of its linked words does the
    /// same. While the pointer rests on such a slip the bubble stays open (the pointer left its trigger to reach it).
    /// Added and set by <see cref="TooltipManager"/>; inert (and transparent to the pointer) when it leads nowhere.
    /// </summary>
    public class TooltipBookLink : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, ICursorHint
    {
        private TooltipManager _manager;
        private string _entryId;
        private TMP_Text _linkedText;

        /// <summary>A card: the book word it stands for. A bubble: its text, whose links are looked up on a click.</summary>
        internal void Set(TooltipManager manager, string entryId, TMP_Text linkedText)
        {
            _manager = manager;
            _entryId = entryId;
            _linkedText = linkedText;
        }

        internal bool Leads => _entryId != null || _linkedText != null;

        /// <summary>A keyword card that opens the book on its word (autoplay tour).</summary>
        public bool LeadsToWord => _entryId != null;

        public CursorHint CursorHint => _entryId != null ? CursorHint.Clickable : CursorHint.None;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_manager != null && Leads) _manager.BookLinkHovered(this, true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_manager != null) _manager.BookLinkHovered(this, false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_manager == null) return;
            if (_entryId != null)
            {
                _manager.BookLinkClicked(_entryId, "card");
                return;
            }
            if (_linkedText == null) return;
            int link = TMP_TextUtilities.FindIntersectingLink(_linkedText, eventData.position, null);
            _manager.BookLinkClicked(link >= 0 ? _manager.BookWordOfLink(_linkedText.textInfo.linkInfo[link].GetLinkID()) : null, "bubble");
        }

        private void OnDisable()
        {
            if (_manager != null) _manager.BookLinkHovered(this, false);
        }
    }
}
