using Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using GameLogic.GameStates;
using TMPro;
using UI;
using UnityEngine;
using UnityEngine.UI;

namespace Board.UI.VoteCanvas
{
    public class VoteCanvas : MonoBehaviour
    {
        private Card card;
        [SerializeField] private RectTransform rectTransform;
        private VoteState voteState;
        
        public CustomButton voteButton;
        public TMP_Text votesText;
        [Tooltip("The dark panel behind the vote line: only drawn with the vote button. Without it (by day) the words stand on the room, over their own light veil (DayRowShadows).")]
        [SerializeField] private Graphic panel;
        private const float PanelAlphaWithButton = 0.8f;
        
        public Vector2 moveDirection = Vector2.up;
        
        private int voteCount = 0;

        private bool isEliminatedOnVoteStart;
        private bool isChainedOnVoteStart;

        // The verdict (maquettes enchainement v5: A2, Poyo 2026-12-27): the votes that chain a player grow where they are,
        // the others step back.
        private const float VerdictScale = 2.1f;
        private const float VerdictSeconds = 0.65f;
        private const float VerdictOthersAlpha = 0.28f;
        private static readonly Color VerdictColour = new Color(0.965f, 0.839f, 0.588f);
        private Color restColour;
        // Grown (the verdict, a card under the pointer), the line reaches the card below it in the day's columns: it passes in
        // front instead of behind.
        private const int FrontOrder = 5;
        private Canvas canvas;
        private int restOrder;
        
        public event Action<Card> onVoteButtonClicked;
        
        private void Awake()
        {
            card = GetComponentInParent<Card>();
            restColour = votesText.color;
            canvas = GetComponent<Canvas>();
            restOrder = canvas != null ? canvas.sortingOrder : 0;
            DeactivateVoteCanvas();
        }

        public void SetVoteState(VoteState _voteState)
        {
            voteState = _voteState;
        }

        /// <summary>
        /// Shows the panel under the card. <paramref name="_withVoteButton"/> false (T23: by day the vote is cast on the
        /// cats, the cards are only to look at): the panel keeps its text ("A voté" / "N'a pas voté") but not its button.
        /// </summary>
        public void ActivateVoteCanvas(bool _withVoteButton = true)
        {
            ResetVerdict();
            isChainedOnVoteStart = card.characterInfo.isChained.Value;
            isEliminatedOnVoteStart = card.characterInfo.isEliminated.Value;
            voteButton.gameObject.SetActive(_withVoteButton);
            SetPanelShown(_withVoteButton);
            ShowCanvas();
            card.onCardHovered += OnCardHovered;
            card.onCardUnhovered += OnCardUnhovered;
            if (card.characterInfo.isEliminated.Value)
            {
                votesText.SetLoc("Éliminé");
                voteButton.GetComponentInChildren<TMP_Text>().SetLoc("Éliminé");
                return;
            }

            if (card.characterInfo.isChained.Value)
            {
                voteButton.GetComponentInChildren<TMP_Text>().SetLoc("Enchaîné");
            }
            else if (_withVoteButton)
            {
                voteButton.onButtonClicked += OnVoteButtonClicked;
            }
            
            if (voteState)
            {
                voteState.onVoteRefresh += OnVoteRefresh;
            }
        }

        public void DeactivateVoteCanvas()
        {
            HideCanvas();
            ResetVerdict();
            voteButton.gameObject.SetActive(true);
            SetPanelShown(false);
            card.onCardHovered -= OnCardHovered;
            card.onCardUnhovered -= OnCardUnhovered;
            voteButton.onButtonClicked -= OnVoteButtonClicked;
            if (voteState)
            {
                voteState.onVoteRefresh -= OnVoteRefresh;
            }
        }

        // Transparent rather than off: pointing at the vote line still points at the card.
        private void SetPanelShown(bool _shown)
        {
            if (panel == null) return;
            Color _colour = panel.color;
            _colour.a = _shown ? PanelAlphaWithButton : 0f;
            panel.color = _colour;
        }

