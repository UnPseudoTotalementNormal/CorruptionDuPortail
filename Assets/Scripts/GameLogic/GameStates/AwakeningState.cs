#region

using System;
using System.Collections.Generic;
using System.Linq;
using AudioSystem;
using Characters;
using Characters.Powers;
using CorruptionDuPortail.Domain;
using Extensions;
using FMODUnity;
using Network;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

#endregion

namespace GameLogic.GameStates
{
    [Serializable]
    [CreateAssetMenu(fileName = "AwakeningState", menuName = "GameStates/AwakeningState")]
    public class AwakeningState : GameState
    {
        public List<AwakeningLayerObject> awakeningOrder;

        // T29 "Nuit rapide" (lobby option): the same roles grouped into 3 calls, so the night lasts at most
        // 3 x CompactLayerMaxTime. Empty = the option falls back to the classic order.
        public List<AwakeningLayerObject> compactAwakeningOrder = new();

        // Nuit rapide: a call lasts 45 s at most (60 s in the classic order, the powers' maxWaitTime).
        public const float CompactLayerMaxTime = 45f;
        // Nuit rapide: an awake fake role may fall asleep once 5 s have passed, 1 chance in 30 per second.
        public const float CompactFakeSleepDelay = 5f;
        public const float CompactFakeSleepRatePerSecond = 1f / 30f;

        // Vrac 09/12 F1: after the last call, a short "end of the evening" before the day, while someone may still send
        // an anonymous message (the last players had no time left once their power was done). The candle counts it.
        public const float EveningSeconds = 15f;
        private bool _evening;

        /// <summary>True when this night runs the compact 3-call order (host's lobby option, replicated).</summary>
        public bool IsCompactNight => gameSettingsManager != null && gameSettingsManager.CompactNight
                                      && compactAwakeningOrder != null && compactAwakeningOrder.Count > 0;

        /// <summary>The order this night follows: <see cref="compactAwakeningOrder"/> or <see cref="awakeningOrder"/>.</summary>
        public List<AwakeningLayerObject> ActiveOrder => IsCompactNight ? compactAwakeningOrder : awakeningOrder;
        public List<Character> currentlyAwakenedCharacters = new();
        
        public int currentAwakeningIndex;

        public float currentAwakeningTimer;
        public float currentAwakeningMaxTime;
        
        private float updateAwakeningTimer;
        private const float UpdateAwakeningTimerInterval = 1f;
        
        private Dictionary<FixedString64Bytes, int> _awakeningLayerCache;
        private List<AwakeningLayerObject> _awakeningLayerCacheOrder;
        
        private Dictionary<Character, NetworkVariable<bool>.OnValueChangedDelegate> characterAwakeningCallbacks = new();
        
        public EventReference awakeningAnnouncementSound;
        public EventReference awakenedLoopSound;
        public const string AWAKENED_LOOP_KEY = "AwakenedLoopFeedback";

        public int GetAwakeningLayerIndex(Role _role)
        {
            if (_role == null)
            {
                return int.MaxValue;
            }

            List<AwakeningLayerObject> _order = ActiveOrder;
            if (_awakeningLayerCache == null || _awakeningLayerCacheOrder != _order)
            {
                _awakeningLayerCache = new Dictionary<FixedString64Bytes, int>();
                _awakeningLayerCacheOrder = _order;
                for (int i = 0; i < _order.Count; i++)
                {
                    foreach (var _rdo in _order[i].awakeningCharacters)
                    {
                        if (_rdo != null && _rdo.role != null)
                        {
                            if (!_awakeningLayerCache.ContainsKey(_rdo.role.roleName))
                            {
                                _awakeningLayerCache[_rdo.role.roleName] = i;
                            }
                        }
                    }
                }
            }

            if (_awakeningLayerCache.TryGetValue(_role.roleName, out int _index))
            {
                return _index;
            }

            return int.MaxValue;
        }

