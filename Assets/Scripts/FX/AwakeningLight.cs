using Characters;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using Extensions;
using FMODUnity;
using GameLogic;
using Presentation;
using UnityEngine;
using UnityEngine.Assertions;

namespace FX
{
    /// <summary>
    /// The local player's turn at night (maquettes jolie-lumiere v2, T1 « la lampe du jour se rallume », Poyo 2026-12-23):
    /// the day's lamp comes on again, over the table. Its bulb catches, hesitates, then holds
    /// (<see cref="TurnLampTimeline"/>); it swings a moment, so the shadows on the table sway; the dust drifts through its
    /// light (<see cref="LampAir"/>) and the table's own bluish light gives way to it. When the turn ends it crackles and dies.
    /// The lamp itself is not shown: it would hang right under the night's eye, which looks straight down. Each player sees
    /// their own turn only. Replaces a flat orange light that faded in over a second.
    /// </summary>
    public class AwakeningLight : MonoBehaviour
    {
        [SerializeField] private Light lightComponent;
        private float baseIntensity;
        private Vector3 rest;

        private bool isTurnedOn = false;

        [SerializeField] private EventReference turnOnSoundEvent;
        [SerializeField] private EventReference turnOffSoundEvent;
        // Story 7.4 lane A: scene-wired, replacing the GameManager hub-hop.
        [SerializeField] private CharacterManager characterManager;
        // Story 9.1 (Epic 9 / D3): read slice of the scene-wired characterManager (D-NFR6 internal-narrowing).
        private ICharacterQuery CharacterQuery => characterManager;
        // Story 8.3 lane A: scene-wired GameManager, narrowed to the loop-command slice (IGameLoop).
        [SerializeField] private GameManager gameManager;
        private IGameLoop Loop => gameManager;

        [Tooltip("The table's own light (MainLight), which gives way to the lamp.")]
        [SerializeField] private LightManager room;
        [Range(0f, 1f), Tooltip("What is left of the table's own light under the lamp.")]
        [SerializeField] private float roomLeft = 0.4f;
        [Tooltip("How far the lamp would swing if nothing slowed it down (metres): along the table, then across it.")]
        [SerializeField] private Vector2 swingReach = new(1.9f, 0.57f);
        [Tooltip("The glow under the bulb and the dust between the eye and the table.")]
        [SerializeField] private LampAir air = new()
        {
            colour = new Color(1f, 0.84f, 0.64f), density = new Vector4(0.0025f, 0.5f, 0.05f, 0.02f), centreBelow = 7f, radius = 16f, finest = 1,
            motes = 170, dustHalfSize = new Vector3(13f, 5.5f, 9f), dustCentreBelow = 7.5f, dustWander = 1.3f, dustLook = new Vector4(0.085f, 6f, 3.5f, 0.05f),
        };

        // The seats' cards and the picker come up as the turn starts: a long frame there must not eat the bulb's hesitation.
        private const float LongestStep = 0.1f;

        private float level; // of its light, 1 = as tuned
        private float levelWhenLeft;
        private float sinceSwitch;
        private float sinceLit;

        private void Start()
        {
            Assert.IsNotNull(characterManager, "AwakeningLight.characterManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(gameManager, "AwakeningLight.gameManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(room, "AwakeningLight.room is not wired — wire the LightManager in GameScene (the composition root).");
            ReadBases();
            Loop.onGameStarted += OnGameStarted;
        }

        internal void ReadBases()
        {
            if (lightComponent == null)
            {
                lightComponent = GetComponent<Light>();
            }
            baseIntensity = lightComponent.intensity;
            rest = lightComponent.transform.position;
            lightComponent.enabled = false;
        }

        // Story 11.4 lifecycle hygiene: cache the exact character whose NetworkVariable we subscribe to,
        // so OnDestroy can unsubscribe from the same instance.
        private Character _subscribedAwakeningCharacter;

        private void OnGameStarted()
        {
            if (_subscribedAwakeningCharacter != null)
            {
                _subscribedAwakeningCharacter.isAwakened.OnValueChanged -= OnAwakeningChanged;
            }
            _subscribedAwakeningCharacter = CharacterQuery.GetLocalCharacter(false);
            if (_subscribedAwakeningCharacter == null)
            {
                GameLog.Warn("light", "light.turn-lamp.no-local-character");
                return;
            }
            _subscribedAwakeningCharacter.isAwakened.OnValueChanged += OnAwakeningChanged;
            // Back in the game in the middle of their own turn: lit at once. Left lit by the game before: out.
            OnAwakeningChanged(isTurnedOn, _subscribedAwakeningCharacter.isAwakened.Value);
        }

        private void OnDestroy()
        {
            // Mirror the two subscriptions (Start → onGameStarted, OnGameStarted → isAwakened).
            if (gameManager != null)
            {
                Loop.onGameStarted -= OnGameStarted;
            }
            if (_subscribedAwakeningCharacter != null)
            {
                _subscribedAwakeningCharacter.isAwakened.OnValueChanged -= OnAwakeningChanged;
            }
            if (level > 0f)
            {
                LampAir.Out();
            }
        }

        private void OnAwakeningChanged(bool _previousValue, bool _newValue)
        {
            if (_newValue)
            {
                TurnOnLight();
            }
            else
            {
                TurnOffLight();
            }
        }

        private void TurnOnLight()
        {
            if (isTurnedOn)
            {
                return;
            }
            GameLog.Info("light", "light.turn-lamp", "lit", true);
            Switch(true);
            turnOnSoundEvent.TryPlayOneShot();
        }

        private void TurnOffLight()
        {
            if (!isTurnedOn)
            {
                return;
            }
            GameLog.Info("light", "light.turn-lamp", "lit", false, "seconds", sinceLit);
            Switch(false);
            turnOffSoundEvent.TryPlayOneShot();
        }

        internal void Switch(bool _on)
        {
            isTurnedOn = _on;
            levelWhenLeft = level;
            sinceSwitch = 0f;
            if (_on)
            {
                sinceLit = 0f;
                LampAir.JustLit();
            }
        }

        // Real time, like the parchment that unrolls meanwhile (NightTurnBanner).
        private void LateUpdate()
        {
            if (!isTurnedOn && level <= 0f)
            {
                return;
            }
            // A window left aside is slowed down by the system: nothing to read there.
            if (Application.isFocused) LampAir.Watch(Time.unscaledDeltaTime);
            Advance(Mathf.Min(Time.unscaledDeltaTime, LongestStep));
        }

        /// <summary>The lamp this many seconds later: its bulb, its swing, its air, and the table's own light giving way to it.</summary>
        internal void Advance(float _seconds)
        {
            sinceSwitch += _seconds;
            sinceLit += _seconds;
            level = isTurnedOn ? (float)TurnLampTimeline.Catching(sinceSwitch) : levelWhenLeft * (float)TurnLampTimeline.Dying(sinceSwitch);
            float _swing = (float)TurnLampTimeline.Swing(sinceLit);
            lightComponent.enabled = level > 0f;
            lightComponent.intensity = baseIntensity * level;
            lightComponent.transform.position = rest + new Vector3(swingReach.x * _swing, 0f, swingReach.y * _swing);
            if (room != null)
            {
                room.LampShare = Mathf.Lerp(1f, roomLeft, level);
            }
            if (level > 0f)
            {
                air.Put(lightComponent, level, Time.unscaledTime);
            }
            else
            {
                LampAir.Out();
            }
        }

        private void Reset()
        {
            lightComponent = GetComponent<Light>();
        }
    }
}
