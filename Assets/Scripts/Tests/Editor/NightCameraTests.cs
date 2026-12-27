using System.Linq;
using Board.BoardCameraSystem;
using NUnit.Framework;
using Presentation;
using UI.BoardUI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tests.Editor
{
    /// <summary>
    /// The night camera leaned to 78 degrees and still (Poyo, maquettes camera-nuit v1: A3 + B1). What was laid out for a camera
    /// looking straight down goes with it: the two counters, « Fin de tour », the role fan and the pinned card are drawn exactly
    /// where they were, the cork board and the small table stay whole on screen. Changing the angle alone breaks this test:
    /// everything here has to be placed again with it.
    /// </summary>
    [Category("NightCamera")]
    public class NightCameraTests
    {
        private const string ScenePath = "Assets/Scenes/GameScene.unity";
        private const float Lean = 78f, Aspect = 16f / 9f;
        private static readonly Pose StraightDown = new(Vector3.zero, Quaternion.Euler(90f, 0f, 0f));

        private Scene _scene;
        private Pose _view;
        private float _tan;

        [OneTimeSetUp]
        public void Open()
        {
            _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            BoardCamera _top = All<BoardCamera>().Single(_c => _c.boardCameraId == BoardCameraIdEnum.TopBoard);
            _view = new Pose(_top.transform.position, _top.transform.rotation);
            float _field = new SerializedObject(_top.GetComponent("CinemachineCamera")).FindProperty("Lens.FieldOfView").floatValue;
            _tan = Mathf.Tan(_field * 0.5f * Mathf.Deg2Rad);
        }

        [OneTimeTearDown]
        public void Close() => EditorSceneManager.CloseScene(_scene, true);

        private T[] All<T>() where T : Component => _scene.GetRootGameObjects().SelectMany(_r => _r.GetComponentsInChildren<T>(true)).ToArray();
        private Transform Named(string _name) => All<Transform>().Single(_t => _t.name == _name);

        // Where a point is on screen, 0 to 1 from the bottom left.
        private Vector2 Seen(Pose _from, Vector3 _world)
        {
            Vector3 _local = Quaternion.Inverse(_from.rotation) * (_world - _from.position);
            Assert.Greater(_local.z, 0f, "behind the camera");
            return new Vector2(0.5f + _local.x / (2f * _local.z * _tan * Aspect), 0.5f + _local.y / (2f * _local.z * _tan));
        }

        // Where a pose laid out under the straight-down camera is, once it goes with the leaned one.
        private Pose Carried(Vector3 _position)
        {
            Quaternion _turn = _view.rotation * Quaternion.Inverse(StraightDown.rotation);
            return new Pose(_view.position + _turn * (_position - StraightDown.position), _turn);
        }

        private static void AssertClose(Vector3 _expected, Vector3 _actual, float _within, string _what) =>
            Assert.Less(Vector3.Distance(_expected, _actual), _within, $"{_what}: expected {_expected:0.000}, got {_actual:0.000}");

        [Test]
        public void Camera_LeansTo78Degrees() => Assert.AreEqual(0f, Quaternion.Angle(Quaternion.Euler(Lean, 0f, 0f), _view.rotation), 0.02f);

        [TestCase("CorruptionInfo", 0.910f, 0.734f)]
        [TestCase("RobotInfo", 0.910f, 0.843f)]
        [TestCase("SkipButton", 0.739f, 0.088f)]
        public void ScreenThings_AreWhereTheyWere_FacingTheCamera(string _name, float _x, float _y)
        {
            Transform _thing = Named(_name);
            Vector2 _at = Seen(_view, _thing.position);
            AssertClose(new Vector2(_x, _y), _at, 0.003f, _name);
            Assert.AreEqual(0f, Quaternion.Angle(_view.rotation, _thing.rotation), 0.05f, $"{_name} faces the camera");
            Assert.Greater(_thing.position.y, -15f, $"{_name} stays over the table: under it, the near edge hides it");
        }

        [Test]
        public void RoleFan_AndPinnedCard_GoWithTheCamera()
        {
            foreach ((string _name, Vector3 _straight) in new[] { ("RolePickerCenter", new Vector3(0f, -8.25f, -2.64f)), ("PinnedPicker", new Vector3(9.75f, -10.25f, 0f)) })
            {
                Transform _anchor = Named(_name);
                Pose _expected = Carried(_straight);
                AssertClose(_expected.position, _anchor.position, 0.01f, _name);
                Assert.AreEqual(0f, Quaternion.Angle(_expected.rotation, _anchor.rotation), 0.05f, _name);
            }
        }

        [TestCase(0f)]
        [TestCase(12f)]
        public void FanFrame_DrawsTheFlatFanTheSame(float _lean)
        {
            var _centre = new Vector3(0f, 13.5f, -5.28f);
            Quaternion _turn = Quaternion.Euler(-_lean, 0f, 0f);
            var _frame = new RoleFanFrame(_centre, _turn);
            Vector3 _eye = _frame.Place(new Vector3(0f, 30f, 0f));
            foreach (Vector3 _flat in new[] { new Vector3(-9f, 13.1f, -7f), new Vector3(3f, 13.5f, -1f), _centre })
            {
                AssertClose(_flat, _frame.Flat(_frame.Place(_flat)), 1e-3f, "round trip");
                Vector3 _seenFlat = _flat - new Vector3(0f, 30f, 0f), _seen = _frame.FlatDirection(_frame.Place(_flat) - _eye);
                AssertClose(_seenFlat, _seen, 1e-3f, "seen from the camera");
            }
            Assert.AreEqual(0f, Quaternion.Angle(_turn * Quaternion.Euler(0f, 14f, 0f), _frame.Turn(14f)), 0.01f);
        }

        [Test]
        public void CorkBoard_HoldsItsPortraits_WholeOnScreen()
        {
            var _bar = (RectTransform)Named("CharactersBar");
            var _corners = new Vector3[4];
            _bar.GetWorldCorners(_corners);
            Transform _wall = Named("DetectiveWall");
            Bounds _face = _wall.GetComponent<MeshFilter>().sharedMesh.bounds;
            foreach (Vector3 _corner in _corners)
            {
                Vector3 _onWall = _wall.InverseTransformPoint(_corner);
                Assert.LessOrEqual(Mathf.Abs(_onWall.x - _face.center.x), _face.extents.x + 0.01f, "the portraits' bar is as wide as the cork at most");
                Assert.Less(_onWall.z, _face.min.z + 0.01f, "in front of the cork, not in it");
                Vector2 _at = Seen(_view, _corner);
                Assert.That(_at.x, Is.InRange(0.18f, 0.82f));
                Assert.That(_at.y, Is.InRange(0.7f, 0.93f));
            }
        }

        [Test]
        public void SmallTable_IsWholeOnScreen_ClearOfTheBigOne()
        {
            Bounds _top = All<MessageStationStand>().Single().NightTopBounds;
            Assert.Greater(Seen(_view, new Vector3(_top.min.x, _top.center.y, _top.center.z)).x, 0f, "its left side is on screen");
            Assert.Less(_top.max.x, -11.42f, "clear of the big table's edge");
            Assert.Greater(Seen(_view, new Vector3(_top.center.x, _top.center.y, _top.min.z)).y, 0.16f, "over the chat");
        }
    }
}
