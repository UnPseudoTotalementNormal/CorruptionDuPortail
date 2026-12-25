using CorruptionDuPortail.Domain;
using UnityEngine;

namespace Board.UI.PowerBar.Acts
{
    /// <summary>
    /// The Robot's totem (asset tracker: MissingNo-like texture glitch; maquettes objets-animes v1, J1): a normal totem that
    /// breaks for a third of a second now and then. Drives the shader Corruption/Totem Glitch.
    /// </summary>
    public class TotemGlitch : MonoBehaviour
    {
        [SerializeField] private float everySeconds = 3f;

        private const float ShapesPerSecond = 15f;

        private static readonly int SlipId = Shader.PropertyToID("_Slip");
        private static readonly int JumpId = Shader.PropertyToID("_Jump");
        private static readonly int MissingId = Shader.PropertyToID("_Missing");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int LightId = Shader.PropertyToID("_Light");

        // The breaks of one loop: a flicker, the real one, a hiccup (start, length).
        private static readonly Vector2[] Breaks = { new Vector2(1.20f, 0.12f), new Vector2(1.44f, 0.34f), new Vector2(1.95f, 0.08f) };

        private Renderer _renderer;
        private SeaweedStrands _seaweed;
        private MaterialPropertyBlock _block;

        /// <summary>Whether the texture is broken at this second of the loop.</summary>
        public static bool BrokenAt(float _second)
        {
            foreach (Vector2 _break in Breaks)
            {
                if (_second > _break.x && _second < _break.x + _break.y)
                {
                    return true;
                }
            }
            return false;
        }

        private void Update() => Pose(Time.time);

        public void Pose(float _t)
        {
            if (!_renderer)
            {
                _seaweed = GetComponentInChildren<SeaweedStrands>(true);
                _renderer = System.Array.Find(GetComponentsInChildren<Renderer>(true), _x => !_x.GetComponent<SeaweedStrands>());
                _block = new MaterialPropertyBlock();
            }
            float _broken = BrokenAt(_t % everySeconds) ? 1f : 0f;
            float _shape = Mathf.Floor(_t * ShapesPerSecond) % 997f;
            // Index 0: the slime of a copied power is a second material of the same renderer.
            _renderer.GetPropertyBlock(_block, 0);
            // Tied up in Ugës's seaweed, only its texture breaks: slices slipping out would go through the strands.
            _block.SetFloat(SlipId, _seaweed && _seaweed.gameObject.activeSelf ? 0f : 0.55f * _broken);
            _block.SetFloat(JumpId, 0.50f * _broken);
            _block.SetFloat(MissingId, 0.26f * _broken);
            _block.SetFloat(SeedId, ActCurves.Hash(_shape) * 9f);
            _block.SetFloat(LightId, _broken > 0f ? 0.7f + 0.9f * ActCurves.Hash(_shape + 3f) : 1f + 0.08f * Mathf.Sin(_t * Mathf.PI * 4f / 3f));
            _renderer.SetPropertyBlock(_block, 0);
        }
    }
}
