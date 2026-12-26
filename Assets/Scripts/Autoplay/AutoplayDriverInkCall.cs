#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using GameLogic;
using GameLogic.GameStates;
using Presentation;
using UI.BoardUI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Autoplay
{
    /// <summary>
    /// The Messager's call on this process's screen (<see cref="InkCallPhone"/>): when the old phone rings for the seat it plays,
    /// it picks up after a moment, by a real click with <c>-autoplay-real-input</c>, or lets it ring with
    /// <c>-autoplay-ink-answer no</c>. Journal: <c>ink.shelf out|in</c>, <c>ink.ring</c>, <c>ink.answer ok|miss|lost</c> (lost: it stopped ringing first),
    /// <c>phone.sound ring|pick-up|hang-up|shelf-out|shelf-in</c> (each sound when the game starts it, <c>clock=</c> as for the power objects). Captures
    /// (with <c>-autoplay-turn-captures</c>): <c>ink-ring-*</c> while it rings, <c>ink-line-*</c> on the line.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private const float InkAnswerAfter = 3.2f; // the shelf is out (1.9 s) and it has rung in its place

        private InkCallPhone inkPhone;
        private bool inkWasRinging;
        private bool inkWasOut;
        private int inkRings;

        private void UpdateInkCall(GameState _state)
        {
            if (inkPhone == null)
            {
                inkPhone = FindAnyObjectByType<InkCallPhone>();
                if (inkPhone == null) return;
                inkPhone.onSound += _sound => Journal.Record("phone.sound",
                    FormattableString.Invariant($"{_sound} game={Time.time:0.000} clock={MixerClock()}"));
            }
            if (inkPhone.IsOut != inkWasOut)
            {
                inkWasOut = inkPhone.IsOut;
                Journal.Record("ink.shelf", inkWasOut ? "out" : "in");
            }
            bool _ringing = inkPhone.IsRinging;
            if (_ringing == inkWasRinging) return;
            inkWasRinging = _ringing;
            Journal.Record("ink.ring", $"{(_ringing ? "on" : "off")} seat={characterManager.GetLocalClientId()}");
            if (_ringing) StartCoroutine(InkPickUp(++inkRings));
        }

        private IEnumerator InkPickUp(int _ring)
        {
            if (options.turnCaptures)
            {
                foreach (float _wait in new[] { 0.35f, 0.4f, 0.35f, 1.3f })
                {
                    yield return new WaitForSeconds(_wait);
                    yield return SaveClean($"ink-ring-{_ring}-{Time.frameCount}");
                }
            }
            else
            {
                yield return new WaitForSeconds(InkAnswerAfter);
            }
            if (string.Equals(options.inkAnswer, "no", StringComparison.OrdinalIgnoreCase))
            {
                Journal.Record("ink.answer", "let-ring");
                yield break;
            }
            // A choice open over the board keeps the click for itself: he picks up once he has chosen, as a player does.
            while (inkPhone.IsRinging && ((options.realInput != null && inputBusy)
                   || (CardPickerManager.instance != null && CardPickerManager.instance.IsPickerActive))) yield return null;
            if (!inkPhone.IsRinging)
            {
                Journal.Record("ink.answer", "lost");
                yield break;
            }
            bool _clicked = false;
            if (options.realInput != null)
            {
                inputBusy = true;
                yield return ClickTarget(inkPhone.AnswerTarget, "ink-answer", () => inkPhone.IsOnTheLine).ToCoroutine(_ok => _clicked = _ok);
                inputBusy = false;
            }
            else
            {
                ExecuteEvents.Execute(inkPhone.AnswerTarget, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            }
            float _until = Time.realtimeSinceStartup + 3f;
            while (inkPhone.IsRinging && Time.realtimeSinceStartup < _until) yield return null;
            Journal.Record("ink.answer", $"{(inkPhone.IsOnTheLine ? "ok" : inkPhone.IsRinging ? "miss" : "lost")} clicked={_clicked}");
            if (!options.turnCaptures) yield break;
            foreach (float _wait in new[] { 0.3f, 0.7f, 1.5f })
            {
                yield return new WaitForSeconds(_wait);
                yield return SaveClean($"ink-line-{_ring}-{Time.frameCount}");
            }
        }
    }
}
#endif
