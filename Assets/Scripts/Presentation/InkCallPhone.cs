using System.Collections.Generic;
using AudioSystem;
using Board.UI;
using Board.UI.PowerBar;
using Characters;
using Characters.Powers;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using Extensions;
using FMODUnity;
using GameLogic;
using GameLogic.GameStates;
using TooltipSystem;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using VoiceSystem;

namespace Presentation
{
    /// <summary>
    /// The Messager's calls on this player's screen (Wouh, 2026-12-25; maquettes messager-appel v1 to v3). At night, the phone
    /// comes out from under the small table when somebody calls this player, or as soon as the night falls when he is the one
    /// who can call (his power object stands there instead of the bar, P1). It rings; a click picks it up (R1); the handset
    /// then lies beside it until the morning and the cord runs to the other player's card (L1). By day there is nothing (J0).
    /// Local presentation only: <see cref="PBoundByInk"/> tells it each step, and it sends back one click.
    /// </summary>
    public class InkCallPhone : MonoBehaviour
    {
        private const int PhysicalLayer = 7; // 3DPhysical: the only layer the reticle and the cursor's raycaster see
        private const string AnswerTitle = "Décrocher"; // loc (translated by the tooltip)
        private const string RingKey = "InkCallRing";

        // The big table's left edge at night (world x), where the cord comes up on it.
        private const float TableEdgeX = -10.7f;
        private const float HandsetSeconds = 0.62f;
        private const float CordDelay = 0.35f;
        private const float CordOutSeconds = 0.85f;
        private const float CordBackSeconds = 0.6f;
        private const float LampSeconds = 0.12f;

        [SerializeField] private MessageStationStand _stand;
        [SerializeField] private CharacterManager _characterManager;
        [SerializeField] private GameManager _gameManager;
        [SerializeField] private BoardManager _boardManager;
        [Tooltip("Who is heard now, and how loud: his voice shakes the cord.")]
        [SerializeField] private VoiceActivityChannel _voice;
        [SerializeField] private PhoneShelfKit _kit;
        [Tooltip("The phone's lamp, lit once the shelf is in place (candela).")]
        [SerializeField] private float _lampCandelas = 17f;

        [Header("Sounds (tools/sound/recipes/phone.json)")]
        [Tooltip("One ring of the bell, started again at each ring, on the called player's screen only.")]
        [SerializeField] private EventReference _ringSound;
        [SerializeField] private EventReference _pickUpSound;
        [SerializeField] private EventReference _hangUpSound;
        [SerializeField] private EventReference _shelfOutSound;
        [SerializeField] private EventReference _shelfInSound;

        private sealed class Call
        {
            public PBoundByInk Power;
            public ulong Seat;
            public bool IsCaller;
            public ulong Other;
            public InkCallStep Step;
            public float Since;
            public float Cord;
        }

        private readonly List<Call> _calls = new();
        private readonly List<PhoneShelf.Line> _lines = new();
        private PhoneShelf _shelf;
        private GameObject _answer;
        private PowerBarObject3D _docked;
        private readonly PhoneShelfMover _mover = new();
        private float _lifted;
        private float _lamp;
        private bool _wasRinging;
        private int _round = -1;

        /// <summary>A sound starts now: ring, pick-up, hang-up, shelf-out, shelf-in (autoplay).</summary>
        public event System.Action<string> onSound;

        /// <summary>It rings for this player now (autoplay, tests).</summary>
        public bool IsRinging => RingingCall() != null;

        /// <summary>He picked up, or was picked up (autoplay, tests).</summary>
        public bool IsOnTheLine => _calls.Exists(_c => _c.Step == InkCallStep.Open && IsHere(_c));

        /// <summary>The shelf stands beside the table (autoplay, tests).</summary>
        public bool IsOut => _mover.State == PhoneShelfState.Out;

        /// <summary>What a click picks up, on layer 3DPhysical.</summary>
        public GameObject AnswerTarget => _answer;

        private void Awake()
        {
            Assert.IsNotNull(_stand, "InkCallPhone._stand is not wired — wire the MessageStationStand in GameScene.");
            Assert.IsNotNull(_characterManager, "InkCallPhone._characterManager is not wired — wire it in GameScene.");
            Assert.IsNotNull(_gameManager, "InkCallPhone._gameManager is not wired — wire it in GameScene.");
            Assert.IsNotNull(_boardManager, "InkCallPhone._boardManager is not wired — wire it in GameScene.");
            Assert.IsNotNull(_kit.phone, "InkCallPhone._kit.phone is not wired — wire PowerObject_Phone.");
            var _object = new GameObject("PhoneShelf");
            _object.transform.SetParent(_stand.transform, false);
            _shelf = _object.AddComponent<PhoneShelf>();
            _shelf.Build(_stand.TopLocalY, _stand.DarkMaterial, _stand.WoodMaterial, _kit, _lampCandelas);
            BuildAnswer();
        }

