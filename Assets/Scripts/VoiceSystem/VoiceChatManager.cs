#region

using System;
using System.Collections.Generic;
using System.IO;
using Characters;
using ChatSystem;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using Extensions;
using FMODUnity;
using Avatars;
using GameLogic;
using GameLogic.GameStates;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

#endregion

namespace VoiceSystem
{
    /// <summary>
    /// In-game voice between the players (board task T22), in the Steam build. Hold the push-to-talk key to speak,
    /// or keep the microphone open (<see cref="VoiceOptions"/>); a soft click marks it opening and closing (mockups
    /// vocal v1, B3: nothing on screen).
    /// Each client records its microphone itself (<see cref="OpusMicCodec"/>: cleaned of its noise at the speaker's own
    /// setting, evened out, compressed with Opus; mockups bruit-vocal v1 A2, Steam's own microphone dropped) and sends the packets to the server, unreliable; the server
    /// picks the listeners (<see cref="VoiceRouting"/>: everyone by day, at night only the players sharing a private
    /// chat channel, i.e. the anomalies together and the messager with his correspondent) and forwards the packets to
    /// them only, so no client ever receives a voice it must not hear. Each listener decodes and plays one
    /// FMOD voice per speaker (<see cref="VoicePlayback"/>) and hands its level to the speaker's avatar, whose cat opens
    /// its mouth with it (mockups vocal v2: W3, R1, M1; local to each listener). Without Steam (Relay build) everything stays idle.
    /// Lives on the ChatManager object of GameScene (lane A: the managers below are wired in the scene).
    /// </summary>
    public class VoiceChatManager : NetworkBehaviour
    {
        // Under one unreliable datagram (UTP / Steam relay ~1200 bytes of payload after headers).
        public const int MaxPacketBytes = 1000;
        private const float SendInterval = 0.06f;
        // The key released, the microphone stays open this long and what it gives is still sent: the end of the last word
        // was cut otherwise (what was recorded since the last packet, and what the cleaning had not handed out yet).
        private const float TailSeconds = 0.15f;

        [SerializeField] private ChatManager _chatManager;
        [SerializeField] private GameManager _gameManager;
        [SerializeField] private CharacterManager _characterManager;
        [Tooltip("Held to speak.")]
        [SerializeField] private Key _pushToTalkKey = Key.V;
        [SerializeField] private VoiceOptions _options;
        [SerializeField] private EventReference _micOpenSound;
        [SerializeField] private EventReference _micCloseSound;
        [Tooltip("Finds the speaker's cat, which opens its mouth while his voice plays.")]
        [SerializeField] private AvatarManager _avatarManager;
        [Tooltip("Who this client hears now, for the microphone next to their name on their card and lobby label " +
                 "(mockups logo-micro v1). Optional: without it only the name above the cat shows the microphone.")]
        [SerializeField] private VoiceActivityChannel _activity;

        private IGameStateQuery Query => _gameManager;

        // Steam Voice: the gate of the whole voice (Steam build only), the playback rate, and the decoder of a voice an
        // older version still captured with Steam. Its microphone is no longer used (mockups bruit-vocal v1 A2).
        private IVoiceCodec _codec;
        // The microphone (the one picked in the options, else the PC's default one), and the decoder of the others' ones.
        private IVoiceCodec _opus;
        // The codec whose microphone is open now (or still handing out its tail).
        private IVoiceCodec _capture;
        private Func<ulong, int, VoicePlayback> _createPlayback = VoicePlayback.Create;
        private readonly MemoryStream _captured = new();
        private readonly MemoryStream _pcm = new();
        private float _lastReadAt = float.NegativeInfinity;
        private float _closeCaptureAt = float.PositiveInfinity;
        private ushort _nextSequence;
        // The next packet sent opens something said: its listeners must not take the silence before it for a cut.
        private bool _startOfSpeech;
        /// <summary>Set on the codec byte of the first packet of something said (<see cref="VoiceCodecId"/> is the rest).</summary>
        internal const byte StartOfSpeechFlag = 0x80;

        private readonly Dictionary<ulong, VoicePlayback> _playbacks = new();
        private Network.LobbyPlayerInfoHolder _roster;

        // The speaker's own cat: his voice is never played back to him (OwnVoiceMeter).
        private readonly MemoryStream _ownPcm = new();
        private OwnVoiceMeter _ownMeter;
        private float _ownLevel;
        private readonly Dictionary<ulong, VoiceLeveler> _levelers = new();
        private NoiseReduction _logNoiseReduction = (NoiseReduction)(-1);
        private readonly Dictionary<ulong, ushort> _lastSequence = new();
        private readonly Dictionary<ulong, ushort> _expectedSequence = new();

