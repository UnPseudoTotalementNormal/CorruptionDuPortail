using System;
using Board;
using Characters;
using Extensions;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;

namespace UI.CardUI
{
    /// <summary>
    /// The mark over the local player's own card (T9: Wouh-style paw print, maquettes placeholders v1 U2). Always there
    /// but while the card itself goes elsewhere (deal, shuffle, flight, row put away), shown again once it has been still
    /// for <see cref="notMovingDurationNeeded"/>. The head turning by day and a card stirring under the pointer are not
    /// that (Poyo, 2026-12-26): see <see cref="CardOwnMotion"/>.
    /// </summary>
    public class MeIconCard : MonoBehaviour
    {
        [SerializeField] private Card card;
        [SerializeField] private CanvasGroup canvasGroup;

        [SerializeField] private float shownAlpha = 0.95f;
        [SerializeField] private float fadeDuration = 0.5f;
        [SerializeField] private float notMovingDurationNeeded = 0.5f;
        // A card moving slower than this (card units / s, degrees / s) is still: idle drift, float noise.
        [SerializeField] private float moveSpeedThreshold = 0.4f;
        [SerializeField] private float turnSpeedThreshold = 20f;
        // Nearer its place than this (card units, a card is 8.8 high; degrees), the card only stirs: the mark stays.
        [SerializeField] private float leaveDistance = 1.5f;
        [SerializeField] private float leaveAngle = 25f;

        private bool isShown;
        private bool isMe;
        private CardOwnMotion motion;

        /// <summary>Whether « Moi » stands over this card: what opens above the card goes above it (the marks' bubble).</summary>
        public bool StandsOver => isMe && isActiveAndEnabled;

        private void Awake()
        {
            if (canvasGroup != null) canvasGroup.alpha = 0;
            isShown = false;
            isMe = false;
            motion = new CardOwnMotion(moveSpeedThreshold, turnSpeedThreshold, notMovingDurationNeeded, leaveDistance, leaveAngle);
            card.onCardSetInfo += OnCardSetInfo;
        }

        private void Start()
        {
            // Story 12.2: read the character-query slice from the parent Card (pushed by BoardManager.AddNewCard)
            // instead of the CharacterManager façade — same precedent as CardCorruptedText reading card.GameInfoRevealer.
            // Assert localises a future regression of the AddNewCard→Card.Initialize push: the slice must be set
            // before this child's Start (the old global static read had no such ordering dependency).
            Assert.IsNotNull(card.CharacterQuery, "MeIconCard: card.CharacterQuery is null — Card.Initialize (BoardManager.AddNewCard) must run before the card child's Start.");
            card.CharacterQuery.onLocalIdentityChanged += UpdateIdentityVisibility;
            UpdateIdentityVisibility();
        }

        private void UpdateIdentityVisibility()
        {
            if (card.characterInfo == null) return;

            bool _wasMe = isMe;
            isMe = card.characterInfo.ownerClientId.Value == card.CharacterQuery.GetLocalClientId();
            if (isMe != _wasMe)
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.me-mark.owner", "card", card.characterInfo.ownerClientId.Value, "isMe", isMe);
            }

            if (!isMe)
            {
                TryHide("not-mine");
                return;
            }

            // A card just made mine waits to be still before showing, like after a move. The same card told again who it is
            // (a role learnt, a pseudo) keeps its mark.
            if (!_wasMe) motion.Restart(card.transform);
        }

        private void OnCardSetInfo(Character _character)
        {
            UpdateIdentityVisibility();
        }

        private void Update()
        {
            if (!isMe) return;

            if (motion.Step(card.transform, Time.deltaTime)) TryHide("card-leaves");
            else TryShow();
        }

        private void OnDestroy()
        {
            if (card != null && card.CharacterQuery != null)
            {
                card.CharacterQuery.onLocalIdentityChanged -= UpdateIdentityVisibility;
            }
            if (card != null)
            {
                card.onCardSetInfo -= OnCardSetInfo;
            }
        }

        private void TryHide(string _reason)
        {
            if (!isShown || canvasGroup == null)
            {
                return;
            }
            isShown = false;
            Diagnostics.Logs.GameLog.Info("ui", "ui.me-mark.hide", "reason", _reason);
            canvasGroup.DoHideGroup(fadeDuration);
        }

        private void TryShow()
        {
            if (isShown || canvasGroup == null)
            {
                return;
            }
            isShown = true;
            Diagnostics.Logs.GameLog.Info("ui", "ui.me-mark.show");
            canvasGroup.DoShowGroup(fadeDuration, false, false, shownAlpha);
        }
    }
}
