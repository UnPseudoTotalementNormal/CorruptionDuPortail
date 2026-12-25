using System.Collections.Generic;
using Characters;
using ChatSystem;
using CorruptionDuPortail.Domain;
using Network.Liveness;
using RoleTarget;
using UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;

namespace GameLogic
{
    /// <summary>
    /// Story 6.3 / Epic 6 (D0) — THE ONE surviving project static of the
    /// despaghettification track (refactor-architecture-despaghetti.md §4). Scene-placed in
    /// GameScene; its manager references are lane A <c>[SerializeField]</c> fields covered by
    /// SceneWiringGuard. It is the resolution point for lane C (NGO-spawned) consumers, which
    /// call <see cref="For"/> ONCE in <c>OnNetworkSpawn</c> — the guard-whitelisted exception
    /// to the no-locator rule (§3 lane C).
    ///
    /// RESOLUTION DESIGN (recorded per Task 1 / the staleness check): <see cref="For"/> returns a
    /// lightweight value resolver (<see cref="Services"/>) that DELEGATES to the per-NetworkManager
    /// registries already built in 5.0c/5.0d (<see cref="CharacterManager.For"/> /
    /// <see cref="GameManager.For"/>). A root *instance* is NOT required for resolution: the static
    /// can answer for any NM the manager registries know — which is exactly what lets the
    /// MultiClientGameFixture's second in-process NM (no scene-placed root of its own) resolve its
    /// own graph with zero fixture changes. The scene-placed root instance is the production lane-A
    /// wiring carrier (the SceneWiringGuard target) and is Awake-registered per NM so a future
    /// consumer can also reach the concrete root by NM; production has exactly one NM, so
    /// <c>For(Singleton)</c> resolves to the same managers the scene root holds — behaviour-identical
    /// to the historical locator.
    /// </summary>
    public class CompositionRoot : MonoBehaviour
    {
        // Lane A wiring carrier: SceneWiringGuard asserts these are non-null in GameScene. The
        // accessors below resolve through the per-NM registries (not these fields directly), so
        // production (one NM) and the fixture (two NMs) share one code path; in production
        // For(Singleton) returns exactly these wired managers.
        [SerializeField] private GameManager gameManager;
        [SerializeField] private CharacterManager characterManager;
        // Story 7.3: GameInfoRevealer is NOT de-singletonised (no GameInfoRevealer.For(nm)), so the
        // root carries it as a lane-A scene ref and resolves it from the registered scene root.
        [SerializeField] private GameInfoRevealer gameInfoRevealer;
        // Quick-dev gamesettings-refonte (2026-06-20): the lobby role-attribution settings backbone — a
        // scene-placed spawned NetworkBehaviour, NOT de-singletonised (no static), so the root carries it as
        // a lane-A scene ref and resolves it from the registered scene root (mirrors gameInfoRevealer).
        [SerializeField] private GameSettings.GameSettingsManager gameSettings;
        // The Messager's call: the old phone of the small table, scene-placed, read by PBoundByInk (lane C) on each client.
        [SerializeField] private Presentation.InkCallPhone inkCallPhone;

        private NetworkManager _networkManager;

        // [LIVENESS B2] The liveness layer for the current session (arch-liveness-heartbeat §8.3). The
        // CompositionRoot is the sanctioned lifecycle owner: it launches the UniTask pump when the session
        // starts and Stops it on session teardown / its own destruction, so the pump never outlives a
        // return-to-menu (the LobbyState-sub-leak family). Null while no session is running.
        private LivenessService _liveness;

        // Per-NetworkManager registry of scene-placed roots, mirroring the proven GameManager.For
        // pattern. Registered at Awake (NEVER OnNetworkSpawn — cross-object spawn order is not
        // guaranteed, and this is deliberately not a NetworkBehaviour). Used as the production
        // fast-path / future direct-root lookup; resolution itself does not require it.
        private static readonly Dictionary<NetworkManager, CompositionRoot> s_byNetworkManager = new();

        /// <summary>
        /// Resolves the service graph for the given NetworkManager. Returns a lightweight value
        /// resolver delegating to the per-NM manager registries (5.0c/5.0d), so it answers for ANY
        /// nm those registries know — with or without a scene-placed root instance for that nm.
        /// </summary>
        public static Services For(NetworkManager _networkManager) => new Services(_networkManager);

