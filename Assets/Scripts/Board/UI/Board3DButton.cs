#region

using DG.Tweening;
using Extensions;
using FMODUnity;
using FX;
using UI;
using UnityEngine;
using UnityEngine.EventSystems;
using Diagnostics.Logs;

#endregion

namespace Board.UI
{
    /// <summary>
    /// Turns a 3D world model into a clickable board button. The model carries the collider; the actual
    /// game behaviour (opening a panel, gating, sounds, DI) stays on an invisible, logic-only
    /// <see cref="CustomButton"/> that this simply forwards to — so the existing UnityEvent wiring, the
    /// AnonymeMessageButton gate and the DiSeam guard are untouched.
    ///
    /// Interaction is driven purely through the EventSystem <c>IPointer*</c> handlers, from both input modes:
    ///  • free cursor (board overview) → the scene's PhysicsRaycaster + InputSystemUIInputModule,
    ///  • seated embodied (locked cursor) → <see cref="Reticle.ReticleInteractor"/>'s screen-centre physics ray.
    /// Neither fires at the same time (the module goes silent while the cursor is locked), and the module's
    /// topmost-first picking already blocks interaction through an open uGUI panel — so no legacy OnMouse*
    /// handlers and no manual "is over UI" gate are needed (they double-fired and, because a PhysicsRaycaster
    /// makes IsPointerOverGameObject() true over the model itself, spuriously killed the hover).
    ///
    /// Presentation mirrors PowerBarObject3D: DOTween hover scale, click punch, FMOD one-shots and an
    /// hover outline.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class Board3DButton : MonoBehaviour,
        IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, global::UI.CatPaw.ICursorHint
    {
        [Tooltip("Invisible logic-only CustomButton this forwards clicks to (holds the TryOpenPanel wiring).")]
        [SerializeField] private CustomButton targetButton;
        [Tooltip("Model transform to animate. Defaults to this GameObject's transform when null.")]
        [SerializeField] private Transform visualTransform;

        [Header("Feedback")]
        [SerializeField] private float hoverScale = 1.1f;
        [SerializeField] private float hoverTweenDuration = 0.15f;
        [SerializeField] private float clickPunchIntensity = 0.15f;
        [SerializeField] private float clickPunchDuration = 0.25f;
        [Tooltip("Optional. Leave empty to let the forwarded CustomButton play its own click sound (avoids doubling).")]
        [SerializeField] private EventReference clickSound;
        [SerializeField] private EventReference hoverSound;

        [Header("Outline")]
        [SerializeField] private bool useOutline = true;

        private Vector3 _baseScale;
        private bool _hovering;

        // Mirrors the CustomButton's own enabled gate (e.g. AnonymeMessageButton disables itself when the
        // player may not send a message this turn) so the 3D model refuses hover/click in exactly the same cases.
        private bool Interactable => targetButton == null || targetButton.isActiveAndEnabled;

        /// <summary>The cat paw: the cross when the button behind refuses (gone, or greyed out).</summary>
        public global::UI.CatPaw.CursorHint CursorHint =>
            Interactable && (targetButton == null || targetButton.Interactable) && !PickerOpen
                ? global::UI.CatPaw.CursorHint.Clickable : global::UI.CatPaw.CursorHint.Refused;

        private static bool PickerOpen =>
            global::UI.BoardUI.CardPickerManager.instance != null && global::UI.BoardUI.CardPickerManager.instance.IsPickerActive;

        private void Awake()
        {
            if (visualTransform == null)
            {
                visualTransform = transform;
            }
            _baseScale = visualTransform.localScale;
        }

        public void OnPointerClick(PointerEventData _eventData)
        {
            GameLog.Info("ui", "button3d.click", "name", name);
            Activate();
        }

        public void OnPointerEnter(PointerEventData _eventData)
        {
            Enter();
        }

        public void OnPointerExit(PointerEventData _eventData)
        {
            Exit();
        }

        private void Activate()
        {
            if (!Interactable)
            {
                GameLog.Info("ui", "button3d.refused", "name", name, "reason", "target-inactive");
                return;
            }
            // Autoplay campaign, 2026-12-06: picking a role in the fan, the release on a card of its strip near the
            // envelope also clicked the envelope behind it; the message panel opened over the fan and the role was
            // refused (« covered »). The bag and the envelope have nothing to do while a target is being picked.
            if (PickerOpen)
            {
                GameLog.Info("ui", "button3d.refused", "name", name, "reason", "picker-open");
                return;
            }
            clickSound.TryPlayOneShot();
            PunchClick();
            if (targetButton != null)
            {
                // Reuse the exact CustomButton path (punch + click sound + onButtonClickedUnityEvent → TryOpenPanel).
                // Already logged as button3d.click: the forwarded CustomButton does not log it again.
                CustomButton.s_forwardedClick = true;
                try
                {
                    targetButton.OnPointerClick(new PointerEventData(EventSystem.current));
                }
                finally
                {
                    CustomButton.s_forwardedClick = false;
                }
            }
        }

        private void Enter()
        {
            if (!Interactable || _hovering)
            {
                return;
            }
            _hovering = true;
            hoverSound.TryPlayOneShot();
            if (visualTransform == null)
            {
                return;
            }
            visualTransform.DOKill();
            visualTransform.DOScale(_baseScale * hoverScale, hoverTweenDuration).SetEase(Ease.OutQuint);
            if (useOutline)
            {
                visualTransform.gameObject.SetOutline(OutlineState.Hover);
            }
        }

        private void Exit()
        {
            if (!_hovering)
            {
                return;
            }
            _hovering = false;
            if (visualTransform == null)
            {
                return;
            }
            visualTransform.DOKill();
            visualTransform.DOScale(_baseScale, hoverTweenDuration).SetEase(Ease.OutQuint);
            if (useOutline)
            {
                visualTransform.gameObject.SetOutline(OutlineState.None);
            }
        }

        private void PunchClick()
        {
            if (visualTransform == null)
            {
                return;
            }
            visualTransform.DOPunchScale(_baseScale * clickPunchIntensity, clickPunchDuration, 1, 0.2f);
        }

        private void OnDisable()
        {
            if (_hovering)
            {
                Exit();
            }
        }
    }
}
