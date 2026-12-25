#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Linq;
using CorruptionDuPortail.Domain;
using Cysharp.Threading.Tasks;
using GameLogic;
using GameLogic.GameStates;
using Presentation;
using TMPro;
using UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Autoplay
{
    /// <summary>
    /// The image quality of the options (<c>-autoplay-tour-image-quality</c>, real input), at the first vote: pause menu,
    /// Affichage, real clicks on « Qualité de l'image » through its four choices, the game drawn at each level (capture with the
    /// menu closed). Nothing is left in the PlayerPrefs of the PC. Journal <c>tour.image-quality-*</c>.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private bool imageQualityDone;

        private bool UpdateImageQualityTour(GameState _state)
        {
            if (!options.tourImageQuality || imageQualityDone || options.realInput == null || inputBusy || _state is not VoteState _vote)
            {
                return false;
            }
            imageQualityDone = true;
            inputBusy = true; // at once: the bots vote within seconds and an early full vote ends the phase
            _vote.voteTimer = Mathf.Max(_vote.voteTimer, 90f);
            RunImageQualityTour().Forget();
            return true;
        }

        private async UniTaskVoid RunImageQualityTour()
        {
            bool _had = PlayerPrefs.HasKey(ImageQuality.Key);
            int _saved = PlayerPrefs.GetInt(ImageQuality.Key, 0);
            ImageQualityChoice _before = ImageQuality.Choice;
            PanelComponent _panel = null;
            try
            {
                await PrepareSeat(LocalSeat);
                await UniTask.Delay(TimeSpan.FromSeconds(4), DelayType.Realtime, PlayerLoopTiming.Update, Cancel); // the day comes up first
                _panel = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_p => _p.name == "PausePanel");
                Transform _row = _panel ? FindInPause(_panel.transform, "ImageQuality") : null;
                TMP_Text _value = _row ? _row.Find("Value").GetComponent<TMP_Text>() : null;
                if (_value == null)
                {
                    TourStep("image-quality-row", false, $"panel={_panel != null} row={_row != null}");
                    return;
                }
                string[] _words = { "‹ Haute ›", "‹ Normale ›", "‹ Légère ›", "‹ Automatique ›" };
                for (int _i = 0; _i < _words.Length; _i++)
                {
                    bool _open = await PressKeyFor(Key.Escape, "image-quality-pause", () => _panel.isPanelOpen);
                    await FreeCameraWait(0.6f);
                    Transform _tab = FindInPause(_panel.transform, "TabAffichage");
                    _open = _open && await ClickTarget(_tab ? _tab.gameObject : null, "image-quality-display", () => _row.gameObject.activeInHierarchy);
                    await FreeCameraWait(0.3f);
                    ImageQualityChoice _was = ImageQuality.Choice;
                    bool _clicked = _open && await ClickTarget(_value.gameObject, "image-quality-click", () => ImageQuality.Choice != _was);
                    await FreeCameraWait(0.5f);
                    string _drawn = QualitySettings.names[QualitySettings.GetQualityLevel()];
                    TourStep("image-quality-" + ImageQuality.Choice.ToString().ToLowerInvariant(),
                        _clicked && _value.text == _words[_i] && _drawn == ImageQuality.QualityName(ImageQuality.Level),
                        $"text={_value.text} level={ImageQuality.Level} drawn={_drawn}");
                    capture.Request($"tour-image-quality-{_i}-menu", 0f);
                    await FreeCameraWait(0.3f);
                    await PressKeyFor(Key.Escape, "image-quality-close", () => !_panel.isPanelOpen);
                    await FreeCameraWait(0.8f);
                    capture.Request($"tour-image-quality-{_i}-game", 0f);
                    await FreeCameraWait(0.4f);
                }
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
                // The PC's player keeps their own choice (PlayerPrefs are shared by every process).
                if (_had) PlayerPrefs.SetInt(ImageQuality.Key, _saved);
                else PlayerPrefs.DeleteKey(ImageQuality.Key);
                ImageQuality.UseForThisSession(_before);
                VirtualInput?.ReleaseAll();
                if (_panel && _panel.isPanelOpen) _panel.ClosePanel();
                inputBusy = false;
            }
        }
    }
}
#endif
