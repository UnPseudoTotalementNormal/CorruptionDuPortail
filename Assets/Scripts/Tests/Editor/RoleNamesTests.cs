using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>The Anomaly's name in "{0} doit abattre le portail." (playtest 2026-12-19: Va'ahl was named for Abyss).</summary>
    public class RoleNamesTests
    {
        [TestCase("Abyss, L'Extension du Néant", "Abyss")]
        [TestCase("Abyss, the Extension of the Void", "Abyss")]
        [TestCase("Va'ahl, Le Mage Occulte", "Va'ahl")]
        [TestCase("Mo'orkn l'Affamé", "Mo'orkn l'Affamé")]
        [TestCase("", "")]
        [TestCase(null, "")]
        public void WithoutTitle_KeepsTheNameOnly(string _full, string _expected)
        {
            Assert.AreEqual(_expected, RoleNames.WithoutTitle(_full));
        }
    }
}
