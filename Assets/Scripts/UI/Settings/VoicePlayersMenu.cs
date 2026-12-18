using System.Collections.Generic;
using Characters;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using Network;
using Network.Player;
using TMPro;
using UI.KeyHints;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using VoiceSystem;

namespace UI.Settings
{
    /// <summary>
    /// « Voix par joueur » (mockups reglages-vocal v1 P3 + R2, v2 S1 + B1 + L1): a row of the Vocal menu, under « Voix des
    /// autres », opens a page in place of Vocal's rows, the menus' words staying on top. The page lists the other players
    /// there, one slider each from muted to twice as loud (the paw catches on normal, in the middle), and scrolls when
    /// they do not all fit. « Retour », Escape or a click on a menu's word goes back. The row is there only when another
    /// player is (lobby or game), never in the main menu; reopening the options shows Vocal, not the page.
    /// A volume changes only what this player hears, on top of « Voix des autres », and is kept by account
    /// (<see cref="VoiceOptions.PlayerVolume"/>). Simulated players have no voice and are not listed.
    /// </summary>
    public class VoicePlayersMenu : MonoBehaviour
    {
        private const string VocalTab = "vocal";
        private const float RosterCheckSeconds = 0.5f;
        private const ulong FirstSimulatedId = 100;

        [SerializeField] private VoiceOptions _options;
        [SerializeField] private OptionsTabs _tabs;
        [Tooltip("The row of the Vocal menu that opens the page.")]
        [SerializeField] private GameObject _openRow;
        [SerializeField] private Button _openButton;
        [Tooltip("The page shown in place of Vocal's rows.")]
        [SerializeField] private GameObject _page;
        [SerializeField] private Button _backButton;
        [SerializeField] private ScrollRect _scroll;
        [Tooltip("One player's row (a name and a slider), kept inactive under the list; copied for each player.")]
        [SerializeField] private GameObject _rowTemplate;

        private struct Listed
        {
            public ulong seat;
            public string key;
            public string pseudo;
        }

        private readonly List<Listed> _others = new();
        private readonly List<GameObject> _rows = new();
        private readonly List<Slider> _sliders = new();
        private bool _open;
        private bool _openedInPause;
        private bool _started;
        private float _nextRosterCheckAt;
        private string _signature = "";

        private void Start()
        {
            Assert.IsNotNull(_options, "VoicePlayersMenu._options not wired");
            Assert.IsNotNull(_tabs, "VoicePlayersMenu._tabs not wired");
            Assert.IsNotNull(_openRow, "VoicePlayersMenu._openRow not wired");
            Assert.IsNotNull(_openButton, "VoicePlayersMenu._openButton not wired");
            Assert.IsNotNull(_page, "VoicePlayersMenu._page not wired");
            Assert.IsNotNull(_backButton, "VoicePlayersMenu._backButton not wired");
            Assert.IsNotNull(_scroll, "VoicePlayersMenu._scroll not wired");
            Assert.IsNotNull(_rowTemplate, "VoicePlayersMenu._rowTemplate not wired");

            _openButton.onClick.AddListener(Open);
            _backButton.onClick.AddListener(Back);
            _started = true;
            OnEnable();
        }

        private void OnEnable()
        {
            if (!_started)
            {
                return; // Start does it once wired
            }
            _tabs.TabClicked += OnTabClicked;
            _tabs.Applied += ShowOpenRow;
            _options.OnChanged += ShowVolumes;
            _page.SetActive(false);
            ReadRoster();
            ShowOpenRow();
        }

        private void OnDisable()
        {
            if (!_started)
            {
                return;
            }
            _tabs.TabClicked -= OnTabClicked;
            _tabs.Applied -= ShowOpenRow;
            _options.OnChanged -= ShowVolumes;
            if (_open)
            {
                // The options are hidden: the tabs show Vocal's rows again when they come back.
                GameLog.Info("ui", "ui.voice.players.close", "why", "options-hidden");
                _open = false;
                _page.SetActive(false);
                PauseMenuInput.OptionsPageOpen = false;
            }
        }

        private void Update()
        {
            if (_open && _openedInPause && !PauseMenuInput.GamePaused)
            {
                Close("pause-closed");
            }
            else if (_open && Keyboard.current != null && Keyboard.current[Key.Escape].wasPressedThisFrame)
            {
                Close("escape");
            }
            if (Time.unscaledTime < _nextRosterCheckAt)
            {
                return;
            }
            // Polled: the roster is a network object that spawns and goes with the session, long after this panel.
            _nextRosterCheckAt = Time.unscaledTime + RosterCheckSeconds;
            if (ReadRoster())
            {
                ShowOpenRow();
                if (_open)
                {
                    if (_others.Count == 0)
                    {
                        Close("alone");
                    }
                    else
                    {
                        BuildRows();
                    }
                }
            }
        }

        // After Update: the pause menu reads this frame's Escape with the page still counted open.
        private void LateUpdate() => PauseMenuInput.OptionsPageOpen = _open;

        // ---- the row in Vocal ----

        // The tabs show every row of the menu they open: this one hides again when nobody else is there.
        private void ShowOpenRow()
        {
            bool _vocal = _tabs.OpenName == VocalTab;
            if (_open && !_vocal)
            {
                Close("menu-left");
            }
            if (_open)
            {
                SetVocalRows(false);
                return;
            }
            _openRow.SetActive(_vocal && _others.Count > 0);
        }

