using UnityEngine;
using UnityEngine.Rendering;

namespace UI.BoardUI
{
    /// <summary>
    /// What a card of a choice wears while the choice is open (PickerStage): light spilling out from behind it, and a shade over
    /// it when another card is aimed at. Two quads in the card's plane, drawn after every card: the cards' own depth hides
    /// what is under them. Leaves with the choice, the card itself is not changed.
    /// </summary>
    public class PickerCardAura : MonoBehaviour
    {
        // The card's own units: 6.3 x 8.8, its face 0.05 above its middle, its neighbour in the fan 0.15 above.
        private static readonly Vector2 Half = new(3.15f, 4.4f);
        private const float UnderCard = 0.03f, OverCard = 0.085f, Reach = 1.3f;
        private const int SortingOrder = 1200; // over the focused cards' canvases (+500)

        private static readonly int ColorId = Shader.PropertyToID("_Color"), HalfId = Shader.PropertyToID("_Half"),
            LineId = Shader.PropertyToID("_Line"), ShadeId = Shader.PropertyToID("_Shade"), DstId = Shader.PropertyToID("_Dst");
        private static Mesh _quad;

        private Transform _light, _dark;
        private Material _lightMaterial, _darkMaterial;
        private Color _colour, _colourNow;
        private float _aura, _auraNow, _shade, _shadeNow;

        public static PickerCardAura Put(Transform _card, Material _source, int _layer)
        {
            var _object = new GameObject("PickerAura") { layer = _layer };
            _object.transform.SetParent(_card, false);
            var _made = _object.AddComponent<PickerCardAura>();
            _made._lightMaterial = new Material(_source);
            _made._lightMaterial.SetFloat(ShadeId, 0f);
            _made._lightMaterial.SetFloat(DstId, (float)BlendMode.One);
            _made._lightMaterial.SetVector(HalfId, new Vector4(Half.x, Half.y, 0.28f, Reach));
            _made._lightMaterial.SetColor(ColorId, Color.black);
            _made._darkMaterial = new Material(_source);
            _made._darkMaterial.SetFloat(ShadeId, 1f);
            _made._darkMaterial.SetFloat(DstId, (float)BlendMode.OneMinusSrcAlpha);
            _made._darkMaterial.SetVector(HalfId, new Vector4(Half.x, Half.y, 0.28f, Reach));
            _made._darkMaterial.SetColor(ColorId, Color.clear);
            _made._light = _made.Quad("Light", _made._lightMaterial, _layer, SortingOrder);
            _made._dark = _made.Quad("Shade", _made._darkMaterial, _layer, SortingOrder - 1);
            _made.LateUpdate();
            return _made;
        }

        public void Show(Color _of, float _strength, float _shadeOver)
        {
            _colour = _of;
            _aura = _strength;
            _shade = _shadeOver;
        }

        /// <summary>It fades, then goes; the card may well live on (a player's card goes back to the table).</summary>
        public void Leave(float _seconds)
        {
            Show(_colour, 0f, 0f);
            Destroy(gameObject, _seconds);
        }

        private Transform Quad(string _name, Material _material, int _layer, int _order)
        {
            var _object = new GameObject(_name) { layer = _layer };
            _object.transform.SetParent(transform, false);
            _object.AddComponent<MeshFilter>().sharedMesh = SharedQuad();
            var _renderer = _object.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.sortingOrder = _order;
            return _object.transform;
        }

        // The card's plane: x to its right, z up on screen.
        private static Mesh SharedQuad()
        {
            if (_quad) return _quad;
            float _x = Half.x + Reach, _z = Half.y + Reach;
            _quad = new Mesh
            {
                name = "PickerAura", hideFlags = HideFlags.DontSave,
                vertices = new[] { new Vector3(-_x, 0, -_z), new Vector3(-_x, 0, _z), new Vector3(_x, 0, _z), new Vector3(_x, 0, -_z) },
                uv = new[] { new Vector2(-_x, -_z), new Vector2(-_x, _z), new Vector2(_x, _z), new Vector2(_x, -_z) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            _quad.RecalculateBounds();
            return _quad;
        }

        private void LateUpdate()
        {
            float _k = 1f - Mathf.Exp(-Time.deltaTime * 13f);
            _auraNow = Mathf.Lerp(_auraNow, _aura, _k);
            _shadeNow = Mathf.Lerp(_shadeNow, _shade, _k);
            _colourNow = Color.Lerp(_colourNow, _colour, _k);
            _lightMaterial.SetColor(ColorId, _colourNow * _auraNow);
            _lightMaterial.SetFloat(LineId, Mathf.Clamp01(_auraNow));
            _darkMaterial.SetColor(ColorId, new Color(0f, 0f, 0f, _shadeNow));
            _light.gameObject.SetActive(_auraNow > 0.004f);
            _dark.gameObject.SetActive(_shadeNow > 0.004f);
            // A hidden player's card lies on its face: its own up points to the table.
            float _side = Vector3.Dot(transform.up, Vector3.up) >= 0f ? 1f : -1f;
            _light.localPosition = new Vector3(0f, -UnderCard * _side, 0f);
            _dark.localPosition = new Vector3(0f, OverCard * _side, 0f);
        }

        private void OnDestroy()
        {
            Destroy(_lightMaterial);
            Destroy(_darkMaterial);
        }
    }
}
