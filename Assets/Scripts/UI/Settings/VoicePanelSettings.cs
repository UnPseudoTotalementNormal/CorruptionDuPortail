using System.Collections.Generic;
using System.IO;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using Localization;
using TMPro;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.UI;
using VoiceSystem;

namespace UI.Settings
{
    /// <summary>
    /// The Vocal menu's microphone lines (mockups micro v1 C4 + T2, v2 V1, bruit-vocal v1 B1 + A2 + N1): « Ma voix » (how
    /// loud the others hear you), « Entrée » (the microphones of this PC, the default one first, a click goes to the next;
    /// Steam's own was dropped: the game records the voice itself to clean it before sending), « Bruit » (how hard your
    /// voice is cleaned of its noise before the others hear it: Réduit by default, a click goes to Supprimé then Gardé)
    /// and « Test » (you hear yourself live, through the same path as your voice in a game: cleaning, compression,
    /// leveler, « Ma voix »).
    /// « Aucun son de ce micro » shows when a microphone of the PC gives nothing for 2 s, even without speaking (a live
    /// one always hisses a little; playtest 2026-11-28: Hat Kid's Steam listened to the closed laptop's array). Lives
    /// on the Test row. It listens only while the Vocal menu is really on screen: enabled AND its panel shown. The pause
    /// menu only fades out (CanvasGroup), its rows stay enabled: listening as long as they were enabled kept the
    /// microphone from the game until the end (playtest 2026-12-19: « the microphone test works, but in game nobody
    /// hears anyone », scenario voice-after-options).
    /// </summary>
    public class VoicePanelSettings : MonoBehaviour
    {
        private const string NoMicLabel = "‹ Aucun micro ›"; // loc
        private const string NoiseKeptLabel = "‹ Gardé ›"; // loc
        private const string NoiseReducedLabel = "‹ Réduit ›"; // loc
        private const string NoiseRemovedLabel = "‹ Supprimé ›"; // loc
        private const string TestLabel = "Tester le micro"; // loc
        private const string StopLabel = "Arrêter le test"; // loc
        private const string DeadLabel = "Aucun son de ce micro"; // loc
        private const float ReadInterval = 0.06f;
        private const float SilentSeconds = 2f;

        [SerializeField] private VoiceOptions _options;
        [SerializeField] private Slider _ownVolumeSlider;
        [SerializeField] private Button _inputButton;
        [SerializeField] private TMP_Text _inputLabel;
        [SerializeField] private Button _noiseButton;
        [SerializeField] private TMP_Text _noiseLabel;
        [SerializeField] private Button _testButton;
        [SerializeField] private TMP_Text _testLabel;
        [Tooltip("The ink line that fills with the voice (pivot on the left, scaled in x).")]
        [SerializeField] private RectTransform _levelFill;
        [Tooltip("The test word and its line, hidden while the dead line shows.")]
        [SerializeField] private GameObject _testGroup;
        [SerializeField] private TMP_Text _deadLabel;

        private OpusMicCodec _pcMic;
        private IVoiceCodec _testCodec;
        private VoicePlayback _playback;
        private VoiceLeveler _leveler;
        private readonly MemoryStream _packet = new();
        private readonly MemoryStream _pcm = new();
        private float _lastReadAt;
        private float _testStartedAt;
        private int _testPackets;
        private bool _dead;
        private bool _started;
        private bool _shown;
        private readonly List<CanvasGroup> _groups = new();

        private void Start()
        {
            Assert.IsNotNull(_options, "VoicePanelSettings._options not wired");
            Assert.IsNotNull(_ownVolumeSlider, "VoicePanelSettings._ownVolumeSlider not wired");
            Assert.IsNotNull(_inputButton, "VoicePanelSettings._inputButton not wired");
            Assert.IsNotNull(_inputLabel, "VoicePanelSettings._inputLabel not wired");
            Assert.IsNotNull(_noiseButton, "VoicePanelSettings._noiseButton not wired");
            Assert.IsNotNull(_noiseLabel, "VoicePanelSettings._noiseLabel not wired");
            Assert.IsNotNull(_testButton, "VoicePanelSettings._testButton not wired");
            Assert.IsNotNull(_testLabel, "VoicePanelSettings._testLabel not wired");
            Assert.IsNotNull(_levelFill, "VoicePanelSettings._levelFill not wired");
            Assert.IsNotNull(_testGroup, "VoicePanelSettings._testGroup not wired");
            Assert.IsNotNull(_deadLabel, "VoicePanelSettings._deadLabel not wired");

            _ownVolumeSlider.SetValueWithoutNotify(_options.OwnVolume);
            _ownVolumeSlider.onValueChanged.AddListener(v => _options.SetOwnVolume(v));
            _inputButton.onClick.AddListener(NextInput);
            _noiseButton.onClick.AddListener(NextNoiseReduction);
            _testButton.onClick.AddListener(ToggleTest);
            _deadLabel.SetLoc(DeadLabel);
            _options.OnChanged += Refresh;
            _started = true;
            OnEnable();
        }

