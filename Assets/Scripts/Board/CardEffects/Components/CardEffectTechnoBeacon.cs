using Characters.Powers.PowerObjects;
using UnityEngine;

namespace Board.Components
{
    /// <summary>
    /// The Technomancer's beacon, planted upright on a card. By day the cards stand on the right of the screen, seen from
    /// the side: its bulb leaned out over the next card (2026-12-27). There it turns toward the player, on its foot.
    /// </summary>
    [DefaultExecutionOrder(340)] // after DayScreenRows has placed the cards for this frame
    public class CardEffectTechnoBeacon : CardEffectComponent
    {
        // Not the whole way: straight in front of the eye, the bulb would hide its stem.
        private const float TowardEye = 0.8f;
        private const float TurnSeconds = 0.8f; // the card's flight between the table and the screen

        [SerializeField] private Material notCorruptedMaterial;
        [SerializeField] private Material corruptedMaterial;
        [SerializeField] private Renderer targetRenderer;
        
        private PersonalBeaconObject beacon;
        private Card card;
        private Quaternion upright;
        private float turned;
        
        public override void Initialize(Card _card, object _effectData = null)
        {
            base.Initialize(_card, _effectData);
            card = _card;
            if (targetRenderer != null) upright = targetRenderer.transform.localRotation;
            
            beacon = _effectData as PersonalBeaconObject;
            if (beacon == null)
            {
                Debug.LogError("CardEffectTechnoBeacon: effectData is not a PersonalBeaconObject");
                return;
            }
            
            beacon.onCorruptedBeaconChanged += OnCorruptedStateChanged;
            
            UpdateMaterial(beacon.isCorruptedValue);
        }
        
        private void LateUpdate()
        {
            if (card == null || targetRenderer == null)
            {
                return;
            }
            Camera _eye = Camera.main;
            float _to = card.visualComponents.inScreenRow && _eye != null ? TowardEye : 0f;
            if (turned <= 0f && _to <= 0f)
            {
                return;
            }
            turned = Mathf.MoveTowards(turned, _to, Time.deltaTime / TurnSeconds);
            Transform _model = targetRenderer.transform;
            _model.localRotation = upright;
            if (_eye != null)
            {
                Quaternion _lean = Quaternion.FromToRotation(transform.up, _eye.transform.position - _model.position);
                _model.rotation = Quaternion.Slerp(Quaternion.identity, _lean, turned) * _model.rotation;
            }
        }

        private void OnCorruptedStateChanged(bool isCorrupted)
        {
            UpdateMaterial(isCorrupted);
        }
        
        private void UpdateMaterial(bool isCorrupted)
        {
            if (targetRenderer == null)
            {
                Debug.LogWarning("CardEffectTechnoBeacon: targetRenderer is not assigned");
                return;
            }
            
            targetRenderer.material = isCorrupted ? corruptedMaterial : notCorruptedMaterial;
        }
        
        private void OnDestroy()
        {
            if (beacon != null)
            {
                beacon.onCorruptedBeaconChanged -= OnCorruptedStateChanged;
            }
        }
    }
}

