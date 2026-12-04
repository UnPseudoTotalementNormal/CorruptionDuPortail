using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoiceSystem
{
    /// <summary>
    /// Who you hear right now, for the microphone drawn next to their name (mockups logo-micro v1: A1 name above the cat,
    /// B3 waves, N1 their card at night, L1 their lobby label). A ScriptableObject channel, like CameraModeChannel: the
    /// <see cref="VoiceChatManager"/> is the only writer, the card and the lobby board read it. Only voices this client
    /// plays are in it, so never your own and never someone you do not hear (at night an Élu sees no anomaly's microphone).
    /// It also carries the art and the layout shared by every surface.
    /// </summary>
    [CreateAssetMenu(menuName = "Corruption/Voice Activity Channel", fileName = "VoiceActivity")]
    public class VoiceActivityChannel : ScriptableObject
    {
        // Layout in heights of the microphone, from the drawing (micro 98 x 130 px, waves 50 x 96 and 67 x 135, mockup B3).
        public const float MicAspect = 98f / 130f;
        public const float NearWidth = 50f / 130f;
        public const float NearHeight = 96f / 130f;
        public const float FarWidth = 67f / 130f;
        public const float FarHeight = 135f / 130f;
        /// <summary>Centre of the near / far waves from the microphone's centre.</summary>
        public const float NearOffset = 0.66f;
        public const float FarOffset = 0.92f;
        /// <summary>From the end of the name to the microphone's centre: room for the left waves.</summary>
        public const float Lead = 1.45f;

        [Tooltip("The microphone of the push-to-talk key hint, in white (tinted like the name it follows).")]
        [SerializeField] private Sprite _mic;
        [Tooltip("The waves nearest the microphone, facing right (mirrored on the left).")]
        [SerializeField] private Sprite _arcNear;
        [Tooltip("The outer waves, facing right (mirrored on the left).")]
        [SerializeField] private Sprite _arcFar;

        public Sprite Mic => _mic;
        public Sprite ArcNear => _arcNear;
        public Sprite ArcFar => _arcFar;

        [NonSerialized] private readonly Dictionary<ulong, float> _levels = new();

        /// <summary>The night is on: the microphone goes on the cards (N1); by day only above the cats (A1).</summary>
        public bool Night { get; private set; }

        // Domain reload is disabled: a SO's runtime state survives Play sessions.
        private void OnEnable()
        {
            _levels.Clear();
            Night = false;
        }

        /// <summary>The voice level (0..1) of a seat you hear now, 0 when silent or not heard.</summary>
        public float LevelOf(ulong seat) => _levels.TryGetValue(seat, out float level) ? level : 0f;

        /// <summary>VoiceChatManager only: the level of a voice it plays.</summary>
        public void SetLevel(ulong seat, float level)
        {
            if (level <= 0f)
            {
                _levels.Remove(seat);
                return;
            }
            _levels[seat] = level;
        }

        /// <summary>VoiceChatManager only.</summary>
        public void SetNight(bool night)
        {
            if (night == Night)
            {
                return;
            }
            Night = night;
            Diagnostics.Logs.GameLog.Info("voice", "voice.mic.night", "night", night);
        }

        /// <summary>VoiceChatManager only: the voice stopped (despawn, back to the menu).</summary>
        public void Clear()
        {
            _levels.Clear();
            Night = false;
        }
    }
}