        private void AwakeLayer(int _layerToAwake)
        {
            SleepCurrentlyAwakenedCharacters();

            foreach (RoleDataObject _roleToAwake in ActiveOrder[_layerToAwake].awakeningCharacters)
            {
                List<Character> _charactersInGame = CharacterQuery.GetCharacters().ToList();
                foreach (Character _currentCharacter in _charactersInGame)
                {
                    if (!_currentCharacter.role.IsTheSameRole(_roleToAwake.role))
                    {
                        continue;
                    }
                    
                    if (_currentCharacter.isChained.Value || _currentCharacter.isEliminated.Value)
                    {
                        continue;
                    }

                    // Rejoin step 1: a real player away (seat reserved after a disconnect) sleeps through his turn.
                    if (gameManager.HasClientLeft(_currentCharacter.ownerClientId.Value))
                    {
                        Debug.Log($"[LEAVE] Awakening: {_currentCharacter.ownerClientId.Value} is away (seat reserved) — skipped.");
                        Diagnostics.Logs.GameLog.Info("night", "night.skip.away", "seat", _currentCharacter.ownerClientId.Value, "layer", _layerToAwake);
                        continue;
                    }
                    
                    currentlyAwakenedCharacters.Add(_currentCharacter);

                    _currentCharacter.AwakenCharacterServerRpc();
                }
            }
            currentAwakeningMaxTime = currentAwakeningTimer = CalculateAwakeningTimer(currentlyAwakenedCharacters.Select(_character => _character.role).ToList());
            // Layers nobody plays in this game start and end in the same frame: not logged.
            if (currentlyAwakenedCharacters.Count > 0) Diagnostics.Logs.GameLog.Guarded(() => Diagnostics.Logs.GameLog.Info("night", "night.layer.start", "index", _layerToAwake,
                "roles", ActiveOrder[_layerToAwake].awakeningCharacters.Where(_r => _r != null && _r.role != null).Select(_r => _r.role.roleName.ToString()).ToList(),
                "awake", currentlyAwakenedCharacters.Select(_c => _c.ownerClientId.Value).ToList(), "timer", currentAwakeningMaxTime));
            
            gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningMaxTimeRpc), new[] {new NetworkSerializableObject(currentAwakeningMaxTime)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
            gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningIndexRpc), new NetworkSerializableObject[] {new(currentAwakeningIndex)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
            gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningTimerRpc), new NetworkSerializableObject[] {new(currentAwakeningTimer)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
        }

        // Playtest logs only: true while the previous layer is put to sleep, so its expected layer-mismatch wake-ups stay silent.
        private bool _sleepingPreviousLayer;

        private void SleepCurrentlyAwakenedCharacters()
        {
            _sleepingPreviousLayer = true;
            stayingAwake.Clear();
            try
            {
                foreach (var _awakenedCharacter in currentlyAwakenedCharacters)
                {
                    _awakenedCharacter.SleepCharacterServerRpc();
                }
            }
            finally
            {
                _sleepingPreviousLayer = false;
            }

            currentlyAwakenedCharacters.Clear();
        }

        public float CalculateAwakeningTimer(List<Role> _awakeningRoles)
        {
            if (_awakeningRoles.Count == 0)
            {
                return 0f;
            }
            
            float _maxAwakeningTime = 0f;
            foreach (var _role in _awakeningRoles)
            {
                foreach (var _power in _role.powers)
                {
                    _maxAwakeningTime = Mathf.Max(_maxAwakeningTime, _power.maxWaitTime);
                }
            }
            return IsCompactNight ? Mathf.Min(_maxAwakeningTime, CompactLayerMaxTime) : _maxAwakeningTime;
        }

        

        public override void OnStateCreated()
        { 
            base.OnStateCreated();
            _awakeningLayerCache = null;
            _awakeningLayerCacheOrder = null;
            Loop.onGameStarted += () =>
            {
                var _localCharacter = CharacterQuery.GetLocalCharacter(false);
                if (_localCharacter != null)
                {
                    _localCharacter.onCharacterAwakened += () =>
                    {
                        GameAudioManager.instance.PlayOneShot(awakeningAnnouncementSound);
                        GameAudioManager.instance.PlayEventInstance(awakenedLoopSound, AWAKENED_LOOP_KEY);
                    };
                    _localCharacter.onCharacterSleep += () =>
                    {
                        GameAudioManager.instance.StopEventInstance(AWAKENED_LOOP_KEY);
                    };
                }
            };
        }

