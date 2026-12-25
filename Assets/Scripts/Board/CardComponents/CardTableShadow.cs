using UnityEngine;
using UnityEngine.Assertions;

namespace Board.CardComponents
{
    /// <summary>
    /// The thin shadow of a card lying on the table (maquettes reglages-graphiques v1, O1 in R1's unchanged light, Poyo
    /// 2026-12-25). The night's lamps hang right over the table, so a card lying flat casts nothing to its side: a body that
    /// is never drawn, only its shadow is, lies under it a little to the right and below. The lamps really cast it: it goes
    /// with their light, sways with the lamp of the player's turn, and softens like the other shadows.
    /// Only on the table: by day the cards are on the screen, and on the cork wall they stand up.
    /// </summary>
    [DefaultExecutionOrder(340)] // after the card's own movements of the frame
    public class CardTableShadow : MonoBehaviour
    {
        [SerializeField] private CardVisualComponents _card;
        [Tooltip("The card's body.")]
        [SerializeField] private Transform _body;
        [Tooltip("The body that only casts (Shadows Only), a child of the card's body.")]
        [SerializeField] private MeshRenderer _caster;
        [Tooltip("How far it shows on the right and at the bottom of the card (metres, on the table).")]
        [SerializeField] private Vector2 _offset = new(0.085f, -0.07f);
        [Tooltip("How far above the table it lies (metres): under the card's face, above the shadow bias.")]
        [SerializeField] private float _height = 0.05f;

        private const float HighestLift = 1f; // a card taken by the pointer rises 0.35
        private const float FlatFrom = 0.99f;

        private void Awake()
        {
            Assert.IsNotNull(_card, "CardTableShadow._card is not wired — wire it on Card.prefab.");
            Assert.IsNotNull(_body, "CardTableShadow._body is not wired — wire 3DModel on Card.prefab.");
            Assert.IsNotNull(_caster, "CardTableShadow._caster is not wired — wire TableShadow on Card.prefab.");
        }

        private void LateUpdate()
        {
            Vector3 _at = _body.position;
            float _above = _at.y - _card.hoverSurfaceY;
            bool _lying = !_card.inScreenRow && _above > -0.1f && _above < HighestLift && Mathf.Abs(_body.up.y) > FlatFrom;
            if (_caster.enabled != _lying) _caster.enabled = _lying;
            if (_lying) _caster.transform.position = new Vector3(_at.x + _offset.x, _card.hoverSurfaceY + _height, _at.z + _offset.y);
        }
    }
}
