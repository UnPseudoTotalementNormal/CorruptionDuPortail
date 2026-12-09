using System;
using System.Collections.Generic;
using System.Linq;
using Characters;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using GameLogic.GameStates;
using UI.RoleCard;
using UnityEngine;
using UnityEngine.UIElements;

namespace UI.RoleBook
{
    /// <summary>
    /// The pages that open the role book (maquettes livre-personnages v1, votes of 2026-11-28): the rules, the turn
    /// drawn as a circle first (R2), then the vocabulary as a dictionary (V1). The texts are a draft read from the
    /// game's code, for Wouh to proofread; « La corruption » is her definition word for word (D1). The camps' roles and
    /// the night order come from the game's own data (role pool, AwakeningState), so they follow the game.
    /// </summary>
    public static class RoleBookNightOrder
    {
        /// <summary>The roles of a night step that a game can deal (the role pool): the awakening order still lists
        /// roles taken out of the game.</summary>
        public static List<RoleDataObject> InGameMembers(AwakeningLayerObject layer, IReadOnlyList<Role> roles) =>
            layer.awakeningCharacters
                .Where(rdo => rdo != null && rdo.role != null && roles.Any(r => r.roleID == rdo.role.roleID))
                .ToList();

        /// <summary>The night steps that still wake at least one of these roles, in order.</summary>
        public static List<AwakeningLayerObject> InGameSteps(List<AwakeningLayerObject> order, IReadOnlyList<Role> roles) =>
            order.Where(l => l != null && InGameMembers(l, roles).Count > 0).ToList();
    }

    internal sealed class RoleBookRules
    {
        public const string VocabularyEntryPrefix = "vocab-";
        public const string EntryTargetClass = "role-book__entry--target";

        private const float Body = 20f;
        private const float Small = 18f;

        private readonly IReadOnlyList<Role> _roles;
        private readonly AwakeningState _awakening;
        private readonly RoleSheetAssets _assets;
        private readonly IRoleBookKeywordHost _host;
        private readonly Action<Role> _openRole;

        public RoleBookRules(IReadOnlyList<Role> roles, AwakeningState awakening, RoleSheetAssets assets,
            IRoleBookKeywordHost host, Action<Role> openRole)
        {
            _roles = roles;
            _awakening = awakening;
            _assets = assets;
            _host = host;
            _openRole = openRole;
        }

        // ------------------------------------------------------------------------------------------ rules (R2)

        public VisualElement GoalAndCamps()
        {
            ScrollView page = Page();
            page.Add(Chapter(Loc.Tr("Règles")));
            page.Add(Title(Loc.Tr("Le but du jeu")));
            page.Add(Text(Loc.Tr("Chaque joueur reçoit en secret un rôle. Personne ne sait qui est qui, sauf les Anomalies, qui se connaissent.")));
            page.Add(Text(Loc.Tr("Les Anomalies veulent corrompre les Innocents et les Solitaires. Les Innocents veulent les enchaîner. Les Solitaires jouent pour eux seuls.")));
            page.Add(Title(Loc.Tr("Les trois camps")));
            page.Add(Camp(FactionType.anomaly, Loc.Tr("Anomalies"),
                Loc.Tr("{0}. Elles gagnent quand tous les Innocents et les Solitaires sont corrompus.", RoleNames(FactionType.anomaly))));
            page.Add(Camp(FactionType.chosen, Loc.Tr("Innocents"),
                Loc.Tr("Le plus grand camp. Ils gagnent quand toutes les Anomalies sont enchaînées.")));
            page.Add(Camp(FactionType.marginal, Loc.Tr("Solitaires"),
                Loc.Tr("{0}. Chacun joue pour lui seul, avec sa propre victoire : voir sa page.", RoleNames(FactionType.marginal))));
            page.Add(Text(Loc.Tr("Le tableau montre plus de rôles qu'il n'y a de joueurs : ceux en trop sont des rôles factices, que personne ne joue."), Small));
            return page;
        }

        public VisualElement TurnCircle()
        {
            ScrollView page = Page();
            Label title = Title(Loc.Tr("Un tour de jeu"));
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            page.Add(title);
            page.Add(new RoleBookTurnCircle(new[]
            {
                (Loc.Tr("La nuit"), Loc.Tr("les rôles agissent")),
                (Loc.Tr("Le réveil"), Loc.Tr("les annonces")),
                (Loc.Tr("Le jour"), Loc.Tr("discussion et vote")),
                (Loc.Tr("Les chaînes"), Loc.Tr("le plus voté")),
            }, Loc.Tr("jusqu'à ce qu'un camp gagne")));
            page.Add(Text(Loc.Tr("Les pages suivantes détaillent chaque étape."), Small, centered: true));
            return page;
        }

