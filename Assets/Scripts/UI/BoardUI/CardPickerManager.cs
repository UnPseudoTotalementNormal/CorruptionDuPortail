using Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using Board;
using Board.CardComponents;
using Characters;
using DG.Tweening;
using Extensions;
using FocusSystem;
using GameLogic.Validation;
using TMPro;
using TooltipSystem;
using TransformComposition;
using UI.BoardUI.Selection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using static Characters.Powers.Target.TargetUtils;

namespace UI.BoardUI
{
    public class CardPickerManager : MonoBehaviour
    {
        public static CardPickerManager instance;

        public event Action<Character> onCharacterSelected;
        public event Action<Role> onRoleSelected;
        public event Action onPickerCanceled;
        /// <summary>The player asked for the back (right click, Backspace, the key hint); the string says which.</summary>
        public event Action<string> onBackRequested;

        // Story 12.2 lane A: BoardManager + CharacterManager + FocusManager scene-wired, clearing the §4d Board
        // and §4f Focus survivors. SceneWiringGuard is the wiring control.
        [Header("Injected dependencies (Story 12.2 lane A)")]
        [SerializeField] private BoardManager boardManager;
        [SerializeField] private CharacterManager characterManager;
        [SerializeField] private FocusManager focusManager;

        [Header("Role picker settings")]
        [SerializeField] private float rolePickerCardSpacingAngle = 5f;
        [SerializeField] private float rolePickerCardSpacing = 1f;
        [SerializeField] private float rolePickerCardHeightOffset = -0.1f;
        [SerializeField] private Vector3 rolePickerSpawnOffset;
        [Tooltip("Centre de l'éventail ; sa rotation le tourne face à la caméra de nuit (78 degrés, maquettes camera-nuit v1).")]
        [SerializeField] private Transform rolePickerCenter;
        // Fan that fits every role on screen (maquettes eventail-roles v1, A1); the hovered card rises along its slant, the
        // others never move, and the cards' places at rest decide which one the pointer is on (v2, H2 + Z1).
        [Tooltip("Largeur max de l'éventail, du centre de la première carte au centre de la dernière : au-delà, les cartes se resserrent.")]
        [SerializeField] private float rolePickerMaxSpan = 24f;
        [Tooltip("Largeur max de l'éventail quand une carte est épinglée à droite (le joueur visé) : il reste à sa gauche.")]
        [SerializeField] private float rolePickerPinnedMaxSpan = 19f;
        [Tooltip("Rotation max entre la première et la dernière carte (degrés).")]
        [SerializeField] private float rolePickerMaxTotalAngle = 36f;
        [Tooltip("De combien les cartes du bord descendent à l'écran.")]
        [SerializeField] private float rolePickerEdgeDrop = 2f;
        [Tooltip("Largeur d'une carte de rôle dans l'éventail.")]
        [SerializeField] private float rolePickerCardWidth = 6.3f;
        [Tooltip("Hauteur d'une carte de rôle dans l'éventail.")]
        [SerializeField] private float rolePickerCardHeight = 8.8f;
        [Tooltip("Taille à l'écran de la carte survolée, par rapport à la même carte au repos (maquette H2 : 1,22). Son propre survol (CardRoleAnimation) est compris.")]
        [SerializeField] private float rolePickerHoverSize = 1.22f;
        [Tooltip("De combien la carte survolée monte à l'écran le long de sa pente, son propre survol compris (il en fait CardRoleAnimation.HOVER_LIFT).")]
        [SerializeField] private float rolePickerHoverRise = 4f;
        [Tooltip("De combien la carte survolée passe au-dessus de la plus haute des autres, vers la caméra.")]
        [SerializeField] private float rolePickerHoverRaise = 0.3f;
        [Tooltip("Décalage de l'éventail quand une carte est épinglée à droite (joueur visé).")]
        [SerializeField] private float rolePickerPinnedOffsetX = -3f;
        [Tooltip("Ce que la carte survolée laisse libre avant le bord de l'écran et avant la carte épinglée, en part de la largeur de l'écran.")]
        [SerializeField] private float rolePickerHoverMargin = 0.01f;

        [Header("Instruction UI")]
        [SerializeField] private CanvasGroup instructionCanvasGroup;
        [SerializeField] private RectTransform instructionParent;
        [SerializeField] private TMP_Text instructionTitle;
        [SerializeField] private TMP_Text instructionDescription;
        [SerializeField] private string instructionRoleTitle;
        [SerializeField] private string instructionPlayerTitle;
        [SerializeField] private RectTransform instructionRoleSelectionPosition;
        [SerializeField] private RectTransform instructionPlayerSelectionPosition;

        [Header("Character picker settings")]
        [Tooltip("De combien les cartes sélectionnables se soulèvent ; elles se redressent en même temps face au joueur, comme l'éventail.")]
        [SerializeField] private float characterPickerLiftHeight = 0.15f;

        [Header("Pinned Card Settings")]
        [Tooltip("Transform définissant la position, rotation et échelle de la carte épinglée à droite.")]
        [SerializeField] private Transform pinnedCardRightAnchor;

        [Header("Around the cards")]
        [Tooltip("The light of the cards of a choice, and what sets off the one aimed at (maquettes ecrans-choix v3).")]
        [SerializeField] private PickerStage stage;
        [Tooltip("CanvasGroup du FrostCanvas (voile qui assombrit la pièce, rendu par FrostCamera).")]
        [SerializeField] private CanvasGroup frostCanvasGroup;

        // Layers de composition (TransformCompositor), pas des layers Unity.
        private const string CHARACTER_PICKER_LAYER = "CharacterPicker";
        private const string ROLE_PICKER_LAYER = "RolePicker";
        // Layer Unity rendu par AboveBlurCamera (au-dessus du voile flou).
        private const string ABOVE_BLUR_LAYER = "AboveBlur";
        private const float TWEEN_DURATION = 0.5f;
        private const float INSTRUCTION_FADE_DURATION = 0.25f;
        private const float FAN_HOVER_TWEEN_DURATION = 0.3f;
        // How long the chosen role stays on the card of the player it was guessed for.
        private const float CHOSEN_HOLD = 0.55f;
        // Where it lies on that card: a little askew and above, so the player's card still shows under it.
        private static readonly Vector3 ChosenOnPinned = new(0.12f, 0.8f, -0.7f);
        private static readonly Quaternion ChosenOnPinnedTurn = Quaternion.Euler(0f, -4f, 0f);
        // A card turned over, as its Flip layer leaves it on the table.
        private static readonly Quaternion BackSideUp = Quaternion.Euler(0f, 0f, -180f);

