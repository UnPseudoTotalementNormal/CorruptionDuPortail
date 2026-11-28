using System;

namespace TooltipSystem
{
	[Serializable]
    public class TooltipReference
    {
        public string title;
        public string description;

        /// <summary>The French source of <see cref="title"/> (the role book's words are matched on it), never serialized.</summary>
        [NonSerialized] public string sourceTitle;
    }
}