        public override void OnStartStateServer()
        {
            base.OnStartStateServer();
            currentAwakeningIndex = 0;
            _evening = false;
            // One message a night: the flag is cleared when the night starts, not at each awakening (the Robot, with
            // unlimited messages, could send one before his call and a second one after).
            foreach (var _character in CharacterQuery.GetCharacters(false))
            {
                _character.hasSentMessageThisTurn.Value = false;
            }
            Diagnostics.Logs.GameLog.Info("night", "night.order", "mode", IsCompactNight ? "compact" : "classic", "layers", ActiveOrder.Count);
            AwakeLayer(currentAwakeningIndex);
            
            gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningIndexRpc), new NetworkSerializableObject[] {new(currentAwakeningIndex)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
            gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningTimerRpc), new NetworkSerializableObject[] {new(currentAwakeningTimer)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
            
            foreach (var _character in CharacterQuery.GetCharacters(false))
            {
                // Créer une fonction anonyme avec le paramètre ownerId et la stocker
                NetworkVariable<bool>.OnValueChangedDelegate _callback = (_previousValue, _newValue) => 
                {
                    OnCharacterAwakeningChanged(_previousValue, _newValue, _character.ownerClientId.Value);
                };
                
                characterAwakeningCallbacks[_character] = _callback;
                _character.isAwakened.OnValueChanged += _callback;
            }
        }

        private void OnCharacterAwakeningChanged(bool _previousValue, bool _newValue, ulong _ownerId)
        {
            if (!gameManager.NetworkManager.IsServer)
            {
                Debug.LogError("OnCharacterAwakeningChanged can only be called on the server");
                return;
            }
            
            if (_newValue)
            {
                return;
            }
            
            var _character = CharacterQuery.GetCharacter(_ownerId, false);
            int _awakeningIndexForCharacter = GetAwakeningLayerIndex(_character.role);
            
            if (_awakeningIndexForCharacter != currentAwakeningIndex)
            {
                if (!_sleepingPreviousLayer)
                {
                    Diagnostics.Logs.GameLog.Warn("night", "night.awake.ignored", "seat", _ownerId, "roleLayer", _awakeningIndexForCharacter,
                        "currentLayer", currentAwakeningIndex, "awaited", currentlyAwakenedCharacters.Contains(_character), "reason", "layer-mismatch");
                }
                return;
            }
            
            currentlyAwakenedCharacters.Remove(_character);

            if (currentlyAwakenedCharacters.Count == 0)
            {
                GoToNextAwakeLayer("all-slept");
            }
        }

