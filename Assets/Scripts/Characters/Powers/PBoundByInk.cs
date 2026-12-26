using CorruptionDuPortail.Domain.Localization;
using System.Collections.Generic;
using System;
using Characters.Powers.Target;
using ChatSystem;
using CorruptionDuPortail.Domain.Powers;
using CorruptionDuPortail.Domain.Powers.Decisions;
using CorruptionDuPortail.Domain.Powers.State;
using GameLogic;
using GameLogic.GameStates;
using UI.BoardUI.Selection;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using Extensions;
using Presentation;

namespace Characters.Powers
{
    /// <summary>What a player's phone has to show of a call (<see cref="PBoundByInk"/>, <see cref="InkCallPhone"/>).</summary>
    public enum InkCallStep : byte
    {
        Ringing = 0,
        Open = 1,
        /// <summary>Nobody picked up.</summary>
        Missed = 2,
        /// <summary>The night is over.</summary>
        Ended = 3,
    }

    /// <summary>
    /// The Messager calls a player at night (Wouh, 2026-12-25; maquettes messager-appel v1 to v3). The server holds the call
    /// (<see cref="InkCall"/>): it rings at the player's, who picks up or lets it ring; the link (private channel, so the voice,
    /// and the marks) is made when he picks up. The channel then stays open until the next night, the voice until the morning.
    /// Each of the two players is told his own side only, and before he picks up the player called is not told who calls.
    /// </summary>
    public class PBoundByInk : Power, IInkChatState, IInkTargetRegister
    {
        // Powers-POCO v2: click logic in BoundByInkDecision (pure). The power's chat id (read) and its ink
        // target lists (write) are power-local NGO state, exposed via IInkChatState / IInkTargetRegister and
        // reached through SelfState. Behaviour-identical to the old resolver path.
        private readonly BoundByInkDecision _decision = new();
        private readonly InkCallDecision _callDecision = new();

        // Server only: tonight's call.
        private readonly InkCall _call = new();
        // A simulated player (dev, autoplay) picks up by himself, unless the host is playing him.
        private const double SimulatedAnswerSeconds = 2.5;

        // Client side of the call: the old phone of the small table. Null in the network tests (no scene).
        private InkCallPhone _phone;
        private GameManager _rejoins;

        int IInkChatState.ChatId => powerChatId.Value;

        void IInkTargetRegister.RegisterInkTarget(int _slot)
        {
            currentTargets.Add((ulong)_slot);
            alreadyTargetedClients.Add((ulong)_slot);
        }

        private const int PRIMORDIAL_CHAT_ID_BEGIN = 515100;
        private static List<int> usedBoundByInkIds = new();
        
        private NetworkVariable<int> powerChatId = new(-1);
        
        private List<ulong> currentTargets = new();
        private NetworkList<ulong> alreadyTargetedClients = new();
        
        private bool isChatAttributed => powerChatId.Value != -1;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _phone = CompositionRoot.For(NetworkManager).InkCallPhone;
            if (IsServer)
            {
                _rejoins = CompositionRoot.For(NetworkManager).GameManager;
                if (_rejoins != null) _rejoins.onPlayerRejoinedServer += OnPlayerRejoinedServer;
            }
            // Opaque identities for the link marks (T9): the icon id resolves back to this power's bar sprite (the
            // phone), the card effect id back to CardEffectID — same pattern as PLackOfAffection.
            _decision.IconId = NetworkObjectId;
            _decision.LinkCardEffectId = (int)Board.CardEffectID.MessagerLink;
            targetValidator.AddRule(ctx => TargetUtils.IsTargetValid(ctx.targetId, targetIncludeFlags, ctx.targetType));
            targetValidator.AddRule(ctx => !alreadyTargetedClients.Contains(ctx.targetId));
        }
        
        [SerializeField] private string pickerDescription;

        public override void StartUse()
        {
            base.StartUse();
            selectionFlowService.StartCharacterSelection(targetValidator, OnCharacterPicked,
                new SelectionFlowOptions { backAllowed = true, stepDescriptions = new[] { pickerDescription } });
        }

        public override bool CanUse(bool _ignoreCurrentlyUsed = false)
        {
            // La vérification des cibles valides est déjà faite par base.CanUse()
            // via GetValidTargets() qui utilise notre targetValidator
            return base.CanUse(_ignoreCurrentlyUsed);
        }

        private void OnCharacterPicked(Character _character)
        {
            if (!CheckIsTargetValid(_character.ownerClientId.Value, TargetUtils.TargetType.Character))
            {
                Diagnostics.Logs.GameLog.Info("power", "power.click.refused", "power", powerName.ToString(), "owner", ownerClientId.Value,
                    "target", _character.ownerClientId.Value, "reason", "invalid-target");
                return;
            }

            OnCardClickedRpc(_character.ownerClientId.Value);
            OnUsed();
        }

