using System;
using UnityEngine;

namespace Avatars
{
    /// <summary>
    /// How far the view turns for a move of the mouse, set by each player in the options and kept between games. A factor
    /// on the speeds tuned in the scenes: 1 = those speeds. It goes everywhere the locked mouse steers: the walk of the
    /// lobby, the seated view, the orbit around an emote, the emote wheel's stick. Local only, never networked.
    /// </summary>
    public static class MouseSensitivity
    {
        public const float Min = 0.25f;
        public const float Max = 4f;
        public const float Default = 1f;
        /// <summary>How near the middle of the slider the paw catches on the default.</summary>
        public const float SnapDistance = 0.03f;
        /// <summary>The PlayerPrefs key of the choice.</summary>
        public const string Key = "MouseSensitivity";

        private static float s_factor = Default;
        private static bool s_loaded;

        /// <summary>Raised when the factor changes (another options panel keeps its slider in sync).</summary>
        public static event Action<float> OnChanged;

        /// <summary>Read every frame by the cameras: PlayerPrefs is only asked once.</summary>
        public static float Factor
        {
            get
            {
                if (!s_loaded)
                {
                    s_factor = Clamp(PlayerPrefs.GetFloat(Key, Default));
                    s_loaded = true;
                }
                return s_factor;
            }
        }

        /// <summary>The player's choice, kept for the next launches.</summary>
        public static void Set(float _factor)
        {
            _factor = Clamp(_factor);
            PlayerPrefs.SetFloat(Key, _factor);
            Apply(_factor);
        }

        /// <summary>This process only, nothing saved (autoplay: PlayerPrefs are shared by every process of the PC, and the
        /// bots' gestures are measured at the default speed).</summary>
        public static void UseForThisSession(float _factor) => Apply(Clamp(_factor));

        /// <summary>Slider position (0 to 1) of a factor. Each half multiplies or divides by the same amount, so the
        /// default sits in the middle and a small move of the slider feels the same at both ends.</summary>
        public static float ToSlider(float _factor) => Mathf.InverseLerp(Mathf.Log(Min), Mathf.Log(Max), Mathf.Log(Clamp(_factor)));

        /// <summary>Factor of a slider position (0 to 1), rounded to the two decimals shown: two players with the same number
        /// have the same speed.</summary>
        public static float FromSlider(float _position) =>
            Clamp((float)Math.Round(Mathf.Exp(Mathf.Lerp(Mathf.Log(Min), Mathf.Log(Max), _position)), 2));

        /// <summary>The slider position kept for a position asked: the middle (the default) when it is near.</summary>
        public static float SnapSlider(float _position)
        {
            float _default = ToSlider(Default);
            return Mathf.Abs(_position - _default) < SnapDistance ? _default : _position;
        }

        private static void Apply(float _factor)
        {
            bool _changed = !Mathf.Approximately(_factor, Factor);
            s_factor = _factor;
            if (_changed) OnChanged?.Invoke(_factor);
        }

        // A damaged save (NaN) would freeze the view for good: back to the default.
        private static float Clamp(float _factor) => float.IsNaN(_factor) ? Default : Mathf.Clamp(_factor, Min, Max);

        // Domain reload is disabled: a value set for one session must not leak into the next Play.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnChanged = null;
            s_loaded = false;
        }
    }
}
