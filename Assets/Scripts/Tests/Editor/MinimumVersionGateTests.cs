using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// Anti-crack: which builds may still run against the online minimum version (CI versions are 0.0.&lt;commits&gt;).
    /// Pins the numeric compare (0.0.10 is newer than 0.0.9, a string compare would say the opposite) and the fail-closed
    /// rule (no readable minimum = blocked with a retry, never allowed).
    /// </summary>
    [Category("MinimumVersionGate")]
    public class MinimumVersionGateTests
    {
        [Test]
        public void SameOrNewerBuild_IsAllowed()
        {
            Assert.AreEqual(MinimumVersionGate.Verdict.Allowed, MinimumVersionGate.Evaluate("0.0.1234", "0.0.1234"));
            Assert.AreEqual(MinimumVersionGate.Verdict.Allowed, MinimumVersionGate.Evaluate("0.0.1235", "0.0.1234"));
        }

        [Test]
        public void OlderBuild_IsObsolete()
        {
            Assert.AreEqual(MinimumVersionGate.Verdict.Obsolete, MinimumVersionGate.Evaluate("0.0.1233", "0.0.1234"));
        }

        [Test]
        public void Versions_CompareAsNumbers_NotAsText()
        {
            Assert.AreEqual(MinimumVersionGate.Verdict.Allowed, MinimumVersionGate.Evaluate("0.0.10", "0.0.9"));
            Assert.AreEqual(MinimumVersionGate.Verdict.Obsolete, MinimumVersionGate.Evaluate("0.0.9", "0.0.10"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("garbage")]
        public void UnreadableMinimum_IsUnknown_NeverAllowed(string minimum)
        {
            Assert.AreEqual(MinimumVersionGate.Verdict.Unknown, MinimumVersionGate.Evaluate("0.0.1234", minimum));
        }

        [Test]
        public void UnparsableOwnVersion_IsObsolete()
        {
            Assert.AreEqual(MinimumVersionGate.Verdict.Obsolete, MinimumVersionGate.Evaluate("dev", "0.0.1234"));
        }
    }
}
