using System;
using Board.UI;
using Diagnostics.Logs;
using Smartphone;
using UI.RoleBook;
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
    /// or shrinks with it: the foot always rests on the floor.
    /// The rule book and the tablet lie on it beside the bag (L2): a click on the book opens the rule book, a click on the
    /// tablet opens the tablet (point 13, « accès au livre de règle in game »).
    /// Local presentation only.
    /// </summary>
    public class MessageStationStand : MonoBehaviour
    {
        private const int PhysicalLayer = 7; // 3DPhysical: the only layer the reticle and the cursor's raycaster see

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

        [Header("Materials")]
        [Tooltip("Foot, collar under the top: the skip table's dark wood.")]
        [SerializeField] private Material _darkMaterial;
        [Tooltip("Column and top: the skip table's wood (the big table's, made to tile).")]
        [SerializeField] private Material _woodMaterial;
        [SerializeField] private Material _bookCoverMaterial;
        [SerializeField] private Material _bookPagesMaterial;
        [SerializeField] private Material _tabletBodyMaterial;
        [SerializeField] private Material _tabletScreenMaterial;

        [Header("Shape")]
        [Tooltip("The top's height in this object's space (where the bag and the envelope lie).")]
        [SerializeField] private float _topLocalY = 0.69f;
        [Tooltip("How much lower the top stands by day than at night (metres).")]
        [SerializeField] private float _dayDrop = 4.7f;
        [SerializeField] private float _topRadius = 2.8f;

        private Vector3 _nightPosition;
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
            _nightPosition = transform.position;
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
            if (_isDayPlaced == _isDay)
            {
                return;
            }
            _isDayPlaced = _isDay;
            transform.position = _nightPosition + (_isDay ? Vector3.down * _dayDrop : Vector3.zero);
            _standMesh.sharedMesh = _isDay ? _dayMesh : _nightMesh;
            _stand.localPosition = new Vector3(0f, _floor.position.y - transform.position.y, 0f);
            GameLog.Info("ui", "ui.station.stand.placed", "day", _isDay, "topY", transform.TransformPoint(0f, _topLocalY, 0f).y);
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
            float _nightHeight = _topLocalY - (_floor.position.y - _nightPosition.y);
            _nightMesh = StandMesh(_nightHeight, _topRadius);
            _dayMesh = StandMesh(_nightHeight - _dayDrop, _topRadius);

            // L2: the bag and the envelope on the far side, the book and the tablet on the near side.
            if (_bag != null) _bag.localPosition = new Vector3(-0.2f, _bag.localPosition.y, 1.2f);
            if (_envelope != null) _envelope.localPosition = new Vector3(0.6f, _envelope.localPosition.y, 0.25f);
            AddBook(new Vector3(-0.6f, _topLocalY, -0.5f), 12f);
            AddTablet(new Vector3(0.9f, _topLocalY, -1.3f), -6f);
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

        // A closed book: the leather covers around a block of pages, its spine on the left.
        private void AddBook(Vector3 _localPosition, float _yaw)
        {
            Transform _prop = NewProp("RuleBook", _localPosition, _yaw, new Vector3(1.3f, 0.34f, 1.8f), OpenBook);
            Box(_prop, "Cover", new Vector3(0f, 0.17f, 0f), new Vector3(1.3f, 0.34f, 1.8f), _bookCoverMaterial);
            Box(_prop, "Pages", new Vector3(0.05f, 0.17f, 0f), new Vector3(1.24f, 0.26f, 1.7f), _bookPagesMaterial);
        }

        // The tablet lying flat: its body and the cork screen of the deduction grid.
        private void AddTablet(Vector3 _localPosition, float _yaw)
        {
            Transform _prop = NewProp("Tablet", _localPosition, _yaw, new Vector3(1.5f, 0.12f, 2.1f), OpenTablet);
            Box(_prop, "Body", new Vector3(0f, 0.06f, 0f), new Vector3(1.5f, 0.12f, 2.1f), _tabletBodyMaterial);
            Box(_prop, "Screen", new Vector3(0f, 0.125f, 0f), new Vector3(1.32f, 0.01f, 1.89f), _tabletScreenMaterial);
        }

        private Transform NewProp(string _name, Vector3 _localPosition, float _yaw, Vector3 _size, Action _onClick)
        {
            var _prop = new GameObject(_name) { layer = PhysicalLayer };
            _prop.transform.SetParent(transform, false);
            _prop.transform.localPosition = _localPosition;
            _prop.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
            var _collider = _prop.AddComponent<BoxCollider>();
            _collider.center = new Vector3(0f, _size.y * 0.5f, 0f);
            _collider.size = _size + new Vector3(0.1f, 0.2f, 0.1f);
            _prop.AddComponent<StandPropClick>().Clicked += _onClick;
            // Hover growth, click punch, outline and the cat paw, like the bag and the envelope beside it.
            _prop.AddComponent<Board3DButton>();
            return _prop.transform;
        }

        private static void Box(Transform _parent, string _name, Vector3 _localPosition, Vector3 _size, Material _material)
        {
            var _box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _box.name = _name;
            _box.layer = PhysicalLayer;
            Destroy(_box.GetComponent<Collider>());
            _box.transform.SetParent(_parent, false);
            _box.transform.localPosition = _localPosition;
            _box.transform.localScale = _size;
            _box.GetComponent<MeshRenderer>().sharedMaterial = _material;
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
                _tablet.TryOpenPanel();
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