        public void ResetVoteText()
        {
            if (card.characterInfo.isEliminated.Value)
            {
                return;
            }
            votesText.SetLoc("N'a pas voté");
        }
        
        public void ShowVoteCount(bool _useVoteStartValue)
        {
            if ((_useVoteStartValue && isEliminatedOnVoteStart) || (!_useVoteStartValue && card.characterInfo.isEliminated.Value))
            {
                votesText.SetLoc("Éliminé");
            }
            else if ((_useVoteStartValue && isChainedOnVoteStart) || (!_useVoteStartValue && card.characterInfo.isChained.Value))
            {
                votesText.SetLoc("Enchaîné");
            }
            else
            {
                votesText.SetLoc("Votes : {0}", voteCount);
            }
        }
        
        /// <summary>The vote is decided: this card's count is the one that chains its player, or steps back for it.</summary>
        public void ShowVerdict(bool _chains)
        {
            Color _to = _chains ? VerdictColour : restColour;
            _to.a = _chains ? restColour.a : restColour.a * VerdictOthersAlpha;
            DOTween.Kill(votesText);
            DOTween.To(() => votesText.color, _colour => votesText.color = _colour, _to, VerdictSeconds)
                .SetEase(Ease.InOutSine).SetTarget(votesText).SetLink(gameObject);
            if (_chains)
            {
                SetInFront(true);
                voteButton.gameObject.SetActive(false); // it waits behind the card, which is no longer in front of it
                votesText.transform.DOScale(VerdictScale, VerdictSeconds).SetEase(Ease.InOutSine).SetTarget(votesText).SetLink(gameObject);
            }
        }

        private void ResetVerdict()
        {
            if (votesText == null)
            {
                return;
            }
            DOTween.Kill(votesText);
            votesText.color = restColour;
            votesText.transform.localScale = Vector3.one;
            SetInFront(false);
        }

        private void SetInFront(bool _front)
        {
            if (canvas != null) canvas.sortingOrder = _front ? FrontOrder : restOrder;
        }

        private void OnVoteRefresh(Dictionary<ulong, List<ulong>> _votes)
        {
            if (_votes.TryGetValue(card.characterInfo.ownerClientId.Value, out var voters))
            {
                voteCount = voters.Count;
            }
            bool _hasVoted = _votes.Any(_vote => _vote.Value.Contains(card.characterInfo.ownerClientId.Value));
            votesText.SetLoc(_hasVoted ? "A voté" : "N'a pas voté"); // loc
        }
        
        private void OnVoteButtonClicked()
        {
            Diagnostics.Logs.GameLog.Guarded(() => Diagnostics.Logs.GameLog.Info("vote", "vote.card.click",
                "to", card != null && card.characterInfo != null ? (object)card.characterInfo.ownerClientId.Value : null));
            onVoteButtonClicked?.Invoke(card);
        }

        private void OnCardHovered(Card _card)
        {
            // The panel slides out to show the vote button. Without one (by day) only its text is out already: sliding
            // further pushed "A voté" behind the roles' cork under the cards' row (T38).
            if (!voteButton.gameObject.activeSelf)
            {
                SetInFront(true);
                return;
            }
            rectTransform.DOAnchorPos(Vector2.zero, 0.5f).SetEase(Ease.OutQuint).SetLink(gameObject);
        }

        private void OnCardUnhovered(Card _card)
        {
            SetInFront(false);
            rectTransform.DOAnchorPos(moveDirection * rectTransform.sizeDelta.y / 2f, 0.5f).SetEase(Ease.OutQuint).SetLink(gameObject);
        }
        
        public void ShowCanvas()
        {
            rectTransform.DOAnchorPos(moveDirection * rectTransform.sizeDelta.y / 2f, 0.5f).SetEase(Ease.OutQuint).SetLink(gameObject);
        }

        public void HideCanvas()
        {
            SetInFront(false); // it goes back behind its card
            rectTransform.DOAnchorPos(moveDirection * rectTransform.sizeDelta.y, 0.5f).SetEase(Ease.OutQuint).SetLink(gameObject);
        }
    }
}
