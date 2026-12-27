using System;
using System.Collections.Generic;
using System.Threading;
using Avatars;
using Cysharp.Threading.Tasks;
using FX.Candle;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Presentation
{
    /// <summary>
    /// T23, the day in first person (mockups jour-pov v1, choices in memory "T23"). When the day starts (the seated
    /// Embodied mode: the chainings, the vote and its recap) the cards fly from the table to the screen (<see cref="DayScreenRows"/>),
    /// then the dark swallows the table (T3): under the black the table and the cork disappear, the players move to the
    /// day's bigger circle (<see cref="AvatarManager.SetDayRing"/>), the vote candle goes down to the floor; when the cats'
    /// lights come back only the players are left, in a circle. The view is put on them under that same black, and never
    /// moves in sight: the mouse is the player's (Poyo 2026-11-04, replaces K2's rise).
    /// When the day ends its last picture, taken once, stays on screen and fades to black (Poyo, 2026-12-27) while everything
    /// changes behind it: the cats go, the room and the table come back, the view leaves the chair, the cards fly home.
    /// Local presentation only; reacts to the camera mode the arbiter broadcasts.
    /// </summary>
    public class DayTableTransition : MonoBehaviour
    {
        [SerializeField] private CameraModeChannel _cameraMode;
        [SerializeField] private DayScreenRows _rows;
        [SerializeField] private AvatarEmbodiedCamera _embodiedCamera;
        [SerializeField] private VoteCandle _voteCandle;
        [Tooltip("What disappears by day: the table, its board, the cork wall (and the round table trial option).")]
        [SerializeField] private List<GameObject> _tableParts = new();
        [Tooltip("World UI lying on the table that would float without it (the powers bar, the skip button).")]
        [SerializeField] private List<GameObject> _tableUi = new();
        [Tooltip("Seconds the cards fly before the dark comes.")]
        [SerializeField] private float _cardsFlightSeconds = 1.1f;
        [Tooltip("The fade to black when the day starts and inside it.")]
        [SerializeField] private float _toBlackSeconds = 0.35f;
        [Tooltip("The day's last picture fading to black when the night falls, then the black held before the light comes back.")]
        [SerializeField] private float _nightFallSeconds = 0.6f;
        [SerializeField] private float _nightHoldSeconds = 0.1f;
        [SerializeField] private float _blackHoldSeconds = 0.25f;
        [SerializeField] private float _fromBlackSeconds = 0.6f;
        [Tooltip("Sorting order of the black overlay (above the game's HUD, under the pause menu).")]
        [SerializeField] private int _overlaySortingOrder = 40;
        [Tooltip("The eye's height above the seat (metres) if the player's cat is not there to measure it.")]
        [SerializeField] private float _nightEyeHeight = 11.3f;

        private const int PictureSortingOrder = -100;
        private const float LongestStep = 0.08f; // the phase that changes takes a long frame: the fade does not jump by as much
        private static readonly int LampAirInPictureId = Shader.PropertyToID("_LampAirInPicture"); // read by LampAirFeature

        private readonly Dictionary<Renderer, bool> _renderers = new();
        private readonly Dictionary<Collider, bool> _colliders = new();
        private readonly Dictionary<GameObject, bool> _uiActive = new();
        private Image _black;
        private bool _day;
        private bool _tableHidden;
        private bool _covered; // this frame, before the day is known to be over
        private RawImage _picture;
        private RenderTexture _dayPicture;
        private float _nightRestPitch;
        private int _epoch;

        /// <summary>Whether the table is hidden right now (by day, once the dark has passed).</summary>
        public bool TableHidden => _tableHidden;

        /// <summary>The day's last picture is on screen, fading: what lies over it (the keys) stays the day's and fades with it.</summary>
        public static bool FadingTheDay { get; private set; }

        /// <summary>The day is set: the table gone and the dark over (T19 waits for it before the chained cat flies).</summary>
        public bool DaySettled => _day && _tableHidden && (_black == null || _black.color.a <= 0f);

        private void Awake()
        {
            Assert.IsNotNull(_cameraMode, "DayTableTransition._cameraMode is not wired — wire the CameraModeChannel asset.");
            Assert.IsNotNull(_rows, "DayTableTransition._rows is not wired — wire the DayScreenRows in GameScene.");
            Assert.IsNotNull(_embodiedCamera, "DayTableTransition._embodiedCamera is not wired — wire the AvatarEmbodiedCamera.");
            _nightRestPitch = _embodiedCamera != null ? _embodiedCamera.RestPitch : 35f;
            BuildOverlay();
        }

        // The day: the seated phases (Embodied: the morning chaining, the vote, its recap, the chaining after it). It
        // ends when the night starts.
        private void Update()
        {
            OnDayChanged(_cameraMode != null && _cameraMode.Current == CameraMode.Embodied);
            if (_covered)
            {
                _covered = false;
                if (_day) // the day goes on: nothing else would uncover it
                {
                    DropPicture();
                    SetBlack(0f);
                }
            }
        }

        private void OnEnable()
        {
            if (_cameraMode == null) return;
            _cameraMode.OnSeatedFirstPersonEnding += TakePicture;
            _cameraMode.OnChanged += OnModeChanged;
        }

        private void OnDisable()
        {
            if (_cameraMode == null) return;
            _cameraMode.OnSeatedFirstPersonEnding -= TakePicture;
            _cameraMode.OnChanged -= OnModeChanged;
        }

        // The day ends: the cats go, the room's walls come back and the view leaves the chair in one frame (the arbiter). Fading
        // the live view showed the grey empty room (2026-12-27): the day is photographed just before, once, and the photograph
        // fades. One extra picture at that moment, nothing the rest of the time.
        private void TakePicture()
        {
            if (!_tableHidden || _dayPicture != null)
            {
                return;
            }
            Camera _camera = Camera.main;
            string _refusal = _camera == null ? "no-camera"
                : _camera.cullingMask == 0 ? "free-camera"
                : SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ? "no-graphics"
                : null;
            var _request = new RenderPipeline.StandardRequest();
            if (_refusal == null && !RenderPipeline.SupportsRenderRequest(_camera, _request)) _refusal = "not-supported";
            if (_refusal != null)
            {
                Diagnostics.Logs.GameLog.Info("ui", "day.picture.refused", "reason", _refusal);
                return;
            }
            float _start = Time.realtimeSinceStartup;
            // No alpha channel: what the camera leaves in it would let the changing room show through.
            _dayPicture = RenderTexture.GetTemporary(_camera.pixelWidth, _camera.pixelHeight, 24, RenderTextureFormat.RGB111110Float,
                RenderTextureReadWrite.Default, Mathf.Max(1, UniversalRenderPipeline.asset != null ? UniversalRenderPipeline.asset.msaaSampleCount : 1));
            _request.destination = _dayPicture;
            // The glow under the lamp skips the cameras filming into a texture: it went out at the first picture of the fade.
            Shader.SetGlobalFloat(LampAirInPictureId, 1f);
            try
            {
                RenderPipeline.SubmitRenderRequest(_camera, _request);
            }
            finally
            {
                Shader.SetGlobalFloat(LampAirInPictureId, 0f);
            }
            _picture.texture = _dayPicture;
            _picture.enabled = true;
            FadingTheDay = true;
            _covered = true;
            Diagnostics.Logs.GameLog.Info("ui", "day.picture", "width", _dayPicture.width, "height", _dayPicture.height,
                "ms", (Time.realtimeSinceStartup - _start) * 1000f);
        }

        private void DropPicture()
        {
            FadingTheDay = false;
            if (_picture != null)
            {
                _picture.enabled = false;
                _picture.texture = null;
            }
            if (_dayPicture != null)
            {
                RenderTexture.ReleaseTemporary(_dayPicture);
                _dayPicture = null;
            }
        }

        // No picture of the day to fade: the dark is there at once instead.
        private void OnModeChanged(CameraMode _mode)
        {
            if (!_tableHidden || _mode == CameraMode.Embodied)
            {
                return;
            }
            _covered = true;
            if (_dayPicture == null) SetBlack(1f);
            Diagnostics.Logs.GameLog.Info("ui", "day.dark", "mode", _mode, "picture", _dayPicture != null);
        }

        /// <summary>
        /// The day's own dark, for a moment inside the day (T19: the chained cat goes back to its seat under it): to
        /// black, <paramref name="_underBlack"/>, a short hold, back. Ends early (light back) if the day ends meanwhile.
        /// </summary>
        public async UniTask BlackOutAsync(Action _underBlack, CancellationToken _ct)
        {
            int _run = _epoch;
            bool _done = false;
            try
            {
                if (!await Fade(1f, _toBlackSeconds, _run, _ct)) return;
                _underBlack?.Invoke();
                _done = true;
                if (!await Wait(_blackHoldSeconds, _run, _ct)) return;
                await Fade(0f, _fromBlackSeconds, _run, _ct);
            }
            finally
            {
                if (!_done)
                {
                    _underBlack?.Invoke();
                }
            }
        }

        private void OnDestroy()
        {
            _epoch++;
            DropPicture();
            // Playtests 28/11 to 01/12: leaving a game, the scene unloads and the table's own objects are already being
            // destroyed; showing them again logged « GameObjects can not be made active when they are being destroyed ».
            // They go with the scene: put the table back only when this component goes alone.
            if (!gameObject.scene.isLoaded)
            {
                Diagnostics.Logs.GameLog.Info("ui", "day.table.restore.skipped", "reason", "scene-unloading");
                return;
            }
            ShowTable(true);
        }

        private void OnDayChanged(bool _isDay)
        {
            if (_isDay == _day)
            {
                return;
            }
            _day = _isDay;
            int _run = ++_epoch;
            CancellationToken _alive = this.GetCancellationTokenOnDestroy();
            if (_isDay)
            {
                StartDay(_run, _alive).Forget();
            }
            else
            {
                EndDay(_run, _alive).Forget();
            }
        }

        private async UniTaskVoid StartDay(int _run, CancellationToken _alive)
        {
            Diagnostics.Logs.GameLog.Info("ui", "day.start");
            DropPicture();
            _rows.Enter();
            if (!await Wait(_cardsFlightSeconds, _run, _alive)) return;
            if (!await Fade(1f, _toBlackSeconds, _run, _alive)) return;
            ShowTable(false);
            AvatarManager _manager = AvatarManager.For(NetworkManager.Singleton);
            _embodiedCamera.SetRestPitch(_manager != null ? _manager.DayRestPitch : _nightRestPitch);
            if (!await Wait(_blackHoldSeconds, _run, _alive)) return;
            await Fade(0f, _fromBlackSeconds, _run, _alive);
        }

        private async UniTaskVoid EndDay(int _run, CancellationToken _alive)
        {
            Diagnostics.Logs.GameLog.Info("ui", "day.end");
            // The cards head back to the table at once: the night may deal its own right away (the chaining, the
            // portal), and a card dealt meanwhile must land on the table, not on screen. They are still flying when
            // the light comes back on the table.
            _rows.Exit();
            bool _hidden = _tableHidden;
            ShowTable(true);
            _embodiedCamera.SetRestPitch(_nightRestPitch);
            if (!_hidden)
            {
                SetBlack(0f);
                return;
            }
            // Behind the day's last picture, or already in the dark without one: the view goes back over the table meanwhile.
            if (_dayPicture == null) SetBlack(1f);
            if (!await Fade(1f, _nightFallSeconds, _run, _alive)) return;
            DropPicture();
            if (!await Wait(_nightHoldSeconds, _run, _alive)) return;
            await Fade(0f, _fromBlackSeconds, _run, _alive);
        }

        // ---- the table

        private void ShowTable(bool _show)
        {
            if (_show == !_tableHidden)
            {
                return;
            }
            _tableHidden = !_show;
            if (!_show)
            {
                _renderers.Clear();
                _colliders.Clear();
                _uiActive.Clear();
                foreach (GameObject _part in _tableParts)
                {
                    if (_part == null)
                    {
                        continue;
                    }
                    foreach (Renderer _renderer in _part.GetComponentsInChildren<Renderer>(true))
                    {
                        _renderers[_renderer] = _renderer.enabled;
                        _renderer.enabled = false;
                    }
                    // The cork wall's collider stood between the eye and the cats in front.
                    foreach (Collider _collider in _part.GetComponentsInChildren<Collider>(true))
                    {
                        _colliders[_collider] = _collider.enabled;
                        _collider.enabled = false;
                    }
                }
                foreach (GameObject _ui in _tableUi)
                {
                    if (_ui != null)
                    {
                        _uiActive[_ui] = _ui.activeSelf;
                        _ui.SetActive(false);
                    }
                }
            }
            else
            {
                foreach (KeyValuePair<Renderer, bool> _entry in _renderers)
                {
                    if (_entry.Key != null) _entry.Key.enabled = _entry.Value;
                }
                foreach (KeyValuePair<Collider, bool> _entry in _colliders)
                {
                    if (_entry.Key != null) _entry.Key.enabled = _entry.Value;
                }
                foreach (KeyValuePair<GameObject, bool> _entry in _uiActive)
                {
                    if (_entry.Key != null) _entry.Key.SetActive(_entry.Value);
                }
                _renderers.Clear();
                _colliders.Clear();
                _uiActive.Clear();
            }
            // The day's circle, under the same black (the candle below stands by the player's new seat).
            AvatarManager _avatars = AvatarManager.For(NetworkManager.Singleton);
            if (_avatars != null && _embodiedCamera != null)
            {
                _avatars.SetDayRing(!_show, _embodiedCamera.FieldOfView, _embodiedCamera.EyeHeightAboveSeat ?? _nightEyeHeight);
            }
            if (_voteCandle != null)
            {
                _voteCandle.SetOnFloor(!_show);
            }
            Diagnostics.Logs.GameLog.Info("ui", "day.table", "shown", _show);
        }

        // ---- the black

        private void BuildOverlay()
        {
            _black = Cover<Image>("DayTransitionBlack", _overlaySortingOrder);
            // Under the rest of the interface (keys, timer): it was not in the picture, it fades with it.
            _picture = Cover<RawImage>("DayLastPicture", PictureSortingOrder);
            _picture.enabled = false;
            SetBlack(0f);
        }

        // A canvas of its own over the whole screen, which takes no click.
        private T Cover<T>(string _name, int _order) where T : MaskableGraphic
        {
            var _canvasObject = new GameObject(_name, typeof(RectTransform), typeof(Canvas));
            _canvasObject.transform.SetParent(transform, false);
            var _canvas = _canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = _order;
            var _imageObject = new GameObject("Image", typeof(RectTransform), typeof(T));
            var _rect = (RectTransform)_imageObject.transform;
            _rect.SetParent(_canvasObject.transform, false);
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = Vector2.one;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
            var _graphic = _imageObject.GetComponent<T>();
            _graphic.raycastTarget = false;
            return _graphic;
        }

        private void SetBlack(float _alpha)
        {
            if (_black == null)
            {
                return;
            }
            _black.color = new Color(0f, 0f, 0f, _alpha);
            _black.enabled = _alpha > 0f;
        }

        private async UniTask<bool> Fade(float _to, float _seconds, int _run, CancellationToken _alive)
        {
            float _from = _black != null ? _black.color.a : 0f;
            float _time = 0f;
            while (_time < _seconds)
            {
                if (_run != _epoch) return false;
                _time += Mathf.Min(Time.unscaledDeltaTime, LongestStep);
                SetBlack(Mathf.Lerp(_from, _to, Mathf.SmoothStep(0f, 1f, _time / _seconds)));
                await UniTask.Yield(PlayerLoopTiming.Update, _alive);
            }
            if (_run != _epoch) return false;
            SetBlack(_to);
            return true;
        }

        private async UniTask<bool> Wait(float _seconds, int _run, CancellationToken _alive)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(_seconds), DelayType.UnscaledDeltaTime, cancellationToken: _alive);
            return _run == _epoch;
        }
    }
}