        // Typed accessors over the scene-placed root (AC1). Delegate to the registries so the root
        // and For(nm) share one resolution path.
        public CharacterManager CharacterManager => Characters.CharacterManager.For(_networkManager);
        // Story 9.1 (Epic 9 / D3): the narrow read slice of the resolved CharacterManager.
        public ICharacterQuery CharacterQuery => Characters.CharacterManager.For(_networkManager);
        // Story 9.2 (Epic 9 / D3): the narrow command (spawn/mutation) slice of the resolved CharacterManager.
        public ICharacterCommand CharacterCommand => Characters.CharacterManager.For(_networkManager);
        public GameManager GameManager => GameLogic.GameManager.For(_networkManager);
        public GameInfoRevealer GameInfoRevealer => gameInfoRevealer;
        // Quick-dev gamesettings-refonte: the role-settings backbone, resolved from the registered scene
        // root (mirror gameInfoRevealer). NOT de-singletonised — no GameSettingsManager.For(nm).
        public GameSettings.GameSettingsManager GameSettingsManager => gameSettings;
        // Story 10.1 (Epic 10 / D4): ChatManager is NOT de-singletonised (no ChatManager.For(nm)) — it
        // stays a replicated singleton. The root is the ONE sanctioned locator, so it answers the chat
        // surface from the singleton, collapsing the global read out of every chatting power into here.
        public ChatManager ChatManager => ChatSystem.ChatManager.instance;
        // Story 10.2 (Epic 10 / D4): RoleTargetSystem is NOT de-singletonised (no RoleTargetSystem.For(nm)) —
        // it stays a replicated singleton. Same as ChatManager: the root serves the targeting surface from the
        // singleton, collapsing the global read out of every targeting power into here.
        public RoleTargetSystem RoleTargetSystem => RoleTarget.RoleTargetSystem.instance;
        // Story 10.3 (Epic 10 / D4): BoardManager is NOT de-singletonised (no BoardManager.For(nm)) — it
        // stays a replicated singleton. Same as Chat/RoleTarget: the root serves the board surface from
        // the singleton, so lane-B GameStates (pushed by SetupGameStates) and the GameManager hub stop
        // reading the global. (BoardManager lives in the global namespace.)
        public BoardManager BoardManager => global::BoardManager.instance;
        // Story 10.4 (Epic 10 / D4): ChainingManager + StatesCanvas — non-de-singletonised replicated
        // singletons, served from the singleton (same as Chat/RoleTarget/Board). ChainingManager feeds
        // the powers' chaining surface (Power base field) + VoteState; StatesCanvas feeds the lane-B
        // GameState UI host.
        public ChainingManager ChainingManager => GameLogic.ChainingManager.instance;
        public StatesCanvas StatesCanvas => UI.StatesCanvas.Instance;
        // Story 10.4 (Epic 10 / D4): MessageManager — non-de-singletonised replicated singleton, served
        // from the singleton (same as Chat/RoleTarget/Board/Chaining). Feeds SendMessagePanel's send flow
        // (lane C). The two AwakeningRecap/AnonymousRevealed UI leaves keep the global (recorded §4e → 12.2).
        public MessageSystem.MessageManager MessageManager => MessageSystem.MessageManager.instance;
        // Story 10.4 (Epic 10 / D4): LobbyPlayerInfoHolder — NGO-spawned, non-de-singletonised replicated
        // singleton, served from the singleton. Feeds the 4 player-name powers (Power base field, lane C)
        // and Character (lane C). UI leaves + UlongExtensions (static) + AddDebugPlayer (debug) keep the
        // global (recorded §4e → Epic 12.2 / 10.5).
        public Network.LobbyPlayerInfoHolder LobbyPlayerInfoHolder => Network.LobbyPlayerInfoHolder.instance;
        // Story 10.5 (Epic 10 / D4): SelectionFlowService (a plain POCO singleton, eager `new()`, fan-in 16)
        // + FocusManager (scene singleton). Both NOT de-singletonised — the root serves their singleton, so
        // the powers (Power base fields) and TakeDownThePortalState (GameState lane-B) stop reading the
        // SelectionFlowService.instance / FocusManager.instance globals. Concrete (Epic 11 may narrow
        // SelectionFlowService to its existing ISelectionFlowService for POCO unit tests).
        public UI.BoardUI.Selection.SelectionFlowService SelectionFlowService => UI.BoardUI.Selection.SelectionFlowService.instance;
        public FocusSystem.FocusManager FocusManager => FocusSystem.FocusManager.instance;
        // Story 8.1 (Epic 8 / D2): the narrow game-loop / state-query slices of the resolved GameManager,
        // so consumers can depend on the intent (IGameLoop / IGameStateQuery) instead of the whole hub.
        public IGameLoop GameLoop => GameLogic.GameManager.For(_networkManager);
        public IGameStateQuery GameStateQuery => GameLogic.GameManager.For(_networkManager);

