#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using Board;
using Cysharp.Threading.Tasks;
using GameLogic;
using GameLogic.GameStates;
using Presentation;
using UI.BoardUI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Autoplay
{
    /// <summary>
    /// « Moi » over the player's own card (<c>-autoplay-tour-me-mark</c>, real input). First night, top view: the pointer
    /// put on the card and taken away, twice (it lifts where it lies: the mark must not fade). First vote, from the chair:
    /// the head turned from side to side for a few seconds (only the view moves: the mark must not fade), the pointer again
    /// (freed for it), then the row of cards put away with key 1 and called back (the card itself leaves: the mark goes with
    /// it, then returns). Journal <c>tour.me-mark-*</c>, captures the same.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private const float MeMarkTurnSpeed = 330f; // pixels / s: some 40 degrees a second, a player looking around
        private bool meMarkDone;
        private bool meMarkNightDone;

        private bool UpdateMeMarkTour(GameState _state)
        {
            if (options.tourMeMark && !meMarkNightDone && options.realInput != null && !inputBusy && _state is AwakeningState)
            {
                meMarkNightDone = true;
                inputBusy = true; // at once: a bot's first click opens a choice of cards over the table
                RunMeMarkNight().Forget();
                return true;
            }
            if (!options.tourMeMark || meMarkDone || options.realInput == null || inputBusy || _state is not VoteState _vote)
            {
                return false;
            }
            meMarkDone = true;
            inputBusy = true; // at once: the bots vote within seconds and an early full vote ends the phase
            _vote.voteTimer = Mathf.Max(_vote.voteTimer, 90f);
            RunMeMarkTour().Forget();
            return true;
        }

        private async UniTaskVoid RunMeMarkTour()
        {
            try
            {
                await PrepareSeat(LocalSeat);
                await UniTask.Delay(TimeSpan.FromSeconds(4), DelayType.Realtime, PlayerLoopTiming.Update, Cancel); // the day comes up first
                var _rows = FindAnyObjectByType<DayScreenRows>();
                Card _card = _rows ? _rows.CardOf(LocalSeat) : null;
                CanvasGroup _mark = _card ? _card.visualComponents.meIconCard.GetComponent<CanvasGroup>() : null;
                if (_mark == null)
                {
                    TourStep("me-mark-still", false, $"rows={_rows != null} card={_card != null}");
                    return;
                }

                float _full = await MeMarkAfter(_mark, 2f);
                capture.Request("tour-me-mark-still", 0f);
                await FreeCameraWait(0.3f);
                TourStep("me-mark-still", _full > 0.5f, MeMarkAlpha(_full));

                float _yaw = Camera.main.transform.eulerAngles.y;
                float _least = await MeMarkWhileTurning(_mark, "tour-me-mark-turning", _yaw);
                TourStep("me-mark-turning", _least > 0.95f * _full && meMarkTurned > 20f,
                    $"{MeMarkAlpha(_least)} full={_full.ToString("0.00", CultureInfo.InvariantCulture)} turned={meMarkTurned:0}");

                // By day the pointer is free only over a menu or the tablet: freed here for a moment.
                CursorLockMode _lock = Cursor.lockState;
                Cursor.lockState = CursorLockMode.None;
                (float _dayLeast, int _dayOvers) = await MeMarkUnderPointer(_card, _mark, "tour-me-mark-day-over", new Vector2(0.5f, 0.7f));
                Cursor.lockState = _lock;
                TourStep("me-mark-day-over", _dayOvers == 2 && _dayLeast > 0.95f * _full, $"{MeMarkAlpha(_dayLeast)} overs={_dayOvers}");

                bool _closed = await PressKeyFor(Key.Digit1, "me-mark-row-away", () => !_rows.CardsOpen);
                float _away = await MeMarkAfter(_mark, 0.45f);
                TourStep("me-mark-card-leaves", _closed && _away < 0.5f * _full, MeMarkAlpha(_away));
                bool _open = await PressKeyFor(Key.Digit1, "me-mark-row-back", () => _rows.CardsOpen);
                float _back = await MeMarkAfter(_mark, 1.5f);
                capture.Request("tour-me-mark-back", 0f);
                await FreeCameraWait(0.3f);
                TourStep("me-mark-card-back", _open && _back > 0.95f * _full, MeMarkAlpha(_back));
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

        private async UniTaskVoid RunMeMarkNight()
        {
            try
            {
                await PrepareSeat(LocalSeat);
                await FreeCameraWait(4f); // the parchment of the night burns, the cards land
                await UniTask.WaitUntil(() => BoardManager.instance.CardsAtRest(), PlayerLoopTiming.Update, Cancel);
                Card _card = BoardManager.instance.visibleCards.Find(_c => DayScreenRows.SeatOf(_c) == LocalSeat);
                CanvasGroup _mark = _card ? _card.visualComponents.meIconCard.GetComponent<CanvasGroup>() : null;
                if (_mark == null)
                {
                    TourStep("me-mark-over", false, $"card={_card != null}");
                    return;
                }
                float _full = await MeMarkAfter(_mark, 1.5f);
                capture.Request("tour-me-mark-night", 0f);
                await FreeCameraWait(0.3f);
                (float _least, int _overs) = await MeMarkUnderPointer(_card, _mark, "tour-me-mark-over", new Vector2(0.5f, 0.98f));
                bool _clear = CardPickerManager.instance == null || !CardPickerManager.instance.IsPickerActive;
                TourStep("me-mark-over", _clear && _overs == 2 && _full > 0.5f && _least > 0.95f * _full,
                    $"{MeMarkAlpha(_least)} full={_full.ToString("0.00", CultureInfo.InvariantCulture)} overs={_overs} table={(_clear ? "clear" : "under-a-choice")}");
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

        // The pointer on the card and off it, twice: the least the mark was seen meanwhile, and how often the card was hovered.
        private async UniTask<(float least, int overs)> MeMarkUnderPointer(Card _card, CanvasGroup _mark, string _capture, Vector2 _off)
        {
            Vector2 _centre = Camera.main.WorldToScreenPoint(_card.transform.position);
            float _least = _mark.alpha;
            int _overs = 0;
            for (int _i = 0; _i < 2; _i++)
            {
                await VirtualInput.MoveTo(_centre, options.pointerMoveSeconds).WithCancellation(Cancel);
                _least = Mathf.Min(_least, await MeMarkLeast(_mark, 0.8f));
                if (_card.isPointerOver) _overs++;
                capture.Request($"{_capture}-{_i}", 0f);
                _least = Mathf.Min(_least, await MeMarkLeast(_mark, 0.4f));
                await VirtualInput.MoveTo(new Vector2(Screen.width * _off.x, Screen.height * _off.y), options.pointerMoveSeconds).WithCancellation(Cancel);
                _least = Mathf.Min(_least, await MeMarkLeast(_mark, 0.8f));
            }
            return (_least, _overs);
        }

        // The least the mark was seen over some seconds.
        private async UniTask<float> MeMarkLeast(CanvasGroup _mark, float _seconds)
        {
            float _least = _mark.alpha;
            for (float _until = Time.realtimeSinceStartup + _seconds; Time.realtimeSinceStartup < _until;)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
                _least = Mathf.Min(_least, _mark.alpha);
            }
            return _least;
        }

        private float meMarkTurned; // the widest the view got from where it started: the head really turned

        // The head turned right, left, right, back to the middle: the least the mark was seen meanwhile.
        private async UniTask<float> MeMarkWhileTurning(CanvasGroup _mark, string _capture, float _yaw)
        {
            float _least = _mark.alpha;
            int _shot = 0;
            foreach (float _seconds in new[] { 1f, -2f, 2f, -1f })
            {
                float _until = Time.realtimeSinceStartup + Mathf.Abs(_seconds);
                bool _taken = false;
                while (Time.realtimeSinceStartup < _until)
                {
                    float _pixels = Mathf.Sign(_seconds) * MeMarkTurnSpeed * Time.unscaledDeltaTime;
                    await VirtualInput.Look(new Vector2(_pixels, 0f)).WithCancellation(Cancel);
                    _least = Mathf.Min(_least, _mark.alpha);
                    meMarkTurned = Mathf.Max(meMarkTurned, Mathf.Abs(Mathf.DeltaAngle(_yaw, Camera.main.transform.eulerAngles.y)));
                    if (_taken || _until - Time.realtimeSinceStartup > 0.4f) continue;
                    _taken = true;
                    capture.Request($"{_capture}-{_shot++}", 0f);
                }
            }
            await VirtualInput.Look(Vector2.zero).WithCancellation(Cancel);
            return _least;
        }

        private async UniTask<float> MeMarkAfter(CanvasGroup _mark, float _seconds)
        {
            await FreeCameraWait(_seconds);
            return _mark.alpha;
        }

        private static string MeMarkAlpha(float _alpha) => "alpha=" + _alpha.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
#endif