        /// <summary>
        /// [LEAVE] Phase 2 (epic-player-leave-stability) — server hook the leave pipeline calls after a mid-game
        /// leaver is chained. Chaining sets <c>isChained</c> but does NOT sleep the character, so a leaver who was
        /// awakened this layer would keep <see cref="currentlyAwakenedCharacters"/> from ever draining and the night
        /// would hang (only the layer timer / fake-skip would eventually rescue it). This removes that specific
        /// leaver from the awaited set and re-runs the layer-complete check so the layer advances immediately.
        /// The pipeline only invokes this on the currently-active state (GameManager.UnblockCurrentStateAfterLeave),
        /// which is the "only act if AwakeningState is the current state" contract. Layer START already skips chained
        /// characters (AwakeLayer), so this only covers the mid-layer case.
        /// </summary>
        public void OnPlayerLeftServer(ulong _ownerId)
        {
            if (!gameManager.NetworkManager.IsServer)
            {
                Debug.LogError("OnPlayerLeftServer can only be called on the server");
                return;
            }

            var _character = CharacterQuery.GetCharacter(_ownerId, false);
            if (_character == null || !currentlyAwakenedCharacters.Contains(_character))
            {
                // Not the actor this layer is waiting on — nothing to drain.
                return;
            }

            Debug.Log($"[LEAVE] AwakeningState: chained leaver {_ownerId} was awakened this layer — draining it so the layer can advance.");
            Diagnostics.Logs.GameLog.Info("night", "night.drain.leaver", "seat", _ownerId, "awakened", _character.isAwakened.Value, "remaining", currentlyAwakenedCharacters.Count);

            // Prefer the production drain: sleeping flips isAwakened, whose OnValueChanged fires
            // OnCharacterAwakeningChanged, which removes the character and advances the layer if it empties.
            // Only sleep if still awakened (otherwise no OnValueChanged fires).
            if (_character.isAwakened.Value)
            {
                _character.SleepCharacterServerRpc();
            }

            // Safety net: if the OnValueChanged drain did NOT run (e.g. the awakening callback was not
            // subscribed for this character, or it was already asleep), remove + re-check here. If the callback
            // already drained it, Remove returns false and this is a no-op — so the layer never double-advances.
            if (currentlyAwakenedCharacters.Remove(_character) && currentlyAwakenedCharacters.Count == 0)
            {
                GoToNextAwakeLayer("player-left");
            }
        }

        public override void OnEndStateServer()
        {
            base.OnEndStateServer();
            foreach (var (_character, _callback) in characterAwakeningCallbacks)
            {
                _character.isAwakened.OnValueChanged -= _callback;
            }
            characterAwakeningCallbacks.Clear();
        }
        
        public override void OnStartStateClient()
        {
            base.OnStartStateClient();
            _ = boardManager.ShowAllPlayerCards();
        }
        
        public override void OnEndStateClient()
        {
            base.OnEndStateClient();
        }

        public override void StateUpdateServer()
        {
            base.StateUpdateServer();
            LetTheWatchersSleep(Time.deltaTime);
            currentAwakeningTimer -= Time.deltaTime;
            updateAwakeningTimer -= Time.deltaTime;
            
            if (updateAwakeningTimer <= 0)
            {
                updateAwakeningTimer = UpdateAwakeningTimerInterval;
                gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningTimerRpc), new NetworkSerializableObject[] {new(currentAwakeningTimer)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
            }

            if (_evening)
            {
                List<ulong> _writers = PlayersWhoMaySendAMessage();
                if (currentAwakeningTimer > 0 && _writers.Count > 0)
                {
                    return;
                }
                Diagnostics.Logs.GameLog.Info("night", "night.evening.end", "reason", _writers.Count > 0 ? "timeout" : "all-sent",
                    "stillMaySend", _writers);
                EndNight();
                return;
            }
            
            bool _compact = IsCompactNight;
            bool _fakesMayAct = _compact
                ? currentAwakeningMaxTime - currentAwakeningTimer >= CompactFakeSleepDelay
                : currentAwakeningTimer <= currentAwakeningMaxTime / 1.25f;
            if (_fakesMayAct) //handle fake skip/used power
            {
                var _fakeAwakenedCharacters = CharacterQuery.GetCharacters(false)
                    .Where(_c => _c.ownerClientId.Value.IsFakeClientId() && _c.isAwakened.Value);
                // Per-frame chance from a per-SECOND rate, so a fake role's wait no longer depends on the host's
                // framerate (it was a flat 0.00045 per frame: ~37 s on average at 60 fps, ~4 s at 500 fps).
                float _sleepChance = FakeSleepChance(Time.deltaTime, _compact ? CompactFakeSleepRatePerSecond : FAKE_SLEEP_RATE_PER_SECOND);
                foreach (var _fakeAwakenedCharacter in _fakeAwakenedCharacters)
                {
                    // [DETERMINISM-QUARANTINE §3b B] Frame-timed RNG: call count depends on framerate. Out of scope for Phase 0 / Wave 1 — needs IGameClock + seed isolation (Wave). MUST NOT feed any golden. Proven isolated by AwakeningStateIsolationTests (no WinningCondition reads awakening state).
                    float _r = Random.Range(0.0f, 1.0f);
                    if (_r < _sleepChance)
                    {
                        Diagnostics.Logs.GameLog.Info("night", "night.autosleep", "seat", _fakeAwakenedCharacter.ownerClientId.Value,
                            "layer", currentAwakeningIndex, "reason", "fake-role");
                        _fakeAwakenedCharacter.SleepCharacterServerRpc();
                    }
                }
            }
            
            if (currentAwakeningTimer > 0)
            {
                return;
            }

            if (currentlyAwakenedCharacters.Count > 0)
            {
                Diagnostics.Logs.GameLog.Guarded(() => Diagnostics.Logs.GameLog.Info("night", "night.timeout", "layer", currentAwakeningIndex,
                    "notPlayed", currentlyAwakenedCharacters.Select(_c => _c.ownerClientId.Value).ToList(), "timer", currentAwakeningMaxTime));
            }
            GoToNextAwakeLayer(currentlyAwakenedCharacters.Count > 0 ? "timeout" : "empty-layer");
        }

