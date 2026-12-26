using UnityEngine;

namespace Avatars.Cosmetics
{
    /// <summary>
    /// The cat's neck bone, which the artist's skeleton lacks: it turns half as much as the head, so the skin of the neck
    /// (CatNeckBuilder) bends between the body and the head instead of caving in when the head is turned far.
    /// Runs after everything that turns the head: the clips, <see cref="AvatarHeadLook"/> (200), the chaining (210).
    /// Presentation only.
    /// </summary>
    [DefaultExecutionOrder(220)]
    public class CatNeckBend : MonoBehaviour
    {
        [SerializeField] private Transform _head;
        [SerializeField] private Transform _neck;
        [Tooltip("The head's turn at rest, in the bone they both hang on.")]
        [SerializeField] private Quaternion _headAtRest = Quaternion.identity;
        [SerializeField] private Quaternion _neckAtRest = Quaternion.identity;

        private void LateUpdate() => Follow();

        /// <summary>Places the neck for the head's pose of now (an editor render has no LateUpdate).</summary>
        public void Follow()
        {
            if (_head == null || _neck == null) return;
            Quaternion turned = _head.localRotation * Quaternion.Inverse(_headAtRest);
            _neck.SetLocalPositionAndRotation(_head.localPosition, Quaternion.Slerp(Quaternion.identity, turned, 0.5f) * _neckAtRest);
        }
    }
}
