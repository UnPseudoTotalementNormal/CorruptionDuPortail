using UnityEngine;
using UnityEngine.EventSystems;

namespace UI.KeyHints
{
    /// <summary>
    /// The back's key hint takes a left click like the right click it shows (maquettes bouton-retour v1 A1), and lights up
    /// a little under the pointer. A right click on it is left to the picker's own right click (one back, not two).
    /// </summary>
    public class BackHintClick : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private CanvasGroup _group;
        private float _rest;
        private float _hover;

        private System.Action _back;

        public void Init(CanvasGroup _canvasGroup, float _restOpacity, float _hoverOpacity, System.Action _onBack)
        {
            _back = _onBack;
            _group = _canvasGroup;
            _rest = _restOpacity;
            _hover = _hoverOpacity;
        }

        public void OnPointerClick(PointerEventData _eventData)
        {
            if (_eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }
            _back?.Invoke();
        }

        public void OnPointerEnter(PointerEventData _eventData)
        {
            if (_group != null) _group.alpha = _hover;
        }

        public void OnPointerExit(PointerEventData _eventData)
        {
            if (_group != null) _group.alpha = _rest;
        }

        private void OnDisable()
        {
            if (_group != null) _group.alpha = _rest;
        }
    }
}