        // Around the whole phone and a little more: while it rings, it takes the click before the power object standing there.
        private void BuildAnswer()
        {
            _answer = new GameObject("PhoneAnswer") { layer = PhysicalLayer };
            _answer.transform.SetParent(_shelf.Phone, false);
            var _collider = _answer.AddComponent<BoxCollider>();
            _collider.center = new Vector3(0f, 1.05f, 0f);
            _collider.size = new Vector3(3.1f, 2.4f, 2.3f);
            _answer.AddComponent<PhoneClick>().Clicked += PickUp;
            _answer.AddComponent<HoverTooltipComponent>().SetTooltipTitle(AnswerTitle);
            _answer.SetActive(false);
        }

        // ---- told by the power --------------------------------------------------------------------------------------

        /// <summary>One step of a call, for the seat it concerns (the host also plays the simulated players).</summary>
        public void Show(PBoundByInk _power, InkCallStep _step, ulong _seat, bool _isCaller, ulong _other, float _elapsed)
        {
            Call _call = _calls.Find(_c => _c.Power == _power && _c.Seat == _seat);
            if (_step == InkCallStep.Missed || _step == InkCallStep.Ended)
            {
                if (_call != null) _call.Step = _step; // its cord runs back first
                return;
            }
            if (_call == null)
            {
                _call = new Call { Power = _power, Seat = _seat };
                _calls.Add(_call);
            }
            _call.IsCaller = _isCaller;
            _call.Other = _other;
            _call.Step = _step;
            _call.Since = Time.time - _elapsed;
        }

        /// <summary>This power is gone (end of the game).</summary>
        public void Forget(PBoundByInk _power) => _calls.RemoveAll(_c => _c.Power == _power);

        // ---- the Messager's own power object -------------------------------------------------------------------------

        /// <summary>His power object stands on the shelf, as the phone, instead of the bar.</summary>
        public void Dock(PowerBarObject3D _object)
        {
            _docked = _object;
            Transform _root = _object.transform;
            _root.SetParent(_shelf.DockPoint, false);
            _root.localPosition = Vector3.zero;
            _root.localRotation = Quaternion.identity;
            _root.localScale = Vector3.one;
            GameLog.Info("ui", "ui.phone.dock", "power", _object.power != null ? _object.power.powerName.ToString() : null);
        }

        public bool IsDocked(PowersBarObject _object) => _docked != null && _docked == _object;

        public void Undock(PowersBarObject _object)
        {
            if (IsDocked(_object)) _docked = null;
        }

        // ---- the picture ---------------------------------------------------------------------------------------------

        private bool IsHere(Call _call) => _call.Seat == _characterManager.GetLocalClientId();

        private Call RingingCall() => _calls.Find(_c => _c.Step == InkCallStep.Ringing && !_c.IsCaller && IsHere(_c));

        private bool IsNight()
        {
            var _query = (IGameStateQuery)_gameManager;
            return _gameManager.IsSpawned && _query.GetGameState(_query.currentGameStateIndex.Value) is AwakeningState;
        }

        private void PickUp()
        {
            Call _call = RingingCall();
            if (_call == null || !_call.Power)
            {
                GameLog.Info("ui", "ui.phone.refused", "reason", "not-ringing");
                return;
            }
            _call.Power.Answer();
        }

