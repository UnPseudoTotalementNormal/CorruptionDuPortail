using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Characters;
using CorruptionDuPortail.Domain;
using GameLogic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;

namespace Avatars
{
    /// <summary>
    /// Story 13.1 (Epic 13 — Player Embodiment &amp; Physical Presence). Scene-placed, server-authoritative
    /// avatar spawner + per-NetworkManager registry + seat/spawn registry. Mirrors the proven
    /// CharacterManager lifecycle (CharacterManager.cs:38–287, 400–462) and the LobbyState
    /// connect/disconnect driver (LobbyState.cs:26–75).
    ///
    /// BORN CLEAN (the refactor's end-state goal): NO <c>static instance</c> façade — resolution is
    /// <see cref="For"/>(nm)-only (mirrors CompositionRoot's For-based design), so the endgame
    /// StaticSingletonCensusGuard needs no new whitelist entry. The per-NetworkManager registry is what
    /// lets the MultiClientGameFixture's second in-process NM resolve its own avatar manager.
    ///
    /// SCOPE: spawn + persist + despawn + seat registry + appearance hook ONLY. No movement (13.2),
    /// camera (13.3), embodied vote (13.4), or voice (13.5/13.6). Simulated bots (clientId &gt;= 100)
    /// get NO avatar (DO2 / AC #6); GetSafeRpcTarget / IsLocalOrSimulated / the bot-debug flow are
    /// untouched (NFR4). Avatars persist for the whole match (AC #2): spawned once on connect, never
    /// re-spawned per phase; destroyWithScene:true cleans them up at match-end scene unload.
    /// </summary>
    public class AvatarManager : NetworkBehaviour
    {
        // Per-NetworkManager registry (mirror CharacterManager.s_byNetworkManager). No `instance` façade:
        // a fresh manager with no legacy callers is born without one — the census-guard end-state.
        private static readonly Dictionary<NetworkManager, AvatarManager> s_byNetworkManager = new();

        /// <summary>
        /// Resolves the AvatarManager owned by the given NetworkManager. For(nm)-only backbone (mirror
        /// CharacterManager.For) — this is what lets a second in-process NM resolve its own manager. It is
        /// NOT a forbidden locator: guard #1 forbids GameManager.For/CharacterManager.For, not AvatarManager.For.
        /// </summary>
        public static AvatarManager For(NetworkManager _networkManager)
        {
            if (_networkManager != null && s_byNetworkManager.TryGetValue(_networkManager, out var _manager) && _manager != null)
            {
                return _manager;
            }
            return null;
        }

#if UNITY_EDITOR
        // Domain reload is disabled — statics survive Play sessions (project-context.md §Domain reload).
        // Drop any registry entry left from a prior session at Play entry (mirror CharacterManager.cs:75).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsForDomainReloadDisabled()
        {
            s_byNetworkManager.Clear();
        }
#endif

        [SerializeField] private NetworkObject _avatarPrefab;
        [SerializeField] private Transform _avatarsParent;

        [Header("Seat ring (procedural — replaces the fixed seat list)")]
        [Tooltip("The single table-ring CENTER. Seats are computed as an evenly-spaced circle around it; " +
                 "its forward (+Z) is the FRONT direction the local player is rotated onto. Wire in GameScene.")]
        [SerializeField] private Transform _ringCenter;
        [Tooltip("Ring radius (metres) from the center to each seat. Used for the LOCAL player (the POV) so " +
                 "the camera stays close for vision.")]
        [SerializeField] private float _ringRadius = 3f;
        [Tooltip("Ring radius (metres) for the OTHER players' avatars only — lets remote bodies sit further " +
                 "out so they don't clip through the table while the local POV stays at _ringRadius. The head " +
                 "look stays relative to seat facing, so 'who looks at whom' is preserved in direction (the " +
                 "remote head origin just shifts outward — a small parallax on close neighbours). <= 0 means " +
                 "'same as _ringRadius' (uniform ring — original behaviour, the safe default).")]
        [SerializeField] private float _remoteRingRadius = 0f;
        [Tooltip("Angle (deg) of the FRONT spot from the center forward — where the LOCAL player always sits.")]
        [SerializeField] private float _frontAngleDeg = 0f;
        [Tooltip("Lobby spawn points where avatars appear, in a STABLE order.")]
        [SerializeField] private List<Transform> _spawnPoints = new();
        [Tooltip("Scale applied to the OTHER players' seated avatars (on top of their prefab scale) by the seating " +
                 "presenter; restored when the players stand up (T16: the cats looked too big around the table). The " +
                 "local avatar keeps its size (its eye anchors the first-person camera). 1 = the prefab's size.")]
        [SerializeField] private float _seatedAvatarScale = 1f;
        [Tooltip("The same, by day on the one circle (maquettes cercle-jour v2, T1: at the player's size, the far faces " +
                 "above the skip table and the cards).")]
        [SerializeField] private float _daySeatedAvatarScale = 1f;