        [Rpc(SendTo.Server)]
        private void OnCardClickedRpc(ulong _characterId, RpcParams _params = default)
        {
            if (!ServerAuthorizeEffect(_params, _characterId)) return; // NET-09: server-side use authorization
            if (alreadyTargetedClients.Contains(_characterId) || currentTargets.Contains(_characterId))
            {
                Diagnostics.Logs.GameLog.Warn("power", "power.ink.refused", "owner", ownerClientId.Value, "target", _characterId,
                    "reason", "already-targeted");
                return;
            }

            if (!_call.Ring(_characterId))
            {
                GameLog.Warn("power", "power.ink.refused", "owner", ownerClientId.Value, "target", _characterId, "reason", "already-calling",
                    "phase", _call.Phase, "calling", _call.Called);
                return;
            }
            GameLog.Info("power", "power.ink.call", "owner", ownerClientId.Value, "target", _characterId, "rings", InkCall.RingSeconds);
            RunDecisionEffects(_callDecision, new PowerContext(ownerSlot: (int)ownerClientId.Value, targetSlot: (int)_characterId));
            TellBoth(InkCallStep.Ringing);
        }

        // ---- the call, server side ---------------------------------------------------------------------------------

        private void Update()
        {
            if (!IsSpawned || !IsServer || _call.Phase != InkCallPhase.Ringing)
            {
                return;
            }
            ulong _called = _call.Called;
            if (_call.Tick(Time.deltaTime))
            {
                GameLog.Info("power", "power.ink.missed", "owner", ownerClientId.Value, "target", _called, "reason", "not-answered");
                MissedServer(_called);
                return;
            }
            if (_call.Elapsed >= SimulatedAnswerSeconds && _called >= 100 && characterManager.GetLocalClientId() != _called)
            {
                AnswerServer(_called, "simulated");
            }
        }

        /// <summary>The player called picks up his phone (<see cref="InkCallPhone"/>).</summary>
        public void Answer()
        {
            GameLog.Info("power", "power.ink.answer.click", "seat", characterManager.GetLocalClientId());
            AnswerRpc();
        }

        [Rpc(SendTo.Server, RequireOwnership = false)]
        private void AnswerRpc(RpcParams _params = default)
        {
            ulong _sender = _params.Receive.SenderClientId;
            ulong _seat = characterManager.SeatOfTransport(_sender);
            // The host plays the simulated players too.
            if (_sender == NetworkManager.ServerClientId && _call.Called >= 100) _seat = _call.Called;
            AnswerServer(_seat, "click");
        }

        private void AnswerServer(ulong _seat, string _via)
        {
            if (!_call.Answer(_seat))
            {
                GameLog.Warn("power", "power.ink.answer.refused", "seat", _seat, "called", _call.Called, "phase", _call.Phase, "via", _via);
                return;
            }
            ulong _owner = ownerClientId.Value;
            GameLog.Info("power", "power.ink.link", "owner", _owner, "target", _seat, "via", _via,
                "marks", "card-for-owner+thumbnail-for-target");
            // State goes into the context (the decision READS ctx.State<IInkChatState>().ChatId) and the
            // runtime (RegisterInkTarget WRITES the ink lists) — both resolve to this carrier via SelfState.
            var _selfState = SelfState;
            RunDecisionEffects(_decision, new PowerContext(ownerSlot: (int)_owner, targetSlot: (int)_seat, state: _selfState), _selfState);
            TellBoth(InkCallStep.Open);

            // Who is on the line (Wouh, 2025-11-16: « Vous êtes en correspondance […] avec le Messager [NomduJoueur] »).
            Character _caller = ownerCharacter;
            bool _isMessager = _caller == null || _caller.role == null || _caller.role.roleID == RoleID.Messager;
            string _pseudo = Roster.PseudoOf((int)_owner);
            Say(_seat, powerChatId.Value, _isMessager
                ? Loc.Token("Vous êtes en correspondance avec le Messager, {0}.", _pseudo)
                : Loc.Token("Vous êtes en correspondance avec {0} ({1}).", _pseudo, Loc.Token(_caller.role.roleName.ToString())));
            Say(_owner, powerChatId.Value, Loc.Token("Vous êtes en correspondance avec {0}.", Roster.PseudoOf((int)_seat)));
        }

        private void MissedServer(ulong _called)
        {
            Tell(_called, InkCallStep.Missed, false, _called);
            Tell(ownerClientId.Value, InkCallStep.Missed, true, _called);
            Say(ownerClientId.Value, (int)ChatWindowIDs.Server, Loc.Token("{0} n'a pas répondu.", Roster.PseudoOf((int)_called)));
        }

        // The night is over: a phone still ringing is a lost call, an open line closes (by day everybody hears everybody).
        private void OnNightEndedServer()
        {
            ulong _called = _call.Called;
            InkCallPhase _was = _call.End();
            if (_was == InkCallPhase.None)
            {
                return;
            }
            GameLog.Info("power", _was == InkCallPhase.Ringing ? "power.ink.missed" : "power.ink.hangup", "owner", ownerClientId.Value,
                "target", _called, "reason", "night-over");
            if (_was == InkCallPhase.Ringing)
            {
                MissedServer(_called);
                return;
            }
            Tell(_called, InkCallStep.Ended, false, ownerClientId.Value);
            Tell(ownerClientId.Value, InkCallStep.Ended, true, _called);
        }

