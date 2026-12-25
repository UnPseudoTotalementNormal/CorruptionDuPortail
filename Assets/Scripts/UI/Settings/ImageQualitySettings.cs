using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using Diagnostics.Logs;
using Localization;
using Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.UI;

namespace UI.Settings
{
    /// <summary>
    /// The image quality line of the options (maquettes reglages-graphiques v1, P2), in the Affichage menu under the mouse
    /// sensitivity, in the main menu and the pause menu: a click goes to the next choice, like the language line. It applies
    /// at once and is kept by <see cref="ImageQuality"/>. Local to this player, never networked.
    /// </summary>
    public class ImageQualitySettings : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private TMP_Text _label;

        private void Start()
        {
            Assert.IsNotNull(_button, "ImageQualitySettings._button not wired");
            Assert.IsNotNull(_label, "ImageQualitySettings._label not wired");
            _button.onClick.AddListener(Next);
            ImageQuality.Changed += Show;
            Loc.LanguageChanged += Show;
            Show();
        }

        private void OnDestroy()
        {
            ImageQuality.Changed -= Show;
            Loc.LanguageChanged -= Show;
            if (_button != null)
            {
                _button.onClick.RemoveListener(Next);
            }
        }

        private void Next()
        {
            ImageQualityChoice _was = ImageQuality.Choice;
            ImageQuality.Set(ImageQualityRules.Next(_was));
            GameLog.Info("ui", "ui.setting", "name", "imageQuality", "value", ImageQuality.Choice, "from", _was, "level", ImageQuality.Level);
        }

        private void Show() => _label.text = $"‹ {Written(ImageQuality.Choice)} ›"; // loc-ok: the word is translated below

        /// <summary>The word of a choice, in the player's language.</summary>
        public static string Written(ImageQualityChoice _choice) => _choice switch
        {
            ImageQualityChoice.High => Loc.Tr("Haute"),
            ImageQualityChoice.Normal => Loc.Tr("Normale"),
            ImageQualityChoice.Light => Loc.Tr("Légère"),
            _ => Loc.Tr("Automatique"),
        };
    }
}