        private void OnDestroy()
        {
            if (_options != null)
            {
                _options.OnChanged -= Refresh;
            }
            StopAll();
        }

        private void OnEnable()
        {
            if (!_started)
            {
                return; // Start does it once wired
            }
            Refresh();
            FollowScreen("enabled");
        }

        private void OnDisable()
        {
            if (_shown)
            {
                _shown = false;
                GameLog.Info("voice", "voice.options.shown", "shown", false, "why", "disabled");
            }
            StopAll();
        }

        // Listen to the microphone only while this menu is on screen: a hidden panel (alpha 0, or no longer interactable as
        // soon as it starts fading out) gives it back to the game at once.
        private void FollowScreen(string _why)
        {
            bool _now = isActiveAndEnabled && IsOnScreen();
            if (_now == _shown)
            {
                return;
            }
            _shown = _now;
            GameLog.Info("voice", "voice.options.shown", "shown", _now, "why", _why);
            if (_now)
            {
                OpenMonitor();
            }
            else
            {
                StopAll();
            }
        }

        private bool IsOnScreen()
        {
            GetComponentsInParent(false, _groups);
            float _alpha = 1f;
            foreach (CanvasGroup _group in _groups)
            {
                if (!_group.enabled)
                {
                    continue;
                }
                _alpha *= _group.alpha;
                if (!_group.interactable)
                {
                    return false;
                }
                if (_group.ignoreParentGroups)
                {
                    break;
                }
            }
            return _alpha > 0.01f;
        }

        private void StopAll()
        {
            StopTest("hidden");
            CloseMonitor();
        }

        // ---- Entrée ----

        private void NextInput()
        {
            // Nothing picked = the PC's default microphone, which FMOD lists first.
            List<string> _devices = OpusMicCodec.DeviceNames();
            if (_devices.Count == 0)
            {
                GameLog.Info("ui", "ui.setting.refused", "name", "voiceInput", "why", "no-microphone");
                return;
            }
            int _index = Mathf.Max(0, _devices.IndexOf(_options.InputDevice));
            string _next = _devices[(_index + 1) % _devices.Count];
            GameLog.Info("ui", "ui.setting", "name", "voiceInput", "value", _next, "devices", _devices.Count);
            bool _wasTesting = _testCodec != null;
            StopTest("input-changed");
            CloseMonitor();
            _options.SetInputDevice(_next);
            OpenMonitor();
            if (_wasTesting)
            {
                StartTest();
            }
        }

        private void Refresh()
        {
            if (_inputLabel == null)
            {
                return;
            }
            List<string> _devices = OpusMicCodec.DeviceNames();
            string _device = _devices.Contains(_options.InputDevice) ? _options.InputDevice
                : _devices.Count > 0 ? _devices[0] : "";
            if (string.IsNullOrEmpty(_device))
            {
                _inputLabel.SetLoc(NoMicLabel);
            }
            else
            {
                _inputLabel.text = $"‹ {_device} ›"; // loc-ok: a device name
            }
            _noiseLabel.SetLoc(_options.NoiseReduction switch
            {
                NoiseReduction.Off => NoiseKeptLabel,
                NoiseReduction.Strong => NoiseRemovedLabel,
                _ => NoiseReducedLabel,
            });
            _ownVolumeSlider.SetValueWithoutNotify(_options.OwnVolume);
            _testLabel.SetLoc(_testCodec != null ? StopLabel : TestLabel);
        }

        // ---- Bruit ----

        // Réduit → Supprimé → Gardé → Réduit (mockups bruit-vocal v1 B1). The microphone reads it on every packet: a test
        // running hears the change at once.
        private void NextNoiseReduction()
        {
            NoiseReduction _next = _options.NoiseReduction switch
            {
                NoiseReduction.Normal => NoiseReduction.Strong,
                NoiseReduction.Strong => NoiseReduction.Off,
                _ => NoiseReduction.Normal,
            };
            GameLog.Info("ui", "ui.setting", "name", "voiceNoise", "value", _next.ToString(), "testing", _testCodec != null);
            _options.SetNoiseReduction(_next);
        }