        private void OnPlayerRejoinedServer(ulong _seat, ulong _connection)
        {
            if (_call.Phase == InkCallPhase.None || (_seat != _call.Called && _seat != ownerClientId.Value))
            {
                return;
            }
            TellSide(_seat, _call.Phase == InkCallPhase.Ringing ? InkCallStep.Ringing : InkCallStep.Open);
        }

        private void TellBoth(InkCallStep _step)
        {
            TellSide(_call.Called, _step);
            TellSide(ownerClientId.Value, _step);
        }

        private void TellSide(ulong _seat, InkCallStep _step)
        {
            bool _isCaller = _seat == ownerClientId.Value;
            // Until he picks up, the player called is not told who calls (his own seat stands for « nobody »).
            Tell(_seat, _step, _isCaller, _isCaller ? _call.Called : _step == InkCallStep.Open ? ownerClientId.Value : _seat);
        }

        // A player who left (his seat waits for him) is told when he comes back.
        private bool IsAway(ulong _seat) => _rejoins != null && _rejoins.HasClientLeft(_seat);

        private void Tell(ulong _seat, InkCallStep _step, bool _isCaller, ulong _other)
        {
            if (IsAway(_seat))
            {
                return;
            }
            InkCallStepRpc(_step, _seat, _isCaller, _other, (float)_call.Elapsed, characterManager.GetSafeRpcTarget(_seat));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void InkCallStepRpc(InkCallStep _step, ulong _seat, bool _isCaller, ulong _other, float _elapsed, RpcParams _params = default)
        {
            GameLog.Info("power", "power.ink.step", "step", _step, "seat", _seat, "caller", _isCaller, "other", _other, "phone", _phone != null);
            if (_phone != null)
            {
                _phone.Show(this, _step, _seat, _isCaller, _other, _elapsed);
            }
        }

        private void Say(ulong _seat, int _chatId, string _line)
        {
            if (chatManager && !IsAway(_seat))
            {
                chatManager.ReceiveChatMessageRpc(new ChatMessage(ChatManager.SERVER_CLIENT_ID, _line, _chatId), characterManager.GetSafeRpcTarget(_seat));
            }
        }

        // A one-shot copy (Ugës, Luma) is spent the moment it calls: it stays until its channel closes.
        protected override bool KeepsSpentCopy => true;

        public override void OnGameStartedServer()
        {
            base.OnGameStartedServer();
            AttributeBoundByInkChat();
            var _gameManager = GameManager.For(NetworkManager);
            foreach (var _awakeningState in _gameManager.GetGameStates(typeof(AwakeningState)))
            {
                _awakeningState.onStateStartServer += OnNightStartedServer;
                _awakeningState.onStateEndServer += OnNightEndedServer;
                _subscribedNights.Add(_awakeningState);
            }
        }

        private void OnNightStartedServer()
        {
            RevokeInkChannelServer();
            if (isStolenCopy.Value && powerUseLeft.Value <= 0)
            {
                DespawnSpentCopyNextFrameServer().Forget();
            }
        }

        // A new night closes last night's ink channel (NET-11: server membership).
        private void RevokeInkChannelServer()
        {
            if (!IsServer || !isChatAttributed || !chatManager)
            {
                currentTargets.Clear();
                return;
            }
            foreach (var _targetClientId in currentTargets)
            {
                chatManager.RevokeChannelServer(powerChatId.Value, _targetClientId);
            }
            currentTargets.Clear();
        }

        private readonly List<GameState> _subscribedNights = new();

        // A copy of this power (stolen by Ugës, copied by Luma) is despawned once spent. Its night hook used to stay
        // subscribed: at the next night it read the despawned object's chat id (0 = the GENERAL channel) and revoked
        // the general chat of its targets. Close its own channel now and unsubscribe.
        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                RevokeInkChannelServer();
                foreach (GameState _night in _subscribedNights)
                {
                    if (_night != null)
                    {
                        _night.onStateStartServer -= OnNightStartedServer;
                        _night.onStateEndServer -= OnNightEndedServer;
                    }
                }
                _subscribedNights.Clear();
                if (_rejoins != null) _rejoins.onPlayerRejoinedServer -= OnPlayerRejoinedServer;
            }
            if (_phone != null) _phone.Forget(this);
            base.OnNetworkDespawn();
        }

        private void AttributeBoundByInkChat()
        {
            if (!IsServer)
            {
                Debug.LogError("BoundByInk should be called on server only.");
                return;
            }
            
            if (isChatAttributed)
            {
                Debug.LogError("BoundByInk chat already attributed.");
                return;
            }
            
            int _chatId = PRIMORDIAL_CHAT_ID_BEGIN;
            while (usedBoundByInkIds.Contains(_chatId))
            {
                _chatId++;
            }
            
            powerChatId.Value = _chatId;
            usedBoundByInkIds.Add(_chatId);
            chatManager.GrantChannelServer(_chatId, Loc.Token("Lié par l'encre"), ownerClientId.Value); // NET-11: server membership
        }

        protected override void StopUse()
        {
            base.StopUse();
            selectionFlowService.CancelSelection();
        }
    }
}