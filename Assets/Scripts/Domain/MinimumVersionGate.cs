using System;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Anti-crack (Wouh's task, 2026-11-29): may this build still run? Every tester build reads the minimum version
    /// online at launch (Firestore <c>config/version</c>) and the local CI raises it to its own version after each
    /// build to Main, so an older build (a zip kept or passed around) stops before the main menu. Fail closed (Poyo,
    /// 2026-12-03): an unreadable or unparsable minimum blocks too, with a retry, otherwise cutting the network would
    /// be enough to play an old build.
    /// </summary>
    public static class MinimumVersionGate
    {
        public enum Verdict
        {
            Allowed,
            /// <summary>This build is older than the minimum: it may not be played any more.</summary>
            Obsolete,
            /// <summary>The minimum could not be read (network, server, garbage): blocked until a retry gets it.</summary>
            Unknown,
        }

        /// <param name="thisVersion">Application.version: <c>0.0.&lt;commit count&gt;</c> on CI builds.</param>
        /// <param name="minimumVersion">The online minimum, null when it could not be read.</param>
        public static Verdict Evaluate(string thisVersion, string minimumVersion)
        {
            if (!TryParse(minimumVersion, out Version _minimum))
            {
                return Verdict.Unknown;
            }
            if (!TryParse(thisVersion, out Version _this))
            {
                // A build whose own version is garbage cannot prove it is recent.
                return Verdict.Obsolete;
            }
            return _this.CompareTo(_minimum) >= 0 ? Verdict.Allowed : Verdict.Obsolete;
        }

        public static bool TryParse(string version, out Version parsed)
        {
            parsed = null;
            if (string.IsNullOrWhiteSpace(version))
            {
                return false;
            }
            return Version.TryParse(version.Trim(), out parsed);
        }
    }
}