        [Header("Day ring (T19 + T23: once the table is gone)")]
        [Tooltip("Share of the screen's height the chained cat takes (Poyo 2026-10-21: 60 %) when Day Chain Shrinks is on.")]
        [SerializeField] private float _dayScreenShare = 0.6f;
        [Tooltip("The chained cat's height on screen while it floats (metres: its pose, legs hanging, ears up; measured).")]
        [SerializeField] private float _dayCatHeight = 16.2f;
        [Tooltip("Up to this many players, the circle keeps Day Ring Radius; it grows by Day Ring Per Seat above.")]
        [SerializeField] private int _dayFewPlayers = 4;
        [Tooltip("A seated cat's click shape (its PointerTarget capsule, seated scale): radius and height in metres.")]
        [SerializeField] private float _dayCatRadius = 4.4f;
        [SerializeField] private float _dayClickHeight = 17.6f;
        [Tooltip("Room left between two neighbours (metres).")]
        [SerializeField] private float _dayGap = 2f;
        [Tooltip("Share of every cat's click shape that stays in sight from the player's eye: the circle grows with the " +
                 "number of players until it does. On one circle the nearest neighbours hide the next ones (maquettes " +
                 "cercle-jour v3, C2: a quarter, 24 m up to 10 players, 32 m at 12).")]
        [SerializeField] private float _dayMinVisibleShare = 0.5f;
        [Tooltip("Wouh 2026-11-15 + Poyo 2026-11-26 (piste B, maquettes cercle-jour v2: R3): the player sits ON the others' " +
                 "circle, not behind it (sitting back, a cat looking at him seemed to look beside him). The circle's radius " +
                 "up to Day Few Players (metres).")]
        [SerializeField] private float _dayRingRadius = 24f;
        [Tooltip("Metres the circle's radius grows by per player above Day Few Players (0 = the same circle, grown only " +
                 "when the cats would touch or hide each other).")]
        [SerializeField] private float _dayRingPerSeat = 0f;
        [Tooltip("On the single circle the chained cat floats at the middle. On: shrunk there to keep Day Screen Share of " +
                 "the screen. Off: its own size (bigger on screen).")]
        [SerializeField] private bool _dayChainShrinks = false;
        [Tooltip("The view's rest pitch by day puts the far cat's face this far above the screen's centre (share of the " +
                 "half screen): clear of the rows of cards and the skip table.")]
        [SerializeField] private float _dayFaceAboveCentre = 0.25f;
        [Tooltip("The seated scale the click shape (Day Cat Radius, Day Click Height) was measured at.")]
        [SerializeField] private float _dayMeasuredScale = 0.75f;

        [Tooltip("The local player's tablet: while it is open, their cat takes it out and looks at it (every peer " +
                 "sees it). Wire the GameScene SmartphoneController. Null = no tablet animation.")]
        [SerializeField] private Smartphone.SmartphoneController _smartphone;

        /// <summary>Remote seat ring radius (see the field's tooltip). Settable for autoplay view comparisons.</summary>
        public float RemoteRingRadius
        {
            get => _remoteRingRadius;
            set => _remoteRingRadius = value;
        }

        /// <summary>Seated avatar scale factor (see the field's tooltip). Settable for autoplay view comparisons.</summary>
        public float SeatedAvatarScale
        {
            get => _dayRing ? _daySeatedAvatarScale : _seatedAvatarScale;
            set => _seatedAvatarScale = value;
        }

        /// <summary>The others' seated scale by day (see the field's tooltip). Settable for autoplay.</summary>
        public float DaySeatedAvatarScale
        {
            get => _daySeatedAvatarScale;
            set { _daySeatedAvatarScale = value; _dayRingCount = -1; }
        }

        /// <summary>Share of the screen's height the chained cat takes.</summary>
        public float DayScreenShare => _dayScreenShare;

        /// <summary>How far ahead of the eye a cat of its own size takes <see cref="DayScreenShare"/> of the screen (metres).</summary>
        public float DayChainDistance { get; private set; }

        /// <summary>Day circle radius up to Day Few Players (metres). Settable for autoplay view comparisons.</summary>
        public float DayRingRadius
        {
            get => _dayRingRadius;
            set { _dayRingRadius = value; _dayRingCount = -1; }
        }

        /// <summary>
        /// Autoplay view comparisons only (lever seated-view botseats=1): the simulated players (id &gt;= 100, no body)
        /// take a seat too, so a big table's layout can be seen with stand-in cats. Off in a real game.
        /// </summary>
        public bool SeatSimulatedPlayers { get; set; }

        /// <summary>Share of every cat kept in sight from the eye by day (see the field's tooltip). Settable for autoplay.</summary>
        public float DayMinVisibleShare
        {
            get => _dayMinVisibleShare;
            set { _dayMinVisibleShare = value; _dayRingCount = -1; }
        }

