#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using Avatars;
using Avatars.Cosmetics;
using GameLogic;
using GameLogic.GameStates;
using UnityEngine;
using VoiceSystem;

namespace Autoplay
{
    /// <summary>
    /// Board task T22 (in-game voice + the talking cat's mouth): probe <c>-autoplay-voice-probe host|client</c>. Every
    /// process swaps Steam Voice for <see cref="SyntheticVoiceCodec"/>, so the voice goes through the real path (push
    /// to talk, server routing, unreliable RPC, decoding, levelling, FMOD playback, mouth) without a microphone. The
    /// named side holds « V » in every day phase (2 s talking, 1 s quiet; held without a break with a recorded voice
    /// or a real microphone). Every process journals what it hears,
    /// every 0.25 s while a cat talks: <c>voice.probe seat=… level=… open=… shown=…</c>, and saves one clean capture
    /// per day (<c>voice-d&lt;day&gt;</c>) one second into a speech.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private VoiceChatManager voiceProbeManager;
        private float voiceProbeNextJournal;
        private float voiceProbeTalkSince = -1f;
        private int voiceProbeCapturedDay = -1;
        private int voiceProbeCloseUps;
        private float voiceProbeNextCloseUp;
        private float voiceProbeNextCardMic;
        private int voiceProbeCardMics;
        // A recorded voice or a real microphone: the key stays held, so any silence heard in the middle of a sentence is a
        // cut made by the game, never by the probe (2026-12-15: the 2 s on / 1 s off was heard as a voice that cuts).
        private bool voiceProbeHoldsKey;