        private readonly List<Card> spawnedRoleCards = new();
        private readonly Dictionary<Card, Action<Card>> cardClickHandlers = new();
        private readonly List<Card> liftedCharacterCards = new();
        private readonly Dictionary<Card, int> liftedCharacterOriginalLayers = new();
        private readonly List<Card> raisedTableCards = new();
        private readonly List<Action<Role>> subscribedRoleCallbacks = new();
        private readonly List<Action<Character>> subscribedCharacterCallbacks = new();
        private bool isPickerActive;
        private bool backAvailable;
        private Card currentPinnedCardInstance;
        // Set while a chosen role closes the picker: that card goes onto the player's one.
        private Card chosenRoleCard;
        // The chosen role and the player's card, still on screen after the choice: the next picker removes them at once.
        private readonly List<GameObject> leavingCards = new();
        private Card hoveredRoleCard;
        private Vector3 rolePickerFanCenter;
        // Z1: the fan at rest (where each card is looked for under the pointer), the last pointer position read, the
        // card the button went down on.
        private RoleFanLayout.Slot[] fanRestSlots = Array.Empty<RoleFanLayout.Slot>();
        private Vector2 lastFanPointer = new(float.NaN, float.NaN);
        private Card fanPressedCard;
        // Where the pointer came onto the hovered card, or its lowest point since (in that card's plane at rest): going up
        // from there onto the risen card keeps it. Null when the hover was not set by the mouse.
        private Vector2? fanClimbFrom;
        private bool fanClimbLogged;
        private readonly List<RaycastResult> fanRaycastResults = new();

        /// <summary>What the last pointer reading found under the pointer (autoplay journal when a hover is lost).</summary>
        public string LastFanProbe { get; private set; } = "none";

        // Read-only view of the live picker for autoplay captures / diagnostics — no behaviour change.
        public bool IsPickerActive => isPickerActive;

        /// <summary>Whether the open picker offers this card (the cat paw shows the cross on the others).</summary>
        public bool IsCardPickable(Card _card) => isPickerActive && _card != null && cardClickHandlers.ContainsKey(_card);
        /// <summary>The sentence of the open choice, as shown (autoplay: which choice to film).</summary>
        public string Sentence => isPickerActive && instructionDescription ? instructionDescription.text : null;
        public bool IsRolePicker => isPickerActive && spawnedRoleCards.Count > 0;
        public IReadOnlyCollection<Card> PickableCards => cardClickHandlers.Keys;
        /// <summary>The role picker's cards, left to right in the fan (autoplay's hover tour).</summary>
        public IReadOnlyList<Card> FanCards => spawnedRoleCards;
        /// <summary>The fan card laid out as hovered (grown, straight), null when none.</summary>
        public Card HoveredFanCard => hoveredRoleCard;
        public IReadOnlyList<Card> LiftedCharacterCards => liftedCharacterCards;
        public float FrostAlpha => frostCanvasGroup ? frostCanvasGroup.alpha : -1f;
        /// <summary>A card is pinned on the right (the second step of a choice: the player already chosen).</summary>
        public bool HasPinnedCard => isPickerActive && currentPinnedCardInstance != null;
        /// <summary>The pinned card shows its back: that player's role is still hidden.</summary>
        public bool PinnedCardIsBackUp { get; private set; }
        /// <summary>The open step offers the back (maquettes bouton-retour v1 A1: its key hint shows).</summary>
        public bool BackAvailable => isPickerActive && backAvailable;

        /// <summary>Set by the selection flow once a step is shown: whether this step has a back.</summary>
        public void SetBackAvailable(bool _available) => backAvailable = _available;

