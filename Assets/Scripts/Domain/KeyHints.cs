using CorruptionDuPortail.Domain.Localization;
using System.Collections.Generic;

namespace CorruptionDuPortail.Domain
{
    /// <summary>What a key hint in the corner of the screen offers, in the order they are laid out.</summary>
    public enum KeyHintAction
    {
        OpenTablet,
        CloseTablet,
        PreviousScreen,
        NextScreen,
        Speak,
        Emotes,
        Menu,
        ReportBug,
        // T23, the day's keys (mockups jour-pov): the players' row (1), the roles' row (2). The tablet's table key (T)
        // still works but is no longer shown (mockups touches-jour v1 T1: Tab and T looked like the same thing).
        PlayersRow,
        RolesRow,
        // The night's role sheet on the right (maquettes role-nuit v2, B3): R slides it away and back.
        RoleSheet,
        // The tablet's notes (maquettes bloc-notes v1 A2): N opens them straight away, day and night.
        Notes,
        // A player or role choice is open and this step has a back (maquettes bouton-retour v1 A1): right click.
        Back,
    }

    /// <summary>Where a hint sits (mockups touches-jour v1 A2 + C2).</summary>
    public enum KeyHintGroup
    {
        /// <summary>Top left, in place of the menu's grey square: what is not for playing (menu, bug report).</summary>
        Corner,
        /// <summary>Top of the left column: the vote's keys.</summary>
        Vote,
        /// <summary>The rest of the left column, after a gap.</summary>
        Other,
    }

    /// <summary>What the player can do with a key right now, read off the live game by the presenter.</summary>
    public readonly struct KeyHintContext
    {
        public readonly bool TabletAvailable;
        public readonly bool TabletOpen;
        public readonly bool HasPreviousScreen;
        public readonly bool HasNextScreen;
        public readonly bool CanSpeak;
        public readonly bool EmotesReachable;
        public readonly bool MenuAvailable;
        public readonly bool BugReportAvailable;
        /// <summary>By day: the two screen rows answer their keys (1 and 2).</summary>
        public readonly bool DayRowsAvailable;
        /// <summary>At night: the role sheet on the right answers its key (R).</summary>
        public readonly bool RoleSheetAvailable;
        /// <summary>In a game: the tablet's notes answer their key (N).</summary>
        public readonly bool NotesAvailable;
        /// <summary>A player or role choice is open and its step can go back.</summary>
        public readonly bool BackAvailable;

        public KeyHintContext(bool tabletAvailable, bool tabletOpen, bool hasPreviousScreen, bool hasNextScreen,
            bool canSpeak, bool emotesReachable, bool menuAvailable, bool bugReportAvailable,
            bool dayRowsAvailable = false, bool roleSheetAvailable = false, bool notesAvailable = false,
            bool backAvailable = false)
        {
            BackAvailable = backAvailable;
            NotesAvailable = notesAvailable;
            TabletAvailable = tabletAvailable;
            TabletOpen = tabletOpen;
            HasPreviousScreen = hasPreviousScreen;
            HasNextScreen = hasNextScreen;
            CanSpeak = canSpeak;
            EmotesReachable = emotesReachable;
            MenuAvailable = menuAvailable;
            BugReportAvailable = bugReportAvailable;
            DayRowsAvailable = dayRowsAvailable;
            RoleSheetAvailable = roleSheetAvailable;
        }
    }

    /// <summary>
    /// The keyboard keys are invisible to the player (2026-10-21): small drawings with their key on the left of the
    /// screen tell what a key does (mockups touches-jour v1 A2 + C2: the menu and the bug report top left, a column under
    /// them, the vote's keys first). Mockups touches v1 A3 + C1, v2 L2 + B1 + K5: only what works at this moment (the
    /// tablet's key, its arrows once it is open, the voice key when the player may speak, the emote wheel when it can
    /// open), the menu and the bug report always; they never go away. Pure: the presenter feeds what the game allows.
    /// </summary>
    public static class KeyHints
    {
        /// <summary>Fills <paramref name="hints"/> with the hints to show, in layout order (left to right).</summary>
        public static void For(KeyHintContext context, List<KeyHintAction> hints)
        {
            hints.Clear();
            // The day's own keys come first (mockups jour-pov: 1, 2, then the others).
            if (context.DayRowsAvailable)
            {
                hints.Add(KeyHintAction.PlayersRow);
                hints.Add(KeyHintAction.RolesRow);
            }
            if (context.TabletAvailable)
            {
                if (!context.TabletOpen)
                {
                    hints.Add(KeyHintAction.OpenTablet);
                }
                else
                {
                    hints.Add(KeyHintAction.CloseTablet);
                    if (context.HasPreviousScreen) hints.Add(KeyHintAction.PreviousScreen);
                    if (context.HasNextScreen) hints.Add(KeyHintAction.NextScreen);
                }
            }
            // Maquettes bloc-notes v1 A2: N with the tablet's keys.
            if (context.NotesAvailable) hints.Add(KeyHintAction.Notes);
            // Maquettes role-nuit v2 B3: R right under the tablet's key, at night.
            if (context.RoleSheetAvailable) hints.Add(KeyHintAction.RoleSheet);
            // Maquettes bouton-retour v1 A1: under Tab and R while a choice can go back.
            if (context.BackAvailable) hints.Add(KeyHintAction.Back);
            if (context.CanSpeak) hints.Add(KeyHintAction.Speak);
            if (context.EmotesReachable) hints.Add(KeyHintAction.Emotes);
            if (context.MenuAvailable) hints.Add(KeyHintAction.Menu);
            if (context.BugReportAvailable) hints.Add(KeyHintAction.ReportBug);
        }

        /// <summary>Which group a hint is laid out in.</summary>
        public static KeyHintGroup GroupOf(KeyHintAction action)
        {
            switch (action)
            {
                case KeyHintAction.Menu:
                case KeyHintAction.ReportBug:
                    return KeyHintGroup.Corner;
                case KeyHintAction.PlayersRow:
                case KeyHintAction.RolesRow:
                    return KeyHintGroup.Vote;
                default:
                    return KeyHintGroup.Other;
            }
        }

        /// <summary>
        /// The text under a hint's drawing. <paramref name="keyName"/> is the Input System key name ("Tab", "Escape",
        /// "RightArrow", "F8", "V"), <paramref name="displayName"/> what the player's keyboard layout prints on it (an
        /// AZERTY "Z" where a QWERTY has "W"). Special keys get a French name, letters follow the layout.
        /// </summary>
        public static string Label(string keyName, string displayName)
        {
            switch (keyName)
            {
                case "Tab": return "Tab";
                case "Escape": return Loc.Tr("Échap");
                case "Digit1": case "Numpad1": return "1";
                case "Digit2": case "Numpad2": return "2";
                case "Enter": return Loc.Tr("Entrée");
                case "Space": return Loc.Tr("Espace");
                case "LeftArrow": return "←";
                case "RightArrow": return "→";
                case "UpArrow": return "↑";
                case "DownArrow": return "↓";
            }
            if (keyName.Length >= 2 && keyName[0] == 'F' && char.IsDigit(keyName[1]))
            {
                return keyName;
            }
            string printed = string.IsNullOrWhiteSpace(displayName) ? keyName : displayName.Trim();
            return printed.Length == 1 ? printed.ToUpperInvariant() : printed;
        }
    }
}
