using CorruptionDuPortail.Domain.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Characters.Powers.Target;
using ChatSystem;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Powers;
using CorruptionDuPortail.Domain.Powers.Decisions;
using CorruptionDuPortail.Domain.Powers.State;
using Diagnostics.Logs;
using GameLogic;
using RoleTarget;
using UI.BoardUI.Selection;
using Unity.Netcode;
using FocusType = FocusSystem.FocusType;

namespace Characters.Powers
{
    public class PCardsShuffling : Power, ICardsShufflingGuess, IDiscoveredAdd
    {
        public NetworkList<ulong> discoveredClientIds = new(); // List of client id role discovered or if discovered that it's not used
        private ulong currentRoleGuessClientId;
        // Owner: « who holds it? » is open. Reaching it already told Luma the role is in play, so this step has no back and
        // leaving it any other way (the power clicked again, the night ending) spends the power (maquettes bouton-retour
        // v1 C1): otherwise she could find every Chosen role in play without ever using it.
        private bool awaitingGuess;

        // Powers-POCO v2: the guess-resolution logic lives in CardsShufflingDecision (pure). The guess
        // report (read) + the discovered-list write are power-local, exposed via ICardsShufflingGuess /
        // IDiscoveredAdd and reached through SelfState. The multi-step selection flow + fake-card branch stay
        // here. Behaviour-identical to the old inline GuessRoleRpc.
        private readonly CardsShufflingDecision _decision = new();
        private ulong _lastGuessClickedId;

        bool ICardsShufflingGuess.IsCorrect =>
            characterManager.GetCharacter(_lastGuessClickedId).role.roleID
            == characterManager.GetCharacter(currentRoleGuessClientId).role.roleID;

        string ICardsShufflingGuess.ClickedPseudo =>
            lobbyPlayerInfoHolder.GetPlayerInfo(_lastGuessClickedId).playerName.ToString();

        string ICardsShufflingGuess.GuessRoleName =>
            characterManager.GetCharacter(currentRoleGuessClientId).role.roleName.ToString();

        IReadOnlyList<string> ICardsShufflingGuess.TargetedRoleNames =>
            roleTargetSystem.GetAllTargetingDataForTargeter(currentRoleGuessClientId)
                .Select(_td => characterManager.GetCharacter(_td.targetId).role.roleName.ToString())
                .ToList();

        void IDiscoveredAdd.DiscoveredAdd(int _slot) => discoveredClientIds.Add((ulong)_slot);

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            targetValidator.AddRule(ctx => TargetUtils.IsTargetValid(ctx.targetId, targetIncludeFlags, ctx.targetType));
            targetValidator.AddRule(ctx => !discoveredClientIds.Contains(ctx.targetId));
            // Design (2026-07-15): Luma ne pioche que des rôles élus (faction chosen).
            targetValidator.AddRule(ctx =>
            {
                Character _c = characterManager.GetCharacter(ctx.targetId, false);
                return _c != null && _c.role != null && _c.role.factionType == FactionType.chosen;
            });
        }
        
        private void OnRolePicked(Role _role)
        {
            ulong _clientIdClicked = _role.ownerClientId;
            if (!CheckIsTargetValid(_clientIdClicked, TargetUtils.TargetType.Role))
            {
                GameLog.Info("power", "power.click.refused", "power", powerName.ToString(), "owner", ownerClientId.Value,
                    "target", _clientIdClicked, "reason", "invalid-target");
                return;
            }

            currentRoleGuessClientId = _clientIdClicked;
            
            OnCharacterBarObjectClickedRpc(_clientIdClicked);
        }

        [Rpc(SendTo.Server)]
        private void OnCharacterBarObjectClickedRpc(ulong _clientIdClicked, RpcParams _params = default)
        {
            if (!ServerAuthorizeEffect(_params, _clientIdClicked)) return; // NET-09: server-side use authorization
            // Re-validation autoritaire serveur : les règles d'OnRolePicked ont tourné côté client seulement,
            // mais cette branche ACCORDE désormais un pouvoir — un client trafiqué ne doit pas contourner les
            // règles (cible valide, non déjà découverte, faction élue). Rejette aussi les RPC en double (la 2e
            // arrive après discoveredClientIds.Add → règle !Contains) et les rôles null (règle faction).
            if (!ServerRoleTargetValid(_clientIdClicked))
            {
                // Never a silent return: the owner's picker is waiting for the next step.
                ServerCancelAuthorizedEffect();
                Debug.LogWarning($"[POWER] '{powerName}' of {ownerClientId.Value}: role of {_clientIdClicked} refused by the server");
                GameLog.Info("power", "power.luma.refused", "owner", ownerClientId.Value, "target", _clientIdClicked,
                    "reason", ServerRoleRefusalReason(_clientIdClicked));
                RoleClickRefusedRpc(characterManager.GetSafeRpcTarget(ownerClientId.Value));
                return;
            }

            Character _character = characterManager.GetCharacter(_clientIdClicked);
            GameLog.Guarded(() => GameLog.Info("power", "power.luma.choice", "owner", ownerClientId.Value, "target", _clientIdClicked,
                "role", _character.role.roleName.ToString(), "kind", _character.isFake ? "fake-card" : "guess"));
            if (_character.isFake)
            {
                // Rôle élu absent de la partie : Luma copie temporairement (one-shot) un de ses pouvoirs actifs.
                GrantCopyFromFakeRole(_character);
                discoveredClientIds.Add(_clientIdClicked);
                // Luma now knows nobody plays this role: same knowledge as the anomalies' start-of-game hint, so the
                // top bar greys it for her and its role card says « rôle factice ».
                gameInfoRevealer.SendRevealLevelRpc(_clientIdClicked, nameof(CharacterInfoReveal.isFakeRevealed),
                    RevealLevel.Personal, ownerClientId.Value, false);
                OnUsed();
                return; // carte fausse : la copie remplace l'ancien cul-de-sac, rien d'autre à faire
            }
            
            currentRoleGuessClientId = _character.ownerClientId.Value;
            AskForGuessRoleRpc(characterManager.GetSafeRpcTarget(ownerClientId.Value));
        }
        
