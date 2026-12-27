#region

using System;
using System.Collections.Generic;
using Board;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using Characters;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using GameLogic;
using TooltipSystem;
using UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

#endregion

namespace Board.UI.CharacterBar
{
    public class CharactersBarObject : MonoBehaviour
    {
        [HideInInspector] public Character playerCharacter;
        
        [SerializeField] private Image characterImage;

        [Tooltip("Resolves role.rolePortrait -> Sprite (replaces the old Addressables lookup). Wire the PortraitTable asset.")]
        [SerializeField] private PortraitTable portraitTable;

        [SerializeField] private Canvas canvasObject;

        private CustomButton customButton;

        [Tooltip("Visual that is moved toward the camera on hover (e.g. the portrait child). Kept separate " +
                 "from the root so the root's static raycast target never moves — otherwise the moving " +
                 "collider would leave the cursor and spam hover/unhover at the edges.")]
        [SerializeField] private Transform hoverVisual;

        [Tooltip("How many times bigger the print looks once lifted under the pointer, on the table as on the day's screen " +
                 "(mockups barre-roles v1). It used to be a distance in metres: longer than the day row is far, it sent the " +
                 "portrait behind the camera.")]
        [SerializeField] private float hoverGrowth = 1.95f;

        [Tooltip("Share of the way to the camera the print comes, on top of growing.")]
        [Range(0f, 0.5f)] [SerializeField] private float hoverApproach = 0.1f;

        [Tooltip("How far it slides toward the middle of the screen, as a share of its height: the board lies along an edge.")]
        [SerializeField] private float hoverSlide = 0.3f;

        [Tooltip("When hovered, rotate the visual to face the camera head-on (as if unhooked from the " +
                 "tilted board and held up to look at it).")]
        [SerializeField] private bool hoverFaceCamera = true;

        [SerializeField] private float hoverTweenDuration = 0.35f;

        [Tooltip("Halo drawn around the portrait while hovered, on top of the zoom: tells the player the portrait is " +
                 "clickable and opens the role card (GD request). T9 maquettes menus v1 O3: the same yellow halo as the " +
                 "3D objects under the pointer (PC_Renderer, Outline Hover), not a flat outline.")]
        [SerializeField] private Color hoverHaloColor = new Color(1f, 0.806f, 0.325f, 1f);

        [Tooltip("Sliced halo sprite (Assets/Art/Sprites/T9/Halo_Survol.png): a thin line on the portrait's edge and a soft glow outside it.")]
        [SerializeField] private Sprite hoverHaloSprite;

        [Tooltip("How far the glow reaches outside the portrait, as a share of its width.")]
        [SerializeField] private float hoverHaloReach = 0.2f;

        private Image _hoverHalo;

        [Tooltip("Greyscale material for a role the local player knows is fake (anomalies learn some at game start: " +
                 "GD \"rôle factice en noir et blanc\"). Wire Assets/Shaders/UI_Grayscale.mat.")]
        [SerializeField] private Material knownFakeMaterial;

        private const string KnownFakeTooltipTitle = "Rôle factice"; // loc (translated by the tooltip)
        private const string KnownFakeTooltipDescription = "Personne ne joue ce rôle dans cette partie."; // loc (translated by the tooltip)

        private Material _baseMaterial;
        private bool _baseMaterialCaptured;
        private HoverTooltipComponent _knownFakeTooltip;
        private ICharacterQuery _identitySource;

        /// <summary>
        /// The hover motion's duration, exposed READ-ONLY so children riding that motion
        /// (CharacterBarIconStack) share the single source of truth instead of duplicating the value on
        /// their own serialized field, where the two could silently drift apart.
        /// </summary>
        public float HoverTweenDuration => hoverTweenDuration;

        private Transform HoverVisual => hoverVisual != null ? hoverVisual : transform;

        // ---- the print (mockups barre-roles v1, P2), dressed by RoleBoard
        private readonly List<CanvasRenderer> _litParts = new();
        private RectTransform _paper;
        private RectTransform _nail;
        private CharacterAwakenTimer _awakenTimer;
        private float _light = 1f;

        /// <summary>The pointer is on it: lifted off the board.</summary>
        public bool IsHovered { get; private set; }
        /// <summary>Its remaining time is on screen: this role is awake, as every player sees it.</summary>
        public bool IsAwakeShown => _awakenTimer != null && _awakenTimer.IsShowing;
        public Vector3 NailWorldPosition => _nail != null ? _nail.position : HoverVisual.position;
        public float NailWorldScale => HoverVisual.lossyScale.x;

