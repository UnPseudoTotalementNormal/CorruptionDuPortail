using Avatars;
using TMPro;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace UI.KeyHints
{
    /// <summary>
    /// Escape opens and closes the pause menu (until now only its top-left button did, unreachable with the cursor locked
    /// in first person). While the menu is open the camera arbiter frees the cursor and freezes the look, like the tablet.
    /// The key hints show Échap (mockups touches v2 K5). Escape does not open the menu while another overlay is up (the role
    /// card, the browsed journal close on it) nor while the player types in the chat. Once the menu is open Escape closes
    /// it, whatever arrives under it meanwhile (the night recap's journal, 2026-12-22); only what is drawn over the menu
    /// takes the key first (the playtest bug report window).
    ///
    /// The pause menu is above everything, on screen and under the mouse, and the game takes no input while it is open
    /// (playtest 2026-12-06: it sat under the tablet's screens, which kept the clicks). It sits on its own canvas sorted
    /// above every other one; <see cref="GamePaused"/> is read by the game's own keys (Tab, T, arrows, 1, 2, R, the role
    /// fan). What was open under it (the tablet) stays as it was and is found again when the menu closes.
    /// </summary>
    public class PauseMenuInput : MonoBehaviour
    {
        // Lane A: wired in GameScene.
        [SerializeField] private PanelComponent _pausePanel;
        [SerializeField] private AvatarCameraArbiter _arbiter;

        /// <summary>Above every canvas and UI Toolkit panel of the game (the tooltips, 1000, stay above it).</summary>
        public const int SortingOrder = 950;

        /// <summary>
        /// The pause menu is open, or the free camera flies: the game's keys and clicks do nothing. A plain flag, not a
        /// locator: it is a local screen state that the key readers spread across the scene only read.
        /// </summary>
        public static bool GamePaused => _menuOpen || FreeCameraOn;

        private static bool _menuOpen;

        /// <summary>The team's free camera films (<c>Avatars.FreeCamera</c>, which writes it): its keys are the game's own.</summary>
        public static bool FreeCameraOn { get; set; }

        /// <summary>
        /// A page of the pause menu's options is open over its menu (« Voix par joueur », mockups reglages-vocal v2 S1):
        /// Escape goes back one step, the page closes itself, and the pause menu stays. A plain flag like
        /// <see cref="GamePaused"/>; the page writes it in LateUpdate so this frame's Escape is read the same by both.
        /// </summary>
        public static bool OptionsPageOpen { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _menuOpen = false;
            FreeCameraOn = false;
            OptionsPageOpen = false;
        }

        private bool _escapeTakenLastFrame;
        // A text field drops the keyboard on Escape in the event system's update, before this one: without last frame's answer
        // the same Escape would leave the sentence and open the menu (the chat on the left, 2026-12-24).
        private bool _typingLastFrame;

        public Key MenuKey => Key.Escape;

        public bool IsMenuOpen => _pausePanel.isPanelOpen;

        private void Awake()
        {
            Assert.IsNotNull(_pausePanel, "PauseMenuInput._pausePanel is not wired — wire the PausePanel in GameScene.");
            Assert.IsNotNull(_arbiter, "PauseMenuInput._arbiter is not wired — wire the AvatarCameraArbiter in GameScene.");
            PutOnTop();
        }

        // Its own canvas, sorted above the others: at the same order, the tablet's UI Toolkit screens (rendered into a
        // texture) won the clicks, and the role sheet or the verdict banner drew over it.
        private void PutOnTop()
        {
            GameObject _go = _pausePanel.gameObject;
            Canvas _canvas = _go.GetComponent<Canvas>();
            if (_canvas == null) _canvas = _go.AddComponent<Canvas>();
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = SortingOrder;
            if (_go.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null) _go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            Diagnostics.Logs.GameLog.Info("ui", "ui.pause.canvas", "order", SortingOrder);
        }

        private void Update()
        {
            Keyboard _keyboard = Keyboard.current;
            if (_keyboard == null || !_keyboard[MenuKey].wasPressedThisFrame || _escapeTakenLastFrame || _typingLastFrame || IsTyping())
            {
                // Logged on the key press only (never per frame): why Escape did not toggle the pause menu.
                if (_keyboard != null && _keyboard[MenuKey].wasPressedThisFrame)
                {
                    Diagnostics.Logs.GameLog.Info("ui", "ui.pause.ignored", "reason", _escapeTakenLastFrame ? "other-overlay" : "typing",
                        "open", _pausePanel.isPanelOpen);
                }
                return;
            }
            if (_pausePanel.isPanelOpen && OptionsPageOpen)
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.pause.ignored", "reason", "options-page");
                return;
            }
            Diagnostics.Logs.GameLog.Info("ui", "ui.pause.key", "open", !_pausePanel.isPanelOpen);
            _pausePanel.SwitchPanelOpen();
            _menuOpen = _pausePanel.isPanelOpen; // at once: the keys read later this frame already see it
        }

        // Polled, not evented: the menu's own button opens and closes it too.
        private void LateUpdate()
        {
            bool _open = _pausePanel.isPanelOpen;
            if (_open != _menuOpen)
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.pause.state", "open", _open, "tablet", _arbiter.IsTabletOpen);
            }
            _menuOpen = _open;
            _arbiter.SetOverlayOpen(this, _open);
            // Kept for the next frame's Escape: an overlay that closes on that same Escape, in an Update that may run
            // before this one, was still up here.
            _escapeTakenLastFrame = _open ? _arbiter.IsOverlayOpenAbovePause : _arbiter.IsOverlayOpenBesides(this);
            _typingLastFrame = IsTyping();
        }

        private void OnDisable()
        {
            if (_arbiter != null) _arbiter.SetOverlayOpen(this, false);
            _menuOpen = false;
        }

        private static bool IsTyping()
        {
            GameObject _selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return _selected != null && _selected.TryGetComponent(out TMP_InputField _field) && _field.isFocused;
        }
    }
}