        private void UpdateVoiceProbe(GameState _state)
        {
            if (string.IsNullOrEmpty(options.voiceProbe))
            {
                return;
            }
            if (voiceProbeManager == null)
            {
                voiceProbeManager = FindAnyObjectByType<VoiceChatManager>();
                if (voiceProbeManager == null)
                {
                    return;
                }
                // "<side>-steam": the real Steam Voice and microphone (a two-account Steam run with a voice played into
                // the speaker's microphone), only push to talk is forced.
                bool _steam = options.voiceProbe.EndsWith("-steam", StringComparison.OrdinalIgnoreCase);
                string _wav = ResolveVoiceWav(options.voiceWav);
                string _mic = options.voiceMic;
                if (!string.IsNullOrEmpty(_mic))
                {
                    // The game's real capture of a real (or virtual) microphone; the gate stands for Steam (its rate).
                    voiceProbeManager.UseCodec(new VoiceGateCodec(), VoicePlayback.Create,
                        new OpusMicCodec(() => _mic, VoiceGateCodec.Rate, () => CorruptionDuPortail.Domain.NoiseReduction.Normal));
                    _wav = null;
                }
                else if (_wav != null)
                {
                    // A recorded voice through the game's own microphone chain; the gate stands for Steam (its rate).
                    voiceProbeManager.UseCodec(new VoiceGateCodec(), VoicePlayback.Create,
                        new WavVoiceCodec(_wav, VoiceGateCodec.Rate));
                }
                else if (!_steam)
                {
                    voiceProbeManager.UseCodec(new SyntheticVoiceCodec(), VoicePlayback.Create);
                }
                voiceProbeHoldsKey = (!string.IsNullOrEmpty(_mic) || _wav != null) && !options.voiceKeys;
                Journal.Record("voice.probe.codec", $"side={options.voiceProbe} server={networkManager.IsServer} hold={voiceProbeHoldsKey} codec={(!string.IsNullOrEmpty(_mic) ? "mic" : _wav != null ? "wav" : _steam ? "steam" : "synthetic")}");
                // FMOD's microphones belong to its real output: the side that talks into a real microphone keeps it.
                bool _talksIntoMic = !string.IsNullOrEmpty(_mic)
                    && VoiceProbeTalks();
                if (options.voiceRecord && !_talksIntoMic)
                {
                    RecordFmodOutput();
                }
            }

            bool _talker = VoiceProbeTalks();
            // voice-options: first a look at the Vocal menu of the pause menu, as a player checking his microphone does.
            if (_talker && options.voiceOptions && voiceOptionsVisit == VoiceOptionsVisit.NotYet && _state is LobbyState)
            {
                voiceOptionsVisit = VoiceOptionsVisit.Running;
                StartCoroutine(VisitVocalMenu());
            }
            bool _visiting = options.voiceOptions && voiceOptionsVisit != VoiceOptionsVisit.Done;
            // Day and night: at night the game itself lets only a private channel speak (VoiceRouting.MaySpeak).
            voiceProbeManager.ForceTalk = _talker && _state != null && !_visiting
                && (voiceProbeHoldsKey || Mathf.Repeat(Time.unscaledTime, 3f) < 2f);
            CaptureCardMicAtNight(_state);

            if (Time.unscaledTime < voiceProbeNextJournal)
            {
                return;
            }
            voiceProbeNextJournal = Time.unscaledTime + 0.25f;
            AvatarManager _avatars = FindAnyObjectByType<AvatarManager>();
            if (_avatars == null)
            {
                return;
            }
            bool _anyTalking = false;
            foreach (PlayerAvatar _avatar in _avatars.GetAvatars())
            {
                if (_avatar == null)
                {
                    continue;
                }
                CatTalk _cat = _avatar.GetComponentInChildren<CatTalk>(true);
                bool _shown = _cat != null && _cat.MouthShown;
                if (_avatar.VoiceLevel <= 0f && !_shown)
                {
                    continue;
                }
                _anyTalking = true;
                bool _visible = _cat != null && _cat.GetComponentInChildren<Renderer>() is Renderer _renderer && _renderer.isVisible;
                Journal.Record("voice.probe",
                    $"seat={_avatar.ownerClientId.Value} level={_avatar.VoiceLevel:0.00} " +
                    $"open={(_cat != null ? _cat.Openness : -1f):0.00} shown={_shown} " +
                    $"cat={(_cat == null ? "missing" : _cat.isActiveAndEnabled ? "on" : "off")} visible={_visible}");
                if (_shown && (_visible || (_state is LobbyState && voiceProbeCloseUps < 4)) && voiceProbeCloseUps < 12 && Time.unscaledTime >= voiceProbeNextCloseUp)
                {
                    voiceProbeCloseUps++;
                    voiceProbeNextCloseUp = Time.unscaledTime + 0.6f;
                    SaveMouthCloseUp(_cat, $"voice-close-{voiceProbeCloseUps}-{_state?.GetType().Name}-seat{_avatar.ownerClientId.Value}-open{_cat.Openness:0.00}");
                }
            }

            GameManager _gameManager = CompositionRoot.For(networkManager).GameManager;
            int _dayIndex = _gameManager != null ? _gameManager.currentDay : 0;
            if (!_anyTalking)
            {
                voiceProbeTalkSince = -1f;
                return;
            }
            if (voiceProbeTalkSince < 0f)
            {
                voiceProbeTalkSince = Time.unscaledTime;
            }
            if (voiceProbeCapturedDay != _dayIndex && Time.unscaledTime - voiceProbeTalkSince > 0.7f)
            {
                voiceProbeCapturedDay = _dayIndex;
                StartCoroutine(SaveVoiceProbe($"voice-d{_dayIndex}"));
            }
        }

        // "host", "client" or "both" (two players who talk to each other, each into its microphone).
        private bool VoiceProbeTalks() =>
            options.voiceProbe.StartsWith("both", StringComparison.OrdinalIgnoreCase)
            || options.voiceProbe.StartsWith(networkManager.IsServer ? "host" : "client", StringComparison.OrdinalIgnoreCase);

        private enum VoiceOptionsVisit { NotYet, Running, Done }
        private VoiceOptionsVisit voiceOptionsVisit;

