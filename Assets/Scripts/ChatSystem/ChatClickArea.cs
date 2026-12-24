using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ChatSystem
{
    /// <summary>A part of the written chat that takes a left click (a tab, the block itself): the cat paw shows it as
    /// clickable like everything else that handles a click.</summary>
    public class ChatClickArea : MonoBehaviour, IPointerClickHandler
    {
        public Action Clicked;

        public void OnPointerClick(PointerEventData _eventData)
        {
            if (_eventData.button == PointerEventData.InputButton.Left) Clicked?.Invoke();
        }
    }
}
