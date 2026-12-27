using System;
using Avatars;
using Board.UI;
using CorruptionDuPortail.Domain;
using TooltipSystem;
using Diagnostics.Logs;
using Smartphone;
using UI.RoleBook;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;

namespace Presentation
{
    /// <summary>
    /// Vrac 09/12, points 13, 16 and 17 (maquettes vrac-2026-12-09: v1 N1 + L2, v2 M2): the furniture on the player's left
    /// that carries the anonymous message's bag and envelope. A round pedestal table turned like the day's skip table (M2,
    /// its cousin), standing on the floor. By day its top is <see cref="_dayDrop"/> lower than the big table so it no longer
    /// hides the players across the circle (Wouh: « les pieds des tables sont beaucoup trop longs », « la table pourrait
    /// être plus basse »); at night it is back at the table's height, at the envelope's usual place (N1). The column grows
    /// or shrinks with it: the foot always rests on the floor. By day it stands beside the player's own chair, within reach
    /// (Poyo, 2026-12-22: « plus proche du joueur et de sa chaise sinon bizarre »), wherever the size of the circle puts it:
    /// low, on their left, out of the resting view (the place he put it at himself, maquettes jolie-lumiere v2, G1), turned
    /// around the chair just enough to stand clear when the neighbour sits too close (<see cref="SideTableSpot"/>).
    /// The rule book and the tablet lie on it beside the bag (L2): a click on the book opens the rule book, a click on the
    /// tablet opens the tablet (point 13, « accès au livre de règle in game »). Their models (maquettes gueridon-objets
    /// v1: B1 closed grimoire with the five tabs of the rule book, T1 the tablet's cork board in its dark frame, its screen
    /// off) show what each one opens; on hover the game's bubble also names it (R2).
    /// Local presentation only.
    /// </summary>
    public class MessageStationStand : MonoBehaviour
    {
        private const int PhysicalLayer = 7; // 3DPhysical: the only layer the reticle and the cursor's raycaster see
        private const string BookTitle = "Livre des règles"; // loc (translated by the tooltip)
        private const string TabletTitle = "Tablette"; // loc (translated by the tooltip)

        /// <summary>The shortest stand the turned shape can make (foot, bulbs and collar touch below that).</summary>
        internal const float MinHeight = 5f;

        [SerializeField] private DayTableTransition _day;
        [Tooltip("The floor the stand stands on (the seated view's floor).")]
        [SerializeField] private Transform _floor;
        [Tooltip("The old stilted nightstand, hidden once the stand is built.")]
        [SerializeField] private GameObject _oldNightstand;
        [SerializeField] private Transform _bag;
        [SerializeField] private Transform _envelope;
        [SerializeField] private RoleBookController _book;
        [SerializeField] private SmartphoneController _tablet;
        [Tooltip("The anonymous message's button: the letter's bubble tells its state (a message to send, sent tonight, none left).")]
        [SerializeField] private UI.BoardUI.AnonymeMessageButton _messageButton;

        [Header("Materials")]
        [Tooltip("Foot, collar under the top: the skip table's dark wood.")]
        [SerializeField] private Material _darkMaterial;
        [Tooltip("Column and top: the skip table's wood (the big table's, made to tile).")]
        [SerializeField] private Material _woodMaterial;

        [Header("Props")]
        [Tooltip("The rule book's model (B1: closed grimoire, brass corners, its five tabs out of the near edge).")]
        [SerializeField] private GameObject _bookModel;
        [Tooltip("The tablet's model (T1: the cork board in its dark frame, screen off).")]
        [SerializeField] private GameObject _tabletModel;

        [Header("Shape")]
        [Tooltip("The top's height in this object's space (where the bag and the envelope lie).")]
        [SerializeField] private float _topLocalY = 0.69f;
        [Tooltip("How much lower the top stands by day than at night (metres).")]
        [SerializeField] private float _dayDrop = 4.04f;
        [Tooltip("Where it stands by day, from the player's chair (metres): x to their right, y ahead.")]
        [SerializeField] private Vector2 _dayFromChair = new Vector2(-9f, 4f);
        [Tooltip("How much it is turned by day towards the player (degrees), so its things are seen the right way up.")]
        [SerializeField] private float _dayTurn;
        [Tooltip("Optional: a small light over it by day (at night the letter lamp has it).")]
        [SerializeField] private Light _dayLight;
        [SerializeField] private float _topRadius = 2.8f;
        [Tooltip("Its size at night, over the day's: the leaned night camera sees it nearer (maquettes camera-nuit v1, 78 degrees), smaller it stays whole on screen, clear of the big table.")]
        [SerializeField, Range(0.5f, 1f)] private float _nightSize = 0.92f;