        // Playtest 2026-12-19 (Wouh + Flox, Steam): « the microphone test works, but in game nobody hears anyone ». Each
        // had looked at the Vocal menu of the pause menu. The pause menu, its menu Vocal opened, closed again with Escape;
        // then the talker holds the key as in every voice run: heard.py says whether the others still hear him.
        private IEnumerator VisitVocalMenu()
        {
            PanelComponent _panel = null;
            foreach (PanelComponent _p in FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (_p.name == "PausePanel") _panel = _p;
            }
            Transform _vocal = _panel != null ? FindInPause(_panel.transform, "TabVocal") : null;
            UnityEngine.UI.Button _word = _vocal != null ? _vocal.GetComponent<UnityEngine.UI.Button>() : null;
            if (_word == null)
            {
                Journal.Record("voice.options", $"ok=False reason={(_panel == null ? "no-pause-panel" : "no-vocal-word")}");
                voiceOptionsVisit = VoiceOptionsVisit.Done;
                yield break;
            }
            _panel.OpenPanel();
            yield return new WaitForSecondsRealtime(1f);
            _word.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1f);
            // « Tester le micro » 2 s then stopped, as Wouh and Flox did (they heard themselves: « le test micro marche »).
            UI.Settings.VoicePanelSettings _settings = _panel.GetComponentInChildren<UI.Settings.VoicePanelSettings>(false);
            var _testField = typeof(UI.Settings.VoicePanelSettings).GetField("_testButton",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            UnityEngine.UI.Button _test = _settings != null ? _testField?.GetValue(_settings) as UnityEngine.UI.Button : null;
            if (_test != null)
            {
                _test.onClick.Invoke();
                yield return new WaitForSecondsRealtime(2f);
                _test.onClick.Invoke();
            }
            Journal.Record("voice.options", $"step=test ran={_test != null}");
            yield return new WaitForSecondsRealtime(1f);
            VoiceOptions _voice = Resources.FindObjectsOfTypeAll<VoiceOptions>().Length > 0
                ? Resources.FindObjectsOfTypeAll<VoiceOptions>()[0] : null;
            Journal.Record("voice.options", $"step=vocal-shown testRunning={_voice != null && _voice.TestRunning}");
            _panel.ClosePanel();
            yield return new WaitForSecondsRealtime(1.5f);
            // The pause menu is gone from the screen: its Vocal menu must have let go of the microphone.
            Journal.Record("voice.options", $"ok=True step=pause-closed testRunning={_voice != null && _voice.TestRunning}");
            voiceOptionsVisit = VoiceOptionsVisit.Done;
        }

        // A camera of the same settings as the game's, a short way in front of the talking mouth, rendered off screen:
        // proves the mouth is drawn on the muzzle in the real build (renderer, material, depth), whatever the view.
        private void SaveMouthCloseUp(CatTalk _cat, string _name)
        {
            Camera _main = Camera.main;
            Transform _mouth = _cat.Mouth;
            if (_main == null || _mouth == null)
            {
                return;
            }
            var _go = new GameObject("VoiceProbeCloseUp");
            var _camera = _go.AddComponent<Camera>();
            _camera.CopyFrom(_main);
            _camera.fieldOfView = 30f;
            // The head's size sets the distance: the whole face fits the shot at any avatar size.
            float _unit = 1f;
            foreach (Renderer _part in _cat.GetComponentsInChildren<Renderer>())
            {
                if (_part.name == "Head")
                {
                    _unit = Mathf.Max(_part.bounds.extents.y, 0.01f) * 0.25f;
                }
            }
            Vector3 _aim = _mouth.position + _mouth.up * _unit;
            _go.transform.position = _aim + _mouth.forward * _unit * 12f;
            _go.transform.LookAt(_aim);
            _camera.nearClipPlane = _unit * 0.5f;
            var _target = new RenderTexture(640, 640, 24);
            _camera.targetTexture = _target;
            _camera.Render();
            RenderTexture _previous = RenderTexture.active;
            RenderTexture.active = _target;
            var _shot = new Texture2D(640, 640, TextureFormat.RGB24, false);
            _shot.ReadPixels(new Rect(0, 0, 640, 640), 0, 0);
            _shot.Apply();
            RenderTexture.active = _previous;
            try
            {
                File.WriteAllBytes(Path.Combine(Journal.OutputDirectory, _name + ".jpg"), _shot.EncodeToJPG(85));
                Journal.Record("voice.closeup", $"{_name} mouthLossy={_mouth.lossyScale.x:0.000}");
            }
            catch (Exception _exception)
            {
                Journal.Record("voice.closeup", $"{_name} error={_exception.Message}");
            }
            _camera.targetTexture = null;
            Destroy(_shot);
            Destroy(_target);
            Destroy(_go);
        }

