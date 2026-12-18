using System;
using Characters;
using FocusSystem;

namespace UI.BoardUI.Selection
{
    [Serializable]
    public class SelectionFlowOptions
    {
        public FocusType? focusType;
        public bool clearFocusOnFinish = true;
        public Action onCanceled;
        public string[] stepDescriptions;
        /// <summary>Values for the {0}, {1}... of the step descriptions (a player's pseudo...).</summary>
        public object[] stepDescriptionArgs;

        /// <summary>
        /// Whether this step offers the back (right click, Backspace, the key hint; maquettes bouton-retour v1 A1 + B1).
        /// False where reaching the step already told the player something a free back would let him fish for again
        /// (Luma's « who holds it? » after a role in play, maquettes bouton-retour v1 C1). A step opened from a server's
        /// answer must say it explicitly: SelectionBackGuardTests checks it.
        /// </summary>
        public bool backAllowed = true;
        /// <summary>What the back does instead of the default (step back inside the flow, else close the power unused):
        /// a power that chains its own pickers (Vision of the Impossible) or a state that must tell the server.</summary>
        public Action onBack;

        public Character pinnedCharacter;
        public Role pinnedRole;

        public string GetStepDescription(int _step) =>
            stepDescriptions != null && _step < stepDescriptions.Length
                ? stepDescriptions[_step]
                : null;
    }
}

