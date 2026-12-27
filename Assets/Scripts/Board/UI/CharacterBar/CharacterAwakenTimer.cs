#region

using System.Linq;
using Characters;
using GameLogic;
using GameLogic.GameStates;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.UI;

#endregion

namespace Board.UI.CharacterBar
{
    public class CharacterAwakenTimer : MonoBehaviour
    {
        public AwakeningTimerType awakeningTimerType = AwakeningTimerType.SpecificCharacter;
        
        [SerializeField] private Image timerImage;

        private Role role;

        private AwakeningState awakeningState;
        private int awakeningLayerIndex;

        /// <summary>The remaining time is on screen: this role is the one awake, as every player sees it.</summary>
        public bool IsShowing => timerImage != null && timerImage.gameObject.activeSelf;

        private void Start()
        {
            role = GetComponentInParent<CharactersBarObject>().playerCharacter.role;
            
            awakeningState = (AwakeningState)CompositionRoot.For(NetworkManager.Singleton).GameManager.GetGameStates(typeof(AwakeningState)).FirstOrDefault();
            Assert.IsNotNull(awakeningState, "AwakeningState is null");
            
            awakeningLayerIndex = awakeningState.GetAwakeningLayerIndex(role);
        }

        private bool _loggedTeardown;

        public void Update()
        {
            // Playtest 2026-12-05 (SALUT): leaving a game, the network and the characters go before this bar, and the
            // reads below threw a NullReferenceException every frame until the scene unloaded.
            NetworkManager _network = NetworkManager.Singleton;
            if (awakeningState == null || role == null || _network == null || !_network.IsListening)
            {
                HideDuringTeardown("network-or-state-gone");
                return;
            }

            if (awakeningLayerIndex == awakeningState.currentAwakeningIndex)
            {
                // Story 12.3: prefab-resident UI leaf (CharacterBarObject prefab) — resolves through the sanctioned
                // CompositionRoot.For(Singleton) instead of the CharacterManager God-Object façade.
                ICharacterQuery _characters = CompositionRoot.For(_network).CharacterQuery;
                Character _characterOwner = _characters?.GetCharacters(false)?
                    .FirstOrDefault(c => c != null && c.ownerClientId.Value == role.ownerClientId);
                if (_characterOwner == null)
                {
                    HideDuringTeardown("owner-gone");
                    return;
                }
                bool _isAnySameRoleAwakened = _characters.GetCharacters(false)
                    .Any(c => c != null && c.role != null && c.role.IsTheSameRole(role) && c.isAwakened.Value);
                if ((awakeningTimerType == AwakeningTimerType.SpecificCharacter && _characterOwner.isAwakened.Value) ||
                    (awakeningTimerType == AwakeningTimerType.AnyRole && _isAnySameRoleAwakened))
                {
                    UpdateTimer();
                }
                else
                {
                    timerImage.gameObject.SetActive(false);
                }
            }
            else
            {
                timerImage.gameObject.SetActive(false);
            }
        }

        // Once per bar: the game is being left, the timer has nothing to show.
        private void HideDuringTeardown(string _reason)
        {
            if (timerImage != null) timerImage.gameObject.SetActive(false);
            if (_loggedTeardown) return;
            _loggedTeardown = true;
            Diagnostics.Logs.GameLog.Info("ui", "ui.awaken-timer.idle", "reason", _reason);
        }

        private void UpdateTimer()
        {
            float _timer = awakeningState.currentAwakeningTimer;
            float _maxTimer = awakeningState.currentAwakeningMaxTime;
            float _percentage = (_timer / _maxTimer);
            timerImage.fillAmount = _percentage;
            timerImage.gameObject.SetActive(true);
        }

        public enum AwakeningTimerType
        {
            AnyRole,
            SpecificCharacter
        }
    }
}
