using System;
using AudioSystem;
using Board;
using Characters;
using ChatSystem;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using Cysharp.Threading.Tasks;
using Extensions;
using FMODUnity;
using UnityEngine;

namespace GameLogic.GameStates
{
    [Serializable]
    [CreateAssetMenu(fileName = "ChainingState", menuName = "GameStates/ChainingState")]
    public class ChainingState : GameState
    {
        public EventReference chainingAnnouncementSound;
        
        public override void OnStateCreated()
        { 
            base.OnStateCreated();
        }

        public override void OnStartStateServer()
        {
            base.OnStartStateServer();
            Diagnostics.Logs.GameLog.Guarded(() =>
            {
                var _seats = new System.Collections.Generic.List<ulong>();
                foreach (var _id in chainingManager.chainingPlayers) _seats.Add(_id);
                Diagnostics.Logs.GameLog.Info("chain", "chain.server.start", "seats", _seats);
            });
            foreach (var _chainingPlayerId in chainingManager.chainingPlayers)
            {
                chainingManager.ChainCharacterRpc(_chainingPlayerId);
            }
        }

        public override void OnEndStateServer()
        {
            base.OnEndStateServer();
        }

        public override void OnEndStateClient()
        {
            base.OnEndStateClient();
        }

        public override void OnStartStateClient()
        {
            base.OnStartStateClient();

            HandleChainingStateClientAsync().Forget(); // UniTaskVoid: an exception reaches the log (a discarded Task swallowed it)
        }

        private async UniTaskVoid HandleChainingStateClientAsync()
        {
            // NET-06: snapshot the ids now. The host clears the replicated list when ITS animation ends; enumerating the
            // live NetworkList across awaits truncated the loop on any slower client (chain animations skipped).
            var _chainingCharactersId = new System.Collections.Generic.List<ulong>();
            foreach (var _id in chainingManager.chainingPlayers)
            {
                _chainingCharactersId.Add(_id);
            }
            // Their cards get their chains while the cat holds them, not as soon as the server says so.
            ForEachCardOf(_chainingCharactersId, _card => _card.HoldChains());
            foreach (var _chainingCharacterId in _chainingCharactersId)
            {
                var _chainingCharacter = CharacterQuery.GetCharacter(_chainingCharacterId);
                // [LEAVE] Phase 2 — the id may reference a character that was already removed (a leaver), so
                // GetCharacter returns null. Skip it: the animation loop must never NRE on an absent character.
                if (_chainingCharacter == null)
                {
                    Debug.Log($"[LEAVE] ChainingState: character {_chainingCharacterId} no longer present — skipping its chaining animation.");
                    Diagnostics.Logs.GameLog.Info("chain", "chain.skip.absent", "seat", _chainingCharacterId);
                    continue;
                }

                // The board (scene) can go away mid-animation (this client dropped or left): the animation is tied to
                // the board's and the card's lifetime and simply stops, instead of touching destroyed cards.
                try
                {
                    try
                    {
                        await DoChainingReveal(_chainingCharacterId, _chainingCharacter);
                    }
                    finally
                    {
                        ForEachCardOf(new[] { _chainingCharacterId }, _card => _card.FinishChains());
                    }
                    WriteInChat(_chainingCharacter);
                    await UniTask.Delay(TimeSpan.FromSeconds(1f), cancellationToken: boardManager.GetCancellationTokenOnDestroy());
                }
                catch (OperationCanceledException)
                {
                    Diagnostics.Logs.GameLog.Warn("chain", "chain.reveal.cancelled", "seat", _chainingCharacterId, "board", (bool)boardManager);
                    if (!boardManager)
                    {
                        return; // the scene went away: nothing left to animate or advance
                    }
                    // Only that card was destroyed (board rebuilt): go on, the server must still advance the loop.
                }
            }

            if (gameManager.IsServer)
            {
                chainingManager.chainingPlayers.Clear();
                // Left meanwhile (a leaver's victory re-check jumped to GameEndingState): advancing from there wrapped
                // the loop back to the lobby. Only a live chaining advances. Checked by TYPE, not IsStateActive(): the
                // loop holds two ChainingState instances and DoStateMethodRpc runs this flow on the first one of the
                // type, whichever of them is current.
                if (!(gameManager.GetGameState(gameManager.currentGameStateIndex.Value) is ChainingState))
                {
                    Debug.Log("[LEAVE] ChainingState: no longer the current state when its animation ended — not advancing.");
                    return;
                }
                // The network stopped while the chains played (Relay allocation lost, host leaving): advancing then ran
                // the portal's decision on a dead session and threw in GameSnapshotBuilder (autoplay, 2026-12-06).
                Unity.Netcode.NetworkManager _network = gameManager.NetworkManager;
                if (_network == null || !_network.IsListening || _network.ShutdownInProgress)
                {
                    Diagnostics.Logs.GameLog.Warn("chain", "chain.server.stopped", "reason", "network-stopped");
                    return;
                }
                Debug.Log("ChainingState completed on server, moving to next state.");
                Diagnostics.Logs.GameLog.Info("chain", "chain.server.done", "seats", _chainingCharactersId);
                Loop.NextGameState();
            }
        }

