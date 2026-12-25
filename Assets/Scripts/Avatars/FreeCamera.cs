#if UNITY_EDITOR || CDP_PLAYTEST_LOGS
using System.Collections.Generic;
using Diagnostics.Logs;
using Presentation;
using UI.KeyHints;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Avatars
{
    /// <summary>
    /// The free camera to film the game's cinematic (Wouh, 2026-12-08). A secret of the team: Ctrl + Shift + F10, written
    /// nowhere in the game, and absent from a public build (Editor and playtest builds only, like the bug report).
    /// Lobby and game: move with W A S D (Z Q S D on an AZERTY keyboard: the keys are read by place), E up, Q (A) down, the
    /// mouse to look, Shift faster, the wheel for the speed, Ctrl + wheel to zoom; the same keys or Escape to leave.
    ///
    /// It is a camera of its own, drawn over the game's, never the game's moved: the day's cards hang under
    /// <c>Camera.main</c> and the chained cat floats where that camera looks from. The game goes on as if the player were on
    /// their chair, for them and for the others, and is found again as it was. Meanwhile it takes no input
    /// (<see cref="PauseMenuInput.GamePaused"/>), its interface leaves the picture and the player's own cat is in it.
    /// </summary>
    // After everything that moves the game's camera, its cats and its screens in the frame.
    [DefaultExecutionOrder(9000)]
    public sealed class FreeCamera : MonoBehaviour
    {
        // Around the player's own eyes, in metres: their cat's head, seen from inside it, is only the back of its fur.
        private const float OwnHeadRadius = 8f;
        // Read by OutlineFeature: the outlines (pointed cat, my vote, a power I may use) are interface.
        private static readonly int OutlinesHiddenId = Shader.PropertyToID("_CdpOutlinesHidden");

        private readonly FreeCameraFlight _flight = new();
        private readonly ScreenInterfaceHider _interface = new();
        private readonly List<Camera> _gameOverlays = new();
        private AvatarCameraArbiter _arbiter;
        private DayScreenRows _dayRows;
        private Camera _camera;
        private Camera _gameCamera;
        private int _gameMask;
        private bool _gamePostProcessing;
        private float _enteredAt;

        public bool IsOn { get; private set; }

        /// <summary>The camera that films, null before the first use.</summary>
        public Camera View => _camera;

        /// <summary>Lane B: made by the arbiter, lives and dies with its scene.</summary>
        public static FreeCamera Create(AvatarCameraArbiter _arbiter)
        {
            var _free = new GameObject("FreeCamera").AddComponent<FreeCamera>();
            _free._arbiter = _arbiter;
            return _free;
        }

        private void Update()
        {
            Keyboard _keyboard = Keyboard.current;
            if (_keyboard == null)
            {
                return;
            }
            if (_keyboard.f10Key.wasPressedThisFrame && _keyboard.ctrlKey.isPressed && _keyboard.shiftKey.isPressed)
            {
                if (IsOn) Exit("shortcut");
                else Enter();
            }
            else if (IsOn && _keyboard.escapeKey.wasPressedThisFrame)
            {
                Exit("escape");
            }
            else if (IsOn && _keyboard.f8Key.wasPressedThisFrame)
            {
                Exit("bug-report"); // its window needs the cursor and the screen
            }
        }

        private void LateUpdate()
        {
            if (!IsOn)
            {
                return;
            }
            if (_gameCamera == null)
            {
                Exit("no-game-camera");
                return;
            }
            _flight.Step(ReadControls(), Time.unscaledDeltaTime);
            Apply();
            if (_arbiter != null)
            {
                _arbiter.SetOwnCatFilmed(Vector3.Distance(_flight.Position, _gameCamera.transform.position) > OwnHeadRadius);
            }
            if (_dayRows != null) _dayRows.FilmSpotlight();
            _interface.Hide();
        }

        private void OnDisable() => Exit("closed");

        /// <summary>Films from where the player looks now.</summary>
        internal void Enter()
        {
            if (IsOn)
            {
                return;
            }
            _gameCamera = Camera.main;
            if (_gameCamera == null)
            {
                GameLog.Warn("camera", "camera.free.refused", "reason", "no-game-camera");
                return;
            }
            IsOn = true;
            _enteredAt = Time.unscaledTime;
            if (_dayRows == null) _dayRows = FindAnyObjectByType<DayScreenRows>();
            _flight.Begin(_gameCamera.transform.position, _gameCamera.transform.rotation, _gameCamera.fieldOfView);
            TakePicture();
            Apply();

            PauseMenuInput.FreeCameraOn = true;
            if (_arbiter != null) _arbiter.SetFreeCamera(true);
            // The keys that fly would walk through the buttons from the last one clicked, or write in the chat.
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            _interface.Hide();
            Shader.SetGlobalInt(OutlinesHiddenId, 1);
            GameLog.Info("camera", "camera.free", "on", true, "position", _flight.Position, "speed", _flight.Speed,
                "canvases", _interface.CanvasCount, "panels", _interface.PanelCount);
        }

        /// <summary>Back to the player's own view.</summary>
        internal void Exit(string _reason)
        {
            if (!IsOn)
            {
                return;
            }
            IsOn = false;
            _interface.Restore();
            Shader.SetGlobalInt(OutlinesHiddenId, 0);
            GivePictureBack();
            PauseMenuInput.FreeCameraOn = false;
            if (_arbiter != null) _arbiter.SetFreeCamera(false);
            GameLog.Info("camera", "camera.free", "on", false, "reason", _reason, "seconds", Time.unscaledTime - _enteredAt,
                "position", _flight.Position, "speed", _flight.Speed, "fov", _flight.FieldOfView);
        }

        // The game's camera keeps its place, its field and its name (Camera.main) but draws nothing: neither the world nor
        // the cameras stacked on it (blur, cards to pick, tablet).
        private void TakePicture()
        {
            if (_camera == null)
            {
                _camera = gameObject.AddComponent<Camera>();
            }
            _camera.CopyFrom(_gameCamera);
            _camera.depth = _gameCamera.depth + 1f;
            // What is glued to the player's screen (the day's cards, the chat, the night's role sheet) stays out.
            if (ScreenUiLayer.Index >= 0) _camera.cullingMask &= ~(1 << ScreenUiLayer.Index);
            UniversalAdditionalCameraData _game = _gameCamera.GetUniversalAdditionalCameraData();
            CopyRendering(_game, _camera.GetUniversalAdditionalCameraData());
            _camera.enabled = true;

            _gameMask = _gameCamera.cullingMask;
            _gamePostProcessing = _game.renderPostProcessing;
            _gameOverlays.Clear();
            _gameOverlays.AddRange(_game.cameraStack);
            _gameCamera.cullingMask = 0;
            _game.renderPostProcessing = false;
            _game.cameraStack.Clear();
        }

        private void GivePictureBack()
        {
            if (_camera != null) _camera.enabled = false;
            if (_gameCamera == null) // its scene is gone
            {
                return;
            }
            UniversalAdditionalCameraData _game = _gameCamera.GetUniversalAdditionalCameraData();
            _gameCamera.cullingMask = _gameMask;
            _game.renderPostProcessing = _gamePostProcessing;
            foreach (Camera _overlay in _gameOverlays)
            {
                if (_overlay != null && !_game.cameraStack.Contains(_overlay)) _game.cameraStack.Add(_overlay);
            }
            _gameOverlays.Clear();
        }

        // Camera.CopyFrom leaves URP's own settings behind: without them the picture loses its post-processing.
        private static void CopyRendering(UniversalAdditionalCameraData _from, UniversalAdditionalCameraData _to)
        {
            _to.renderType = CameraRenderType.Base;
            _to.renderPostProcessing = _from.renderPostProcessing;
            _to.antialiasing = _from.antialiasing;
            _to.antialiasingQuality = _from.antialiasingQuality;
            _to.volumeLayerMask = _from.volumeLayerMask;
            _to.volumeTrigger = _from.volumeTrigger;
            _to.renderShadows = _from.renderShadows;
            _to.requiresDepthOption = _from.requiresDepthOption;
            _to.requiresColorOption = _from.requiresColorOption;
            _to.dithering = _from.dithering;
            _to.stopNaN = _from.stopNaN;
        }

        private void Apply()
        {
            _camera.transform.SetPositionAndRotation(_flight.Position, _flight.Rotation);
            _camera.fieldOfView = _flight.FieldOfView;
        }

        private static FreeCameraControls ReadControls()
        {
            var _controls = new FreeCameraControls();
            Keyboard _keyboard = Keyboard.current;
            if (_keyboard != null)
            {
                _controls.Move = new Vector3(Axis(_keyboard, Key.D, Key.A), Axis(_keyboard, Key.E, Key.Q), Axis(_keyboard, Key.W, Key.S));
                _controls.Fast = _keyboard.shiftKey.isPressed;
            }
            Mouse _mouse = Mouse.current;
            if (_mouse != null)
            {
                _controls.Look = _mouse.delta.ReadValue();
                float _wheel = _mouse.scroll.ReadValue().y;
                float _step = _wheel == 0f ? 0f : Mathf.Sign(_wheel);
                if (_keyboard != null && _keyboard.ctrlKey.isPressed) _controls.ZoomSteps = _step;
                else _controls.SpeedSteps = _step;
            }
            return _controls;
        }

        private static float Axis(Keyboard _keyboard, Key _plus, Key _minus)
            => (_keyboard[_plus].isPressed ? 1f : 0f) - (_keyboard[_minus].isPressed ? 1f : 0f);
    }
}
#endif