        /// <summary>
        /// The top at night, where the props lie: the letter lamp lights all of it, not only the envelope (maquettes
        /// gueridon-nuit v1), so the book and the tablet do not stay black in the night view.
        /// </summary>
        public Bounds NightTopBounds => new Bounds(
            (_isDayPlaced == true ? _nightPosition : transform.position) + Vector3.up * (_topLocalY * _nightSize),
            new Vector3(_topRadius * 2f * _nightSize, 0.4f, _topRadius * 2f * _nightSize));

        /// <summary>What the phone's shelf is made of and hangs under (<see cref="PhoneShelf"/>): this table's wood and top.</summary>
        internal Material DarkMaterial => _darkMaterial;
        internal Material WoodMaterial => _woodMaterial;
        internal float TopLocalY => _topLocalY;

        /// <summary>By day the table stands beside the player's chair, without the shelf (maquettes messager-appel v3, J0).</summary>
        internal bool IsDayPlaced => _isDayPlaced == true;

        private Vector3 _nightPosition;
        private Quaternion _nightRotation;
        private Vector3 _chairPlacedFor;
        private int _seatsPlacedFor;
        private Transform _stand;
        private MeshFilter _standMesh;
        private Mesh _dayMesh;
        private Mesh _nightMesh;
        private bool? _isDayPlaced;

        private void Awake()
        {
            Assert.IsNotNull(_day, "MessageStationStand._day is not wired — wire the DayTableTransition in GameScene.");
            Assert.IsNotNull(_floor, "MessageStationStand._floor is not wired — wire the seated floor in GameScene.");
            Assert.IsNotNull(_book, "MessageStationStand._book is not wired — wire the RoleBook in GameScene.");
            Assert.IsNotNull(_tablet, "MessageStationStand._tablet is not wired — wire the Tablet in GameScene.");
            Assert.IsNotNull(_bookModel, "MessageStationStand._bookModel is not wired — wire Art/Models/MessageStand/RuleBook.prefab.");
            Assert.IsNotNull(_tabletModel, "MessageStationStand._tabletModel is not wired — wire Art/Models/MessageStand/Tablet.prefab.");
            _nightPosition = transform.position;
            _nightRotation = transform.rotation;
            Build();
        }

        private void OnDestroy()
        {
            if (_dayMesh != null) Destroy(_dayMesh);
            if (_nightMesh != null) Destroy(_nightMesh);
        }

        // Polled like the skip table: the big table is hidden under the day's dark, the stand goes down at that moment.
        private void LateUpdate()
        {
            bool _isDay = _day != null && _day.TableHidden;
            SeatPose _chair = default;
            AvatarManager _avatars = _isDay ? AvatarManager.For(NetworkManager.Singleton) : null;
            if (_avatars != null)
            {
                _chair = _avatars.GetLocalSeatPose();
            }
            int _seats = _avatars != null ? _avatars.DayRingSeats : 0;
            // Placed again when the circle changes (a player leaves): the chairs move, so does the table.
            if (_isDayPlaced == _isDay && (!_isDay || _seats == _seatsPlacedFor && (_chair.Position - _chairPlacedFor).sqrMagnitude < 0.01f))
            {
                return;
            }
            _isDayPlaced = _isDay;
            _chairPlacedFor = _chair.Position;
            _seatsPlacedFor = _seats;
            Vector3 _place = _nightPosition;
            Quaternion _turn = _nightRotation;
            float _aside = 0f;
            if (_isDay)
            {
                if (_avatars != null)
                {
                    Vector3 _toMiddle = (_avatars.RingCenter ?? _chair.Position) - _chair.Position;
                    _toMiddle.y = 0f;
                    _aside = SideTableSpot.TurnToClear(_dayFromChair.x, _dayFromChair.y, _seats, _toMiddle.magnitude, _topRadius);
                    // The whole table turns around the chair: its things keep facing the player as they were voted.
                    Quaternion _facing = _chair.Rotation * Quaternion.Euler(0f, _dayFromChair.x < 0f ? _aside : -_aside, 0f);
                    Vector3 _beside = _chair.Position + _facing * new Vector3(_dayFromChair.x, 0f, _dayFromChair.y);
                    _place = new Vector3(_beside.x, _nightPosition.y, _beside.z);
                    _turn = _facing * Quaternion.Euler(0f, _dayTurn, 0f) * _nightRotation;
                }
                _place += Vector3.down * _dayDrop;
            }
            float _size = _isDay ? 1f : _nightSize;
            transform.SetPositionAndRotation(_place, _turn);
            transform.localScale = Vector3.one * _size;
            if (_dayLight != null)
            {
                _dayLight.enabled = _isDay;
            }
            _standMesh.sharedMesh = _isDay ? _dayMesh : _nightMesh;
            _stand.localPosition = new Vector3(0f, (_floor.position.y - transform.position.y) / _size, 0f);
            GameLog.Info("ui", "ui.station.stand.placed", "day", _isDay, "x", transform.position.x, "z", transform.position.z,
                "topY", transform.TransformPoint(0f, _topLocalY, 0f).y, "size", _size, "besideChair", _avatars != null, "seats", _seats, "turned", _aside);
        }