        // Mockups logo-micro v1 N1: at night the microphone shows after the pseudo of a heard anomaly's card.
        private void CaptureCardMicAtNight(GameState _state)
        {
            if (_state is not AwakeningState || Time.unscaledTime < voiceProbeNextCardMic)
            {
                return;
            }
            foreach (Board.CardComponents.CardMicCue _cue in FindObjectsByType<Board.CardComponents.CardMicCue>(FindObjectsSortMode.None))
            {
                if (_cue == null || !_cue.MicShown)
                {
                    continue;
                }
                voiceProbeNextCardMic = Time.unscaledTime + 2f;
                voiceProbeCardMics++;
                Journal.Record("voice.mic.card", $"seat={_cue.Seat} n={voiceProbeCardMics} {_cue.SidesShown}");
                if (voiceProbeCardMics <= 6)
                {
                    StartCoroutine(SaveVoiceProbe($"voice-night-card-{voiceProbeCardMics}"));
                }
                return;
            }
        }

        private static string ResolveVoiceWav(string _path)
        {
            if (string.IsNullOrEmpty(_path))
            {
                return null;
            }
            if (File.Exists(_path))
            {
                return Path.GetFullPath(_path);
            }
            // Builds/Autoplay/<game>_Data, or Assets in the editor: walk up to the project's root.
            for (DirectoryInfo _dir = new DirectoryInfo(Application.dataPath); _dir != null; _dir = _dir.Parent)
            {
                string _candidate = Path.Combine(_dir.FullName, _path);
                if (File.Exists(_candidate))
                {
                    return _candidate;
                }
            }
            return null;
        }

