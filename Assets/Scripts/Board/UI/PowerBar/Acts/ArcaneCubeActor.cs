using CorruptionDuPortail.Domain;
using UnityEngine;
using static CorruptionDuPortail.Domain.ActCurves;

namespace Board.UI.PowerBar.Acts
{
    /// <summary>
    /// The Occult Mage's arcane cube (maquettes objets-animes v1). D1: its light tells what Targeted Corruption will give.
    /// Bright red, its stones ajar: the target's role too. Dark red: Embrace of Shadows was used, it only corrupts. Out: used.
    /// E1: when it is used, a stream of embers leaves the cube and settles on the card, which rots; the cube goes out.
    /// </summary>
    public class ArcaneCubeActor : PowerObjectActor
    {
        [Tooltip("The cube's middle; its stones are under it, the core first.")]
        [SerializeField] private Transform body;
        [Tooltip("Emission at light 1 (the cracks' map gives where).")]
        [SerializeField, ColorUsage(false, true)] private Color cracks = new Color(3.4f, 0.03f, 0.02f);

        private const int Embers = 260;
        private const float RestHeight = 1.05f;
        private const float RestTurn = 0.44f;
        private const float ChangeSeconds = 1.1f;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color Ember = new Color(1f, 0.29f, 0.13f).linear;
        private static readonly Color Rot = new Color(1f, 0.10f, 0.03f).linear;
        private static readonly Color Aura = new Color(1f, 0.08f, 0.03f).linear;
        private static readonly Color Heart = new Color(1f, 0.54f, 0.35f).linear;
        private static readonly Color Gold = new Color(1f, 0.69f, 0.23f).linear;

        private struct Stone
        {
            public Transform transform;
            public Vector3 place, away;
            public Quaternion pose;
        }

        private Stone[] _stones;
        private Material _lit;
        private SeaweedStrands _seaweed;
        private float _bright; // 0 = dark red or out, 1 = bright red
        private float _on;     // 0 = out

        public override PowerActKind Kind => PowerActKind.Cube;
        /// <summary>How bright its cracks are (tests).</summary>
        public float Light { get; private set; }

        protected override void OnBound()
        {
            MeshRenderer[] _parts = System.Array.FindAll(body.GetComponentsInChildren<MeshRenderer>(true), _x => !_x.GetComponent<SeaweedStrands>());
            _seaweed = body.GetComponentInChildren<SeaweedStrands>(true);
            _lit = new Material(_parts[0].sharedMaterial) { hideFlags = HideFlags.DontSave };
            _stones = new Stone[_parts.Length];
            for (int _i = 0; _i < _parts.Length; _i++)
            {
                _parts[_i].sharedMaterial = _lit;
                Transform _part = _parts[_i].transform;
                _stones[_i] = new Stone
                {
                    transform = _part,
                    place = _part.localPosition,
                    pose = _part.localRotation,
                    away = _part.parent.InverseTransformDirection((_parts[_i].bounds.center - body.position).normalized),
                };
            }
            _on = State.UsesLeft > 0 ? 1f : 0f;
            _bright = State.TellsRole ? 1f : 0f;
        }

        protected override void OnUnbound()
        {
            if (_lit)
            {
                DestroySafely(_lit);
            }
        }

        protected override void OnActEnded()
        {
            _on = 0f;
            _bright = 0f;
        }

        protected override void Pose(float _seconds)
        {
            float _step = _seconds / ChangeSeconds;
            if (!Acting) // the use is spent as soon as it is asked: the act dims the light itself
            {
                _on = Mathf.MoveTowards(_on, State.UsesLeft > 0 ? 1f : 0f, _step);
                _bright = Mathf.MoveTowards(_bright, State.UsesLeft > 0 && State.TellsRole ? 1f : 0f, _step);
            }
            float _alive = Ease(_on), _vivid = Ease(_bright), _t = Clock;
            float _dim = 0.17f + 0.06f * Mathf.Sin(_t * 1.7f);
            float _light = Mix(_dim, 1.15f + 0.08f * Mathf.Sin(_t * 5f), _vivid) * _alive;
            float _open = 0.15f * _vivid * _alive - 0.03f * (1f - _alive);
            float _height = RestHeight + (0.15f * _vivid + 0.08f * Mathf.Sin(_t * 2f)) * _alive - 0.05f * (1f - _alive);
            float _turn = RestTurn + 0.12f * Mathf.Sin(_t * 0.8f) * _alive;
            float _sparks = (0.90f * _vivid + 0.12f) * _alive;

            if (Acting && Target)
            {
                float _a = ActTime, _flash = Bump(_a, 0f, 0.8f), _left = 1f - Smooth(_a, 1.6f, 2.6f), _starts = Smooth(_a, 0f, 0.4f);
                _light = Mathf.Max(_light, _dim + 0.85f * _starts) * _left + 0.7f * _flash;
                _open = (Mathf.Max(_open, 0.20f * _starts) + 0.15f * _flash) * _left - 0.03f * (1f - _left);
                _height = Mix(RestHeight - 0.05f, _height + 0.3f * _starts, _left);
                _turn += 0.25f * Mathf.Sin(_a * 0.9f) * _left;
                _sparks = Mathf.Max(_sparks, 0.7f) * _left;
                Pour(_a);
                CardRots(_a);
            }

            Light = _light;
            Vector3 _place = At(0f, _height, 0f);
            body.SetPositionAndRotation(_place, Quaternion.Euler(0f, _turn * Mathf.Rad2Deg, 0f));
            float _overheat = Mathf.Clamp01(_light - 1.3f);
            _lit.SetColor(EmissionId, new Color(cracks.r, cracks.g + 0.17f * _overheat, cracks.b + 0.10f * _overheat) * _light);
            // Tied up in Ugës's seaweed, its stones stay shut: they would come out through it.
            Spread(_seaweed && _seaweed.gameObject.activeSelf ? Mathf.Min(_open, 0f) : _open, _t, _light);

            Particles.Add(_place, 3.6f + _light * 1.2f, 0.07f * _light, ActParticles.Look.Glow, Aura);
            Particles.Add(_place, 1.5f + _open * 0.9f, 0.16f * Mathf.Clamp(_light - 0.8f, 0f, 1.4f), ActParticles.Look.Glow, Heart);
            Particles.Add(At(0f, 0.05f, 0f), 7f, 0.05f * _light, ActParticles.Look.Glow, Aura);
            Smoulder(_t, _place, _sparks);
        }