        // GameInfoRevealer has no per-NM registry of its own, so it is resolved from the scene root
        // registered for the NM (production: the single Singleton-bound root). Returns null for NMs
        // with no scene root (e.g. the fixture's second NM, which spawns no revealer-using consumer).
        private static GameInfoRevealer ResolveGameInfoRevealer(NetworkManager _networkManager)
        {
            if (_networkManager != null && s_byNetworkManager.TryGetValue(_networkManager, out var _root) && _root != null && _root.gameInfoRevealer != null)
            {
                return _root.gameInfoRevealer;
            }
            // Story 7.5: the GameManager.gameInfoRevealer pass-through fallback was removed together
            // with the rest of the GameManager hub (D-NFR4). Production always has a scene-placed
            // CompositionRoot registered above, so the scene root answers. An NM with no registered
            // root (a PlayMode harness) must register a CompositionRoot of its own to resolve the
            // revealer — see the power test harnesses. (A diagnostic warning here was considered in
            // code review but rejected: Power.gameInfoRevealer is null-tolerant by design, so a null
            // is legitimate for many consumers and the warning would cry wolf — see deferred-work.md.)
            return null;
        }

        // The Messager's phone: same scene-root resolution. Null for an NM with no registered root (the network tests).
        private static Presentation.InkCallPhone ResolveInkCallPhone(NetworkManager _networkManager) =>
            _networkManager != null && s_byNetworkManager.TryGetValue(_networkManager, out var _root) && _root != null ? _root.inkCallPhone : null;

        // Quick-dev gamesettings-refonte: same scene-root resolution as GameInfoRevealer (the settings
        // backbone has no per-NM registry of its own). Returns null for an NM with no registered root
        // (e.g. a PlayMode harness that spawns no settings consumer).
        private static GameSettings.GameSettingsManager ResolveGameSettings(NetworkManager _networkManager)
        {
            if (_networkManager != null && s_byNetworkManager.TryGetValue(_networkManager, out var _root) && _root != null && _root.gameSettings != null)
            {
                return _root.gameSettings;
            }
            return null;
        }

        private void Awake()
        {
            // Non-networked init: bind to the production NM (Singleton) and register the scene root.
            // The escape hatch in project-context.md:157 — a plain MonoBehaviour may init at Awake;
            // the lane C CONSUMERS resolve in OnNetworkSpawn, the root does not.
            _networkManager = NetworkManager.Singleton;

            Assert.IsNotNull(gameManager,
                "CompositionRoot.gameManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(characterManager,
                "CompositionRoot.characterManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(gameInfoRevealer,
                "CompositionRoot.gameInfoRevealer is not wired — wire it in GameScene (the composition root).");
            // Quick-dev gamesettings-refonte (2026-06-20): gameSettings is intentionally NOT Awake-asserted
            // (unlike the three above). Its consumers are null-tolerant by design — the GameState distribution
            // path falls back to the authored RoleAttributionState counts, and the UI views guard `!= null` —
            // so the PlayMode power/corruption harnesses register a CompositionRoot through
            // NetworkTestHelper.RegisterCompositionRoot WITHOUT a settings manager and must not fail. Production
            // wiring is still enforced: SceneWiringGuard verifies every CompositionRoot [SerializeField] ref
            // (incl. gameSettings) is non-null in GameScene.

            if (_networkManager != null)
            {
                s_byNetworkManager[_networkManager] = this;

                // [LIVENESS B2] Bind the liveness pump to the session lifecycle. In production the GameScene
                // loads with the NGO session already up (the lobby is a state, not a scene), so the started
                // events have already fired — start immediately for the current role. The subscriptions cover
                // the (rare) case where the manager is bound before the session starts, and always drive teardown.
                _networkManager.OnServerStarted += HandleServerStarted;
                _networkManager.OnClientStarted += HandleClientStarted;
                _networkManager.OnServerStopped += HandleSessionStopped;
                _networkManager.OnClientStopped += HandleSessionStopped;
                if (_networkManager.IsListening)
                {
                    StartLivenessForCurrentRole();
                }
            }
        }

