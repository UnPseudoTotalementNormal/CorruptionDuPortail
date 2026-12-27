using System.Collections.Generic;
using TooltipSystem;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Board
{
    /// <summary>
    /// T9 (maquettes placeholders v3, H2): hovering a card anywhere opens one bubble listing every private mark this
    /// peer sees on it (Vision maudite, the Orpheline's bear, the Messager's phone, healed, blessed, beacon, the public
    /// Élu logo, chained, hacked). No mark,
    /// no bubble. Added to every card by <see cref="CardEffectManager"/> when the card spawns.
    /// </summary>
    public class CardMarksTooltip : MonoBehaviour, IPointerEnterHandler
    {
        private Card card;
        private CardEffectManager effects;
        private HoverTooltipComponent tooltip;
        private readonly List<MarksTooltipText.Mark> marks = new();

        public void Initialize(Card _card, CardEffectManager _effects)
        {
            card = _card;
            effects = _effects;
            tooltip = gameObject.AddComponent<HoverTooltipComponent>();
            tooltip.SetTooltipDescription(BuildText);
            // Beside the card face, not around every canvas the card carries (vote panel, « Moi », overlays).
            tooltip.SetBoundsOverride(_card.FaceRect);
        }

        // Above the player's own card stands « Moi »: the bubble opens above it, not on it (it hid it at each hover, 2026-12-26).
        private RectTransform BubbleAnchor()
        {
            global::UI.CardUI.MeIconCard _me = card.visualComponents != null ? card.visualComponents.meIconCard : null;
            return _me != null && _me.StandsOver ? (RectTransform)_me.transform : card.FaceRect;
        }

        private List<MarksTooltipText.Mark> CurrentMarks()
        {
            marks.Clear();
            if (card == null || effects == null || card.characterInfo == null) return marks;
            ulong _owner = card.characterInfo.ownerClientId.Value;
            foreach (CardEffectID _id in effects.GetCardEffects(_owner))
            {
                MarksTooltipText.Mark? _mark = MarksTooltipText.ForCardEffect(_id, effects.GetEffectData(_id, _owner));
                if (_mark.HasValue) marks.Add(_mark.Value);
            }
            // Marks read from the player's state rather than from a card effect (fil « Joueur perdu »).
            Characters.Character _character = card.characterInfo;
            if (_character.isKnownChosen.Value) marks.Add(MarksTooltipText.KnownChosen());
            if (_character.isChained.Value) marks.Add(MarksTooltipText.Chained());
            GameLogic.GameInfoRevealer _revealer = card.GameInfoRevealer;
            if (_revealer != null && _revealer.GetCharacterInfo(_owner).isHacked > GameLogic.RevealLevel.False)
                marks.Add(MarksTooltipText.Hacked());
            else if (IsLocalRobotOwnCard(_character, _owner))
                marks.Add(MarksTooltipText.HackedSelf());
            return marks;
        }

        // Same test as CardHackGlitch: the local player's own card, when he is the Robot (always hacked).
        private bool IsLocalRobotOwnCard(Characters.Character _character, ulong _owner)
        {
            var _query = card.CharacterQuery;
            return _query != null && _owner == _query.GetLocalClientId()
                   && _character.role != null && _character.role.roleID == Characters.RoleID.Robot;
        }

        private string BuildText() => MarksTooltipText.Rows(CurrentMarks());

        // Called before the bubble's own trigger, added after this component: it reads the anchor when it opens.
        public void OnPointerEnter(PointerEventData _eventData)
        {
            // By day the cards stand in columns up to the top of the screen: no room above, the bubble covered the card it was
            // about. It opens beside it, toward the room (2026-12-27).
            bool _column = card != null && card.visualComponents.inScreenRow;
            if (card != null && tooltip != null)
            {
                tooltip.tooltipOffsetDirection = _column ? Vector2.left : Vector2.up;
                tooltip.SetBoundsOverride(_column ? card.FaceRect : BubbleAnchor());
            }
            List<MarksTooltipText.Mark> _marks = CurrentMarks();
            if (_marks.Count == 0 || card == null || card.characterInfo == null) return;
            Diagnostics.Logs.GameLog.Info("ui", "ui.marks.hover", "where", "card", "player", card.characterInfo.ownerClientId.Value,
                "marks", MarksTooltipText.Names(_marks), "side", _column ? "left" : "above");
        }
    }
}
