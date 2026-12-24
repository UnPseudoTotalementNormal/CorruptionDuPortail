using System.Collections.Generic;
using Localization;
using CorruptionDuPortail.Domain.Localization;
using Characters;
using UnityEngine;
using UnityEngine.UIElements;

namespace UI.InfoTable
{
    /// <summary>
    /// Drives the UITK deduction board (InfoTable.uxml). Builds a Players×Roles grid from an
    /// <see cref="IInfoTableDataSource"/>, records suspicions through an <see cref="InfoTableModel"/>, and paints
    /// conflict/lock visuals. The UITK replacement for the retired uGUI <c>InfoTableSystem</c>; follows the
    /// <c>RoleCardController</c> conventions (guarded init, Q-by-name, dynamic children, BEM classes).
    ///
    /// Visual language ("Dossier" direction): each cell is a 3-segment control — Sûr (✓) / peut être (?) /
    /// Pas lui (✗) — so all three states stay directly clickable (re-clicking the active one clears it to None).
    /// A footer "context bar" carries per-role capacity counters + a conflict banner. Depth is faked with USS
    /// bevels/insets (no gradients/shadows in UITK).
    ///
    /// Responsive: the board reads like the SAME dossier breathing at any size. The controller computes a tier
    /// from the player/role COUNT (UITK runtime has no @media, and the RenderTexture is a fixed size, so pixel
    /// media-queries would measure the wrong thing) and stamps ONE class on the root; the USS drives the density
    /// (row floor, glyph size, padding, header/footer compaction). Few players/roles = the lush "comfort" look
    /// untouched; past the density floor the body becomes a vertical ScrollView with a frozen role-header band.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class InfoTableUitkController : MonoBehaviour
    {
        private const string RootName = "info-table";
        private const string FrameClass = "info-table__frame";
        private const string HeaderRowClass = "info-table__header-row";
        private const string GridClass = "info-table__grid";
        private const string ScrollClass = "info-table__scroll";
        private const string PlayerRowClass = "info-table__player-row";
        private const string PlayerRowAltClass = "info-table__player-row--alt";
        private const string PlayerRowLockedClass = "info-table__player-row--locked";
        private const string CornerClass = "info-table__corner";
        private const string CampCornerClass = "info-table__camp-corner";
        private const string CampCellClass = "info-table__camp-cell";
        private const string CampSetClass = "info-table__camp-cell--set";
        private const string CampIconClass = "info-table__camp-icon";
        private const string CampTextClass = "info-table__camp-text";
        private const string RoleHeadClass = "info-table__role-head";
        private const string NameCellClass = "info-table__name-cell";
        private const string NameLockedClass = "info-table__name-cell--locked";
        private const string CellClass = "info-table__cell";
        private const string CellConflictClass = "info-table__cell--conflict";
        private const string CellLockedClass = "info-table__cell--locked";
        private const string CellDimmedClass = "info-table__cell--dimmed";
        private const string CellMaybeClass = "info-table__cell--maybe";
        private const string CellNotClass = "info-table__cell--not";
        // Vrac 09/12 G2: a « Pas lui » the game wrote (a wrong guess): paler ✗, dotted edge, the reason on hover.
        private const string CellInkClass = "info-table__cell--ink";
        private const string InkFrameClass = "info-table__ink-frame";
        private const string InkBubbleClass = "info-table__ink-bubble";
        private const string SegmentClass = "info-table__seg";
        private const string SegSureClass = "info-table__seg--sure";
        private const string SegMaybeClass = "info-table__seg--maybe";
        private const string SegNotClass = "info-table__seg--not";
        private const string SegSelectedClass = "info-table__seg--selected";
        private const string SegMarkClass = "info-table__seg-mark";
        private const string FooterClass = "info-table__footer";
        private const string BannerClass = "info-table__banner";
        private const string CapacityRowClass = "info-table__capacity-row";
        private const string ChipClass = "info-table__chip";
        private const string ChipOverClass = "info-table__chip--over";
        private const string ChipNameClass = "info-table__chip-name";
        private const string ChipCountClass = "info-table__chip-count";
        private const string LegendClass = "info-table__legend";
        private const string LegendItemClass = "info-table__legend-item";

        // Responsive tier classes stamped on the root (mutually exclusive per axis). USS does the rest.
        private const string PlayerComfortClass = "is-comfort";
        private const string PlayerCompactClass = "is-compact";
        private const string PlayerDenseClass = "is-dense";
        private const string PlayerScrollClass = "is-scroll";
        private const string RolesWideClass = "roles-wide";
        private const string RolesCompactClass = "roles-compact";
        private const string RolesIconClass = "roles-icon";

        // Player-count breakpoints: <7 comfort, 7-11 compact, 12-15 dense, >=16 scroll (rows go fixed + overflow).
        private const int CompactAtPlayers = 7;
        private const int DenseAtPlayers = 12;
        private const int ScrollAtPlayers = 16;
        // Role-count breakpoints: <6 wide labels, 6-8 compact, >=9 tiny + tooltip.
        private const int CompactAtRoles = 6;
        private const int IconAtRoles = 9;

        // T9 maquettes menus v1 K2: the ✓ ? ✗ are pen strokes (Assets/Art/Sprites/T9/Plume_*.png, USS background
        // images per segment class), no longer font glyphs.
        private const string GlyphSure = "";
        private const string GlyphMaybe = "";
        private const string GlyphNot = "";
        private const string CollapsedClass = "cdp-is-collapsed";

        [SerializeField] private UIDocument _document;

        [Tooltip("A MonoBehaviour implementing IInfoTableDataSource (GameInfoTableDataSource / DemoInfoTableDataSource).")]
        [SerializeField] private MonoBehaviour _dataSourceBehaviour;

        [Tooltip("The SHARED FactionDatabase asset (same one the RoleCard uses) — the single global source of faction " +
                 "colours. Never duplicate these colours into USS. Wire the FactionDatabase asset here.")]
        [SerializeField] private FactionDatabase _factionDatabase;

        [Tooltip("The role page opened by a click on a role's name (the one a character opens at night, reused as-is). " +
                 "Null (harness) = the names do nothing.")]
        [SerializeField] private RoleCard.RoleCardController _roleCardOverlay;

        [Tooltip("The tablet showing this board: the page opened from it goes away with it. Null (harness) = never.")]
        [SerializeField] private Smartphone.SmartphoneController _tablet;

        // Fallback confirmed colour when the faction can't be resolved (no DB wired / harness role) — mirrors the
        // USS --cdp-color-info-sure green so a faction-less Sûr still reads "confirmed".
        private static readonly Color SureGreenFallback = new(78f / 255f, 168f / 255f, 92f / 255f);
        // The board's dark cell surface (mirrors --cdp-color-info-cell). Faction fills are blended toward this.
        private static readonly Color BoardDarkBg = new(26f / 255f, 23f / 255f, 19f / 255f);
        // Found pseudo cell: NOT a flat flood (that framed badly against the grid hairlines). Instead a very subtle
        // faction wash + faction-coloured text. The wash sits close to the dark bg so no liseré.
        private const float PseudoTint = 0.82f;        // wash blend toward BoardDarkBg (near-dark)
        // The camp chip is small, so a deeper faction fill there is fine (no large flat surface to frame).
        private const float CampMute = 0.55f;
        // A marked cell reads as one selection: its two other segments take a soft wash of the state colour (same
        // alpha as the --cdp-color-info-*-soft USS tokens used for ? and ✗).
        private const float SegmentWashAlpha = 0.35f;

        private static readonly CellState[] SegmentOrder = { CellState.Sure, CellState.Maybe, CellState.SurelyNot };
        private static readonly string[] AllPlayerTierClasses =
            { PlayerComfortClass, PlayerCompactClass, PlayerDenseClass, PlayerScrollClass };
        private static readonly string[] AllRoleTierClasses =
            { RolesWideClass, RolesCompactClass, RolesIconClass };

        private IInfoTableDataSource _data;
        private readonly InfoTableModel _model = new();
        private VisualElement _root;
        private VisualElement[][] _cellEls;
        private VisualElement[] _rowEls;
        private VisualElement[] _nameEls;
        private VisualElement[] _campEls;
        private VisualElement[] _campIconEls;
        private Label[] _campTextEls;
        private VisualElement[] _capacityChips;
        private Label[] _capacityCounts;
        private Label _banner;
        private bool _initialized;
        // Vrac 09/12 T1: how many of the data source's wrong guesses the current grid has already noted.
        private int _wrongGuessesNoted;
        // Vrac 09/12 G1 hover: the guess behind each cell the game noted (row, column) → for the bubble's text.
        private readonly Dictionary<(int, int), InfoTableWrongGuess> _inkGuesses = new Dictionary<(int, int), InfoTableWrongGuess>();
        private Label _inkBubble;

        private void OnEnable()
        {
            _data = _dataSourceBehaviour as IInfoTableDataSource;
            if (_data != null)
            {
                _data.OnRebuildRequested += Rebuild;
                _data.OnRevealChanged += ScanReveals;
                _data.OnNamesChanged += RefreshNames;
            }
            _model.OnChanged += Render;
            Loc.LanguageChanged += OnLanguageChanged;
            if (_roleCardOverlay != null) _roleCardOverlay.Closed += OnRolePageClosed;
            if (_tablet != null)
            {
                _tablet.onPanelClosed += CloseRolePage;
                _tablet.onAppChanged += CloseRolePage;
            }
            TryInitialize();
        }

        // Task « Voir les rôles depuis la tablette en cliquant dessus »: by day nothing said any more what a role does. A
        // role's name in the header opens the page its character opens at night, over the tablet. Unlike the bar, the
        // tablet can leave under the page (Tab, T, an arrow): the page then goes with it.
        private bool _rolePageOpen;

        private void OpenRolePage(string roleName)
        {
            bool knownFake = false;
            Role role = _data != null ? _data.GetRole(roleName, out knownFake) : null;
            if (_roleCardOverlay == null || role == null)
            {
                Diagnostics.Logs.GameLog.Warn("ui", "ui.infotable.role.refused", "role", roleName,
                    "reason", _roleCardOverlay == null ? "no-page" : "no-role");
                return;
            }
            Diagnostics.Logs.GameLog.Info("ui", "ui.infotable.role", "role", roleName, "knownFake", knownFake);
            _roleCardOverlay.Open(role, knownFake);
            _rolePageOpen = _roleCardOverlay.IsOpen;
        }

        private void OnRolePageClosed() => _rolePageOpen = false;

        private void CloseRolePage()
        {
            if (!_rolePageOpen) return;
            Diagnostics.Logs.GameLog.Info("ui", "ui.infotable.role.close", "reason", _tablet.IsOpen ? "app-changed" : "tablet-closed");
            _roleCardOverlay.Close();
        }

        // T36: a rebuild would wipe the player's notes, so the texts are written again in place: the labels written
        // with SetLoc follow by themselves, the role headers (text + tooltip) and what Render writes are redone here.
        private readonly List<KeyValuePair<Label, InfoTableRole>> _roleHeads = new List<KeyValuePair<Label, InfoTableRole>>();

        private void OnLanguageChanged()
        {
            foreach (KeyValuePair<Label, InfoTableRole> head in _roleHeads)
            {
                WriteRoleHead(head.Key, head.Value);
            }
            if (_cellEls != null) Render();
        }

        private static void WriteRoleHead(Label roleHead, InfoTableRole role)
        {
            string name = Loc.Tr(role.RoleName);
            string text = role.Capacity > 1 ? $"{name} ×{role.Capacity}" : name;
            roleHead.text = text;
            roleHead.tooltip = text;   // full name on hover — survives the compact/icon role tiers
        }

        // NET-03: a pseudo changed (late arrival, rename, player left) — update the name labels in place. A rebuild
        // would wipe the player's notes, so it is never used for a name change.
        private void RefreshNames()
        {
            if (_nameEls == null || _data == null) return;
            for (int pi = 0; pi < _nameEls.Length && pi < _model.PlayerCount; pi++)
            {
                if (_nameEls[pi] is Label label)
                {
                    label.text = _data.GetPseudo(_model.Players[pi].ClientId);
                }
            }
        }

        // UIDocument builds its tree in its OWN OnEnable; order vs this component is not guaranteed, so retry at
        // Start (and build if the data source already fired its rebuild before the tree existed).
        private void Start()
        {
            TryInitialize();
            if (_root != null && _cellEls == null && _data != null) Rebuild();
        }

        private void OnDisable()
        {
            if (_data != null)
            {
                _data.OnRebuildRequested -= Rebuild;
                _data.OnRevealChanged -= ScanReveals;
                _data.OnNamesChanged -= RefreshNames;
            }
            _model.OnChanged -= Render;
            Loc.LanguageChanged -= OnLanguageChanged;
            if (_roleCardOverlay != null) _roleCardOverlay.Closed -= OnRolePageClosed;
            if (_tablet != null)
            {
                _tablet.onPanelClosed -= CloseRolePage;
                _tablet.onAppChanged -= CloseRolePage;
            }
        }

        private void TryInitialize()
        {
            if (_initialized) return;
            if (_document == null) _document = GetComponent<UIDocument>();

            VisualElement tree = _document != null ? _document.rootVisualElement : null;
            _root = tree?.Q<VisualElement>(RootName);
            if (_root == null) return;

            _initialized = true;
        }

        private void Rebuild()
        {
            TryInitialize();
            if (_root == null || _data == null) return;

            _model.Build(_data.GetPlayers(), _data.GetRoles());
            _wrongGuessesNoted = 0;
            _inkGuesses.Clear();
            BuildGrid();
            ScanReveals();
        }

        private void BuildGrid()
        {
            int playerCount = _model.PlayerCount;
            int roleCount = _model.RoleCount;
            ApplyTierClasses(playerCount, roleCount);

            _root.Clear();
            _cellEls = new VisualElement[playerCount][];
            _rowEls = new VisualElement[playerCount];
            _nameEls = new VisualElement[playerCount];
            _campEls = new VisualElement[playerCount];
            _campIconEls = new VisualElement[playerCount];
            _campTextEls = new Label[playerCount];

            // Dossier frame: a gold-bordered card holding the frozen header band + the (scrolling or filling) body.
            var frame = new VisualElement { name = "frame" };
            frame.AddToClassList(FrameClass);

            // Frozen header band: corner + role headers. Stays put while the body scrolls.
            var header = new VisualElement { name = "header-row" };
            header.AddToClassList(HeaderRowClass);
            // Leftmost "Camp" column header (feedback item 1): a coarse faction guess per player.
            var campCorner = new Label().SetLoc("Camp");
            campCorner.AddToClassList(CampCornerClass);
            header.Add(campCorner);
            var corner = new Label().SetLoc("Joueurs / Rôles");
            _roleHeads.Clear();
            corner.AddToClassList(CornerClass);
            header.Add(corner);
            for (int ri = 0; ri < roleCount; ri++)
            {
                InfoTableRole role = _model.Roles[ri];
                var roleHead = new Label();
                WriteRoleHead(roleHead, role);
                _roleHeads.Add(new KeyValuePair<Label, InfoTableRole>(roleHead, role));
                roleHead.AddToClassList(RoleHeadClass);
                roleHead.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
                roleHead.RegisterCallback<ClickEvent>(_ => OpenRolePage(role.RoleName));
                header.Add(roleHead);
            }
            frame.Add(header);

            // Body: past the scroll breakpoint it is a vertical ScrollView (rows go fixed-height + overflow);
            // otherwise a plain column whose rows flex-grow to fill the tablet. The USS tier class flips the
            // row layout regime (flex-grow vs fixed height) — see the is-scroll rules.
            bool scroll = playerCount >= ScrollAtPlayers;
            VisualElement body;
            VisualElement rowParent;
            if (scroll)
            {
                var sv = new ScrollView(ScrollViewMode.Vertical) { name = "scroll" };
                sv.AddToClassList(ScrollClass);
                body = sv;
                rowParent = sv.contentContainer;
            }
            else
            {
                var grid = new VisualElement { name = "grid" };
                grid.AddToClassList(GridClass);
                body = grid;
                rowParent = grid;
            }

            for (int pi = 0; pi < playerCount; pi++)
            {
                var row = new VisualElement();
                row.AddToClassList(PlayerRowClass);
                if ((pi & 1) == 1) row.AddToClassList(PlayerRowAltClass);
                _rowEls[pi] = row;

                // Camp cell (feedback item 1): tap to cycle the coarse faction guess (Inconnu → Élu → Marginal →
                // Anomalie). A CYCLE control, not a DropdownField — UITK popups mis-place on a RenderTexture panel.
                // Container tile holds the faction ICON (or a "?" text fallback for Inconnu / iconless faction).
                var camp = new VisualElement();
                camp.AddToClassList(CampCellClass);
                camp.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
                int piCamp = pi;
                // Manual cycle only while the row isn't found — a found row's camp is auto-derived (locked).
                camp.RegisterCallback<ClickEvent>(_ =>
                {
                    bool _locked = FirstSureRole(piCamp) >= 0;
                    Diagnostics.Logs.GameLog.Info("ui", _locked ? "ui.infotable.camp.refused" : "ui.infotable.camp", "row", piCamp,
                        "reason", _locked ? "row-found" : null);
                    if (FirstSureRole(piCamp) < 0) _model.CycleCampGuess(piCamp);
                });

                var campIcon = new VisualElement();
                campIcon.AddToClassList(CampIconClass);
                campIcon.pickingMode = PickingMode.Ignore;
                var campText = new Label();
                campText.AddToClassList(CampTextClass);
                campText.pickingMode = PickingMode.Ignore;
                camp.Add(campIcon);
                camp.Add(campText);

                _campEls[pi] = camp;
                _campIconEls[pi] = campIcon;
                _campTextEls[pi] = campText;
                row.Add(camp);

                var name = new Label(_model.Players[pi].Pseudo);
                name.AddToClassList(NameCellClass);
                _nameEls[pi] = name;
                row.Add(name);

                _cellEls[pi] = new VisualElement[roleCount];
                for (int ri = 0; ri < roleCount; ri++)
                {
                    var cell = new VisualElement();
                    cell.AddToClassList(CellClass);
                    AddSegment(cell, pi, ri, CellState.Sure, SegSureClass, GlyphSure);
                    AddSegment(cell, pi, ri, CellState.Maybe, SegMaybeClass, GlyphMaybe);
                    AddSegment(cell, pi, ri, CellState.SurelyNot, SegNotClass, GlyphNot);
                    int cpi = pi, cri = ri;
                    cell.RegisterCallback<PointerEnterEvent>(_ => ShowInkBubble(cpi, cri));
                    cell.RegisterCallback<PointerLeaveEvent>(_ => HideInkBubble());
                    _cellEls[pi][ri] = cell;
                    row.Add(cell);
                }
                rowParent.Add(row);
            }
            frame.Add(body);
            _root.Add(frame);

            BuildFooter(roleCount);
            _inkBubble = new Label { pickingMode = PickingMode.Ignore };
            _inkBubble.AddToClassList(InkBubbleClass);
            _inkBubble.style.display = DisplayStyle.None;
            _root.Add(_inkBubble);
            Render();
        }

        // Compute the responsive tier from the counts and stamp exactly one class per axis on the root.
        private void ApplyTierClasses(int playerCount, int roleCount)
        {
            foreach (string c in AllPlayerTierClasses) _root.RemoveFromClassList(c);
            foreach (string c in AllRoleTierClasses) _root.RemoveFromClassList(c);

            string playerTier =
                playerCount >= ScrollAtPlayers ? PlayerScrollClass :
                playerCount >= DenseAtPlayers ? PlayerDenseClass :
                playerCount >= CompactAtPlayers ? PlayerCompactClass :
                PlayerComfortClass;
            _root.AddToClassList(playerTier);

            string roleTier =
                roleCount >= IconAtRoles ? RolesIconClass :
                roleCount >= CompactAtRoles ? RolesCompactClass :
                RolesWideClass;
            _root.AddToClassList(roleTier);
        }

        // A single segment of a cell: a glyph tile, ghosted until selected. Clicking sets/toggles the state.
        private void AddSegment(VisualElement cell, int playerIndex, int roleIndex, CellState state, string colorClass, string glyph)
        {
            var seg = new Label(glyph);
            seg.AddToClassList(SegmentClass);
            seg.AddToClassList(colorClass);
            seg.Add(NewSegmentMark());
            if (state == CellState.SurelyNot)
            {
                var frame = new DashedFrame { pickingMode = PickingMode.Ignore };
                frame.AddToClassList(InkFrameClass);
                seg.Add(frame);
            }

            int pi = playerIndex;
            int ri = roleIndex;
            CellState s = state;
            seg.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
            seg.RegisterCallback<ClickEvent>(_ =>
            {
                string _refused = _model.IsLocked(pi) ? "row-revealed" : _model.IsNotedByGame(pi, ri) ? "noted-by-game" : null;
                Diagnostics.Logs.GameLog.Info("ui", _refused != null ? "ui.infotable.cell.refused" : "ui.infotable.cell",
                    "row", pi, "col", ri, "state", s, "reason", _refused);
                _model.SetCell(pi, ri, s);
            });

            cell.Add(seg);
        }

        // The pen stroke of a segment, on its own element so the USS can cap its size: drawn on the tile itself
        // (background-size: contain) it grew with the rows and turned huge in a small game.
        private static VisualElement NewSegmentMark()
        {
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            mark.AddToClassList(SegMarkClass);
            return mark;
        }

        // Footer "context bar": conflict banner + per-role capacity counters + a states legend.
        private void BuildFooter(int roleCount)
        {
            var footer = new VisualElement { name = "footer" };
            footer.AddToClassList(FooterClass);

            _banner = new Label().SetLoc("⚠  Contradiction dans tes déductions");
            _banner.AddToClassList(BannerClass);
            footer.Add(_banner);

            var capacityRow = new VisualElement { name = "capacity-row" };
            capacityRow.AddToClassList(CapacityRowClass);
            _capacityChips = new VisualElement[roleCount];
            _capacityCounts = new Label[roleCount];
            for (int ri = 0; ri < roleCount; ri++)
            {
                var chip = new VisualElement();
                chip.AddToClassList(ChipClass);
                // Unique roles carry no useful capacity signal (always "1/1") — hide their chip to declutter the
                // context bar (owner decision). Capacity is fixed at build, so this never needs re-toggling.
                if (_model.Roles[ri].Capacity <= 1) chip.AddToClassList(CollapsedClass);

                var chipName = new Label().SetLoc(_model.Roles[ri].RoleName);
                chipName.AddToClassList(ChipNameClass);

                var chipCount = new Label($"0/{_model.Roles[ri].Capacity}");
                chipCount.AddToClassList(ChipCountClass);

                chip.Add(chipName);
                chip.Add(chipCount);
                capacityRow.Add(chip);
                _capacityChips[ri] = chip;
                _capacityCounts[ri] = chipCount;
            }
            footer.Add(capacityRow);

            var legend = new VisualElement { name = "legend" };
            legend.AddToClassList(LegendClass);
            legend.Add(BuildLegendItem(SegSureClass, GlyphSure, "Sûr")); // loc
            legend.Add(BuildLegendItem(SegMaybeClass, GlyphMaybe, "Peut-être")); // loc
            legend.Add(BuildLegendItem(SegNotClass, GlyphNot, "Pas lui")); // loc
            footer.Add(legend);

            _root.Add(footer);
        }

        private VisualElement BuildLegendItem(string colorClass, string glyph, string label)
        {
            var item = new VisualElement();
            item.AddToClassList(LegendItemClass);

            var mark = new Label(glyph);
            mark.AddToClassList(SegmentClass);
            mark.AddToClassList(colorClass);
            mark.AddToClassList(SegSelectedClass);   // legend marks always read as "on"
            mark.pickingMode = PickingMode.Ignore;
            mark.Add(NewSegmentMark());

            var text = new Label().SetLoc(label);

            item.Add(mark);
            item.Add(text);
            return item;
        }

        // Re-scan the data source: lock any row whose player's role is now revealed.
        private void ScanReveals()
        {
            if (_data == null || _cellEls == null) return;

            var players = _model.Players;
            for (int pi = 0; pi < players.Count; pi++)
            {
                if (_model.IsLocked(pi)) continue;
                string revealed = _data.GetRevealedRoleName(players[pi].ClientId);
                if (!string.IsNullOrEmpty(revealed)) _model.LockRowToRole(pi, revealed);
            }
            NoteWrongGuesses();
        }

        // Each wrong guess is noted once, for good: the player can't clear it (InfoTableModel.SetCell).
        private void NoteWrongGuesses()
        {
            IReadOnlyList<InfoTableWrongGuess> guesses = _data.GetWrongGuesses();
            var players = _model.Players;
            for (; _wrongGuessesNoted < guesses.Count; _wrongGuessesNoted++)
            {
                InfoTableWrongGuess guess = guesses[_wrongGuessesNoted];
                int row = -1;
                for (int pi = 0; pi < players.Count; pi++)
                {
                    if (players[pi].ClientId == guess.Target) { row = pi; break; }
                }
                int col = RoleColumn(guess.RoleName);
                bool found = row >= 0 && col >= 0;
                CellState before = found ? _model.GetCell(row, col) : CellState.None;
                string kept = row < 0 ? "no-row" : col < 0 ? "no-column" : _model.IsLocked(row) ? "row-revealed"
                    : _model.IsNotedByGame(row, col) ? "already-noted" : null;
                bool noted = found && _model.NoteWrongGuess(row, guess.RoleName);
                if (noted) _inkGuesses[(row, col)] = guess;
                Diagnostics.Logs.GameLog.Info("infotable", "infotable.wrongguess", "target", guess.Target, "role", guess.RoleName,
                    "power", guess.Power, "noted", noted, "before", before, "reason", kept);
            }
        }

        private int RoleColumn(string roleName)
        {
            for (int ri = 0; ri < _model.RoleCount; ri++)
            {
                if (_model.Roles[ri].RoleName == roleName) return ri;
            }
            return -1;
        }

        // G1 hover (kept with G2): over a cell the game noted, a parchment bubble says which power missed on whom.
        private void ShowInkBubble(int pi, int ri)
        {
            if (_inkBubble == null || _root == null || !_model.IsNotedByGame(pi, ri)
                || _model.GetCell(pi, ri) != CellState.SurelyNot || !_inkGuesses.TryGetValue((pi, ri), out InfoTableWrongGuess guess))
            {
                return;
            }
            _inkBubble.text = Loc.Tr("{0} : raté, {1} n'est pas {2}.", Loc.Tr(PowerName(guess.Power)),
                _data.GetPseudo(guess.Target), Loc.Tr(guess.RoleName));
            Rect cell = _root.WorldToLocal(_cellEls[pi][ri].worldBound);
            bool leftSide = cell.center.x > _root.layout.width * 0.5f;
            _inkBubble.style.top = cell.yMax + 4f;
            _inkBubble.style.left = leftSide ? StyleKeyword.Auto : new StyleLength(cell.xMin);
            _inkBubble.style.right = leftSide ? new StyleLength(_root.layout.width - cell.xMax) : StyleKeyword.Auto;
            _inkBubble.style.display = DisplayStyle.Flex;
            _inkBubble.BringToFront();
            Diagnostics.Logs.GameLog.Info("ui", "ui.infotable.ink.hover", "row", pi, "col", ri, "power", guess.Power);
        }

        private void HideInkBubble()
        {
            if (_inkBubble != null) _inkBubble.style.display = DisplayStyle.None;
        }

        // The five powers that guess a role (CorruptionDuPortail.Domain.Powers.PowerId), by their in-game name.
        private static string PowerName(int powerId) => powerId switch
        {
            8 => "Bénédiction",
            24 => "Soin Baveux",
            6 => "Enchaîné par les Ombres",
            13 => "Étreintes des ombres",
            21 => "Mélange des cartes",
            _ => "Pouvoir",
        };

        /// <summary>G2: the dotted edge of a « Pas lui » the game wrote. USS has no dashed border, so it is drawn.</summary>
        private sealed class DashedFrame : VisualElement
        {
            private static readonly Color Ink = new Color(224f / 255f, 140f / 255f, 120f / 255f);
            private const float Dash = 4f;
            private const float Gap = 3f;

            public DashedFrame() => generateVisualContent += Draw;

            private void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                if (r.width < 2f || r.height < 2f) return;
                Painter2D p = ctx.painter2D;
                p.strokeColor = Ink;
                p.lineWidth = 1.5f;
                float x0 = r.xMin + 0.75f, y0 = r.yMin + 0.75f, x1 = r.xMax - 0.75f, y1 = r.yMax - 0.75f;
                DashLine(p, new Vector2(x0, y0), new Vector2(x1, y0));
                DashLine(p, new Vector2(x1, y0), new Vector2(x1, y1));
                DashLine(p, new Vector2(x1, y1), new Vector2(x0, y1));
                DashLine(p, new Vector2(x0, y1), new Vector2(x0, y0));
            }

            private static void DashLine(Painter2D p, Vector2 a, Vector2 b)
            {
                float length = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / length;
                for (float d = 0f; d < length; d += Dash + Gap)
                {
                    p.BeginPath();
                    p.MoveTo(a + dir * d);
                    p.LineTo(a + dir * Mathf.Min(d + Dash, length));
                    p.Stroke();
                }
            }
        }

