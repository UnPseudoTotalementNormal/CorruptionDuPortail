using Localization;
using CorruptionDuPortail.Domain.Localization;
#region

using System;
using System.Collections.Generic;
using Characters;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using GameLogic.GameStates;
using UI.LobbyRoles;
using UI.RoleCard;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

#endregion

namespace UI.RoleBook
{
    /// <summary>
    /// The role book (RoleBook.uxml): a leather-bound grimoire, browsable outside any game (main menu) and during one
    /// (pause menu). It opens on the rules (the turn drawn as a circle) and the vocabulary, then one spread per playable
    /// role: left page = the role's card, faction mark, name, faction and difficulty; right page = how it wins, its
    /// passives and powers. Role pages come from <see cref="RoleSheet"/>, shared with the night's role sheet (maquettes
    /// livre-personnages v1: F1 one book, R2, V1, M1 + M2, P1, A1 + A2).
    ///
    /// It is also the game's only role page: a character of the bar, a card of the lobby tablet and a role's name in the
    /// tablet's table all open it there (<see cref="OpenAtRole"/>). Asked for one precise page it opens fast: the cover
    /// in 0.3 s and, over its end, one sheet falling on the page (maquettes livre-fiche v1: O2 + O3 together, F0).
    ///
    /// The vocabulary words of every page are underlined: hovering one shows its card, clicking one turns to it in the
    /// vocabulary, and a « Retour » ribbon brings back the page left. A role name in the night order opens its page.
    ///
    /// The book opens by swinging its cover around the spine; pages turn with flipping sheets (dog-eared corners,
    /// arrows / Q D keys); the ribbons open their chapter (Règles, Vocabulaire, then the factions); Échap, the close tab
    /// or a click outside closes it. Turns asked in a row put several sheets in the air at once, and a jump to a far page
    /// riffles a few; turning back while sheets are in the air lands them at once first.
    ///
    /// The roles are the authored attribution pool (RoleAttributionState asset), the same list the lobby tablet
    /// offers; the night order is the AwakeningState asset; no network, no game state.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class RoleBookController : MonoBehaviour, IRoleBookKeywordHost
    {
        private const string HiddenClass = "cdp-is-hidden";
        private const string CollapsedClass = "cdp-is-collapsed";
        private const string RibbonClass = "role-book__ribbon";
        private const string RibbonActiveClass = "role-book__ribbon--active";
        private const string RibbonBackClass = "role-book__ribbon--back";
        private const string RibbonIconClass = "role-book__ribbon-icon";
        private const string RibbonLabelClass = "role-book__ribbon-label";
        private const string RulesTab = "rules";
        private const string VocabularyTab = "vocabulary";
        private const float CardWidth = 300f;
        private const int OpenDurationMs = 760;
        // Opened on a precise page: the same cover, fast, and the sheet that leads there lifts as the cover passes the spine.
        private const int QuickOpenDurationMs = 300;
        private const int QuickFadeInMs = 110;
        private const int FallDelayMs = 150;
        private const int FallDurationMs = 400;
        private const int TurnDurationMs = 780;
        private const int StackedDurationMs = 640;  // a sheet turned while others are still in the air
        private const int RiffleDurationMs = 600;   // the sheets of a jump to a farther page
        private const int RiffleSheets = 4;
        private const int RiffleStaggerMs = 90;
        private const int MaxSheets = 6;            // more in the air: the oldest lands at once
        private const int MinLandGapMs = 70;
        private const int FadeInMs = 160;           // the whole book, as one picture (filter), never layer by layer
        private const int FadeOutMs = 200;
        private const long CollapseDelayMs = 260;
        // The turning sheet: strips across the page; how far the free edge leads the spine (curl); spine overlap of a page.
        private const int Strips = 20;
        private const float Curl = 0.55f;
        private const float PageOverlap = 6f; // .role-book__page--left/right margins: each page dives 6px under the spine
        private const float CastShadowWidth = 170f;
        private const float Lift = 0.05f;     // perspective: a strip standing up looks this much taller (it comes at the eye)

        // Rules leather for the two chapters before the roles (no faction colour).
        private static readonly Color RulesRibbon = new Color(0.43f, 0.27f, 0.15f);
        private static readonly Color VocabularyRibbon = new Color(0.29f, 0.18f, 0.11f);
        private static readonly Color BackRibbon = new Color(0.36f, 0.22f, 0.12f);

        [SerializeField] private UIDocument document;

        [Tooltip("The authored role pool: the book shows its roles, like the lobby tablet.")]
        [SerializeField] private RoleAttributionState rolePool;

        [Tooltip("Faction names, icons and colours (pages, logos, ribbons).")]
        [SerializeField] private FactionDatabase factionDatabase;

        [Tooltip("Role portraits for the card on the left page.")]
        [SerializeField] private PortraitTable portraitTable;

        [Tooltip("The designer's passive lines, as on the in-game role overlay.")]
        [SerializeField] private RoleCardTexts roleCardTexts;

        [Tooltip("The night order the rules show (the game's AwakeningState asset).")]
        [SerializeField] private AwakeningState awakeningState;

        /// <summary>One double page: its chapter (ribbon), the role it shows if any, and its two pages.</summary>
        private sealed class Spread
        {
            public string Tab;
            public string Name;
            public Role Role;
            public Func<VisualElement> Left;
            public Func<VisualElement> Right;
        }

        private readonly List<Spread> _spreads = new();
        private readonly List<Role> _roles = new();
        private readonly Dictionary<string, VisualElement> _ribbons = new();
        private VisualElement _root;
        private VisualElement _stage;
        private VisualElement _cover;
        private VisualElement _boardLeft;
        private VisualElement _leftPage;
        private VisualElement _rightPage;
        private VisualElement _leftContent;
        private VisualElement _rightContent;
        private Label _leftFolio;
        private Label _rightFolio;
        private VisualElement _cornerLeft;
        private VisualElement _cornerRight;
        private VisualElement _pagesArea;
        private VisualElement _flipRight;  // turning sheets over the right half, then over the left half
        private VisualElement _flipLeft;
        private VisualElement _ribbonHost;
        private VisualElement _backRibbon;
        private VisualElement _keywordCard;
        private Label _turnTimer;
        private int _turnSecondsShown = -1;
        private string _keywordShown;
        private int _backTarget = -1;
        private string _highlight;
        private int _current;
        private bool _initialized;
        private bool _open;

        // The running opening (cover swing): its finish action jumps it to its end state at once.
        private Tween _animation;
        // A quick opening waiting for its first frames (see StepPreparation): nothing moves yet.
        private enum Preparing { No, Layout, Print }
        private Preparing _preparing;
        private int _preparingFrom;
        private const int LayoutFrames = 10;
        // The running opening's own measure, logged once at its end: is it seen, or eaten by a slow frame?
        private double _openingAsked, _openingFrameAt, _openingWorstFrame, _openingWait;
        private int _openingFrames;

        // The sheets in the air, oldest first, moved by one scheduler tick.
        private readonly List<Sheet> _sheets = new();
        private IVisualElementScheduledItem _ticker;
        private Tween _fadeOut;

        private RoleSheetAssets Assets => new RoleSheetAssets(factionDatabase, portraitTable, roleCardTexts);

        public bool IsOpen => _open;

        private static int s_lastOpenFrame = -10;

        /// <summary>
        /// True while a book is open, and on the frame it closes: Échap closes the book alone, whatever order the
        /// screens under it read the key in.
        /// </summary>
        public static bool HoldsEscape => Time.frameCount - s_lastOpenFrame <= 1;

        /// <summary>True while a book is open: the arrows turn its pages only, and it says the time left itself.</summary>
        public static bool IsOnScreen => HoldsEscape;

        /// <summary>The spread shown, from 0 (autoplay checks).</summary>
        public int CurrentSpread => _current;

        /// <summary>What it shows: a role's authored name, or the chapter's page (autoplay checks).</summary>
        public string CurrentPage => _current < _spreads.Count ? _spreads[_current].Name : null;

        /// <summary>The cover or a sheet is still moving (autoplay checks).</summary>
        public bool IsMoving => _preparing != Preparing.No || _animation != null || _sheets.Count > 0;

        /// <summary>Raised when the book opens / closes (the main menu hides its own buttons meanwhile).</summary>
        public event Action Opened;
        public event Action Closed;

        private void OnEnable()
        {
            Loc.LanguageChanged += OnLanguageChanged;
            TryInitialize();
        }

        private void OnDisable()
        {
            Loc.LanguageChanged -= OnLanguageChanged;
            foreach (Sheet sheet in _sheets) sheet.Print?.Dispose(); // the scene leaves with a sheet in the air
        }

        // T36: the cover comes from the UXML, the ribbons and the two pages are written again.
        private void OnLanguageChanged()
        {
            if (!_initialized) return;
            LocalizedUitk.Localize(_root);
            HideKeywordCard();
            BuildRibbons();
            if (_spreads.Count == 0) return;
            int page = Mathf.Clamp(_current, 0, _spreads.Count - 1);
            SetLeft(page);
            SetRight(page);
            RefreshChrome();
        }

        // UIDocument builds its tree in its own OnEnable (order not guaranteed): Start is the fallback.
        private void Start() => TryInitialize();

        private void TryInitialize()
        {
            if (_initialized) return;
            if (document == null) document = GetComponent<UIDocument>();
            _root = document != null ? document.rootVisualElement?.Q<VisualElement>("role-book") : null;
            if (_root == null) return;

            _stage = _root.Q<VisualElement>("book-stage");
            _cover = _root.Q<VisualElement>("book-cover");
            _boardLeft = _root.Q<VisualElement>("board-left");
            _leftPage = _root.Q<VisualElement>("page-left");
            _rightPage = _root.Q<VisualElement>("page-right");
            _leftContent = _root.Q<VisualElement>("page-left-content");
            _rightContent = _root.Q<VisualElement>("page-right-content");
            _leftFolio = _root.Q<Label>("page-left-number");
            _rightFolio = _root.Q<Label>("page-right-number");
            _cornerLeft = _root.Q<VisualElement>("corner-left");
            _cornerRight = _root.Q<VisualElement>("corner-right");
            _pagesArea = _root.Q<VisualElement>("book-pages");
            _flipRight = _root.Q<VisualElement>("book-flip-right");
            _flipLeft = _root.Q<VisualElement>("book-flip-left");
            _ribbonHost = _root.Q<VisualElement>("book-ribbons");
            _keywordCard = _root.Q<VisualElement>("book-keyword-card");
            _turnTimer = _root.Q<Label>("book-turn-timer");

            _cornerLeft.RegisterCallback<ClickEvent>(_ => TurnPage(-1));
            _cornerLeft.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
            _cornerRight.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
            _cornerRight.RegisterCallback<ClickEvent>(_ => TurnPage(1));
            _root.Q<Button>("book-close").clicked += Close;
            // A click on the dark backdrop (not on the book) closes it.
            _root.RegisterCallback<PointerDownEvent>(evt => { if (evt.target == _root) Close(); });

            BuildSpreads();
            BuildRibbons();
            LocalizedUitk.Localize(_root); // the cover written in RoleBook.uxml
            _root.pickingMode = PickingMode.Ignore;
            _initialized = true;
        }

        private void BuildSpreads()
        {
            _roles.Clear();
            _spreads.Clear();
            var roles = new List<Role>();
            if (rolePool != null)
                foreach (RoleDataObject rdo in rolePool.roleAttributionDictionary.Keys)
                {
                    Role role = LobbyRoleDetail.From(rdo);
                    if (role != null) roles.Add(role);
                }
            else
                GameLog.Warn("ui", "ui.rolebook.no-pool");
            _roles.AddRange(RoleBookPages.Order(roles, r => r.factionType));

            // Built on demand (language, assets of the moment): a spread is only its builders.
            RoleBookRules Rules() => new RoleBookRules(_roles, awakeningState, Assets, this, OpenRole);
            Add(RulesTab, "rules-1", () => Rules().GoalAndCamps(), () => Rules().TurnCircle());
            Add(RulesTab, "rules-2", () => Rules().Night(), () => Rules().FastNightAndVote());
            Add(RulesTab, "rules-3", () => Rules().ChainsAndCorruption(), () => Rules().Portal());
            Add(VocabularyTab, "vocabulary", () => Rules().Vocabulary().left, () => Rules().Vocabulary().right);
            foreach (Role role in _roles)
            {
                Role page = role;
                _spreads.Add(new Spread
                {
                    Tab = page.factionType.ToString(),
                    Name = page.roleName.ToString(),
                    Role = page,
                    Left = () => RoleSheet.BuildIdentity(page, Assets, CardWidth),
                    Right = () => RoleSheet.BuildKit(page, Assets, Flow)
                });
            }

            void Add(string tab, string name, Func<VisualElement> left, Func<VisualElement> right) =>
                _spreads.Add(new Spread { Tab = tab, Name = name, Left = left, Right = right });
        }

        private VisualElement Flow(string text, float size, bool centered, bool italic) =>
            RoleBookTextFlow.Build(text, size, this, centered, italic);

        private void BuildRibbons()
        {
            _ribbonHost.Clear();
            _ribbons.Clear();
            RoleSheetAssets assets = Assets;

            _backRibbon = Ribbon(Loc.Tr("Retour"), null, BackRibbon, GoBack);
            _backRibbon.AddToClassList(RibbonBackClass);
            _backRibbon.style.display = _backTarget >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _ribbonHost.Add(_backRibbon);

            AddTab(RulesTab, Loc.Tr("Règles"), null, RulesRibbon);
            AddTab(VocabularyTab, Loc.Tr("Vocabulaire"), null, VocabularyRibbon);
            foreach (FactionType faction in RoleBookPages.ChapterOrder)
            {
                FactionData data = assets.Faction(faction);
                AddTab(faction.ToString(), data != null ? Loc.Tr(data.displayName) : faction.ToString(), data != null ? data.icon : null,
                    Color.Lerp(RoleSheet.FactionColor(assets, faction), Color.black, 0.35f));
            }

            void AddTab(string tab, string label, Sprite icon, Color colour)
            {
                int first = _spreads.FindIndex(s => s.Tab == tab);
                if (first < 0) return;
                VisualElement ribbon = Ribbon(label, icon, colour, () =>
                {
                    GameLog.Info("ui", "ui.rolebook.tab", "tab", tab);
                    ForgetBack();
                    GoTo(first);
                });
                _ribbonHost.Add(ribbon);
                _ribbons[tab] = ribbon;
            }
        }

        private static VisualElement Ribbon(string text, Sprite icon, Color colour, Action click)
        {
            var ribbon = new VisualElement();
            ribbon.AddToClassList(RibbonClass);
            ribbon.style.unityBackgroundImageTintColor = colour;
            ribbon.RegisterCallback<ClickEvent>(_ => click());
            ribbon.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
            if (icon != null)
            {
                var image = new VisualElement();
                image.AddToClassList(RibbonIconClass);
                image.style.backgroundImage = new StyleBackground(icon);
                image.pickingMode = PickingMode.Ignore;
                ribbon.Add(image);
            }
            var label = new Label(text);
            label.AddToClassList(RibbonLabelClass);
            label.pickingMode = PickingMode.Ignore;
            ribbon.Add(label);
            return ribbon;
        }

        // ------------------------------------------------------------------------------------------ open / close

        /// <summary>Open the book where it was last left (the rules the first time): the cover swings open.</summary>
        public void Open()
        {
            TryInitialize();
            if (_root == null || _spreads.Count == 0 || _open)
            {
                if (!_open)
                {
                    GameLog.Warn("ui", "ui.rolebook.refused", "reason", _root == null ? "no-root" : "no-pages");
                }
                return;
            }

            int page = Mathf.Clamp(_current, 0, _spreads.Count - 1);
            Reveal(page, page);
            PlayOpening(OpenDurationMs, FadeInMs);
            Opened?.Invoke();
        }

        // The book on screen, closed under its cover until the opening plays; leftOf = the spread its left page shows.
        private void Reveal(int page, int leftOf)
        {
            GameLog.Info("ui", "ui.rolebook.open", "pages", _spreads.Count, "page", _spreads[page].Name, "quick", leftOf != page);
            _open = true;
            _root.RemoveFromClassList(CollapsedClass);
            _root.pickingMode = PickingMode.Position;
            _root.schedule.Execute(() => { if (_open) _root.RemoveFromClassList(HiddenClass); });
            _fadeOut = null;
            _openingAsked = Now;
            ShowPages(leftOf, page);
        }

        /// <summary>
        /// Open the book on a role's page (its authored name): a character of the bar, a card of the lobby tablet, a name
        /// in the tablet's table. Already open: turns there. False when the book has no such page.
        /// </summary>
        public bool OpenAtRole(string roleName)
        {
            TryInitialize();
            int page = _spreads.FindIndex(s => s.Role != null && s.Name == roleName);
            if (_root == null || page < 0)
            {
                GameLog.Warn("ui", "ui.rolebook.role.refused", "role", roleName, "reason", _root == null ? "no-root" : "unknown-role");
                return false;
            }
            GameLog.Info("ui", "ui.rolebook.role.open", "role", roleName, "wasOpen", _open);
            ForgetBack();
            OpenAtPage(page);
            return true;
        }

        // Maquettes livre-fiche v1, O2 + O3 together: under the fast cover the book is open one page before, and that
        // page's sheet falls on the one asked, whose right side can be read as soon as the sheet lifts. The sheet is
        // printed first (RoleBookPagePrint), two frames under the still invisible book (StepPreparation).
        private void OpenAtPage(int page)
        {
            if (_open)
            {
                GoTo(page);
                return;
            }
            Reveal(page, page - 1); // never the first spread: the rules and the vocabulary come before the roles
            ApplyOpening(0f, 0f);
            _preparing = Preparing.Layout;
            _preparingFrom = Time.frameCount;
            Opened?.Invoke();
        }

        // One step a frame: the pages get their size, the falling sheet is printed, the clock starts.
        private void StepPreparation()
        {
            if (_preparing == Preparing.No) return;
            if (_preparing == Preparing.Layout)
            {
                if (IsLaidOut)
                {
                    var sheet = new Sheet { From = _current - 1, Target = _current, Forward = true, Start = double.MaxValue, End = double.MaxValue };
                    sheet.Print = PrintSheet(sheet);
                    _sheets.Add(sheet);
                    BuildSheet(sheet);
                    ApplySheet(sheet, 0f);
                    _preparing = Preparing.Print;
                    return;
                }
                if (Time.frameCount - _preparingFrom < LayoutFrames) return;
                GameLog.Warn("ui", "ui.rolebook.sheet.skipped", "reason", "no-layout", "page", _spreads[_current].Name);
                SetLeft(_current); // the cover alone
                Highlight();
            }
            _preparing = Preparing.No;
            foreach (Sheet sheet in _sheets)
            {
                sheet.Print.Freeze();
                sheet.Start = Now + FallDelayMs / 1000.0;
                sheet.End = sheet.Start + FallDurationMs / 1000.0;
            }
            PlayOpening(QuickOpenDurationMs, QuickFadeInMs);
        }

        /// <summary>
        /// Open the book on one vocabulary word, lit (maquettes v1, A2: a click on a word of an in-game tooltip). Already
        /// open: turns there. False when the book does not define the word.
        /// </summary>
        public bool OpenAtWord(string entryId)
        {
            TryInitialize();
            int vocabulary = _spreads.FindIndex(s => s.Tab == VocabularyTab);
            if (_root == null || vocabulary < 0 || RoleBookGlossary.Find(entryId) == null)
            {
                GameLog.Warn("ui", "ui.rolebook.word.refused", "word", entryId, "reason", _root == null ? "no-root" : "unknown-word");
                return false;
            }
            GameLog.Info("ui", "ui.rolebook.word.open", "word", entryId, "wasOpen", _open);
            ForgetBack();
            _highlight = entryId;
            OpenAtPage(vocabulary);
            Highlight();
            return true;
        }

        public void Close()
        {
            if (!_open) return;
            GameLog.Info("ui", "ui.rolebook.close", "page", _spreads[_current].Name);
            FinishAnimation();
            LandAllSheets();
            HideKeywordCard();
            ForgetBack();
            _open = false;
            _root.AddToClassList(HiddenClass);
            _root.pickingMode = PickingMode.Ignore;
            FadeStageOut();
            _root.schedule.Execute(() =>
            {
                if (_open) return;
                _root.AddToClassList(CollapsedClass);
                ShowTurnTimer(TimeLeft.None, -1); // it faded with the book
            }).ExecuteLater(CollapseDelayMs);
            Closed?.Invoke();
        }

        // Closed book = the cover centred on screen; it swings open around the spine (left edge) while the book slides
        // to the centre, then the inside of the cover (left board) and the left page unfold from the spine.
        private void PlayOpening(int durationMs, int fadeInMs)
        {
            void Apply(float t) => ApplyOpening(t, t * durationMs / fadeInMs);

            Apply(0f);
            _openingFrames = 0;
            _openingWorstFrame = 0;
            _openingFrameAt = Now;
            _openingWait = Now - _openingAsked;
            Animate(durationMs, Apply, () => Apply(1f));
        }

        // t = 0: closed; opacity = the whole book's.
        private void ApplyOpening(float t, float opacity)
        {
            float closedShift = -0.25f * _stage.resolvedStyle.width;
            if (float.IsNaN(closedShift) || closedShift == 0f) closedShift = -370f;
            float cover = Mathf.Clamp01(t / 0.5f);
            float page = Mathf.Clamp01((t - 0.5f) / 0.5f);
            _cover.style.display = cover < 1f ? DisplayStyle.Flex : DisplayStyle.None;
            _cover.style.scale = new Scale(new Vector2(1f - Easing.InCubic(cover), 1f));
            var unfold = new Scale(new Vector2(Easing.OutCubic(page), 1f));
            _boardLeft.style.scale = unfold;
            _leftPage.style.scale = unfold;
            _stage.style.translate = new Translate(closedShift * (1f - Easing.InOutCubic(t)), 0);
            SetStageOpacity(Mathf.Clamp01(opacity));
        }

        // ------------------------------------------------------------------------------------------ navigation

        private void Update()
        {
            if (!_open) return;
            s_lastOpenFrame = Time.frameCount;
            StepPreparation();
            UpdateTurnTimer();
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            // Key = physical position (US layout names): aKey / dKey are Q / D on an AZERTY keyboard.
            if (kb.escapeKey.wasPressedThisFrame) Close();
            else if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) TurnPage(-1);
            else if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) TurnPage(1);
        }

        private void TurnPage(int delta)
        {
            int target = RoleBookPages.Turn(_current, delta, _spreads.Count);
            if (target == _current)
            {
                GameLog.Info("ui", "ui.rolebook.turn.refused", "reason", delta < 0 ? "first-page" : "last-page", "page", _spreads[_current].Name);
                return;
            }
            GoTo(target);
        }

        // Turns to a spread: one sheet for the next page, a riffle of a few sheets for a farther one (a ribbon, a word).
        // Asked again while sheets are still turning the same way, the new sheets join them; the other way, the running
        // sheets land at once first.
        private void GoTo(int page)
        {
            if (!_open) return;
            FinishAnimation();
            HideKeywordCard();
            if (page < 0 || page >= _spreads.Count || page == _current) return;

            int from = _current;
            bool forward = page > from;
            if (_sheets.Count > 0 && _sheets[_sheets.Count - 1].Forward != forward)
            {
                GameLog.Info("ui", "ui.rolebook.turn.reversed", "landed", _sheets.Count);
                LandAllSheets();
            }

            if (!IsLaidOut)
            {
                ShowSpread(page);              // no animation
                return;
            }

            List<int> steps = RoleBookPages.RiffleSteps(from, page, RiffleSheets);
            GameLog.Info("ui", "ui.rolebook.turn", "from", _spreads[from].Name, "to", _spreads[page].Name, "sheets", steps.Count, "inFlight", _sheets.Count);
            _current = page;
            // The page under the whole pile is the destination's: the far side waits for each sheet to land on it.
            if (forward) SetRight(page);
            else SetLeft(page);
            RefreshChrome();

            double now = Now;
            int previous = from;
            for (var k = 0; k < steps.Count; k++)
            {
                bool alone = steps.Count == 1 && _sheets.Count == 0;
                double start = now + k * RiffleStaggerMs / 1000.0;
                double duration = (alone ? TurnDurationMs : steps.Count > 1 ? RiffleDurationMs : StackedDurationMs) / 1000.0;
                if (_sheets.Count >= MaxSheets) LandSheet(_sheets[0]);
                // Never land before the sheet under it (its far page would be written over by an older one).
                double end = Math.Max(start + duration, _sheets.Count > 0 ? _sheets[_sheets.Count - 1].End + MinLandGapMs / 1000.0 : 0.0);
                _sheets.Add(new Sheet { From = previous, Target = steps[k], Forward = forward, Start = start, End = end });
                previous = steps[k];
            }
            RunTicker();
        }

        // The pages have a size (NaN on the frame the book leaves display: none, and NaN > 0 is false).
        private bool IsLaidOut => _pagesArea.resolvedStyle.width > 0f && _pagesArea.resolvedStyle.height > 0f;

        /// <summary>Show a spread at once, no animation (also the offscreen capture's entry point).</summary>
        internal void ShowSpread(int page) => ShowPages(page, page);

        private void ShowPages(int leftOf, int page)
        {
            _current = page;
            SetLeft(leftOf);
            SetRight(page);
            ClearFlip();
            _cover.style.display = DisplayStyle.None;
            _cover.style.scale = new Scale(Vector2.one);
            _leftPage.style.scale = new Scale(Vector2.one);
            _boardLeft.style.scale = new Scale(Vector2.one);
            _stage.style.translate = new Translate(0, 0);
            SetStageOpacity(1f);
            RefreshChrome();
        }

        // ------------------------------------------------------------------------------------------ vocabulary words (M1 + M2)

        void IRoleBookKeywordHost.KeywordEntered(string entryId, VisualElement word)
        {
            if (!_open || _animation != null || _sheets.Count > 0) return;
            GlossaryEntry entry = RoleBookGlossary.Find(entryId);
            if (entry == null) return;
            if (_keywordShown != entryId)
            {
                RoleBookKeywordCard.Fill(_keywordCard, entry);
                _keywordShown = entryId;
                GameLog.Info("ui", "ui.rolebook.word.hover", "word", entryId, "page", _spreads[_current].Name);
            }
            _keywordCard.style.display = DisplayStyle.Flex;
            _keywordCard.style.visibility = Visibility.Hidden; // placed once laid out, to know its height
            Rect bound = word.worldBound;
            _keywordCard.schedule.Execute(() => PlaceKeywordCard(bound));
        }

        private void PlaceKeywordCard(Rect wordBound)
        {
            if (_keywordShown == null) return;
            Vector2 at = RoleBookKeywordCard.Place(_root, wordBound, null, _keywordCard.resolvedStyle.height);
            _keywordCard.style.left = at.x;
            _keywordCard.style.top = at.y;
            _keywordCard.style.visibility = Visibility.Visible;
        }

        void IRoleBookKeywordHost.KeywordLeft(string entryId)
        {
            if (_keywordShown == entryId) HideKeywordCard();
        }

        void IRoleBookKeywordHost.KeywordClicked(string entryId)
        {
            int vocabulary = _spreads.FindIndex(s => s.Tab == VocabularyTab);
            GameLog.Info("ui", "ui.rolebook.word.click", "word", entryId, "from", _spreads[_current].Name);
            if (vocabulary < 0) return;
            _highlight = entryId;
            if (_current == vocabulary)
            {
                Highlight();
                return;
            }
            RememberBack();
            GoTo(vocabulary);
            Highlight();
        }

        // A role's name in the night order (a page of the rules).
        private void OpenRole(Role role)
        {
            int page = _spreads.FindIndex(s => s.Role != null && s.Role.roleID == role.roleID);
            GameLog.Info("ui", "ui.rolebook.role.click", "role", role.roleName.ToString(), "found", page >= 0);
            if (page < 0) return;
            RememberBack();
            GoTo(page);
        }

        // ------------------------------------------------------------------------------------------ the time left (N3)

        /// <summary>The countdown the book says above itself.</summary>
        public enum TimeLeft { None, Turn, Vote }

        // Opened while the local player has to act at night, the book says above itself how long is left (maquettes
        // mots-livre v1, N3): the timer goes on behind it, nothing is paused. By day the vote's, the same way: its big
        // number would sit half under the book (VoteStateUI fades it out meanwhile). Otherwise nothing is written there:
        // no reminder of the keys on the book (Poyo, 2026-12-25).
        private void UpdateTurnTimer()
        {
            TimeLeft kind = CurrentTimeLeft(out float left);
            ShowTurnTimer(kind, kind == TimeLeft.None ? -1 : Mathf.CeilToInt(left));
        }

        private TimeLeft _timeLeftShown;

        private void ShowTurnTimer(TimeLeft kind, int seconds)
        {
            if (_turnTimer == null || (seconds == _turnSecondsShown && kind == _timeLeftShown)) return;
            if (kind != _timeLeftShown) GameLog.Info("ui", "ui.rolebook.turn-timer", "shown", kind, "seconds", seconds);
            _turnSecondsShown = seconds;
            _timeLeftShown = kind;
            bool shown = kind != TimeLeft.None;
            _turnTimer.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (shown) _turnTimer.text = TimeLeftText(kind, seconds);
        }

        /// <summary>The line above the book, in the player's language.</summary>
        public static string TimeLeftText(TimeLeft kind, int seconds) => kind == TimeLeft.Vote
            ? Loc.Tr("Vote : encore {0} s", seconds)
            : Loc.Tr("Ton action : encore {0} s", seconds);

        private static TimeLeft CurrentTimeLeft(out float left)
        {
            left = LocalTurnSecondsLeft();
            if (left >= 0f) return TimeLeft.Turn;
            Unity.Netcode.NetworkManager network = Unity.Netcode.NetworkManager.Singleton;
            GameLogic.GameManager game = network != null && network.IsListening ? GameLogic.CompositionRoot.For(network).GameManager : null;
            if (game == null || game.GetGameState(game.currentGameStateIndex.Value) is not VoteState vote) return TimeLeft.None;
            left = Mathf.Max(0f, vote.voteTimer);
            return TimeLeft.Vote;
        }

        // Seconds left of the local player's night turn, -1 when it is not their turn (main menu, day, asleep).
        private static float LocalTurnSecondsLeft()
        {
            Unity.Netcode.NetworkManager network = Unity.Netcode.NetworkManager.Singleton;
            if (network == null || !network.IsListening) return -1f;
            GameLogic.CompositionRoot.Services services = GameLogic.CompositionRoot.For(network);
            GameLogic.GameManager game = services.GameManager;
            if (game == null) return -1f;
            if (game.GetGameState(game.currentGameStateIndex.Value) is not AwakeningState awakening) return -1f;
            Character local = services.CharacterQuery?.GetLocalCharacter(false);
            if (local == null || !local.isAwakened.Value) return -1f;
            return Mathf.Max(0f, awakening.currentAwakeningTimer);
        }

        private void HideKeywordCard()
        {
            _keywordShown = null;
            if (_keywordCard != null) _keywordCard.style.display = DisplayStyle.None;
        }

        // The lit entry: on the vocabulary spread now shown (or about to land), its block is tinted.
        private void Highlight()
        {
            if (_highlight == null) return;
            string name = RoleBookRules.VocabularyEntryPrefix + _highlight;
            VisualElement target = _leftContent.Q<VisualElement>(name) ?? _rightContent.Q<VisualElement>(name);
            _root.Query<VisualElement>(className: RoleBookRules.EntryTargetClass).ForEach(e => e.RemoveFromClassList(RoleBookRules.EntryTargetClass));
            if (target == null) return;
            target.AddToClassList(RoleBookRules.EntryTargetClass);
            (target.GetFirstAncestorOfType<ScrollView>())?.ScrollTo(target);
        }

        private void RememberBack()
        {
            if (_backTarget < 0) _backTarget = _current;
            if (_backRibbon != null) _backRibbon.style.display = DisplayStyle.Flex;
        }

        private void ForgetBack()
        {
            _backTarget = -1;
            if (_backRibbon != null) _backRibbon.style.display = DisplayStyle.None;
        }

        private void GoBack()
        {
            int target = _backTarget;
            GameLog.Info("ui", "ui.rolebook.back", "to", target >= 0 && target < _spreads.Count ? _spreads[target].Name : "none");
            ForgetBack();
            if (target >= 0) GoTo(target);
        }

        // ------------------------------------------------------------------------------------------ page turn

        // A sheet lifts from the side it leaves and turns over the spine, its free edge first so it curls, and lands on
        // the other side; the destination's page was already under it. Several sheets can be in the air at once.
        //
        // A sheet is drawn as vertical strips, each a window on a full copy of the face it shows (recto = the page it
        // leaves, verso = the page it lands as). Each strip rotates around the spine by its own angle (later for strips
        // near the spine), projected as its width (cos); past 90 degrees it shows the verso. Light on each strip and the
        // shadow cast on the page beneath follow the angles.
        //
        // Pile order: on the side the sheets leave, the first to leave is on top; on the side they land, the last to
        // land is. Each strip lives in its sheet's group over the half of the book it is on, and moves when it crosses.
        private sealed class Sheet
        {
            public int From;
            public int Target;
            public bool Forward;
            public double Start;
            public double End;
            public VisualElement SourceGroup;  // over the half the sheet leaves
            public VisualElement LandGroup;    // over the half it lands on
            public VisualElement SourceShadow;
            public VisualElement LandShadow;
            public VisualElement[] Strips;
            public VisualElement[] Rectos;
            public VisualElement[] Versos;
            public VisualElement[] Shades;
            public RoleBookPagePrint Print;    // its faces as an image (a quick opening); null: live page copies
            public bool Built => Strips != null;
        }

        private void TickSheets(double now)
        {
            // Oldest first: they land first (see GoTo, End is never before the previous sheet's).
            while (_sheets.Count > 0 && now >= _sheets[0].End) LandSheet(_sheets[0]);
            foreach (Sheet sheet in _sheets)
            {
                // Still lying flat: a riffle's later sheet is not drawn yet, a quick opening's is (built beforehand).
                if (now < sheet.Start && !sheet.Built) continue;
                if (!sheet.Built) BuildSheet(sheet);
                ApplySheet(sheet, (float)((now - sheet.Start) / (sheet.End - sheet.Start)));
            }
        }

        private float PageWidth => _pagesArea.resolvedStyle.width * 0.5f; // arc length of a sheet, spine to free edge

        // The page a sheet leaves, and the one it lands as.
        private VisualElement RectoFace(Sheet sheet) => sheet.Forward
            ? Face(_spreads[sheet.From].Right(), 2 * sheet.From + 2, false, PageWidth)
            : Face(_spreads[sheet.From].Left(), 2 * sheet.From + 1, true, PageWidth);

        private VisualElement VersoFace(Sheet sheet) => sheet.Forward
            ? Face(_spreads[sheet.Target].Left(), 2 * sheet.Target + 1, true, PageWidth)
            : Face(_spreads[sheet.Target].Right(), 2 * sheet.Target + 2, false, PageWidth);

        private RoleBookPagePrint PrintSheet(Sheet sheet) => new RoleBookPagePrint(_pagesArea, document.panelSettings,
            RectoFace(sheet), VersoFace(sheet), new Vector2(PageWidth + PageOverlap, _pagesArea.resolvedStyle.height));

        private void BuildSheet(Sheet sheet)
        {
            float pageWidth = PageWidth;
            bool forward = sheet.Forward;
            VisualElement Recto() => sheet.Print != null ? sheet.Print.Face(false) : RectoFace(sheet);
            VisualElement Verso() => sheet.Print != null ? sheet.Print.Face(true) : VersoFace(sheet);

            VisualElement Group()
            {
                var group = new VisualElement { pickingMode = PickingMode.Ignore };
                group.AddToClassList("role-book__flip");
                return group;
            }
            VisualElement Shadow(bool left)
            {
                var shadow = new VisualElement { pickingMode = PickingMode.Ignore };
                shadow.AddToClassList("role-book__cast-shadow");
                if (left) shadow.AddToClassList("role-book__cast-shadow--left");
                return shadow;
            }

            sheet.SourceGroup = Group();
            sheet.LandGroup = Group();
            sheet.SourceShadow = Shadow(!forward);
            sheet.LandShadow = Shadow(forward);
            sheet.SourceGroup.Add(sheet.SourceShadow);
            sheet.LandGroup.Add(sheet.LandShadow);
            VisualElement sourceSide = forward ? _flipRight : _flipLeft;
            VisualElement landSide = forward ? _flipLeft : _flipRight;
            sourceSide.Insert(0, sheet.SourceGroup); // under the sheets that left before it
            landSide.Add(sheet.LandGroup);           // over the sheets that landed before it

            float stripWidth = pageWidth / Strips;
            sheet.Strips = new VisualElement[Strips];
            sheet.Rectos = new VisualElement[Strips];
            sheet.Versos = new VisualElement[Strips];
            sheet.Shades = new VisualElement[Strips];
            for (var i = 0; i < Strips; i++)
            {
                float arc = i * stripWidth;   // distance of the strip's spine side from the spine
                // Page coordinates under the strip, for each face (see Face: a right page starts PageOverlap under the spine).
                float rightPageOffset = -(arc + PageOverlap);
                float leftPageOffset = -(pageWidth - arc - stripWidth);

                var strip = new VisualElement { pickingMode = PickingMode.Ignore };
                strip.AddToClassList("role-book__strip");
                strip.style.width = stripWidth + 1f; // 1px overlap hides the seams between strips
                sheet.Rectos[i] = Recto();
                sheet.Rectos[i].style.left = forward ? rightPageOffset : leftPageOffset;
                sheet.Versos[i] = Verso();
                sheet.Versos[i].style.left = forward ? leftPageOffset : rightPageOffset;
                sheet.Versos[i].style.display = DisplayStyle.None;
                sheet.Shades[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                sheet.Shades[i].AddToClassList("role-book__strip-shade");
                strip.Add(sheet.Rectos[i]);
                strip.Add(sheet.Versos[i]);
                strip.Add(sheet.Shades[i]);
                sheet.SourceGroup.Add(strip);
                sheet.Strips[i] = strip;
            }
        }

        private void ApplySheet(Sheet sheet, float t)
        {
            t = Mathf.Clamp01(t);
            float spine = _pagesArea.resolvedStyle.width * 0.5f;
            float pageWidth = spine;
            float stripWidth = pageWidth / Strips;
            float direction = sheet.Forward ? 1f : -1f;
            float projected = 0f;
            float minX = spine, maxX = spine;
            for (var i = 0; i < Strips; i++)
            {
                // The free edge leads: a strip's own progress starts later the closer it is to the spine.
                float centre = (i + 0.5f) / Strips;
                float local = Mathf.Clamp01(t * (1f + Curl) - Curl * (1f - centre));
                float angle = Mathf.PI * Mathf.SmoothStep(0f, 1f, local);
                float cos = Mathf.Cos(angle);

                float a = spine + direction * projected;
                projected += cos * stripWidth;
                float b = spine + direction * projected;
                bool recto = (b - a) * direction >= 0f;

                VisualElement strip = sheet.Strips[i];
                VisualElement group = recto ? sheet.SourceGroup : sheet.LandGroup;
                if (strip.parent != group) group.Add(strip);
                strip.style.left = Mathf.Min(a, b);
                strip.style.scale = new Scale(new Vector2(Mathf.Max(Mathf.Abs(b - a) / stripWidth, 0.0001f), 1f + Lift * Mathf.Sin(angle)));
                sheet.Rectos[i].style.display = recto ? DisplayStyle.Flex : DisplayStyle.None;
                sheet.Versos[i].style.display = recto ? DisplayStyle.None : DisplayStyle.Flex;
                // A strip seen edge-on catches less light; the verso starts a little darker (the sheet's underside).
                float edgeOn = 1f - Mathf.Abs(cos);
                sheet.Shades[i].style.opacity = recto ? 0.55f * Mathf.Pow(edgeOn, 1.2f) : 0.10f + 0.45f * edgeOn;

                minX = Mathf.Min(minX, Mathf.Min(a, b));
                maxX = Mathf.Max(maxX, Mathf.Max(a, b));
            }

            // The lifted sheet shadows what lies under it beside its outer edge, strongest mid-turn.
            float lift = Mathf.Sin(Mathf.PI * t);
            float right = maxX > spine + 2f ? lift * Mathf.Clamp01((maxX - spine) / (pageWidth * 0.3f)) : 0f;
            float left = minX < spine - 2f ? lift * Mathf.Clamp01((spine - minX) / (pageWidth * 0.3f)) : 0f;
            ShowCastShadow(sheet.Forward ? sheet.SourceShadow : sheet.LandShadow, maxX, right);
            ShowCastShadow(sheet.Forward ? sheet.LandShadow : sheet.SourceShadow, minX - CastShadowWidth, left);
        }

        // The sheet lies on its far side: that page is now the one it landed as.
        private void LandSheet(Sheet sheet)
        {
            _sheets.Remove(sheet);
            if (sheet.Forward) SetLeft(sheet.Target);
            else SetRight(sheet.Target);
            sheet.SourceGroup?.RemoveFromHierarchy();
            sheet.LandGroup?.RemoveFromHierarchy();
            sheet.Print?.Dispose();
            if (_sheets.Count == 0) Highlight();
        }

        // Every sheet in the air lands at once: the book shows the current spread.
        private void LandAllSheets()
        {
            if (_sheets.Count == 0) return;
            ClearFlip();
            SetLeft(_current);
            SetRight(_current);
            Highlight();
        }

        private static void ShowCastShadow(VisualElement shadow, float left, float strength)
        {
            shadow.style.left = left;
            shadow.style.opacity = 0.85f * strength;
        }

        private void ClearFlip()
        {
            _flipRight.Clear();
            _flipLeft.Clear();
            foreach (Sheet sheet in _sheets) sheet.Print?.Dispose();
            _sheets.Clear();
        }

        // A full copy of a page (parchment, content, folio, the spine's shadow) for the turning sheet. Same size as the
        // real page: half the spread plus the part that dives under the spine.
        private static VisualElement Face(VisualElement content, int folio, bool leftPage, float pageWidth)
        {
            content.pickingMode = PickingMode.Ignore;
            var face = new VisualElement { pickingMode = PickingMode.Ignore };
            face.AddToClassList("role-book__face");
            face.AddToClassList("role-sheet");
            face.AddToClassList("role-sheet__page");
            face.style.width = pageWidth + PageOverlap;

            var host = new VisualElement { pickingMode = PickingMode.Ignore };
            host.AddToClassList("role-book__page-content");
            host.Add(content);
            face.Add(host);

            var number = new Label(folio.ToString()) { pickingMode = PickingMode.Ignore };
            number.AddToClassList("role-book__folio");
            number.AddToClassList("role-sheet__sc");
            face.Add(number);

            // The gutter is centred on the spine: a left page's spine is at its width minus the overlap, a right page's
            // at the overlap.
            var gutter = new VisualElement { pickingMode = PickingMode.Ignore };
            gutter.AddToClassList("role-book__face-gutter");
            gutter.style.left = (leftPage ? pageWidth : PageOverlap) - 75f;
            face.Add(gutter);
            return face;
        }

        private void SetLeft(int page)
        {
            _leftContent.Clear();
            _leftContent.Add(_spreads[page].Left());
            _leftFolio.text = (2 * page + 1).ToString();
        }

        private void SetRight(int page)
        {
            _rightContent.Clear();
            _rightContent.Add(_spreads[page].Right());
            _rightFolio.text = (2 * page + 2).ToString();
        }

        private void RefreshChrome()
        {
            _cornerLeft.style.visibility = _current > 0 ? Visibility.Visible : Visibility.Hidden;
            _cornerRight.style.visibility = _current < _spreads.Count - 1 ? Visibility.Visible : Visibility.Hidden;
            string chapter = _spreads[_current].Tab;
            foreach (KeyValuePair<string, VisualElement> ribbon in _ribbons)
                ribbon.Value.EnableInClassList(RibbonActiveClass, ribbon.Key == chapter);
        }

        // ------------------------------------------------------------------------------------------ animation

        // The book fades in and out as one picture: a plain opacity would fade each layer on its own, and the pages under
        // the cover (or the boards under the pages) would show through it. The filter is dropped once opaque (it renders
        // the book offscreen).
        private void SetStageOpacity(float opacity)
        {
            if (opacity >= 1f)
            {
                _stage.style.filter = StyleKeyword.Null;
                return;
            }
            var fade = new FilterFunction(FilterFunctionType.Opacity);
            fade.AddParameter(new FilterParameter(Mathf.Clamp01(opacity)));
            _stage.style.filter = new List<FilterFunction> { fade };
        }

        private void FadeStageOut()
        {
            _fadeOut = new Tween { Start = Now, End = Now + FadeOutMs / 1000.0, Apply = t => SetStageOpacity(Mathf.Min(1f - Easing.OutCubic(t), 0.999f)) };
            RunTicker();
        }

        // A timed change on the book's clock (linear 0 -> 1; the callers ease each part).
        private sealed class Tween
        {
            public double Start;
            public double End;
            public Action<float> Apply;
            public Action Finish;
        }

        // Real time, so the book still moves with the game paused (pause menu). Captures and tests may set the clock.
        internal static Func<double> Clock;
        private static double Now => Clock != null ? Clock() : Time.realtimeSinceStartupAsDouble;

        // One scheduler tick moves everything: the opening, the closing fade and the sheets in the air.
        private void RunTicker()
        {
            if (_ticker == null) _ticker = _root.schedule.Execute(Tick).Every(0);
            else _ticker.Resume();
            Tick();
        }

        private void Tick()
        {
            double now = Now;
            if (_animation != null)
            {
                _openingFrames++;
                _openingWorstFrame = Math.Max(_openingWorstFrame, now - _openingFrameAt);
                _openingFrameAt = now;
                if (now >= _animation.End) FinishAnimation();
                else _animation.Apply((float)((now - _animation.Start) / (_animation.End - _animation.Start)));
            }
            if (_fadeOut != null)
            {
                if (_open) _fadeOut = null;
                else
                {
                    float t = Mathf.Clamp01((float)((now - _fadeOut.Start) / (_fadeOut.End - _fadeOut.Start)));
                    _fadeOut.Apply(t);
                    if (t >= 1f) _fadeOut = null;
                }
            }
            TickSheets(now);
            if (_animation == null && _fadeOut == null && _sheets.Count == 0) _ticker?.Pause();
        }

        // One opening at a time.
        private void Animate(int durationMs, Action<float> apply, Action finish)
        {
            FinishAnimation();
            _animation = new Tween { Start = Now, End = Now + durationMs / 1000.0, Apply = apply, Finish = finish };
            RunTicker();
        }

        // Jumps the opening to its end state at once.
        private void FinishAnimation()
        {
            if (_preparing != Preparing.No)
            {
                _preparing = Preparing.No;
                ShowSpread(_current);
            }
            Tween running = _animation;
            _animation = null;
            if (running == null) return;
            running.Finish?.Invoke();
            GameLog.Info("ui", "ui.rolebook.opened", "page", _spreads[_current].Name, "ms", (int)((Now - _openingAsked) * 1000),
                "waitMs", (int)(_openingWait * 1000), "frames", _openingFrames, "worstFrameMs", (int)(_openingWorstFrame * 1000), "cut", Now < running.End);
        }
    }
}