        // Server re-validation from the OWNER's point of view. The client validator goes through TargetUtils, which is
        // viewer-relative (it reads the LOCAL player's identity and knowledge): run on the server it judged the host's
        // view, so a client's click on the host's own role card was refused and the power hung. Same rules, the
        // owner as "self".
        private bool ServerRoleTargetValid(ulong _target)
        {
            Character _targetCharacter = characterManager.GetCharacter(_target, false);
            if (_targetCharacter == null || _targetCharacter.role == null)
            {
                return false;
            }
            if (discoveredClientIds.Contains(_target))
            {
                return false; // already discovered (also rejects a duplicated RPC)
            }
            if (_targetCharacter.role.factionType != FactionType.chosen)
            {
                return false;
            }
            return targetIncludeFlags.HasFlag(TargetIncludeFlags.Self) || _target != ownerClientId.Value;
        }

        private string ServerRoleRefusalReason(ulong _target)
        {
            Character _targetCharacter = characterManager.GetCharacter(_target, false);
            if (_targetCharacter == null || _targetCharacter.role == null) return "no-target";
            if (discoveredClientIds.Contains(_target)) return "already-discovered";
            if (_targetCharacter.role.factionType != FactionType.chosen) return "not-chosen";
            return "self";
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void RoleClickRefusedRpc(RpcParams _rpcParams)
        {
            selectionFlowService.CancelSelection();
            Cancel();
        }

        private void OnGuessCharacterPicked(Character _character)
        {
            awaitingGuess = false;
            GuessRoleRpc(_character.ownerClientId.Value);
            OnUsed();
        }

        [Rpc(SendTo.Server)]
        private void GuessRoleRpc(ulong _clickedId, RpcParams _params = default)
        {
            if (!ServerAuthorizeEffect(_params, _clickedId)) return; // NET-09: server-side use authorization
            _lastGuessClickedId = _clickedId;
            // State feeds BOTH the context (the decision READS ctx.State<ICardsShufflingGuess>()) and the
            // runtime (DiscoveredAdd WRITES the discovered list) — both resolve to this carrier via SelfState.
            var _selfState = SelfState;
            RunDecisionEffects(_decision, new PowerContext(
                ownerSlot: (int)ownerClientId.Value, targetSlot: (int)_clickedId, state: _selfState), _selfState);
            // The use is consumed by the owner's OnUsed (OnGuessCharacterPicked): a second consume here counted it
            // twice on the host and was rejected ("consume with no use left") for a client.
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void AskForGuessRoleRpc(RpcParams _rpcParams)
        {
            Character _guessCharacter = characterManager.GetCharacter(currentRoleGuessClientId);

            awaitingGuess = true;
            selectionFlowService.StartCharacterSelection(null, OnGuessCharacterPicked,
                new SelectionFlowOptions
                {
                    backAllowed      = false,
                    focusType        = FocusType.Cards,
                    stepDescriptions = new[] { guessCharacterPickerDescription },
                    pinnedRole       = _guessCharacter.role
                });
        }

        [SerializeField] private string rolePickerDescription;
        [SerializeField] private string guessCharacterPickerDescription;

        // {0} = nom du rôle copié, {1} = nom(s) du ou des pouvoirs copiés.
        // T36: French sources, sent as tokens (each player reads them in his language). A wording changed on the
        // prefab needs its entry in the translation table (LocalizationCoverageTests lists it).
        [SerializeField] private string copyObtainedMessage =
            "Le rôle {0} n'est pas en jeu : vous copiez temporairement son pouvoir « {1} » (usage unique)."; // loc
        [SerializeField] private string copiesObtainedMessage =
            "Le rôle {0} n'est pas en jeu : vous copiez temporairement ses pouvoirs « {1} » (usage unique chacun)."; // loc
        // {0} = nom du rôle copié (Ugës), {1} = nom du pouvoir tiré au hasard.
        [SerializeField] private string marqueCopyObtainedMessage =
            "Le rôle {0} n'est pas en jeu : sa marque vous donne une copie du pouvoir « {1} » (usage unique)."; // loc
        [SerializeField] private string noActivePowerToCopyMessage =
            "Le rôle sélectionné n'est pas en jeu, mais n'a aucun pouvoir actif à copier."; // loc
        // Between two power names of copiesObtainedMessage (the quotes around the list are in the sentence).
        private const string PowerNamesSeparator = " », « "; // loc

        // Server-only. Rôle élu piochée absent (fausse carte) : donne à Luma une copie one-shot de CHACUN de ses
        // pouvoirs actifs (texte du GD : « une copie de ses pouvoirs à utilisation unique »), dans l'ordre du rôle.
        // Réutilise le kernel pur StolenPowerSelector.SelectAllEligible + GivePowerToCharacter + la config one-shot
        // d'Ugues. En fixant ownerIsChosen:true / ownerIsUgues:false, PowerCandidate.IsEligible se réduit à
        // (!isPassive && !isStolenCopy) = « pouvoir actif copiable ».
        private void GrantCopyFromFakeRole(Character _fakeCharacter)
        {
            List<Power> _powers = _fakeCharacter.role.powers;
            var _candidates = new List<PowerCandidate>(_powers.Count);
            foreach (Power _p in _powers)
            {
                bool _isPassive = _p == null || _p.BaseIsPassive;
                bool _isCopied = _p != null && _p.isCopiedPower.Value;
                _candidates.Add(new PowerCandidate(true, false, _isPassive, _isCopied));
            }

            List<int> _picks = StolenPowerSelector.SelectAllEligible(_candidates);
            string _message;
            // Board T26: a factice Ugës gives Luma ONE random copy drawn like his Marque (only l'Incomplet's own
            // Réincarnation copies the whole Marque). The Marque is passive, so it is not among _picks.
            PMarqueHurluberluges _marque = _powers.OfType<PMarqueHurluberluges>().FirstOrDefault(_p => !_p.isCopiedPower.Value);
            if (_marque != null)
            {
                string _single = PMarqueHurluberluges.GrantSingleCopyServer(characterManager, (int)ownerClientId.Value,
                    Power.ConfigureAsOneShotStolenCopy, "melange");
                _message = _single != null
                    ? Loc.Token(marqueCopyObtainedMessage, Loc.Token(_fakeCharacter.role.roleName.ToString()), Loc.Token(_single))
                    : Loc.Token(noActivePowerToCopyMessage);
            }
            else if (_picks.Count == 0)
            {
                Debug.Log("[LUMA] Mélange des cartes : fausse carte élue sans pouvoir actif copiable.");
                GameLog.Guarded(() => GameLog.Info("power", "power.luma.copy", "owner", ownerClientId.Value,
                    "fakeRole", _fakeCharacter.role.roleName.ToString(), "count", 0, "reason", "no-active-power"));
                _message = Loc.Token(noActivePowerToCopyMessage);
            }
            else
            {
                // onReady = shared one-shot config (Power.ConfigureAsOneShotStolenCopy): spent copies despawn. Board T26:
                // a Mélange stolen by Ugës gives copies outside his Marque's budget, usable the same night.
                var _names = new List<string>(_picks.Count);
                foreach (int _pick in _picks)
                {
                    characterManager.GivePowerToCharacter(ownerClientId.Value, _powers[_pick], Power.ConfigureAsOneShotStolenCopy);
                    _names.Add(_powers[_pick].powerName.ToString());
                }
                GameLog.Guarded(() => GameLog.Info("power", "power.luma.copy", "owner", ownerClientId.Value,
                    "fakeRole", _fakeCharacter.role.roleName.ToString(), "count", _names.Count, "powers", _names,
                    "copiedMelange", isStolenCopy.Value));
                _message = Loc.Token(_names.Count == 1 ? copyObtainedMessage : copiesObtainedMessage,
                    Loc.Token(_fakeCharacter.role.roleName.ToString()),
                    string.Join(Loc.Token(PowerNamesSeparator), _names.Select(_name => Loc.Token(_name))));
            }

            ChatMessage _chat = new ChatMessage
            {
                message = _message,
                senderClientId = ChatManager.SERVER_CLIENT_ID,
                chatId = (int)ChatWindowIDs.Server
            };
            chatManager.ReceiveChatMessageRpc(_chat, characterManager.GetSafeRpcTarget(ownerClientId.Value));
        }

        public override void Cancel()
        {
            if (awaitingGuess && isCurrentlyUsed)
            {
                awaitingGuess = false;
                GameLog.Info("power", "power.luma.guess.abandoned", "owner", ownerClientId.Value, "roleSeat", currentRoleGuessClientId);
                OnUsed();
                return;
            }
            awaitingGuess = false;
            base.Cancel();
        }

        public override void StartUse()
        {
            awaitingGuess = false;
            base.StartUse();
            selectionFlowService.StartRoleSelection(targetValidator, OnRolePicked,
                new SelectionFlowOptions { backAllowed = true, stepDescriptions = new[] { rolePickerDescription } });
        }

        protected override void StopUse()
        {
            base.StopUse();
            selectionFlowService.CancelSelection();
        }
    }
}