        private void Build()
        {
            if (_oldNightstand != null)
            {
                _oldNightstand.SetActive(false);
            }

            var _standObject = new GameObject("Stand");
            _stand = _standObject.transform;
            _stand.SetParent(transform, false);
            _standMesh = _standObject.AddComponent<MeshFilter>();
            _standObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { _darkMaterial, _woodMaterial };
            float _aboveFloor = _nightPosition.y - _floor.position.y;
            _nightMesh = StandMesh(_topLocalY + _aboveFloor / _nightSize, _topRadius); // in the table's own, smaller space
            _dayMesh = StandMesh(_topLocalY + _aboveFloor - _dayDrop, _topRadius);

            // L2: the bag and the envelope on the far side, the book and the tablet on the near side. The envelope sits to the
            // right of the bag, clear of the tablet, so the seated view sees all of it (gueridon-objets v1: « la lettre est
            // un peu cachée »).
            if (_bag != null) _bag.localPosition = new Vector3(-0.2f, _bag.localPosition.y, 1.2f);
            if (_envelope != null) _envelope.localPosition = new Vector3(1.2f, _envelope.localPosition.y, 0.9f);
            // The letter's bubble: whether a message is left to send (maquettes gueridon-objets R2, extended to the letter).
            if (_envelope != null && _messageButton != null)
            {
                HoverTooltipComponent _letterTip = _envelope.gameObject.AddComponent<HoverTooltipComponent>();
                _letterTip.SetTooltipTitle(UI.BoardUI.AnonymeMessageButton.BubbleTitle);
                _letterTip.SetTooltipDescription(_messageButton.StatusText);
            }
            AddProp("RuleBook", _bookModel, new Vector3(-1.0f, _topLocalY, -0.6f), 190f, BookTitle, OpenBook);
            AddProp("Tablet", _tabletModel, new Vector3(1.05f, _topLocalY, -1.0f), 172f, TabletTitle, OpenTablet);
        }

        /// <summary>
        /// The pedestal table, its floor at y = 0 and its top at <paramref name="_height"/>: a dark foot, a turned column with
        /// two bulbs, a dark collar and a round top (submesh 0 dark, 1 wood).
        /// </summary>
        internal static Mesh StandMesh(float _height, float _topRadius)
        {
            float _h = Mathf.Max(_height, MinHeight);
            var _builder = new TurnedMesh(2);
            _builder.AddFrustum(0, 1.75f, 0f, 1.55f, 0.45f);             // foot
            _builder.AddFrustum(1, 1.15f, 0.45f, 0.95f, 1.05f);          // its step
            float _columnTop = _h - 1.0f;
            float _low = 1.05f + (_columnTop - 1.05f) * 0.3f;
            float _high = 1.05f + (_columnTop - 1.05f) * 0.72f;
            _builder.AddFrustum(1, 0.48f, 1.05f, 0.42f, _low - 0.55f);    // column
            AddBulb(_builder, _low, 0.78f);
            _builder.AddFrustum(1, 0.42f, _low + 0.55f, 0.42f, _high - 0.45f);
            AddBulb(_builder, _high, 0.66f);
            _builder.AddFrustum(1, 0.42f, _high + 0.45f, 0.5f, _columnTop);
            _builder.AddFrustum(0, 0.65f, _columnTop, 1.0f, _h - 0.38f);  // collar
            _builder.AddFrustum(1, _topRadius - 0.08f, _h - 0.38f, _topRadius, _h);
            return _builder.ToMesh("MessageStationStand");
        }

