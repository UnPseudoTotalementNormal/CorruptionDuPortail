#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.Linq;
using Avatars;
using Cysharp.Threading.Tasks;
using GameLogic;
using GameLogic.GameStates;
using TMPro;
using UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Autoplay
{
    /// <summary>
    /// The mouse sensitivity of the options (<c>-autoplay-tour-mouse-sensitivity</c>, real input), from the chair at the
    /// first vote: the view turned by a known move of the mouse, then the pause menu, Affichage, the paw dragged to an end
    /// (and near the middle, where it catches), then the same move again: the view turns as much more as the number says.
    /// Nothing is left in the PlayerPrefs of the PC. Journal <c>tour.mouse-sensitivity-*</c>.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private const float MouseSensitivityMove = 100f; // pixels: 12° at the default speed, 48° at 4 (the seat stops at 75°)
        private bool mouseSensitivityDone;

        private bool UpdateMouseSensitivityTour(GameState _state)
        {
            if (!options.tourMouseSensitivity || mouseSensitivityDone || options.realInput == null || inputBusy || _state is not VoteState _vote)
            {
                return false;
            }
            mouseSensitivityDone = true;
            inputBusy = true; // at once: the bots vote within seconds and an early full vote ends the phase
            _vote.voteTimer = Mathf.Max(_vote.voteTimer, 90f);
            RunMouseSensitivityTour().Forget();
            return true;
        }

        private async UniTaskVoid RunMouseSensitivityTour()
        {
            bool _had = PlayerPrefs.HasKey(MouseSensitivity.Key);
            float _saved = PlayerPrefs.GetFloat(MouseSensitivity.Key, MouseSensitivity.Default);
            PanelComponent _panel = null;
            try
            {
                await PrepareSeat(LocalSeat);
                await UniTask.Delay(TimeSpan.FromSeconds(4), DelayType.Realtime, PlayerLoopTiming.Update, Cancel); // the day comes up first
                _panel = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_p => _p.name == "PausePanel");
                Transform _row = _panel ? FindInPause(_panel.transform, "MouseSensitivity") : null;
                Slider _slider = _row ? _row.GetComponentInChildren<Slider>(true) : null;
                TMP_Text _number = _row ? _row.Find("Number").GetComponent<TMP_Text>() : null;
                if (_slider == null || _number == null)
                {
                    TourStep("mouse-sensitivity-row", false, $"panel={_panel != null} row={_row != null}");
                    return;
                }

                float _normal = await TurnView();
                TourStep("mouse-sensitivity-normal", _normal > 5f, Degrees(_normal));

                if (!await OpenDisplayOptions(_panel, _row)) return;
                capture.Request("tour-mouse-sensitivity-rest", 0f);
                await FreeCameraWait(0.3f);
                TourStep("mouse-sensitivity-rest", _number.text is "1,00" or "1.00", $"number={_number.text}");

                await DragPaw(_slider, 0.32f, "tour-mouse-sensitivity-low");
                TourStep("mouse-sensitivity-low", MouseSensitivity.Factor < 0.9f && Shown(_number), $"number={_number.text}");
                await DragPaw(_slider, 0.515f, null);
                TourStep("mouse-sensitivity-catch", Mathf.Approximately(MouseSensitivity.Factor, 1f) && Shown(_number), $"number={_number.text}");
                await DragPaw(_slider, 1f, "tour-mouse-sensitivity-high");
                TourStep("mouse-sensitivity-high", Mathf.Approximately(MouseSensitivity.Factor, MouseSensitivity.Max) && Shown(_number),
                    $"number={_number.text}");

                TourStep("mouse-sensitivity-close", await PressKeyFor(Key.Escape, "mouse-sensitivity-close", () => !_panel.isPanelOpen));
                await FreeCameraWait(0.8f);
                float _fast = await TurnView();
                TourStep("mouse-sensitivity-fast", Mathf.Abs(_fast / _normal - MouseSensitivity.Max) < 0.2f,
                    $"{Degrees(_fast)} normal={_normal.ToString("0.0", CultureInfo.InvariantCulture)}");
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
                // The PC's player keeps their own choice (PlayerPrefs are shared by every process), the bots the default speed.
                if (_had) PlayerPrefs.SetFloat(MouseSensitivity.Key, _saved);
                else PlayerPrefs.DeleteKey(MouseSensitivity.Key);
                MouseSensitivity.UseForThisSession(MouseSensitivity.Default);
                VirtualInput?.ReleaseAll();
                if (_panel && _panel.isPanelOpen) _panel.ClosePanel();
                inputBusy = false;
            }
        }

        private async UniTask<bool> OpenDisplayOptions(PanelComponent _panel, Transform _row)
        {
            bool _open = await PressKeyFor(Key.Escape, "mouse-sensitivity-pause", () => _panel.isPanelOpen);
            await FreeCameraWait(0.6f);
            Transform _word = FindInPause(_panel.transform, "TabAffichage");
            _open = _open && await ClickTarget(_word ? _word.gameObject : null, "mouse-sensitivity-display", () => _row.gameObject.activeInHierarchy);
            TourStep("mouse-sensitivity-display", _open, $"pause={_panel.isPanelOpen}");
            await FreeCameraWait(0.3f);
            return _open;
        }

        // The view turned to the right by MouseSensitivityMove pixels, then back: degrees seen by the player's camera.
        private async UniTask<float> TurnView()
        {
            float _before = Camera.main.transform.eulerAngles.y;
            for (int _i = 0; _i < 10; _i++) await VirtualInput.Look(new Vector2(MouseSensitivityMove / 10f, 0f)).WithCancellation(Cancel);
            await VirtualInput.Look(Vector2.zero).WithCancellation(Cancel);
            await FreeCameraWait(0.6f);
            float _turned = Mathf.DeltaAngle(_before, Camera.main.transform.eulerAngles.y);
            for (int _i = 0; _i < 10; _i++) await VirtualInput.Look(new Vector2(-MouseSensitivityMove / 10f, 0f)).WithCancellation(Cancel);
            await VirtualInput.Look(Vector2.zero).WithCancellation(Cancel);
            await FreeCameraWait(0.6f);
            return _turned;
        }

        // The paw taken where it is and dropped at a place of the line (0 to 1), as a hand does; captured before it is let go.
        private async UniTask DragPaw(Slider _slider, float _to, string _capture)
        {
            Canvas _root = _slider.GetComponentInParent<Canvas>().rootCanvas;
            Camera _camera = _root.renderMode == RenderMode.ScreenSpaceOverlay ? null : _root.worldCamera;
            var _corners = new Vector3[4];
            ((RectTransform)_slider.transform).GetWorldCorners(_corners);
            Vector2 _min = RectTransformUtility.WorldToScreenPoint(_camera, _corners[0]);
            Vector2 _max = RectTransformUtility.WorldToScreenPoint(_camera, _corners[2]);
            Vector2 At(float _x) => new(Mathf.Lerp(_min.x, _max.x, _x), (_min.y + _max.y) * 0.5f);
            await VirtualInput.MoveTo(At(_slider.normalizedValue), options.pointerMoveSeconds).WithCancellation(Cancel);
            await VirtualInput.LeftDown().WithCancellation(Cancel);
            await VirtualInput.MoveTo(At(_to), 0.4f).WithCancellation(Cancel);
            await FreeCameraWait(0.2f);
            if (_capture != null)
            {
                capture.Request(_capture, 0f);
                await FreeCameraWait(0.3f);
            }
            await VirtualInput.LeftUp().WithCancellation(Cancel);
            await FreeCameraWait(0.2f);
        }

        // The number written is the factor used.
        private static bool Shown(TMP_Text _number) => _number.text.Replace(',', '.')
            == MouseSensitivity.Factor.ToString("0.00", CultureInfo.InvariantCulture);

        private static string Degrees(float _angle) => "degrees=" + _angle.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
#endif
