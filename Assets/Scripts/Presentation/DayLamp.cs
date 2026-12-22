using System;
using Diagnostics.Logs;
using UnityEngine;
using UnityEngine.Assertions;

namespace Presentation
{
    /// <summary>
    /// The day's light (maquettes jolie-lumiere v1: L1 + V0, in today's black, D1; Poyo and Wouh, 2026-12-22, after Wouh's
    /// picture of the 17th): one lamp hanging over the middle of the players' circle. It appears and goes under the day's own
    /// dark, with the table (<see cref="DayTableTransition"/>): never a light that jumps in sight. Their remarks are in the
    /// values: the orange stays light (a thin line on the fur, a glow under the bulb, nothing on the faces), the dust drifts
    /// slowly. No room around: Alex is making it.
    /// The lamp is two lights in the same place: one for the floor and the cats, one, gentler, for what stands close under it
    /// (rendering layers: the floor carries <see cref="CircleLayer"/> only, the cats both). It gives the air (LampAirFeature)
    /// and the edge of the cats' fur (CatToon) what they need as shader globals, which are nothing while it is out.
    /// The vote candle and the chaining lower it like the cats' own lights; it goes up out of the way of a chained cat.
    /// The air is the costly part: on a game that runs slowly it is worked out more coarsely, then not at all (the lamp, its
    /// light and its dust stay). Local presentation only.
    /// </summary>
    [DefaultExecutionOrder(310)] // after the cats' lights (300), whose dark it follows
    public class DayLamp : MonoBehaviour
    {
        /// <summary>The rendering layer of what the lamp's own light reaches ("Light Layer 1").</summary>
        public const uint CircleLayer = 1u << 1;

        [Header("What it follows")]
        [SerializeField] private DayTableTransition _day;
        [SerializeField] private CatSpotlights _catSpotlights;
        [Tooltip("The light over the table (MainLight): it gives way to the lamp by day.")]
        [SerializeField] private Light _tableLight;

        [Header("The lamp")]
        [Tooltip("Shade, bulb and cord: shown by day, up out of the way while a chained cat floats in the middle (T19).")]
        [SerializeField] private Transform _lamp;
        [Tooltip("Its light on the floor and the cats.")]
        [SerializeField] private Light _circleLight;
        [Tooltip("Its light on what stands around it: the skip table, the side table, the chairs, the names over the cats.")]
        [SerializeField] private Light _nearLight;
        [Tooltip("How far up it goes for a chained cat (metres).")]
        [SerializeField] private float _lift = 24f;

        [Header("The air")]
        [ColorUsage(false, true), Tooltip("What the dust shows of the lamp's light.")]
        [SerializeField] private Color _airColour = new(0.74f, 0.35f, 0.13f);
        [Tooltip("Metres from the bulb where the glow has lost half of itself.")]
        [SerializeField] private float _airFade = 4f;
        [Range(-0.9f, 0.9f), Tooltip("Above 0 it glows more when the lamp is faced.")]
        [SerializeField] private float _airForward = 0.2f;
        [Tooltip("Thickness of the air (x), strength (y), size (z) and drift (w) of its lumps.")]
        [SerializeField] private Vector4 _airDensity = new(0.05f, 0.5f, 0.02f, 0.02f);
        [Tooltip("The lit volume the air is worked out in: its centre under the bulb, its radius (metres).")]
        [SerializeField] private float _airCentreBelow = 14f;
        [SerializeField] private float _airRadius = 36f;

        [Header("The dust")]
        [SerializeField] private int _motes = 2200;
        [SerializeField] private Vector3 _dustHalfSize = new(32f, 16f, 32f);
        [SerializeField] private float _dustCentreBelow = 11f;
        [Tooltip("Metres a mote wanders around its place.")]
        [SerializeField] private float _dustWander = 2.4f;
        [Tooltip("How fast the dust lives, against the voted loop V0 (« un peu trop de mouvement, à baisser légèrement »).")]
        [SerializeField] private float _dustSpeed = 0.65f;
        [Tooltip("Size (x), brightness (y), distance it fades in over (z), share of big soft ones (w).")]
        [SerializeField] private Vector4 _dustLook = new(0.1f, 25f, 8f, 0.04f);

