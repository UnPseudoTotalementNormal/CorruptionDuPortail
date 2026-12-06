using System;
using UnityEngine;
using Characters.Powers.Target;
using CorruptionDuPortail.Domain.Powers;
using CorruptionDuPortail.Domain.Powers.Decisions;
using CorruptionDuPortail.Domain.Powers.State;
using GameLogic;
using RoleTarget;
using UI.BoardUI.Selection;
using Unity.Netcode;

namespace Characters.Powers
{
    [Serializable]
    public class POmniscience : Power, IHackTargetState //TODO: rework win condition to use power instead of creating a wincondition
    {
        public ulong hackedCharacterClientId = HACKED_CHARACTER_DEFAULT;
        public const ulong HACKED_CHARACTER_DEFAULT = 4994996541621;

        // Powers-POCO v2: server logic lives in OmniscienceDecision (pure). The hacked-target write is
        // power-local state, exposed through IHackTargetState and reached by StoreHackTargetExecutor via
        // SelfState. Behaviour-identical to the old resolver path (store target + reveal role + refresh).
        private readonly OmniscienceDecision _decision = new();

        // Le hack ne dure qu'un tour : posé la nuit (awakening), il expire à la frontière de jour suivante
        // si la cible n'a pas été votée entre-temps. On s'abonne à onNewDayPassed (serveur) pour l'évaluer.
        private IGameLoop _gameLoop;

        // Buff du Robot (Wouh, board): from the hack until dawn the hacked Innocent is seen as a Solitaire by the roles that
        // read a camp, and Gloubi, the Dryade and Luma cannot target him. Server only; cleared when the night ends.
        // Keyed by the day of the hack and read only while the awakening (the night) runs: no subscription to miss, so a
        // stolen copy of this power (Ugës, Luma) ends at dawn exactly like the Robot's own.
        private ulong _nightHackTarget = HACKED_CHARACTER_DEFAULT;
        private int _nightHackDay = -1;

        void IHackTargetState.StoreHackTarget(int slot)
        {
            hackedCharacterClientId = (ulong)slot;
            _nightHackTarget = (ulong)slot;
            GameManager _gameManager = GameManager.For(NetworkManager);
            _nightHackDay = _gameManager != null ? _gameManager.currentDay : -1;
            Diagnostics.Logs.GameLog.Info("power", "power.omni.hack.night", "owner", ownerClientId.Value, "target", slot,
                "day", _nightHackDay);
        }

        /// <summary>Server: true for the target of this power's hack while the night it was placed lasts (until dawn).</summary>
        public bool IsNightHackOn(ulong _slot)
        {
            if (_nightHackTarget == HACKED_CHARACTER_DEFAULT || _nightHackTarget != _slot) return false;
            GameManager _gameManager = GameManager.For(NetworkManager);
            if (_gameManager == null || _gameManager.currentDay != _nightHackDay) return false;
            return _gameManager.GetGameState(_gameManager.currentGameStateIndex.Value) is GameLogic.GameStates.AwakeningState;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            targetValidator.AddRule(ctx => TargetUtils.IsTargetValid(ctx.targetId, targetIncludeFlags, ctx.targetType));

            if (IsServer)
            {
                _gameLoop = CompositionRoot.For(NetworkManager).GameLoop;
                if (_gameLoop != null)
                {
                    _gameLoop.onNewDayPassed += ExpireHackIfTargetNotVotedServer;
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && _gameLoop != null)
            {
                _gameLoop.onNewDayPassed -= ExpireHackIfTargetNotVotedServer;
            }
            base.OnNetworkDespawn();
        }

        // Expiration "1 tour" : à chaque nouvelle journée, si un hack est actif et que sa cible n'a PAS été
        // votée (ajoutée à la chaîne) au vote du tour écoulé, le hack est annulé — la cible est oubliée et le
        // glitch robot-only éteint. Si la cible a bien été chaînée, le hack tient (la victoire peut se résoudre).
        // On lit chainingPlayers (rempli synchrone au vote-end) plutôt que isChained (posé plus tard par
        // l'animation de chaînage), pour être robuste au timing des phases.
        private void ExpireHackIfTargetNotVotedServer()
        {
            if (!IsServer || hackedCharacterClientId == HACKED_CHARACTER_DEFAULT)
            {
                return;
            }

            bool _wasVoted = false;
            if (chainingManager != null)
            {
                foreach (ulong _chainedId in chainingManager.chainingPlayers)
                {
                    if (_chainedId == hackedCharacterClientId)
                    {
                        _wasVoted = true;
                        break;
                    }
                }
            }
            if (_wasVoted)
            {
                Diagnostics.Logs.GameLog.Info("power", "power.omni.hack.kept", "owner", ownerClientId.Value, "target", hackedCharacterClientId,
                    "reason", "target-voted");
                return;
            }

            ulong _expiredTarget = hackedCharacterClientId;
            Diagnostics.Logs.GameLog.Info("power", "power.omni.hack.expired", "owner", ownerClientId.Value, "target", _expiredTarget,
                "reason", "target-not-voted");
            hackedCharacterClientId = HACKED_CHARACTER_DEFAULT;
            if (gameInfoRevealer != null)
            {
                gameInfoRevealer.SendClearHackedRpc(_expiredTarget, ownerClientId.Value);
            }
        }

        private void OnCharacterPicked(Character _character)
        {
            if (!CheckIsTargetValid(_character.ownerClientId.Value, TargetUtils.TargetType.Character))
            {
                Diagnostics.Logs.GameLog.Info("power", "power.click.refused", "power", powerName.ToString(), "owner", ownerClientId.Value,
                    "target", _character.ownerClientId.Value, "reason", "invalid-target");
                return;
            }
            roleTargetSystem.NewTargeting(ownerClientId.Value, _character.ownerClientId.Value);
            OnCardClickedServerRpc(_character.ownerClientId.Value);
            OnUsed();
        }

        [Rpc(SendTo.Server)]
        private void OnCardClickedServerRpc(ulong _targetClientId, RpcParams _params = default)
        {
            if (!ServerAuthorizeEffect(_params, _targetClientId)) return; // NET-09: server-side use authorization
            OnCardClickedRpc(_targetClientId);
        }
        private void OnCardClickedRpc(ulong _targetClientId)
        {
            RunDecisionEffects(_decision, new PowerContext(
                ownerSlot: (int)ownerClientId.Value, targetSlot: (int)_targetClientId, roster: Roster), SelfState);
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

        [SerializeField] private string pickerDescription;

        public override void StartUse()
        {
            base.StartUse();
            selectionFlowService.StartCharacterSelection(targetValidator, OnCharacterPicked,
                new SelectionFlowOptions { stepDescriptions = new[] { pickerDescription } });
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