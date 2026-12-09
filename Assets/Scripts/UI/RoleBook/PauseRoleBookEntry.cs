using Avatars;
using CorruptionDuPortail.Domain.Localization;
using Diagnostics.Logs;
using Localization;
using TMPro;
using TooltipSystem;
using UI.Settings;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Events;

namespace UI.RoleBook
{
    /// <summary>
    /// The role book during a game (maquettes livre-personnages v1, A1 + A2): a « Livre » entry in the pause menu, under
    /// « Options », opens the same book as the main menu over the game, which goes on behind it; a click on a word of an
    /// in-game tooltip opens it on that word. While the book is open the camera arbiter frees the cursor and freezes the
    /// look (like the pause menu), and Échap closes the book rather than reopening the pause menu.
    ///
    /// The entry is a copy of « Options » made at runtime (same look, no scene edit of the menu's list).
    /// </summary>
    public class PauseRoleBookEntry : MonoBehaviour
    {
        // Lane A: wired in GameScene.
        [SerializeField] private PanelComponent _pausePanel;
        [Tooltip("The pause menu entry copied for « Livre » (its look); its own behaviour is not copied.")]
        [SerializeField] private PauseOptionsEntry _template;
        [SerializeField] private RoleBookController _book;
        [SerializeField] private AvatarCameraArbiter _arbiter;
        [SerializeField] private TooltipManager _tooltips;

        private void Awake()
        {
            Assert.IsNotNull(_pausePanel, "PauseRoleBookEntry._pausePanel is not wired — wire the PausePanel in GameScene.");
            Assert.IsNotNull(_template, "PauseRoleBookEntry._template is not wired — wire the pause menu's Options entry in GameScene.");
            Assert.IsNotNull(_book, "PauseRoleBookEntry._book is not wired — wire the RoleBook of GameScene.");
            Assert.IsNotNull(_arbiter, "PauseRoleBookEntry._arbiter is not wired — wire the AvatarCameraArbiter in GameScene.");
            Assert.IsNotNull(_tooltips, "PauseRoleBookEntry._tooltips is not wired — wire the TooltipManager in GameScene.");
        }

        private void Start() => CreateEntry();

        private void OnEnable()
        {
            if (_tooltips != null) _tooltips.BookWordClicked += OnTooltipWord;
            RoleSheetKeywords.BookWordRequested += OnSheetWord;
        }

        private void OnDisable()
        {
            if (_tooltips != null) _tooltips.BookWordClicked -= OnTooltipWord;
            RoleSheetKeywords.BookWordRequested -= OnSheetWord;
            if (_arbiter != null) _arbiter.SetOverlayOpen(this, false);
        }

        // Polled, like PauseMenuInput: the book closes itself (Échap, its cross, a click outside).
        private void LateUpdate() => _arbiter.SetOverlayOpen(this, _book.IsOpen);

        private void CreateEntry()
        {
            // Copied under an inactive holder so the copy's Awake never runs with the Options behaviour on it.
            var holder = new GameObject("RoleBookEntryHolder");
            holder.SetActive(false);
            GameObject copy = Instantiate(_template.gameObject, holder.transform);
            copy.name = "RoleBookButton";
            DestroyImmediate(copy.GetComponent<PauseOptionsEntry>());
            foreach (LocalizedLabel localized in copy.GetComponentsInChildren<LocalizedLabel>(true)) DestroyImmediate(localized);
            var button = copy.GetComponent<CustomButton>();
            button.onButtonClickedUnityEvent = new UnityEvent();
            foreach (TMP_Text label in copy.GetComponentsInChildren<TMP_Text>(true)) label.SetLoc("Livre");

            Transform list = _template.transform.parent;
            copy.transform.SetParent(list, false);
            copy.transform.SetSiblingIndex(_template.transform.GetSiblingIndex() + 1);
            Destroy(holder);
            button.onButtonClicked += OpenFromPause;
        }

        private void OpenFromPause()
        {
            GameLog.Info("ui", "ui.rolebook.pause.click", "pauseOpen", _pausePanel.isPanelOpen);
            if (_pausePanel.isPanelOpen) _pausePanel.ClosePanel();
            _book.Open();
        }

        private void OnTooltipWord(string entryId)
        {
            GameLog.Info("ui", "ui.rolebook.tooltip.word", "word", entryId, "pauseOpen", _pausePanel.isPanelOpen);
            if (_pausePanel.isPanelOpen) _pausePanel.ClosePanel();
            _book.OpenAtWord(entryId);
        }

        // A word of a role sheet (the night sheet, the role overlay; maquettes mots-livre v1, C2): the book opens on it,
        // over the sheet, and the night goes on behind it (N3: the book shows the time left of the player's turn).
        private void OnSheetWord(string entryId, string sheet)
        {
            GameLog.Info("ui", "ui.rolebook.sheet.word", "word", entryId, "sheet", sheet, "pauseOpen", _pausePanel.isPanelOpen);
            if (_pausePanel.isPanelOpen) _pausePanel.ClosePanel();
            _book.OpenAtWord(entryId);
        }
    }
}