        /// <summary>Metres the day circle grows by per player above Day Few Players. Settable for autoplay.</summary>
        public float DayRingPerSeat
        {
            get => _dayRingPerSeat;
            set { _dayRingPerSeat = value; _dayRingCount = -1; }
        }

        /// <summary>Whether the chained cat shrinks at the middle (see the field's tooltip). Settable for autoplay.</summary>
        public bool DayChainShrinks
        {
            get => _dayChainShrinks;
            set { _dayChainShrinks = value; _dayRingCount = -1; }
        }

        /// <summary>By day, how far ahead of the eye the chained cat floats (metres): the middle of the circle.</summary>
        public float DayChainHoverDistance
        {
            get
            {
                RefreshDayRing(SeatOrder().Count);
                return _dayPlayerDistance;
            }
        }

        /// <summary>By day, the chained cat's size while it floats (1 = its own).</summary>
        public float DayChainScale
        {
            get
            {
                RefreshDayRing(SeatOrder().Count);
                return _dayChainShrinks && DayChainDistance > 1e-3f ? Mathf.Min(1f, _dayPlayerDistance / DayChainDistance) : 1f;
            }
        }

        /// <summary>Whether the players sit in the day's circle (the table gone), see <see cref="SetDayRing"/>.</summary>
        public bool DayRingActive => _dayRing;

        /// <summary>How many seats the day's circle was last laid out for (every seat pose asked by day keeps it up to date).</summary>
        public int DayRingSeats => _dayRingCount;

        /// <summary>The view's rest pitch by day (degrees, + = down): toward where the chained cat floats.</summary>
        public float DayRestPitch { get; private set; } = 20f;

        private bool _dayRing;
        private float _dayPlayerDistance;
        private float _dayEyeHeight;
        private float _dayFov = 40f;
        private int _dayRingCount = -1;
        private float _dayOthersRadius;

        // One-shot warn guard so a missing ring center logs once, not every frame the presenter polls.
        private bool _warnedNoRingCenter;

        // Authoritative, replicated set of spawned avatars (mirror CharacterManager.networkedCharacters):
        // late joiners receive it pre-populated WITHOUT OnListChanged, so OnNetworkSpawn force-rebuilds.
        // Field initializer (NOT Awake): NGO collects NetworkList fields via reflection at init time.
        // NET-04 (epic-network-sync-hardening): full-value snapshot of avatar NetworkObject ids (never a NetworkList:
        // index RemoveAt on a #3280-diverged replica removed the wrong avatar, and list order is the seat index).
        private readonly NetworkVariable<Network.NetworkObjectIdList> _avatars = new(new Network.NetworkObjectIdList());

        // Backing cache rebuilt only when _avatars changes (OnValueChanged) or on spawn, so reads
        // allocate nothing in steady state (mirror CharacterManager._charactersCache).
        private readonly List<PlayerAvatar> _avatarsCache = new();
        private bool _cacheDirty = true;

        // Lane C: the read slice, resolved ONCE in OnNetworkSpawn (Character.cs:49 precedent). Completes
        // the clientId <-> Character <-> seat mapping (AC #3). Null-tolerant — degrades gracefully if no
        // CharacterManager is registered for this NM (e.g. an avatar-only test harness).
        private ICharacterQuery _characterQuery;
        private CharacterManager _characterManager;
        private GameManager _rejoinSource;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            var _networkManager = NetworkManager;

            // Same-NM duplicate guard (mirror CharacterManager.cs:203): exactly one manager per NM.
            // Production has one scene-placed AvatarManager, so this never triggers there.
            if (s_byNetworkManager.TryGetValue(_networkManager, out var _existing) && _existing != null && _existing != this)
            {
                Destroy(gameObject);
                return;
            }
            s_byNetworkManager[_networkManager] = this;

            // Lane C resolution (sanctioned ONLY inside OnNetworkSpawn). CompositionRoot.For(nm) returns a
            // lightweight value resolver and needs no scene root — CharacterQuery is null when no
            // CharacterManager is registered for this NM, which the seat mapping tolerates.
            _characterQuery = CompositionRoot.For(_networkManager).CharacterQuery;
            _characterManager = CompositionRoot.For(_networkManager).CharacterManager;

            // Authoritative list -> cache invalidation (mirror CharacterManager.cs:230). Late joiners get
            // the list pre-populated without OnListChanged, so force a rebuild here.
            _avatars.OnValueChanged += OnAvatarsChanged;
            _cacheDirty = true;

