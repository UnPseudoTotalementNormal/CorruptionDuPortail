using AudioSystem;
using Characters;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using FMODUnity;
using FX.Candle;
using GameLogic;
using GameLogic.GameStates;
using MessageSystem;
using Presentation;
using UnityEngine;
using UnityEngine.Assertions;

namespace FX.Letter
{
    /// <summary>
    /// The anonymous letter once it is sent (board, Wouh, 2026-12: « une animation de la lettre qui s'envoie, s'envole (ou
    /// brûle…) Et après, elle n'est plus là pour les tours d'après (sauf pour le Robot) »; Poyo, 2026-12-25: it burns). The
    /// envelope leaves the small table, burns (<see cref="LetterBurn"/>) and is gone (<see cref="LetterOnTable"/>). While the
    /// player writes it, <see cref="LetterWriting"/> has taken it from the table: the envelope then arrives from their hands.
    /// Local only: nobody else sees who sent a letter.
    /// </summary>
    public sealed class LetterSendOff : MonoBehaviour
    {
        [Tooltip("The clickable envelope on the small table.")]
        [SerializeField] private GameObject _envelope;
        [Tooltip("Its paper: where the burning letter starts from.")]
        [SerializeField] private Renderer _envelopePaper;
        // Lane A (scene-wired), narrowed to the slices read here like LetterLamp.
        [SerializeField] private GameManager _gameManager;
        [SerializeField] private CharacterManager _characterManager;
        [SerializeField] private VoteCandle _candle;
        [SerializeField] private DayTableTransition _day;
        [Tooltip("The writing panel fades out first (seconds).")]
        [SerializeField] private float _delay = 0.25f;
        [Header("Sounds (skill sound-maker, recipe letter-burn: S1 voted by Poyo)")]
        [Tooltip("The paper lifted from the small table.")]
        [SerializeField] private EventReference _leaveSound;
        [Tooltip("It takes fire and crackles, to the end.")]
        [SerializeField] private EventReference _catchSound;
        [SerializeField] private LetterBurnKit _kit = new LetterBurnKit();

        private const float FlameLent = 1.05f; // the candle's flame, from the letter's start to its corner leaving it
        private static readonly Vector2 FirstCorner = new Vector2(0.995f, 0.01f); // the corner that goes in the candle
        private const float PaperGrain = 2f;
        private const float CatchSoundLead = 0.04f; // the flame is heard just before it is seen

        private IGameStateQuery Query => _gameManager;
        private IGameLoop Loop => _gameManager;
        private ICharacterQuery CharacterQuery => _characterManager;

        // Cached so OnDestroy unsubscribes from the same instance (Story 11.4 lifecycle hygiene).
        private Character _localCharacter;
        private LetterBurnField _field;
        private LetterBurn _burn;
        private float _waiting = -1f;
        private float _catchSoundAt;
        private bool _isThere = true;
        private int _pictures;
        private LetterStage _stage;
        private Vector3 _eye;
        private float _slowest; // seconds: what the burn costs on this PC, told by the log

        /// <summary>Autoplay only: as if the candle were not on the table yet, so the letter takes fire by itself.</summary>
        public bool WithoutCandle { get; set; }
        public bool IsBurning => _burn != null || _waiting >= 0f;

        /// <summary>The player has the envelope before them (<see cref="LetterWriting"/>): it is not on the small table.</summary>
        public bool Taken { get; private set; }
        public bool TableHidden => _day.TableHidden;
        /// <summary>The envelope left for the flame while another player plays: the table is in the dark.</summary>
        public bool InTheDark { get; private set; }
        /// <summary>Where the envelope lies on the small table, and which way.</summary>
        public Vector3 TablePlace { get; private set; }
        public Quaternion Lying => Quaternion.Euler(90f, transform.eulerAngles.y, 0f);

        /// <summary>The instant of its flight when a letter just written meets the flame.</summary>
        public static float MeetsAt(LetterFlight _flight) => _flight.LitAt - CatchSoundLead;

        public void Take()
        {
            TablePlace = _envelopePaper.bounds.center;
            Taken = true;
            _envelope.SetActive(false);
        }

        public void PutBack()
        {
            Taken = false;
            _envelope.SetActive(_isThere);
        }