        [Header("The light behind the fur")]
        [ColorUsage(false, true)]
        [SerializeField] private Color _rimColour = new(5f, 2.1f, 0.68f);
        [SerializeField] private float _rimPower = 5f;
        [Tooltip("How much it comes from above (x), what reaches the fur facing us (y), the loose tufts' share (z), metres from the lamp where it dies (w).")]
        [SerializeField] private Vector4 _rimShape = new(1.1f, 0.05f, 0.5f, 75f);

        private static readonly int LampId = Shader.PropertyToID("_DayLamp");
        private static readonly int RimColourId = Shader.PropertyToID("_DayLampRim");
        private static readonly int RimShapeId = Shader.PropertyToID("_DayLampRimShape");
        private static readonly int DirectionId = Shader.PropertyToID("_LampAirDirection");
        private static readonly int ConeId = Shader.PropertyToID("_LampAirCone");
        private static readonly int ColourId = Shader.PropertyToID("_LampAirColour");
        private static readonly int VolumeId = Shader.PropertyToID("_LampAirVolume");
        private static readonly int DensityId = Shader.PropertyToID("_LampAirDensity");
        private static readonly int StepsId = Shader.PropertyToID("_LampAirSteps");
        private static readonly int DustBoxId = Shader.PropertyToID("_LampDustBox");
        private static readonly int DustCentreId = Shader.PropertyToID("_LampDustCentre");
        private static readonly int DustLookId = Shader.PropertyToID("_LampDustLook");

        // How finely the air is worked out: x steps (0 = no air), y how many times smaller than the screen. The testers' own
        // machines (playtest logs, December 2026) say why the speed decides and not the card's memory: an Intel UHD plays at 7
        // images a second and an Arc at 35, and both announce gigabytes (the PC's).
        private static readonly Vector4[] AirDetails = { new(16f, 2f), new(9f, 4f), Vector4.zero };
        private const float CoarseUnderFps = 45f;
        private const float NoAirUnderFps = 20f;
        private const float WatchSeconds = 3f;
        private const float SettleSeconds = 2f; // the day comes up (cards, cats): not the lamp's doing
        private const float LongestFrame = 0.25f; // a hitch is not a slow game

        private float _circleBase;
        private float _nearBase;
        private Vector3 _rest;
        private bool _based;
        private bool? _shown;
        private int _detail;
        private float _watched;
        private int _watchedFrames;

        /// <summary>The vote candle lowers the lamp as it burns down (T19), 1 = as tuned.</summary>
        public float CandleDim { get; set; } = 1f;

        private void Awake()
        {
            Assert.IsNotNull(_day, "DayLamp._day is not wired — wire the DayTableTransition in GameScene.");
            Assert.IsNotNull(_catSpotlights, "DayLamp._catSpotlights is not wired — wire the CatSpotlights in GameScene.");
            Assert.IsNotNull(_tableLight, "DayLamp._tableLight is not wired — wire the MainLight in GameScene.");
            _detail = SystemInfo.graphicsMemorySize < 3000 ? 1 : 0;
            Show(false);
        }

        private void OnDisable() => Out();

        private void LateUpdate()
        {
            bool _isDay = _day.TableHidden;
            if (_shown != _isDay)
            {
                GameLog.Info("light", "light.day-lamp", "lit", _isDay);
                Show(_isDay);
            }
            if (_isDay)
            {
                // A window left aside is slowed down by the system: nothing to read there.
                if (Application.isFocused) Watch(Time.unscaledDeltaTime);
                float _dark = _catSpotlights.Darken; // the chaining's (1 = none)
                Apply(CandleDim * _dark, Mathf.InverseLerp(1f, 0.3f, _dark), Time.unscaledTime);
            }
        }

