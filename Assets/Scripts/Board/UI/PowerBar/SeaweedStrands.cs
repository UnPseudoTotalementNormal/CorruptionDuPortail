using UnityEngine;

namespace Board.UI.PowerBar
{
    /// <summary>
    /// The seaweed of a copied power (maquettes objets-animes v1, H1): strands draped once on this object's real shape by
    /// SeaweedDraper, hidden until <see cref="SingleUseSlimeMark"/> coats the object. The shader Corruption/Seaweed makes
    /// them live without ever entering the object. The slime on them takes the coat's colour: green or red keeps its meaning.
    /// </summary>
    public class SeaweedStrands : MonoBehaviour
    {
        private static readonly int SlimeColourId = Shader.PropertyToID("_SlimeColor");
        private static readonly int FilmId = Shader.PropertyToID("_Film");

        /// <summary>Shows the strands, wet with this coat's slime.</summary>
        public void Wear(Material _coat)
        {
            var _renderer = GetComponent<Renderer>();
            if (_coat && _coat.HasColor(SlimeColourId))
            {
                var _block = new MaterialPropertyBlock();
                _block.SetColor(FilmId, _coat.GetColor(SlimeColourId));
                _renderer.SetPropertyBlock(_block);
            }
            gameObject.SetActive(true);
        }

        public void TakeOff() => gameObject.SetActive(false);
    }
}
