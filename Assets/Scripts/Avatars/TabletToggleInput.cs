using Smartphone;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Avatars
{
    /// <summary>
    /// Story 13.2 (Epic 13 — Player Embodiment, DO1). Input-driven open/close of the smartphone/tablet so it
    /// stays reachable while free-roaming the Lobby — the board-camera <c>openOnCamera</c> trigger is
    /// unavailable when walking (no board camera is active). This is ADDITIVE and DECOUPLED: it calls the
    /// already-public <see cref="SmartphoneController.TryOpenPanel"/> / <see cref="SmartphoneController.TryClosePanel"/>,
    /// while the camera-coupled open path (SmartphoneController.cs:68-72) stays untouched for the other states.
    ///
    /// Reads a RUNTIME CLONE of the Input asset's ToggleTablet action (isolated from the scene PlayerInput),
    /// the same Input-System-direct approach as <see cref="AvatarMovementController"/>.
    /// </summary>
    public class TabletToggleInput : MonoBehaviour
    {
        [SerializeField] private SmartphoneController _smartphone;
        [SerializeField] private InputActionAsset _inputActions;

        // T23: by day, T opens the tablet straight on the players' table ("Tableur : T", the day's keys are 1, 2, T, E).
        [Tooltip("The tablet's table of players and roles, opened by the spreadsheet key by day.")]
        [SerializeField] private SmartphoneApp _spreadsheetApp;
        [Tooltip("Gates the spreadsheet key to the day (the seated Embodied mode).")]
        [SerializeField] private CameraModeChannel _cameraMode;
        [SerializeField] private Key _spreadsheetKey = Key.T;

        // Maquettes bloc-notes v1 A2: N opens the tablet straight on the notes, day and night; N again puts it away.
        [Tooltip("The tablet's notes page, opened by the notes key during a game.")]
        [SerializeField] private SmartphoneApp _notesApp;
        [SerializeField] private Key _notesKey = Key.N;

        /// <summary>The notes key (N), shown by the key hints.</summary>
        public Key NotesKey => _notesKey;

        /// <summary>Whether the notes key works right now (in a game: the notes page is reachable).</summary>
        public bool NotesReachable => _notesApp != null && _notesApp.isActive;

        /// <summary>The spreadsheet key (T), shown by the key hints.</summary>
        public Key SpreadsheetKey => _spreadsheetKey;

        /// <summary>Whether the spreadsheet key works right now (by day, the table app wired).</summary>
        public bool SpreadsheetReachable =>
            _spreadsheetApp != null && _cameraMode != null && _cameraMode.Current == CameraMode.Embodied;

        private void Update()
        {
            UpdateNotesKey();
            Keyboard _keyboard = Keyboard.current;
            if (_keyboard == null || !SpreadsheetReachable || !_keyboard[_spreadsheetKey].wasPressedThisFrame
                || Presentation.DayScreenRows.IsTyping() || UI.KeyHints.PauseMenuInput.GamePaused)
            {
                // Logged on the key press only (never per frame, never while typing: every "t" of a chat message):
                // why T did not reach the table app.
                if (_keyboard != null && _keyboard[_spreadsheetKey].wasPressedThisFrame && !Presentation.DayScreenRows.IsTyping())
                {
                    Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.toggle.refused", "key", _spreadsheetKey,
                        "reason", UI.KeyHints.PauseMenuInput.GamePaused ? "paused"
                            : _spreadsheetApp == null || _cameraMode == null ? "unwired" : "not-embodied");
                }
                return;
            }
            Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.toggle", "key", _spreadsheetKey, "open", _smartphone.IsOpen,
                "onTable", _smartphone.currentApp == _spreadsheetApp);
            if (!_smartphone.IsOpen)
            {
                _smartphone.TryOpenPanel();
                _smartphone.GoToApp(_spreadsheetApp);
            }
            else if (_smartphone.currentApp != _spreadsheetApp)
            {
                _smartphone.GoToApp(_spreadsheetApp);
            }
            else
            {
                _smartphone.TryClosePanel();
            }
        }

        private void UpdateNotesKey()
        {
            Keyboard _keyboard = Keyboard.current;
            // Never while typing: every "n" of the notes or the chat stays in the text, unlogged.
            if (_keyboard == null || !_keyboard[_notesKey].wasPressedThisFrame || Presentation.DayScreenRows.IsTyping())
            {
                return;
            }
            if (UI.KeyHints.PauseMenuInput.GamePaused || !NotesReachable)
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.notes.key.refused", "key", _notesKey,
                    "reason", UI.KeyHints.PauseMenuInput.GamePaused ? "paused" : _notesApp == null ? "unwired" : "no-game");
                return;
            }
            Diagnostics.Logs.GameLog.Info("ui", "ui.notes.key", "key", _notesKey, "open", _smartphone.IsOpen,
                "onNotes", _smartphone.currentApp == _notesApp);
            if (!_smartphone.IsOpen)
            {
                _smartphone.TryOpenPanel();
                _smartphone.GoToApp(_notesApp, SmartphoneController.SwipeDirection.Left);
            }
            else if (_smartphone.currentApp != _notesApp)
            {
                _smartphone.GoToApp(_notesApp, SmartphoneController.SwipeDirection.Left);
            }
            else
            {
                _smartphone.TryClosePanel();
            }
        }

        private InputActionAsset _runtimeActions;
        private InputAction _toggleAction;

        private void Awake()
        {
            Assert.IsNotNull(_smartphone, "TabletToggleInput._smartphone is not wired — wire the SmartphoneController.");
            Assert.IsNotNull(_inputActions, "TabletToggleInput._inputActions is not wired — wire the project InputActionAsset.");

            _runtimeActions = Instantiate(_inputActions);
            InputActionMap _playerMap = _runtimeActions.FindActionMap("Player", throwIfNotFound: true);
            _toggleAction = _playerMap.FindAction("ToggleTablet", throwIfNotFound: true);
            _toggleAction.performed += OnTogglePressed;
            _playerMap.Enable();
        }

        /// <summary>The key bound to ToggleTablet (Tab), shown by the key hints.</summary>
        public Key ToggleKey =>
            _toggleAction != null && _toggleAction.controls.Count > 0 && _toggleAction.controls[0] is KeyControl _key
                ? _key.keyCode
                : Key.Tab;

        private void OnDestroy()
        {
            if (_toggleAction != null)
            {
                _toggleAction.performed -= OnTogglePressed;
            }
            if (_runtimeActions != null)
            {
                _runtimeActions.Disable();
                Destroy(_runtimeActions);
                _runtimeActions = null;
            }
        }

        private void OnTogglePressed(InputAction.CallbackContext _context)
        {
            // The pause menu is above the game: Tab neither opens nor puts away the tablet under it (playtest 2026-12-06).
            if (UI.KeyHints.PauseMenuInput.GamePaused)
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.toggle.refused", "key", "ToggleTablet", "reason", "paused",
                    "open", _smartphone.IsOpen);
                return;
            }
            // While the player types (the notes, the chat), Tab stays in the text (maquettes bloc-notes v1).
            if (Presentation.DayScreenRows.IsTyping())
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.toggle.refused", "key", "ToggleTablet", "reason", "typing",
                    "open", _smartphone.IsOpen);
                return;
            }
            Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.toggle", "key", "ToggleTablet", "open", _smartphone.IsOpen);
            if (_smartphone.IsOpen)
            {
                _smartphone.TryClosePanel();
            }
            else if (_cameraMode != null && _cameraMode.Current == CameraMode.FreeRoam)
            {
                _smartphone.TryOpenPanel(); // the lobby: its own page (roles, « Je suis prêt »), there is nobody to suspect yet
            }
            else
            {
                _smartphone.OpenOnTable();
            }
        }
    }
}