        private void Awake()
        {
            Assert.IsNotNull(_envelope, "LetterSendOff._envelope is not wired — wire Envelope3D_Send in GameScene.");
            Assert.IsNotNull(_envelopePaper, "LetterSendOff._envelopePaper is not wired — wire envelope_low in GameScene.");
            Assert.IsNotNull(_gameManager, "LetterSendOff._gameManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(_characterManager, "LetterSendOff._characterManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(_candle, "LetterSendOff._candle is not wired — wire the VoteCandle in GameScene.");
            Assert.IsNotNull(_day, "LetterSendOff._day is not wired — wire the DayTableTransition in GameScene.");
            Assert.IsNotNull(_kit.mesh, "LetterSendOff._kit.mesh is not wired — Tools > Letter > Rebuild burning letter.");
            _field = new LetterBurnField(FirstCorner, PaperGrain);
        }

        private void Start()
        {
            Loop.onGameStarted += OnGameStarted;
        }

        private void OnDestroy()
        {
            if (_gameManager != null)
            {
                Loop.onGameStarted -= OnGameStarted;
            }
            UnsubscribeLocalCharacter();
            _burn?.Dispose();
            _burn = null;
        }

        private void OnGameStarted()
        {
            UnsubscribeLocalCharacter();
            _localCharacter = CharacterQuery.GetLocalCharacter(false);
            if (_localCharacter != null)
            {
                _localCharacter.hasSentMessageThisTurn.OnValueChanged += OnSentChanged;
            }
        }

        private void UnsubscribeLocalCharacter()
        {
            if (_localCharacter == null)
            {
                return;
            }
            _localCharacter.hasSentMessageThisTurn.OnValueChanged -= OnSentChanged;
            _localCharacter = null;
        }

        // The server took the message: the letter goes.
        private void OnSentChanged(bool _was, bool _sent)
        {
            if (!_sent || _was || IsBurning || !_isThere)
            {
                return;
            }
            if (Taken)
            {
                GameLog.Info("message", "letter.burn.deferred", "reason", "in-hand"); // LetterWriting brings it to the flame
                return;
            }
            if (_day.TableHidden || Query.GetGameState(Query.currentGameStateIndex.Value) is not AwakeningState)
            {
                GameLog.Info("message", "letter.burn.skipped", "reason", "table-out-of-sight");
                return;
            }
            _waiting = _delay;
        }

        private void LateUpdate()
        {
            if (_burn != null)
            {
                _burn.Step(Time.deltaTime);
                if (_burn.Clock >= _catchSoundAt)
                {
                    PlaySound(_catchSound);
                    GameLog.Info("message", "letter.burn.catch", "seconds", _burn.Clock);
                    _catchSoundAt = float.PositiveInfinity;
                }
                _pictures++;
                _slowest = Mathf.Max(_slowest, Time.unscaledDeltaTime);
                if (_burn.IsOver || _day.TableHidden)
                {
                    GameLog.Info("message", _burn.IsOver ? "letter.burn.end" : "letter.burn.cut", "seconds", _burn.Clock,
                        "fps", _pictures / Mathf.Max(0.01f, _burn.Clock), "slowestMs", _slowest * 1000f);
                    _burn.Dispose();
                    _burn = null;
                }
            }
            else if (_waiting >= 0f)
            {
                _waiting -= Time.deltaTime;
                if (_waiting < 0f)
                {
                    Begin();
                }
            }
            if (!IsBurning && _localCharacter != null)
            {
                PutOnTable(LetterOnTable.IsThere(_localCharacter.messageLeft.Value, _localCharacter.hasSentMessageThisTurn.Value, _day.TableHidden));
            }
        }

        private void PutOnTable(bool _there)
        {
            if (_isThere == _there)
            {
                return;
            }
            _isThere = _there;
            _envelope.SetActive(_there && !Taken);
            GameLog.Info("message", "letter.table", "there", _there, "unlimited", MessageAvailability.IsUnlimited(_localCharacter.messageLeft.Value));
        }

        private void Begin()
        {
            TablePlace = _envelopePaper.bounds.center;
            LetterFlight _flight = Aim();
            if (_flight != null)
            {
                Burn(_flight, 0f);
            }
        }

        /// <summary>The envelope leaves for the flame: its way there, the candle lit for it. Null without a camera.</summary>
        public LetterFlight Aim()
        {
            Camera _camera = Camera.main;
            if (_camera == null)
            {
                GameLog.Warn("message", "letter.burn.skipped", "reason", "no-camera");
                return null;
            }
            // The candle waits for the cards to land before it stands on the table: until then the letter takes fire by itself.
            LetterStage _where = _candle.CanLight && !WithoutCandle ? LetterStage.Candle : LetterStage.Front;
            var _view = new LetterFlight.View(_camera.transform.position, _camera.transform.rotation, _camera.fieldOfView);
            GameLog.Info("message", "letter.burn.aim", "stage", _where, "candleLit", _candle.IsLit, "inHand", Taken);
            InTheDark = !_candle.IsLit;
            if (_where == LetterStage.Candle)
            {
                _candle.LendFlame(FlameLent);
            }
            PlaySound(_leaveSound);
            _stage = _where;
            _eye = _view.Eye;
            return new LetterFlight(_where, _view, TablePlace, Lying, _where == LetterStage.Candle ? _candle.FlameHeart : Vector3.zero);
        }

        /// <summary>A letter just written reaches the flame: it takes fire there and then.</summary>
        public void Burn(LetterFlight _flight)
        {
            Taken = false;
            if (_flight == null)
            {
                _isThere = false;
                return;
            }
            Burn(_flight, MeetsAt(_flight));
        }

        private void Burn(LetterFlight _flight, float _from)
        {
            // Like the lamps' air: finer flames where the game runs fast enough.
            bool _fine = Time.smoothDeltaTime < 1f / 45f;
            _burn = new LetterBurn(_kit, _flight, _field, _eye, null, _fine, _from);
            _catchSoundAt = _flight.LitAt - CatchSoundLead;
            _pictures = 0;
            _slowest = 0f;
            _isThere = false;
            _envelope.SetActive(false);
            GameLog.Info("message", "letter.burn.start", "stage", _stage, "from", _from, "fine", _fine, "flames", LetterFireSim.Supported);
        }

        private static void PlaySound(EventReference _event)
        {
            if (!_event.IsNull && GameAudioManager.instance != null)
            {
                GameAudioManager.instance.PlayOneShot(_event, 1f);
            }
        }
    }
}