        private Camera _mainCamera;
        // Rest pose in the PARENT's space, not the world: the bar flies between the cork wall and the day rows,
        // which hang under the camera and follow the head (T23). A world rest pose went stale the moment the bar
        // moved, and the unhover then sent the portrait to where the bar used to be: off screen (playtest
        // 2026-10-29, Wouh: portraits vanishing after a click, or while hovered in the pause menu).
        private Vector3 _restLocalPosition;
        private Quaternion _restLocalRotation;
        private bool _hasRestPose;

        public event Action<Character> onCharacterBarObjectClicked;
        public event Action<Character> onCharacterBarObjectHovered;
        public event Action<Character> onCharacterBarObjectUnhovered;

        private void Start()
        {
            if (!TryGetComponent(out customButton))
            {
                customButton = gameObject.AddComponent<CustomButton>();
            }
            customButton.onButtonClicked += () =>
            {
                onCharacterBarObjectClicked?.Invoke(playerCharacter);
            };
            customButton.onButtonHovered += OnButtonHovered;
            customButton.onButtonUnhovered += OnButtonUnhovered;
            if (characterImage != null && hoverHaloSprite != null)
            {
                BuildHalo();
            }
            // Story 7.4: CharactersBarObject is instantiated by TWO creators (CharactersBar + NoteRibbon),
            // so a single lane-B push is impractical; it resolves the (non-de-singletonised) revealer from
            // the composition root — behaviour-identical (same scene revealer). Proper injection: Epic 12.
            CompositionRoot.For(NetworkManager.Singleton).GameInfoRevealer.onCharacterInfoRevealedChanged += DoUpdateCharacter;
            // The host possessing another bot changes whose knowledge the bar shows, without any reveal event.
            _identitySource = CompositionRoot.For(NetworkManager.Singleton).CharacterManager;
            if (_identitySource != null) _identitySource.onLocalIdentityChanged += DoUpdateCharacter;
            UpdateCharacter();
        }

        private void OnButtonHovered()
        {
            List<MarksTooltipText.Mark> _marks = PortraitMarks();
            if (_marks.Count > 0 && playerCharacter != null)
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.marks.hover", "where", "portrait", "player", playerCharacter.ownerClientId.Value,
                    "marks", MarksTooltipText.Names(_marks));
            }
            Transform _visual = HoverVisual;
            EnsureCamera();
            if (!_hasRestPose)
            {
                _restLocalPosition = _visual.localPosition;
                _restLocalRotation = _visual.localRotation;
                _hasRestPose = true;
            }

