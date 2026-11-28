using CorruptionDuPortail.Domain.Localization;
#region

using System;
using System.Linq;
using CorruptionDuPortail.Domain;
using GameLogic;

#endregion

namespace Characters.WinningConditions
{
    [Serializable]
    public class WAnomalyCorruption : WinningCondition
    {
        public override string Description => Loc.Tr("Les Anomalies gagnent quand tous les Innocents et les Solitaires sont corrompus.");

        public override WinningTeam GetWinningTeam()
        {
            return WinningTeam.anomaly;
        }

        public override bool CheckCondition()
        {
            foreach (var _character in CharacterManager.instance.GetCharacters(false).Where(_c => !_c.isFake))
            {
                // Anomalies are never corrupted and do not count (CorruptionRules, Wouh's definition).
                if (_character.role != null && !CorruptionRules.CanBeCorrupted(_character.role.factionType))
                {
                    continue;
                }
                if (!_character.isCorrupted.Value)
                {
                    return false;
                }
            }
            return true;
        }

        // Story 2.4 — snapshot-based equivalent of the pull above. Reads exactly: IsFake and FactionType (filters),
        // IsCorrupted. First non-fake corruptible non-corrupted character → false; vacuously true when there is none.
        public override bool CheckCondition(GameSnapshot snapshot)
        {
            foreach (var _character in snapshot.Characters)
            {
                if (_character.IsFake || !CorruptionRules.CanBeCorrupted(_character.FactionType))
                {
                    continue;
                }

                if (!_character.IsCorrupted)
                {
                    return false;
                }
            }
            return true;
        }
    }
}