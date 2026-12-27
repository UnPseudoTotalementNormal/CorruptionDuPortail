using System.Collections.Generic;
using Board;
using UnityEngine;
using UnityEngine.Rendering;

namespace UI.BoardUI
{
    /// <summary>
    /// How the cards of a choice (a player, a role) are lit and set off (maquettes ecrans-choix v3, P0): a light of their own,
    /// a warm edge on the one aimed at, a shade over the others. CardPickerManager says what is on the screen; nothing here
    /// decides anything of the choice. The darkened room behind them is the FrostCanvas's own material (PickerBackdrop).
    /// </summary>
    public class PickerStage : MonoBehaviour
    {
        [Tooltip("The camera that draws the cards over the darkened room.")]
        [SerializeField] private Camera cardsCamera;
        [SerializeField] private Material auraMaterial;

        [Header("Light on the cards (their camera only)")]
        [SerializeField] private Color lightColour = new(1f, 0.9f, 0.76f);
        [SerializeField] private float lightIntensity = 1.05f;
        [SerializeField] private Vector3 lightAngles = new(74f, 24f, 0f);

        [Header("Around a card")]
        [SerializeField] private Color auraColour = new(1f, 0.6f, 0.24f);
        [SerializeField] private float auraAimed = 0.62f;
        [Tooltip("On the card pinned on the right (the player whose role is guessed).")]
        [SerializeField] private float auraPinned = 0.14f;
        [Tooltip("Shade over the cards while nobody is aimed at, then over the others once one is.")]
        [SerializeField] private float shadeAtRest = 0.06f;
        [SerializeField] private float shadeOthers = 0.4f;

        private const float AuraFadeSeconds = 0.4f;

        private readonly Dictionary<Card, PickerCardAura> _auras = new();
        private readonly List<Light> _putOut = new();
        private Light[] _roomLights = System.Array.Empty<Light>();
        private Light _cardsLight;
        private Card _aimed, _pinned;
        private bool _open;
        private float _litUntil = float.MinValue;

        private void Awake()
        {
            _cardsLight = new GameObject("PickerCardsLight").AddComponent<Light>();
            _cardsLight.transform.SetParent(transform, false);
            _cardsLight.transform.rotation = Quaternion.Euler(lightAngles);
            _cardsLight.type = LightType.Directional;
            _cardsLight.color = lightColour;
            _cardsLight.intensity = lightIntensity;
            _cardsLight.shadows = LightShadows.None;
            _cardsLight.enabled = false;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += LightTheCards;
            RenderPipelineManager.endCameraRendering += GiveTheRoomBack;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= LightTheCards;
            RenderPipelineManager.endCameraRendering -= GiveTheRoomBack;
            PutTheRoomBack();
        }

        /// <summary>A choice opens.</summary>
        public void Open()
        {
            _open = true;
            _aimed = _pinned = null;
            _litUntil = float.MaxValue;
            _roomLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
        }

        /// <summary>A card of this choice.</summary>
        public void Add(Card _card)
        {
            if (!_card) return;
            _auras[_card] = PickerCardAura.Put(_card.transform, auraMaterial, _card.gameObject.layer);
            Refresh();
        }

        /// <summary>The card on the right: shown with the choice, not one of its answers.</summary>
        public void Pin(Card _card)
        {
            _pinned = _card;
            Add(_card);
        }

        /// <summary>The card aimed at, null for none.</summary>
        public void Aim(Card _card)
        {
            if (!_open || _aimed == _card) return;
            _aimed = _card;
            Refresh();
        }

        /// <summary>The choice closes; the cards that leave keep their light for this long.</summary>
        public void Close(float _leavingSeconds)
        {
            if (!_open) return;
            _open = false;
            _aimed = _pinned = null;
            foreach (PickerCardAura _aura in _auras.Values)
            {
                if (_aura) _aura.Leave(_leavingSeconds > 0f ? AuraFadeSeconds : 0f);
            }
            _auras.Clear();
            _litUntil = Time.time + _leavingSeconds;
        }

        private void Refresh()
        {
            foreach (KeyValuePair<Card, PickerCardAura> _pair in _auras)
            {
                if (!_pair.Value) continue;
                if (_pair.Key == _aimed) _pair.Value.Show(auraColour, auraAimed, 0f);
                else if (_pair.Key == _pinned) _pair.Value.Show(auraColour, auraPinned, 0f);
                else _pair.Value.Show(auraColour, 0f, _aimed ? shadeOthers : shadeAtRest);
            }
        }

        // Under the lamps of the room the cards at the ends of the fan were black (outside the cone of the lamp of my turn)
        // and those in the middle burnt out: while their camera draws, their own light is the only one.
        private void LightTheCards(ScriptableRenderContext _context, Camera _camera)
        {
            if (_camera != cardsCamera || !_open && Time.time >= _litUntil) return;
            PutTheRoomBack();
            foreach (Light _light in _roomLights)
            {
                if (!_light || !_light.enabled || _light == _cardsLight) continue;
                _light.enabled = false;
                _putOut.Add(_light);
            }
            _cardsLight.enabled = true;
        }

        private void GiveTheRoomBack(ScriptableRenderContext _context, Camera _camera)
        {
            if (_camera == cardsCamera) PutTheRoomBack();
        }

        private void PutTheRoomBack()
        {
            foreach (Light _light in _putOut)
            {
                if (_light) _light.enabled = true;
            }
            _putOut.Clear();
            if (_cardsLight) _cardsLight.enabled = false;
        }
    }
}