        /// <summary>The back, asked by an input or the key hint's click. Refused (logged) under the pause menu or where
        /// the step has none.</summary>
        public void RequestBack(string _source)
        {
            if (!isPickerActive)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.back.refused", "source", _source, "reason", "no-picker");
                return;
            }
            if (UI.KeyHints.PauseMenuInput.GamePaused)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.back.refused", "source", _source, "reason", "paused");
                return;
            }
            if (!backAvailable)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.back.refused", "source", _source, "reason", "not-allowed-here");
                return;
            }
            onBackRequested?.Invoke(_source);
        }

        // Right click or Backspace while a picker is open (maquettes bouton-retour v1: « Sans question »). Backspace is
        // left to a text field being typed in (the chat, the notes).
        private void ReadBackInput()
        {
            Mouse _mouse = Mouse.current;
            Keyboard _keyboard = Keyboard.current;
            if (_mouse != null && _mouse.rightButton.wasPressedThisFrame)
            {
                RequestBack("right-click");
            }
            else if (_keyboard != null && _keyboard.backspaceKey.wasPressedThisFrame && !Presentation.DayScreenRows.IsTyping())
            {
                RequestBack("backspace");
            }
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
        }

        private void OnDisable()
        {
            if (isPickerActive) Diagnostics.Logs.GameLog.Info("picker", "picker.cancel", "reason", "disabled");
            CancelPicker(_invokeCanceled: false, _instantCharacterReset: true);
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        [ContextMenu("ShowRolePicker")]
        public void TestRolePicker()
        {
            Validator<(ulong targetId, TargetType targetType)> _validator = new();
            _validator.AddRule(_ctx => _ctx.targetType == TargetType.Role);
            ShowRolePicker(_validator, _role => Debug.Log("Selected role: " + _role.roleName));
        }

        [ContextMenu("ShowCharacterPicker")]
        public void TestCharacterPicker()
        {
            Validator<(ulong targetId, TargetType targetType)> _validator = new();
            _validator.AddRule(_ctx => _ctx.targetType == TargetType.Character);
            ShowCharacterPicker(_validator, _c => Debug.Log("Selected character: " + _c.ownerClientId.Value));
        }

        public void ShowRolePicker(Validator<(ulong targetId, TargetType targetType)> _validator, Action<Role> _callback,
            string _description = null, SelectionFlowOptions _options = null)
        {
            CancelPicker(_invokeCanceled: false, _instantCharacterReset: true);

            List<Character> _validRoles = GetValidRoleCandidates(_validator);
            if (_validRoles.Count == 0)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.empty", "type", "role", "reason", "no-valid-target");
                onPickerCanceled?.Invoke();
                return;
            }

            isPickerActive = true;
            ShowInstructionPanel(PickerType.Role, _description, _options?.stepDescriptionArgs);
            SetupPinnedCard(_options);

            if (_callback != null)
            {
                onRoleSelected += _callback;
                subscribedRoleCallbacks.Add(_callback);
            }

            Vector3 _centerLocal = rolePickerCenter ? rolePickerCenter.localPosition : Vector3.zero;
            // A card pinned on the right (the targeted player) pushes the fan to the left so they do not overlap.
            rolePickerFanCenter = _centerLocal + (currentPinnedCardInstance ? new Vector3(rolePickerPinnedOffsetX, 0f, 0f) : Vector3.zero);
            hoveredRoleCard = null;

            for (int _i = 0; _i < _validRoles.Count; _i++)
            {
                Character _validRole = _validRoles[_i];
                Card _card = boardManager.AddNewCard(_validRole, false);
                if (!_card)
                {
                    continue;
                }
                spawnedRoleCards.Add(_card);
                _card.pointerDrivenByPicker = true;
                _card.gameObject.SetLayerRecursively(ABOVE_BLUR_LAYER);

                _card.SetAnimationHandler(new CardRoleAnimation());
                _card.SetVisualUpdater(new CardRoleVisualUpdater());
                HidePlayerIdentity(_card);
                stage.Add(_card);

                TransformCompositorComponent _compositor = _card.GetTransformCompositor();
                if (_compositor == null)
                {
                    continue;
                }

                TransformLayer _layer = _compositor.GetLayer(ROLE_PICKER_LAYER);
                _layer.DOKill();
                _layer.localPosition = FanFrame.Place(_centerLocal + rolePickerSpawnOffset);
                _layer.localRotation = FanFrame.Turn(0f);

                Role _capturedRole = _card.roleInfo;
                Action<Card> _clickHandler = _ => OnRoleSelectedInternal(_capturedRole);
                _card.onCardClicked += _clickHandler;
                _card.onCardHovered += OnRoleCardHovered;
                _card.onCardUnhovered += OnRoleCardUnhovered;
                cardClickHandlers[_card] = _clickHandler;
            }

            fanRestSlots = RoleFanLayout.Compute(spawnedRoleCards.Count, -1, rolePickerFanCenter, FanSettings());
            lastFanPointer = new Vector2(float.NaN, float.NaN);
            fanPressedCard = null;
            fanClimbFrom = null;
            LayoutRoleFan(TWEEN_DURATION);

            if (cardClickHandlers.Count == 0)
            {
                Diagnostics.Logs.GameLog.Warn("picker", "picker.empty", "type", "role", "reason", "no-card-spawned", "candidates", _validRoles.Count);
                CancelPicker(_invokeCanceled: false, _instantCharacterReset: true);
                onPickerCanceled?.Invoke();
                return;
            }
            Diagnostics.Logs.GameLog.Info("picker", "picker.open", "type", "role", "candidates", cardClickHandlers.Count,
                "step", RoleFanLayout.Step(spawnedRoleCards.Count, FanSettings()), "pinned", currentPinnedCardInstance != null);
        }

        // The fan turned to the night camera: everything of RoleFanLayout goes through it, both ways.
        private RoleFanFrame FanFrame => rolePickerCenter
            ? new RoleFanFrame(rolePickerCenter.localPosition, rolePickerCenter.localRotation)
            : new RoleFanFrame(Vector3.zero, Quaternion.identity);

        private RoleFanLayout.Settings FanSettings()
        {
            FanHoverLimits(out float _minX, out float _maxX, out float _eyeHeight);
            return new RoleFanLayout.Settings
            {
                spacing = rolePickerCardSpacing,
                spacingAngle = rolePickerCardSpacingAngle,
                maxSpan = currentPinnedCardInstance ? rolePickerPinnedMaxSpan : rolePickerMaxSpan,
                maxTotalAngle = rolePickerMaxTotalAngle,
                edgeDrop = rolePickerEdgeDrop,
                heightStep = rolePickerCardHeightOffset,
                cardWidth = rolePickerCardWidth,
                cardHeight = rolePickerCardHeight,
                hoverSize = rolePickerHoverSize,
                eyeHeight = _eyeHeight,
                cardHoverScale = CardRoleAnimation.HOVER_ZOOM,
                hoverLift = rolePickerHoverRise,
                cardHoverLift = CardRoleAnimation.HOVER_LIFT,
                hoverRaise = rolePickerHoverRaise,
                minX = _minX,
                maxX = _maxX,
            };
        }

        // What the risen card stays between, in the fan's space at its own height: the screen's edges, and the pinned card
        // on the right, whatever the screen's shape. And the camera's height above the fan.
        private void FanHoverLimits(out float _minX, out float _maxX, out float _eyeHeight)
        {
            _minX = _maxX = _eyeHeight = 0f;
            float _margin = Screen.width * rolePickerHoverMargin, _right = Screen.width;
            Camera _camera = FanCamera();
            if (currentPinnedCardInstance && _camera)
            {
                foreach (float _side in new[] { -0.5f, 0.5f })
                {
                    Vector3 _edge = currentPinnedCardInstance.transform.TransformPoint(_side * rolePickerCardWidth, 0f, 0f);
                    _right = Mathf.Min(_right, _camera.WorldToScreenPoint(_edge).x);
                }
            }
            Card _first = spawnedRoleCards.FirstOrDefault(_c => _c);
            if (_first && _camera)
            {
                Vector3 _eye = _camera.transform.position;
                _eyeHeight = FanFrame.Flat(_first.transform.parent ? _first.transform.parent.InverseTransformPoint(_eye) : _eye).y;
            }
            float _height = rolePickerFanCenter.y + Mathf.Max(0, spawnedRoleCards.Count - 1) * Mathf.Abs(rolePickerCardHeightOffset) + rolePickerHoverRaise;
            if (TryFanRay(new Vector2(_margin, Screen.height / 2f), out Func<float, Vector2> _leftAt)
                && TryFanRay(new Vector2(_right - _margin, Screen.height / 2f), out Func<float, Vector2> _rightAt))
            {
                _minX = _leftAt(_height).x;
                _maxX = _rightAt(_height).x;
            }
        }

        /// <summary>Tweens every role card to its place in the fan, the hovered one risen along its slant.</summary>
        private void LayoutRoleFan(float _duration)
        {
            int _hovered = hoveredRoleCard ? spawnedRoleCards.IndexOf(hoveredRoleCard) : -1;
            RoleFanLayout.Slot[] _slots = RoleFanLayout.Compute(spawnedRoleCards.Count, _hovered, rolePickerFanCenter, FanSettings());
            RoleFanFrame _frame = FanFrame;
            for (int _i = 0; _i < spawnedRoleCards.Count; _i++)
            {
                Card _card = spawnedRoleCards[_i];
                TransformCompositorComponent _compositor = _card ? _card.GetTransformCompositor() : null;
                if (_compositor == null)
                {
                    continue;
                }

                TransformLayer _layer = _compositor.GetLayer(ROLE_PICKER_LAYER);
                _layer.DOKill();
                _layer.DOLocalMove(_frame.Place(_slots[_i].position), _duration).SetEase(Ease.OutQuint);
                _layer.DOLocalRotate(_frame.Turn(_slots[_i].yaw).eulerAngles, _duration).SetEase(Ease.OutQuint);
                _layer.DOScale(_slots[_i].scale, _duration).SetEase(Ease.OutQuint);
            }
        }

        // Maquettes eventail-roles v2, Z1. The fan's cards ignore their own pointer events: the card hovered is the one
        // whose place AT REST is under the pointer, so sliding along the fan goes card by card even under the risen card,
        // and going up onto the risen card keeps it; a press then a release on the same card chooses it. Read only
        // when the pointer moves or the button changes: a hover set otherwise (autoplay) is not undone by a still mouse.
        private void Update()
        {
            if (isPickerActive)
            {
                ReadBackInput();
            }
            if (!IsRolePicker)
            {
                return;
            }
            Mouse _mouse = Mouse.current;
            if (_mouse == null)
            {
                return;
            }
            // The fan reads the mouse itself (its cards ignore pointer events): under the pause menu it would still
            // follow the pointer and take a click meant for the menu.
            if (UI.KeyHints.PauseMenuInput.GamePaused)
            {
                if (_mouse.leftButton.wasPressedThisFrame)
                {
                    Diagnostics.Logs.GameLog.Info("picker", "picker.fan.refused", "reason", "paused");
                }
                fanPressedCard = null;
                return;
            }
            Vector2 _screen = Cursor.lockState == CursorLockMode.Locked
                ? new Vector2(Screen.width / 2f, Screen.height / 2f) : _mouse.position.ReadValue();
            bool _pressed = _mouse.leftButton.wasPressedThisFrame, _released = _mouse.leftButton.wasReleasedThisFrame;
            if (_screen == lastFanPointer && !_pressed && !_released)
            {
                return;
            }
            lastFanPointer = _screen;

            Card _under = FanCardUnder(_screen, out string _blocked);
            if (_under != hoveredRoleCard)
            {
                SetFanHover(_under);
            }
            TrackFanClimb(_screen);
            if (_pressed)
            {
                fanPressedCard = _under;
            }
            if (_released)
            {
                Card _pressedOn = fanPressedCard;
                fanPressedCard = null;
                if (_under != null && _under == _pressedOn)
                {
                    ClickFanCard(_under);
                }
                else if (_pressedOn != null)
                {
                    Diagnostics.Logs.GameLog.Info("picker", "picker.fan.click.refused", "pressed", RoleNameOf(_pressedOn),
                        "released", _under ? RoleNameOf(_under) : null, "reason", _under == null ? _blocked ?? "off-fan" : "other-card");
                }
            }
        }

        // From where the pointer goes up onto the hovered card: where it came onto it, then its lowest point since.
        private void TrackFanClimb(Vector2 _screen)
        {
            int _hovered = hoveredRoleCard ? spawnedRoleCards.IndexOf(hoveredRoleCard) : -1;
            if (_hovered < 0 || _hovered >= fanRestSlots.Length || !TryFanRay(_screen, out Func<float, Vector2> _pointAt))
            {
                fanClimbFrom = null;
                return;
            }
            RoleFanLayout.Slot _rest = fanRestSlots[_hovered];
            Vector2 _point = _pointAt(_rest.position.y);
            fanClimbFrom = fanClimbFrom.HasValue ? RoleFanLayout.Lowest(fanClimbFrom.Value, _point, _rest.yaw) : _point;
        }

        // The camera the cards' canvases are raycast with (Camera.main can be another one later in a game: the right cards
        // came out one off, autoplay probe of 2026-11-21).
        private Camera FanCamera()
        {
            Card _first = spawnedRoleCards.FirstOrDefault(_c => _c);
            Canvas _cardCanvas = _first ? _first.GetComponentInChildren<Canvas>() : null;
            return _cardCanvas && _cardCanvas.worldCamera ? _cardCanvas.worldCamera : Camera.main;
        }

        // The pointer's ray in the flat fan (RoleFanFrame: x right, z up on screen, y to the camera), as the
        // point where it crosses a given height.
        private bool TryFanRay(Vector2 _screen, out Func<float, Vector2> _pointAt)
        {
            _pointAt = null;
            Card _first = spawnedRoleCards.FirstOrDefault(_c => _c);
            Camera _camera = FanCamera();
            if (_first == null || _camera == null)
            {
                return false;
            }
            Transform _space = _first.transform.parent;
            Ray _ray = _camera.ScreenPointToRay(_screen);
            Vector3 _origin = FanFrame.Flat(_space ? _space.InverseTransformPoint(_ray.origin) : _ray.origin);
            Vector3 _direction = FanFrame.FlatDirection(_space ? _space.InverseTransformVector(_ray.direction) : _ray.direction);
            if (Mathf.Abs(_direction.y) < 1e-6f)
            {
                return false;
            }
            _pointAt = _height =>
            {
                Vector3 _p = _origin + _direction * ((_height - _origin.y) / _direction.y);
                return new Vector2(_p.x, _p.z);
            };
            return true;
        }

        /// <summary>The fan card whose place at rest is under <paramref name="_screen"/> (Z1), or the risen card the pointer
        /// went up onto; null when none or when
        /// something drawn in front of the fan (a menu) takes the pointer (<paramref name="_blocked"/> says why).</summary>
        private Card FanCardUnder(Vector2 _screen, out string _blocked)
        {
            _blocked = null;
            if (fanRestSlots.Length != spawnedRoleCards.Count || !TryFanRay(_screen, out Func<float, Vector2> _pointAt))
            {
                _blocked = "no-fan";
                return null;
            }
            // Only a screen UI (a menu) drawn in front of the fan takes the pointer. The board's objects under the blur
            // veil (the power bar's 3D objects, the board's cards) can rank before the fan in the raycast while hidden
            // behind it: they do not count (autoplay probe, 2026-11-21).
            if (EventSystem.current != null)
            {
                fanRaycastResults.Clear();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = _screen }, fanRaycastResults);
                foreach (RaycastResult _result in fanRaycastResults)
                {
                    Card _card = _result.gameObject.GetComponentInParent<Card>();
                    if (_card != null && spawnedRoleCards.Contains(_card))
                    {
                        break;
                    }
                    Canvas _canvas = _result.gameObject.GetComponentInParent<Canvas>();
                    if (_canvas != null && _canvas.rootCanvas.renderMode != RenderMode.WorldSpace)
                    {
                        _blocked = "covered";
                        LastFanProbe = $"screen={_screen.x:0},{_screen.y:0} covered-by={_result.gameObject.name}";
                        return null;
                    }
                }
            }

            int _hovered = hoveredRoleCard ? spawnedRoleCards.IndexOf(hoveredRoleCard) : -1;
            RoleFanLayout.Slot _drawn = _hovered >= 0 ? DrawnFanSlot(_hovered) : default;
            bool _climbed = _hovered >= 0 && fanClimbFrom.HasValue && RoleFanLayout.Climbed(fanClimbFrom.Value,
                _pointAt(fanRestSlots[_hovered].position.y), fanRestSlots[_hovered].yaw);
            RoleFanLayout.Settings _settings = FanSettings();
            int _index = RoleFanLayout.HitTest(fanRestSlots, _pointAt, _settings, _hovered, _drawn, _climbed);
            Vector2 _point = _pointAt(rolePickerFanCenter.y);
            LastFanProbe = $"screen={_screen.x:0},{_screen.y:0} plane={_point.x:0.00},{_point.y:0.00} climbed={_climbed} " +
                $"top={(fanRaycastResults.Count > 0 ? fanRaycastResults[0].gameObject.name : "none")} index={_index}";
            if (_climbed && _index == _hovered && !fanClimbLogged)
            {
                int _place = RoleFanLayout.HitTest(fanRestSlots, _pointAt, _settings, -1, default, false);
                if (_place >= 0 && _place != _hovered)
                {
                    fanClimbLogged = true; // once per hover: a « wrong card » report reads here which one was under it
                    Diagnostics.Logs.GameLog.Info("picker", "picker.fan.kept", "role", RoleNameOf(hoveredRoleCard),
                        "over", RoleNameOf(spawnedRoleCards[_place]));
                }
            }
            return _index >= 0 ? spawnedRoleCards[_index] : null;
        }

        private RoleFanLayout.Slot DrawnFanSlot(int _hovered)
        {
            RoleFanLayout.Settings _settings = FanSettings();
            return RoleFanLayout.DrawnHovered(
                RoleFanLayout.Compute(spawnedRoleCards.Count, _hovered, rolePickerFanCenter, _settings)[_hovered], _settings);
        }

        /// <summary>Diagnostics (autoplay): the middle of the risen card on screen, where the picker takes it to be.</summary>
        public bool TryHoveredFanCentre(out Vector2 _screen)
        {
            _screen = default;
            int _hovered = hoveredRoleCard ? spawnedRoleCards.IndexOf(hoveredRoleCard) : -1;
            Camera _camera = FanCamera();
            if (_hovered < 0 || _camera == null)
            {
                return false;
            }
            Vector3 _local = FanFrame.Place(DrawnFanSlot(_hovered).position);
            Transform _space = hoveredRoleCard.transform.parent;
            _screen = _camera.WorldToScreenPoint(_space ? _space.TransformPoint(_local) : _local);
            return true;
        }

        /// <summary>Diagnostics (autoplay): where the picker maps a screen point in the fan's plane, and the place at rest
        /// of a fan card, in the flat fan.</summary>
        public string DescribeFanCalibration(Card _card, Vector2 _renderedCentre)
        {
            int _i = spawnedRoleCards.IndexOf(_card);
            if (_i < 0 || _i >= fanRestSlots.Length) return "not-in-fan";
            Canvas _cardCanvas = _card.GetComponentInChildren<Canvas>();
            Camera _camera = _cardCanvas && _cardCanvas.worldCamera ? _cardCanvas.worldCamera : Camera.main;
            Transform _space = _card.transform.parent;
            if (_camera == null || _space == null) return "no-camera";
            Ray _ray = _camera.ScreenPointToRay(_renderedCentre);
            Vector3 _o = FanFrame.Flat(_space.InverseTransformPoint(_ray.origin)), _d = FanFrame.FlatDirection(_space.InverseTransformVector(_ray.direction));
            Vector3 _p = _o + _d * ((rolePickerFanCenter.y - _o.y) / _d.y);
            Vector3 _pivot = _camera.WorldToScreenPoint(_card.transform.position);
            Vector3 _local = FanFrame.Flat(_space.InverseTransformPoint(_card.transform.position));
            RoleFanLayout.Slot _s = fanRestSlots[_i];
            return $"idx={_i} rendered={_renderedCentre.x:0},{_renderedCentre.y:0} pivotScreen={_pivot.x:0},{_pivot.y:0} " +
                $"plane={_p.x:0.00},{_p.z:0.00} slot={_s.position.x:0.00},{_s.position.y:0.00},{_s.position.z:0.00} yaw={_s.yaw:0.0} " +
                $"cardLocal={_local.x:0.00},{_local.y:0.00},{_local.z:0.00} cam={_camera.name} camPos={_camera.transform.position} camRot={_camera.transform.eulerAngles}";
        }

        private void SetFanHover(Card _card)
        {
            fanClimbFrom = null;
            fanClimbLogged = false;
            Card _previous = hoveredRoleCard;
            if (_previous)
            {
                _previous.DriveHover(false);
            }
            if (_card)
            {
                _card.DriveHover(true);
            }
        }

        private void ClickFanCard(Card _card)
        {
            if (!IsCardPickable(_card))
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.fan.click.refused", "pressed", RoleNameOf(_card), "reason", "not-pickable");
                return;
            }
            _card.DriveClick();
        }

        private static string RoleNameOf(Card _card) => _card && _card.roleInfo != null ? _card.roleInfo.roleName.ToString() : null;

        /// <summary>Hovers a card of the role picker's fan as the pointer would (autoplay without real input).</summary>
        public void HoverFanCard(Card _card)
        {
            if (IsRolePicker && (_card == null || spawnedRoleCards.Contains(_card)) && _card != hoveredRoleCard)
            {
                SetFanHover(_card);
            }
        }

        /// <summary>Chooses a card of the role picker's fan as a click on it would (autoplay without real input).</summary>
        public void ChooseFanCard(Card _card)
        {
            if (IsRolePicker && spawnedRoleCards.Contains(_card))
            {
                ClickFanCard(_card);
            }
        }

        private void OnRoleCardHovered(Card _card)
        {
            if (!isPickerActive || !spawnedRoleCards.Contains(_card) || hoveredRoleCard == _card)
            {
                return;
            }
            hoveredRoleCard = _card;
            stage.Aim(_card);
            LayoutRoleFan(FAN_HOVER_TWEEN_DURATION);
        }

        private void OnRoleCardUnhovered(Card _card)
        {
            if (hoveredRoleCard != _card)
            {
                return;
            }
            hoveredRoleCard = null;
            if (isPickerActive)
            {
                stage.Aim(null);
                LayoutRoleFan(FAN_HOVER_TWEEN_DURATION);
            }
        }

        public void ShowCharacterPicker(Validator<(ulong targetId, TargetType targetType)> _validator,
            Action<Character> _callback, string _description = null, SelectionFlowOptions _options = null)
        {
            CancelPicker(_invokeCanceled: false, _instantCharacterReset: true);

            List<Card> _validCards = boardManager.visibleCards.Where(_card =>
                _card &&
                _card.characterInfo &&
                IsTargetValidForPicker(_validator, _card.characterInfo.ownerClientId.Value, TargetType.Character)).ToList();
            if (_validCards.Count == 0)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.empty", "type", "character", "reason", "no-valid-target");
                onPickerCanceled?.Invoke();
                return;
            }

            isPickerActive = true;
            ShowInstructionPanel(PickerType.Character, _description, _options?.stepDescriptionArgs);
            SetupPinnedCard(_options);

            if (_callback != null)
            {
                onCharacterSelected += _callback;
                subscribedCharacterCallbacks.Add(_callback);
            }

            for (int _i = 0; _i < _validCards.Count; _i++)
            {
                Card _card = _validCards[_i];
                liftedCharacterCards.Add(_card);
                liftedCharacterOriginalLayers[_card] = _card.gameObject.layer;
                _card.gameObject.SetLayerRecursively(ABOVE_BLUR_LAYER);
                stage.Add(_card);
                _card.onCardHovered += OnPlayerCardHovered;
                _card.onCardUnhovered += OnPlayerCardUnhovered;

                TransformCompositorComponent _compositor = _card.GetTransformCompositor();
                if (_compositor == null)
                {
                    continue;
                }

                RaiseTowardsPlayer(_compositor);

                Character _capturedChar = _card.characterInfo;
                Action<Card> _clickHandler = _ => OnCharacterSelectedInternal(_capturedChar);
                _card.onCardClicked += _clickHandler;
                cardClickHandlers[_card] = _clickHandler;
            }

            if (cardClickHandlers.Count == 0)
            {
                Diagnostics.Logs.GameLog.Warn("picker", "picker.empty", "type", "character", "reason", "no-compositor", "candidates", _validCards.Count);
                CancelPicker(_invokeCanceled: false, _instantCharacterReset: true);
                onPickerCanceled?.Invoke();
                return;
            }
            Diagnostics.Logs.GameLog.Info("picker", "picker.open", "type", "character", "candidates", cardClickHandlers.Count);
        }

        // A card that can be chosen comes up a little and tips up to face the player: around the x axis alone, never sideways
        // (Poyo, 2026-12-27). The night camera leans the same way for every card, so this is the turn of the fan.
        private void RaiseTowardsPlayer(TransformCompositorComponent _compositor)
        {
            TransformLayer _layer = _compositor.GetLayer(CHARACTER_PICKER_LAYER);
            _layer.DOKill();
            _layer.DOLocalMove(new Vector3(0f, characterPickerLiftHeight, 0f), TWEEN_DURATION).SetEase(Ease.OutQuint);
            _layer.DOLocalRotate(FanFrame.Turn(0f).eulerAngles, TWEEN_DURATION).SetEase(Ease.OutQuint);
        }

        private static void LayOnTable(TransformCompositorComponent _compositor, bool _instant)
        {
            TransformLayer _layer = _compositor.GetLayer(CHARACTER_PICKER_LAYER);
            _layer.DOKill();
            if (_instant)
            {
                _layer.localPosition = Vector3.zero;
                _layer.localRotation = Quaternion.identity;
                return;
            }
            _layer.DOLocalMove(Vector3.zero, TWEEN_DURATION).SetEase(Ease.OutQuint);
            _layer.DOLocalRotate(Vector3.zero, TWEEN_DURATION).SetEase(Ease.OutQuint);
        }

        /// <summary>The portal's player choice is a click on the table, without this picker: the cards it offers rise the
        /// same way, for the one who chooses. <see cref="LayTableCards"/> puts them back.</summary>
        public void RaiseTableCards(Func<Card, bool> _offered)
        {
            LayTableCards();
            foreach (Card _card in boardManager.visibleCards.Where(_c => _c && _c.characterInfo && _offered(_c)))
            {
                TransformCompositorComponent _compositor = _card.GetTransformCompositor();
                if (_compositor == null) continue;
                RaiseTowardsPlayer(_compositor);
                raisedTableCards.Add(_card);
            }
            Diagnostics.Logs.GameLog.Info("picker", "table.cards.raised", "count", raisedTableCards.Count);
        }

        public void LayTableCards()
        {
            foreach (Card _card in raisedTableCards)
            {
                TransformCompositorComponent _compositor = _card ? _card.GetTransformCompositor() : null;
                if (_compositor != null) LayOnTable(_compositor, false);
            }
            raisedTableCards.Clear();
        }

        private void OnPlayerCardHovered(Card _card)
        {
            if (isPickerActive) stage.Aim(_card);
        }

        private void OnPlayerCardUnhovered(Card _card)
        {
            if (isPickerActive) stage.Aim(null);
        }

        private void SetupPinnedCard(SelectionFlowOptions _options)
        {
            if (_options == null || (!pinnedCardRightAnchor)) return;

            PinnedCardIsBackUp = false;
            if (_options.pinnedRole != null)
            {
                Character _roleCharacter = characterManager.GetCharacter(_options.pinnedRole.ownerClientId);
                currentPinnedCardInstance = boardManager.AddNewCard(_roleCharacter, false);
                if (currentPinnedCardInstance)
                {
                    currentPinnedCardInstance.SetAnimationHandler(new CardRoleAnimation());
                    currentPinnedCardInstance.SetVisualUpdater(new CardRoleVisualUpdater());
                    HidePlayerIdentity(currentPinnedCardInstance);
                }
            }
            else if (_options.pinnedCharacter != null)
            {
                currentPinnedCardInstance = boardManager.AddNewCard(_options.pinnedCharacter, false);
                if (currentPinnedCardInstance)
                {
                    // Role still hidden: back up with the player's name, like the same card on the table. Face up it showed
                    // the unknown portrait, a ghost taken for a character (Wouh, 2026-12-19).
                    _ = currentPinnedCardInstance.ShowPseudoWithRevealedInfo();
                    PinnedCardIsBackUp = currentPinnedCardInstance.ShowsHiddenRole;
                }
            }

            if (currentPinnedCardInstance != null)
            {
                // L'ancre peut être un placeholder désactivé, on copie juste ses valeurs
                // ou on le parente au parent de l'ancre pour qu'il reste actif.
                currentPinnedCardInstance.transform.SetParent(pinnedCardRightAnchor.parent, false);
                currentPinnedCardInstance.transform.position = pinnedCardRightAnchor.position;
                // Turned by the root itself: the compositor, whose Flip layer turns the table's cards, is off here.
                currentPinnedCardInstance.transform.rotation = PinnedCardIsBackUp
                    ? pinnedCardRightAnchor.rotation * BackSideUp : pinnedCardRightAnchor.rotation;
                currentPinnedCardInstance.transform.localScale = pinnedCardRightAnchor.localScale;

                currentPinnedCardInstance.gameObject.SetLayerRecursively(ABOVE_BLUR_LAYER);

                TransformCompositorComponent _compositor = currentPinnedCardInstance.GetTransformCompositor();
                if (_compositor != null)
                {
                    _compositor.enabled = false;
                }
                stage.Pin(currentPinnedCardInstance);
                Character _shown = currentPinnedCardInstance.characterInfo;
                Diagnostics.Logs.GameLog.Info("picker", "picker.pinned", "seat", _shown ? (object)_shown.ownerClientId.Value : null,
                    "what", _options.pinnedRole != null ? "role" : "player", "side", PinnedCardIsBackUp ? "back" : "face");
            }
        }

        private void OnRoleSelectedInternal(Role _role)
        {
            if (!isPickerActive)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.pick.refused", "type", "role", "reason", "inactive");
                return;
            }
            Diagnostics.Logs.GameLog.Guarded(() => Diagnostics.Logs.GameLog.Info("picker", "picker.pick", "type", "role",
                "seat", _role != null ? (object)_role.ownerClientId : null, "role", _role != null ? _role.roleName.ToString() : null));
            // Tear down BEFORE invoking so a callback that starts a new picker (chained
            // selection) is not destroyed by the trailing cancel.
            Action<Role> _handler = onRoleSelected;
            chosenRoleCard = spawnedRoleCards.FirstOrDefault(_c => _c && _c.roleInfo == _role);
            CancelPicker(_invokeCanceled: false);
            chosenRoleCard = null;
            _handler?.Invoke(_role);
        }

        private void OnCharacterSelectedInternal(Character _character)
        {
            if (!isPickerActive)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.pick.refused", "type", "character", "reason", "inactive");
                return;
            }
            Diagnostics.Logs.GameLog.Guarded(() => Diagnostics.Logs.GameLog.Info("picker", "picker.pick", "type", "character",
                "seat", _character != null ? (object)_character.ownerClientId.Value : null));
            Action<Character> _handler = onCharacterSelected;
            CancelPicker(_invokeCanceled: false);
            _handler?.Invoke(_character);
        }

        public void CancelPicker()
        {
            CancelPicker(_invokeCanceled: true, _instantCharacterReset: false);
        }

        private void CancelPicker(bool _invokeCanceled, bool _instantCharacterReset = false)
        {
            bool _wasActive = isPickerActive;
            isPickerActive = false;
            backAvailable = false;
            HideInstructionPanel(_instantCharacterReset);
            float _hold = chosenRoleCard ? CHOSEN_HOLD : 0f;
            if (_instantCharacterReset)
            {
                foreach (GameObject _leaving in leavingCards) if (_leaving) Destroy(_leaving);
                leavingCards.Clear();
            }
            stage.Close(_instantCharacterReset ? 0f : _hold + TWEEN_DURATION);

            foreach (KeyValuePair<Card, Action<Card>> _kvp in cardClickHandlers)
            {
                if (_kvp.Key)
                {
                    _kvp.Key.onCardClicked -= _kvp.Value;
                }
            }
            cardClickHandlers.Clear();

            bool _onPinned = currentPinnedCardInstance != null;
            if (_onPinned)
            {
                if (_instantCharacterReset)
                {
                    Destroy(currentPinnedCardInstance.gameObject);
                }
                else
                {
                    Card _capturedPinned = currentPinnedCardInstance;
                    leavingCards.Add(_capturedPinned.gameObject);
                    _capturedPinned.transform.DOScale(Vector3.zero, TWEEN_DURATION)
                        .SetDelay(_hold)
                        .SetLink(_capturedPinned.gameObject)
                        .SetEase(Ease.InBack)
                        .OnComplete(() => {
                            if (_capturedPinned) Destroy(_capturedPinned.gameObject);
                        });
                }
                currentPinnedCardInstance = null;
                PinnedCardIsBackUp = false;
            }

            Vector3 _roleCenterLocal = rolePickerCenter ? rolePickerCenter.localPosition : Vector3.zero;
            // The fan's cards no longer get pointer events: the hovered one is let go here (its zoom, its sound).
            Card _wasHovered = hoveredRoleCard;
            hoveredRoleCard = null;
            if (_wasHovered)
            {
                _wasHovered.DriveHover(false);
            }
            fanRestSlots = Array.Empty<RoleFanLayout.Slot>();
            fanPressedCard = null;
            fanClimbFrom = null;
            foreach (Card _card in spawnedRoleCards)
            {
                if (!_card) continue;
                _card.onCardHovered -= OnRoleCardHovered;
                _card.onCardUnhovered -= OnRoleCardUnhovered;

                if (_instantCharacterReset)
                {
                    Destroy(_card.gameObject);
                    continue;
                }

                TransformCompositorComponent _compositor = _card.GetTransformCompositor();
                if (_compositor == null)
                {
                    Destroy(_card.gameObject);
                    continue;
                }

                Card _captured = _card;
                TransformLayer _layer = _compositor.GetLayer(ROLE_PICKER_LAYER);
                _layer.DOKill();
                if (_card == chosenRoleCard)
                {
                    LeaveAsChosen(_card, _layer, _onPinned);
                    continue;
                }
                _layer.DOLocalRotate(FanFrame.Turn(0f).eulerAngles, TWEEN_DURATION).SetEase(Ease.OutQuint);
                _layer.DOScale(1f, TWEEN_DURATION).SetEase(Ease.OutQuint);
                _layer.DOLocalMove(FanFrame.Place(_roleCenterLocal + rolePickerSpawnOffset), TWEEN_DURATION).SetEase(Ease.OutQuint)
                    .OnComplete(() => { if (_captured) Destroy(_captured.gameObject); });
            }
            spawnedRoleCards.Clear();

            foreach (Card _card in liftedCharacterCards)
            {
                if (!_card) continue;
                _card.onCardHovered -= OnPlayerCardHovered;
                _card.onCardUnhovered -= OnPlayerCardUnhovered;

                if (liftedCharacterOriginalLayers.TryGetValue(_card, out int _origLayer))
                {
                    _card.gameObject.SetLayerRecursively(_origLayer);
                }

                TransformCompositorComponent _compositor = _card.GetTransformCompositor();
                if (_compositor == null) continue;

                LayOnTable(_compositor, _instantCharacterReset);
            }
            liftedCharacterCards.Clear();
            liftedCharacterOriginalLayers.Clear();

            foreach (Action<Role> _cb in subscribedRoleCallbacks)
            {
                onRoleSelected -= _cb;
            }
            subscribedRoleCallbacks.Clear();

            foreach (Action<Character> _cb in subscribedCharacterCallbacks)
            {
                onCharacterSelected -= _cb;
            }
            subscribedCharacterCallbacks.Clear();

            if (_wasActive && _invokeCanceled)
            {
                Diagnostics.Logs.GameLog.Info("picker", "picker.cancel", "reason", "cancel");
                onPickerCanceled?.Invoke();
            }
        }

        // The chosen role goes onto the card of the player it was guessed for (or stays up where it is), then leaves with it.
        private void LeaveAsChosen(Card _card, TransformLayer _layer, bool _onPinned)
        {
            leavingCards.Add(_card.gameObject);
            Transform _space = _card.transform.parent;
            bool _laid = _onPinned && pinnedCardRightAnchor && _space;
            if (_laid)
            {
                // The card pinned on the right faces the night camera as the fan does: beside it, on it, in its own axes.
                Quaternion _turn = FanFrame.Turn(0f);
                _layer.DOLocalMove(_space.InverseTransformPoint(pinnedCardRightAnchor.position) + _turn * ChosenOnPinned, TWEEN_DURATION).SetEase(Ease.OutCubic);
                _layer.DOLocalRotate((_turn * ChosenOnPinnedTurn).eulerAngles, TWEEN_DURATION).SetEase(Ease.OutCubic);
                _layer.DOScale(1f, TWEEN_DURATION).SetEase(Ease.OutCubic);
            }
            Diagnostics.Logs.GameLog.Info("picker", "picker.chosen", "role", RoleNameOf(_card), "laid", _laid ? "on-player" : "in-fan");
            DOVirtual.DelayedCall(CHOSEN_HOLD, () =>
            {
                if (!_card) return;
                _layer.DOKill();
                _layer.DOScale(0f, TWEEN_DURATION).SetEase(Ease.InBack).OnComplete(() => { if (_card) Destroy(_card.gameObject); });
            }, false).SetLink(_card.gameObject); // in game time, like the tweens around it
        }

        // The violet sparks of the focus show what can be picked on the table: here the light says it, and those of the card of
        // the player aimed at stuck out from behind the fan. Every step of a choice focuses anew, so nothing has to bring them back.
        private void HideFocusParticles()
        {
            if (focusManager == null) return;
            foreach (FocusObject _fo in focusManager.currentFocusObjects)
            {
                if (_fo.focusParticles) _fo.focusParticles.gameObject.SetActive(false);
            }
        }

        private enum PickerType { Role, Character }

        private void ShowInstructionPanel(PickerType _type, string _description, object[] _descriptionArgs)
        {
            stage.Open();
            HideFocusParticles();
            if (!instructionCanvasGroup) return;

            if (instructionParent)
            {
                RectTransform _anchor = _type == PickerType.Role
                    ? instructionRoleSelectionPosition
                    : instructionPlayerSelectionPosition;
                if (_anchor)
                    instructionParent.anchoredPosition = _anchor.anchoredPosition;
            }

            if (instructionTitle)
                // T36: the titles (authored on the scene object) and the step descriptions (authored on each power) are
                // French game texts.
                instructionTitle.SetLoc(_type == PickerType.Role ? instructionRoleTitle : instructionPlayerTitle);
            // No description = an empty line, never the one a previous picker left (the portal showed « Choisissez
            // un joueur à corrompre. », 2026-11-20).
            if (instructionDescription)
            {
                if (_description != null)
                    instructionDescription.SetLoc(_description, _descriptionArgs ?? Array.Empty<object>());
                else
                    instructionDescription.text = string.Empty; // loc-ok: clears the line
            }

            // One sentence, the power's own; the general one said the same thing twice.
            if (instructionTitle)
                instructionTitle.gameObject.SetActive(string.IsNullOrEmpty(_description));
            instructionCanvasGroup.DOKill();
            instructionCanvasGroup.DoShowGroup(INSTRUCTION_FADE_DURATION, false, false);

            if (frostCanvasGroup)
            {
                frostCanvasGroup.DOKill();
                frostCanvasGroup.DoShowGroup(INSTRUCTION_FADE_DURATION, false, false);
            }
            // The board behind the veil keeps no bubble (one covered the role fan's instruction).
            if (TooltipManager.instance) TooltipManager.instance.SetPickerVeil(true);
        }

        private void HideInstructionPanel(bool _instant)
        {
            if (TooltipManager.instance) TooltipManager.instance.SetPickerVeil(false);
            if (frostCanvasGroup)
            {
                frostCanvasGroup.DOKill();
                if (_instant)
                    frostCanvasGroup.alpha = 0f;
                else
                    frostCanvasGroup.DoHideGroup(INSTRUCTION_FADE_DURATION, false, false);
            }

            if (!instructionCanvasGroup) return;
            instructionCanvasGroup.DOKill();
            if (_instant)
            {
                instructionCanvasGroup.alpha = 0f;
                return;
            }
            instructionCanvasGroup.DoHideGroup(INSTRUCTION_FADE_DURATION, false, false);
        }

        private static bool IsTargetValidForPicker(Validator<(ulong targetId, TargetType targetType)> _validator,
            ulong _targetId, TargetType _targetType)
        {
            return _validator == null || _validator.Evaluate((_targetId, _targetType));
        }

        private static void HidePlayerIdentity(Card _card)
        {
            if (!_card || _card.visualComponents == null)
            {
                return;
            }

            if (_card.visualComponents.cardPlayerPseudo)
            {
                _card.visualComponents.cardPlayerPseudo.text = string.Empty;
                _card.visualComponents.cardPlayerPseudo.gameObject.SetActive(false);
            }

            if (_card.visualComponents.bsCardPlayerPseudo)
            {
                _card.visualComponents.bsCardPlayerPseudo.text = string.Empty;
                _card.visualComponents.bsCardPlayerPseudo.gameObject.SetActive(false);
            }

            if (_card.visualComponents.cardPlayerPseudoHolder)
            {
                _card.visualComponents.cardPlayerPseudoHolder.gameObject.SetActive(false);
            }

            if (_card.visualComponents.meIconCard)
            {
                _card.visualComponents.meIconCard.gameObject.SetActive(false);
            }
        }

        private List<Character> GetValidRoleCandidates(Validator<(ulong targetId, TargetType targetType)> _validator)
        {
            List<Character> _characters = characterManager.GetCharacters()
                .Where(_c => _c && _c.role != null)
                .OrderBy(_c => _c.role.roleID)
                .ThenBy(_c => _c.ownerClientId.Value)
                .ToList();

            List<Character> _validRoles = new();
            foreach (IGrouping<RoleID, Character> _roleGroup in _characters.GroupBy(_c => _c.role.roleID))
            {
                Character _validRepresentative = _roleGroup
                    .FirstOrDefault(_candidate =>
                        IsTargetValidForPicker(_validator, _candidate.ownerClientId.Value, TargetType.Role));

                if (_validRepresentative)
                {
                    _validRoles.Add(_validRepresentative);
                }
            }

            return _validRoles;
        }
    }
}
