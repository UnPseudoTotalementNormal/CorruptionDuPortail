namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// The tablet's notes (Wouh's list, point 9; maquettes bloc-notes v1 N1 + L1 + A2): what a player writes down during a
    /// game, seen by no one else, never sent over the network. They stay the whole game (day, night, once chained, after a
    /// reconnection: kept on the player's PC under the game's id) and are wiped when the next game starts. Pure: the
    /// presenter keeps the text and the id, this says what to do with them.
    /// </summary>
    public static class PlayerNotes
    {
        /// <summary>About 1000 characters (maquettes bloc-notes v1).</summary>
        public const int MaxLength = 1000;

        /// <summary>What becomes of the kept notes when the game's id is the current one.</summary>
        public enum Decision
        {
            /// <summary>No game (the lobby): the notes are out of reach, kept as they are.</summary>
            NoGame,
            /// <summary>Same game as the kept notes (a reconnection, the game restarted mid-game): they come back.</summary>
            Keep,
            /// <summary>Another game: the kept notes belong to the previous one, they are wiped.</summary>
            Wipe,
        }

        public static Decision For(string keptGameId, string currentGameId)
        {
            if (string.IsNullOrEmpty(currentGameId))
            {
                return Decision.NoGame;
            }
            return keptGameId == currentGameId ? Decision.Keep : Decision.Wipe;
        }

        /// <summary>The text as kept: no tab (Tab writes nothing in the notes), at most <see cref="MaxLength"/> characters.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            string cleaned = text.Replace("\t", string.Empty);
            return cleaned.Length > MaxLength ? cleaned.Substring(0, MaxLength) : cleaned;
        }
    }
}
