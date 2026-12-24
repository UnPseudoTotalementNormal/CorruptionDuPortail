using System;
using ChatSystem;
using Controllers;
using Controllers.Inputs;
using Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

public class InputManager : MonoBehaviour
{
    public static InputManager instance;

    public InputActions arrowUpInputActions = new();
    public InputActions arrowDownInputActions = new();
    public InputActions arrowLeftInputActions = new();
    public InputActions arrowRightInputActions = new();
    
    public ActionStack onEscapePressedStack = new();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    #region Register/Unregister Actions

    public void RegisterAction(InputID inputID, InputState inputState, Action callback)
    {
        InputActions inputActions = GetInputActions(inputID);
        if (inputActions == null)
        {
            ActionStack actionStack = GetActionStack(inputID);

            if (actionStack == null)
            {
                Debug.LogWarning("InputManager: No actions or action stack found for InputID " + inputID);
                Diagnostics.Logs.GameLog.Warn("ui", "input.unbound", "key", inputID.ToString());
                return;
            }
            
            actionStack += callback;
            
            return;
        }

        
        switch (inputState)
        {
            case InputState.Started:
                inputActions.onInputStarted += callback;
                break;
            case InputState.Canceled:
                inputActions.onInputCanceled += callback;
                break;
            case InputState.Performed:
                inputActions.onInputPerformed += callback;
                break;
        }
    }

    public void UnregisterAction(InputID inputID, InputState inputState, Action callback)
    {
        InputActions inputActions = GetInputActions(inputID);
        if (inputActions == null)
        {
            ActionStack actionStack = GetActionStack(inputID);

            if (actionStack == null)
            {
                Debug.LogWarning("InputManager: No actions or action stack found for InputID " + inputID);
                Diagnostics.Logs.GameLog.Warn("ui", "input.unbound", "key", inputID.ToString());
                return;
            }
            
            actionStack -= callback;

            return;
        }
        
        switch (inputState)
        {
            case InputState.Started:
                inputActions.onInputStarted -= callback;
                break;
            case InputState.Canceled:
                inputActions.onInputCanceled -= callback;
                break;
            case InputState.Performed:
                inputActions.onInputPerformed -= callback;
                break;
        }
    }

    public void RegisterAction<T>(InputID inputID, InputState inputState, Action<T> callback)
    {
        InputActions<T> inputActions = GetInputActions<T>(inputID);
        if (inputActions == null)
        {
            ActionStack<T> actionStack = GetActionStack<T>(inputID);

            if (actionStack == null)
            {
                Debug.LogWarning("InputManager: No actions or action stack found for InputID " + inputID);
                Diagnostics.Logs.GameLog.Warn("ui", "input.unbound", "key", inputID.ToString());
                return;
            }
            
            actionStack += callback;

            return;
        }
        
        switch (inputState)
        {
            case InputState.Started:
                inputActions.onInputStarted += callback;
                break;
            case InputState.Canceled:
                inputActions.onInputCanceled += callback;
                break;
            case InputState.Performed:
                inputActions.onInputPerformed += callback;
                break;
        }
    }

    public void UnregisterAction<T>(InputID inputID, InputState inputState, Action<T> callback)
    {
        InputActions<T> inputActions = GetInputActions<T>(inputID);
        if (inputActions == null)
        {
            ActionStack<T> actionStack = GetActionStack<T>(inputID);

            if (actionStack == null)
            {
                Debug.LogWarning("InputManager: No actions or action stack found for InputID " + inputID);
                Diagnostics.Logs.GameLog.Warn("ui", "input.unbound", "key", inputID.ToString());
                return;
            }
            
            actionStack -= callback;

            return;
        }
        
        switch (inputState)
        {
            case InputState.Started:
                inputActions.onInputStarted -= callback;
                break;
            case InputState.Canceled:
                inputActions.onInputCanceled -= callback;
                break;
            case InputState.Performed:
                inputActions.onInputPerformed -= callback;
                break;
        }
    }

    private InputActions GetInputActions(InputID inputID)
    {
        return inputID switch
        {
            InputID.ArrowUp => arrowUpInputActions,
            InputID.ArrowDown => arrowDownInputActions,
            InputID.ArrowLeft => arrowLeftInputActions,
            InputID.ArrowRight => arrowRightInputActions,
            _ => null
        };
    }
    
    private ActionStack GetActionStack(InputID inputID)
    {
        return inputID switch
        {
            InputID.EscapePressedStack => onEscapePressedStack,
            _ => null
        };
    }

    private ActionStack<T> GetActionStack<T>(InputID inputID)
    {
        return null; // Currently, there are no ActionStack<T> instances defined
    }

    private InputActions<T> GetInputActions<T>(InputID inputID)
    {
        object actions = inputID switch
        {
            _ => null
        };
        
        return actions as InputActions<T>;
    }
    

    #endregion
    
    public void OnArrowUpPressed(InputAction.CallbackContext _context)
    {
        if (RefusedUnderAScreen("up", _context)) return;
        InputActions.InvokeInputAction(arrowUpInputActions, _context);
    }
    
    public void OnArrowDownPressed(InputAction.CallbackContext _context)
    {
        if (RefusedUnderAScreen("down", _context)) return;
        InputActions.InvokeInputAction(arrowDownInputActions, _context);
    }
    
    public void OnArrowLeftPressed(InputAction.CallbackContext _context)
    {
        if (RefusedUnderAScreen("left", _context)) return;
        InputActions.InvokeInputAction(arrowLeftInputActions, _context);
    }
    
    public void OnArrowRightPressed(InputAction.CallbackContext _context)
    {
        if (RefusedUnderAScreen("right", _context)) return;
        InputActions.InvokeInputAction(arrowRightInputActions, _context);
    }

    // The arrows slide the tablet and move the night view: nothing of the game moves under the pause menu, nor under the
    // open role book, whose pages they turn (Poyo, 2026-12-24), nor while the player types (they move in his sentence).
    private static bool RefusedUnderAScreen(string _arrow, InputAction.CallbackContext _context)
    {
        string _reason = ArrowRefusal(UI.KeyHints.PauseMenuInput.GamePaused, UI.RoleBook.RoleBookController.IsOnScreen,
            Presentation.DayScreenRows.IsTyping());
        if (_reason == null) return false;
        if (_context.started) Diagnostics.Logs.GameLog.Info("ui", "input.arrow.refused", "arrow", _arrow, "reason", _reason);
        return true;
    }

    /// <summary>Why the game leaves an arrow alone, null when it takes it.</summary>
    public static string ArrowRefusal(bool _paused, bool _bookOpen, bool _typing = false)
        => _paused ? "paused" : _bookOpen ? "book-open" : _typing ? "typing" : null;
    
    public void OnEscapePressed(InputAction.CallbackContext _context)
    {
        if (_context.started)
        {
            onEscapePressedStack.Invoke();
        }
    }
}
