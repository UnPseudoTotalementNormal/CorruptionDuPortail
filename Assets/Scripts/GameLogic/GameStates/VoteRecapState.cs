#region

using System;
using System.Linq;
using AudioSystem;
using Board.UI.VoteCanvas;
using Characters;
using CorruptionDuPortail.Domain;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using Extensions;
using FMODUnity;
using UnityEngine;

#endregion

namespace GameLogic.GameStates
{
    [Serializable]
    [CreateAssetMenu(fileName = "VoteRecapState", menuName = "GameStates/VoteRecapState")]
    public class VoteRecapState : GameState
    {
        public float recapDuration; //useless rn
        
        private float recapTimer;
        
        [SerializeField] private GameObject cardPrefab;

        [HideInInspector] public Transform spawnedCard;
        
        public event Action onShowVoteRecap;
        public event Action onHideVoteRecap;

        /// <summary>
        /// What the vote ends on, told to the players (maquettes enchainement v5). <see cref="VoteVerdict.Chained"/>: while the
        /// counts show, when the chained player's grow (A2). Otherwise: as the counts go, nobody is chained (M3).
        /// </summary>
        public event Action<VoteVerdict> onVerdict;

        // The counts stand alone first, then the one that decides comes forward.
        private const float VerdictAfterSeconds = 1.3f;
        private const float CountsSeconds = 5f;
        
        public override void OnStateCreated()
        { 
            base.OnStateCreated();
        }

        public override void OnStartStateServer()
        {
            base.OnStartStateServer();
            recapTimer = recapDuration;
        }

        public override void OnEndStateServer()
        {
            base.OnEndStateServer();
        }
        
        public override void OnStartStateClient()
        {
            base.OnStartStateClient();
            OnStartStateClientAsync().Forget();
        }

        private async UniTaskVoid OnStartStateClientAsync()
        {
            try
            {
                // Tied to the board's lifetime: a client that drops or leaves mid-recap unloads the scene while this
                // awaits; the recap then stops (OperationCanceledException, silent) instead of touching destroyed cards.
                var _boardAlive = boardManager.GetCancellationTokenOnDestroy();
                await boardManager.ShowAllPlayerCards().AttachExternalCancellation(_boardAlive);

                await UniTask.Delay(TimeSpan.FromSeconds(1), cancellationToken: _boardAlive);

                await ShowVoteResult(_boardAlive);

                // The recap may have been left meanwhile (a leaver's grace expired and the victory re-check jumped to
                // GameEndingState): advancing from there wrapped the loop back to the lobby. Only a live recap advances.
                // Checked by TYPE (DoStateMethodRpc runs this flow on the first instance of the type).
                if (gameManager.IsServer && !(gameManager.GetGameState(gameManager.currentGameStateIndex.Value) is VoteRecapState))
                {
                    Debug.Log("[LEAVE] VoteRecapState: no longer the current state when its recap ended — not advancing.");
                    Diagnostics.Logs.GameLog.Info("state", "state.advance.skipped", "from", nameof(VoteRecapState), "current", gameManager.currentGameStateIndex.Value);
                }
                else if (VoteState.mostVotedPlayer == VoteState.SKIP_VOTE_ID)
                {
                    if (gameManager.IsServer)
                    {
                        Loop.NextGameState();
                    }
                }
                else
                {

                    Character _chainingCharacter = CharacterQuery.GetCharacter(VoteState.mostVotedPlayer);
                    if (gameManager.IsServer)
                    {
                        Loop.NextGameState();
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Annulation normale (changement d'état / destruction) : sortie silencieuse
            }
            catch (Exception e)
            {
                Debug.LogError($"Erreur dans VoteRecapState.OnStartStateClientAsync: {e}");
            }
        }

        private void SetVoteCanvasVisibility(bool visible)
        {
            foreach (var _card in boardManager.visibleCards)
            {
                if (!_card)
                {
                    continue;
                }
                var _voteCanvas = _card.GetComponentInChildren<VoteCanvas>();
                if (_voteCanvas)
                {
                    if (visible)
                    {
                        _voteCanvas.ShowCanvas();
                    }
                    else
                    {
                        _voteCanvas.HideCanvas();
                    }
                }
            }
        }

        private async UniTask ShowVoteResult(System.Threading.CancellationToken _boardAlive)
        {
            foreach (var _card in boardManager.visibleCards)
            {
                if (!_card)
                {
                    continue;
                }
                var _voteCanvas = _card.GetComponentInChildren<VoteCanvas>();
                if (_voteCanvas)
                {
                    _voteCanvas.ShowVoteCount(true);
                }
            }

            SetVoteCanvasVisibility(true);
            onShowVoteRecap?.Invoke();
            VoteVerdict _verdict = ReadVerdict();
            Diagnostics.Logs.GameLog.Info("vote", "vote.verdict", "verdict", _verdict.ToString(), "winner", VoteState.mostVotedPlayer);
            await UniTask.Delay(TimeSpan.FromSeconds(VerdictAfterSeconds), cancellationToken: _boardAlive);
            if (_verdict == VoteVerdict.Chained)
            {
                foreach (var _card in boardManager.visibleCards)
                {
                    if (_card && _card.voteCanvas && _card.characterInfo)
                    {
                        _card.voteCanvas.ShowVerdict(_card.characterInfo.ownerClientId.Value == VoteState.mostVotedPlayer);
                    }
                }
                onVerdict?.Invoke(_verdict);
            }
            await UniTask.Delay(TimeSpan.FromSeconds(CountsSeconds - VerdictAfterSeconds), cancellationToken: _boardAlive);
            SetVoteCanvasVisibility(false);
            onHideVoteRecap?.Invoke();
            if (_verdict != VoteVerdict.Chained)
            {
                onVerdict?.Invoke(_verdict);
            }
            await UniTask.Delay(TimeSpan.FromSeconds(1), cancellationToken: _boardAlive);
        }

        // The server's decision says whether a player is chained; the counts every client has say why nobody is.
        private VoteVerdict ReadVerdict()
        {
            if (VoteState.mostVotedPlayer != VoteState.SKIP_VOTE_ID)
            {
                return VoteVerdict.Chained;
            }
            var _votes = new System.Collections.Generic.List<VoteCount>();
            if (gameManager.GetGameStates(typeof(VoteState)).FirstOrDefault() is VoteState _vote)
            {
                foreach (var _bucket in _vote.votesForPlayer)
                {
                    _votes.Add(new VoteCount(_bucket.Key, _bucket.Value.Count));
                }
            }
            return VoteVerdictReader.Read(_votes, VoteState.SKIP_VOTE_ID) == VoteVerdict.Tie ? VoteVerdict.Tie : VoteVerdict.Nobody;
        }

        public override void OnEndStateClient()
        {
            base.OnEndStateClient();

            if (!spawnedCard)
            {
                return;
            }

            _ = boardManager.ShowAllPlayerCards();
        }

        public override void StateUpdateServer()
        {
            base.StateUpdateServer();
        }
        
        public override void StateUpdateClient()
        {
            base.StateUpdateClient();
        }
    }
}