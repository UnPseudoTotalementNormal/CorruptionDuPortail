using Characters;
using CorruptionDuPortail.Domain.Localization;
using Diagnostics.Logs;
using GameLogic;
using GameLogic.GameStates;
using Localization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace UI.RoleCard
{
    /// <summary>
    /// The local player's role on the right of the screen during the night (Wouh, « Liste en vrac » point 1: « mettre à
    /// droite pendant la nuit ton rôle avec le texte qu'il fait »; maquettes role-nuit v1: R1 the whole sheet, Q1 all
    /// night long, V1 the victory condition at the top; Poyo's remark on Q1, a way to hide and show it smoothly, is
    /// maquettes role-nuit v2 B3: the key R).
    ///
    /// A parchment sheet under the counters, written like the grimoire page (<see cref="RoleSheet"/>: Wouh's passive
    /// lines, the active powers, no stolen copy nor power granted during the game), shown from nightfall to daybreak
    /// even while the player sleeps. R slides it off the screen and back (shown with the other keys top left, see
    /// KeyHintsHud); the choice is kept from one night and one game to the next.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class NightRoleSheetController : MonoBehaviour
    {
        private const string OffClass = "night-role--off";
        private const string HiddenClass = "night-role--hidden";
        private const string HiddenPref = "cdp.nightRoleSheet.hidden";
        private const long FadeOutMs = 400; // the slide's fade (NightRoleSheet.uss) before display:none
        private const int LongNameThreshold = 16;

        [SerializeField] private UIDocument document;
        // Lane A: scene-wired in GameScene, like LetterLamp.
        [SerializeField] private GameManager gameManager;
        [SerializeField] private CharacterManager characterManager;
        [Tooltip("Faction presentation data (name, mark, colour). Wire the FactionDatabase asset.")]
        [SerializeField] private FactionDatabase factionDatabase;
        [Tooltip("Resolves role.rolePortrait -> Sprite. Wire the PortraitTable asset.")]
        [SerializeField] private PortraitTable portraitTable;
        [Tooltip("The designer's per-role passive lines. Wire the RoleCardTexts asset.")]
        [SerializeField] private RoleCardTexts roleCardTexts;
        [Tooltip("Slides the sheet away and back (maquettes role-nuit v2 B3).")]
        [SerializeField] private Key toggleKey = Key.R;
        [Tooltip("The scene camera (CameraBrain): it draws the sheet behind everything, under the selection blur.")]
        [SerializeField] private Camera sceneCamera;
        [Tooltip("The shared FrostCanvas CanvasGroup: while the blur is up, the sheet under it takes no pointer.")]
        [SerializeField] private CanvasGroup frostCanvasGroup;
        [Tooltip("UI/Premultiplied: shows the sheet's texture without darkening its soft edges.")]
        [SerializeField] private Shader premultipliedShader;

        private IGameStateQuery Query => gameManager;
        private IGameLoop Loop => gameManager;
        private ICharacterQuery CharacterQuery => characterManager;

        private VisualElement _root;
        private VisualElement _slide;
        private VisualElement _identity;
        private VisualElement _divider;
        private VisualElement _kit;
        private UI.RoleBook.RoleSheetKeywords _keywords;
        private NightRoleSheetBackdrop _backdrop;
        private bool _subscribed;
        private bool _night;
        private bool _hidden;
        private Role _boundRole;

        /// <summary>True while the sheet is up on screen (night, not slid away). Autoplay checks.</summary>
        public bool IsShown => _night && !_hidden && _boundRole != null;

        /// <summary>True when the player slid the sheet away.</summary>
        public bool IsSlidAway => _hidden;

        /// <summary>The key that slides the sheet away and back (shown by the key hints).</summary>
        public Key ToggleKey => toggleKey;

        /// <summary>True when the key does something: at night, with a role on the sheet (the key hints show it then).</summary>
        public bool IsAvailable => _night && _boundRole != null;

        /// <summary>The role written on the sheet, null when none (autoplay checks).</summary>
        public Role BoundRole => _boundRole;

        /// <summary>Draws the sheet behind everything (autoplay checks).</summary>
        public NightRoleSheetBackdrop Backdrop => _backdrop;

        /// <summary>Night = the table view: the awakening and its recap.</summary>
        public static bool IsNight(GameState state) => state is AwakeningState || state is AwakeningRecapState;

        private void OnEnable()
        {
            Loc.LanguageChanged += OnLanguageChanged;
            if (document == null) document = GetComponent<UIDocument>();
            // Before the tree is read: the sheet moves to its own panel, drawn by the scene camera behind everything.
            _backdrop ??= new NightRoleSheetBackdrop(document, sceneCamera, premultipliedShader, frostCanvasGroup);
            _backdrop.Install();
            TryInitialize();
        }

        private void OnDisable()
        {
            Loc.LanguageChanged -= OnLanguageChanged;
            _backdrop?.Uninstall();
        }

        private void Start()
        {
            TryInitialize();
            if (gameManager == null || characterManager == null)
            {
                GameLog.Warn("ui", "ui.nightrole.unwired", "gameManager", gameManager != null, "characterManager", characterManager != null);
                return;
            }
            Loop.onGameStarted += OnGameStarted;
            Query.currentGameStateIndex.OnValueChanged += OnGameStateChanged;
            _subscribed = true;
            Evaluate("start");
        }

        private void OnDestroy()
        {
            if (!_subscribed || gameManager == null) return;
            Loop.onGameStarted -= OnGameStarted;
            Query.currentGameStateIndex.OnValueChanged -= OnGameStateChanged;
        }

        private void TryInitialize()
        {
            if (_root != null) return;
            if (document == null) document = GetComponent<UIDocument>();
            _root = document != null ? document.rootVisualElement?.Q<VisualElement>("night-role") : null;
            if (_root == null) return;

            _slide = _root.Q<VisualElement>("night-role-slide");
            _identity = _root.Q<VisualElement>("night-role-identity");
            _divider = _root.Q<VisualElement>("night-role-divider");
            _kit = _root.Q<VisualElement>("night-role-kit");
            // Its vocabulary words open the book (maquettes mots-livre v1: S1 C2 W1); the card goes on the sheet's left.
            _keywords = new UI.RoleBook.RoleSheetKeywords(_root, _root.Q<VisualElement>("night-role-sheet"), "night-sheet", () => IsShown);

            _hidden = PlayerPrefs.GetInt(HiddenPref, 0) == 1;
            _root.EnableInClassList(HiddenClass, _hidden);
            _slide.style.display = DisplayStyle.None;
            _slide.style.visibility = _hidden ? Visibility.Hidden : Visibility.Visible;
        }

        private void OnGameStarted() => Evaluate("game-started");

        private void OnGameStateChanged(int _previous, int _current) => Evaluate("state");

        private void OnLanguageChanged()
        {
            if (_boundRole != null) Bind(_boundRole);
        }

        // Shows the sheet at nightfall (written with the role the local player has now: l'Incomplet may have changed)
        // and takes it away at daybreak.
        private void Evaluate(string reason)
        {
            if (_root == null || gameManager == null) return;
            GameState state = Query.GetGameState(Query.currentGameStateIndex.Value);
            bool night = IsNight(state);
            string stateName = state != null ? state.GetType().Name : "none";
            if (night == _night && (!night || _boundRole != null)) return;

            if (night)
            {
                _night = true;
                Character local = CharacterQuery.GetLocalCharacter(false);
                if (local == null || local.role == null)
                {
                    GameLog.Warn("ui", "ui.nightrole.no-role", "reason", reason, "character", local != null, "state", stateName);
                    return;
                }
                Bind(local.role);
                Show();
                GameLog.Guarded(() => GameLog.Info("ui", "ui.nightrole.show", "reason", reason,
                    "role", local.role.roleName.ToString(), "hidden", _hidden, "state", stateName));
            }
            else
            {
                _night = false;
                Hide();
                GameLog.Info("ui", "ui.nightrole.off", "reason", reason, "state", stateName);
            }
        }

        private void Show()
        {
            _slide.style.display = DisplayStyle.Flex;
            // Next frame, so the fade runs from the "off" style.
            _root.schedule.Execute(() => { if (_night) _root.RemoveFromClassList(OffClass); });
        }

        private void Hide()
        {
            _keywords?.Hide();
            _root.AddToClassList(OffClass);
            _root.schedule.Execute(() => { if (!_night) _slide.style.display = DisplayStyle.None; }).ExecuteLater(FadeOutMs);
        }

        // R, at night only, never while typing (every "r" of a chat message).
        private void Update()
        {
            _backdrop?.Tick();
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard[toggleKey].wasPressedThisFrame) return;
            if (!IsAvailable) return; // by day the key does nothing and no hint shows it
            if (Presentation.DayScreenRows.IsTyping()) return;
            if (UI.KeyHints.PauseMenuInput.GamePaused)
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.nightsheet.refused", "reason", "paused");
                return;
            }
            Toggle("key");
        }

        /// <summary>Slides the sheet off the screen, or back.</summary>
        public void Toggle(string source = "code")
        {
            if (_root == null) return;
            _hidden = !_hidden;
            _keywords?.Hide();
            PlayerPrefs.SetInt(HiddenPref, _hidden ? 1 : 0);
            _root.EnableInClassList(HiddenClass, _hidden);
            // Faded out, the sheet would still catch the clicks on the table's edge: invisible once it has slid away.
            if (!_hidden) _slide.style.visibility = Visibility.Visible;
            else _root.schedule.Execute(() => { if (_hidden) _slide.style.visibility = Visibility.Hidden; }).ExecuteLater(FadeOutMs + 30);
            GameLog.Info("ui", "ui.nightrole.toggle", "hidden", _hidden, "night", _night, "source", source);
        }

        private void Bind(Role role)
        {
            _boundRole = role;
            var assets = new RoleSheetAssets(factionDatabase, portraitTable, roleCardTexts);
            _keywords?.Hide();
            Fill(role, assets, _identity, _kit, _keywords != null ? _keywords.Text : null);
            _divider.style.unityBackgroundImageTintColor = RoleSheet.InkOf(RoleSheet.FactionColor(assets, role.factionType));
        }

        /// <summary>
        /// Writes the role into the two hosts: its portrait, name and camp, then the grimoire's kit (victory condition,
        /// passives, powers). Static so the EditMode tests read what a player would. <paramref name="text"/> writes the
        /// sheet's text (in game: its vocabulary words as links); null = <see cref="RoleSheet.LotusText"/>.
        /// </summary>
        public static void Fill(Role role, RoleSheetAssets assets, VisualElement identity, VisualElement kit,
            RoleSheet.TextBuilder text = null)
        {
            Color faction = RoleSheet.FactionColor(assets, role.factionType);
            Color ink = RoleSheet.InkOf(faction);
            identity.Clear();

            var portrait = new VisualElement { name = "night-role-portrait" };
            portrait.AddToClassList("night-role__portrait");
            Sprite sprite = assets.Portraits != null ? assets.Portraits.Get(role.rolePortrait) : null;
            if (sprite != null) portrait.style.backgroundImage = new StyleBackground(sprite);
            portrait.style.borderTopColor = faction;
            portrait.style.borderBottomColor = faction;
            portrait.style.borderLeftColor = faction;
            portrait.style.borderRightColor = faction;
            identity.Add(portrait);

            var names = new VisualElement();
            names.AddToClassList("night-role__names");
            string roleName = Loc.Tr(role.roleName.ToString());
            var name = new Label(roleName) { name = "night-role-name" }; // loc-ok: roleName went through Loc.Tr, the name is an element id
            name.AddToClassList("night-role__name");
            name.EnableInClassList("night-role__name--long", roleName.Length > LongNameThreshold);
            name.style.color = ink;
            names.Add(name);

            var factionRow = new VisualElement();
            factionRow.AddToClassList("night-role__faction-row");
            FactionData data = assets.Faction(role.factionType);
            if (data != null && data.icon != null)
            {
                var logo = new VisualElement();
                logo.AddToClassList("night-role__faction-icon");
                logo.style.backgroundImage = new StyleBackground(data.icon);
                factionRow.Add(logo);
            }
            var factionLabel = new Label(data != null ? Loc.Tr(data.displayName) : role.factionType.ToString()) { name = "night-role-faction" }; // loc-ok: element id, the text went through Loc.Tr
            factionLabel.AddToClassList("night-role__faction");
            factionRow.Add(factionLabel);
            names.Add(factionRow);
            identity.Add(names);

            kit.Clear();
            kit.Add(RoleSheet.BuildKit(role, assets, text ?? RoleSheet.LotusText));
        }
    }
}