        // The microphone is listened to while the Vocal menu shows, to say at once when it gives nothing.
        private void OpenMonitor()
        {
            _pcMic ??= new OpusMicCodec(() => _options.InputDevice, OpusMicCodec.OpusRate, () => _options.NoiseReduction);
            _options.SetTestRunning(true); // first: the game keeps the microphone open and must let go of it before
            _pcMic.Recording = true;
            HoldMicrophone();
        }

        private void CloseMonitor()
        {
            if (_pcMic != null)
            {
                _pcMic.Recording = false;
            }
            SetDead(false);
            HoldMicrophone();
        }

        // ---- Test ----

        private void ToggleTest()
        {
            if (_testCodec != null)
            {
                StopTest("button");
            }
            else
            {
                StartTest();
            }
        }

        private void StartTest()
        {
            if (!_shown)
            {
                GameLog.Info("voice", "voice.test.refused", "why", "hidden");
                return;
            }
            OpenMonitor();
            _testCodec = _pcMic;
            HoldMicrophone();
            int _rate = OpusMicCodec.OpusRate;
            _pcMic.SampleRate = _rate;
            _playback = VoicePlayback.Create(ulong.MaxValue, _rate);
            _leveler = new VoiceLeveler(_rate);
            _testStartedAt = Time.unscaledTime;
            _testPackets = 0;
            GameLog.Info("voice", "voice.test.start", "device", _pcMic.OpenedDevice,
                "gain", System.Math.Round(_options.OwnGain, 2), "playback", _playback != null,
                "denoise", _options.NoiseReduction.ToString(), "model", RnNoiseDenoiser.LastError ?? "ok");
            Refresh();
        }

        private void StopTest(string _why)
        {
            if (_testCodec == null)
            {
                return;
            }
            GameLog.Info("voice", "voice.test.stop", "why", _why, "packets", _testPackets,
                "seconds", System.Math.Round(Time.unscaledTime - _testStartedAt, 1), "silent", _dead);
            _testCodec = null;
            _playback?.Dispose();
            _playback = null;
            _leveler = null;
            HoldMicrophone();
            if (_levelFill != null)
            {
                _levelFill.localScale = new Vector3(0f, 1f, 1f);
            }
            Refresh();
        }

        private void Update()
        {
            float _now = Time.unscaledTime;
            if (_now - _lastReadAt >= ReadInterval)
            {
                _lastReadAt = _now;
                FollowScreen("screen");
                ReadMicrophone(_now);
            }
            _playback?.Tick();
            float _level = _playback != null ? _playback.Level : 0f;
            _levelFill.localScale = new Vector3(Mathf.Clamp01(_level), 1f, 1f);
        }

        private void ReadMicrophone(float _now)
        {
            IVoiceCodec _source = _testCodec ?? (_pcMic != null && _pcMic.Recording ? _pcMic : null);
            if (_source == null)
            {
                return;
            }
            _packet.SetLength(0);
            int _read = _source.ReadCaptured(_packet);
            if (_read > 0 && _testCodec != null)
            {
                _testPackets++;
                int _decoded = _testCodec.Decode(_packet.ToArray(), _read, _pcm);
                if (_decoded > 0 && _playback != null)
                {
                    // cleaned by the codec like the voice sent, then a listener's leveler (VoiceChatManager): the test
                    // sounds like what the others hear
                    _leveler.Process(_pcm.GetBuffer(), _decoded);
                    VoiceGain.Apply(_pcm.GetBuffer(), _decoded, _options.OwnGain);
                    _playback.Push(_pcm.GetBuffer(), _decoded);
                }
            }
            if (_source is OpusMicCodec _pc)
            {
                SetDead(_now - _pc.LastSoundAt > SilentSeconds);
            }
        }

        // While this menu listens to a microphone the push-to-talk key stays shut: two captures of one device fight.
        private void HoldMicrophone()
        {
            if (_options != null)
            {
                _options.SetTestRunning(_testCodec != null || (_pcMic != null && _pcMic.Recording));
            }
        }

        private void SetDead(bool _value)
        {
            if (_value == _dead)
            {
                return;
            }
            _dead = _value;
            if (_deadLabel != null) _deadLabel.gameObject.SetActive(_value);
            if (_testGroup != null) _testGroup.SetActive(!_value);
            GameLog.Info("voice", "voice.test.silent", "silent", _value, "device",
                _pcMic != null ? _pcMic.OpenedDevice : null, "testing", _testCodec != null);
        }
    }
}
