using System;
using UnityEngine;

namespace Avatars
{
    /// <summary>
    /// The volume of the cats' emote voices (meow, sob, hiss: <see cref="CatVoice"/>), set by each player in Options ›
    /// Audio and kept between games (Wouh, 2026-11-21: with no cooldown people will spam them, a setting to lower or mute
    /// them). Local only: it changes what this player hears, never what the others hear. 0 mutes them.
    /// </summary>
    public static class EmoteVolume
    {
        private const string Key = "EmoteVolume";
        private const float Default = 1f;

        /// <summary>Raised when the volume changes (another options panel keeps its slider in sync).</summary>
        public static event Action<float> OnChanged;

        public static float Value => Mathf.Clamp01(PlayerPrefs.GetFloat(Key, Default));

        public static bool Muted => Value <= 0.001f;

        public static void Set(float _volume)
        {
            _volume = Mathf.Clamp01(_volume);
            if (Mathf.Approximately(_volume, Value)) return;
            bool _wasMuted = Muted;
            PlayerPrefs.SetFloat(Key, _volume);
            // A slider drag changes it every frame: only muting and unmuting are logged; each voice played logs its volume.
            if (_wasMuted != Muted)
                Diagnostics.Logs.GameLog.Info("ui", "ui.setting", "name", "emoteVolume", "muted", Muted, "value", _volume);
            OnChanged?.Invoke(_volume);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnChanged = null;
    }
}