        // [LIVENESS B2] --- session lifecycle -> liveness pump ----------------------------------------
        private void HandleServerStarted() => StartLivenessForCurrentRole();
        private void HandleClientStarted() => StartLivenessForCurrentRole();
        private void HandleSessionStopped(bool _wasHost) => StopLiveness();

        // Launch the liveness layer for whichever role this NetworkManager is (host => server only, so the
        // host never heartbeat-declares itself). Idempotent per session (no-op if already started). The
        // PeerLost callbacks resolve their targets lazily so they are safe even if GameManager / the
        // ClientDisconnectHandler are not yet up at launch.
        private void StartLivenessForCurrentRole()
        {
            if (_liveness != null || _networkManager == null)
            {
                return;
            }

            LivenessConfig _config = LivenessConfig.Default;
            ILivenessClock _clock = new StopwatchLivenessClock();

            if (_networkManager.IsServer)
            {
                _liveness = LivenessService.StartServer(
                    _networkManager, _config, _clock,
                    onServerPeerLost: _clientId =>
                    {
                        GameManager _gm = GameManager;
                        if (_gm != null)
                        {
                            _gm.HandlePlayerLeft(_clientId);
                        }
                    });
            }
            else if (_networkManager.IsClient)
            {
                _liveness = LivenessService.StartClient(
                    _networkManager, _config, _clock,
                    onClientHostLost: Network.ClientDisconnectHandler.NotifyLivenessHostLost);
            }
        }

        private void StopLiveness()
        {
            if (_liveness != null)
            {
                _liveness.Stop();
                _liveness = null;
            }
        }

        private void OnDestroy()
        {
            // [LIVENESS B2] Drop the session subscriptions and stop the pump so nothing outlives this root.
            if (_networkManager != null)
            {
                _networkManager.OnServerStarted -= HandleServerStarted;
                _networkManager.OnClientStarted -= HandleClientStarted;
                _networkManager.OnServerStopped -= HandleSessionStopped;
                _networkManager.OnClientStopped -= HandleSessionStopped;
            }
            StopLiveness();

            // Value-scan unregister: NetworkManager.Singleton may already be null during shutdown
            // teardown, so never key off it (mirrors GameManager.UnregisterFromRegistry).
            NetworkManager _key = null;
            foreach (var _pair in s_byNetworkManager)
            {
                if (_pair.Value == this)
                {
                    _key = _pair.Key;
                    break;
                }
            }
            if (_key != null)
            {
                s_byNetworkManager.Remove(_key);
            }
        }

        // [LEAVE][PHASE 4] Explicit per-session static reset (mirrors GameManager.ResetSessionStatics),
        // invoked from the return-to-menu paths (GameManager.ShutOffGame + Network.ClientDisconnectHandler
        // leave / host-loss). Domain reload is disabled, so an abrupt teardown that skips OnDestroy could
        // otherwise strand a stale scene-root registry entry into the next session. Idempotent + null-safe.
        public static void ResetSessionStatics()
        {
            s_byNetworkManager.Clear();
            // [LIVENESS B2] Clear the beat carrier's static registries too, so an abrupt teardown cannot strand
            // a stale bridge/sink entry into the next session (domain reload is disabled). Idempotent + null-safe.
            LivenessNetworkBridge.ResetSessionStatics();
            // NET-02: profiles received with connection requests must not leak into the next session.
            Network.ConnectionApprovalGate.ResetSessionStatics();
            // NET-08: the per-NM power registry behind every character's power list.
            Characters.Powers.Runtime.PowerRegistry.ResetSessionStatics();
        }

#if UNITY_EDITOR
        // Domain reload is disabled in this project — statics survive Play sessions. Drop any
        // registry entry left from a prior session at Play entry (model: GameManager.cs SubsystemRegistration reset).
        // Reuses the same explicit reset the leave paths call ([LEAVE][PHASE 4]).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsForDomainReloadDisabled()
        {
            ResetSessionStatics();
        }
#endif