        public VisualElement Night()
        {
            ScrollView page = Page();
            page.Add(Title(Loc.Tr("La nuit")));
            page.Add(Text(Loc.Tr("Les rôles se réveillent toujours dans le même ordre. Chacun a un temps pour agir ; s'il ne fait rien, la nuit continue. Les joueurs enchaînés ne se réveillent plus.")));
            page.Add(Title(Loc.Tr("L'ordre de la nuit")));
            List<AwakeningLayerObject> order = _awakening != null ? _awakening.awakeningOrder : null;
            if (order == null || order.Count == 0)
                Diagnostics.Logs.GameLog.Warn("ui", "ui.rolebook.night-order.missing", "wired", _awakening != null);
            else
            {
                List<AwakeningLayerObject> steps = InGameSteps(order, "full");
                for (var i = 0; i < steps.Count; i++)
                    page.Add(OrderRow((i + 1) + ".", steps[i]));
            }
            return page;
        }

        public VisualElement FastNightAndVote()
        {
            ScrollView page = Page();
            List<AwakeningLayerObject> compact = _awakening != null ? _awakening.compactAwakeningOrder : null;
            if (compact != null) compact = InGameSteps(compact, "compact");
            if (compact != null && compact.Count > 0)
            {
                page.Add(Title(Loc.Tr("La nuit rapide")));
                page.Add(Text(Loc.Tr("Une option du salon : les mêmes rôles, réveillés en {0} appels.", compact.Count), Small));
                for (var i = 0; i < compact.Count; i++)
                    page.Add(OrderRow(RoleSheet.Roman(i + 1), compact[i]));
            }
            page.Add(Title(Loc.Tr("Le jour et le vote")));
            page.Add(Text(Loc.Tr("Chaque joueur a une voix, qu'il ne peut pas reprendre. Voter pour le guéridon, au centre, c'est ne désigner personne.")));
            page.Add(Text(Loc.Tr("Un seul joueur en tête : il est enchaîné. En cas d'égalité, ou si le guéridon l'emporte, personne ne l'est ce jour-là.")));
            return page;
        }

        public VisualElement ChainsAndCorruption()
        {
            ScrollView page = Page();
            page.Add(Title(Loc.Tr("Les chaînes")));
            page.Add(Text(Loc.Tr("Un joueur enchaîné montre son rôle à tous et devient corrompu. Il perd ses pouvoirs, mais il parle et vote toujours : il peut encore aider son camp.")));
            page.Add(Text(Loc.Tr("Certains pouvoirs enchaînent aussi, la nuit.")));
            var head = new VisualElement();
            head.AddToClassList("role-book__title-row");
            head.Add(Title(Loc.Tr("La corruption")));
            var lotus = new VisualElement();
            lotus.AddToClassList(RoleBookTextFlow.LotusClass);
            lotus.AddToClassList("role-book__title-icon");
            head.Add(lotus);
            page.Add(head);
            GlossaryEntry corrupted = RoleBookGlossary.Find(RoleBookGlossary.Corrupted);
            page.Add(Text(Loc.Tr(corrupted.Definition), skip: corrupted.Id));
            return page;
        }

        public VisualElement Portal()
        {
            ScrollView page = Page();
            page.Add(Title(Loc.Tr("Le portail")));
            page.Add(Text(Loc.Tr("Quand toutes les Anomalies sont enchaînées, Va'ahl a une dernière chance : abattre le portail. Il désigne un à un les joueurs dont le rôle est encore caché et devine leur rôle. Sans Va'ahl dans la partie, c'est la dernière Anomalie enchaînée qui s'en charge.")));
            page.Add(Text(Loc.Tr("S'il les devine tous, les Anomalies gagnent. À la première erreur, c'est fini : les Innocents gagnent.")));
            return page;
        }

        // ------------------------------------------------------------------------------------------ vocabulary (V1)

        /// <summary>The dictionary, alphabetical in the player's language, cut in two pages by text length (the left
        /// one also carries the chapter title).</summary>
        public (VisualElement left, VisualElement right) Vocabulary()
        {
            List<GlossaryEntry> entries = RoleBookGlossary.Entries
                .OrderBy(e => Loc.Tr(e.Term), StringComparer.Create(Loc.Language == GameLanguage.English
                    ? System.Globalization.CultureInfo.GetCultureInfo("en-US")
                    : System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), true))
                .ToList();
            int total = entries.Sum(Weight);
            ScrollView left = Page(), right = Page();
            left.Add(Chapter(Loc.Tr("Vocabulaire")));
            int filled = total / 6; // the chapter title takes about a sixth of a page
            foreach (GlossaryEntry entry in entries)
            {
                bool onLeft = filled + Weight(entry) / 2 <= total / 2 + total / 12;
                (onLeft ? left : right).Add(Entry(entry));
                if (onLeft) filled += Weight(entry);
                else filled = int.MaxValue / 2;
            }
            return (left, right);

