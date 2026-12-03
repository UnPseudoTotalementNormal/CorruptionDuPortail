using System.Collections;
using Characters;
using Characters.Powers;
using GameLogic;
using AudioSystem;
using RoleTarget;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Netcode;
using System.Collections.Generic;

namespace Tests.PlayMode
{
    public class VisionPowerTests
    {
        private GameObject _networkManagerGo;
        private NetworkManager _networkManager;
        private GameObject _gameManagerGo;
        private GameManager _gameManager;
        private GameObject _characterManagerGo;
        private CharacterManager _characterManager;
        private GameObject _revealerGo;
        private GameInfoRevealer _revealer;
        private GameObject _compositionRootGo;

        private GameObject _dummyCharPrefab;

        private class DummyGameState : GameState 
        {
            public override void StateUpdateClient() {}
            public override void StateUpdateServer() {}
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _networkManagerGo = new GameObject("NetworkManager");
            _networkManager = _networkManagerGo.AddComponent<NetworkManager>();
            _networkManager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = _networkManagerGo.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>(),
                EnableSceneManagement = false 
            };
            
            _dummyCharPrefab = new GameObject("CharacterPrefab_Vision");
            _dummyCharPrefab.AddComponent<NetworkObject>();
            _dummyCharPrefab.AddComponent<Character>();
            _networkManager.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = _dummyCharPrefab });

            Assert.IsTrue(_networkManager.StartHost(), "NGO StartHost() failed — server did not start.");

            _gameManagerGo = new GameObject("GameManager");
            _gameManagerGo.AddComponent<NetworkObject>();
            _gameManager = _gameManagerGo.AddComponent<GameManager>();
            _gameManager.ignoreGameLoop = true;
            
            var dummyState = ScriptableObject.CreateInstance<DummyGameState>();
            _gameManager.gameStates.Add(dummyState, new GameStateSettings());

            _gameManager.GetComponent<NetworkObject>().Spawn();

            _characterManagerGo = new GameObject("CharacterManager");
            _characterManagerGo.AddComponent<NetworkObject>();
            _characterManager = _characterManagerGo.AddComponent<CharacterManager>();
            ReflectionHelper.SetPrivateField(_gameManager, "characterManager", _characterManager);
            _characterManager.GetComponent<NetworkObject>().Spawn();
            
            GameObject charactersParent = new GameObject("CharactersParent");
            charactersParent.AddComponent<NetworkObject>().Spawn();
            ReflectionHelper.SetPrivateField(_characterManager, "_charactersParent", charactersParent.transform);
            ReflectionHelper.SetPrivateField(_characterManager, "_characterPrefab", _dummyCharPrefab.GetComponent<NetworkObject>());

            _revealerGo = new GameObject("GameInfoRevealer");
            _revealerGo.AddComponent<NetworkObject>();
            _revealer = _revealerGo.AddComponent<GameInfoRevealer>();
            _revealer.GetComponent<NetworkObject>().Spawn();
            ReflectionHelper.SetPrivateField(_gameManager, "gameInfoRevealer", _revealer);
            ReflectionHelper.SetPrivateField(_revealer, "characterManager", _characterManager);
            // Story 8.3: GameInfoRevealer's game-loop reads now resolve through an injected [SerializeField]
            // gameManager (lane A), so the harness wires it like the production scene does.
            ReflectionHelper.SetPrivateField(_revealer, "gameManager", _gameManager);

            // Story 7.5: powers spawned in the test body resolve the revealer via
            // CompositionRoot.For(nm).GameInfoRevealer (the GameManager pass-through is gone), so the
            // harness registers a CompositionRoot for this NM.
            _compositionRootGo = NetworkTestHelper.RegisterCompositionRoot(_gameManager, _characterManager, _revealer);

            // Setup RoleTargetSystem (singleton)
            GameObject rtsGo = new GameObject("RoleTargetSystem");
            var rtsNetObj = rtsGo.AddComponent<NetworkObject>();
            var rts = rtsGo.AddComponent<RoleTargetSystem>();
            rtsNetObj.Spawn();

            // Setup BoardManager (singleton - in root namespace)
            GameObject boardManagerGo = new GameObject("BoardManager");
            ReflectionHelper.SetPrivateField(boardManagerGo.AddComponent<BoardManager>(), "characterManager", _characterManager);

            // Setup AudioManager (needed for Power)
            GameObject audioGo = new GameObject("AudioManager");
            audioGo.AddComponent<GameAudioManager>();

            // Deterministic wait for all network objects to be ready
            yield return NetworkTestHelper.WaitUntilAllSpawnedOrTimeout(_gameManager, _characterManager, _revealer);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
            yield return NetworkTestHelper.WaitUntilOrTimeout(() => _networkManager == null || !_networkManager.IsListening, 5f, "NGO did not stop listening within 5s after Shutdown().");

            // Note: Singletons are cleaned up by Object.Destroy calling OnDestroy in original scripts
            // or automatically handled by Unity on scene/test teardown.
            // Explicitly setting back to null via reflection if needed for read-only ones.
            ReflectionHelper.SetPrivateField(typeof(GameManager), "instance", null);
            ReflectionHelper.SetPrivateField(typeof(CharacterManager), "instance", null);
            ReflectionHelper.SetPrivateField(typeof(RoleTargetSystem), "instance", null);
            ReflectionHelper.SetPrivateField(typeof(BoardManager), "instance", null);
            ReflectionHelper.SetPrivateField(typeof(GameAudioManager), "instance", null);

            Object.Destroy(_gameManagerGo);
            Object.Destroy(_characterManagerGo);
            Object.Destroy(_revealerGo);
            Object.Destroy(_compositionRootGo);
            Object.Destroy(GameObject.Find("RoleTargetSystem"));
            Object.Destroy(GameObject.Find("BoardManager"));
            Object.Destroy(_networkManagerGo);
            Object.Destroy(_dummyCharPrefab);
            Object.Destroy(GameObject.Find("AudioManager"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PCorruptionInsight_RevealsCorruptionAtStart()
        {
            // Create Owner
            Character owner = _characterManager.AddNewCharacter(_networkManager.LocalClientId);
            // Create Target
            Character target = _characterManager.AddNewCharacter(12345); // Other client
            yield return NetworkTestHelper.WaitUntilAllSpawnedOrTimeout(owner, target);

            GameObject powerGo = new GameObject("CorruptionInsight");
            var powerNetObj = powerGo.AddComponent<NetworkObject>();
            var power = powerGo.AddComponent<PCorruptionInsight>();
            powerNetObj.Spawn();
            power.ownerClientId.Value = _networkManager.LocalClientId;
            
            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(power);

            // Initial state: not revealed
            var info = _revealer.GetCharacterInfo(target.ownerClientId.Value, owner.ownerClientId.Value);
            Assert.AreEqual(RevealLevel.False, info.isCorruptRevealed);

            // Trigger start
            power.OnGameStartedServer();
            yield return null; 

            // Result: revealed
            info = _revealer.GetCharacterInfo(target.ownerClientId.Value, owner.ownerClientId.Value);
            Assert.AreEqual(RevealLevel.Personal, info.isCorruptRevealed, "CorruptionInsight should reveal corruption level to owner");
        }

        [UnityTest]
        public IEnumerator POmniscience_ChosenTarget_RevealsRoleAndStoresHack()
        {
            // Create Owner
            Character owner = _characterManager.AddNewCharacter(_networkManager.LocalClientId);
            // Create Target — élu (chosen) : la cible peut être piratée.
            Character target = _characterManager.AddNewCharacter(54321);
            target.role = new Role { factionType = FactionType.chosen };
            yield return NetworkTestHelper.WaitUntilAllSpawnedOrTimeout(owner, target);

            GameObject powerGo = new GameObject("Omniscience");
            var powerNetObj = powerGo.AddComponent<NetworkObject>();
            var power = powerGo.AddComponent<POmniscience>();
            powerNetObj.Spawn();
            power.ownerClientId.Value = _networkManager.LocalClientId;

            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(power);

            // Manual trigger of the "OnClick" logic because BoardManager is too complex to mock here
            ReflectionHelper.InvokePrivateMethod(power, "OnCardClickedRpc", target.ownerClientId.Value);
            yield return null;

            var info = _revealer.GetCharacterInfo(target.ownerClientId.Value, owner.ownerClientId.Value);
            Assert.AreEqual(RevealLevel.Personal, info.isRoleRevealed, "Omniscience should reveal role to owner");
            Assert.AreEqual(RevealLevel.Personal, info.isHacked, "Omniscience should mark a chosen target as hacked (owner-only glitch)");
            Assert.AreEqual(target.ownerClientId.Value, power.hackedCharacterClientId, "Omniscience should store a chosen target ID");
        }

        [UnityTest]
        public IEnumerator POmniscience_NonChosenTarget_RevealsRoleOnly_NoHack()
        {
            Character owner = _characterManager.AddNewCharacter(_networkManager.LocalClientId);
            // Create Target — anomaly : révélé mais NON piraté.
            Character target = _characterManager.AddNewCharacter(54321);
            target.role = new Role { factionType = FactionType.anomaly };
            yield return NetworkTestHelper.WaitUntilAllSpawnedOrTimeout(owner, target);

            GameObject powerGo = new GameObject("Omniscience");
            var powerNetObj = powerGo.AddComponent<NetworkObject>();
            var power = powerGo.AddComponent<POmniscience>();
            powerNetObj.Spawn();
            power.ownerClientId.Value = _networkManager.LocalClientId;

            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(power);

            ReflectionHelper.InvokePrivateMethod(power, "OnCardClickedRpc", target.ownerClientId.Value);
            yield return null;

            var info = _revealer.GetCharacterInfo(target.ownerClientId.Value, owner.ownerClientId.Value);
            Assert.AreEqual(RevealLevel.Personal, info.isRoleRevealed, "Omniscience should still reveal the role of a non-chosen target");
            Assert.AreEqual(RevealLevel.False, info.isHacked, "A non-chosen target must NOT be marked hacked");
            Assert.AreEqual(POmniscience.HACKED_CHARACTER_DEFAULT, power.hackedCharacterClientId, "A non-chosen target must NOT be stored as hacked");
        }

        [UnityTest]
        public IEnumerator POmniscience_HackExpires_WhenTargetNotVotedNextTurn()
        {
            Character owner = _characterManager.AddNewCharacter(_networkManager.LocalClientId);
            Character target = _characterManager.AddNewCharacter(54321);
            target.role = new Role { factionType = FactionType.chosen };
            yield return NetworkTestHelper.WaitUntilAllSpawnedOrTimeout(owner, target);

            // Empty chaining manager: the target is NOT voted this turn.
            GameObject cmGo = new GameObject("ChainingManager");
            var cmNet = cmGo.AddComponent<NetworkObject>();
            cmGo.AddComponent<ChainingManager>();
            cmNet.Spawn();
            yield return null;

            GameObject powerGo = new GameObject("Omniscience");
            var powerNetObj = powerGo.AddComponent<NetworkObject>();
            var power = powerGo.AddComponent<POmniscience>();
            powerNetObj.Spawn();
            power.ownerClientId.Value = _networkManager.LocalClientId;
            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(power);

            ReflectionHelper.InvokePrivateMethod(power, "OnCardClickedRpc", target.ownerClientId.Value);
            yield return null;
            Assert.AreEqual(target.ownerClientId.Value, power.hackedCharacterClientId, "precondition: chosen target is hacked");

            // Next-day boundary: target was never chained → the hack expires.
            ReflectionHelper.InvokePrivateMethod(power, "ExpireHackIfTargetNotVotedServer");
            yield return null;

            Assert.AreEqual(POmniscience.HACKED_CHARACTER_DEFAULT, power.hackedCharacterClientId, "Hack should expire when the target was not voted");
            var info = _revealer.GetCharacterInfo(target.ownerClientId.Value, owner.ownerClientId.Value);
            Assert.AreEqual(RevealLevel.False, info.isHacked, "Expiring the hack must clear the owner-only glitch flag");
        }

        [UnityTest]
        public IEnumerator POmniscience_HackKept_WhenTargetVotedNextTurn()
        {
            Character owner = _characterManager.AddNewCharacter(_networkManager.LocalClientId);
            Character target = _characterManager.AddNewCharacter(54321);
            target.role = new Role { factionType = FactionType.chosen };
            yield return NetworkTestHelper.WaitUntilAllSpawnedOrTimeout(owner, target);

            GameObject cmGo = new GameObject("ChainingManager");
            var cmNet = cmGo.AddComponent<NetworkObject>();
            var cm = cmGo.AddComponent<ChainingManager>();
            cmNet.Spawn();
            yield return null;

            GameObject powerGo = new GameObject("Omniscience");
            var powerNetObj = powerGo.AddComponent<NetworkObject>();
            var power = powerGo.AddComponent<POmniscience>();
            powerNetObj.Spawn();
            power.ownerClientId.Value = _networkManager.LocalClientId;
            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(power);

            ReflectionHelper.InvokePrivateMethod(power, "OnCardClickedRpc", target.ownerClientId.Value);
            yield return null;

            // Target was voted out this turn (added to the chain) → the hack must be kept.
            cm.AddCharacterToChainingList(target.ownerClientId.Value);
            yield return null;

            ReflectionHelper.InvokePrivateMethod(power, "ExpireHackIfTargetNotVotedServer");
            yield return null;

            Assert.AreEqual(target.ownerClientId.Value, power.hackedCharacterClientId, "Hack should be kept when the target was voted/chained");
        }

        // Powers-POCO v2 wiring golden: PCorruptionKnowledge delegates OnGameStartedServer to
        // CorruptionKnowledgeDecision → RevealInfo(ForceCorruptOnRoleRevealed) per roster slot.
        [UnityTest]
        public IEnumerator PCorruptionKnowledge_RevealsForceCorruptFlagAtStart()
        {
            Character owner = _characterManager.AddNewCharacter(_networkManager.LocalClientId);
            Character target = _characterManager.AddNewCharacter(23456);
            yield return NetworkTestHelper.WaitUntilAllSpawnedOrTimeout(owner, target);
            // The healers know the Innocents only (Wouh's definition, D1).
            target.role = new Role { factionType = FactionType.chosen, roleName = "Chosen-Test" };

            GameObject powerGo = new GameObject("CorruptionKnowledge");
            var powerNetObj = powerGo.AddComponent<NetworkObject>();
            var power = powerGo.AddComponent<PCorruptionKnowledge>();
            powerNetObj.Spawn();
            power.ownerClientId.Value = _networkManager.LocalClientId;

            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(power);

            Assert.AreEqual(RevealLevel.False,
                _revealer.GetCharacterInfo(target.ownerClientId.Value, owner.ownerClientId.Value).forceCorruptOnRoleRevealed);

            power.OnGameStartedServer();
            yield return null;

            Assert.AreEqual(RevealLevel.Personal,
                _revealer.GetCharacterInfo(target.ownerClientId.Value, owner.ownerClientId.Value).forceCorruptOnRoleRevealed,
                "CorruptionKnowledge should reveal every Innocent's forceCorruptOnRoleRevealed flag to the owner.");
        }

        // Powers-POCO v2 wiring golden: PInfiniteMessage delegates OnPowerReparented to
        // InfiniteMessageDecision → SetMessageLeft(owner, int.MaxValue).
        [UnityTest]
        public IEnumerator PInfiniteMessage_SetsOwnerMessageLeftToMaxOnReparent()
        {
            Character owner = _characterManager.AddNewCharacter(_networkManager.LocalClientId);
            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(owner);

            GameObject powerGo = new GameObject("InfiniteMessage");
            var powerNetObj = powerGo.AddComponent<NetworkObject>();
            var power = powerGo.AddComponent<PInfiniteMessage>();
            powerNetObj.Spawn();
            power.ownerClientId.Value = _networkManager.LocalClientId;

            yield return NetworkTestHelper.WaitUntilSpawnedOrTimeout(power);

            Assert.AreNotEqual(int.MaxValue, owner.messageLeft.Value);

            ReflectionHelper.InvokePrivateMethod(power, "OnPowerReparented");
            yield return null;

            Assert.AreEqual(int.MaxValue, owner.messageLeft.Value,
                "InfiniteMessage should set the owner's messageLeft to int.MaxValue on reparent.");
        }
    }
}