        private void Spread(float _open, float _t, float _light)
        {
            for (int _i = 1; _i < _stones.Length; _i++) // 0 is the core
            {
                float _far = 0.55f + Hash(_i) * 0.9f, _wave = Mathf.Sin(_t * (1.1f + Hash(_i + 40)) + _i * 2.1f);
                Vector3 _axis = new Vector3(Hash(_i) - 0.5f, Hash(_i + 9) - 0.5f, Hash(_i + 5) - 0.5f).normalized;
                Stone _stone = _stones[_i];
                _stone.transform.SetLocalPositionAndRotation(
                    _stone.place + _stone.away * (_open * _far * (0.85f + 0.15f * _wave) + 0.012f * _wave * Mathf.Min(1f, _light)),
                    _stone.pose * Quaternion.AngleAxis(Mathf.Max(0f, _open) * _wave * 20f, _axis));
            }
        }

        // Embers that rise from the cube all the time.
        private void Smoulder(float _t, Vector3 _from, float _strength)
        {
            for (int _i = 0; _i < 40; _i++)
            {
                float _life = 1.8f + 1.6f * Hash(_i + 2), _q = Mathf.Repeat(_t / _life + Hash(_i), 1f);
                float _angle = Hash(_i + 7) * Mathf.PI * 2f + _q * 1.6f * (Hash(_i + 4) - 0.5f);
                float _reach = 1.1f * (0.35f + 0.75f * Hash(_i + 13)) + _q * 0.7f;
                Particles.Add(_from + new Vector3(Mathf.Cos(_angle) * _reach, _q * 2.4f, Mathf.Sin(_angle) * _reach + _q * 0.5f),
                    0.07f + 0.10f * Hash(_i + 31), _strength * Mathf.Min(1f, _q * 6f) * (1f - _q) * (0.6f + 0.4f * Mathf.Sin(_t * 13f + _i)),
                    ActParticles.Look.Spark, Ember);
            }
        }

        // The stream: each ember leaves in turn, swirls on its way and settles somewhere on the card.
        private void Pour(float _a)
        {
            Vector3 _card = Target.Middle;
            Vector3 _by = new Vector3(Mix(Foot.x, _card.x, 0.30f) - 1.6f, Foot.y + 3.2f, Mix(Foot.z, _card.z, 0.55f));
            for (int _i = 0; _i < Embers; _i++)
            {
                float _leaves = 0.15f + 1.35f * Mathf.Pow(Hash(_i), 1.1f), _q = Share(_a, _leaves, _leaves + 0.95f + 0.25f * Hash(_i + 6));
                if (_q <= 0f || _q >= 1f)
                {
                    continue;
                }
                Vector3 _from = At((Hash(_i + 1) - 0.5f) * 1.5f, 1.6f, (Hash(_i + 2) - 0.5f) * 1.4f);
                Vector3 _to = _card + new Vector3((Hash(_i + 3) - 0.5f) * Target.Size.x * 0.85f, 0.1f, (Hash(_i + 5) - 0.5f) * Target.Size.y * 0.9f);
                Vector3 _place = Arc(_from, _by, _to, Ease(_q));
                float _angle = Hash(_i + 8) * Mathf.PI * 2f + _q * 9f, _wide = 0.34f * Mathf.Sin(Mathf.PI * _q);
                Particles.Add(_place + new Vector3(Mathf.Cos(_angle) * _wide, 0f, Mathf.Sin(_angle) * _wide), 0.10f + 0.17f * Hash(_i + 11),
                    1.25f * Mathf.Min(1f, _q * 8f) * (1f - 0.35f * _q), ActParticles.Look.Spark, Ember);
            }
        }

        private void CardRots(float _a)
        {
            float _reveal = PowerActTimeline.Reveal(Kind, true), _spread = Smooth(_a, 1.1f, 2.3f);
            float _shakes = _spread * (1f - Smooth(_a, _reveal, 3.0f));
            Target.Pose(new CardRot.Look
            {
                Veins = _spread,
                Fade = 1f - Smooth(_a, 3.1f, 4.4f),
                Heat = 0.12f * Smooth(_a, 1.0f, 1.5f) * (1f - Smooth(_a, 1.9f, 2.7f)),
                TiltZ = 0.018f * Mathf.Sin(_a * 45f) * _shakes,
            }, _a);
            Vector3 _card = Target.Middle;
            Particles.Add(_card + Vector3.up * 0.4f, 5.5f, 0.26f * Bump(_a, 0.9f, 2.9f), ActParticles.Look.Glow, Rot);
            float _glint = Bump(_a, 2.95f, 4.0f);
            Particles.Add(_card + new Vector3(Target.Size.x * 0.36f, 0.4f, Target.Size.y * 0.37f), 1.6f + _glint, 0.7f * _glint,
                ActParticles.Look.Glow, Gold);
        }
    }
}