        private void Show(bool _lit)
        {
            _shown = _lit;
            _watched = -SettleSeconds;
            _watchedFrames = 0;
            ReadBases();
            _lamp.gameObject.SetActive(_lit);
            _circleLight.enabled = _lit;
            _nearLight.enabled = _lit;
            if (_tableLight != null) _tableLight.enabled = !_lit;
            if (!_lit) Out();
        }

        /// <summary>One more frame by day: every few seconds, the air is made as coarse as the speed asks for. Never finer
        /// again before the game is started again: going back and forth would show.</summary>
        internal void Watch(float _frameSeconds)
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
            int _asked = _fps < NoAirUnderFps ? 2 : _fps < CoarseUnderFps ? 1 : 0;
            if (_asked > _detail)
            {
                GameLog.Info("light", "light.day-air", "detail", _asked, "was", _detail, "fps", _fps);
                _detail = _asked;
            }
        }

        private void ReadBases()
        {
            if (_based)
            {
                return;
            }
            _based = true;
            _circleBase = _circleLight.intensity;
            _nearBase = _nearLight.intensity;
            _rest = _lamp.localPosition;
        }

        // Nothing of the lamp reaches the fur or the air of another view (the night, the tablet's cat, the menu).
        private static void Out()
        {
            Shader.SetGlobalVector(LampId, Vector4.zero);
            Shader.SetGlobalVector(RimColourId, Vector4.zero);
            Shader.SetGlobalVector(ColourId, Vector4.zero);
        }

        /// <summary>The lamp at this power (1 = as tuned), raised by a share of its lift.</summary>
        internal void Apply(float _power, float _raised, float _seconds)
        {
            ReadBases();
            _circleLight.intensity = _circleBase * _power;
            _nearLight.intensity = _nearBase * _power;
            _lamp.localPosition = _rest + Vector3.up * (_lift * Mathf.SmoothStep(0f, 1f, _raised));

            Vector3 _bulb = _circleLight.transform.position;
            Shader.SetGlobalVector(LampId, new Vector4(_bulb.x, _bulb.y, _bulb.z, _power));
            Color _rim = _rimColour.linear * _power;
            Shader.SetGlobalVector(RimColourId, new Vector4(_rim.r, _rim.g, _rim.b, _rimPower));
            Shader.SetGlobalVector(RimShapeId, _rimShape);

            Vector3 _way = _circleLight.transform.forward;
            float _outer = Mathf.Cos(_circleLight.spotAngle * 0.5f * Mathf.Deg2Rad);
            float _scale = 1f / Mathf.Max(0.001f, Mathf.Cos(_circleLight.innerSpotAngle * 0.5f * Mathf.Deg2Rad) - _outer);
            Shader.SetGlobalVector(DirectionId, new Vector4(_way.x, _way.y, _way.z, _airForward));
            Shader.SetGlobalVector(ConeId, new Vector4(_scale, -_outer * _scale, _airFade * _airFade, _circleLight.range));
            Color _air = _airColour.linear * _power;
            Shader.SetGlobalVector(ColourId, new Vector4(_air.r, _air.g, _air.b, _motes));
            Shader.SetGlobalVector(VolumeId, new Vector4(_bulb.x, _bulb.y - _airCentreBelow, _bulb.z, _airRadius));
            Shader.SetGlobalVector(DensityId, _airDensity);
            Shader.SetGlobalVector(StepsId, AirDetails[_detail]);
            Shader.SetGlobalVector(DustBoxId, new Vector4(_dustHalfSize.x, _dustHalfSize.y, _dustHalfSize.z, _dustWander));
            Shader.SetGlobalVector(DustCentreId, new Vector4(_bulb.x, _bulb.y - _dustCentreBelow, _bulb.z, _seconds * _dustSpeed));
            Shader.SetGlobalVector(DustLookId, _dustLook);
        }
    }
}
