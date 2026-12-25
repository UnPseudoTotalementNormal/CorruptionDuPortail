#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using Characters;
using FX.Letter;
using GameLogic;
using GameLogic.GameStates;
using TMPro;
using UnityEngine;

namespace Autoplay
{
    /// <summary>
    /// The burning letter (<see cref="LetterSendOff"/>), host only: <c>-autoplay-letter-burn candle,front</c> holds the
    /// first night on the host's own turn and sends one real anonymous message per word, through the real panel (<c>front</c>:
    /// as if the candle were not on the table yet); <c>candle-asleep</c> sends it while another one plays (dark table, candle
    /// out). Each one is journalled <c>letter.film</c> just before it is sent (film it with <c>-autoplay-record letter.film:4.5</c>), then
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
            if (_seat == null || !_seat.isAwakened.Value)
            {
                return;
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
            TMP_InputField _input = _panel.GetComponentInChildren<TMP_InputField>(true);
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
                _panel.TryOpenPanel();
                _input.text = "Luma a menti hier soir.";
                yield return new WaitForSeconds(1f);
                Journal.Record("letter.film", _word);
                yield return new WaitForSeconds(0.35f);
                _panel.TrySendMessageToServer();
                yield return new WaitForSeconds(1f);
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
    }
}
#endif
