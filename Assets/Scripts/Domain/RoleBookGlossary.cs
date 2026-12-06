using System;
using System.Collections.Generic;

namespace CorruptionDuPortail.Domain
{
    /// <summary>One word of the role book's vocabulary: its French term and definition (translated where shown), and
    /// the word forms that point to it in a text, per language.</summary>
    public sealed class GlossaryEntry
    {
        public readonly string Id;
        public readonly string Term;
        public readonly string Definition;
        public readonly IReadOnlyList<string> FrenchForms;
        public readonly IReadOnlyList<string> EnglishForms;

        public GlossaryEntry(string id, string term, string definition, string[] frenchForms, string[] englishForms)
        {
            Id = id;
            Term = term;
            Definition = definition;
            FrenchForms = frenchForms;
            EnglishForms = englishForms;
        }

        public IReadOnlyList<string> Forms(bool english) => english ? EnglishForms : FrenchForms;
    }

    /// <summary>
    /// The role book's vocabulary (maquettes livre-personnages v1, V1 dictionary): the game's words defined once, that
    /// the rules and the role pages point to. The camps (Anomalie, Innocent, Solitaire) are not in it: the rules' « Les trois
    /// camps » already say them (Poyo's vote, 2026-11-28). « Corrompu » is Wouh's definition word for word (vote D1,
    /// her thread « Changement du terme de Corruption », 2026-11-22). Terms and definitions are French sources,
    /// translated where they are shown; the forms are what a text says, matched whole-word and case-insensitive.
    /// </summary>
    public static class RoleBookGlossary
    {
        public const string Corrupted = "corrompu"; // loc-ok

        public static readonly IReadOnlyList<GlossaryEntry> Entries = new[]
        {
            new GlossaryEntry("balise",
                "Balise", // loc
                "Posée chaque soir par le Technomancien sur un joueur. Elle montre si un Innocent est corrompu. Elle ne détecte ni les Anomalies, ni les Solitaires.", // loc
                new[] { "balise", "balises" }, // loc-ok
                new[] { "beacon", "beacons" }), // loc-ok
            new GlossaryEntry("beni",
                "Béni", // loc
                "Un Innocent soigné par la Dryade. La Corruption Ciblée de Va'ahl ne peut plus l'atteindre de la partie.", // loc
                new[] { "béni", "bénie", "bénis", "bénies" }, // loc-ok
                new[] { "blessed" }), // loc-ok
            new GlossaryEntry(Corrupted,
                "Corrompu", // loc
                "Les innocents et les solitaires commencent sains. Les anomalies les rendent malades progressivement avec leurs corruptions. Quand tous les innocents et les solitaires sont corrompus, les anomalies ont gagné.\n\nLes innocents peuvent être soignés de la corruption une fois par joueur.\n\nLes anomalies n'ont pas à être corrompues, et n'apparaissent pas « corrompues ». Elles ne peuvent pas être soignées et ne sont pas détectées par les balises du Technomancien.", // loc
                new[] { "corrompu", "corrompue", "corrompus", "corrompues", "corrompre", "corrompt", "corrompent" }, // loc-ok
                new[] { "corrupted", "corrupt", "corrupts" }), // loc-ok
            new GlossaryEntry("en-chaine",
                "En chaîne", // loc
                "Quand ce pouvoir réussit, il peut être réutilisé, autant de fois que le pouvoir l'indique.", // loc
                new[] { "en chaîne" }, // loc-ok
                new[] { "chaining" }), // loc-ok
            new GlossaryEntry("enchaine",
                "Enchaîné", // loc
                "Désigné par le vote, ou par un pouvoir. Son rôle est montré à tous, il devient corrompu et perd ses pouvoirs. Il parle et vote toujours.", // loc
                new[] { "enchaîné", "enchaînée", "enchaînés", "enchaînées", "enchaîner", "enchaîne", "enchaînent" }, // loc-ok
                new[] { "chained" }), // loc-ok
            new GlossaryEntry("pirate",
                "Piraté", // loc
                "Un Innocent ciblé par le Robot pour la journée. Jusqu'à l'aube, il est considéré comme Solitaire. Si un joueur piraté est enchaîné, le Robot gagne.", // loc
                new[] { "piraté", "piratée", "piratés", "piratées", "pirater", "pirate" }, // loc-ok
                new[] { "hacked", "hack", "hacks" }), // loc-ok
            new GlossaryEntry("factice",
                "Rôle factice", // loc
                "Un rôle du tableau que personne ne joue dans la partie. Les Anomalies en connaissent autant qu'elles sont nombreuses.", // loc
                new[] { "rôle factice", "rôles factices" }, // loc-ok
                new[] { "fake role", "fake roles" }), // loc-ok
            new GlossaryEntry("soigne",
                "Soigné", // loc
                "Un Innocent guéri de la corruption par Dr Gloubi ou la Dryade. On ne peut l'être qu'une fois par partie.", // loc
                new[] { "soigné", "soignée", "soignés", "soignées", "soigner", "soigne" }, // loc-ok
                new[] { "healed", "heal", "heals" }), // loc-ok
        };

        public static GlossaryEntry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (GlossaryEntry entry in Entries)
                if (entry.Id == id) return entry;
            return null;
        }

        /// <summary>
        /// The word an in-game tooltip keyword stands for (maquettes v1, A2: a click on it opens the book there): the
        /// scene's authored keyword « corruption », or a keyword whose French title is one of the book's words (a
        /// power component such as « En chaîne »). Null when the book does not define it.
        /// </summary>
        public static string FromTooltipKeyword(string linkId, string frenchTitle)
        {
            if (string.Equals(linkId, "corruption", StringComparison.OrdinalIgnoreCase)) return Corrupted; // loc-ok
            if (string.IsNullOrWhiteSpace(frenchTitle)) return null;
            string title = frenchTitle.Trim();
            foreach (GlossaryEntry entry in Entries)
            {
                if (string.Equals(entry.Term, title, StringComparison.OrdinalIgnoreCase)) return entry.Id;
                foreach (string form in entry.FrenchForms)
                    if (string.Equals(form, title, StringComparison.OrdinalIgnoreCase)) return entry.Id;
            }
            return null;
        }
    }
}
