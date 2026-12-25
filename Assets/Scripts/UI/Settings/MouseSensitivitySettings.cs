using System.Globalization;
using Avatars;
using CorruptionDuPortail.Domain.Localization;
using Diagnostics.Logs;
using Localization;
using TMPro;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UI.Settings
{
    /// <summary>
    /// The mouse sensitivity line of the options (mockups sensibilite-souris v1, P1 + C2), in the Affichage menu under the
    /// language, in the main menu and the pause menu: a slider with a mark in the middle, today's speed, where the paw
    /// catches, and the number beside it (1,00 = that speed), so that a player can give their setting to another. It
    /// applies at once and is kept by <see cref="MouseSensitivity"/>. Local to this player, never networked.
    /// </summary>
    public class MouseSensitivitySettings : MonoBehaviour
    {
        [SerializeField] private Slider _slider;
        [Tooltip("The number beside the slider, always there.")]
        [SerializeField] private TMP_Text _number;

        private float _logged;
        private bool _setting;

        private void Awake()
        {
            Assert.IsNotNull(_slider, "MouseSensitivitySettings._slider not wired");
            Assert.IsNotNull(_number, "MouseSensitivitySettings._number not wired");
            _slider.minValue = 0f;
            _slider.maxValue = 1f;
            _slider.onValueChanged.AddListener(OnSlider);
            EventTrigger _trigger = _slider.gameObject.GetComponent<EventTrigger>() ?? _slider.gameObject.AddComponent<EventTrigger>();
            var _released = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            _released.callback.AddListener(_ => LogChoice());
            _trigger.triggers.Add(_released);
            MouseSensitivity.OnChanged += Show;
            Loc.LanguageChanged += ShowNumber;
        }

        private void OnEnable()
        {
            _logged = MouseSensitivity.Factor;
            Show(_logged);
        }

        // Options closed with the paw still held (Escape), or moved with the keyboard: the choice is logged all the same.
        private void OnDisable() => LogChoice();

        private void OnDestroy()
        {
            MouseSensitivity.OnChanged -= Show;
            Loc.LanguageChanged -= ShowNumber;
            if (_slider != null)
            {
                _slider.onValueChanged.RemoveListener(OnSlider);
            }
        }

        private void OnSlider(float _position)
        {
            float _snapped = MouseSensitivity.SnapSlider(_position);
            if (!Mathf.Approximately(_snapped, _position))
            {
                _slider.SetValueWithoutNotify(_snapped); // the paw catches on the default speed
            }
            _setting = true;
            MouseSensitivity.Set(MouseSensitivity.FromSlider(_snapped));
            _setting = false;
            ShowNumber();
        }

        // The other options panel (main menu / pause menu) changed it: the paw follows. Its own drag leaves the paw under
        // the pointer (the factor kept is the rounded number shown).
        private void Show(float _factor)
        {
            if (!_setting)
            {
                _slider.SetValueWithoutNotify(MouseSensitivity.ToSlider(_factor));
            }
            ShowNumber();
        }

        private void ShowNumber() => _number.text = Written(MouseSensitivity.Factor, Loc.Language); // loc-ok: a number

        /// <summary>Two decimals, with the comma in French and the point in English.</summary>
        public static string Written(float _factor, GameLanguage _language)
        {
            string _text = _factor.ToString("0.00", CultureInfo.InvariantCulture);
            return _language == GameLanguage.French ? _text.Replace('.', ',') : _text;
        }

        // Once per choice, not on every step of the drag.
        private void LogChoice()
        {
            float _factor = MouseSensitivity.Factor;
            if (Mathf.Approximately(_factor, _logged))
            {
                return;
            }
            GameLog.Info("ui", "ui.setting", "name", "mouseSensitivity", "value", _factor, "from", _logged);
            _logged = _factor;
        }
    }
}
