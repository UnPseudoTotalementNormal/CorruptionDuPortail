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
    /// (rendering layers: the floor carries <see cref="CircleLayer"/> only, the cats both). It gives the air around it
    /// (<see cref="LampAir"/>) and the edge of the cats' fur (CatToon) what they need as shader globals, which are nothing while
    /// it is out. On the player's turn at night the same lamp comes on again, over the table: <c>FX.AwakeningLight</c>.
    /// The vote candle and the chaining lower it like the cats' own lights; it goes up out of the way of a chained cat.
    /// Local presentation only.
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

        [Tooltip("The glow under the bulb and the dust adrift in it: their look here is the voted one.")]
        [SerializeField] private LampAir _air = new();

        [Header("The light behind the fur")]
        [ColorUsage(false, true)]
        [SerializeField] private Color _rimColour = new(5f, 2.1f, 0.68f);
        [SerializeField] private float _rimPower = 5f;
        [Tooltip("How much it comes from above (x), what reaches the fur facing us (y), the loose tufts' share (z), metres from the lamp where it dies (w).")]
        [SerializeField] private Vector4 _rimShape = new(1.1f, 0.05f, 0.5f, 75f);

        private static readonly int RimColourId = Shader.PropertyToID("_DayLampRim");
        private static readonly int RimShapeId = Shader.PropertyToID("_DayLampRimShape");

        private float _circleBase;
        private float _nearBase;
        private Vector3 _rest;
        private bool _based;
        private bool? _shown;

        /// <summary>The vote candle lowers the lamp as it burns down (T19), 1 = as tuned.</summary>
        public float CandleDim { get; set; } = 1f;

        private void Awake()
        {
            Assert.IsNotNull(_day, "DayLamp._day is not wired — wire the DayTableTransition in GameScene.");
            Assert.IsNotNull(_catSpotlights, "DayLamp._catSpotlights is not wired — wire the CatSpotlights in GameScene.");
            Assert.IsNotNull(_tableLight, "DayLamp._tableLight is not wired — wire the MainLight in GameScene.");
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
                if (Application.isFocused) LampAir.Watch(Time.unscaledDeltaTime);
                float _dark = _catSpotlights.Darken; // the chaining's (1 = none)
                Apply(CandleDim * _dark, Mathf.InverseLerp(1f, 0.3f, _dark), Time.unscaledTime);
            }
        }

        private void Show(bool _lit)
        {
            _shown = _lit;
            if (_lit) LampAir.JustLit();
            ReadBases();
            _lamp.gameObject.SetActive(_lit);
            _circleLight.enabled = _lit;
            _nearLight.enabled = _lit;
            if (_tableLight != null) _tableLight.enabled = !_lit;
            if (!_lit) Out();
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
            LampAir.Out();
            Shader.SetGlobalVector(RimColourId, Vector4.zero);
        }

        /// <summary>The lamp at this power (1 = as tuned), raised by a share of its lift.</summary>
        internal void Apply(float _power, float _raised, float _seconds)
        {
            ReadBases();
            _circleLight.intensity = _circleBase * _power;
            _nearLight.intensity = _nearBase * _power;
            _lamp.localPosition = _rest + Vector3.up * (_lift * Mathf.SmoothStep(0f, 1f, _raised));

            _air.Put(_circleLight, _power, _seconds);
            Color _rim = _rimColour.linear * _power;
            Shader.SetGlobalVector(RimColourId, new Vector4(_rim.r, _rim.g, _rim.b, _rimPower));
            Shader.SetGlobalVector(RimShapeId, _rimShape);
        }
    }
}
