#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using Characters;
using Cysharp.Threading.Tasks;
using FX.Letter;
using GameLogic;
using GameLogic.GameStates;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Autoplay
{
    /// <summary>
    /// The burning letter (<see cref="LetterSendOff"/>), host only: <c>-autoplay-letter-burn candle,front</c> holds the
    /// first night on the host's own turn and sends one real anonymous message per word, through the real panel (<c>front</c>:
    /// as if the candle were not on the table yet); <c>candle-asleep</c> sends it while another one plays (dark table, candle
    /// out); <c>hand</c> is written and sent with the virtual mouse, the sheet pulled into the envelope. Each one is journalled <c>letter.film</c> just before it is sent (film it with <c>-autoplay-record letter.film:10</c>), then
    /// <c>letter.gone</c> says whether the envelope left the table. The night goes on afterwards.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private bool letterStarted;
        private bool letterHeld;
        private AwakeningState letterNight;

        // The night is held for minutes on purpose: the runner must not take it for a stuck game.
        internal static string LetterNight(Unpseudo.Autoplay.AutoplayConfig _config)
        {
            string _words = _config.Option("letter-burn");
            if (!string.IsNullOrEmpty(_words)) _config.stallRealSeconds = Mathf.Max(_config.stallRealSeconds, 1800f);
            return _words;
        }

        // The host's seat writes before it plays (a choice open over the board refuses the letter), and nobody plays while it does.
        private bool LetterComesFirst(ulong _seat) =>
            letterHeld || (!letterStarted && !string.IsNullOrEmpty(options.letterBurn) && networkManager.IsServer && _seat == networkManager.LocalClientId);

        private void UpdateLetter(GameState _state)
        {
            if (letterHeld && letterNight != null)
            {
                letterNight.currentAwakeningTimer = letterNight.currentAwakeningMaxTime * 0.7f;
            }
            if (letterStarted || string.IsNullOrEmpty(options.letterBurn) || _state is not AwakeningState _night || !networkManager.IsServer)
            {
                return;
            }
            Character _seat = characterManager.GetCharacters(false)
                .FirstOrDefault(_c => _c && _c.ownerClientId.Value == networkManager.LocalClientId);
            if (_seat == null || !_seat.isAwakened.Value || inputBusy || turns.Values.Any(_t => _t.active != null))
            {
                return; // another seat still has the mouse
            }
            letterStarted = letterHeld = true;
            letterNight = _night;
            inputBusy = true;
            Possess(networkManager.LocalClientId);
            StartCoroutine(LetterTour(_seat));
        }

        private IEnumerator LetterTour(Character _seat)
        {
            var _letter = FindAnyObjectByType<LetterSendOff>(FindObjectsInactive.Include);
            var _panel = FindAnyObjectByType<SendMessagePanel>(FindObjectsInactive.Include);
            var _writing = _panel.GetComponent<LetterWriting>();
            Debug.developerConsoleEnabled = false; // an editor's connection error would cover the letter
            yield return new WaitForSeconds(5f); // the parchment of the turn, the lamp, the candle made new
            foreach (string _word in options.letterBurn.Split(',').Select(_w => _w.Trim()))
            {
                string[] _parts = _word.Split('-');
                _letter.WithoutCandle = _parts[0] == "front";
                bool _asleep = _parts.Length > 1 && _parts[1] == "asleep";
                if (_asleep == _seat.isAwakened.Value)
                {
                    if (_asleep) _seat.SleepCharacterServerRpc(); else _seat.AwakenCharacterServerRpc();
                    yield return new WaitForSeconds(6f);
                }
                _seat.hasSentMessageThisTurn.Value = false;
                _seat.messageLeft.Value = 1;
                yield return new WaitForSeconds(0.5f);
                if (_parts[0] == "hand")
                {
                    bool _written = false;
                    WriteByHand(_writing).ContinueWith(() => _written = true).Forget();
                    while (!_written || _letter.IsBurning) yield return null;
                    yield return new WaitForSeconds(1.5f);
                    Journal.Record("letter.gone", $"{(GameObject.Find("Envelope3D_Send") ? "miss" : "ok")} {_word} left={_seat.messageLeft.Value}");
                    continue;
                }
                Journal.Record("letter.film", _word);
                yield return new WaitForSeconds(0.35f);
                _panel.TryOpenPanel();
                while (_writing.Now == LetterWriting.Step.Opening) yield return null;
                const string _text = "Luma a menti hier soir.";
                for (int i = 1; i <= _text.Length; i++) // typed letter by letter, as a player does
                {
                    _writing.Field.text = _text.Substring(0, i);
                    yield return new WaitForSeconds(0.045f);
                }
                yield return new WaitForSeconds(0.6f);
                _panel.TrySendMessageToServer();
                while (_writing.IsOpen) yield return null;
                yield return new WaitForSeconds(0.2f);
                while (_letter.IsBurning) yield return null;
                yield return new WaitForSeconds(1.5f);
                bool _gone = !GameObject.Find("Envelope3D_Send");
                Journal.Record("letter.gone", $"{(_gone ? "ok" : "miss")} {_word} left={_seat.messageLeft.Value}");
            }
            _letter.WithoutCandle = false;
            letterHeld = false;
            inputBusy = false;
            Journal.Record("letter.done", options.letterBurn);
            if (options.letterOnly) Application.Quit(0);
        }

        // « hand » (needs -autoplay-real-input): the letter as a player handles it, the virtual mouse on the envelope and the sheet.
        // The words are set, not typed (a TMP field reads IMGUI events), everything else is real.
        private async UniTask WriteByHand(LetterWriting _writing)
        {
            string _words = "Luma a menti hier soir." + (char)10 + "Méfiez-vous.";
            UniTask<bool> Open(string _step) => ClickTarget(GameObject.Find("Envelope3D_Send"), _step, () => _writing.Now == LetterWriting.Step.Writing);
            UniTask Wait(float _seconds) => UniTask.Delay(System.TimeSpan.FromSeconds(_seconds), DelayType.DeltaTime, PlayerLoopTiming.Update, Cancel);
            GameObject _sheet = _writing.Field.gameObject;

            TourStep("letter-open", await Open("letter-open"));
            await Wait(0.3f);
            capture.Request("letter-blank", 0f);
            await Wait(0.3f);
            GameObject _send = _sheet.transform.parent.Find("SendButton").gameObject;
            await ClickAt(_send, RectTransformUtility.WorldToScreenPoint(null, _send.transform.position), "letter-send-blank", () => true);
            await Wait(0.2f);
            TourStep("letter-blank-stays", _writing.Now == LetterWriting.Step.Writing);
            _writing.Field.text = _words;
            await Wait(0.5f);
            capture.Request("letter-written", 0f);
            await Wait(0.3f);
            TourStep("letter-escape", await PressKeyFor(Key.Escape, "letter-escape", () => _writing.Now == LetterWriting.Step.Table));
            TourStep("letter-draft", await Open("letter-again") && _writing.Field.text == _words, $"kept={_writing.Field.text.Length}");
            var _hint = FindAnyObjectByType<UI.KeyHints.BackHintClick>();
            TourStep("letter-hint", _hint && await ClickTarget(_hint.gameObject, "letter-hint", () => _writing.Now == LetterWriting.Step.Table));
            await Open("letter-third");
            bool _left = await PullSheet(_writing, _sheet, 130f, "letter-half");
            TourStep("letter-half", !_left && _writing.Now == LetterWriting.Step.Writing && _writing.PullShare == 0f, $"now={_writing.Now} share={_writing.PullShare:0.00}");
            TourStep("letter-pull", await PullSheet(_writing, _sheet, 285f, "letter-pull"), $"now={_writing.Now}");
            while (_writing.IsOpen) await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
        }

        // Takes the sheet in its middle, pulls it down (pixels of a 1600 x 900 screen), lets go. True when it left for the envelope.
        private async UniTask<bool> PullSheet(LetterWriting _writing, GameObject _sheet, float _down, string _name)
        {
            Vector2 _from = RectTransformUtility.WorldToScreenPoint(null, _sheet.transform.position);
            await VirtualInput.MoveTo(_from, 0.2f).WithCancellation(Cancel);
            await VirtualInput.LeftDown().WithCancellation(Cancel);
            await VirtualInput.MoveTo(_from + Vector2.down * (_down * Screen.height / 900f), 0.7f).WithCancellation(Cancel);
            capture.Request(_name, 0f);
            await UniTask.Delay(System.TimeSpan.FromSeconds(0.3f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            Journal.Record("letter.pulled", $"{_name} share={_writing.PullShare:0.00}");
            await VirtualInput.LeftUp().WithCancellation(Cancel);
            await UniTask.Delay(System.TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            return _writing.Now == LetterWriting.Step.Sending;
        }
    }
}
#endif