            _visual.DOKill();
            Vector3 _restWorld = _visual.parent != null ? _visual.parent.TransformPoint(_restLocalPosition) : _restLocalPosition;
            float _growth = 1f;
            Vector3 _liftedWorld = _restWorld;
            if (_mainCamera != null)
            {
                Transform _eye = _mainCamera.transform;
                float _height = ((RectTransform)_visual).rect.height * transform.lossyScale.y;
                _liftedWorld = LiftedPose(_restWorld, _eye.position, _eye.up, _height, _mainCamera.WorldToViewportPoint(_restWorld).y,
                    hoverGrowth, hoverApproach, hoverSlide, out _growth);
            }
            Vector3 _liftedLocal = _visual.parent != null ? _visual.parent.InverseTransformPoint(_liftedWorld) : _liftedWorld;
            _visual.DOLocalMove(_liftedLocal, hoverTweenDuration).SetEase(Ease.OutQuint);
            _visual.DOScale(_growth, hoverTweenDuration).SetEase(Ease.OutQuint);
            if (hoverFaceCamera && _mainCamera != null)
            {
                Quaternion _faceWorld = GetFaceCameraRotation();
                Quaternion _faceLocal = _visual.parent != null ? Quaternion.Inverse(_visual.parent.rotation) * _faceWorld : _faceWorld;
                _visual.DOLocalRotateQuaternion(_faceLocal, hoverTweenDuration).SetEase(Ease.OutQuint);
            }
            // Where the portrait rests on screen (viewport 0..1) when hovered: a value off 0..1 is a portrait sent
            // out of view, the playtest symptom this pose fix closes.
            Diagnostics.Logs.GameLog.Guarded(() => Diagnostics.Logs.GameLog.Info("ui", "ui.bar.hover",
                "seat", playerCharacter != null ? playerCharacter.ownerClientId.Value : ulong.MaxValue,
                "rest", _mainCamera != null ? (Vector2)_mainCamera.WorldToViewportPoint(_restWorld) : Vector2.negativeInfinity));
            IsHovered = true;
            canvasObject.sortingOrder += HoverOrderRise;
            SetHoverHalo(true);
            onCharacterBarObjectHovered?.Invoke(playerCharacter);
        }

        private void OnButtonUnhovered()
        {
            Transform _visual = HoverVisual;
            _visual.DOKill();
            if (_hasRestPose)
            {
                _visual.DOLocalMove(_restLocalPosition, hoverTweenDuration).SetEase(Ease.OutQuint);
                _visual.DOLocalRotateQuaternion(_restLocalRotation, hoverTweenDuration).SetEase(Ease.OutQuint);
            }
            _visual.DOScale(1f, hoverTweenDuration).SetEase(Ease.OutQuint);
            IsHovered = false;
            canvasObject.sortingOrder -= HoverOrderRise;
            SetHoverHalo(false);
            onCharacterBarObjectUnhovered?.Invoke(playerCharacter);
        }

        // Around the print's paper once it is dressed, around the bare portrait otherwise.
        private void BuildHalo()
        {
            if (_hoverHalo != null) Destroy(_hoverHalo.gameObject);
            Image _edge = _paper != null ? _paper.GetComponent<Image>() : characterImage;
            _hoverHalo = BuildHoverHalo(_edge, hoverHaloSprite, hoverHaloColor, hoverHaloReach * (_paper != null ? 0.6f : 1f));
        }

        /// <summary>
        /// Turns the thumbnail into a print hung from a nail: paper, the portrait inside its edge, light and shade on it, its
        /// shadow on the cork. The root turns and grows around the nail.
        /// </summary>
        public void DressAsPrint(RoleBoardArt _art, RoleBoardPlan _plan)
        {
            float _size = _plan.PrintSize;
            var _root = (RectTransform)transform;
            _root.pivot = new Vector2(0.5f, 1f - _plan.NailInset / _size);
            _root.sizeDelta = new Vector2(_size, _size);
            var _visual = (RectTransform)HoverVisual;
            Centre(_visual, _size);
            RectTransform _picture = characterImage.rectTransform;
            Centre(_picture, _size * (1f - 2f * _art.paperEdge));
            characterImage.color = Color.white;

            RectTransform _shadow = AddPart(_visual, "Shadow", _art.printShadow, _art.material, _size * 2f);
            _paper = AddPart(_visual, "Paper", _art.paper, _art.material, _size);
            RectTransform _shade = AddPart(_visual, "Shade", _art.shade, _art.material, _size);
            _nail = AddPart(_visual, "Nail", _art.nail, _art.material, RoleBoard.NailPictureSize(_art, _plan));
            _nail.anchoredPosition = new Vector2(0f, _size * 0.5f - _plan.NailInset);
            // Back to front: shadow, paper, portrait, shade, then what the prefab already holds (time left, marks), the nail.
            _shadow.SetSiblingIndex(0);
            _paper.SetSiblingIndex(1);
            _picture.SetSiblingIndex(2);
            _shade.SetSiblingIndex(3);
            _nail.SetAsLastSibling();

            CharacterBarIconStack _marks = GetComponentInChildren<CharacterBarIconStack>(true);
            if (_marks != null)
            {
                // In the print's lower left corner, a third of its width (the mockup's lotus).
                var _corner = (RectTransform)_marks.transform;
                _corner.anchorMin = _corner.anchorMax = Vector2.zero;
                _corner.anchoredPosition = new Vector2(_size * 0.01f, _size * 0.01f);
                _corner.localScale = Vector3.one * (_size * MarkShare / MarkSize);
            }
            TryGetComponent(out _awakenTimer);
            _litParts.Clear();
            _litParts.Add(_paper.GetComponent<CanvasRenderer>());
            _litParts.Add(characterImage.canvasRenderer);
            if (_hoverHalo != null) BuildHalo(); // built around the bare portrait by Start, when that ran first
        }

        private const float MarkShare = 0.36f;
        private const float MarkSize = 22f; // CharacterBarObject.prefab, IconTemplate

        /// <summary>How bright the print is: less while another role is awake.</summary>
        public void SetLight(float _share)
        {
            if (Mathf.Approximately(_light, _share)) return;
            _light = _share;
            var _tint = new Color(_share, _share, _share, 1f);
            foreach (CanvasRenderer _part in _litParts)
            {
                if (_part != null) _part.SetColor(_tint);
            }
        }

        private static void Centre(RectTransform _rect, float _size)
        {
            _rect.anchorMin = _rect.anchorMax = _rect.pivot = new Vector2(0.5f, 0.5f);
            _rect.anchoredPosition = Vector2.zero;
            _rect.sizeDelta = new Vector2(_size, _size);
        }

        private static RectTransform AddPart(RectTransform _parent, string _name, Sprite _sprite, Material _material, float _size)
        {
            var _go = new GameObject(_name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _go.layer = _parent.gameObject.layer;
            var _rect = (RectTransform)_go.transform;
            _rect.SetParent(_parent, false);
            Centre(_rect, _size);
            var _image = _go.GetComponent<Image>();
            _image.sprite = _sprite;
            _image.material = _material;
            _image.raycastTarget = false;
            return _rect;
        }

        // The halo is a child of the portrait image: it lifts and turns with it. Its sprite is transparent inside the
        // line, so drawn on top it only rims the portrait. Never a raycast target (the button stays the portrait).
        private static Image BuildHoverHalo(Image _portrait, Sprite _sprite, Color _color, float _reachShare)
        {
            // In the portrait's own units: its canvas may be scaled in the world.
            float _reach = Mathf.Max(0.0001f, ((RectTransform)_portrait.transform).rect.width * _reachShare);
            var _go = new GameObject("HoverHalo", typeof(RectTransform), typeof(Image));
            var _rect = (RectTransform)_go.transform;
            _rect.SetParent(_portrait.transform, false);
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = Vector2.one;
            _rect.offsetMin = new Vector2(-_reach, -_reach);
            _rect.offsetMax = new Vector2(_reach, _reach);
            var _image = _go.GetComponent<Image>();
            _image.sprite = _sprite;
            _image.type = Image.Type.Sliced;
            // The sprite's glow is 40 px wide outside its line: scale its borders so the glow spans _reach.
            _image.pixelsPerUnitMultiplier = 40f / _reach;
            _image.raycastTarget = false;
            _image.color = new Color(_color.r, _color.g, _color.b, 0f);
            return _image;
        }

        private void SetHoverHalo(bool _on)
        {
            if (_hoverHalo == null) return;
            _hoverHalo.DOKill();
            _hoverHalo.DOFade(_on ? 1f : 0f, hoverTweenDuration * 0.6f).SetLink(_hoverHalo.gameObject);
        }

        private void EnsureCamera()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }
        }

        // Over the threads (RoleBoard, order 0): the prints rest at -1.
        private const int HoverOrderRise = 2;

        /// <summary>
        /// Where a print goes under the pointer: a little toward the eye and toward the middle of the screen, and the scale
        /// that makes it look <paramref name="_growthSeen"/> times bigger from there. The same on the table (14 metres from
        /// the camera) and on the day's row (2 metres).
        /// </summary>
        public static Vector3 LiftedPose(Vector3 _rest, Vector3 _eye, Vector3 _eyeUp, float _height, float _viewportY,
            float _growthSeen, float _approach, float _slide, out float _scale)
        {
            _scale = _growthSeen * (1f - _approach);
            float _way = _viewportY > 0.5f ? -1f : 1f;
            return Vector3.Lerp(_rest, _eye, _approach) + _eyeUp * (_way * _slide * _height);
        }

        // Rotation that turns the visual to face the camera head-on. Forward points away from the camera
        // (the world-space UI front is visible from the opposite side), and the camera's up keeps text upright.
        private Quaternion GetFaceCameraRotation()
        {
            Transform _visual = HoverVisual;
            Vector3 _awayFromCamera = _visual.position - _mainCamera.transform.position;
            return Quaternion.LookRotation(_awayFromCamera, _mainCamera.transform.up);
        }
        
        public void SetCharacter(Character _character)
        {
            UnsubscribeFromCharacterEvents();
            playerCharacter = _character;
            SubscribeToCharacterEvents();
            UpdateCharacter();
        }

        private bool isSubscribedToCharacter = false;
        private void SubscribeToCharacterEvents()
        {
            if (playerCharacter == null || isSubscribedToCharacter) return;
            playerCharacter.onRoleUpdated += OnCharacterRoleUpdated;

            isSubscribedToCharacter = true;
        }
        private void UnsubscribeFromCharacterEvents()
        {
            if (playerCharacter == null || !isSubscribedToCharacter) return;
            playerCharacter.onRoleUpdated -= OnCharacterRoleUpdated;

            isSubscribedToCharacter = false;
        }
        private void OnDestroy()
        {
            // Teardown hygiene (project rule: NetworkManager.Singleton may be null in OnDestroy during
            // shutdown). At game-end / return-to-menu the CompositionRoot registry can already be cleared
            // (ResetSessionStatics) or the Singleton gone before these bar objects are destroyed, so
            // CompositionRoot.For(...).GameInfoRevealer would NRE. Null-guard the unsubscribe.
            if (NetworkManager.Singleton != null)
            {
                var _revealer = CompositionRoot.For(NetworkManager.Singleton).GameInfoRevealer;
                if (_revealer != null)
                {
                    _revealer.onCharacterInfoRevealedChanged -= DoUpdateCharacter;
                }
            }
            if (_identitySource != null) _identitySource.onLocalIdentityChanged -= DoUpdateCharacter;
            UnsubscribeFromCharacterEvents();
        }
        private void OnCharacterRoleUpdated()
        {
            UpdateCharacter();
        }

        private void UpdateCharacter()
        {
            characterImage.sprite = portraitTable.GetSquare(playerCharacter.GetRole().rolePortrait);
            ShowKnownFake(IsKnownFake());
        }

        // The local player (or the bot the host possesses) was told this role is fake.
        private bool IsKnownFake()
        {
            if (playerCharacter == null || !playerCharacter.isFake || NetworkManager.Singleton == null) return false;
            GameInfoRevealer _revealer = CompositionRoot.For(NetworkManager.Singleton).GameInfoRevealer;
            return _revealer != null &&
                   _revealer.GetCharacterInfo(playerCharacter.ownerClientId.Value).isFakeRevealed > RevealLevel.False;
        }

        // Greyscale portrait + a hover tooltip saying it is fake.
        private void ShowKnownFake(bool _knownFake)
        {
            if (characterImage == null) return;
            if (!_baseMaterialCaptured)
            {
                _baseMaterial = characterImage.material == characterImage.defaultMaterial ? null : characterImage.material;
                _baseMaterialCaptured = true;
            }
            characterImage.material = _knownFake && knownFakeMaterial != null ? knownFakeMaterial : _baseMaterial;

            // One bubble per portrait (T9, H2): « Rôle factice » when the local player knows it is fake, then the
            // meaning of every mark on it (the Orpheline's bear, the Messager's phone, the eye, the corrupted lotus).
            // Nothing to say, no bubble.
            if (_knownFakeTooltip == null)
            {
                _knownFakeTooltip = gameObject.AddComponent<HoverTooltipComponent>();
                _knownFakeTooltip.SetTooltipDescription(PortraitTooltipText);
            }
            _isKnownFake = _knownFake;
            _knownFakeTooltip.SetTooltipTitle(_knownFake ? KnownFakeTooltipTitle : string.Empty);
        }

        private bool _isKnownFake;

        private List<MarksTooltipText.Mark> PortraitMarks()
        {
            var _marks = new List<MarksTooltipText.Mark>();
            CharacterBarIconStack _stack = GetComponentInChildren<CharacterBarIconStack>(true);
            if (_stack == null) return _marks;
            foreach (Sprite _sprite in _stack.CurrentSprites())
            {
                MarksTooltipText.Mark? _mark = MarksTooltipText.ForPortraitIcon(_sprite);
                if (_mark.HasValue) _marks.Add(_mark.Value);
            }
            return _marks;
        }

        private string PortraitTooltipText()
        {
            string _marks = MarksTooltipText.Rows(PortraitMarks());
            if (!_isKnownFake) return _marks;
            string _fake = Loc.Tr(KnownFakeTooltipDescription);
            return string.IsNullOrEmpty(_marks) ? _fake : _fake + "\n\n" + _marks;
        }
        
        private void DoUpdateCharacter()
        {
            UpdateCharacter();
        }
    }
}