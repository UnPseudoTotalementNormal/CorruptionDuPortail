#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using Avatars;
using Cysharp.Threading.Tasks;
using GameLogic;
using GameLogic.GameStates;
using Smartphone;
using UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Autoplay
{
    /// <summary>
    /// The team's free camera (<c>-autoplay-tour-free-camera</c>, real input): in the lobby, on the first night, at the first
    /// vote and during the first chaining, the real shortcut (Ctrl + Shift + F10), a flight with the real keys and mouse, then
    /// back with Escape or the shortcut. Checks what a film needs (nothing of the interface left, the player's cat and the game's camera where they
    /// were, no key reaching the game) and that everything is given back. Journal <c>tour.free-camera-*</c>.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private readonly HashSet<string> freeCameraDone = new();

        private bool UpdateFreeCameraTour(GameState _state)
        {
            if (!options.tourFreeCamera || options.realInput == null || inputBusy)
            {
                return false;
            }
            string _phase = _state is LobbyState ? "lobby" : _state is AwakeningState ? "night" : _state is VoteState ? "day"
                : _state is ChainingState ? "chaining" : null;
            if (_phase == null || freeCameraDone.Contains(_phase) || Time.time - stateEnterGameTime < (_phase == "day" ? 3f : 1f)
                || AvatarManager.For(networkManager)?.GetAvatar(networkManager.LocalClientId) == null)
            {
                return false;
            }
            freeCameraDone.Add(_phase);
            inputBusy = true;
            if (_state is VoteState _vote) _vote.voteTimer = Mathf.Max(_vote.voteTimer, 90f);
            RunFreeCameraTour(_phase).Forget();
            return true;
        }

        private async UniTaskVoid RunFreeCameraTour(string _phase)
        {
            string _step = $"free-camera-{_phase}";
            try
            {
                var _free = FindAnyObjectByType<FreeCamera>();
                var _tablet = FindAnyObjectByType<SmartphoneController>();
                PanelComponent _pause = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_p => _p.name == "PausePanel");
                Transform _cat = AvatarManager.For(networkManager).GetAvatar(networkManager.LocalClientId).transform;
                Camera _main = Camera.main;
                if (_free == null || _main == null || _pause == null || _tablet == null)
                {
                    TourStep(_step, false, $"free={_free != null} main={_main != null} pause={_pause != null} tablet={_tablet != null}");
                    return;
                }
                int _mask = _main.cullingMask;
                int _stack = _main.GetUniversalAdditionalCameraData().cameraStack.Count;
                bool _tabletOpen = _tablet.IsOpen;
                capture.Request($"tour-{_step}-before", 0f);
                await FreeCameraWait(0.3f);

                TourStep($"{_step}-on", await PressFreeCameraShortcut($"{_step}-on", () => _free.IsOn));
                if (!_free.IsOn)
                {
                    return;
                }
                Vector3 _start = _free.View.transform.position;
                Vector3 _mainStart = _main.transform.position;
                Vector3 _catStart = _cat.position;
                if (_phase != "chaining") await FreeCameraWait(0.5f);
                capture.Request($"tour-{_step}-start", 0f);
                await FreeCameraWait(0.3f);
                if (_phase == "chaining")
                {
                    // The moment itself, from beside the player's chair (Shift: three times faster): the lift, the card, the fall.
                    await FreeCameraHold(0.6f, new Vector2(-500f, -40f), Key.D, Key.E, Key.LeftShift);
                    for (int _i = 0; _i < 14 && CurrentState is ChainingState; _i++)
                    {
                        capture.Request($"tour-{_step}-moment{_i:00}", 0f);
                        await FreeCameraWait(0.6f);
                    }
                    TourStep($"{_step}-back", await PressKeyFor(Key.Escape, $"{_step}-off", () => !_free.IsOn));
                    return;
                }

                // Back and up, the look brought down on the room meanwhile.
                // At night from the top view: down to the table, the look raised to it.
                if (_phase == "night") await FreeCameraHold(0.8f, new Vector2(0f, 420f), Key.Q);
                else await FreeCameraHold(1.6f, new Vector2(0f, -90f), Key.S, Key.E);
                float _flown = Vector3.Distance(_free.View.transform.position, _start);
                capture.Request($"tour-{_step}-flown", 0.5f);
                await FreeCameraWait(0.8f);

                // Sideways, turning: another angle on the room.
                await FreeCameraHold(1.2f, new Vector2(300f, 0f), Key.A, _phase == "night" ? Key.S : Key.E);
                capture.Request($"tour-{_step}-side", 0.5f);
                await FreeCameraWait(0.8f);
                TourStep($"{_step}-flight", _flown > 5f, $"metres={_flown:0.0}");
                float _catMoved = Vector3.Distance(_cat.position, _catStart);
                float _mainMoved = Vector3.Distance(_main.transform.position, _mainStart);
                TourStep($"{_step}-game-still", _catMoved < 0.5f && _mainMoved < 0.5f && Camera.main == _main,
                    $"cat={_catMoved:0.00} gameCamera={_mainMoved:0.00}");

                float _fov = _free.View.fieldOfView;
                await VirtualInput.KeyDown(Key.LeftCtrl).WithCancellation(Cancel);
                for (int _i = 0; _i < 4; _i++) await VirtualInput.Scroll(new Vector2(0f, 1f)).WithCancellation(Cancel);
                await VirtualInput.KeyUp(Key.LeftCtrl).WithCancellation(Cancel);
                await FreeCameraWait(1f);
                capture.Request($"tour-{_step}-zoom", 0f);
                TourStep($"{_step}-zoom", _free.View.fieldOfView < 0.75f * _fov, $"fov={_fov:0.0} to={_free.View.fieldOfView:0.0}");

                List<string> _left = CanvasesOnScreen();
                TourStep($"{_step}-clean", _left.Count == 0, $"left={string.Join(",", _left)}");

                await VirtualInput.PressKey(Key.Tab).WithCancellation(Cancel);
                await VirtualInput.PressKey(Key.Enter).WithCancellation(Cancel);
                await FreeCameraWait(0.4f);
                TourStep($"{_step}-keys-blocked", _tablet.IsOpen == _tabletOpen && _free.IsOn, $"tablet={_tablet.IsOpen} before={_tabletOpen}");

                bool _off = _phase == "night"
                    ? await PressFreeCameraShortcut($"{_step}-off", () => !_free.IsOn)
                    : await PressKeyFor(Key.Escape, $"{_step}-off", () => !_free.IsOn);
                await FreeCameraWait(0.5f);
                capture.Request($"tour-{_step}-back", 0f);
                int _stackAfter = _main.GetUniversalAdditionalCameraData().cameraStack.Count;
                bool _displays = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None).All(_c => _c.targetDisplay == 0);
                TourStep($"{_step}-back", _off && !_pause.isPanelOpen && _main.cullingMask == _mask && _stackAfter == _stack && _displays
                                          && !UI.KeyHints.PauseMenuInput.GamePaused,
                    $"off={_off} pause={_pause.isPanelOpen} mask={_main.cullingMask == _mask} stack={_stackAfter}/{_stack} displays={_displays}");
                await FreeCameraWait(0.3f);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception _exception)
            {
                Journal.Record("tour.error", $"{_exception.GetType().Name}: {_exception.Message}");
                Debug.LogException(_exception);
            }
            finally
            {
                VirtualInput?.ReleaseAll();
                inputBusy = false;
            }
        }

        private async UniTask FreeCameraWait(float _seconds)
            => await UniTask.Delay(TimeSpan.FromSeconds(_seconds), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);

        private async UniTask<bool> PressFreeCameraShortcut(string _action, Func<bool> _effect)
        {
            await VirtualInput.KeyDown(Key.LeftCtrl).WithCancellation(Cancel);
            await VirtualInput.KeyDown(Key.LeftShift).WithCancellation(Cancel);
            bool _done = await PressKeyFor(Key.F10, _action, _effect);
            await VirtualInput.KeyUp(Key.LeftShift).WithCancellation(Cancel);
            await VirtualInput.KeyUp(Key.LeftCtrl).WithCancellation(Cancel);
            return _done;
        }

        // Keys held together while the mouse moves by _look pixels per second.
        private async UniTask FreeCameraHold(float _seconds, Vector2 _look, params Key[] _keys)
        {
            foreach (Key _key in _keys) await VirtualInput.KeyDown(_key).WithCancellation(Cancel);
            float _until = Time.realtimeSinceStartup + _seconds;
            while (Time.realtimeSinceStartup < _until) await VirtualInput.Look(_look * Time.unscaledDeltaTime).WithCancellation(Cancel);
            await VirtualInput.Look(Vector2.zero).WithCancellation(Cancel);
            foreach (Key _key in _keys) await VirtualInput.KeyUp(_key).WithCancellation(Cancel);
        }

        // Overlay canvases still drawn over the film, the day's black apart (the table leaves under it).
        private static List<string> CanvasesOnScreen()
            => FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(_c => _c.enabled && _c.isRootCanvas && _c.renderMode == RenderMode.ScreenSpaceOverlay && _c.targetDisplay == 0
                             && _c.GetComponentInParent<Presentation.DayTableTransition>() == null)
                .Select(_c => _c.name).ToList();
    }
}
#endif
