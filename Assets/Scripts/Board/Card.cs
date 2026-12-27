#region

using System;
using System.Collections.Generic;
using Board.CardComponents;
using Board.UI.VoteCanvas;
using Characters;
using Cysharp.Threading.Tasks;
using GameLogic;
using UI.Panel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using Diagnostics.Logs;

#endregion

namespace Board
{
    /// <summary>
    /// Main card class.
    /// Orchestrates the different components (visual, animation, sound) without containing their logic.
    /// </summary>
    public class Card : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
        global::UI.CatPaw.ICursorHint
    {
        [Header("Core References")]
        [SerializeField] private Canvas cardCanvas;
        [Tooltip("The card face (FrontCanvas, 630x880): what a bubble about this card sits beside. Not cardCanvas: the "
                 + "card root's rect is 0x0, a bubble anchored on it sat on the middle of the card.")]
        [SerializeField] private RectTransform faceRect;
        /// <summary>The card face's rect: what a bubble about this card sits beside (T9 marks bubble).</summary>
        public RectTransform FaceRect => faceRect;
        [field:SerializeField] public VoteCanvas voteCanvas { get; private set; }

        
        [Header("Card Components")]
        [field:SerializeField] public CardVisualComponents visualComponents { get; private set; }
        [SerializeReference, SerializeField] private ICardDisplay visualUpdater = new CardPlayerVisualUpdater();
        [SerializeReference, SerializeField] private ICardAnimation animationHandler = new CardPlayerAnimation();
        [SerializeField] private CardSoundHandler soundHandler;


        private PlaceCardSide placeCardSide = PlaceCardSide.Front;
        private bool isSubscribedToCharacter;
        public bool isPointerOver { get; private set; }
        private bool canShowBackInfo;
        
        private readonly CancellableTaskHandler showPseudoTaskHandler = new();

        public event Action<Character> onCardSetInfo;
        public event Action<Card> onCardClicked;
        public event Action<Card> onCardHovered;
        public event Action<Card> onCardUnhovered;
        public event Action onCardStartMoving
        {
            add => animationHandler.onCardStartMoving += value;
            remove => animationHandler.onCardStartMoving -= value;
        }
        
        public event Action onCardStopMoving
        {
            add => animationHandler.onCardStopMoving += value;
            remove => animationHandler.onCardStopMoving -= value;
        }

        [HideInInspector] public Character characterInfo;
        [HideInInspector] public Role roleInfo;

        // Story 7.2 lane B: pushed by BoardManager.AddNewCard (the sole creator). A card is
        // prefab-instantiated and its CharacterManager target is a scene object, so neither lane A
        // ([SerializeField] can't ref a scene object from a prefab) nor lane C (not NGO-spawned)
        // applies — the creator injects it, and the local-identity subscription is deferred from
        // Awake to Initialize so the dependency is available when it is used.
        // Story 9.1 (Epic 9 / D3): pure-read consumer, narrowed to the ICharacterQuery slice (lane B
        // takes the interface directly — the field is never serialized, so no concrete type is needed).
        private ICharacterQuery characterManager;
        // Story 7.3: GameInfoRevealer pushed by the same lane-B creator.
        private GameInfoRevealer gameInfoRevealer;
        // Story 7.4: child components on this card prefab (e.g. CardCorruptedText) read the revealer
        // from their parent Card instead of hub-hopping through GameManager.gameInfoRevealer.
        public GameInfoRevealer GameInfoRevealer => gameInfoRevealer;
        // Story 12.2: same precedent for the character-query slice — card children (MeIconCard, NoteRibbon)
        // read it from their parent Card instead of the CharacterManager façade.
        public ICharacterQuery CharacterQuery => characterManager;

        // Assumption: child IPanelOpen set is fixed at Awake (no panels instantiated/added to the card hierarchy at runtime).
        private IPanelOpen[] panelOpenComponents;

        #region Unity Lifecycle

        private void Awake()
        {
            if (visualUpdater != null && visualComponents != null)
            {
                visualUpdater.Initialize(visualComponents);
            }
            
            if (animationHandler != null && visualComponents != null)
            {
                animationHandler.Initialize(visualComponents);
            }
            
            SetCanShowBackInfo(true);
            SetPlaceSide(placeCardSide);
            if (characterInfo == null && visualUpdater != null)
            {
                visualUpdater.SetUnknown();
            }

            panelOpenComponents = GetComponentsInChildren<IPanelOpen>(true);
        }

        // Lane B injection point (BoardManager.AddNewCard). Carries the deferred local-identity
        // subscription that used to live in Awake on the manager instance facade.
        public void Initialize(ICharacterQuery _characterManager, GameInfoRevealer _gameInfoRevealer)
        {
            characterManager = _characterManager;
            gameInfoRevealer = _gameInfoRevealer;
            if (characterManager != null)
            {
                characterManager.onLocalIdentityChanged += OnLocalIdentityChanged;
            }
        }

        private void OnLocalIdentityChanged()
        {
            if (characterInfo == null) return;
            
            _ = ShowPseudoWithRevealedInfo(true);
        }

        private void Update()
        {
            if (animationHandler == null) return;
            
            animationHandler.Update();
            
            if (isPointerOver || !animationHandler.isCardZoomed)
            {
                return;
            }

            if (!CanUnZoomCard())
            {
                return;
            }
            
            animationHandler.OnUnHover(cardCanvas, soundHandler != null ? soundHandler.PlayUnhoverSound : null);
        }

        private void OnDestroy()
        {
            UnsubscribeFromCharacterEvents();
            if (characterManager != null)
            {
                characterManager.onLocalIdentityChanged -= OnLocalIdentityChanged;
            }
            showPseudoTaskHandler.Dispose();
        }

        #endregion

        #region Setup

        public void SetInfo(Character _character)
        {
            UnsubscribeFromCharacterEvents();
            characterInfo = _character;
            roleInfo = characterInfo.GetRole();
            visualUpdater.SetChained(characterInfo.isChained.Value, true);
            SubscribeToCharacterEvents();
            onCardSetInfo?.Invoke(_character);
        }
        
        /// <summary>
        /// Change the visual updater implementation at runtime.
        /// </summary>
        public void SetVisualUpdater(ICardDisplay _newVisualUpdater)
        {
            if (_newVisualUpdater == null)
            {
                Debug.LogError("Cannot set a null visual updater");
                return;
            }
            
            visualUpdater = _newVisualUpdater;
            
            if (visualComponents != null)
            {
                _newVisualUpdater.Initialize(visualComponents);
            }
            
            if (characterInfo != null)
            {
                visualUpdater.SetChained(characterInfo.isChained.Value, true);
                SetPlaceSide(placeCardSide);
            }
        }
        
        /// <summary>
        /// Change the animation handler implementation at runtime.
        /// </summary>
        public void SetAnimationHandler(ICardAnimation _newAnimationHandler)
        {
            if (_newAnimationHandler == null)
            {
                Debug.LogError("Cannot set a null animation handler");
                return;
            }
            
            animationHandler = _newAnimationHandler;
            
            if (visualComponents != null)
            {
                _newAnimationHandler.Initialize(visualComponents);
            }
        }

        public void SetPlaceSide(PlaceCardSide _placeSide)
        {
            placeCardSide = _placeSide;

            if (visualUpdater == null || visualComponents == null) return;
            
            if (placeCardSide == PlaceCardSide.Front)
            {
                visualUpdater.ShowFrontSideInfo(voteCanvas != null ? voteCanvas.transform : null, visualComponents.cardEffectsParent);
            }
            else if (canShowBackInfo)
            {
                visualUpdater.ShowBackSideInfo(voteCanvas != null ? voteCanvas.transform : null, visualComponents.cardEffectsParent);
            }
        }

        public void SetCanShowBackInfo(bool _shouldShowBackInfo)
        {
            canShowBackInfo = _shouldShowBackInfo;

            if (visualUpdater == null || visualComponents == null) return;

            if (!canShowBackInfo)
            {
                visualUpdater.ShowFrontSideInfo(voteCanvas != null ? voteCanvas.transform : null, visualComponents.cardEffectsParent);
            }
            
            if (canShowBackInfo && placeCardSide == PlaceCardSide.Back)
            {
                visualUpdater.ShowBackSideInfo(voteCanvas != null ? voteCanvas.transform : null, visualComponents.cardEffectsParent);
            }
        }

        #endregion

        #region Info Display

        // A card being rebuilt (chaining, a rejoin's table rebuild) can lose its visuals while a reveal is requested
        // (onLocalIdentityChanged fires at the rejoin) or awaited: every visual step checks they still exist.
        // True while the card shows a hidden role (pseudo only): the only state where a publicly known faction is drawn.
        private bool _showsHiddenRole;
        /// <summary>The card shows a player whose role is still hidden: its back faces up on the table.</summary>
        public bool ShowsHiddenRole => _showsHiddenRole;

        private bool VisualsAlive => this != null && visualComponents != null
                                     && visualComponents.cardImage != null && visualComponents.factionLogoImage != null;

        public async UniTask ShowPseudoWithRevealedInfo(bool _turnCard = false, bool _allowChangeSideInfo = true)
        {
            if (!VisualsAlive || characterInfo == null)
            {
                return;
            }
            var _cancellationToken = showPseudoTaskHandler.GetNewToken();
            
            try
            {
                bool _isRevealed = (int)gameInfoRevealer
                    .GetCharacterInfo(characterInfo.ownerClientId.Value).isRoleRevealed > 0;

                if (_isRevealed)
                {
                    await ShowRevealedCard(_turnCard, _cancellationToken);
                }
                else
                {
                    await ShowUnrevealedCard(_turnCard, _allowChangeSideInfo, _cancellationToken);
                }
            }
            catch (OperationCanceledException) { }
        }

        public void CancelShowPseudoWithRevealedInfo()
        {
            showPseudoTaskHandler.Cancel();
        }

        public async UniTask ShowRoleWithRevealedInfo()
        {
            visualUpdater.SetPseudo("");
            _pseudoVisible = false;

            bool _isRevealed = (int)gameInfoRevealer
                .GetCharacterInfo(characterInfo.ownerClientId.Value).isRoleRevealed > 0;

            if (_isRevealed)
            {
                visualUpdater.SetPseudo(characterInfo.GetOwnerPseudo());
                _pseudoVisible = true;
            }

            visualUpdater.SetRoleText(roleInfo.roleName.ToString());
            await visualUpdater.SetRolePortrait(roleInfo);
        }

        public async UniTask ShowRoleOnly()
        {
            visualUpdater.SetPseudo("");
            _pseudoVisible = false;
            visualUpdater.SetRoleText(roleInfo.roleName.ToString());
            await visualUpdater.SetRolePortrait(roleInfo);
        }

        public async UniTask ShowPseudoWithRole()
        {
            visualUpdater.SetPseudo(characterInfo.GetOwnerPseudo());
            _pseudoVisible = true;
            visualUpdater.SetRoleText(roleInfo.roleName.ToString());
            await visualUpdater.SetRolePortrait(roleInfo);
        }

        public void ShowPseudoOnly()
        {
            visualUpdater.SetUnknownWithPseudo(characterInfo.GetOwnerPseudo());
            _pseudoVisible = true;
            _showsHiddenRole = true;
            ApplyKnownFaction();
        }

        public void SetUnknownCard()
        {
            visualUpdater.SetUnknown();
            _pseudoVisible = false;
        }

        // NET-03: whether the card currently displays its owner's pseudo. A roster change (pseudo arrived late,
        // rename, owner left) re-applies ONLY the text in that case — no flip, no tween, no sound.
        private bool _pseudoVisible;

        private void OnOwnerPseudoChanged()
        {
            if (!_pseudoVisible || characterInfo == null || visualUpdater == null)
            {
                return;
            }
            visualUpdater.SetPseudo(characterInfo.GetOwnerPseudo());
        }

        #endregion

        #region Chains

        /// <summary>Its player's chaining is about to be shown: the 3D chains wait for <see cref="WindChains"/>.</summary>
        public void HoldChains()
        {
            if (visualComponents != null) visualComponents.cardChains.Hold();
        }

        /// <summary>The chains wind round the card, from now.</summary>
        public void WindChains()
        {
            if (visualComponents != null) visualComponents.cardChains.Wind();
        }

        /// <summary>The moment is over, even cut short: the card has its chains.</summary>
        public void FinishChains()
        {
            if (visualComponents != null) visualComponents.cardChains.Finish();
        }

        #endregion

        #region Card Flip

        public async UniTask ShowBackSide(bool _isInstant = false)
        {
            await animationHandler.FlipToBack(_isInstant, soundHandler.PlayFlipSound);
        }

        public async UniTask ShowFrontSide(bool _isInstant = false)
        {
            await animationHandler.FlipToFront(_isInstant, soundHandler.PlayUnflipSound);
        }

        #endregion

        #region Pointer Event Handlers

        /// <summary>
        /// The cat paw over a card: while a picker is open, claws on the cards it offers and the cross on the others;
        /// otherwise claws only when something listens to card clicks (the portal's pick), else the resting paw (a card
        /// is voted through its own button).
        /// </summary>
        public global::UI.CatPaw.CursorHint CursorHint
        {
            get
            {
                global::UI.BoardUI.CardPickerManager _picker = global::UI.BoardUI.CardPickerManager.instance;
                if (_picker != null && _picker.IsPickerActive)
                {
                    return _picker.IsCardPickable(this) ? global::UI.CatPaw.CursorHint.Clickable : global::UI.CatPaw.CursorHint.Refused;
                }
                return clickListened != null && clickListened()
                    ? global::UI.CatPaw.CursorHint.Clickable : global::UI.CatPaw.CursorHint.None;
            }
        }

        // Pushed by its creator (BoardManager.AddNewCard, lane B like Initialize): whether a card click is awaited.
        private Func<bool> clickListened;

        public void SetClickListenedQuery(Func<bool> _query) => clickListened = _query;

        /// <summary>
        /// Set on the role picker's fan cards (maquettes eventail-roles v2, Z1): the pointer events the EventSystem sends
        /// them are ignored, because the card drawn under the pointer is not always the one hovered (a hovered card
        /// rises over its neighbours). The picker decides from where the cards rest and calls <see cref="DriveHover"/>
        /// and <see cref="DriveClick"/>.
        /// </summary>
        public bool pointerDrivenByPicker { get; set; }

        public void OnPointerClick(PointerEventData _eventData)
        {
            if (!pointerDrivenByPicker)
            {
                DriveClick();
            }
        }

        public void OnPointerEnter(PointerEventData _eventData)
        {
            if (!pointerDrivenByPicker)
            {
                DriveHover(true);
            }
        }

        public void OnPointerExit(PointerEventData _eventData)
        {
            if (!pointerDrivenByPicker)
            {
                DriveHover(false);
            }
        }

        /// <summary>A click on the card (pointer event, or the role picker that drives its fan).</summary>
        public void DriveClick()
        {
            GameLog.Info("ui", "card.click", "seat", characterInfo != null ? (object)characterInfo.ownerClientId.Value : null);
            onCardClicked?.Invoke(this);
            animationHandler.OnClick();
            soundHandler.PlayClickSound();
        }

        /// <summary>The pointer coming onto (<paramref name="_hovered"/>) or leaving the card (pointer event, or the role
        /// picker that drives its fan).</summary>
        public void DriveHover(bool _hovered)
        {
            if (_hovered)
            {
                onCardHovered?.Invoke(this);
                animationHandler.OnHover(cardCanvas, soundHandler.PlayHoverSound);
                isPointerOver = true;
                return;
            }

            onCardUnhovered?.Invoke(this);
            
            if (CanUnZoomCard())
            {
                animationHandler.OnUnHover(cardCanvas, soundHandler.PlayUnhoverSound);
            }
            
            isPointerOver = false;
        }

        #endregion

        #region Character Events

        private void SubscribeToCharacterEvents()
        {
            if (characterInfo == null || isSubscribedToCharacter) return;
            
            characterInfo.onRoleUpdated += OnRoleUpdated;
            characterInfo.isChained.OnValueChanged += OnChainedChanged;
            characterInfo.isKnownChosen.OnValueChanged += OnKnownChosenChanged;
            characterInfo.onOwnerPseudoChanged += OnOwnerPseudoChanged;
            isSubscribedToCharacter = true;
        }

        private void UnsubscribeFromCharacterEvents()
        {
            if (characterInfo == null || !isSubscribedToCharacter) return;
            
            characterInfo.onRoleUpdated -= OnRoleUpdated;
            characterInfo.isChained.OnValueChanged -= OnChainedChanged;
            characterInfo.isKnownChosen.OnValueChanged -= OnKnownChosenChanged;
            characterInfo.onOwnerPseudoChanged -= OnOwnerPseudoChanged;
            isSubscribedToCharacter = false;
        }

        private void OnRoleUpdated()
        {
            roleInfo = characterInfo.GetRole();
        }

        private void OnChainedChanged(bool _previous, bool _current)
        {
            visualUpdater.SetChained(_current, false);
        }

        private void OnKnownChosenChanged(bool _previous, bool _current)
        {
            Diagnostics.Logs.GameLog.Info("board", "card.elu_logo", "player", characterInfo.ownerClientId.Value,
                "known", _current, "roleHidden", _showsHiddenRole);
            if (_showsHiddenRole && VisualsAlive) ApplyKnownFaction();
        }

        // A hidden card whose faction everyone learnt (Dr Gloubi's public heal) shows the Élu logo in its faction corner.
        private void ApplyKnownFaction()
        {
            if (characterInfo == null || !VisualsAlive) return;
            visualUpdater.SetKnownFaction(characterInfo.isKnownChosen.Value ? FactionType.chosen : FactionType.unknown);
        }

        #endregion

        private bool CanUnZoomCard()
        {
            if (!animationHandler.CanUnZoom())
            {
                return false;
            }

            for (int _i = 0; _i < panelOpenComponents.Length; _i++)
            {
                if (panelOpenComponents[_i].isPanelOpen)
                {
                    return false;
                }
            }

            return true;
        }

        private async UniTask ShowRevealedCard(bool _turnCard, System.Threading.CancellationToken _cancellationToken)
        {
            SetPlaceSide(PlaceCardSide.Front);
            
            if (_turnCard)
            {
                await ShowBackSide().AttachExternalCancellation(_cancellationToken);
            }
            if (!VisualsAlive)
            {
                return;
            }

            visualUpdater.SetPseudo(characterInfo.GetOwnerPseudo());
            _pseudoVisible = true;
            _showsHiddenRole = false;
            visualUpdater.SetRoleText(roleInfo.roleName.ToString());
            visualUpdater.SetFaction(roleInfo.factionType);
            await visualUpdater.SetRolePortrait(roleInfo).AttachExternalCancellation(_cancellationToken);

            if (_turnCard && VisualsAlive)
            {
                await ShowFrontSide().AttachExternalCancellation(_cancellationToken);
            }
        }

        private async UniTask ShowUnrevealedCard(bool _turnCard, bool _allowChangeSideInfo, System.Threading.CancellationToken _cancellationToken)
        {
            if (_allowChangeSideInfo)
            {
                SetPlaceSide(PlaceCardSide.Back);
            }
            
            visualUpdater.SetUnknownWithPseudo(characterInfo.GetOwnerPseudo());
            _pseudoVisible = true;
            _showsHiddenRole = true;
            ApplyKnownFaction();
            visualUpdater.SetRoleText("");
            
            if (_turnCard)
            {
                await ShowBackSide().AttachExternalCancellation(_cancellationToken);
            }
        }

        public enum PlaceCardSide
        {
            Front, // used when the role is discovered
            Back   // used when the role is not discovered
        }
    }
}