        /// <summary>
        /// Lightweight per-NetworkManager resolver returned by <see cref="For"/>. Holds nothing but
        /// the NM and delegates every accessor to the per-NM manager registries, so it allocates
        /// nothing on the heap and needs no root instance to answer.
        /// </summary>
        public readonly struct Services
        {
            private readonly NetworkManager _networkManager;

            public Services(NetworkManager networkManager)
            {
                _networkManager = networkManager;
            }

            public CharacterManager CharacterManager => Characters.CharacterManager.For(_networkManager);
            // Story 9.1 (Epic 9 / D3): narrow read slice of the resolved CharacterManager.
            public ICharacterQuery CharacterQuery => Characters.CharacterManager.For(_networkManager);
            // Story 9.2 (Epic 9 / D3): narrow command (spawn/mutation) slice of the resolved CharacterManager.
            public ICharacterCommand CharacterCommand => Characters.CharacterManager.For(_networkManager);
            public GameManager GameManager => GameLogic.GameManager.For(_networkManager);
            public GameInfoRevealer GameInfoRevealer => ResolveGameInfoRevealer(_networkManager);
            // Quick-dev gamesettings-refonte: the role-settings backbone, served from the registered scene root.
            public GameSettings.GameSettingsManager GameSettingsManager => ResolveGameSettings(_networkManager);
            public Presentation.InkCallPhone InkCallPhone => ResolveInkCallPhone(_networkManager);
            // Story 10.1 (Epic 10 / D4): the chat surface, served from the still-singleton ChatManager
            // (not de-singletonised; no per-NM registry), same as the instance accessor above.
            public ChatManager ChatManager => ChatSystem.ChatManager.instance;
            // Story 10.2 (Epic 10 / D4): the targeting surface, served from the still-singleton RoleTargetSystem
            // (not de-singletonised; no per-NM registry), same as the instance accessor above.
            public RoleTargetSystem RoleTargetSystem => RoleTarget.RoleTargetSystem.instance;
            // Story 10.3 (Epic 10 / D4): the board surface, served from the still-singleton BoardManager
            // (not de-singletonised; no per-NM registry), same as the instance accessor above.
            public BoardManager BoardManager => global::BoardManager.instance;
            // Story 10.4 (Epic 10 / D4): ChainingManager + StatesCanvas, served from the still-singleton.
            public ChainingManager ChainingManager => GameLogic.ChainingManager.instance;
            public StatesCanvas StatesCanvas => UI.StatesCanvas.Instance;
            // Story 10.4 (Epic 10 / D4): the message surface, served from the still-singleton MessageManager.
            public MessageSystem.MessageManager MessageManager => MessageSystem.MessageManager.instance;
            // Story 10.4 (Epic 10 / D4): the player-info surface, served from the still-singleton LobbyPlayerInfoHolder.
            public Network.LobbyPlayerInfoHolder LobbyPlayerInfoHolder => Network.LobbyPlayerInfoHolder.instance;
            // Story 10.5 (Epic 10 / D4): the selection-flow + focus surfaces, served from their still-singletons.
            public UI.BoardUI.Selection.SelectionFlowService SelectionFlowService => UI.BoardUI.Selection.SelectionFlowService.instance;
            public FocusSystem.FocusManager FocusManager => FocusSystem.FocusManager.instance;
            // Story 8.1 (Epic 8 / D2): narrow game-loop / state-query slices of the resolved GameManager.
            public IGameLoop GameLoop => GameLogic.GameManager.For(_networkManager);
            public IGameStateQuery GameStateQuery => GameLogic.GameManager.For(_networkManager);
        }
    }
}