        private void Render()
        {
            if (_cellEls == null) return;

            for (int pi = 0; pi < _cellEls.Length; pi++)
            {
                bool locked = _model.IsLocked(pi);
                _rowEls[pi].EnableInClassList(PlayerRowLockedClass, locked);
                _nameEls[pi].EnableInClassList(NameLockedClass, locked);

                RenderCamp(pi);

                // The pseudo becomes the identity badge once the row is found (feedback items 2/3): it takes the
                // confirmed role's faction colour (Élu green / Mage scarlet / Robot orange). Reveal-locked rows are
                // found too, so a revealed player also gets the faction badge (the gold --locked edge still shows).
                int foundRole = FirstSureRole(pi);
                if (foundRole >= 0) PaintFaction(_nameEls[pi], FactionColor(_model.Roles[foundRole].Faction));
                else ClearFaction(_nameEls[pi]);

                VisualElement[] cells = _cellEls[pi];
                for (int ri = 0; ri < cells.Length; ri++)
                {
                    VisualElement cell = cells[ri];
                    CellState state = _model.GetCell(pi, ri);

                    cell.EnableInClassList(CellLockedClass, locked);
                    cell.EnableInClassList(CellConflictClass, _model.IsCellInConflict(pi, ri));
                    // "Freed" cells recede once the row is found or the column is claimed — visual only, still clickable.
                    cell.EnableInClassList(CellDimmedClass, _model.IsCellDimmed(pi, ri));
                    // GD feedback: a ? or ✗ colours the whole cell (its 3 segments), as the ✓ does (USS washes).
                    cell.EnableInClassList(CellMaybeClass, state == CellState.Maybe);
                    // G2: the game's own « Pas lui » keeps its siblings unwashed and draws its ✗ in paler ink.
                    bool ink = state == CellState.SurelyNot && _model.IsNotedByGame(pi, ri);
                    cell.EnableInClassList(CellNotClass, state == CellState.SurelyNot && !ink);
                    cell.EnableInClassList(CellInkClass, ink);

                    // A Sûr cell takes the role's faction colour (Option A), painted inline so it overrides the USS
                    // green: the ✓ in full, the two other segments as a soft wash. Cleared back to the USS otherwise.
                    Color? sure = state == CellState.Sure ? FactionColor(_model.Roles[ri].Faction) : (Color?)null;
                    int idx = 0;
                    foreach (VisualElement seg in cell.Children())
                    {
                        bool selected = idx < SegmentOrder.Length && state == SegmentOrder[idx];
                        seg.EnableInClassList(SegSelectedClass, selected);
                        // A cell the game noted can't be changed: no claws over it (its USS kills the hover lift too).
                        seg.EnableInClassList(global::UI.CatPaw.CatPawCursor.ClickableClass, !ink);
                        if (sure.HasValue) PaintFactionFill(seg, selected ? sure.Value : Wash(sure.Value));
                        else ClearFactionFill(seg);
                        idx++;
                    }
                }
            }

            RenderFooter();
        }