        // After the stand moved to its place of the night or of the day.
        private void LateUpdate()
        {
            if (_stand.IsDayPlaced)
            {
                if (_mover.State != PhoneShelfState.Folded)
                {
                    _mover.Put(Time.timeAsDouble);
                    OnShelfTurned("day");
                }
                _calls.RemoveAll(_c => _c.Step == InkCallStep.Missed || _c.Step == InkCallStep.Ended);
                Ring(null);
                _shelf.Hide();
                return;
            }

            bool _night = IsNight();
            Call _ringing = _night ? RingingCall() : null;
            bool _talking = false;
            _lines.Clear();
            for (int _i = _calls.Count - 1; _i >= 0; _i--)
            {
                Call _call = _calls[_i];
                bool _open = _call.Step == InkCallStep.Open && _night;
                float _to = _open && Time.time - _call.Since > CordDelay ? 1f : 0f;
                _call.Cord = Mathf.MoveTowards(_call.Cord, _to, Time.deltaTime / (_to > _call.Cord ? CordOutSeconds : CordBackSeconds));
                bool _over = _call.Step == InkCallStep.Missed || _call.Step == InkCallStep.Ended;
                if (_over && _call.Cord <= 0f)
                {
                    _calls.RemoveAt(_i);
                    continue;
                }
                if (!IsHere(_call)) continue;
                // Handset off its cradle: he calls, or they talk.
                _talking |= !_over && _night && (_open || _call.IsCaller);
                if (_call.Cord > 0f && _boardManager.TryGetCordPlug(_call.Other, out Vector3 _plug, out float _lane, out bool _fromLeft))
                {
                    _lines.Add(new PhoneShelf.Line
                    {
                        share = Mathf.SmoothStep(0f, 1f, _call.Cord), voice = _open && _voice != null ? _voice.LevelOf(_call.Other) : 0f,
                        plug = _plug + Vector3.up * 0.05f, lane = _lane, fromLeft = _fromLeft, tableEdge = TableEdgeX,
                    });
                }
            }

            bool _wanted = _night && (_docked != null || _ringing != null || _talking);
            float _handset = Mathf.MoveTowards(_lifted, _talking && IsOut ? 1f : 0f, Time.deltaTime / HandsetSeconds);
            // On the picture, for both: the caller takes his handset when he calls, the other when he picks up.
            if (_handset > 0f && _lifted <= 0f) Play(_pickUpSound, "pick-up");
            if (_handset <= 0f && _lifted > 0f) Play(_hangUpSound, "hang-up");
            _lifted = _handset;
            // Everything back on the shelf and the lamp out first.
            bool _cleared = _lifted <= 0f && _lines.Count == 0 && _lamp <= 0f;
            if (_mover.Step(_wanted, _cleared, Time.timeAsDouble)) OnShelfTurned(_docked != null ? "owner" : "called");
            // Lit once the shelf stands in its place, not before (Poyo, v3), and out before it leaves.
            _lamp = Mathf.MoveTowards(_lamp, IsOut && _wanted ? 1f : 0f, Time.deltaTime / LampSeconds);
            Ring(_ringing);

            if (_mover.State == PhoneShelfState.Folded)
            {
                _shelf.Hide();
                return;
            }
            _shelf.Use(_docked != null ? _docked.Visual : null);
            _answer.SetActive(_ringing != null);
            _shelf.Show(new PhoneShelf.View
            {
                pose = _mover.PoseAt(Time.timeAsDouble),
                lamp = _lamp,
                ring = _ringing != null ? (float)PhoneBell.Level(Time.time - _ringing.Since) : 0f,
                lifted = _lifted,
                time = Time.time,
            }, _lines);
        }

        private void OnShelfTurned(string _why)
        {
            GameLog.Info("ui", "ui.phone.shelf", "state", _mover.State, "why", _why, "calls", _calls.Count);
            switch (_mover.State)
            {
                case PhoneShelfState.Opening:
                    Play(_shelfOutSound, "shelf-out");
                    break;
                case PhoneShelfState.Folding:
                    Play(_shelfInSound, "shelf-in");
                    break;
                case PhoneShelfState.Folded:
                    _lifted = 0f;
                    _lamp = 0f;
                    break;
            }
        }

        private void Ring(Call _ringing)
        {
            if (_ringing != null)
            {
                int _now = PhoneBell.Round(Time.time - _ringing.Since);
                if (_now != _round && GameAudioManager.instance != null)
                {
                    GameAudioManager.instance.PlayEventInstance(_ringSound, RingKey);
                    onSound?.Invoke("ring");
                }
                _round = _now;
            }
            if ((_ringing != null) == _wasRinging) return;
            _wasRinging = _ringing != null;
            _answer.SetActive(_wasRinging && _mover.State != PhoneShelfState.Folded);
            GameLog.Info("ui", "ui.phone.ring", "on", _wasRinging, "shelf", _mover.State);
            if (_wasRinging) return;
            _round = -1;
            if (GameAudioManager.instance != null) GameAudioManager.instance.StopEventInstance(RingKey);
        }

        private void Play(EventReference _sound, string _name)
        {
            _sound.TryPlayOneShot();
            onSound?.Invoke(_name);
        }

        private void OnDestroy()
        {
            if (_wasRinging && GameAudioManager.instance != null) GameAudioManager.instance.StopEventInstance(RingKey);
        }

        /// <summary>The click that picks up, while it rings.</summary>
        private sealed class PhoneClick : MonoBehaviour, IPointerClickHandler, global::UI.CatPaw.ICursorHint
        {
            public event System.Action Clicked;

            private static bool PickerOpen =>
                global::UI.BoardUI.CardPickerManager.instance != null && global::UI.BoardUI.CardPickerManager.instance.IsPickerActive;

            public global::UI.CatPaw.CursorHint CursorHint =>
                PickerOpen ? global::UI.CatPaw.CursorHint.Refused : global::UI.CatPaw.CursorHint.Clickable;

            public void OnPointerClick(PointerEventData _eventData)
            {
                if (PickerOpen)
                {
                    GameLog.Info("ui", "ui.phone.refused", "reason", "picker-open");
                    return;
                }
                Clicked?.Invoke();
            }
        }
    }
}