        private void ForEachCardOf(System.Collections.Generic.ICollection<ulong> _seats, Action<Card> _do)
        {
            if (!boardManager)
            {
                return; // the scene went away
            }
            foreach (Card _card in boardManager.visibleCards)
            {
                if (_card && _card.characterInfo && _seats.Contains(_card.characterInfo.ownerClientId.Value))
                {
                    _do(_card);
                }
            }
        }

        // The role a chaining reveals was written nowhere (maquettes enchainement v5: M1). Each screen writes its own line, in
        // its language, once its own moment is over: never before the player has seen it.
        private void WriteInChat(Character _chained)
        {
            if (chatManager == null)
            {
                Diagnostics.Logs.GameLog.Warn("chain", "chain.chat.skipped", "reason", "no-chat");
                return;
            }
            if (!_chained)
            {
                return; // gone while its moment played
            }
            string _pseudo = _chained.GetOwnerPseudo();
            string _role = _chained.role != null ? RoleNames.WithoutTitle(Loc.Tr(_chained.role.roleName.ToString())) : null;
            string _line = string.IsNullOrEmpty(_role) ? Loc.Tr("{0} est enchaîné.", _pseudo) : _chained.role.factionType switch
            {
                FactionType.anomaly => Loc.Tr("{0} est enchaîné.\nC'était {1}, une Anomalie.", _pseudo, _role),
                FactionType.chosen => Loc.Tr("{0} est enchaîné.\nC'était {1}, un Innocent.", _pseudo, _role),
                FactionType.marginal => Loc.Tr("{0} est enchaîné.\nC'était {1}, un Solitaire.", _pseudo, _role),
                _ => Loc.Tr("{0} est enchaîné.", _pseudo),
            };
            chatManager.AddMessageLocal(_line, ChatManager.SERVER_CLIENT_ID, (int)ChatWindowIDs.Server);
            Diagnostics.Logs.GameLog.Info("chain", "chain.chat.line", "seat", _chained.ownerClientId.Value,
                "role", _chained.role != null ? _chained.role.roleName.ToString() : null);
        }

        // T19: the chained cat itself, filmed from the front (lifted, dropped, splatch, frozen). The card that used to
        // turn over on the table is gone (Poyo, 2026-10-21): by day the table is away and the cards are on screen, where
        // the chained player's card shows its role once the reveal lands.
        private async UniTask DoChainingReveal(ulong _chainingCharacterId, Character _chainingCharacter)
        {
            var _boardAlive = boardManager.GetCancellationTokenOnDestroy();
            await UniTask.Delay(TimeSpan.FromSeconds(0.25f), cancellationToken: _boardAlive);

            GameAudioManager.instance.PlayOneShot(chainingAnnouncementSound.GetPath());
            if (chainingManager.RevealDirector != null)
            {
                await chainingManager.RevealDirector.PlayAsync(_chainingCharacterId, _boardAlive);
            }
            else
            {
                Diagnostics.Logs.GameLog.Warn("chain", "chain.reveal.skipped", "seat", _chainingCharacterId, "reason", "no-director");
            }
            if (_chainingCharacter.role != null)
            {
                GameAudioManager.instance.PlayOneShot(_chainingCharacter.role.onChainingSound.GetPath());
            }
        }
    }
}