        // Camp cell: a letter (É/M/A/?) + full-name tooltip, filled with the guessed faction's colour (Inconnu =
        // neutral, no inline fill).
        private void RenderCamp(int playerIndex)
        {
            if (_campEls == null) return;
            // A found row's camp is AUTO-derived from the confirmed role's faction (Poyo: "le bon camp automatiquement
            // quand on est sûr du rôle"); otherwise it shows the player's manual guess.
            int foundRole = FirstSureRole(playerIndex);
            FactionType g = foundRole >= 0 ? _model.Roles[foundRole].Faction : _model.GetCampGuess(playerIndex);
            VisualElement camp = _campEls[playerIndex];
            VisualElement icon = _campIconEls[playerIndex];
            Label text = _campTextEls[playerIndex];
            camp.tooltip = CampLabel(g);

            bool set = g != FactionType.unknown;
            camp.EnableInClassList(CampSetClass, set);

            Sprite sprite = set ? FactionIcon(g) : null;
            if (sprite != null)
            {
                // Known faction with an icon: show the icon, hide the text fallback.
                icon.style.backgroundImage = new StyleBackground(sprite);
                icon.style.display = DisplayStyle.Flex;
                text.style.display = DisplayStyle.None;
            }
            else
            {
                // Inconnu (or an iconless faction): fall back to a letter.
                icon.style.backgroundImage = StyleKeyword.Null;
                icon.style.display = DisplayStyle.None;
                text.text = CampGlyph(g);
                text.style.display = DisplayStyle.Flex;
            }

            // Same deep faction mute as the pseudo tile (Poyo: "comme le name"); Inconnu stays neutral (no fill).
            // Tile paint neutralises the camp cell's own hairline borders (esp. the right one between camp + name)
            // so the [camp | name] block reads as one clean green field, not a framed pair.
            if (set) PaintFactionTile(camp, Mute(FactionColor(g), CampMute));
            else ClearFactionTile(camp);
        }

