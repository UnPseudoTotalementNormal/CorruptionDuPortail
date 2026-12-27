using System.Collections.Generic;

namespace CorruptionDuPortail.Domain
{
    /// <summary>What a closed vote ends on, as the players are told it (maquettes enchainement v5: A2, M3).</summary>
    public enum VoteVerdict
    {
        /// <summary>One player alone in the lead: chained.</summary>
        Chained,

        /// <summary>Several in the lead, a player among them: nobody is chained.</summary>
        Tie,

        /// <summary>The small table won alone, or nobody voted: nobody is chained.</summary>
        Nobody,
    }

    /// <summary>Names the outcome <see cref="VoteTally"/> decides: same counts, same rule, a word instead of an id.</summary>
    public static class VoteVerdictReader
    {
        public static VoteVerdict Read(IReadOnlyList<VoteCount> votes, ulong skipVoteId)
        {
            if (new VoteTally().Resolve(votes, skipVoteId) != skipVoteId)
            {
                return VoteVerdict.Chained;
            }
            int top = 0;
            int leaders = 0;
            if (votes != null)
            {
                foreach (VoteCount vote in votes)
                {
                    if (vote.Count > top)
                    {
                        top = vote.Count;
                        leaders = 0;
                    }
                    if (vote.Count == top)
                    {
                        leaders++;
                    }
                }
            }
            return top > 0 && leaders > 1 ? VoteVerdict.Tie : VoteVerdict.Nobody;
        }
    }
}