            static int Weight(GlossaryEntry e) => Loc.Tr(e.Definition).Length + 60;
        }

        private VisualElement Entry(GlossaryEntry entry)
        {
            var block = new VisualElement { name = VocabularyEntryPrefix + entry.Id };
            block.AddToClassList("role-book__entry");
            var head = new VisualElement();
            head.AddToClassList("role-book__title-row");
            var term = new Label(Loc.Tr(entry.Term));
            term.AddToClassList("role-book__entry-term");
            term.AddToClassList("role-sheet__sc");
            head.Add(term);
            var icon = new VisualElement();
            icon.AddToClassList("role-book__entry-icon");
            icon.AddToClassList("role-book__entry-icon--" + entry.Id);
            head.Add(icon);
            block.Add(head);
            block.Add(RoleBookTextFlow.Build(Loc.Tr(entry.Definition), Small, _host, skipEntryId: entry.Id));
            return block;
        }

        // ------------------------------------------------------------------------------------------ pieces

        private static ScrollView Page()
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("role-sheet");
            scroll.AddToClassList("role-sheet__kit");
            scroll.AddToClassList("role-book__text-page");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            return scroll;
        }

        private static Label Chapter(string text)
        {
            var label = new Label(text);
            label.AddToClassList("role-book__chapter");
            label.AddToClassList("role-sheet__sc");
            return label;
        }

        private static Label Title(string text)
        {
            var label = new Label(text);
            label.AddToClassList("role-book__title");
            label.AddToClassList("role-sheet__sc");
            return label;
        }

        private VisualElement Text(string text, float size = Body, bool centered = false, string skip = null)
        {
            VisualElement flow = RoleBookTextFlow.Build(text, size, _host, centered, skipEntryId: skip);
            flow.AddToClassList("role-book__paragraph");
            return flow;
        }

        private VisualElement Camp(FactionType faction, string name, string text)
        {
            var row = new VisualElement();
            row.AddToClassList("role-book__camp");
            var logo = new VisualElement();
            logo.AddToClassList("role-book__camp-logo");
            Sprite icon = _assets.Faction(faction)?.icon;
            if (icon != null) logo.style.backgroundImage = new StyleBackground(icon);
            row.Add(logo);
            var body = new VisualElement();
            body.AddToClassList("role-book__camp-body");
            var title = new Label(name);
            title.AddToClassList("role-book__camp-name");
            title.AddToClassList("role-sheet__sc");
            title.style.color = RoleSheet.InkOf(RoleSheet.FactionColor(_assets, faction));
            body.Add(title);
            body.Add(RoleBookTextFlow.Build(text, Body, _host));
            row.Add(body);
            return row;
        }

        private string RoleNames(FactionType faction) =>
            string.Join(", ", _roles.Where(r => r.factionType == faction).Select(r => Loc.Tr(r.roleName.ToString())));

        // The awakening order still lists roles taken out of the game (ORIGINE, Nara…): the book only names the roles a
        // game can deal (the pool), and a step left with none of them is not drawn, so the numbers stay in sequence.
        private List<RoleDataObject> InGameMembers(AwakeningLayerObject layer) => RoleBookNightOrder.InGameMembers(layer, _roles);

        private List<AwakeningLayerObject> InGameSteps(List<AwakeningLayerObject> order, string which)
        {
            List<AwakeningLayerObject> steps = RoleBookNightOrder.InGameSteps(order, _roles);
            if (steps.Count != order.Count)
                Diagnostics.Logs.GameLog.Info("ui", "ui.rolebook.night-order.filtered", "order", which,
                    "steps", order.Count, "shown", steps.Count);
            return steps;
        }

        // One step of the night: its number, then its roles; a role's name opens its page (M2).
        private VisualElement OrderRow(string number, AwakeningLayerObject layer)
        {
            var row = new VisualElement();
            row.AddToClassList("role-book__order");
            var num = new Label(number);
            num.AddToClassList("role-book__order-num");
            num.AddToClassList("role-sheet__sc");
            row.Add(num);
            var names = new VisualElement();
            names.AddToClassList("role-book__order-names");
            List<RoleDataObject> members = InGameMembers(layer);
            for (var i = 0; i < members.Count; i++)
            {
                RoleDataObject rdo = members[i];
                Role role = _roles.FirstOrDefault(r => r.roleID == rdo.role.roleID);
                var name = new Label(Loc.Tr(rdo.role.roleName.ToString()) + (i < members.Count - 1 ? "," : ""));
                name.AddToClassList("role-book__order-name");
                if (role != null)
                {
                    name.AddToClassList("role-book__role-link");
                    name.AddToClassList(global::UI.CatPaw.CatPawCursor.ClickableClass);
                    name.RegisterCallback<ClickEvent>(evt =>
                    {
                        evt.StopPropagation();
                        _openRole(role);
                    });
                }
                names.Add(name);
            }
            row.Add(names);
            return row;
        }
    }

    /// <summary>The turn drawn as a circle (R2): four steps on a dotted ring, clockwise from the top, each caption on
    /// the outside of its step so the ring stays clear; the end of the game in the middle.</summary>
    internal sealed class RoleBookTurnCircle : VisualElement
    {
        private const float Width = 570f;
        private const float Height = 440f;
        private const float Radius = 120f;
        private const float Node = 42f;
        private const float CaptionWidth = 115f;
        private const float CaptionHeight = 50f;
        private static readonly Vector2 Centre = new Vector2(Width / 2f, 220f);
        private static readonly Color Soft = new Color(0.408f, 0.290f, 0.180f); // --cdp-color-ink-soft
        private static readonly Color Disk = new Color(0.91f, 0.82f, 0.67f, 0.9f);

        public RoleBookTurnCircle(IReadOnlyList<(string step, string detail)> steps, string centre)
        {
            AddToClassList("role-book__circle");
            style.width = Width;
            style.height = Height;
            style.alignSelf = Align.Center;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;

            var middle = new Label(centre) { pickingMode = PickingMode.Ignore };
            middle.AddToClassList("role-book__circle-centre");
            middle.AddToClassList("role-sheet__italic");
            middle.style.left = Centre.x - 80f;
            middle.style.top = Centre.y - 24f;
            Add(middle);

            for (var i = 0; i < steps.Count; i++)
            {
                Vector2 at = Point(i, steps.Count);
                var disk = new Label(RoleSheet.Roman(i + 1).TrimEnd('.')) { pickingMode = PickingMode.Ignore };
                disk.AddToClassList("role-book__circle-node");
                disk.AddToClassList("role-sheet__sc");
                disk.style.left = at.x - Node;
                disk.style.top = at.y - Node;
                Add(disk);

                var caption = new VisualElement { pickingMode = PickingMode.Ignore };
                caption.AddToClassList("role-book__circle-caption");
                Vector2 outward = (at - Centre).normalized;
                if (Mathf.Abs(outward.y) >= Mathf.Abs(outward.x))
                {
                    // Top / bottom step: the caption above / below it, centred.
                    caption.style.width = 2f * CaptionWidth;
                    caption.style.left = at.x - CaptionWidth;
                    caption.style.top = outward.y < 0f ? at.y - Node - 4f - CaptionHeight : at.y + Node + 2f;
                }
                else
                {
                    // Left / right step: the caption beside it, on the outside.
                    caption.style.width = CaptionWidth;
                    caption.style.left = outward.x < 0f ? at.x - Node - 6f - CaptionWidth : at.x + Node + 6f;
                    caption.style.top = at.y - CaptionHeight / 2f;
                }
                var step = new Label(steps[i].step);
                step.AddToClassList("role-sheet__sc");
                step.AddToClassList("role-book__circle-step");
                var detail = new Label(steps[i].detail);
                detail.AddToClassList("role-sheet__italic");
                detail.AddToClassList("role-book__circle-detail");
                caption.Add(step);
                caption.Add(detail);
                Add(caption);
            }
        }

        // Steps clockwise from the top.
        private static Vector2 Point(int i, int count)
        {
            float a = (i * 360f / count - 90f) * Mathf.Deg2Rad;
            return Centre + Radius * new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            p.strokeColor = Soft;
            p.lineWidth = 2f;
            const int dashes = 60;
            for (var i = 0; i < dashes; i++)
            {
                float a0 = i * 360f / dashes, a1 = a0 + 360f / dashes * 0.4f;
                p.BeginPath();
                p.Arc(Centre, Radius, Angle.Degrees(a0), Angle.Degrees(a1));
                p.Stroke();
            }
            p.fillColor = Disk;
            for (var i = 0; i < 4; i++)
            {
                p.BeginPath();
                p.Arc(Point(i, 4), Node, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                p.Stroke();
            }
        }
    }
}
