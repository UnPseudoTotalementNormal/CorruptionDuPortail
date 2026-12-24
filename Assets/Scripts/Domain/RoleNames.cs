namespace CorruptionDuPortail.Domain
{
    /// <summary>A role's name as a sentence uses it. The full name carries its title after a comma ("Abyss, L'Extension du
    /// Néant"), which does not read inside a sentence: "Abyss doit abattre le portail."</summary>
    public static class RoleNames
    {
        /// <summary>The name without its title: what comes before the first comma, the whole name when it has none
        /// ("Mo'orkn l'Affamé"). Give it the name already in the player's language.</summary>
        public static string WithoutTitle(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
            {
                return string.Empty;
            }

            int comma = fullName.IndexOf(',');
            return (comma > 0 ? fullName.Substring(0, comma) : fullName).Trim();
        }
    }
}