        // The mixer's output goes to fmodoutput.wav (FMOD's wav writer names it, in the working directory) instead of the
        // speakers: exactly what this player would hear, and nothing comes out of the PC.
        private void RecordFmodOutput()
        {
            string _previous = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(Journal.OutputDirectory);
                FMOD.RESULT _result = FMODUnity.RuntimeManager.CoreSystem.setOutput(FMOD.OUTPUTTYPE.WAVWRITER);
                FMODUnity.RuntimeManager.CoreSystem.getSoftwareFormat(out int _rate, out FMOD.SPEAKERMODE _mode, out _);
                Journal.Record("voice.record", $"result={_result} rate={_rate} mode={_mode} clock={MixerClock()} file={Path.Combine(Journal.OutputDirectory, "fmodoutput.wav")}");
            }
            catch (Exception _exception)
            {
                Journal.Record("voice.record", $"error={_exception.Message}");
            }
            finally
            {
                Directory.SetCurrentDirectory(_previous);
            }
        }

        private IEnumerator SaveVoiceProbe(string _name)
        {
            Journal.Record("voice.capture", _name);
            yield return SaveClean(_name);
        }
    }

    /// <summary>
    /// A stand-in for Steam Voice (autoplay only): each read while recording is a 4-byte packet, each decode 60 ms of
    /// a voiced vowel (140 Hz and its harmonics, four syllables a second) at a normal speaking level.
    /// </summary>
    internal sealed class SyntheticVoiceCodec : IVoiceCodec
    {
        private const int Rate = 24000;
        private const int SamplesPerPacket = Rate * 60 / 1000;
        private ushort _counter;
        private double _phase;
        private double _time;

        public bool IsAvailable => true;
        public int SampleRate => Rate;
        public bool Recording { get; set; }

        public int ReadCaptured(MemoryStream into)
        {
            if (!Recording)
            {
                return 0;
            }
            _counter++;
            into.WriteByte(0xC7);
            into.WriteByte((byte)(_counter & 0xFF));
            into.WriteByte((byte)(_counter >> 8));
            into.WriteByte(0x7F);
            return 4;
        }

        public int Decode(byte[] compressed, int length, MemoryStream pcm, ulong stream = 0)
        {
            pcm.SetLength(0);
            if (length != 4 || compressed[0] != 0xC7)
            {
                return 0;
            }
            for (int i = 0; i < SamplesPerPacket; i++)
            {
                double _syllable = Math.Max(0, Math.Sin(2 * Math.PI * 4 * _time));
                double _s = 0.12 * _syllable * (Math.Sin(_phase) + 0.5 * Math.Sin(2 * _phase) + 0.3 * Math.Sin(3 * _phase));
                short _v = (short)Math.Round(Math.Clamp(_s, -1, 1) * 32767);
                pcm.WriteByte((byte)(_v & 0xFF));
                pcm.WriteByte((byte)((_v >> 8) & 0xFF));
                _phase += 2 * Math.PI * 140 / Rate;
                _time += 1.0 / Rate;
            }
            return SamplesPerPacket * 2;
        }
    }

    /// <summary>Stands for Steam in a build without it (autoplay only): opens the voice and gives the playback rate.</summary>
    internal sealed class VoiceGateCodec : IVoiceCodec
    {
        public const int Rate = 48000; // Facepunch's SteamUser.SampleRate
        public bool IsAvailable => true;
        public int SampleRate => Rate;
        public bool Recording { get; set; }
        public int ReadCaptured(MemoryStream into) => 0;
        public int Decode(byte[] compressed, int length, MemoryStream pcm, ulong stream = 0) => 0;
    }

    /// <summary>
    /// A recorded voice in place of the microphone (autoplay only): the WAV is handed to the game's own
    /// <see cref="OpusMicCodec"/> at the pace of the clock, as FMOD's recording would, so the voice is cleaned, limited,
    /// compressed and decoded by the code of a real game. The file loops; it only advances while the microphone is open.
    /// </summary>
    internal sealed class WavVoiceCodec : IVoiceCodec, IVoiceConcealer
    {
        private readonly OpusMicCodec _mic;
        private readonly short[] _samples;
        private readonly int _channels;
        private readonly int _rate;
        private int _position;
        private float _fedUntil;
        private bool _recording;

        public WavVoiceCodec(string _path, int _outputRate)
        {
            _mic = new OpusMicCodec(() => null, _outputRate, () => CorruptionDuPortail.Domain.NoiseReduction.Normal);
            byte[] _file = File.ReadAllBytes(_path);
            int p = 12;
            _channels = 1;
            _rate = 48000;
            _samples = Array.Empty<short>();
            while (p + 8 <= _file.Length)
            {
                string _id = System.Text.Encoding.ASCII.GetString(_file, p, 4);
                int _size = BitConverter.ToInt32(_file, p + 4);
                if (_id == "fmt ")
                {
                    _channels = BitConverter.ToInt16(_file, p + 10);
                    _rate = BitConverter.ToInt32(_file, p + 12);
                }
                else if (_id == "data")
                {
                    _size = Math.Min(_size, _file.Length - p - 8);
                    _samples = new short[_size / 2];
                    Buffer.BlockCopy(_file, p + 8, _samples, 0, _samples.Length * 2);
                    break;
                }
                p += 8 + _size + (_size & 1);
            }
        }

        public bool IsAvailable => true;
        public int SampleRate => _mic.SampleRate;

        public bool Recording
        {
            get => _recording;
            set
            {
                if (value && !_recording)
                {
                    _mic.StartEncoderForTests(RnNoiseDenoiser.Create()); // a fresh chain, as opening the microphone does
                    _fedUntil = Time.unscaledTime;
                }
                _recording = value;
            }
        }

        public int ReadCaptured(MemoryStream into)
        {
            int _frames = _samples.Length / _channels;
            if (!_recording || _frames < 2)
            {
                return 0;
            }
            int _due = Math.Min((int)((Time.unscaledTime - _fedUntil) * _rate), _rate / 2);
            if (_due >= 2)
            {
                _fedUntil += _due / (float)_rate;
                var _raw = new short[_due * _channels];
                for (int i = 0; i < _due; i++)
                {
                    for (int c = 0; c < _channels; c++)
                    {
                        _raw[i * _channels + c] = _samples[_position * _channels + c];
                    }
                    _position = (_position + 1) % _frames;
                }
                _mic.Feed(_raw, _channels, _rate);
            }
            return _mic.EncodePending(into);
        }

        public int Decode(byte[] compressed, int length, MemoryStream pcm, ulong stream = 0) =>
            _mic.Decode(compressed, length, pcm, stream);

        public int UnitsIn(byte[] packet) => _mic.UnitsIn(packet);

        public int Conceal(int units, MemoryStream pcm, ulong stream = 0) => _mic.Conceal(units, pcm, stream);
    }
}
#endif
