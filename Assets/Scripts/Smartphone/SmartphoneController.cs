using System;
using System.Collections;
using System.Collections.Generic;
using Board.BoardCameraSystem;
using Controllers;
using Controllers.Inputs;
using DG.Tweening;
using Extensions;
using Unity.Cinemachine;
using UnityEngine;

namespace Smartphone
{
    public class SmartphoneController : NetworkController
    {
        public enum SwipeDirection
        {
            Up,
            Down,
            Left,
            Right
        }
        private Dictionary<SwipeDirection, Vector2> swipeDirectionVectors = new()
        {
            {SwipeDirection.Up, Vector2.up},
            {SwipeDirection.Down, Vector2.down},
            {SwipeDirection.Left, Vector2.left},
            {SwipeDirection.Right, Vector2.right}
        };

        public bool IsOpen { get; set; } = false;
        public Action onPanelClosed { get; set; }
        public Action onPanelOpened { get; set; }
        
        public SmartphoneApp currentApp { get; private set; }

        [SerializeField] private BoardCamera openOnCamera;

        [SerializeField] private RectTransform phoneCanvasTransform;
        [SerializeField] private SmartphoneApp defaultApp;
        [SerializeField] private Transform appParent;

        [SerializeField] private CanvasGroup phoneCanvasGroup;

        [SerializeField] private Vector3 phoneOpenLocalPosition;
        [SerializeField] private Vector3 phoneCloseLocalPosition;
        
        public event Action onAppChanged;

        private void Awake()
        {
            if (appParent != null && phoneCanvasTransform != null)
            {
                foreach (SmartphoneApp smartphoneApp in appParent.GetComponentsInChildren<SmartphoneApp>(true))
                {
                    if (smartphoneApp.canvasGroupTransform != null)
                    {
                        smartphoneApp.canvasGroupTransform.anchoredPosition = phoneCanvasTransform.sizeDelta * new Vector2(10f, 10f);
                    }
                }
            }
            
            if (defaultApp != null)
            {
                GoToApp(defaultApp);
            }

            if (openOnCamera != null)
            {
                openOnCamera.onCameraActivated += TryOpenPanel;
                openOnCamera.onCameraDeactivated += TryClosePanel;
            }
        }

        private void Start()
        {
            StartCoroutine(WaitAFrameAndClosePhone());
            IEnumerator WaitAFrameAndClosePhone()
            {
                yield return null;
                IsOpen = true;
                TryClosePanel();
            }
            
            InputManager.instance.RegisterAction(InputID.ArrowLeft, InputState.Started, () => OnSwipe(SwipeDirection.Left));
            InputManager.instance.RegisterAction(InputID.ArrowRight, InputState.Started, () => OnSwipe(SwipeDirection.Right));
            InputManager.instance.RegisterAction(InputID.ArrowUp, InputState.Started, () => OnSwipe(SwipeDirection.Up));
            InputManager.instance.RegisterAction(InputID.ArrowDown, InputState.Started, () => OnSwipe(SwipeDirection.Down));
        }

        
        public void GoToApp(SmartphoneApp smartphoneApp, SwipeDirection swipeDirection = SwipeDirection.Up)
        {
            Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.app", "from", currentApp ? currentApp.name : null,
                "to", smartphoneApp ? smartphoneApp.name : null, "dir", swipeDirection);
            if (currentApp)
            {
                currentApp.TryClosePanel();
                MoveApp(currentApp, swipeDirectionVectors[swipeDirection], false);
            }
            currentApp = smartphoneApp;
            if (currentApp)
            {
                currentApp?.TryOpenPanel();
                MoveApp(currentApp, swipeDirectionVectors[swipeDirection], true);
            }
            onAppChanged?.Invoke();
        }

        private void MoveApp(SmartphoneApp smartphoneApp, Vector2 direction, bool directionOnCenter)
        {
            if (directionOnCenter)
            {
                smartphoneApp.canvasGroupTransform.anchoredPosition = direction * phoneCanvasTransform.sizeDelta;
            }
            Vector2 target = directionOnCenter ? Vector2.zero : -direction * phoneCanvasTransform.sizeDelta;
            smartphoneApp.canvasGroupTransform.DOAnchorPos(target, 0.5f).SetEase(Ease.OutQuint);
        }

        public void OnSwipe(SwipeDirection swipeDirection)
        {
            if (!IsOpen)
            {
                return;
            }

            // The arrows move the caret while the player types (the « Général » chat): they must not slide the tablet.
            if (Presentation.DayScreenRows.IsTyping())
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.swipe.refused", "dir", swipeDirection, "reason", "typing",
                    "app", currentApp ? currentApp.name : null);
                return;
            }

            SmartphoneApp nextApp = FindNeighborApp(swipeDirection);
            if (nextApp != null)
            {
                GoToApp(nextApp, swipeDirection);
            }
            else
            {
                Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.swipe.refused", "dir", swipeDirection, "reason", "no-neighbor",
                    "app", currentApp ? currentApp.name : null);
            }
        }

        /// <summary>Whether a swipe that way would reach another screen (the key hints show its arrow only then).</summary>
        public bool HasNeighborApp(SwipeDirection swipeDirection) => FindNeighborApp(swipeDirection) != null;

        // The first active app that way, skipping the inactive ones (the lobby's settings screen during a game).
        private SmartphoneApp FindNeighborApp(SwipeDirection swipeDirection)
        {
            SmartphoneApp nextApp = currentApp != null ? currentApp.GetNeighborApp(swipeDirection) : null;
            while (nextApp != null && !nextApp.isActive)
            {
                nextApp = nextApp.GetNeighborApp(swipeDirection);
            }
            return nextApp;
        }

        public void TryClosePanel()
        {
            if (!IsOpen)
            {
                return;
            }
            Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.close");
            phoneCanvasGroup.DoHideGroup();
            IsOpen = false;
            transform.DOLocalMove(phoneCloseLocalPosition, 0.5f).SetEase(Ease.OutQuint);
            onPanelClosed?.Invoke();
        }

        /// <summary>
        /// Opens the tablet on the players' table, whatever page it was left on (Wouh, 2026-12-19: « Tab ouvre toujours par
        /// défaut le tableau des suspicions »): the notes have their own key, the chat its own corner.
        /// </summary>
        public void OpenOnTable()
        {
            if (IsOpen)
            {
                return;
            }
            // Before it opens: the tablet comes up with the table on it, not with the page it was left on sliding away.
            if (defaultApp != null && currentApp != defaultApp)
            {
                GoToApp(defaultApp);
                defaultApp.canvasGroupTransform.DOComplete();
            }
            TryOpenPanel();
        }

        public void TryOpenPanel()
        {
            if (IsOpen)
            {
                return;
            }
            Diagnostics.Logs.GameLog.Info("ui", "ui.tablet.open", "app", currentApp ? currentApp.name : null);
            phoneCanvasGroup.DoShowGroup();
            IsOpen = true;
            transform.DOLocalMove(phoneOpenLocalPosition, 0.5f).SetEase(Ease.OutQuint);
            onPanelOpened?.Invoke();
        }
    }
}