        // First role column this player is marked Sure for, or -1. Drives the pseudo's faction badge.
        private int FirstSureRole(int playerIndex)
        {
            for (int ri = 0; ri < _model.RoleCount; ri++)
            {
                if (_model.GetCell(playerIndex, ri) == CellState.Sure) return ri;
            }
            return -1;
        }

        // Faction colour from the ONE global source (the shared FactionDatabase). Falls back to the confirmed-green
        // when no DB is wired or the faction is unresolved (harness). NEVER duplicated into USS.
        private Color FactionColor(FactionType faction)
        {
            if (_factionDatabase != null && _factionDatabase.TryGet(faction, out FactionData data) && data != null)
                return data.color;
            return SureGreenFallback;
        }

        // Faction icon from the same single source. Null when unresolved or the faction has no icon (e.g. Inconnu).
        private Sprite FactionIcon(FactionType faction)
            => _factionDatabase != null && _factionDatabase.TryGet(faction, out FactionData data) && data != null
                ? data.icon
                : null;

        // Found pseudo cell: a very subtle faction wash + faction-coloured text. No flat flood, no accent bar → no
        // framing/liseré, just a quiet faction identity on the pseudo.
        private static void PaintFaction(VisualElement el, Color faction)
        {
            el.style.backgroundColor = Mute(faction, PseudoTint);
            el.style.color = faction;
        }