            // Server-only spawn driver (mirror LobbyState.cs:57–69): spawn for already-connected real
            // clients (incl. the host itself), then keep spawning/despawning on connect/disconnect.
            if (IsServer)
            {
                Assert.IsNotNull(_avatarPrefab,
                    "AvatarManager._avatarPrefab is not wired — wire it in GameScene (the avatar prefab to spawn).");

                foreach (var _client in _networkManager.ConnectedClients)
                {
                    SpawnAvatar(SeatOf(_client.Key), _client.Key);
                }
                _networkManager.OnClientConnectedCallback += OnClientConnected;
                _networkManager.OnClientDisconnectCallback += OnClientDisconnected;
                // Rejoin: the new connection takes its seat's body back (handed over once the seat is aliased).
                _rejoinSource = GameManager.For(_networkManager);
                if (_rejoinSource != null)
                {
                    _rejoinSource.onPlayerRejoinedServer += OnPlayerRejoinedServer;
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_rejoinSource != null)
            {
                _rejoinSource.onPlayerRejoinedServer -= OnPlayerRejoinedServer;
                _rejoinSource = null;
            }
            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            if (_avatars != null)
            {
                _avatars.OnValueChanged -= OnAvatarsChanged;
            }
            UnregisterFromRegistry();
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            // Safety net: NetworkManager may be null during shutdown teardown (project-context.md
            // §Gotchas) — never key off it. Unsubscribing twice is harmless.
            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            if (_avatars != null)
            {
                _avatars.OnValueChanged -= OnAvatarsChanged;
            }
            UnregisterFromRegistry();
        }

