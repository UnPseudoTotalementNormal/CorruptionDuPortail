using System;
using System.Collections.Generic;
using System.Linq;
using Board.UI.CharacterBar;
using Characters;
using Characters.Assets;
using CorruptionDuPortail.Domain;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Tests.Editor
{
    /// <summary>The roles' investigation board in the bar (mockups barre-roles v1, F1 + P2 + T0).</summary>
    public class RoleBoardTests
    {
        private const string ArtPath = "Assets/ScriptableObjects/RoleBoardArt.asset";
        private const string TablePath = "Assets/ScriptableObjects/PortraitTable.asset";
        private const string PrintPath = "Assets/Prefabs/CharacterBarObject.prefab";

        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
        }

        [Test]
        public void Art_IsAllThere_AndTakesTheRoomsLight()
        {
            var _art = AssetDatabase.LoadAssetAtPath<RoleBoardArt>(ArtPath);
            Assert.IsNotNull(_art);
            foreach (UnityEngine.Object _part in new UnityEngine.Object[] { _art.paper, _art.shade, _art.printShadow, _art.nail, _art.badgeEdge, _art.badgeShadow, _art.thread, _art.threadShadow, _art.glow })
            {
                Assert.IsTrue(_part != null);
            }
            Assert.That(AssetDatabase.GetAssetPath(_art.material), Does.EndWith("UI_LitImageShader_Fade.mat"));
            // Drawn far smaller than its file: without mipmaps it sparkles.
            foreach (Texture _texture in new Texture[] { _art.paper.texture, _art.shade.texture, _art.nail.texture, _art.thread }) Assert.Greater(_texture.mipmapCount, 1, _texture.name);
            Assert.AreEqual(TextureWrapMode.Repeat, _art.thread.wrapModeU, "the twist runs along the thread");
        }

        [Test]
        public void EveryPortrait_IsCutSquare_NeverSquashed()
        {
            var _table = AssetDatabase.LoadAssetAtPath<PortraitTable>(TablePath);
            foreach (CharacterPortraitsValues.CharacterPortraits _portrait in Enum.GetValues(typeof(CharacterPortraitsValues.CharacterPortraits)))
            {
                Sprite _whole = _table.Get(_portrait);
                Assert.IsNotNull(_whole, _portrait.ToString());
                Sprite _square = _table.GetSquare(_portrait);
                Assert.AreEqual(_square.rect.width, _square.rect.height, 0.5f, _portrait.ToString());
                Assert.AreSame(_whole.texture, _square.texture);
                Assert.GreaterOrEqual(_square.rect.width, _whole.rect.width * 0.7f, _portrait + " is cut too close");
                Assert.AreSame(_square, _table.GetSquare(_portrait), "made once");
            }
        }

        [TestCase(0.5f, 0.5f, 1f)]
        [TestCase(0f, 0f, 0.8f)]
        [TestCase(1f, 9f, 0.8f)]
        [TestCase(0.5f, 0.5f, 3f)]
        public void ASquare_StaysInsideThePortrait(float _x, float _y, float _side)
        {
            var _whole = new Rect(10f, 20f, 300f, 420f);
            Rect _square = PortraitTable.SquareIn(_whole, new Vector3(_x, _y, _side));
            Assert.AreEqual(_square.width, _square.height, 0.001f);
            Assert.GreaterOrEqual(_square.xMin, _whole.xMin - 0.01f);
            Assert.GreaterOrEqual(_square.yMin, _whole.yMin - 0.01f);
            Assert.LessOrEqual(_square.xMax, _whole.xMax + 0.01f);
            Assert.LessOrEqual(_square.yMax, _whole.yMax + 0.01f);
        }

        // The bug this replaces: nine metres toward the camera, from a row that is two metres away, is behind the camera.
        [TestCase(14.3f, 0.8f)]
        [TestCase(2f, 0.1f)]
        public void AHoveredPrint_GrowsTheSame_NightAndDay_InFrontOfTheCamera(float _distance, float _viewportY)
        {
            var _rest = new Vector3(0f, 0f, _distance);
            Vector3 _lifted = CharactersBarObject.LiftedPose(_rest, Vector3.zero, Vector3.up, 0f, _viewportY, 1.95f, 0.1f, 0.3f, out float _scale);
            Assert.Greater(_lifted.z, 0.3f, "in front of the camera");
            Assert.AreEqual(1.95f, _scale * _distance / _lifted.z, 0.01f, "seen that many times bigger");
        }

        [Test]
        public void AHoveredPrint_SlidesTowardTheMiddleOfTheScreen()
        {
            Assert.Less(CharactersBarObject.LiftedPose(Vector3.forward, Vector3.zero, Vector3.up, 1f, 0.8f, 1.95f, 0.1f, 0.3f, out _).y, 0f, "from the top, down");
            Assert.Greater(CharactersBarObject.LiftedPose(Vector3.forward, Vector3.zero, Vector3.up, 1f, 0.1f, 1.95f, 0.1f, 0.3f, out _).y, 0f, "from the bottom, up");
        }

        // By day the row is two metres from the camera: a lifted print is well in front of the board its thread is drawn on.
        [Test]
        public void ALiftedPrintsThread_EndsAtItsNail_OnTheScreen()
        {
            _root = new GameObject("Board");
            _root.transform.SetPositionAndRotation(new Vector3(0f, -0.8f, 2f), Quaternion.Euler(-10f, 0f, 0f));
            var _nail = new Vector3(0.3f, -0.5f, 1.6f);
            Vector3 _drawn = RoleBoard.SeenOnBoard(_root.transform, Vector3.zero, _nail, out float _ratio);
            Assert.AreEqual(0f, _root.transform.InverseTransformPoint(_drawn).z, 1e-4f, "on the board");
            Assert.AreEqual(0f, Vector3.Angle(_nail, _drawn), 0.01f, "in the same direction for the eye");
            Assert.AreEqual(_drawn.magnitude / _nail.magnitude, _ratio, 1e-4f);
        }

        [Test]
        public void Board_HangsEachPrint_WithOneThreadToItsBadge()
        {
            RoleBoard _board = BuildBoard(new[] { 5, 2, 4 }, out List<CharactersBarObject> _prints, out RoleBoardPlan _plan);
            Assert.AreEqual(3, _board.Badges.Count);
            Assert.AreEqual(11 + 2, _board.ThreadCount, "one a role, and one between two camps; none goes to the corners");
            for (int _i = 0; _i < _prints.Count; _i++)
            {
                Vector2 _nail = _root.transform.InverseTransformPoint(_prints[_i].NailWorldPosition);
                Assert.AreEqual(_plan.Prints[_i].X, _nail.x, 0.05f, "nail " + _i);
                Assert.AreEqual(_plan.Prints[_i].Y, _nail.y, 0.05f, "nail " + _i);
            }
        }

        [Test]
        public void Board_NothingOnItTakesThePointer_ButThePrints()
        {
            BuildBoard(new[] { 2, 1 }, out List<CharactersBarObject> _prints, out _);
            foreach (Graphic _graphic in _root.GetComponentsInChildren<Graphic>(true))
            {
                bool _isPrint = _prints.Any(_p => _p.gameObject == _graphic.gameObject);
                Assert.AreEqual(_isPrint, _graphic.raycastTarget, _graphic.name);
            }
        }

        [Test]
        public void Board_EveryPicture_TakesTheRoomsLight()
        {
            BuildBoard(new[] { 2, 1 }, out _, out _);
            var _art = AssetDatabase.LoadAssetAtPath<RoleBoardArt>(ArtPath);
            foreach (string _name in new[] { "Shadow", "Paper", "Shade", "Nail", "Badge", "BadgeEdge", "BadgeShadow", "Threads", "ThreadShadows" })
            {
                Graphic[] _all = _root.GetComponentsInChildren<Graphic>(true).Where(_g => _g.name == _name).ToArray();
                Assert.IsNotEmpty(_all, _name);
                foreach (Graphic _graphic in _all) Assert.AreSame(_art.material, _graphic.material, _name);
            }
        }

        [Test]
        public void Board_Cleared_LeavesNothing()
        {
            RoleBoard _board = BuildBoard(new[] { 2, 1 }, out _, out _);
            _board.Clear();
            Assert.AreEqual(0, _board.ThreadCount);
            Assert.IsEmpty(_board.Badges);
        }

        // The prints are laid out on the cork itself: a wall moved or resized without the bar would leave them beside it.
        [Test]
        public void GameScene_TheBarIsLaidOutOnTheWholeCork()
        {
            Scene _scene = EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", OpenSceneMode.Additive);
            try
            {
                CharactersBar _bar = _scene.GetRootGameObjects().SelectMany(_g => _g.GetComponentsInChildren<CharactersBar>(true)).Single();
                Transform _wall = _scene.GetRootGameObjects().SelectMany(_g => _g.GetComponentsInChildren<Transform>(true)).Single(_t => _t.name == "DetectiveWall");
                var _serialized = new SerializedObject(_bar);
                Assert.IsNotNull(_serialized.FindProperty("boardArt").objectReferenceValue, "boardArt is wired");
                Bounds _mesh = _wall.GetComponent<MeshFilter>().sharedMesh.bounds;
                Vector3 _a = _bar.charactersBarParent.InverseTransformPoint(_wall.TransformPoint(_mesh.center + new Vector3(-_mesh.extents.x, -_mesh.extents.y, -_mesh.extents.z)));
                Vector3 _b = _bar.charactersBarParent.InverseTransformPoint(_wall.TransformPoint(_mesh.center + new Vector3(_mesh.extents.x, _mesh.extents.y, -_mesh.extents.z)));
                Vector2 _size = _serialized.FindProperty("boardSize").vector2Value;
                Assert.AreEqual(Mathf.Abs(_b.x - _a.x), _size.x, 2f);
                Assert.AreEqual(Mathf.Abs(_b.y - _a.y), _size.y, 2f);
                Assert.AreEqual(0f, (_a.x + _b.x) / 2f, 2f, "the bar is centred on the cork");
                Assert.AreEqual(0f, (_a.y + _b.y) / 2f, 2f, "the bar is centred on the cork");
                Assert.IsNull(_bar.charactersBarParent.GetComponent<LayoutGroup>(), "the board places its prints itself");
            }
            finally
            {
                EditorSceneManager.CloseScene(_scene, true);
            }
        }

        private RoleBoard BuildBoard(int[] _groups, out List<CharactersBarObject> _prints, out RoleBoardPlan _plan)
        {
            _root = new GameObject("Bar", typeof(RectTransform), typeof(Canvas));
            _root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrintPath);
            _prints = new List<CharactersBarObject>();
            var _all = new List<RoleBoard.Group>();
            Sprite _badge = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/Cards/LogoElu.png");
            foreach (int _count in _groups)
            {
                var _group = new List<CharactersBarObject>();
                for (int _i = 0; _i < _count; _i++) _group.Add(UnityEngine.Object.Instantiate(_prefab, _root.transform).GetComponent<CharactersBarObject>());
                _prints.AddRange(_group);
                _all.Add(new RoleBoard.Group(_badge, _group));
            }
            _plan = RoleBoardLayout.For(_groups, 1223f, 183.4f);
            var _board = _root.AddComponent<RoleBoard>();
            _board.Build(AssetDatabase.LoadAssetAtPath<RoleBoardArt>(ArtPath), _plan, _all);
            return _board;
        }
    }
}