        // Paint a cell's fill AND all four border colours to the same fill — the camp + name cells carry decorative
        // hairlines (top bevel / right frame-soft) that otherwise read as a mismatched outline against a bright fill.
        private static void PaintFactionTile(VisualElement el, Color fill)
        {
            el.style.backgroundColor = fill;
            el.style.borderTopColor = fill;
            el.style.borderRightColor = fill;
            el.style.borderBottomColor = fill;
            el.style.borderLeftColor = fill;
        }

        private static void ClearFactionTile(VisualElement el)
        {
            el.style.backgroundColor = StyleKeyword.Null;
            el.style.borderTopColor = StyleKeyword.Null;
            el.style.borderRightColor = StyleKeyword.Null;
            el.style.borderBottomColor = StyleKeyword.Null;
            el.style.borderLeftColor = StyleKeyword.Null;
        }

        // Blend a faction colour toward the dark board surface (0 = full faction, 1 = pure dark).
        private static Color Mute(Color c, float t) => Color.Lerp(c, BoardDarkBg, t);

        private static Color Wash(Color c) => new(c.r, c.g, c.b, SegmentWashAlpha);

        private static void ClearFaction(VisualElement el)
        {
            el.style.backgroundColor = StyleKeyword.Null;
            el.style.color = StyleKeyword.Null;
        }

