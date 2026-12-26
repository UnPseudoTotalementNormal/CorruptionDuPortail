using CorruptionDuPortail.Domain.Localization;
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TooltipSystem
{
    /// <summary>
    /// Something that shows a bubble when the pointer rests on it (power object, counter, cork portrait). It only
    /// reports the pointer to <see cref="TooltipManager"/>, which decides when the bubble opens, closes and where it goes.
    /// A trigger with neither title nor description never opens one.
    /// </summary>
    public class HoverTooltipComponent : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private string tooltipTitle;
        [SerializeField] private string tooltipDescription;
        [field:SerializeField] public Vector2 tooltipOffsetDirection { get; set; } = Vector2.up;

        [Tooltip("Extra pixel offset added to the final tooltip position. Leave at (0,0) unless the " +
                 "tooltip needs a manual nudge.")]
        [field:SerializeField] public Vector2 tooltipPixelOffset { get; private set; } = Vector2.zero;

        [Tooltip("Optional. If set, the tooltip anchors to this static rect instead of the object's animated " +
                 "child bounds — keeps it pinned to the resting slot when the visual moves/zooms on hover.")]
        [SerializeField] private RectTransform tooltipBoundsOverride;
        public RectTransform TooltipBoundsOverride => tooltipBoundsOverride;
        /// <summary>For a trigger added by code: the rect the bubble sits beside instead of all the object's children.</summary>
        public void SetBoundsOverride(RectTransform _rect) => tooltipBoundsOverride = _rect;

        /// <summary>For a 3D object that moves on its own (a power object circles, hops, floats while it waits): the still box,
        /// in this transform's space, that the bubble sits beside. Without one the bubble sits beside what the model covers at
        /// each instant, so it goes up and down with it.</summary>
        public Bounds? StillBox { get; set; }

        // Read when the bubble opens, so a text built from live game state ({var:…}) is never stale.
        private Func<string> descriptionSource;

        // T36: the title and the description are French game texts (authored here, or handed over by code: a power's
        // name), shown in the player's language. A description source builds its text itself, already translated.
        public string Title => Loc.Tr(tooltipTitle);
        /// <summary>The title as authored (French): what a log records, the same on every machine.</summary>
        public string SourceTitle => tooltipTitle;
        public string Description => descriptionSource != null ? descriptionSource() : Loc.Tr(tooltipDescription);
        public bool HasContent => !string.IsNullOrEmpty(tooltipTitle) || !string.IsNullOrEmpty(Description);

        public void SetTooltipTitle(string _title)
        {
            tooltipTitle = _title;
            NotifyChanged();
        }

        public void SetTooltipDescription(string _description)
        {
            tooltipDescription = _description;
            descriptionSource = null;
            NotifyChanged();
        }

        public void SetTooltipDescription(Func<string> _source)
        {
            descriptionSource = _source;
            NotifyChanged();
        }

        public void OnPointerEnter(PointerEventData _eventData)
        {
            if (TooltipManager.instance != null) TooltipManager.instance.PointerEntered(this);
        }

        public void OnPointerExit(PointerEventData _eventData)
        {
            if (TooltipManager.instance != null) TooltipManager.instance.PointerExited(this);
        }

        private void OnDisable()
        {
            if (TooltipManager.instance != null) TooltipManager.instance.TriggerGone(this);
        }

        private void NotifyChanged()
        {
            if (TooltipManager.instance != null) TooltipManager.instance.ContentChanged(this);
        }
    }
}