        private void OnTabClicked(string _menu)
        {
            if (_open)
            {
                Close(_menu == VocalTab ? "menu-word" : "menu-left");
            }
        }

        private void Open()
        {
            ReadRoster();
            if (_others.Count == 0)
            {
                GameLog.Info("ui", "ui.voice.players.refused", "why", "alone");
                ShowOpenRow();
                return;
            }
            _open = true;
            _openedInPause = PauseMenuInput.GamePaused;
            SetVocalRows(false);
            _page.SetActive(true);
            BuildRows();
            _scroll.verticalNormalizedPosition = 1f;
            GameLog.Info("ui", "ui.voice.players.open", "players", _others.Count, "changed", ChangedCount());
        }

        private void Back() => Close("back");

        private void Close(string _why)
        {
            if (!_open)
            {
                return;
            }
            GameLog.Info("ui", "ui.voice.players.close", "why", _why, "players", _others.Count, "changed", ChangedCount());
            _open = false;
            _page.SetActive(false);
            if (_tabs.OpenName == VocalTab)
            {
                SetVocalRows(true);
            }
            ShowOpenRow();
        }

        private void SetVocalRows(bool _shown)
        {
            foreach (GameObject _row in _tabs.RowsOf(VocalTab))
            {
                if (_row != null && _row != _openRow)
                {
                    _row.SetActive(_shown);
                }
            }
            _openRow.SetActive(_shown && _others.Count > 0);
        }

        // ---- the players ----

        // Returns true when the list of the other players changed.
        private bool ReadRoster()
        {
            _others.Clear();
            LobbyPlayerInfoHolder _holder = LobbyPlayerInfoHolder.instance;
            if (_holder != null && _holder.IsSpawned)
            {
                CharacterManager _characters = CharacterManager.instance;
                // The seat of this connection, as the voice names its speakers: not the seat a debug possession plays.
                ulong _me = _characters != null && _characters.IsSpawned ? _characters.LocalSeatId
                    : _holder.NetworkManager.LocalClientId;
                foreach (PlayerInfo _info in _holder.playerInfos)
                {
                    if (_info.playerClientId == _me || _info.playerClientId >= FirstSimulatedId || _info.hasLeft)
                    {
                        continue;
                    }
                    string _pseudo = _info.playerName.ToString();
                    _others.Add(new Listed
                    {
                        seat = _info.playerClientId,
                        key = VoicePlayerVolumes.KeyOf(_info.playerSteamId, _pseudo),
                        pseudo = _pseudo,
                    });
                }
            }
            var _text = new System.Text.StringBuilder();
            foreach (Listed _other in _others)
            {
                _text.Append(_other.seat).Append('|').Append(_other.key).Append('|').Append(_other.pseudo).Append('\n');
            }
            string _new = _text.ToString();
            if (_new == _signature)
            {
                return false;
            }
            _signature = _new;
            return true;
        }

        private void BuildRows()
        {
            foreach (GameObject _row in _rows)
            {
                Destroy(_row);
            }
            _rows.Clear();
            _sliders.Clear();
            foreach (Listed _other in _others)
            {
                Listed _player = _other;
                GameObject _row = Instantiate(_rowTemplate, _rowTemplate.transform.parent);
                _row.name = "Player " + _player.seat;
                _row.SetActive(true);
                _row.GetComponentInChildren<TMP_Text>(true).text = _player.pseudo; // loc-ok: a pseudo
                Slider _slider = _row.GetComponentInChildren<Slider>(true);
                _slider.minValue = 0f;
                _slider.maxValue = VoicePlayerVolumes.Max;
                _slider.SetValueWithoutNotify(_options.PlayerVolume(_player.key));
                _slider.onValueChanged.AddListener(_value => OnSlider(_slider, _player, _value));
                // Logged when the paw is let go, not on every step of the drag.
                EventTrigger _trigger = _slider.gameObject.GetComponent<EventTrigger>() ?? _slider.gameObject.AddComponent<EventTrigger>();
                var _released = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
                _released.callback.AddListener(_ => GameLog.Info("ui", "ui.setting", "name", "voicePlayer", "seat", _player.seat,
                    "value", System.Math.Round(_options.PlayerVolume(_player.key), 2), "account", _player.key.StartsWith("steam:")));
                _trigger.triggers.Add(_released);
                _rows.Add(_row);
                _sliders.Add(_slider);
            }
        }

        private void OnSlider(Slider _slider, Listed _player, float _value)
        {
            float _snapped = VoicePlayerVolumes.Snap(_value);
            if (!Mathf.Approximately(_snapped, _value))
            {
                _slider.SetValueWithoutNotify(_snapped); // the paw catches on the normal volume
            }
            _options.SetPlayerVolume(_player.key, _snapped);
        }

        // The other audio panel, or this one, changed a volume: keep the sliders in sync.
        private void ShowVolumes()
        {
            if (!_open)
            {
                return;
            }
            for (int i = 0; i < _sliders.Count && i < _others.Count; i++)
            {
                if (_sliders[i] != null)
                {
                    _sliders[i].SetValueWithoutNotify(_options.PlayerVolume(_others[i].key));
                }
            }
        }

        private int ChangedCount()
        {
            int _count = 0;
            foreach (Listed _other in _others)
            {
                if (!Mathf.Approximately(_options.PlayerVolume(_other.key), VoicePlayerVolumes.Normal))
                {
                    _count++;
                }
            }
            return _count;
        }
    }
}
