using System;
using Diagnostics.Logs;
using UnityEngine;

namespace Presentation
{
    /// <summary>
    /// The air around a lit lamp: the glow its light leaves in the dust and the motes adrift in it, given to LampAirFeature as
    /// shader globals, which are nothing while no lamp is lit. One lamp at a time: over the circle by day (<see cref="DayLamp"/>),
    /// over the table on the player's turn at night (<c>FX.AwakeningLight</c>), each with its own look; the defaults here are
    /// the day's, voted (maquettes jolie-lumiere v1, V0: « un peu trop de mouvement de poussière, à baisser légèrement »).
    /// The glow is the costly part: on a game that runs slowly it is worked out more coarsely, then not at all (the dust
    /// stays). One game, one speed: every lamp shares that.
    /// </summary>
    [Serializable]
    public sealed class LampAir
    {
        [Header("The glow")]
        [ColorUsage(false, true), Tooltip("What the dust shows of the lamp's light.")]
        public Color colour = new(0.74f, 0.35f, 0.13f);
        [Tooltip("Metres from the bulb where the glow has lost half of itself.")]
        public float fade = 4f;
        [Range(-0.9f, 0.9f), Tooltip("Above 0 it glows more when the lamp is faced.")]
        public float forward = 0.2f;
        [Tooltip("Thickness of the air (x), strength (y), size (z) and drift (w) of its lumps.")]
        public Vector4 density = new(0.05f, 0.5f, 0.02f, 0.02f);
        [Tooltip("The lit volume the air is worked out in: its centre under the bulb, its radius (metres).")]
        public float centreBelow = 14f;
        public float radius = 36f;
        [Range(0, 2), Tooltip("The finest it is worked out here, whatever the game's speed: 0 fine, 1 coarse, 2 no glow.")]
        public int finest;

        [Header("The dust")]
        public int motes = 2200;
        public Vector3 dustHalfSize = new(32f, 16f, 32f);
        public float dustCentreBelow = 11f;
        [Tooltip("Metres a mote wanders around its place.")]
        public float dustWander = 2.4f;
        [Tooltip("How fast the dust lives, against the voted loop V0.")]
        public float dustSpeed = 0.65f;
        [Tooltip("Size (x), brightness (y), distance it fades in over (z), share of big soft ones (w).")]
        public Vector4 dustLook = new(0.1f, 25f, 8f, 0.04f);

        private static readonly int LampId = Shader.PropertyToID("_DayLamp");
        private static readonly int DirectionId = Shader.PropertyToID("_LampAirDirection");
        private static readonly int ConeId = Shader.PropertyToID("_LampAirCone");
        private static readonly int ColourId = Shader.PropertyToID("_LampAirColour");
        private static readonly int VolumeId = Shader.PropertyToID("_LampAirVolume");
        private static readonly int DensityId = Shader.PropertyToID("_LampAirDensity");
        private static readonly int StepsId = Shader.PropertyToID("_LampAirSteps");
        private static readonly int DustBoxId = Shader.PropertyToID("_LampDustBox");
        private static readonly int DustCentreId = Shader.PropertyToID("_LampDustCentre");
        private static readonly int DustLookId = Shader.PropertyToID("_LampDustLook");

        /// <summary>The air of this lamp's light, at this power (1 = as tuned), at this moment of the dust's drift.</summary>
        public void Put(Light _light, float _power, float _seconds)
        {
            Vector3 _bulb = _light.transform.position;
            Shader.SetGlobalVector(LampId, new Vector4(_bulb.x, _bulb.y, _bulb.z, _power));
            Vector3 _way = _light.transform.forward;
            float _outer = Mathf.Cos(_light.spotAngle * 0.5f * Mathf.Deg2Rad);
            float _scale = 1f / Mathf.Max(0.001f, Mathf.Cos(_light.innerSpotAngle * 0.5f * Mathf.Deg2Rad) - _outer);
            Shader.SetGlobalVector(DirectionId, new Vector4(_way.x, _way.y, _way.z, forward));
            Shader.SetGlobalVector(ConeId, new Vector4(_scale, -_outer * _scale, fade * fade, _light.range));
            Color _air = colour.linear * _power;
            Shader.SetGlobalVector(ColourId, new Vector4(_air.r, _air.g, _air.b, motes));
            Shader.SetGlobalVector(VolumeId, new Vector4(_bulb.x, _bulb.y - centreBelow, _bulb.z, radius));
            Shader.SetGlobalVector(DensityId, density);
            Shader.SetGlobalVector(StepsId, Details[Mathf.Max(Detail, finest)]);
            Shader.SetGlobalVector(DustBoxId, new Vector4(dustHalfSize.x, dustHalfSize.y, dustHalfSize.z, dustWander));
            Shader.SetGlobalVector(DustCentreId, new Vector4(_bulb.x, _bulb.y - dustCentreBelow, _bulb.z, _seconds * dustSpeed));
            Shader.SetGlobalVector(DustLookId, dustLook);
        }

        /// <summary>No lamp is lit: nothing of it reaches the other views (the night, the tablet's cat, the menu).</summary>
        public static void Out()
        {
            Shader.SetGlobalVector(LampId, Vector4.zero);
            Shader.SetGlobalVector(ColourId, Vector4.zero);
        }

        // ---- how finely the glow is worked out: x steps (0 = no glow), y how many times smaller than the screen. The testers'
        // own machines (playtest logs, December 2026) say why the speed decides and not the card's memory: an Intel UHD plays at
        // 7 images a second and an Arc at 35, and both announce gigabytes (the PC's).

        private static readonly Vector4[] Details = { new(16f, 2f), new(9f, 4f), Vector4.zero };
        private const float CoarseUnderFps = 45f;
        private const float NoGlowUnderFps = 20f;
        private const float WatchSeconds = 3f;
        private const float SettleSeconds = 2f; // a phase comes up (cards, cats): not the lamp's doing
        private const float LongestFrame = 0.25f; // a hitch is not a slow game

        private static float _watched;
        private static int _watchedFrames;

        /// <summary>0 fine, 1 coarse, 2 no glow at all.</summary>
        internal static int Detail { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void StartGame() => StartAgain(SystemInfo.graphicsMemorySize < 3000 ? 1 : 0);

        internal static void StartAgain(int _detail)
        {
            Detail = _detail;
            JustLit();
        }

        /// <summary>A lamp just came on: the next seconds do not say how fast the game runs under it.</summary>
        public static void JustLit()
        {
            _watched = -SettleSeconds;
            _watchedFrames = 0;
        }

        /// <summary>One more frame under a lit lamp: every few seconds, the glow is made as coarse as the speed asks for. Never
        /// finer again before the game is started again: going back and forth would show.</summary>
        public static void Watch(float _frameSeconds)
        {
            _watched += Mathf.Min(_frameSeconds, LongestFrame);
            if (_watched <= 0f)
            {
                return;
            }
            _watchedFrames++;
            if (_watched < WatchSeconds)
            {
                return;
            }
            float _fps = _watchedFrames / _watched;
            _watched = 0f;
            _watchedFrames = 0;
            int _asked = _fps < NoGlowUnderFps ? 2 : _fps < CoarseUnderFps ? 1 : 0;
            if (_asked > Detail)
            {
                GameLog.Info("light", "light.day-air", "detail", _asked, "was", Detail, "fps", _fps);
                Detail = _asked;
            }
        }
    }
}