        // A bulb of the column, three rings of the lathe (its half height is three quarters of its radius).
        private static void AddBulb(TurnedMesh _builder, float _centreY, float _radius)
        {
            float _half = _radius * 0.75f;
            _builder.AddFrustum(1, 0.42f, _centreY - _half, _radius, _centreY - _half * 0.2f);
            _builder.AddFrustum(1, _radius, _centreY - _half * 0.2f, _radius, _centreY + _half * 0.2f);
            _builder.AddFrustum(1, _radius, _centreY + _half * 0.2f, 0.42f, _centreY + _half);
        }

        /// <summary>
        /// A clickable prop lying on the top: its model, a box collider around it, the hover look of the bag beside it
        /// (growth, click punch, outline, the cat paw) and the game's bubble naming it.
        /// </summary>
        private void AddProp(string _name, GameObject _model, Vector3 _localPosition, float _yaw, string _title, Action _onClick)
        {
            var _prop = new GameObject(_name) { layer = PhysicalLayer };
            _prop.transform.SetParent(transform, false);
            _prop.transform.localPosition = _localPosition;
            _prop.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
            GameObject _visual = Instantiate(_model, _prop.transform, false);
            _visual.name = "Model";
            var _bounds = new Bounds();
            bool _first = true;
            foreach (MeshFilter _filter in _visual.GetComponentsInChildren<MeshFilter>(true))
            {
                _filter.gameObject.layer = PhysicalLayer;
                Bounds _mesh = _filter.sharedMesh.bounds;
                Matrix4x4 _toProp = _prop.transform.worldToLocalMatrix * _filter.transform.localToWorldMatrix;
                for (int _corner = 0; _corner < 8; _corner++)
                {
                    Vector3 _point = _toProp.MultiplyPoint3x4(_mesh.center + Vector3.Scale(_mesh.extents,
                        new Vector3((_corner & 1) == 0 ? -1f : 1f, (_corner & 2) == 0 ? -1f : 1f, (_corner & 4) == 0 ? -1f : 1f)));
                    if (_first) _bounds = new Bounds(_point, Vector3.zero);
                    else _bounds.Encapsulate(_point);
                    _first = false;
                }
            }
            var _collider = _prop.AddComponent<BoxCollider>();
            _collider.center = _bounds.center;
            _collider.size = _bounds.size + new Vector3(0.1f, 0.2f, 0.1f);
            _prop.AddComponent<StandPropClick>().Clicked += _onClick;
            _prop.AddComponent<Board3DButton>();
            _prop.AddComponent<HoverTooltipComponent>().SetTooltipTitle(_title);
        }

        private void OpenBook()
        {
            GameLog.Info("ui", "ui.station.book.click", "open", _book.IsOpen);
            if (!_book.IsOpen)
            {
                _book.Open();
            }
        }

        private void OpenTablet()
        {
            GameLog.Info("ui", "ui.station.tablet.click", "open", _tablet.IsOpen);
            if (UI.KeyHints.PauseMenuInput.GamePaused)
            {
                GameLog.Info("ui", "ui.station.tablet.refused", "reason", "paused");
                return;
            }
            if (!_tablet.IsOpen)
            {
                _tablet.OpenOnTable(); // like Tab
            }
        }

        /// <summary>The click of a prop on the stand (its look on hover is the <see cref="Board3DButton"/> beside it).</summary>
        private sealed class StandPropClick : MonoBehaviour, IPointerClickHandler
        {
            public event Action Clicked;

            public void OnPointerClick(PointerEventData _eventData)
            {
                if (global::UI.BoardUI.CardPickerManager.instance != null && global::UI.BoardUI.CardPickerManager.instance.IsPickerActive)
                {
                    GameLog.Info("ui", "ui.station.prop.refused", "name", name, "reason", "picker-open");
                    return;
                }
                Clicked?.Invoke();
            }
        }
    }
}