        // Rate at which an awake fake role goes back to sleep once a fifth of its layer has elapsed: the old
        // per-frame chance (0.00045) at the 60 fps it was tuned for, so the average wait is unchanged there.
        public const float FAKE_SLEEP_RATE_PER_SECOND = 0.00045f * 60f;

        /// <summary>Chance that an awake fake role falls asleep during a frame of <paramref name="_deltaTime"/> seconds.</summary>
        public static float FakeSleepChance(float _deltaTime) => FakeSleepChance(_deltaTime, FAKE_SLEEP_RATE_PER_SECOND);

        /// <summary>Same, for a given per-second rate (the compact night uses <see cref="CompactFakeSleepRatePerSecond"/>).</summary>
        public static float FakeSleepChance(float _deltaTime, float _ratePerSecond)
        {
            if (_deltaTime <= 0f)
            {
                return 0f;
            }
            return 1f - Mathf.Exp(-_ratePerSecond * _deltaTime);
        }

        // _reason: playtest logs only (all-slept, timeout, empty-layer, player-left).
        private void GoToNextAwakeLayer(string _reason)
        {
            if (_reason != "empty-layer") Diagnostics.Logs.GameLog.Info("night", "night.layer.end", "index", currentAwakeningIndex, "reason", _reason);
            currentAwakeningIndex++;
            
            if (currentAwakeningIndex >= ActiveOrder.Count)
            {
                SleepCurrentlyAwakenedCharacters();
                List<ulong> _writers = PlayersWhoMaySendAMessage();
                if (_writers.Count == 0)
                {
                    EndNight();
                    return;
                }
                _evening = true;
                currentAwakeningMaxTime = currentAwakeningTimer = EveningSeconds;
                Diagnostics.Logs.GameLog.Info("night", "night.evening.start", "seconds", EveningSeconds, "maySend", _writers);
                gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningMaxTimeRpc), new[] {new NetworkSerializableObject(currentAwakeningMaxTime)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
                gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningIndexRpc), new NetworkSerializableObject[] {new(currentAwakeningIndex)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
                gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningTimerRpc), new NetworkSerializableObject[] {new(currentAwakeningTimer)}, new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
                return;
            }
            
            AwakeLayer(currentAwakeningIndex);
            
            gameManager.DoStateMethodRpc(GetType().FullName, nameof(UpdateAwakeningTimerRpc), 
                new NetworkSerializableObject[] {new(currentAwakeningTimer)}, 
                new CustomRpcParams(CustomRpcParams.RpcTargetType.notHost));
        }

        private void EndNight()
        {
            _evening = false;
            Diagnostics.Logs.GameLog.Info("night", "night.end", "layers", ActiveOrder.Count);
            Loop.NextGameState();
        }