        /// <summary>The local microphone is open and its voice is being sent.</summary>
        public bool IsTransmitting { get; private set; }

        /// <summary>Autoplay: talks as if the push-to-talk key were held (the day / night rules still apply).</summary>
        internal bool ForceTalk { get; set; }

        /// <summary>The key held to speak, shown by the key hints.</summary>
        public Key PushToTalkKey => _pushToTalkKey;

        /// <summary>Holding <see cref="PushToTalkKey"/> would open the microphone now: voice available (Steam), push to
        /// talk (not the always-open mic) and the player may speak at this moment (by day, or a private channel at night).</summary>
        public bool PushToTalkReady =>
            IsSpawned && _codec != null && _codec.IsAvailable && !_options.OpenMic
            && VoiceRouting.MaySpeak(IsNight(), HasPrivateChannel());

        /// <summary>Raised when the local microphone opens / closes.</summary>
        public event Action<bool> onTransmittingChanged;

        /// <summary>Raised when a remote player's voice starts / stops coming out (seat, speaking).</summary>
        public event Action<ulong, bool> onSpeakingChanged;

        private void Awake()
        {
            Assert.IsNotNull(_chatManager, "VoiceChatManager._chatManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(_gameManager, "VoiceChatManager._gameManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(_characterManager, "VoiceChatManager._characterManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(_options, "VoiceChatManager._options is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(_avatarManager, "VoiceChatManager._avatarManager is not wired — wire it in GameScene (the composition root).");
            _codec ??= new SteamVoiceCodec();
            _opus ??= new OpusMicCodec(() => _options.InputDevice, OpusMicCodec.OpusRate, () => _options.NoiseReduction);
            _options.OnChanged += OnOptionsChanged;
        }

        public override void OnDestroy()
        {
            if (_options != null)
            {
                _options.OnChanged -= OnOptionsChanged;
            }
            (_opus as IDisposable)?.Dispose();
            base.OnDestroy();
        }

        /// <summary>Tests: replaces Steam Voice, the microphone codec (null = the same as Steam's) and the FMOD output.</summary>
        internal void UseCodec(IVoiceCodec _testCodec, Func<ulong, int, VoicePlayback> _testPlayback, IVoiceCodec _testPcCodec = null)
        {
            _codec = _testCodec;
            _opus = _testPcCodec ?? _testCodec;
            _createPlayback = _testPlayback;
        }

        private VoiceCodecId IdOf(IVoiceCodec _c) => _c != null && _c == _opus ? VoiceCodecId.Opus : VoiceCodecId.Steam;

        private IVoiceCodec CodecOf(VoiceCodecId _id) => _id == VoiceCodecId.Opus ? _opus : _codec;

        public override void OnNetworkDespawn()
        {
            SetTransmitting(false);
            CloseCapture(); // no tail: the session is over
            KeepMicrophoneOpen(false);
            foreach (VoicePlayback _playback in _playbacks.Values)
            {
                if (_playback != null)
                {
                    ShowVoiceLevel(_playback.Seat, 0f);
                }
                _playback?.Dispose(); // null = FMOD failed for that speaker
            }
            _playbacks.Clear();
            UnwatchRoster();
            if (_activity != null)
            {
                _activity.Clear();
            }
            _levelers.Clear();
            _ownMeter = null;
            _ownLevel = 0f;
            _lastSequence.Clear();
            _expectedSequence.Clear();
            _logLastListeners.Clear();
            _logDecodeCounts.Clear();
            _logNoPlaybackSpeakers.Clear();
            _logLastPacketAt.Clear();
            _logCuts.Clear();
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            LogAvailabilityEdge();
            if (!IsSpawned || _codec == null || !_codec.IsAvailable)
            {
                return;
            }

            if (_activity != null)
            {
                _activity.SetNight(IsNight());
            }
            KeepMicrophoneOpen(!_options.TestRunning);
            SetTransmitting(WantsToTransmit());
            Capture();
            CloseCaptureWhenTailSent();
            TickPlaybacks();
            TickOwnVoice();
        }

        // ---- Sending ----

        private bool WantsToTransmit()
        {
            if (_options.TestRunning)
            {
                LogHeldByOptions(PlayerAsksToTalk());
                return false; // the options' microphone test holds the microphone
            }
            LogHeldByOptions(false);
            if (!_options.OpenMic && !ForceTalk)
            {
                Keyboard _keyboard = Keyboard.current;
                if (_keyboard == null || !_keyboard[_pushToTalkKey].isPressed || IsTyping())
                {
                    return false;
                }
            }
            return VoiceRouting.MaySpeak(IsNight(), HasPrivateChannel());
        }

        private bool PlayerAsksToTalk()
        {
            if (_options.OpenMic || ForceTalk)
            {
                return true;
            }
            Keyboard _keyboard = Keyboard.current;
            return _keyboard != null && _keyboard[_pushToTalkKey].isPressed && !IsTyping();
        }

        // A silent refusal (playtest 2026-12-19): the player talks but the Vocal menu of the options holds the microphone.
        // Edges only: once when it starts refusing, once when it stops.
        private bool _logHeldByOptions;

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogHeldByOptions(bool _held)
        {
            if (_held == _logHeldByOptions)
            {
                return;
            }
            _logHeldByOptions = _held;
            GameLog.Info("voice", "voice.mic.refused", "held", _held, "reason", "options-listening");
        }

        // The microphone stays open for the whole game, read but sent only while the player speaks: opened at each press
        // of the key, a common sound card froze the game 0.2 to 0.3 s and lost the start of every sentence (measured
        // 2026-12-17). The options' microphone test takes it meanwhile: two captures of one device fight.
        private void KeepMicrophoneOpen(bool _keep)
        {
            if (_opus is OpusMicCodec _mic && _mic.KeepOpen != _keep)
            {
                _mic.KeepOpen = _keep;
                GameLog.Info("voice", "voice.input.kept", "open", _keep, "device", _mic.OpenedDevice);
            }
        }

        // The push-to-talk key is a letter: typing it in the chat must not open the microphone.
        private static bool IsTyping()
        {
            GameObject _selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return _selected != null && _selected.TryGetComponent(out TMP_InputField _field) && _field.isFocused;
        }

        private bool HasPrivateChannel()
        {
            foreach (int _chatId in _chatManager.discoveredChatIds)
            {
                if (_chatId != (int)ChatWindowIDs.General && _chatId != (int)ChatWindowIDs.Server)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsNight() => Query.GetGameState(Query.currentGameStateIndex.Value) is AwakeningState;

        private void SetTransmitting(bool _transmitting)
        {
            if (_transmitting == IsTransmitting)
            {
                return;
            }
            IsTransmitting = _transmitting;
            LogMic(_transmitting);
            if (_codec != null && _codec.IsAvailable)
            {
                if (_transmitting)
                {
                    bool _stillOpen = _capture != null && _capture.Recording; // pressed again during the tail
                    _capture = _opus;
                    _capture.Recording = true;
                    _closeCaptureAt = float.PositiveInfinity;
                    if (!_stillOpen)
                    {
                        _startOfSpeech = true;
                        LogCapture();
                    }
                }
                else if (_capture != null)
                {
                    // the options' microphone test needs the microphone now: two captures of one device fight
                    _closeCaptureAt = Time.unscaledTime + (_options.TestRunning ? 0f : TailSeconds);
                }
            }
            if (IsSpawned)
            {
                (_transmitting ? _micOpenSound : _micCloseSound).TryPlayOneShot();
            }
            onTransmittingChanged?.Invoke(_transmitting);
        }

        private void CloseCaptureWhenTailSent()
        {
            if (IsTransmitting || _capture == null || !_capture.Recording || Time.unscaledTime < _closeCaptureAt)
            {
                return;
            }
            _lastReadAt = float.NegativeInfinity;
            if (_capture is OpusMicCodec _mic)
            {
                _mic.Ending = true; // the last packet falls back to silence instead of stopping in mid-air
            }
            Capture(); // what was recorded since the last packet
            CloseCapture();
        }

        private void CloseCapture()
        {
            _closeCaptureAt = float.PositiveInfinity;
            if (_capture == null || !_capture.Recording)
            {
                return;
            }
            LogOwnClean();
            _capture.Recording = false;
        }

        // One read = one packet: the codec hands out everything captured since the last read as a single packet, and two
        // packets glued together no longer decode (playtest 2026-10-31: every voice failed to decode when the reads of
        // several frames were sent as one).
        private void Capture()
        {
            if (Time.unscaledTime - _lastReadAt < SendInterval)
            {
                return;
            }
            _lastReadAt = Time.unscaledTime;

            // also between two things said: a microphone kept open must be read, or its recording laps itself
            IVoiceCodec _source = _capture ?? _opus;
            if (_source == null)
            {
                return;
            }
            _captured.SetLength(0);
            int _read = _source.ReadCaptured(_captured);
            if (_read <= 0)
            {
                return;
            }
            if (_read > MaxPacketBytes)
            {
                // A packet cannot be cut: a long hitch captured more than one datagram holds.
                Debug.LogWarning($"[VOICE] {_read} bytes captured at once: over one datagram, dropped.");
                GameLog.Verbose("voice", "voice.capture.dropped", "bytes", _read, "max", MaxPacketBytes);
                return;
            }
            LogSent(_read);
            byte[] _packet = _captured.ToArray();
            VoiceCodecId _id = IdOf(_source);
            SendVoice(_packet, _id);
            MeasureOwnVoice(_packet, _id);
        }

        /// <summary>Sends one packet of compressed voice to the server, which forwards it to the listeners, with the
        /// codec that made it and « Ma voix » (the listeners apply it after their leveler).</summary>
        internal void SendVoice(byte[] _packet, VoiceCodecId _id = VoiceCodecId.Steam)
        {
            byte _codecByte = (byte)((byte)_id | (_startOfSpeech ? StartOfSpeechFlag : 0));
            _startOfSpeech = false;
            SendVoiceServerRpc(_packet, _nextSequence, _codecByte, VoiceGain.ToByte(_options.OwnGain));
            // numbered by what they carry: a listener who misses packets knows how much voice to fill
            _nextSequence += (ushort)UnitsIn(CodecOf(_id), _packet);
        }

        private static int UnitsIn(IVoiceCodec _codecOfPacket, byte[] _packet) =>
            _codecOfPacket is IVoiceConcealer _concealer ? _concealer.UnitsIn(_packet) : 1;

        // ---- Server routing ----

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        private void SendVoiceServerRpc(byte[] _voice, ushort _sequence, byte _codecId, byte _gain, RpcParams _params = default)
        {
            if (_voice == null || _voice.Length == 0 || _voice.Length > MaxPacketBytes)
            {
                if (_voice != null && _voice.Length > MaxPacketBytes)
                {
                    LogOversizedPacket(_params.Receive.SenderClientId, _voice.Length);
                }
                return;
            }

            // Rejoin: a rejoined player's new connection speaks as his seat.
            ulong _speaker = _characterManager.SeatOfTransport(_params.Receive.SenderClientId);
            List<ulong> _listeners = ListenersOf(_speaker);
            LogChannelIfChanged(_speaker, _listeners);
            foreach (ulong _listener in _listeners)
            {
                ReceiveVoiceRpc(_speaker, _sequence, _codecId, _gain, _voice, _characterManager.GetSafeRpcTarget(_listener));
            }
        }

        /// <summary>Server: the seats that hear <paramref name="_speaker"/> right now (real connections only).</summary>
        internal List<ulong> ListenersOf(ulong _speaker)
        {
            var _connectedSeats = new List<ulong>();
            foreach (ulong _connection in NetworkManager.ConnectedClientsIds)
            {
                _connectedSeats.Add(_characterManager.SeatOfTransport(_connection));
            }
            return VoiceRouting.Listeners(_speaker, IsNight(), _connectedSeats,
                _chatManager.ServerChannelsOf, _chatManager.ServerMembersOf);
        }

        // ---- Receiving ----

        // The server never sends a voice back to its speaker.
        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Unreliable)]
        private void ReceiveVoiceRpc(ulong _speaker, ushort _sequence, byte _codecId, byte _gain, byte[] _voice, RpcParams _params = default)
        {
            if (_codec == null || !_codec.IsAvailable || _voice == null)
            {
                return;
            }
            bool _start = (_codecId & StartOfSpeechFlag) != 0;
            IVoiceCodec _decoder = DecoderFor((VoiceCodecId)(_codecId & ~StartOfSpeechFlag));
            if (_decoder == null)
            {
                return;
            }

            VoicePlayback _playback = PlaybackOf(_speaker);
            // A late packet is dropped; after a silence anything goes (the speaker may have rejoined, counting from 0).
            int _lost = 0;
            if (_playback != null && _playback.IsSpeaking && _lastSequence.TryGetValue(_speaker, out ushort _last))
            {
                if (!VoiceRouting.IsNewerSequence(_sequence, _last))
                {
                    return;
                }
                if (_expectedSequence.TryGetValue(_speaker, out ushort _expected))
                {
                    _lost = VoiceRouting.LostBetween(_expected, _sequence);
                }
            }
            _lastSequence[_speaker] = _sequence;
            _expectedSequence[_speaker] = (ushort)(_sequence + UnitsIn(_decoder, _voice));
            int _cutsBefore = _playback != null ? _playback.Cuts : 0;
            long _droppedBefore = _playback != null ? _playback.DroppedBytes : 0;
            if (_lost > 0 && _playback != null && _decoder is IVoiceConcealer _concealer)
            {
                // The voice is sent unreliable: the place of a lost packet is filled, the sentence keeps its pace.
                Play(_speaker, _playback, _concealer.Conceal(_lost, _pcm, _speaker), _gain, false);
            }

            int _decoded = _decoder.Decode(_voice, _voice.Length, _pcm, _speaker);
            LogReceiveEdge(_speaker, _voice.Length, _decoded, _playback != null);
            if (_decoded <= 0 || _playback == null)
            {
                return;
            }
            Play(_speaker, _playback, _decoded, _gain, _start);
            LogCut(_speaker, _playback, _cutsBefore, (int)(_playback.DroppedBytes - _droppedBefore), _lost);
        }

        // Already cleaned of its noise by its speaker (OpusMicCodec), then every microphone comes out at the same level,
        // never clipped (playtest 2026-11-14: « hyper saturé »).
        private void Play(ulong _speaker, VoicePlayback _playback, int _decoded, byte _gain, bool _startOfSpeech)
        {
            if (_decoded <= 0)
            {
                return;
            }
            LevelerOf(_speaker).Process(_pcm.GetBuffer(), _decoded);
            VoiceGain.Apply(_pcm.GetBuffer(), _decoded, VoiceGain.FromByte(_gain)); // the speaker's « Ma voix »
            bool _wasSpeaking = _playback.IsSpeaking;
            _playback.Push(_pcm.GetBuffer(), _decoded, _startOfSpeech);
            if (!_wasSpeaking && _playback.IsSpeaking)
            {
                onSpeakingChanged?.Invoke(_speaker, true);
            }
        }

        private VoicePlayback PlaybackOf(ulong _speaker)
        {
            if (!_playbacks.TryGetValue(_speaker, out VoicePlayback _playback))
            {
                _playback = _createPlayback(_speaker, _codec.SampleRate);
                float _volume = VolumeOf(_speaker);
                _playback?.SetVolume(_volume);
                GameLog.Info("voice", "voice.playback.volume", "seat", _speaker, "volume", Math.Round(_volume, 2),
                    "others", Math.Round(_options.Volume, 2), "inRoster", _roster != null && _roster.HasPlayerInfo(_speaker));
                _playbacks[_speaker] = _playback; // null stays cached: FMOD failed once, no retry every packet
            }
            return _playback;
        }

        private VoiceLeveler LevelerOf(ulong _speaker)
        {
            if (!_levelers.TryGetValue(_speaker, out VoiceLeveler _leveler))
            {
                _leveler = new VoiceLeveler(_codec.SampleRate);
                _levelers[_speaker] = _leveler;
            }
            return _leveler;
        }

        // One playback per speaker, at Steam's rate whatever the codec of the packet.
        private IVoiceCodec DecoderFor(VoiceCodecId _id)
        {
            IVoiceCodec _decoder = CodecOf(_id);
            if (_decoder is OpusMicCodec _pc)
            {
                _pc.SampleRate = _codec.SampleRate;
            }
            return _decoder;
        }

        // A voice option changed: the others' volume, the noise reduction (the codec reads it on every packet).
        private void OnOptionsChanged()
        {
            if (_options.TestRunning)
            {
                // the options' test opens the microphone right after this: it must be free now, not next frame
                SetTransmitting(false);
                CloseCapture();
                KeepMicrophoneOpen(false);
            }
            ApplyVolume();
            LogNoiseReduction();
        }

        private void ApplyVolume()
        {
            foreach (KeyValuePair<ulong, VoicePlayback> _entry in _playbacks)
            {
                _entry.Value?.SetVolume(VolumeOf(_entry.Key));
            }
        }

        // « Voix des autres » times that player's own volume (mockups reglages-vocal v1 R2: muted to twice as loud),
        // found by his account in the roster. Not in the roster yet: his own volume counts once his row arrives.
        internal float VolumeOf(ulong _speaker)
        {
            WatchRoster();
            string _key = _roster != null && _roster.TryGetPlayerInfo(_speaker, out Network.Player.PlayerInfo _info)
                ? VoicePlayerVolumes.KeyOf(_info.playerSteamId, _info.playerName.ToString())
                : "";
            return _options.Volume * _options.PlayerVolume(_key);
        }

        // The roster is a peer NetworkObject: it may spawn after this manager, so it is looked up when first needed.
        private void WatchRoster()
        {
            if (_roster != null || !IsSpawned)
            {
                return;
            }
            _roster = CompositionRoot.For(NetworkManager).LobbyPlayerInfoHolder;
            if (_roster != null)
            {
                _roster.onRosterChanged += ApplyVolume;
            }
        }

        private void UnwatchRoster()
        {
            if (_roster != null)
            {
                _roster.onRosterChanged -= ApplyVolume;
            }
            _roster = null;
        }

        // ---- Playtest logs (edges only: the voice runs every frame / every packet) ----
        // Every call to these helpers is compiled out in a build without the logs.

        private bool _logAvailabilityKnown;
        private bool _logWasAvailable;
        private readonly Dictionary<ulong, int> _logLastListeners = new();
        private readonly Dictionary<ulong, (int ok, int failed)> _logDecodeCounts = new();
        private readonly HashSet<ulong> _logNoPlaybackSpeakers = new();
        private int _logOversizedCount;
        private const int LogOversizedEvery = 100;
        private const int LogDecodeFailedEvery = 100;
        private int _logSentPackets;
        private int _logSentMaxBytes;

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogAvailabilityEdge()
        {
            if (!IsSpawned)
            {
                _logAvailabilityKnown = false;
                return;
            }
            bool _available = _codec != null && _codec.IsAvailable;
            if (_logAvailabilityKnown && _available == _logWasAvailable)
            {
                return;
            }
            _logAvailabilityKnown = true;
            _logWasAvailable = _available;
            if (_available)
            {
                GameLog.Info("voice", "voice.available");
            }
            else
            {
                GameLog.Warn("voice", "voice.unavailable", "codec", _codec != null);
            }
        }

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogChannelIfChanged(ulong _speaker, List<ulong> _listeners)
        {
            // Runs for every voice packet: no closure, no string, only a hash of the listener set.
            try
            {
                int _key = 17;
                if (_listeners != null)
                {
                    foreach (ulong _listener in _listeners) _key = _key * 31 + _listener.GetHashCode();
                }
                if (_logLastListeners.TryGetValue(_speaker, out int _last) && _last == _key)
                {
                    return;
                }
                _logLastListeners[_speaker] = _key;
                GameLog.Info("voice", "voice.channel", "speaker", _speaker, "night", IsNight(),
                    "listeners", _listeners != null ? new List<ulong>(_listeners) : null);
            }
            catch (System.Exception)
            {
                // logging never breaks the game
            }
        }

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogOversizedPacket(ulong _sender, int _bytes)
        {
            _logOversizedCount++;
            if (_logOversizedCount == 1 || _logOversizedCount % LogOversizedEvery == 0)
            {
                GameLog.Warn("voice", "voice.packet.refused", "connection", _sender, "bytes", _bytes,
                    "max", MaxPacketBytes, "count", _logOversizedCount);
            }
        }

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogNoiseReduction()
        {
            if (_options.NoiseReduction == _logNoiseReduction)
            {
                return;
            }
            _logNoiseReduction = _options.NoiseReduction;
            GameLog.Info("voice", "voice.denoise.set", "mode", _options.NoiseReduction.ToString());
        }

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogMic(bool _on)
        {
            string _mode = _options != null && _options.OpenMic ? "open" : "push-to-talk";
            if (_on)
            {
                GameLog.Info("voice", "voice.mic", "on", true, "mode", _mode);
                return;
            }
            // What this press sent: no packet = the microphone gave nothing (muted / wrong input).
            GameLog.Info("voice", "voice.mic", "on", false, "mode", _mode,
                "packets", _logSentPackets, "maxBytes", _logSentMaxBytes);
            _logSentPackets = 0;
            _logSentMaxBytes = 0;
        }

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogCapture()
        {
            GameLog.Info("voice", "voice.capture", "codec", IdOf(_capture).ToString(),
                "device", _capture is OpusMicCodec _pc ? _pc.OpenedDevice : "steam", "gain", Math.Round(_options.OwnGain, 2));
        }

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogSent(int _bytes)
        {
            _logSentPackets++;
            _logSentMaxBytes = Math.Max(_logSentMaxBytes, _bytes);
        }

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogReceiveEdge(ulong _speaker, int _bytes, int _pcmBytes, bool _hasPlayback)
        {
            // Edges only: the first decoded packet of each speaker, then the failures counted (one empty decode may be
            // benign, a broken stream fails every packet).
            _logDecodeCounts.TryGetValue(_speaker, out (int ok, int failed) _counts);
            if (_pcmBytes > 0)
            {
                _counts.ok++;
                if (_counts.ok == 1)
                {
                    GameLog.Info("voice", "voice.decode.ok", "speaker", _speaker, "bytes", _bytes, "pcmBytes", _pcmBytes,
                        "failedBefore", _counts.failed);
                }
            }
            else
            {
                _counts.failed++;
                if (_counts.failed == 1 || _counts.failed % LogDecodeFailedEvery == 0)
                {
                    GameLog.Warn("voice", "voice.decode.failed", "speaker", _speaker, "bytes", _bytes,
                        "failed", _counts.failed, "ok", _counts.ok);
                }
            }
            _logDecodeCounts[_speaker] = _counts;
            if (!_hasPlayback && _logNoPlaybackSpeakers.Add(_speaker))
            {
                GameLog.Warn("voice", "voice.playback.failed", "speaker", _speaker);
            }
        }

        // A voice that cuts while its speaker keeps talking: the playback ran dry between two packets of the same
        // sentence (a hole of silence is heard; the lead it starts again with is in the line), a packet came too late
        // in a burst and was thrown away (a piece of the sentence is missing), or packets were lost on the way (filled
        // by the decoder). The first of each speaker, then one line every LogCutEvery.
        private readonly Dictionary<ulong, float> _logLastPacketAt = new();
        private readonly Dictionary<ulong, (int dry, int dropped, int lost)> _logCuts = new();
        private const int LogCutEvery = 20;

        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogCut(ulong _speaker, VoicePlayback _playback, int _cutsBefore, int _droppedBytes, int _lostPackets)
        {
            float _now = Time.unscaledTime;
            float _gap = _logLastPacketAt.TryGetValue(_speaker, out float _last) ? _now - _last : -1f;
            _logLastPacketAt[_speaker] = _now;
            bool _dry = _playback.Cuts > _cutsBefore;
            if (!_dry && _droppedBytes <= 0 && _lostPackets <= 0)
            {
                return;
            }
            _logCuts.TryGetValue(_speaker, out (int dry, int dropped, int lost) _cuts);
            if (_dry) _cuts.dry++;
            if (_droppedBytes > 0) _cuts.dropped++;
            if (_lostPackets > 0) _cuts.lost++;
            _logCuts[_speaker] = _cuts;
            int _count = _cuts.dry + _cuts.dropped + _cuts.lost;
            if (_count <= 3 || _count % LogCutEvery == 0)
            {
                GameLog.Warn("voice", "voice.cut", "speaker", _speaker,
                    "kind", _dry ? "dry" : _droppedBytes > 0 ? "dropped" : "lost",
                    "gapMs", Math.Round(_gap * 1000), "droppedBytes", _droppedBytes, "lostUnits", _lostPackets,
                    "leadMs", _playback.PrebufferMs, "lateMs", _playback.LateMs, "dry", _cuts.dry, "dropped", _cuts.dropped,
                    "lost", _cuts.lost);
            }
        }

        // One line per thing said: how loud the voice arrived (already clipped by the speaker's PC?) and how much the
        // leveler had to lower or raise it.
        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogLevel(ulong _speaker)
        {
            if (!_levelers.TryGetValue(_speaker, out VoiceLeveler _leveler))
            {
                return;
            }
            VoiceLeveler.BurstStats _burst = _leveler.Burst;
            if (_burst.Samples == 0)
            {
                return;
            }
            GameLog.Info("voice", "voice.level", "speaker", _speaker,
                "seconds", Math.Round(_burst.Samples / (double)Math.Max(1, _codec.SampleRate), 2),
                "peakDb", Db(_burst.Peak), "speechDb", Db(_burst.SpeechRms),
                "clippedPct", Math.Round(100.0 * _burst.Clipped / _burst.Samples, 2),
                "gainDb", Db(_burst.MeanGain),
                "outPeakDb", Db(_burst.OutPeak),
                "limitedPct", Math.Round(100.0 * _burst.Limited / _burst.Samples, 2),
                "roughness", Math.Round(_burst.Roughness, 2));
        }

        // The speaker's cleaning, once per microphone opening: the voice as the microphone gave it (raw*), what the cleaner
        // did at his setting, and how much his leveler raised or lowered it before sending.
        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogOwnClean()
        {
            if (_capture is not OpusMicCodec { Cleaner: { } _cleaner, Leveler: { } _leveler })
            {
                return;
            }
            VoiceCleaner.CleanStats _raw = _cleaner.Burst;
            VoiceLeveler.BurstStats _burst = _leveler.Burst;
            if (_raw.Samples == 0)
            {
                return;
            }
            GameLog.Info("voice", "voice.clean",
                "denoise", _cleaner.Denoising ? _options.NoiseReduction.ToString() : "Off",
                "seconds", Math.Round(_raw.Samples / (double)OpusMicCodec.OpusRate, 2),
                "rawRoughness", Math.Round(_raw.Roughness, 2),
                "rawClippedPct", Math.Round(100.0 * _raw.Clipped / Math.Max(1, _raw.Samples), 2),
                "repairedPct", Math.Round(100.0 * _raw.Repaired / Math.Max(1, _raw.Samples), 2),
                "voiceProb", Math.Round(_raw.Voice, 2), "underflow", _raw.Underflow,
                "speechDb", Db(_burst.SpeechRms), "gainDb", Db(_burst.MeanGain),
                "limitedPct", Math.Round(100.0 * _burst.Limited / Math.Max(1, _burst.Samples), 2));
        }

        // The speaker's side of voice.level, once per thing said: what he sent, as a listener decodes it. Clean
        // here but rough at a listener = damaged on the way; already rough here = his microphone, Windows or Steam's
        // voice settings (playtest 2026-11-28: Wouh's voice arrived as hiss-like distortion, nothing clipped).
        [System.Diagnostics.Conditional(GameLog.Define)]
        private void LogOwnLevel()
        {
            VoiceLeveler.BurstStats _burst = _ownMeter.Burst;
            if (_burst.Samples == 0)
            {
                return;
            }
            GameLog.Info("voice", "voice.own.level",
                "seconds", Math.Round(_burst.Samples / (double)Math.Max(1, _codec.SampleRate), 2),
                "peakDb", Db(_burst.Peak), "speechDb", Db(_burst.SpeechRms),
                "clippedPct", Math.Round(100.0 * _burst.Clipped / _burst.Samples, 2),
                "roughness", Math.Round(_burst.Roughness, 2));
        }

        private static double Db(double _linear) => _linear > 0 ? Math.Round(20.0 * Math.Log10(_linear), 1) : -120.0;

        private void TickPlaybacks()
        {
            foreach (VoicePlayback _playback in _playbacks.Values)
            {
                if (_playback == null)
                {
                    continue;
                }
                bool _wasSpeaking = _playback.IsSpeaking;
                _playback.Tick();
                if (_wasSpeaking && !_playback.IsSpeaking)
                {
                    onSpeakingChanged?.Invoke(_playback.Seat, false);
                    LogLevel(_playback.Seat);
                    if (_levelers.TryGetValue(_playback.Seat, out VoiceLeveler _leveler))
                    {
                        _leveler.ResetBurst(); // also without the logs: the counters start again for each thing said
                    }
                }
                if (_wasSpeaking || _playback.IsSpeaking)
                {
                    ShowVoiceLevel(_playback.Seat, _playback.Level);
                    if (_activity != null)
                    {
                        _activity.SetLevel(_playback.Seat, _playback.Level); // only voices played here: never one's own
                    }
                }
            }
        }

        private void MeasureOwnVoice(byte[] _packet, VoiceCodecId _id)
        {
            IVoiceCodec _decoder = DecoderFor(_id);
            if (_decoder == null)
            {
                return;
            }
            int _decoded = _decoder.Decode(_packet, _packet.Length, _ownPcm, _characterManager.LocalSeatId);
            if (_decoded <= 0)
            {
                return;
            }
            _ownMeter ??= new OwnVoiceMeter(_codec.SampleRate);
            _ownMeter.Add(_ownPcm.GetBuffer(), _decoded);
        }

        private void TickOwnVoice()
        {
            if (_ownMeter == null)
            {
                return;
            }
            float _level = _ownMeter.Advance(Time.unscaledDeltaTime);
            if (!IsTransmitting && _ownMeter.Idle && _ownMeter.Burst.Samples > 0)
            {
                LogOwnLevel();
                _ownMeter.ResetBurst(); // also without the logs: the counters start again for each thing said
            }
            if (_level == 0f && _ownLevel == 0f)
            {
                return;
            }
            _ownLevel = _level;
            ShowVoiceLevel(_characterManager.LocalSeatId, _level);
        }

        // The speaker's avatar may be missing (not spawned yet, left): the level is simply not shown.
        private void ShowVoiceLevel(ulong _seat, float _level)
        {
            PlayerAvatar _avatar = _avatarManager != null ? _avatarManager.GetAvatar(_seat) : null;
            if (_avatar != null)
            {
                _avatar.SetVoiceLevel(_level);
            }
        }
    }
}
