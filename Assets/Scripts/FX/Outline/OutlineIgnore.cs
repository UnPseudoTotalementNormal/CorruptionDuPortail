using UnityEngine;

namespace FX
{
    /// <summary>
    /// While enabled, this part of an outlined object draws no outline: a corruptor that flies off to its target while the
    /// other one, still usable, keeps its own.
    /// </summary>
    [DisallowMultipleComponent]
    public class OutlineIgnore : MonoBehaviour
    {
        private void OnEnable() => RefreshAbove();

        private void OnDisable() => RefreshAbove();

        private void RefreshAbove()
        {
            OutlineTarget _target = GetComponentInParent<OutlineTarget>(true);
            if (_target)
            {
                _target.Refresh();
            }
        }
    }
}