        /// <summary>Server: the real players still present who could send an anonymous message tonight.</summary>
        private List<ulong> PlayersWhoMaySendAMessage() => CharacterQuery.GetCharacters(false)
            .Where(_c => !_c.ownerClientId.Value.IsFakeClientId() && !gameManager.HasClientLeft(_c.ownerClientId.Value)
                         && MessageSystem.MessageAvailability.CanSend(true, _c.messageLeft.Value, _c.hasSentMessageThisTurn.Value))
            .Select(_c => _c.ownerClientId.Value)
            .ToList();

        public override void StateUpdateClient()
        {
            base.StateUpdateClient();

            if (gameManager.IsServer)
            {
                return;
            }
            currentAwakeningTimer -= Time.deltaTime;
        }
        
        private void UpdateAwakeningTimerRpc(float _newAwakeningTimer)
        {
            if (gameManager.IsServer)
            {
                return;
            }
            currentAwakeningTimer = _newAwakeningTimer;
        }
        
        private void UpdateAwakeningIndexRpc(int _newAwakeningIndex)
        {
            if (gameManager.IsServer)
            {
                return;
            }
            currentAwakeningIndex = _newAwakeningIndex;
        }
        
        private void UpdateAwakeningMaxTimeRpc(float _newAwakeningMaxTime)
        {
            if (gameManager.IsServer)
            {
                return;
            }
            currentAwakeningMaxTime = _newAwakeningMaxTime;
        }

        public void OnPowerUsedServer(Power _newPower)
        {
            if (!gameManager.NetworkManager.IsServer)
            {
                Debug.LogError("OnPowerUsedServer can only be called on the server");
                return;
            }
            
            var _character = CharacterQuery.GetCharacter(_newPower.ownerClientId.Value, false);
            if (!currentlyAwakenedCharacters.Contains(_character))
            {
                return;
            }

            bool _canPlay = false;
            foreach (var _power in _character.role.powers)
            {
                if (_power.IsPassive)
                {
                    continue;
                }
                
                if (_power.CanUse())
                {
                    _canPlay = true;
                    break;
                }
            }

            if (_canPlay)
            {
                return;
            }
            
            // His power's object is on its way to the card (maquettes objets-animes v1): he stays awake long enough to see
            // it, his lamp and the « Vous vous rendormez » parchment wait. A simulated bot has nothing to look at.
            float _stay = _character.ownerClientId.Value.IsFakeClientId() ? 0f : PowerActTimeline.StayAwake(_newPower.ActKind);
            if (_stay > 0f)
            {
                stayingAwake[_character] = _stay;
                Diagnostics.Logs.GameLog.Info("night", "night.stay.awake", "seat", _character.ownerClientId.Value, "layer", currentAwakeningIndex,
                    "seconds", _stay, "reason", _newPower.ActKind);
                return;
            }
            SleepAfterLastPower(_character);
        }

        private void SleepAfterLastPower(Character _character)
        {
            Diagnostics.Logs.GameLog.Info("night", "night.autosleep", "seat", _character.ownerClientId.Value, "layer", currentAwakeningIndex,
                "reason", "no-usable-power");
            _character.SleepCharacterServerRpc();
        }

        // Server: who has played his last power and is still watching it, and for how long.
        private readonly Dictionary<Character, float> stayingAwake = new();

        private void LetTheWatchersSleep(float _seconds)
        {
            if (stayingAwake.Count == 0)
            {
                return;
            }
            foreach (Character _character in stayingAwake.Keys.ToList())
            {
                float _left = stayingAwake[_character] - _seconds;
                if (_left > 0f)
                {
                    stayingAwake[_character] = _left;
                    continue;
                }
                stayingAwake.Remove(_character);
                if (_character && _character.isAwakened.Value) // he may have pressed « Se rendormir », or left
                {
                    SleepAfterLastPower(_character);
                }
            }
        }
    }
}

[Serializable]
public class AwakeningLayerObject
{
    public List<RoleDataObject> awakeningCharacters = new();
    
    public RoleDataObject this[int key]
    {
        get { return awakeningCharacters[key]; }
        set { awakeningCharacters[key] = value; }
    }
}