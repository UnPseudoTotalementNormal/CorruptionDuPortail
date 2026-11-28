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
    /// passives and powers. Role pages come from <see cref="RoleSheet"/>, so the book says exactly what the in-game role
    /// overlay says (maquettes livre-personnages v1: F1 one book, R2, V1, M1 + M2, P1, A1 + A2).
    ///
    /// The vocabulary words of every page are underlined: hovering one shows its card, clicking one turns to it in the
    /// vocabulary, and a « Retour » ribbon brings back the page left. A role name in the night order opens its page.
    ///
    /// The book opens by swinging its cover around the spine; pages turn with a flipping leaf (dog-eared corners,
    /// arrows / Q D keys); the ribbons open their chapter (Règles, Vocabulaire, then the factions); Échap, the close tab
    /// or a click outside closes it. A new turn asked during an animation finishes the running one at once.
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
        private const int TurnDurationMs = 780;
        private const long CollapseDelayMs = 260;
        // The turning sheet: strips across the page; how far the free edge leads the spine (curl); spine overlap of a page.
        private const int Strips = 20;
        private const float Curl = 0.55f;
        private const float PageOverlap = 6f; // .role-book__page--left/right margins: each page dives 6px under the spine
        private const float CastShadowWidth = 170f;
        private const float Lift = 0.05f;     // perspective: a strip standing up looks this much taller (it comes at the eye)
        private const float KeywordCardWidth = 380f;
        private const float KeywordCardGap = 10f;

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
        private VisualElement _flip;
        private VisualElement _shadowRight;
        private VisualElement _shadowLeft;
        private VisualElement _ribbonHost;
        private VisualElement _backRibbon;
        private VisualElement _keywordCard;
        private string _keywordShown;
        private int _backTarget = -1;
        private string _highlight;
        private int _current;
        private bool _initialized;
        private bool _open;

        // The running animation (cover or turning sheet): its finish action jumps it to its end state at once.
        private IValueAnimation _animation;
        private Action _finishAnimation;
        private int _animationToken;

        private RoleSheetAssets Assets => new RoleSheetAssets(factionDatabase, portraitTable, roleCardTexts);

        public bool IsOpen => _open;

        /// <summary>Raised when the book opens / closes (the main menu hides its own buttons meanwhile).</summary>
        public event Action Opened;
        public event Action Closed;

        private void OnEnable()
        {
            Loc.LanguageChanged += OnLanguageChanged;
            TryInitialize();
        }

        private void OnDisable() => Loc.LanguageChanged -= OnLanguageChanged;

        // T36: the cover and the hint come from the UXML, the ribbons and the two pages are written again.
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
            _flip = _root.Q<VisualElement>("book-flip");
            _shadowRight = _root.Q<VisualElement>("book-shadow-right");
            _shadowLeft = _root.Q<VisualElement>("book-shadow-left");
            _ribbonHost = _root.Q<VisualElement>("book-ribbons");
            _keywordCard = _root.Q<VisualElement>("book-keyword-card");

            _cornerLeft.RegisterCallback<ClickEvent>(_ => TurnPage(-1));
            _cornerLeft.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
            _cornerRight.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
            _cornerRight.RegisterCallback<ClickEvent>(_ => TurnPage(1));
            _root.Q<Button>("book-close").clicked += Close;
            // A click on the dark backdrop (not on the book) closes it.
            _root.RegisterCallback<PointerDownEvent>(evt => { if (evt.target == _root) Close(); });

            BuildSpreads();
            BuildRibbons();
            LocalizedUitk.Localize(_root); // the cover and the hint written in RoleBook.uxml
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

            GameLog.Info("ui", "ui.rolebook.open", "pages", _spreads.Count, "page", _spreads[Mathf.Clamp(_current, 0, _spreads.Count - 1)].Name);
            _open = true;
            _root.RemoveFromClassList(CollapsedClass);
            _root.pickingMode = PickingMode.Position;
            _root.schedule.Execute(() => _root.RemoveFromClassList(HiddenClass));
            ShowSpread(Mathf.Clamp(_current, 0, _spreads.Count - 1));
            PlayOpening();
            Opened?.Invoke();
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
            if (_open)
            {
                GoTo(vocabulary);
                Highlight();
            }
            else
            {
                _current = vocabulary;
                Open();
                Highlight();
            }
            return true;
        }

        public void Close()
        {
            if (!_open) return;
            GameLog.Info("ui", "ui.rolebook.close", "page", _spreads[_current].Name);
            FinishAnimation();
            HideKeywordCard();
            ForgetBack();
            _open = false;
            _root.AddToClassList(HiddenClass);
            _root.pickingMode = PickingMode.Ignore;
            _root.schedule.Execute(() =>
            {
                if (!_open) _root.AddToClassList(CollapsedClass);
            }).ExecuteLater(CollapseDelayMs);
            Closed?.Invoke();
        }

        // Closed book = the cover centred on screen; it swings open around the spine (left edge) while the book slides
        // to the centre, then the inside of the cover (left board) and the left page unfold from the spine.
        private void PlayOpening()
        {
            float closedShift = -0.25f * _stage.resolvedStyle.width;
            if (float.IsNaN(closedShift) || closedShift == 0f) closedShift = -370f;

            void Apply(float t)
            {
                float cover = Mathf.Clamp01(t / 0.5f);
                float page = Mathf.Clamp01((t - 0.5f) / 0.5f);
                _cover.style.display = cover < 1f ? DisplayStyle.Flex : DisplayStyle.None;
                _cover.style.scale = new Scale(new Vector2(1f - Easing.InCubic(cover), 1f));
                var unfold = new Scale(new Vector2(Easing.OutCubic(page), 1f));
                _boardLeft.style.scale = unfold;
                _leftPage.style.scale = unfold;
                _stage.style.translate = new Translate(closedShift * (1f - Easing.InOutCubic(t)), 0);
            }

            Apply(0f);
            Animate(OpenDurationMs, Apply, () => Apply(1f));
        }

        // ------------------------------------------------------------------------------------------ navigation

        private void Update()
        {
            if (!_open) return;
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            // Key = physical position (US layout names): aKey / dKey are Q / D on an AZERTY keyboard.
            if (kb.escapeKey.wasPressedThisFrame) Close();
            else if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) TurnPage(-1);
            else if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) TurnPage(1);
        }

        private void TurnPage(int delta)
        {
            FinishAnimation();
            GoTo(RoleBookPages.Turn(_current, delta, _spreads.Count));
        }

        private void GoTo(int page)
        {
            if (!_open) return;
            FinishAnimation();
            HideKeywordCard();
            if (page < 0 || page >= _spreads.Count || page == _current) return;
            Turn(page);
        }

        /// <summary>Show a spread at once, no animation (also the offscreen capture's entry point).</summary>
        internal void ShowSpread(int page)
        {
            _current = page;
            SetLeft(page);
            SetRight(page);
            ClearFlip();
            _cover.style.display = DisplayStyle.None;
            _cover.style.scale = new Scale(Vector2.one);
            _leftPage.style.scale = new Scale(Vector2.one);
            _boardLeft.style.scale = new Scale(Vector2.one);
            _stage.style.translate = new Translate(0, 0);
            RefreshChrome();
        }

        // ------------------------------------------------------------------------------------------ vocabulary words (M1 + M2)

        void IRoleBookKeywordHost.KeywordEntered(string entryId, VisualElement word)
        {
            if (!_open || _animation != null) return;
            GlossaryEntry entry = RoleBookGlossary.Find(entryId);
            if (entry == null) return;
            if (_keywordShown != entryId)
            {
                _keywordCard.Clear();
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
                _keywordCard.Add(head);
                _keywordCard.Add(RoleBookTextFlow.Build(Loc.Tr(entry.Definition), 18f, null));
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
            Vector2 topLeft = _root.WorldToLocal(wordBound.position);
            float width = _root.resolvedStyle.width, height = _root.resolvedStyle.height;
            float cardHeight = _keywordCard.resolvedStyle.height;
            if (float.IsNaN(cardHeight)) cardHeight = 200f;
            float x = Mathf.Clamp(topLeft.x - 40f, 20f, Mathf.Max(20f, width - KeywordCardWidth - 20f));
            float y = topLeft.y - cardHeight - KeywordCardGap;
            if (y < 10f) y = topLeft.y + wordBound.height + KeywordCardGap;
            y = Mathf.Clamp(y, 10f, Mathf.Max(10f, height - cardHeight - 10f));
            _keywordCard.style.left = x;
            _keywordCard.style.top = y;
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

        private void OpenRole(Role role)
        {
            int page = _spreads.FindIndex(s => s.Role != null && s.Role.roleID == role.roleID);
            GameLog.Info("ui", "ui.rolebook.role.click", "role", role.roleName.ToString(), "found", page >= 0);
            if (page < 0) return;
            RememberBack();
            GoTo(page);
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

        // Forward: the right sheet lifts and turns over the spine, its free edge first so it curls, and lands as the next
        // spread's left page; the next spread's right page was already under it. Backward: the mirror image.
        //
        // The sheet is drawn as vertical strips, each a window on a full copy of the face it shows (recto = the page it
        // leaves, verso = the page it lands as). Each strip rotates around the spine by its own angle (later for strips
        // near the spine), projected as its width (cos); past 90 degrees it shows the verso. Light on each strip and the
        // shadow cast on the page beneath follow the angles.
        private void Turn(int target)
        {
            int from = _current;
            bool forward = target > from;
            _current = target;

            float spine = _pagesArea.resolvedStyle.width * 0.5f;
            float pageWidth = spine;           // arc length of the sheet, from the spine to its free edge
            float height = _pagesArea.resolvedStyle.height;
            if (float.IsNaN(spine) || spine <= 0f || float.IsNaN(height))
            {
                ShowSpread(target);            // not laid out (yet): no animation
                return;
            }

            // Recto / verso copies: the page left, and the page landed on.
            VisualElement Recto() => forward
                ? Face(_spreads[from].Right(), 2 * from + 2, false, pageWidth)
                : Face(_spreads[from].Left(), 2 * from + 1, true, pageWidth);
            VisualElement Verso() => forward
                ? Face(_spreads[target].Left(), 2 * target + 1, true, pageWidth)
                : Face(_spreads[target].Right(), 2 * target + 2, false, pageWidth);

            ClearFlip();
            float stripWidth = pageWidth / Strips;
            var strips = new VisualElement[Strips];
            var rectos = new VisualElement[Strips];
            var versos = new VisualElement[Strips];
            var shades = new VisualElement[Strips];
            for (var i = 0; i < Strips; i++)
            {
                float arc = i * stripWidth;   // distance of the strip's spine side from the spine
                // Page coordinates under the strip, for each face (see Face: a right page starts PageOverlap under the spine).
                float rightPageOffset = -(arc + PageOverlap);
                float leftPageOffset = -(pageWidth - arc - stripWidth);

                var strip = new VisualElement { pickingMode = PickingMode.Ignore };
                strip.AddToClassList("role-book__strip");
                strip.style.width = stripWidth + 1f; // 1px overlap hides the seams between strips
                rectos[i] = Recto();
                rectos[i].style.left = forward ? rightPageOffset : leftPageOffset;
                versos[i] = Verso();
                versos[i].style.left = forward ? leftPageOffset : rightPageOffset;
                versos[i].style.display = DisplayStyle.None;
                shades[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                shades[i].AddToClassList("role-book__strip-shade");
                strip.Add(rectos[i]);
                strip.Add(versos[i]);
                strip.Add(shades[i]);
                _flip.Add(strip);
                strips[i] = strip;
            }

            if (forward) SetRight(target);
            else SetLeft(target);
            RefreshChrome();

            float direction = forward ? 1f : -1f;
            void Apply(float t)
            {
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

                    VisualElement strip = strips[i];
                    strip.style.left = Mathf.Min(a, b);
                    strip.style.scale = new Scale(new Vector2(Mathf.Max(Mathf.Abs(b - a) / stripWidth, 0.0001f), 1f + Lift * Mathf.Sin(angle)));
                    rectos[i].style.display = recto ? DisplayStyle.Flex : DisplayStyle.None;
                    versos[i].style.display = recto ? DisplayStyle.None : DisplayStyle.Flex;
                    // A strip seen edge-on catches less light; the verso starts a little darker (the sheet's underside).
                    float edgeOn = 1f - Mathf.Abs(cos);
                    shades[i].style.opacity = recto ? 0.55f * Mathf.Pow(edgeOn, 1.2f) : 0.10f + 0.45f * edgeOn;

                    minX = Mathf.Min(minX, Mathf.Min(a, b));
                    maxX = Mathf.Max(maxX, Mathf.Max(a, b));
                }

                // The lifted sheet shadows the page under it beside its outer edge, strongest mid-turn.
                float lift = Mathf.Sin(Mathf.PI * t);
                ShowCastShadow(_shadowRight, maxX, maxX > spine + 2f ? lift * Mathf.Clamp01((maxX - spine) / (pageWidth * 0.3f)) : 0f);
                ShowCastShadow(_shadowLeft, minX - CastShadowWidth, minX < spine - 2f ? lift * Mathf.Clamp01((spine - minX) / (pageWidth * 0.3f)) : 0f);
            }

            void Finish()
            {
                if (forward) SetLeft(target);
                else SetRight(target);
                ClearFlip();
                Highlight();
            }

            Apply(0f);
            Animate(TurnDurationMs, Apply, Finish);
        }

        private static void ShowCastShadow(VisualElement shadow, float left, float strength)
        {
            shadow.style.left = left;
            shadow.style.opacity = 0.85f * strength;
        }

        private void ClearFlip()
        {
            _flip.Clear();
            _shadowRight.style.opacity = 0f;
            _shadowLeft.style.opacity = 0f;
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

        // One animation at a time, driven by the panel scheduler (linear 0 -> 1; the callers ease each part).
        private void Animate(int durationMs, Action<float> apply, Action finish)
        {
            FinishAnimation();
            int token = ++_animationToken;
            _finishAnimation = finish;
            var animation = _root.experimental.animation.Start(0f, 1f, durationMs, (_, t) =>
            {
                if (token == _animationToken) apply(t);
            }).Ease(Easing.Linear);
            animation.OnCompleted(() =>
            {
                if (token == _animationToken) FinishAnimation();
            });
            _animation = animation;
        }

        private void FinishAnimation()
        {
            _animationToken++;
            if (_animation != null && _animation.isRunning) _animation.Stop();
            _animation = null;
            Action finish = _finishAnimation;
            _finishAnimation = null;
            finish?.Invoke();
        }
    }
}