        // Fill + all four borders on a segment tile (so the faction colour replaces the USS green border too).
        private static void PaintFactionFill(VisualElement seg, Color c)
        {
            seg.style.backgroundColor = c;
            seg.style.borderTopColor = c;
            seg.style.borderRightColor = c;
            seg.style.borderBottomColor = c;
            seg.style.borderLeftColor = c;
        }

        private static void ClearFactionFill(VisualElement seg)
        {
            seg.style.backgroundColor = StyleKeyword.Null;
            seg.style.borderTopColor = StyleKeyword.Null;
            seg.style.borderRightColor = StyleKeyword.Null;
            seg.style.borderBottomColor = StyleKeyword.Null;
            seg.style.borderLeftColor = StyleKeyword.Null;
        }

        private static string CampGlyph(FactionType f) => f switch
        {
            // T36: the faction's initial, in the player's language.
            FactionType.chosen => Loc.Tr("É"),
            FactionType.marginal => Loc.Tr("M"),
            FactionType.anomaly => Loc.Tr("A"),
            _ => "?",
        };

        private static string CampLabel(FactionType f) => f switch
        {
            FactionType.chosen => Loc.Tr("Innocent"),
            FactionType.marginal => Loc.Tr("Solitaire"),
            FactionType.anomaly => Loc.Tr("Anomalie"),
            _ => Loc.Tr("Inconnu"),
        };

        private void RenderFooter()
        {
            if (_capacityChips != null)
            {
                for (int ri = 0; ri < _capacityChips.Length; ri++)
                {
                    int sure = _model.GetSureCountForRole(ri);
                    _capacityCounts[ri].text = $"{sure}/{_model.Roles[ri].Capacity}";
                    _capacityChips[ri].EnableInClassList(ChipOverClass, _model.IsRoleOverCapacity(ri));
                }
            }
            if (_banner != null) _banner.EnableInClassList(CollapsedClass, !_model.HasAnyConflict());
        }
    }
}
