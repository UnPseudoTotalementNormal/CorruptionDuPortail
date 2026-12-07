using System;
using System.Collections.Generic;
using GameLogic;
using GameLogic.GameStates;
using Unity.Netcode;

namespace RoleTarget
{
    public class RoleTargetSystem : NetworkBehaviour
    {
        // Story 10.2 (Epic 10 / D4): the gameplay consumers (targeting powers + RobotBoardInfo) were
        // rerouted off this global onto an injected roleTargetSystem field, resolved through
        // CompositionRoot. The static now backs ONLY one recorded-caller exception: the CompositionRoot
        // targeting accessor (the one sanctioned locator, since RoleTargetSystem is not de-singletonised).
        // recorded §4 census survivor (12.3 strategy B), whitelisted in StaticSingletonCensusGuardTests
        public static RoleTargetSystem instance;
        
        public List<TargetingData> currentTargetingDataList = new();

        // Published in Awake (scene load) as well as on spawn: consumers resolve it in their own OnNetworkSpawn, and
        // in-scene objects spawn in no guaranteed order (RobotBoardInfo spawning first kept a null reference all game).
        private void Awake()
        {
            if (instance != null && instance != this)
            {
                return;
            }
            instance = this;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            // A spawned system wins over one that only went through Awake (a template never spawned): the
            // executors resolve it server-side.
            if (instance != null && instance != this && instance.IsSpawned)
            {
                return;
            }
            instance = this;
        }

        public override void OnNetworkDespawn()
        {
            if (instance == this)
            {
                instance = null;
            }

            base.OnNetworkDespawn();
        }

        // Bound once the GameManager cloned its states, never from Start: Start could run before the clones exist
        // and hook the uncloned asset, whose night start never fires (the targets of every night then piled up).
        private GameManager boundGameManager;
        private GameState[] boundAwakeningStates = Array.Empty<GameState>();

        private void Start()
        {
            boundGameManager = GameManager.For(NetworkManager);
            if (boundGameManager == null)
            {
                Diagnostics.Logs.GameLog.Warn("power", "targeting.bind.refused", "reason", "no-game-manager");
                return;
            }
            boundGameManager.WhenGameStatesCreated(BindAwakeningStates);
        }

        private void BindAwakeningStates()
        {
            UnbindAwakeningStates();
            boundAwakeningStates = boundGameManager.GetGameStates(typeof(AwakeningState));
            foreach (GameState _awakeningState in boundAwakeningStates)
            {
                _awakeningState.onStateStartClient += ResetTargetingData;
            }
            Diagnostics.Logs.GameLog.Info("power", "targeting.bound", "states", boundAwakeningStates.Length);
        }

        private void UnbindAwakeningStates()
        {
            foreach (GameState _awakeningState in boundAwakeningStates)
            {
                if (_awakeningState != null)
                {
                    _awakeningState.onStateStartClient -= ResetTargetingData;
                }
            }
            boundAwakeningStates = Array.Empty<GameState>();
        }

        public override void OnDestroy()
        {
            UnbindAwakeningStates();
            if (boundGameManager != null)
            {
                boundGameManager.onGameStatesCreated -= BindAwakeningStates;
            }
            base.OnDestroy();
        }

        private void ResetTargetingData()
        {
            currentTargetingDataList.Clear();
            // The card marks that only tell about last night (the Orpheline's visits) go with last night's targets.
            if (Board.CardEffectManager.instance != null) Board.CardEffectManager.instance.ClearNightOnlyEffects();
        }

        public void NewTargeting(TargetingData _targetingData)
        {
            NewTargetingRpc(_targetingData);
        }

        public void NewTargeting(ulong _targeterId, ulong _targetId)
        {
            NewTargetingRpc(new TargetingData(_targeterId, _targetId));
        }

        [Rpc(SendTo.Server)]
        private void NewTargetingRpc(TargetingData _targetingData)
        {
            Diagnostics.Logs.GameLog.Info("power", "targeting.recorded", "targeter", _targetingData.targeterId,
                "target", _targetingData.targetId);
            ReceiveTargetingDataRpc(_targetingData);
        }
        
        /// <summary>
        /// Server-only: raised the instant a new targeting is recorded, carrying (targeter, target). For
        /// powers that must react the moment they are targeted rather than at end of night — the Orpheline's
        /// passive drops a private icon on the targeter's thumbnail as soon as it fires.
        /// </summary>
        public event Action<TargetingData> onTargetingAddedServer;

        [Rpc(SendTo.Everyone)]
        private void ReceiveTargetingDataRpc(TargetingData _targetingData)
        {
            currentTargetingDataList.Add(_targetingData);
            if (IsServer)
            {
                onTargetingAddedServer?.Invoke(_targetingData);
            }
        }
        
        public HashSet<ulong> GetAllTargetersForTarget(ulong _targetId)
        {
            HashSet<ulong> _targeterIdList = new();
            foreach (var _targetingData in currentTargetingDataList)
            {
                if (_targetingData.targetId == _targetId)
                {
                    _targeterIdList.Add(_targetingData.targeterId);
                }
            }
            return _targeterIdList;
        }
        
        public List<TargetingData> GetAllTargetingDataForTarget(ulong _targetId)
        {
            List<TargetingData> _targetingDataList = new();
            foreach (var _targetingData in currentTargetingDataList)
            {
                if (_targetingData.targetId == _targetId)
                {
                    _targetingDataList.Add(_targetingData);
                }
            }
            return _targetingDataList;
        }
        
        public List<TargetingData> GetAllTargetingDataForTargeter(ulong _targeterId)
        {
            List<TargetingData> _targetingDataList = new();
            foreach (var _targetingData in currentTargetingDataList)
            {
                if (_targetingData.targeterId == _targeterId)
                {
                    _targetingDataList.Add(_targetingData);
                }
            }
            return _targetingDataList;
        }
    }

    [Serializable]
    public class TargetingData : INetworkSerializable
    {
        public ulong targeterId;
        public ulong targetId;

        public TargetingData() { }
        
        public TargetingData(ulong _targeterId, ulong _targetId)
        {
            targeterId = _targeterId;
            targetId = _targetId;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> _serializer) where T : IReaderWriter
        {
            _serializer.SerializeValue(ref targeterId);
            _serializer.SerializeValue(ref targetId);
        }
    }
}
