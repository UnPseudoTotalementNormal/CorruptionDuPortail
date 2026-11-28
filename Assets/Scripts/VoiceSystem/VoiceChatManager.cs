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
    /// In-game voice between the players (board task T22), carried by Steam Voice. Hold the push-to-talk key to speak,
    /// or keep the microphone open (<see cref="VoiceOptions"/>); a soft click marks it opening and closing (mockups
    /// vocal v1, B3: nothing on screen).
    /// Each client compresses its microphone with Steam and sends the packets to the server, unreliable; the server
    /// picks the listeners (<see cref="VoiceRouting"/>: everyone by day, at night only the players sharing a private
    /// chat channel, i.e. the anomalies together and the messager with his correspondent) and forwards the packets to
    /// them only, so no client ever receives a voice it must not hear. Each listener decodes with Steam and plays one
    /// FMOD voice per speaker (<see cref="VoicePlayback"/>) and hands its level to the speaker's avatar, whose cat opens
    /// its mouth with it (mockups vocal v2: W3, R1, M1; local to each listener). Without Steam (Relay build) everything stays idle.
    /// Lives on the ChatManager object of GameScene (lane A: the managers below are wired in the scene).
    /// </summary>
    public class VoiceChatManager : NetworkBehaviour
    {
        // Under one unreliable datagram (UTP / Steam relay ~1200 bytes of payload after headers).
        public const int MaxPacketBytes = 1000;
        private const float SendInterval = 0.06f;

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

        private IGameStateQuery Query => _gameManager;

        // Steam Voice: the default microphone (Steam's own) and the gate of the whole voice (Steam build only).
        private IVoiceCodec _codec;
        // A microphone of this PC picked in the options (mockups micro v1 C4), and the decoder of the others' ones.
        private IVoiceCodec _opus;
        // The codec whose microphone is open now (or still handing out its tail).
        private IVoiceCodec _capture;
        private Func<ulong, int, VoicePlayback> _createPlayback = VoicePlayback.Create;
        private readonly MemoryStream _captured = new();
        private readonly MemoryStream _pcm = new();
        private float _lastReadAt = float.NegativeInfinity;
        private ushort _nextSequence;

        private readonly Dictionary<ulong, VoicePlayback> _playbacks = new();

        // The speaker's own cat: his voice is never played back to him (OwnVoiceMeter).
        private readonly MemoryStream _ownPcm = new();
        private OwnVoiceMeter _ownMeter;
        private float _ownLevel;
        private readonly Dictionary<ulong, VoiceLeveler> _levelers = new();
        // Each speaker's voice cleaned of its noise before the leveler (VoiceCleaner, RNNoise), and its float samples.
        private readonly Dictionary<ulong, VoiceCleaner> _cleaners = new();
        private double[] _clean = Array.Empty<double>();
        private NoiseReduction _logNoiseReduction = (NoiseReduction)(-1);
        private readonly Dictionary<ulong, ushort> _lastSequence = new();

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
            _opus ??= new OpusMicCodec(() => _options.InputDevice);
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

        /// <summary>Tests: replaces Steam Voice, the PC microphone codec (null = none) and the FMOD output.</summary>
        internal void UseCodec(IVoiceCodec _testCodec, Func<ulong, int, VoicePlayback> _testPlayback, IVoiceCodec _testPcCodec = null)
        {
            _codec = _testCodec;
            _opus = _testPcCodec;
            _createPlayback = _testPlayback;
        }

        // Steam's microphone unless a microphone of this PC is picked in the options.
        private IVoiceCodec WantedCapture =>
            _opus != null && !string.IsNullOrEmpty(_options.InputDevice) ? _opus : _codec;

        private VoiceCodecId IdOf(IVoiceCodec _c) => _c != null && _c == _opus ? VoiceCodecId.Opus : VoiceCodecId.Steam;

        private IVoiceCodec CodecOf(VoiceCodecId _id) => _id == VoiceCodecId.Opus ? _opus : _codec;

        public override void OnNetworkDespawn()
        {
            SetTransmitting(false);
            foreach (VoicePlayback _playback in _playbacks.Values)
            {
                if (_playback != null)
                {
                    ShowVoiceLevel(_playback.Seat, 0f);
                }
                _playback?.Dispose(); // null = FMOD failed for that speaker
            }
            _playbacks.Clear();
            _levelers.Clear();
            foreach (VoiceCleaner _cleaner in _cleaners.Values)
            {
                _cleaner.Dispose();
            }
            _cleaners.Clear();
            _ownMeter = null;
            _ownLevel = 0f;
            _lastSequence.Clear();
            _logLastListeners.Clear();
            _logDecodeCounts.Clear();
            _logNoPlaybackSpeakers.Clear();
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            LogAvailabilityEdge();
            if (!IsSpawned || _codec == null || !_codec.IsAvailable)
            {
                return;
            }

            SetTransmitting(WantsToTransmit());
            Capture();
            TickPlaybacks();
            TickOwnVoice();
        }

        // ---- Sending ----

        private bool WantsToTransmit()
        {
            if (_options.TestRunning)
            {
                return false; // the options' microphone test holds the microphone
            }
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
                    _capture = WantedCapture;
                    _capture.Recording = true;
                    LogCapture();
                }
                else if (_capture != null)
                {
                    _capture.Recording = false;
                }
            }
            if (IsSpawned)
            {
                (_transmitting ? _micOpenSound : _micCloseSound).TryPlayOneShot();
            }
            onTransmittingChanged?.Invoke(_transmitting);
        }

        // One read = one packet: Steam hands out everything captured since the last read as a single packet, and two
        // packets glued together no longer decode (playtest 2026-10-31: every voice failed to decode when the reads of
        // several frames were sent as one). Steam keeps handing out the tail of the voice for a moment after the key is
        // released: reading goes on until it is empty.
        private void Capture()
        {
            if (Time.unscaledTime - _lastReadAt < SendInterval)
            {
                return;
            }
            _lastReadAt = Time.unscaledTime;

            IVoiceCodec _source = _capture ?? _codec; // Steam's until a microphone was opened
            _captured.SetLength(0);
            int _read = _source.ReadCaptured(_captured);
            if (_read <= 0)
            {
                return;
            }
            if (_read > MaxPacketBytes)
            {
                // Steam's packets cannot be cut: a long hitch captured more than one datagram holds.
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
        internal void SendVoice(byte[] _packet, VoiceCodecId _id = VoiceCodecId.Steam) =>
            SendVoiceServerRpc(_packet, _nextSequence++, (byte)_id, VoiceGain.ToByte(_options.OwnGain));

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
            IVoiceCodec _decoder = DecoderFor((VoiceCodecId)_codecId);
            if (_decoder == null)
            {
                return;
            }

            VoicePlayback _playback = PlaybackOf(_speaker);
            // A late packet is dropped; after a silence anything goes (the speaker may have rejoined, counting from 0).
            if (_playback != null && _playback.IsSpeaking && _lastSequence.TryGetValue(_speaker, out ushort _last)
                && !VoiceRouting.IsNewerSequence(_sequence, _last))
            {
                return;
            }
            _lastSequence[_speaker] = _sequence;

            int _decoded = _decoder.Decode(_voice, _voice.Length, _pcm, _speaker);
            LogReceiveEdge(_speaker, _voice.Length, _decoded, _playback != null);
            if (_decoded <= 0 || _playback == null)
            {
                return;
            }
            // Cleaned of its noise and clipped peaks (playtest 2026-11-28: a voice arriving as hiss), then every microphone
            // comes out at the same level, never clipped (playtest 2026-11-14: « hyper saturé »).
            int _samples = _decoded / 2;
            if (_clean.Length < _samples)
            {
                _clean = new double[_samples];
            }
            VoiceCleaner _cleaner = CleanerOf(_speaker);
            _cleaner.Strength = _options.NoiseReduction;
            _cleaner.Process(_pcm.GetBuffer(), _decoded, _clean);
            LevelerOf(_speaker).Process(_clean, _samples, _pcm.GetBuffer());
            VoiceGain.Apply(_pcm.GetBuffer(), _decoded, VoiceGain.FromByte(_gain)); // the speaker's « Ma voix »
            bool _wasSpeaking = _playback.IsSpeaking;
            _playback.Push(_pcm.GetBuffer(), _decoded);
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
                _playback?.SetVolume(_options.Volume);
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

        private VoiceCleaner CleanerOf(ulong _speaker)
        {
            if (!_cleaners.TryGetValue(_speaker, out VoiceCleaner _cleaner))
            {
                RnNoiseDenoiser _model = RnNoiseDenoiser.Create();
                if (_model == null)
                {
                    // No noise model on this PC: the voice still gets its clipped peaks rebuilt and its rumble cut.
                    GameLog.Warn("voice", "voice.denoise.unavailable", "speaker", _speaker, "error", RnNoiseDenoiser.LastError);
                }
                _cleaner = new VoiceCleaner(_codec.SampleRate, _model);
                _cleaners[_speaker] = _cleaner;
            }
            return _cleaner;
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

        // A voice option changed: the others' volume, or the microphone picked while it is open (swapped at once).
        private void OnOptionsChanged()
        {
            if (IsTransmitting && _capture != null && _capture != WantedCapture && _codec != null && _codec.IsAvailable)
            {
                _capture.Recording = false;
                _capture = WantedCapture;
                _capture.Recording = true;
                LogCapture();
            }
            ApplyVolume();
            LogNoiseReduction();
        }

        private void ApplyVolume()
        {
            foreach (VoicePlayback _playback in _playbacks.Values)
            {
                _playback?.SetVolume(_options.Volume);
            }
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
            // What this press sent: no packet = Steam captured nothing (muted / wrong input device in Steam).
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
            // As it arrived (raw*), what the cleaner did, then the leveler's measures, taken after the cleaning.
            _cleaners.TryGetValue(_speaker, out VoiceCleaner _cleaner);
            VoiceCleaner.CleanStats _raw = _cleaner != null ? _cleaner.Burst : default;
            GameLog.Info("voice", "voice.clean", "speaker", _speaker,
                "denoise", _cleaner != null && _cleaner.Denoising ? _options.NoiseReduction.ToString() : "Off",
                "rawRoughness", Math.Round(_raw.Roughness, 2),
                "rawClippedPct", Math.Round(100.0 * _raw.Clipped / Math.Max(1, _raw.Samples), 2),
                "repairedPct", Math.Round(100.0 * _raw.Repaired / Math.Max(1, _raw.Samples), 2),
                "voiceProb", Math.Round(_raw.Voice, 2), "underflow", _raw.Underflow);
            GameLog.Info("voice", "voice.level", "speaker", _speaker,
                "seconds", Math.Round(_burst.Samples / (double)Math.Max(1, _codec.SampleRate), 2),
                "peakDb", Db(_burst.Peak), "speechDb", Db(_burst.SpeechRms),
                "clippedPct", Math.Round(100.0 * _burst.Clipped / _burst.Samples, 2),
                "gainDb", Db(_burst.MeanGain),
                "outPeakDb", Db(_burst.OutPeak),
                "limitedPct", Math.Round(100.0 * _burst.Limited / _burst.Samples, 2),
                "roughness", Math.Round(_burst.Roughness, 2));
        }

        // The speaker's side of voice.level, once per thing said: what Steam encoded from his own microphone. Clean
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
                    if (_cleaners.TryGetValue(_playback.Seat, out VoiceCleaner _cleaner))
                    {
                        _cleaner.ResetBurst();
                        _cleaner.Flush();
                    }
                }
                if (_wasSpeaking || _playback.IsSpeaking)
                {
                    ShowVoiceLevel(_playback.Seat, _playback.Level);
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