        // Removes this manager from the per-NetworkManager registry by value, so teardown ordering can
        // never strand a stale entry or throw on a stale key (mirror CharacterManager.UnregisterFromRegistry).
        private void UnregisterFromRegistry()
        {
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

        // Avatars are keyed by SEAT (the player's original clientId), never by transport id: a rejoined player gets
        // a new connection id but plays his seat (rejoin = seat alias). Keyed by connection, his avatar came back
        // under the new id: an empty nameplate (the roster is keyed by seat) and every body moved around the table.
        private void OnClientConnected(ulong _connection)
        {
            GameManager _game = GameManager.For(NetworkManager);
            if (_game != null && _game.IsRejoining(_connection))
            {
                return; // spawned by OnPlayerRejoinedServer once the seat is aliased
            }
            SpawnAvatar(SeatOf(_connection), _connection);
        }

        private void OnClientDisconnected(ulong _connection)
        {
            ulong _seat = SeatOf(_connection);
            PlayerAvatar _avatar = GetAvatar(_seat);
            // A seat already taken over by a newer connection (fast relaunch) keeps its new body.
            if (_avatar != null && _avatar.OwnerClientId == _connection)
            {
                DespawnAvatar(_seat);
            }
            else if (_avatar != null)
            {
                Diagnostics.Logs.GameLog.Info("avatar", "avatar.despawn.skipped", "seat", _seat, "connection", _connection,
                    "reason", "seat-taken-by-new-connection", "owner", _avatar.OwnerClientId);
            }
        }

        private void OnPlayerRejoinedServer(ulong _seat, ulong _connection)
        {
            Diagnostics.Logs.GameLog.Info("avatar", "avatar.rejoin", "seat", _seat, "connection", _connection);
            SpawnAvatar(_seat, _connection);
        }

        private ulong SeatOf(ulong _connection) =>
            _characterManager != null ? _characterManager.SeatOfTransport(_connection) : _connection;

        /// <summary>This peer's own seat, debug possession ignored (the body and camera are the real player's).</summary>
        private ulong LocalSeat => _characterManager != null ? _characterManager.LocalSeatId
            : NetworkManager != null ? NetworkManager.LocalClientId : 0UL;

        /// <summary>This peer's own avatar (its seat's), or null while it is not spawned yet.</summary>
        public PlayerAvatar GetLocalAvatar() => GetAvatar(LocalSeat);

        /// <summary>
        /// Server-side per-client avatar spawn (mirror CharacterManager.AddNewCharacter, CharacterManager.cs:400).
        /// Bots (clientId &gt;= 100) get NO avatar (AC #6 / DO2). Idempotent: a second call for an
        /// already-avatared client is a no-op. Returns the spawned avatar (null when skipped).
        /// </summary>
        public PlayerAvatar SpawnAvatar(ulong _clientId) => SpawnAvatar(_clientId, _clientId);

        /// <summary>Spawns the avatar of seat <paramref name="_clientId"/>, owned by <paramref name="_ownerConnection"/>
        /// (the seat's current transport id: they differ after a rejoin).</summary>
        public PlayerAvatar SpawnAvatar(ulong _clientId, ulong _ownerConnection)
        {
            Assert.IsTrue(IsServer, "SpawnAvatar must run on the server.");

            // AC #6 (DO2): simulated bots get no body. The bot-debug flow (GetSafeRpcTarget /
            // IsLocalOrSimulated) is untouched — bots simply have no avatar.
            if (_clientId >= 100)
            {
                Diagnostics.Logs.GameLog.Info("avatar", "avatar.spawn.skipped", "seat", _clientId, "reason", "bot");
                return null;
            }

            // Guard double-spawn for an existing client (mirror CharacterManager.cs:402).
            if (GetAvatar(_clientId) != null)
            {
                Diagnostics.Logs.GameLog.Info("avatar", "avatar.spawn.skipped", "seat", _clientId, "connection", _ownerConnection, "reason", "already-spawned");
                return null;
            }

            // Story 13.2: spawn OWNED by the target client so its owner-authoritative NetworkTransform
            // drives the local movement (NFR3 — cosmetic position only; game state stays server-auth).
            // Position is passed at spawn so it rides the spawn payload and lands correctly on every
            // replica regardless of NetworkTransform authority (a server-set transform on a remote-owned
            // object would NOT replicate under owner authority). Bots never reach here (clientId < 100 above).
            Transform _spawn = GetSpawnPoint(_clientId);
            Vector3 _spawnPosition = _spawn != null ? _spawn.position : Vector3.zero;
            Quaternion _spawnRotation = _spawn != null ? _spawn.rotation : Quaternion.identity;
            if (_spawn == null)
            {
                Diagnostics.Logs.GameLog.Warn("avatar", "avatar.spawn.no-point", "seat", _clientId, "reason", "spawn-at-origin");
            }

            NetworkObject _avatarObject = NetworkManager.SpawnManager.InstantiateAndSpawn(
                _avatarPrefab, ownerClientId: _ownerConnection, destroyWithScene: true,
                position: _spawnPosition, rotation: _spawnRotation);

            // Reparent under the scene parent if wired; defer until it is spawned (mirror CharacterManager.cs:409).
            if (_avatarsParent != null)
            {
                var _parentNo = _avatarsParent.GetComponent<NetworkObject>();
                if (_parentNo != null && !_parentNo.IsSpawned)
                {
                    StartCoroutine(WaitForParentToSpawnAndSet(_avatarObject, _parentNo));
                }
                else if (_parentNo != null)
                {
                    _avatarObject.TrySetParent(_avatarsParent, false);
                }
            }

            PlayerAvatar _avatar = _avatarObject.GetComponent<PlayerAvatar>();
            _avatar.ownerClientId.Value = _clientId;

            // Authoritative source (NET-04: assign a NEW id list — full-value replication, late-joiner safe).
            _avatars.Value = _avatars.Value.WithAdded(_avatarObject.NetworkObjectId);
            _cacheDirty = true;
            Diagnostics.Logs.GameLog.Info("avatar", "avatar.spawn", "seat", _clientId, "connection", _ownerConnection, "spawnPoint", _spawn != null);
            return _avatar;
        }

        /// <summary>
        /// Server-side despawn for a client (mirror CharacterManager.RemoveCharacter, CharacterManager.cs:434).
        /// Removes from the authoritative list BEFORE despawn (its reference stops resolving once despawned),
        /// then Despawn(destroy:true) — never a client-side Destroy (AC #1).
        /// </summary>
        public void DespawnAvatar(ulong _clientId)
        {
            Assert.IsTrue(IsServer, "DespawnAvatar must run on the server.");

            PlayerAvatar _avatar = GetAvatar(_clientId);
            if (_avatar == null)
            {
                Diagnostics.Logs.GameLog.Info("avatar", "avatar.despawn.skipped", "seat", _clientId, "reason", "no-avatar");
                return;
            }

            Diagnostics.Logs.GameLog.Info("avatar", "avatar.despawn", "seat", _clientId);
            // NET-04: by id, never by index.
            _avatars.Value = _avatars.Value.WithRemoved(_avatar.NetworkObjectId);

            var _no = _avatar.GetComponent<NetworkObject>();
            if (_no != null && _no.IsSpawned)
            {
                _no.Despawn(true);
            }
            _cacheDirty = true;
        }

        // --- seat / spawn registry (AC #3) ---

        /// <summary>
        /// The avatar's stable index = its position in the replicated avatar list (identical on every
        /// client, since the list order replicates). A not-yet-listed client (mid-spawn) gets the next
        /// free slot. NOTE: a disconnect re-indexes later avatars — acceptable for the 13.1 foundation;
        /// the real front-seat seating is 13.4.
        /// </summary>
        private int SeatIndexForClient(ulong _clientId)
        {
            List<ulong> _seats = SeatOrder();
            int _index = _seats.IndexOf(_clientId);
            return _index >= 0 ? _index : _seats.Count;
        }

        // Every player seat of the game in id order: the real players' characters (they stay when a player leaves,
        // so a seat reserved for a rejoin keeps its place and nobody else moves) plus any avatar not mapped yet.
        private List<ulong> SeatOrder()
        {
            var _seats = new SortedSet<ulong>();
            foreach (PlayerAvatar _avatar in ResolvedAvatars())
            {
                if (_avatar != null)
                {
                    _seats.Add(_avatar.ownerClientId.Value);
                }
            }
            if (_characterQuery != null)
            {
                foreach (Character _character in _characterQuery.GetCharacters(false))
                {
                    if (_character != null && !_character.isFake && (_character.ownerClientId.Value < 100 || SeatSimulatedPlayers))
                    {
                        _seats.Add(_character.ownerClientId.Value);
                    }
                }
            }
            return _seats.ToList();
        }

        /// <summary>
        /// The seat pose for <paramref name="_clientId"/>, computed in the LOCAL client's rotated frame:
        /// the local player's own avatar lands at the fixed FRONT spot (relative offset 0), everyone else
        /// is spread equidistant around the ring by their relative position in the replicated avatar list.
        /// Positions are therefore client-local (NOT networked) but the relative arrangement is identical
        /// everywhere (gaze-preserving). Null-tolerant: returns the front pose / identity if no ring center
        /// is wired (warns once) — never crashes.
        /// </summary>
        /// <summary>The centre of the seats' circle (on the floor), or null when it is not wired.</summary>
        public Vector3? RingCenter => _ringCenter != null ? _ringCenter.position : (Vector3?)null;

        /// <summary>
        /// T19 + T23: by day, once the table is gone (under the dark), the players sit in a circle sized for their number,
        /// so every cat stays in sight and clickable from an eye <paramref name="_eyeHeight"/> above the floor. The chained
        /// cat floats as far ahead as it needs to take <see cref="DayScreenShare"/> of the screen
        /// (<paramref name="_fovDegrees"/>: the seated view's vertical field).
        /// Off: back around the table.
        /// </summary>
        public void SetDayRing(bool _on, float _fovDegrees, float _eyeHeight)
        {
            if (_dayRing != _on) Diagnostics.Logs.GameLog.Info("avatar", "avatar.dayring", "on", _on);
            _dayRing = _on;
            _dayRingCount = -1;
            if (!_on)
            {
                return;
            }
            _dayEyeHeight = _eyeHeight;
            _dayFov = _fovDegrees;
            DayChainDistance = DayRingLayout.PlayerDistance(_dayCatHeight, _fovDegrees, _dayScreenShare);
            RefreshDayRing(SeatOrder().Count);
        }

        // The circle for this many seats (recomputed only when the count changes).
        private void RefreshDayRing(int _count)
        {
            if (_count == _dayRingCount)
            {
                return;
            }
            _dayRingCount = _count;
            // One circle for everyone, the player on it (piste B): Day Ring Radius, plus Day Ring Per Seat per extra player,
            // grown further only if the cats would touch or hide each other. The click shape grows with the others' seated
            // scale (measured at Day Measured Scale).
            float _sizeFactor = _dayMeasuredScale > 1e-3f ? _daySeatedAvatarScale / _dayMeasuredScale : 1f;
            float _start = DayRingLayout.SingleStartRadius(_count, _dayFewPlayers, _dayRingRadius, _dayRingPerSeat);
            _dayOthersRadius = DayRingLayout.SingleRadius(_count, _start, _dayCatRadius * _sizeFactor, _dayClickHeight * _sizeFactor,
                _dayEyeHeight, _dayGap, _dayMinVisibleShare, 4f * _start);
            _dayPlayerDistance = _dayOthersRadius;
            float _chainScale = _dayChainShrinks && DayChainDistance > 1e-3f ? Mathf.Min(1f, _dayPlayerDistance / DayChainDistance) : 1f;
            DayRestPitch = DayRestPitchFor(_dayFov);
            Diagnostics.Logs.GameLog.Info("avatar", "avatar.dayring.size", "seats", _count, "radius", _dayOthersRadius,
                "start", _start, "perSeat", _dayRingPerSeat, "fov", _dayFov, "chainScale", _chainScale, "pitch", DayRestPitch);
            Debug.Log($"[DAYRING] {_count} seats: one circle of {_dayOthersRadius:F1} m (asked {_start:F1}), chained cat at the " +
                      $"middle x{_chainScale:F2}, eye {_dayEyeHeight:F1} m, fov {_dayFov:F1}°, rest pitch {DayRestPitch:F1}°");
        }

        /// <summary>
        /// By day, the rest pitch for a view of vertical field <paramref name="_fovDegrees"/>: the far cat's face (at its
        /// seated scale) Day Face Above Centre of the half screen above the centre, clear of the rows of cards and the skip
        /// table in the middle.
        /// </summary>
        public float DayRestPitchFor(float _fovDegrees)
        {
            float _faceBelow = DayRingLayout.RestPitch(_dayEyeHeight, _dayEyeHeight * _daySeatedAvatarScale, 2f * _dayPlayerDistance);
            float _lift = Mathf.Atan(_dayFaceAboveCentre * Mathf.Tan(_fovDegrees * 0.5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            return _faceBelow + _lift;
        }

        /// <summary>By day, how far from the middle the outermost cat reaches (metres); 0 around the table.</summary>
        public float DayRingReach
        {
            get
            {
                if (!_dayRing)
                {
                    return 0f;
                }
                RefreshDayRing(SeatOrder().Count);
                return Mathf.Max(_dayPlayerDistance, _dayOthersRadius) + _dayCatRadius;
            }
        }

        /// <summary>This peer's own seat pose (where its first-person view sits).</summary>
        public SeatPose GetLocalSeatPose() => GetSeatPose(LocalSeat);

        public SeatPose GetSeatPose(ulong _clientId)
        {
            if (_ringCenter == null)
            {
                if (!_warnedNoRingCenter)
                {
                    Debug.LogWarning("AvatarManager._ringCenter is not wired — seats collapse to the origin. Wire it in GameScene.");
                    _warnedNoRingCenter = true;
                }
                return new SeatPose(Vector3.zero, Quaternion.identity);
            }

            ulong _localId = NetworkManager != null ? LocalSeat : _clientId;
            // The LOCAL avatar (the POV) always uses _ringRadius so the embodied camera stays close; OTHER
            // avatars use _remoteRingRadius when it is set (> 0) so their bodies sit further out and don't clip
            // the table. The gaze yaw is applied as a head-local rotation relative to seat facing (unchanged by
            // radius), so the look DIRECTION is preserved — only a pushed-out remote head's origin shifts.
            bool _isLocal = _clientId == _localId;
            float _radius = _isLocal || _remoteRingRadius <= 0f ? _ringRadius : _remoteRingRadius;
            int _count = SeatOrder().Count;
            if (_dayRing)
            {
                RefreshDayRing(_count);
                _radius = _isLocal ? _dayPlayerDistance : _dayOthersRadius;
            }
            return SeatRingGeometry.Compute(
                _count,
                SeatIndexForClient(_localId),
                SeatIndexForClient(_clientId),
                _ringCenter.position,
                _ringCenter.forward,
                _radius,
                _frontAngleDeg);
        }

        /// <summary>The lobby spawn point for a client (null if none wired). AC #3.</summary>
        public Transform GetSpawnPoint(ulong _clientId)
        {
            if (_spawnPoints == null || _spawnPoints.Count == 0)
            {
                return null;
            }
            return _spawnPoints[SeatIndexForClient(_clientId) % _spawnPoints.Count];
        }

        /// <summary>The Character mapped to a client (null when unresolved) — completes the
        /// clientId &lt;-&gt; Character &lt;-&gt; seat mapping (AC #3) via the lane-C read slice.</summary>
        public Character GetCharacterForClient(ulong _clientId) => _characterQuery?.GetCharacter(_clientId, false);

        // --- avatar lookup (cache mirrors the replicated list) ---

        public PlayerAvatar GetAvatar(ulong _clientId) =>
            ResolvedAvatars().FirstOrDefault(_a => _a != null && _a.ownerClientId.Value == _clientId);

        public IReadOnlyList<PlayerAvatar> GetAvatars() => ResolvedAvatars();

        // ---- The artist's situational animations: chained (server, from the seat's character), tablet (owner) ----
        // A chained cat keeps the chained pose; an emote its player tries plays the struggle instead (Animator).

        private const float ChainedPollSeconds = 0.25f;
        private float _nextChainedPoll;
        private PlayerAvatar _tabletAvatar;
        private bool _tabletOut;

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }
            if (IsServer && _characterQuery != null && Time.unscaledTime >= _nextChainedPoll)
            {
                _nextChainedPoll = Time.unscaledTime + ChainedPollSeconds;
                UpdateChainedBodies();
                UpdateVotePoses();
            }
            if (_smartphone != null)
            {
                UpdateLocalTablet();
            }
        }

        // isChained is server state: the server mirrors it on each body's Animator (synced by its NetworkAnimator).
        private void UpdateChainedBodies()
        {
            foreach (PlayerAvatar _avatar in ResolvedAvatars())
            {
                if (_avatar == null)
                {
                    continue;
                }
                Character _character = _characterQuery.GetCharacter(_avatar.ownerClientId.Value, false);
                bool _chained = _character != null && _character.isChained.Value;
                _avatar.SetChainedServer(_chained);
            }
        }

        // T23 (V2): when the vote is not anonymous, a cat that voted holds the accusing pose for the rest of the day (vote
        // and recap). The votes are server state (VoteState.votesForPlayer); the pose rides each body's NetworkAnimator.
        private readonly HashSet<ulong> _voters = new();

        private void UpdateVotePoses()
        {
            _voters.Clear();
            GameLogic.GameStates.VoteState _vote = DayVote();
            if (_vote != null && !_vote.anonymousVote)
            {
                foreach (List<ulong> _bucket in _vote.votesForPlayer.Values)
                {
                    _voters.UnionWith(_bucket);
                }
            }
            foreach (PlayerAvatar _avatar in ResolvedAvatars())
            {
                if (_avatar != null)
                {
                    _avatar.SetAccusingServer(_voters.Contains(_avatar.ownerClientId.Value));
                }
            }
        }

        // The vote whose votes stand right now: during the vote itself and its recap, else none.
        private GameLogic.GameStates.VoteState DayVote()
        {
            if (_rejoinSource == null || !_rejoinSource.IsSpawned)
            {
                return null;
            }
            GameState _state = _rejoinSource.GetGameState(_rejoinSource.currentGameStateIndex.Value);
            if (_state is GameLogic.GameStates.VoteState _vote)
            {
                return _vote;
            }
            return _state is GameLogic.GameStates.VoteRecapState
                ? _rejoinSource.GetGameStates(typeof(GameLogic.GameStates.VoteState)).OfType<GameLogic.GameStates.VoteState>().FirstOrDefault()
                : null;
        }

        // The local player's tablet open / closed, told to their own body (sent again to a new body after a rejoin).
        private void UpdateLocalTablet()
        {
            PlayerAvatar _local = GetLocalAvatar();
            bool _out = _smartphone.IsOpen;
            if (_local == null || (_local == _tabletAvatar && _out == _tabletOut))
            {
                return;
            }
            _tabletAvatar = _local;
            _tabletOut = _out;
            _local.SetTabletOut(_out);
        }

        public int AvatarCount => ResolvedAvatars().Count;

        private List<PlayerAvatar> ResolvedAvatars()
        {
            if (_cacheDirty)
            {
                RebuildCache();
            }
            return _avatarsCache;
        }

        private void RebuildCache()
        {
            _avatarsCache.Clear();
            bool _allResolved = true;
            // NET-04: resolve ids through THIS manager's own NetworkManager.
            var _spawned = NetworkManager != null && NetworkManager.SpawnManager != null
                ? NetworkManager.SpawnManager.SpawnedObjects
                : null;
            foreach (ulong _objectId in _avatars.Value != null ? _avatars.Value.Ids : System.Array.Empty<ulong>())
            {
                if (_spawned != null
                    && _spawned.TryGetValue(_objectId, out NetworkObject _networkObject)
                    && _networkObject != null
                    && _networkObject.TryGetComponent(out PlayerAvatar _avatar))
                {
                    if (!_avatarsCache.Contains(_avatar))
                    {
                        _avatarsCache.Add(_avatar);
                    }
                }
                else
                {
                    // Spawn still in flight: skip (no crash) and keep the cache dirty so a later read
                    // picks it up (mirror CharacterManager.RebuildCharactersCache).
                    _allResolved = false;
                }
            }
            _cacheDirty = !_allResolved;
            TrackUnresolved(_allResolved);
        }

        // Playtest log only: an avatar id that stays unresolved for long (spawn lost) is warned once, never per read.
        private const float UnresolvedWarnSeconds = 5f;
        private float _unresolvedSince = -1f;
        private bool _unresolvedWarned;

        private void TrackUnresolved(bool _allResolved)
        {
            if (_allResolved)
            {
                if (_unresolvedWarned)
                {
                    Diagnostics.Logs.GameLog.Info("avatar", "avatar.resolved", "seconds", Time.unscaledTime - _unresolvedSince);
                }
                _unresolvedSince = -1f;
                _unresolvedWarned = false;
                return;
            }
            if (_unresolvedSince < 0f)
            {
                _unresolvedSince = Time.unscaledTime;
                return;
            }
            if (!_unresolvedWarned && Time.unscaledTime - _unresolvedSince > UnresolvedWarnSeconds)
            {
                _unresolvedWarned = true;
                Diagnostics.Logs.GameLog.Warn("avatar", "avatar.unresolved", "ids", _avatars.Value != null ? _avatars.Value.Ids.Count : 0,
                    "resolved", _avatarsCache.Count, "seconds", UnresolvedWarnSeconds);
            }
        }

        private void OnAvatarsChanged(Network.NetworkObjectIdList _previous, Network.NetworkObjectIdList _current) => _cacheDirty = true;

        private IEnumerator WaitForParentToSpawnAndSet(NetworkObject _child, NetworkObject _parent)
        {
            if (!_child || !_parent)
            {
                Debug.LogError("Child or parent is null in WaitForParentToSpawnAndSet");
                yield break;
            }

            while (!_parent.IsSpawned || !_child.IsSpawned)
            {
                yield return null;
            }

            if (!_child.TrySetParent(_parent.transform, false))
            {
                Debug.LogError("Failed to set parent in WaitForParentToSpawnAndSet");
            }
        }
    }
}
