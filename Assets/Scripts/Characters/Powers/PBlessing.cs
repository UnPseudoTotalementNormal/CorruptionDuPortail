#region

using System;
using UnityEngine;
using Characters.Powers.Target;
using CorruptionDuPortail.Domain.Powers;
using CorruptionDuPortail.Domain.Powers.Decisions;
using UI.BoardUI.Selection;
using Unity.Netcode;

#endregion

namespace Characters.Powers
{
    [Serializable]
    public class PBlessing : Power
    {
        // Powers-POCO v2: server logic in BlessingDecision (pure). The char+role selection flow stays here;
        // the picked role's owner is the secondary slot the decision compares roles against. Behaviour-
        // identical to the old inline heal + reveal + bless + announce.
        private readonly BlessingDecision _decision = new();

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            targetValidator.AddRule(ctx => TargetUtils.IsTargetValid(ctx.targetId, targetIncludeFlags, ctx.targetType));
        }

        private void OnCharacterAndRolePicked(Character _character, Role _role)
        {
            if (!_character)
            {
                LogClickRefused(0, "no-character");
                return;
            }
            if (!CheckIsTargetValid(_character.ownerClientId.Value, TargetUtils.TargetType.Character))
            {
                LogClickRefused(_character.ownerClientId.Value, "invalid-character");
                return;
            }
            if (!CheckIsTargetValid(_role.ownerClientId, TargetUtils.TargetType.Role))
            {
                LogClickRefused(_role.ownerClientId, "invalid-role");
                return;
            }

            TryBlessCharacterServerRpc(_character.ownerClientId.Value, _role);
            OnUsed();
        }

        [Rpc(SendTo.Server)]
        private void TryBlessCharacterServerRpc(ulong _blessingCharacterId, Role _compareRole, RpcParams _params = default)
        {
            if (!ServerAuthorizeEffect(_params, _blessingCharacterId)) return; // NET-09: server-side use authorization
            if (ServerRefuseIfHackedTonight(_blessingCharacterId)) return; // Buff du Robot: not on a hacked Innocent tonight
            RunDecisionEffects(_decision, new PowerContext(
                ownerSlot: (int)ownerClientId.Value,
                targetSlot: (int)_blessingCharacterId,
                secondaryTargetSlot: (int)_compareRole.ownerClientId,
                roster: Roster));
        }

        public override bool CanUse(bool _ignoreCurrentlyUsed = false)
        {
            bool _baseValue = base.CanUse(_ignoreCurrentlyUsed);
            if (!_baseValue)
            {
                return false;
            }
            return true;
        }

        [SerializeField] private string[] pickerStepDescriptions;

        public override void StartUse()
        {
            base.StartUse();
            selectionFlowService.StartCharacterThenRoleSelection(targetValidator, OnCharacterAndRolePicked,
                new SelectionFlowOptions { stepDescriptions = pickerStepDescriptions });
        }

        public override void Cancel()
        {
            if (!isCurrentlyUsed)
            {
                return;
            }
            base.Cancel();
        }

        protected override void StopUse()
        {
            base.StopUse();
            selectionFlowService.CancelSelection();
        }
    }
}
