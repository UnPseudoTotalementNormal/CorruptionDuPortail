#region

using System;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TransformComposition;
using UnityEngine;

#endregion

namespace Board.CardComponents
{
    [System.Serializable]
    public class CardRoleAnimation : BaseCardAnimation
    {
        private const float ZOOM_ANIMATION_DURATION = 0.35f;
        /// <summary>The hovered card's scale. The role picker's fan counts on it to know where the card is drawn.</summary>
        public const float HOVER_ZOOM = 1.1f;
        /// <summary>How far the hovered card slides up along its slant (its own forward, which is up on screen: the camera
        /// looks down at the board). The role picker's fan counts on it to know where the card is drawn.</summary>
        public const float HOVER_LIFT = 4f;
        private const string HOVER_LAYER = "Hover";

        protected override void Hover(Canvas _cardCanvas)
        {
            var hoverLayer = visualComponents.compositor.GetLayer(HOVER_LAYER);
            
            hoverLayer.DOKill();
            hoverLayer.DOLocalMove(visualComponents.compositor.transform.forward * HOVER_LIFT, ZOOM_ANIMATION_DURATION).SetEase(Ease.OutQuint);
            hoverLayer.DOScale(HOVER_ZOOM, ZOOM_ANIMATION_DURATION).SetEase(Ease.OutQuint);
        }

        protected override void UnHover(Canvas _cardCanvas)
        {
            var hoverLayer = visualComponents.compositor.GetLayer(HOVER_LAYER);
            
            hoverLayer.DOKill();
            hoverLayer.DOLocalMove(Vector3.zero, ZOOM_ANIMATION_DURATION).SetEase(Ease.OutQuint);
            hoverLayer.DOScale(1f, ZOOM_ANIMATION_DURATION).SetEase(Ease.OutQuint);
        }

        public override void OnClick()
        {
            var clickLayer = visualComponents.compositor.GetLayer("Click");
            clickLayer.DOKill(true);
            clickLayer.DOPunchScale(Vector3.one * 0.15f, 0.2f, 1, 0.2f);
        }

        public override UniTask FlipToBack(bool _instant = false, Action _onFlipStart = null)
        {
            Debug.LogWarning("FlipToBack should not be called on role cards");
            return UniTask.CompletedTask;
        }

        public override UniTask FlipToFront(bool _instant = false, Action _onFlipStart = null)
        {
            Debug.LogWarning("FlipToFront should not be called on role cards");
            return UniTask.CompletedTask;
        }
    }
}

