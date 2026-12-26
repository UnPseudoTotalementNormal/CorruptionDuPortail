using System;
using CorruptionDuPortail.Domain;
using TMPro;
using UI.CatPaw;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FX.Letter
{
    /// <summary>
    /// The letter's text field, laid over the sheet: it takes the keyboard, the cursor and the selection, the letters
    /// themselves are drawn in the paper (<see cref="LetterInk"/>). A drag straight down is not a selection: the player's hand
    /// pulls the sheet into the envelope (maquettes message-anonyme v1, G2).
    /// </summary>
    public sealed class LetterField : TMP_InputField, ICursorHint
    {
        /// <summary>The hand has the sheet, or lets it go: how far down it is (0 to 1), whether it is still held.</summary>
        public event Action<float, bool> Pulled;

        /// <summary>Says whether the sheet can be taken right now (set by its owner, which logs why not).</summary>
        public Func<bool> CanPull { get; set; }

        private bool _pulling;
        private float _pixelsPerScreen;

        public CursorHint CursorHint => CursorHint.Clickable;

        public override void OnBeginDrag(PointerEventData _eventData)
        {
            Vector2 _way = _eventData.position - _eventData.pressPosition;
            bool _down = _eventData.button == PointerEventData.InputButton.Left && _way.y < 0f && -_way.y > Mathf.Abs(_way.x) * 1.5f;
            if (_down && interactable && CanPull != null && CanPull())
            {
                _pulling = true;
                _pixelsPerScreen = (float)LetterWritingTimeline.ScreenHeight / Mathf.Max(1, Screen.height);
                Pull(_eventData);
                return;
            }
            base.OnBeginDrag(_eventData);
        }

        public override void OnDrag(PointerEventData _eventData)
        {
            if (_pulling) Pull(_eventData);
            else base.OnDrag(_eventData);
        }

        public override void OnEndDrag(PointerEventData _eventData)
        {
            if (!_pulling)
            {
                base.OnEndDrag(_eventData);
                return;
            }
            _pulling = false;
            Pulled?.Invoke(Share(_eventData), false);
        }

        private void Pull(PointerEventData _eventData) => Pulled?.Invoke(Share(_eventData), true);

        private float Share(PointerEventData _eventData) =>
            Mathf.Clamp01((_eventData.pressPosition.y - _eventData.position.y) * _pixelsPerScreen / (float)LetterWritingTimeline.PullPixels);

        protected override void OnDisable()
        {
            if (_pulling)
            {
                _pulling = false;
                Pulled?.Invoke(0f, false);
            }
            base.OnDisable();
        }
    }
}
