using System.Linq;
using System.Reflection;
using Avatars;
using NUnit.Framework;
using Reticle;
using UI.KeyHints;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tests.Editor.Avatars
{
    /// <summary>
    /// The team's free camera (Ctrl + Shift + F10, Wouh 2026-12-08): its flight, what it takes from the game while it films
    /// and that everything is given back. The whole path with real keys: autoplay `free-camera`.
    /// </summary>
    public class FreeCameraTests
    {
        private GameObject _arbiterGo;
        private GameObject _gameCameraGo;
        private GameObject _overlayGo;
        private GameObject _canvasGo;
        private AvatarCameraArbiter _arbiter;
        private AvatarVisibilityController _visibility;
        private Camera _gameCamera;
        private Camera _overlay;
        private Canvas _canvas;
        private FreeCamera _free;
        private GameObject _boardGo;
        private CanvasRenderer _plank;
        private CanvasRenderer _pinnedRole;
        // The open scene's own main camera (an empty scene has one): off for the test, or Camera.main would be that one.
        private Camera[] _othersOff;

        [SetUp]
        public void SetUp()
        {
            _othersOff = Camera.allCameras.Where(_c => _c.CompareTag("MainCamera")).ToArray();
            foreach (Camera _other in _othersOff) _other.enabled = false;

            // Inactive: no Awake, the arbiter only keeps its books.
            _arbiterGo = new GameObject("Arbiter");
            _arbiterGo.SetActive(false);
            _arbiter = _arbiterGo.AddComponent<AvatarCameraArbiter>();
            _visibility = _arbiterGo.AddComponent<AvatarVisibilityController>();
            Wire("_embodiedCamera", _arbiterGo.AddComponent<AvatarEmbodiedCamera>());
            Wire("_visibility", _visibility);
            Wire("_reticle", _arbiterGo.AddComponent<ReticleInteractor>());

            _overlayGo = new GameObject("Overlay", typeof(Camera));
            _overlay = _overlayGo.GetComponent<Camera>();
            _overlay.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            _gameCameraGo = new GameObject("GameCamera", typeof(Camera)) { tag = "MainCamera" };
            _gameCamera = _gameCameraGo.GetComponent<Camera>();
            _gameCamera.transform.SetPositionAndRotation(new Vector3(3f, 7f, -2f), Quaternion.Euler(10f, 40f, 0f));
            _gameCamera.fieldOfView = 70f;
            _gameCamera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            _gameCamera.GetUniversalAdditionalCameraData().cameraStack.Add(_overlay);

            _canvasGo = new GameObject("Hud", typeof(Canvas));
            _canvas = _canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            // « Fin de tour » on the board's own canvas, next to the roles pinned on the cork.
            _boardGo = new GameObject("Board", typeof(Canvas));
            _boardGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            _plank = NewGraphic("Plank");
            _plank.gameObject.AddComponent<global::Board.UI.SkipButton>();
            _pinnedRole = NewGraphic("Role");

            _free = FreeCamera.Create(_arbiter);
        }

        private CanvasRenderer NewGraphic(string _name)
        {
            var _go = new GameObject(_name, typeof(RectTransform), typeof(CanvasRenderer));
            _go.transform.SetParent(_boardGo.transform, false);
            return _go.GetComponent<CanvasRenderer>();
        }

        [TearDown]
        public void TearDown()
        {
            _free.Exit("test-end");
            Object.DestroyImmediate(_free.gameObject);
            Object.DestroyImmediate(_canvasGo);
            Object.DestroyImmediate(_boardGo);
            Object.DestroyImmediate(_gameCameraGo);
            Object.DestroyImmediate(_overlayGo);
            Object.DestroyImmediate(_arbiterGo);
            PauseMenuInput.FreeCameraOn = false;
            foreach (Camera _other in _othersOff) _other.enabled = true;
        }

        private void Wire(string _field, object _value) => typeof(AvatarCameraArbiter)
            .GetField(_field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(_arbiter, _value);

        private static FreeCameraFlight Fly(FreeCameraControls _controls, float _seconds, int _framesPerSecond = 60)
        {
            var _flight = new FreeCameraFlight();
            _flight.Begin(Vector3.zero, Quaternion.identity, 60f);
            for (int _i = 0; _i < Mathf.RoundToInt(_seconds * _framesPerSecond); _i++) _flight.Step(_controls, 1f / _framesPerSecond);
            return _flight;
        }

        [Test]
        public void Film_StartsFromTheGamesView_WithoutItsCanvasesNorItsStack()
        {
            _free.Enter();

            Assert.That(_free.IsOn, Is.True);
            Assert.That(Vector3.Distance(_free.View.transform.position, _gameCamera.transform.position), Is.LessThan(1e-3f));
            Assert.That(Quaternion.Angle(_free.View.transform.rotation, _gameCamera.transform.rotation), Is.LessThan(0.01f));
            Assert.That(_free.View.fieldOfView, Is.EqualTo(70f).Within(1e-3f));
            Assert.That(_free.View.GetUniversalAdditionalCameraData().renderPostProcessing, Is.True);
            Assert.That(_free.View.cullingMask & (1 << global::Presentation.ScreenUiLayer.Index), Is.Zero, "what is glued to the player's screen");
            Assert.That(_gameCamera.cullingMask, Is.Zero, "the game's camera draws nothing meanwhile");
            Assert.That(_gameCamera.enabled, Is.True, "and stays Camera.main");
            Assert.That(_gameCamera.GetUniversalAdditionalCameraData().cameraStack, Is.Empty);
            Assert.That(_canvas.targetDisplay, Is.Not.Zero);
            Assert.That(_canvas.enabled, Is.True, "a canvas' own switch belongs to the game");
            Assert.That(Shader.GetGlobalInt("_CdpOutlinesHidden"), Is.EqualTo(1));
            Assert.That(_plank.cull, Is.True, "Fin de tour floats over the board");
            Assert.That(_pinnedRole.cull, Is.False, "the cork and its roles are the room's");
        }

        [Test]
        public void Leaving_GivesTheGameItsPictureAndItsInterfaceBack()
        {
            int _mask = _gameCamera.cullingMask;
            _free.Enter();
            _free.Exit("test");

            Assert.That(_free.View.enabled, Is.False);
            Assert.That(_gameCamera.cullingMask, Is.EqualTo(_mask));
            Assert.That(_gameCamera.GetUniversalAdditionalCameraData().renderPostProcessing, Is.True);
            Assert.That(_gameCamera.GetUniversalAdditionalCameraData().cameraStack, Is.EqualTo(new[] { _overlay }));
            Assert.That(_canvas.targetDisplay, Is.Zero);
            Assert.That(Shader.GetGlobalInt("_CdpOutlinesHidden"), Is.Zero);
            Assert.That(_plank.cull, Is.False);
            Assert.That(PauseMenuInput.GamePaused, Is.False);
            Assert.That(_arbiter.WantsLockedCursor, Is.False, "the board view's free cursor is back");
        }

        [Test]
        public void WhileFilming_TheGameTakesNoKey_AndEscapeIsTheCameras()
        {
            object _menu = new();
            _free.Enter();

            Assert.That(PauseMenuInput.GamePaused, Is.True);
            Assert.That(_arbiter.IsOverlayOpenBesides(_menu), Is.True, "Escape does not open the pause menu under it");
            Assert.That(_arbiter.IsOverlayOpenAbovePause, Is.True, "nor closes the one already open");
            Assert.That(_arbiter.WantsLockedCursor, Is.True);
        }

        // The film starts in the player's own head: the cat is in the picture once the camera is out of it, never at night.
        [Test]
        public void OwnCat_IsFilmedByDayOnly_AndHiddenAgainOnLeaving()
        {
            FieldInfo _mode = typeof(AvatarCameraArbiter).GetField("_currentMode", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo _shown = typeof(AvatarVisibilityController).GetField("_localBodyOverride", BindingFlags.NonPublic | BindingFlags.Instance);

            _mode.SetValue(_arbiter, CameraMode.Embodied);
            _free.Enter();
            Assert.That(_shown.GetValue(_visibility), Is.False, "still in its head");
            _arbiter.SetOwnCatFilmed(true);
            Assert.That(_shown.GetValue(_visibility), Is.True);
            _free.Exit("test");
            Assert.That(_shown.GetValue(_visibility), Is.False);

            _mode.SetValue(_arbiter, CameraMode.Board);
            _free.Enter();
            _arbiter.SetOwnCatFilmed(true);
            Assert.That(_shown.GetValue(_visibility), Is.False, "at night nobody is seen");
        }

        [Test]
        public void Forward_GoesWhereTheCameraLooks_AndEasesInAndOut()
        {
            var _flight = new FreeCameraFlight();
            _flight.Begin(Vector3.zero, Quaternion.Euler(0f, 90f, 0f), 60f);
            var _forward = new FreeCameraControls { Move = Vector3.forward };
            _flight.Step(_forward, 1f / 60f);
            float _firstStep = _flight.Position.x;
            for (int _i = 0; _i < 119; _i++) _flight.Step(_forward, 1f / 60f);
            float _before = _flight.Position.x;
            _flight.Step(_forward, 1f / 60f);
            float _cruise = _flight.Position.x - _before;

            Assert.That(_firstStep, Is.LessThan(0.25f * _cruise), "no jerk at the start");
            Assert.That(_cruise * 60f, Is.EqualTo(FreeCameraFlight.DefaultSpeed).Within(0.1f));
            Assert.That(Mathf.Abs(_flight.Position.y) + Mathf.Abs(_flight.Position.z), Is.LessThan(1e-3f));

            float _released = _flight.Position.x;
            for (int _i = 0; _i < 180; _i++) _flight.Step(default, 1f / 60f);
            Assert.That(_flight.Position.x - _released, Is.InRange(1f, 5f), "it glides to a stop");
        }

        [Test]
        public void Flight_IsTheSameAtAnyFrameRate()
        {
            var _controls = new FreeCameraControls { Move = new Vector3(0.5f, 1f, 1f) };
            Vector3 _slow = Fly(_controls, 2f, 30).Position;
            Vector3 _fast = Fly(_controls, 2f, 144).Position;
            Assert.That(Vector3.Distance(_slow, _fast), Is.LessThan(0.03f * _fast.magnitude));
        }

        [Test]
        public void TopView_BecomesAFlyableView()
        {
            var _flight = new FreeCameraFlight();
            _flight.Begin(Vector3.up * 30f, Quaternion.Euler(90f, 0f, 0f), 60f);
            Assert.That(Vector3.Angle(_flight.Rotation * Vector3.forward, Vector3.down), Is.LessThan(1.5f));
            for (int _i = 0; _i < 120; _i++) _flight.Step(new FreeCameraControls { Look = new Vector2(0f, 1000f) }, 1f / 60f);
            Assert.That(Vector3.Angle(_flight.Rotation * Vector3.forward, Vector3.up), Is.LessThan(1.5f), "never over the top");
        }

        [Test]
        public void Wheel_ChangesTheSpeedOrTheZoom_WithinBounds()
        {
            Assert.That(Fly(new FreeCameraControls { SpeedSteps = 1f }, 2f).Speed, Is.EqualTo(FreeCameraFlight.MaxSpeed));
            Assert.That(Fly(new FreeCameraControls { SpeedSteps = -1f }, 2f).Speed, Is.EqualTo(FreeCameraFlight.MinSpeed));
            Assert.That(Fly(new FreeCameraControls { ZoomSteps = 1f }, 3f).FieldOfView, Is.EqualTo(FreeCameraFlight.MinFieldOfView).Within(0.1f));
            Assert.That(Fly(new FreeCameraControls { ZoomSteps = -1f }, 3f).FieldOfView, Is.EqualTo(FreeCameraFlight.MaxFieldOfView).Within(0.1f));
        }
    }
}
