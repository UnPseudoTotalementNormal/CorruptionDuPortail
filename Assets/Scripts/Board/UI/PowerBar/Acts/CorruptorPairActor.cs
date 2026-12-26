using System;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using FX;
using UnityEngine;
using static CorruptionDuPortail.Domain.ActCurves;

namespace Board.UI.PowerBar.Acts
{
    /// <summary>
    /// The Occult Mage's two corruptors (maquettes objets-animes v1). A1: they circle each other calmly and chew in turn, one
    /// for each try left. B2, the role was guessed: the first one flies over the card, turns over and dives through its
    /// middle; the other waits for the second try. C2, missed: the card does not open, it bounces off, dizzy, and both flee
    /// into the dark. The wings beat at the artist's own tempo (Poyo, 2026-12-25: « beaucoup trop vite » in the mockup), and
    /// are heard on each beat, only while the power is being used: softly while he picks, then on the way to the card
    /// (maquettes objets-animes-sons v1 A2 + R1, « uniquement lorsque le pouvoir est en cours »).
    /// </summary>
    public class CorruptorPairActor : PowerObjectActor
    {
        [Serializable]
        public class Creature
        {
            public Transform body;
            public Animation wings;
            public SkinnedMeshRenderer[] mouths;
        }

        [SerializeField] private Creature[] creatures;
        [Tooltip("Wing beats: how many times the artist's loop plays in a second at rest (his own tempo is 0.7).")]
        [SerializeField] private float restingBeat = 0.7f;

        /// <summary>The circle of the two of them, across, and how much of it goes up and down the screen: their click box
        /// covers all of it (PropsAssetBuilder).</summary>
        public const float WideCircle = 0.74f, CircleDepth = 0.92f;
        private const float NarrowCircle = 0.30f; // one left
        private const float CircleSeconds = 3.4f;
        private const float RestLean = 0.30f;
        private const float ComeAndGoSeconds = 1.5f;
        private const float DiveScale = 1.22f;
        private const float WingLead = 0.08f;      // seconds from the start of a wing take to its clap (recipe power-acts)
        private const float WingAsideVolume = -6f; // dB against the one that flies to the card

        private static readonly int BaseColourId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly Color Ember = new Color(1f, 0.29f, 0.13f).linear;
        private static readonly Color Rot = new Color(1f, 0.10f, 0.03f).linear;
        private static readonly Color Gold = new Color(1f, 0.69f, 0.23f).linear;
        private static readonly Color Dust = new Color(1f, 0.85f, 0.63f).linear;

        private float[] _there;    // 0 = out of the screen, 1 = in the circle
        private float[] _beat;
        private int[] _claps;      // wing beats already heard (or let pass in silence)
        private bool _wingsHeard;
        private float _circle;
        private int _diver = -1;
        private Vector3 _diverFrom;
        private OutlineIgnore[] _noOutline;
        private SkinnedMeshRenderer[][] _skins; // the ones that wear the artist's texture
        private MaterialPropertyBlock _block;

        public override PowerActKind Kind => PowerActKind.Corruptors;
        /// <summary>How many are on the table (tests, autoplay).</summary>
        public int Shown { get; private set; }

        private int Wanted => Mathf.Clamp(State.UsesLeft, 0, creatures.Length);

        protected override void OnBound()
        {
            _there = new float[creatures.Length];
            _beat = new float[creatures.Length];
            _claps = new int[creatures.Length];
            _noOutline = new OutlineIgnore[creatures.Length];
            _skins = new SkinnedMeshRenderer[creatures.Length][];
            _block = new MaterialPropertyBlock();
            for (int _i = 0; _i < creatures.Length; _i++)
            {
                // The ones already used are the first: the one that waited for the second try is the last.
                _there[_i] = _i >= creatures.Length - Wanted ? 1f : 0f;
                _beat[_i] = _i * 0.5f;
                _claps[_i] = Mathf.FloorToInt(_beat[_i] - PowerActTimeline.WingClap);
                _skins[_i] = Array.FindAll(creatures[_i].body.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    _x => _x.sharedMaterial && _x.sharedMaterial.HasTexture(BaseMapId) && _x.sharedMaterial.GetTexture(BaseMapId));
                _noOutline[_i] = creatures[_i].body.gameObject.AddComponent<OutlineIgnore>();
                _noOutline[_i].enabled = false;
                if (creatures[_i].wings)
                {
                    creatures[_i].wings.playAutomatically = false;
                    creatures[_i].wings.Stop();
                }
            }
            _circle = Wanted > 1 ? WideCircle : NarrowCircle;
        }

        protected override void OnActStarted()
        {
            _diver = Array.FindIndex(_there, _x => _x > 0.5f);
            if (_diver < 0)
            {
                _diver = 0;
                _there[0] = 1f;
            }
            _diverFrom = Circle(_diver, Clock, _circle);
            _noOutline[_diver].enabled = true;
        }

        protected override void OnActEnded()
        {
            for (int _i = 0; _i < creatures.Length; _i++)
            {
                if (!ActSuccess || _i == _diver)
                {
                    _there[_i] = 0f;
                }
                _noOutline[_i].enabled = false;
            }
            _diver = -1;
        }

        protected override void Pose(float _seconds)
        {
            Shown = 0;
            for (int _i = 0; _i < creatures.Length; _i++)
            {
                bool _wanted = _i >= creatures.Length - Wanted;
                if (!Acting)
                {
                    _there[_i] = Mathf.MoveTowards(_there[_i], _wanted ? 1f : 0f, _seconds / ComeAndGoSeconds);
                }
            }
            bool _alone = Acting ? !ActSuccess ? false : ActTime > 0f : Wanted <= 1;
            _circle = Mathf.Lerp(_circle, _alone ? NarrowCircle : WideCircle, 1f - Mathf.Exp(-3.2f * _seconds));
            if (_wingsHeard != (Acting || State.InUse))
            {
                _wingsHeard = !_wingsHeard;
                GameLog.Info("power", "power.wings.heard", "on", _wingsHeard, "acting", Acting, "there", Wanted);
            }

            for (int _i = 0; _i < creatures.Length; _i++)
            {
                if (Acting && _i == _diver)
                {
                    if (ActSuccess) Dive(_i, ActTime, _seconds);
                    else Bounce(_i, ActTime, _seconds);
                }
                else if (Acting)
                {
                    Watch(_i, ActTime, _seconds);
                }
                else
                {
                    Rest(_i, _seconds);
                }
            }
            if (Acting && Target)
            {
                if (ActSuccess) CardOpens(ActTime);
                else CardHolds(ActTime);
            }
        }

        // ---- at rest (A1) ----------------------------------------------------------------------------------------

        private Vector3 Circle(int _i, float _t, float _radius)
        {
            float _angle = Mathf.PI * 2f * _t / CircleSeconds + _i * Mathf.PI;
            float _height = 0.9f + 0.12f * Mathf.Sin(_t * Mathf.PI * 6f / 6.8f + _i * 2f);
            return At(_radius * Mathf.Cos(_angle), _height, -_radius * CircleDepth * Mathf.Sin(_angle));
        }

        private static Vector3 CircleHeading(int _i, float _t)
        {
            float _angle = Mathf.PI * 2f * _t / CircleSeconds + _i * Mathf.PI;
            return new Vector3(-Mathf.Sin(_angle), 0f, -Mathf.Cos(_angle));
        }

        private static float Chewing(int _i, float _t)
        {
            float _loop = _t % CircleSeconds;
            return 0.26f + 0.06f * Mathf.Sin(_t * Mathf.PI * 6f / 6.8f + _i)
                         + 0.74f * Mathf.Max(Bite(_loop, 0.5f + _i * 1.7f, 0.46f), Bite(_loop, 0.98f + _i * 1.7f, 0.4f));
        }

        private void Rest(int _i, float _seconds)
        {
            float _k = Ease(_there[_i]);
            Vector3 _place = Circle(_i, Clock, _circle);
            Vector3 _heading = CircleHeading(_i, Clock);
            if (_k < 1f)
            {
                // Coming back for a new night (or leaving one never used): by the way they fled.
                Vector3 _out = OutOnTheLeft(0.40f - 0.08f * _i, 1.6f);
                _place = Vector3.Lerp(_out, _place, _k);
                _place.z += 0.6f * Mathf.Sin(Clock * 3f + _i) * (1f - _k);
                _heading = Vector3.Lerp((_place - _out).normalized, _heading, _k);
            }
            Put(_i, _place, Facing(RestLean + 0.3f * (1f - _k), _heading, 0f, 0.10f * Mathf.Sin(Clock * Mathf.PI * 4f / 6.8f + _i)),
                Vector3.one, Chewing(_i, Clock), 1f + 1.2f * (1f - _k), _there[_i] > 0f, _seconds);
        }

        // The one that is not flying to the card: it looks at it, then stays for the second try, or flees with the other.
        private void Watch(int _i, float _t, float _seconds)
        {
            if (_there[_i] <= 0f)
            {
                Put(_i, Foot, creatures[_i].body.rotation, Vector3.one, 0f, 0f, false, _seconds);
                return;
            }
            float _k = Smooth(_t, 0f, 1f);
            Vector3 _place = Circle(_i, Clock, _circle);
            Vector3 _to = (Target.Middle - _place).normalized;
            if (ActSuccess)
            {
                float _yes = Mathf.Max(Bite(_t, 4.10f, 0.5f), Bite(_t, 4.65f, 0.45f));
                float _looks = _k * (1f - Smooth(_t, 4.3f, 5.2f));
                Put(_i, _place, Facing(Mix(RestLean, 0.36f, _k), Vector3.Lerp(CircleHeading(_i, Clock), _to, _looks)),
                    Vector3.one * (1f + 0.12f * Bump(_t, 3.8f, 5.3f)), Mix(Chewing(_i, Clock), 0.3f + 0.75f * _yes, _k), 1f, true, _seconds);
                return;
            }
            float _flees = WatcherFlees(_t);
            Vector3 _way = Vector3.Lerp(_place, OutOnTheLeft(0.32f, 1.6f), _flees);
            _way.y += 1.2f * _flees + 0.5f * Bump(_t, 1.85f, 2.35f);
            _way.z -= 0.6f * Mathf.Sin(_t * 6f) * _flees;
            Vector3 _looksAt = Vector3.Lerp(Vector3.Lerp(CircleHeading(_i, Clock), _to, _k), new Vector3(-1f, 0f, 0.1f), Smooth(_t, 3.1f, 3.6f));
            Put(_i, _way, Facing(0.36f + 0.3f * Smooth(_t, 3.35f, 3.65f), _looksAt), Vector3.one * (1f + 0.15f * Bump(_t, 1.80f, 2.25f)),
                Mix(Chewing(_i, Clock), Mix(0.25f, 1.05f, Smooth(_t, 1.80f, 2.0f)), _k), 1f + 1.6f * Smooth(_t, 1.85f, 3.6f), _flees < 1f, _seconds);
        }

        // ---- the role was guessed (B2) ---------------------------------------------------------------------------

        private void Dive(int _i, float _t, float _seconds)
        {
            Vector3 _card = Target.Middle, _above = Over(_card, 2.7f, 0.33f), _high = Over(_card, 3.7f, 0.13f);
            float _up = Smooth(_t, 1.05f, 1.60f), _falls = In(Share(_t, 1.60f, 1.89f));
            Vector3 _place = _t < 1.10f
                ? FlyOver(_t, _above)
                : Vector3.Lerp(Vector3.Lerp(_above, _high, _up), Over(_card, -1.5f), _falls);
            float _lean = Mix(Mix(RestLean, 0.75f, Smooth(_t, 0f, 0.45f)), Mathf.PI * 0.97f, Smooth(_t, 1.0f, 1.60f));
            Vector3 _heading = Vector3.Lerp(_card - _diverFrom, Vector3.forward * 4f, Smooth(_t, 0.85f, 1.15f));
            Put(_i, _place, Facing(_lean, _heading), Vector3.one * (Mix(1f, DiveScale, _up) * (1f - 0.35f * _falls)),
                0.35f + 0.75f * Smooth(_t, 1.05f, 1.50f), 2.1f, _t < 1.95f, _seconds, 1f - Smooth(_t, 0f, 0.12f));
        }

        private Vector3 FlyOver(float _t, Vector3 _to)
        {
            Vector3 _by = Vector3.Lerp(_diverFrom, _to, 0.45f);
            _by.y = Foot.y + 3.6f;
            _by.x -= 0.9f;
            return Arc(_diverFrom, _by, _to, Smooth(_t, 0f, 1.10f));
        }

        private void CardOpens(float _t)
        {
            float _reveal = PowerActTimeline.Reveal(Kind, true);
            float _spread = Smooth(_t, 1.80f, 2.75f), _fades = Smooth(_t, 3.45f, 4.75f);
            float _shakes = _spread * (1f - Smooth(_t, _reveal, 3.35f));
            Target.Pose(new CardRot.Look
            {
                Veins = _spread,
                Fade = 1f - _fades,
                Hole = 0.30f * Smooth(_t, 1.57f, 1.75f) * (1f - Smooth(_t, 1.87f, 2.25f)),
                Heat = 0.16f * Bump(_t, 1.75f, 2.35f) + 0.10f * Bump(_t, 2.90f, 3.55f),
                Growth = -0.07f * Bump(_t, 1.75f, 2.05f),
                TiltZ = 0.022f * Mathf.Sin(_t * 47f) * _shakes,
                TiltX = 0.025f * Mathf.Sin(_t * 39f) * _shakes,
            }, _t);
            Vector3 _card = Target.Middle;
            Particles.Puff(60, _t - 1.80f, _card + Vector3.up * 0.2f, ActParticles.Look.Spark, Ember, 2.4f, 1.6f, 1f, 0.16f, 1f);
            Particles.Add(_card + Vector3.up * 0.4f, 5.5f, 0.26f * Bump(_t, 1.65f, 3.15f), ActParticles.Look.Glow, Rot);
            Vector3 _corner = _card + new Vector3(Target.Size.x * 0.36f, 0.4f, Target.Size.y * 0.37f);
            float _glint = Bump(_t, 3.30f, 4.35f);
            Particles.Add(_corner, 1.6f + _glint, 0.7f * _glint, ActParticles.Look.Glow, Gold);
        }

        // ---- missed (C2) -----------------------------------------------------------------------------------------

        private const float DiverFleesAt = 3.20f, WatcherFleesAt = 3.45f;

        // How far each one is on its way out of the screen.
        private static float DiverFlees(float _t) => Mathf.Pow(Share(_t, DiverFleesAt, 4.65f), 1.6f);
        private static float WatcherFlees(float _t) => Mathf.Pow(Share(_t, WatcherFleesAt, 4.80f), 1.6f);

        private void Bounce(int _i, float _t, float _seconds)
        {
            const float Hit = PowerActTimeline.CorruptorBump, Off = Hit + 0.06f;
            Vector3 _card = Target.Middle, _above = Over(_card, 2.7f, 0.33f), _high = Over(_card, 3.7f, 0.13f);
            Vector3 _onIt = _card + Vector3.up * 0.62f;
            // Down and to the left, but never among the power objects when the card is in the row next to them.
            Vector3 _landing = new Vector3(_card.x - 1.9f, Foot.y + 1.0f, Mathf.Max(_card.z - 1.9f, Foot.z + 3.1f));
            float _back = Share(_t, Off, 2.50f), _flees = DiverFlees(_t);
            Vector3 _place;
            if (_t < 1.10f)
            {
                _place = FlyOver(_t, _above);
            }
            else if (_t < Off)
            {
                _place = Vector3.Lerp(Vector3.Lerp(_above, _high, Smooth(_t, 1.05f, 1.55f)), _onIt, In(Share(_t, 1.55f, Hit)));
            }
            else
            {
                _place = Vector3.Lerp(_onIt, _landing, Out(_back));
                float _dizzy = Smooth(_t, 2.35f, 2.8f) * (1f - _flees);
                _place += new Vector3(0.10f * Mathf.Sin(_t * 5f) * _dizzy, 2.1f * Mathf.Sin(Mathf.PI * _back) + 0.15f * Mathf.Sin(_t * 7f) * _dizzy, 0f);
                _place = Vector3.Lerp(_place, OutOnTheLeft(0.42f, 1.6f), _flees);
                _place += new Vector3(0f, 1.4f * _flees, -0.7f * Mathf.Sin(_t * 6f) * _flees);
            }

            float _lean = _t < Off
                ? Mix(Mix(RestLean, 0.75f, Smooth(_t, 0f, 0.45f)), Mathf.PI * 0.97f, Smooth(_t, 1.0f, 1.55f))
                : Mix(Mathf.PI * 0.97f, RestLean, Out(_back)) + 0.3f * Smooth(_t, 3.05f, 3.35f);
            Vector3 _heading = Vector3.Lerp(_card - _diverFrom, Vector3.forward * 4f, Smooth(_t, 0.85f, 1.15f));
            _heading = Vector3.Lerp(_heading, new Vector3(-4f, 0f, -0.4f), Smooth(_t, 2.85f, 3.3f));
            float _spin = Mathf.PI * 2f * Ease(_back) + 0.28f * Mathf.Sin(_t * 9f) * Smooth(_t, 2.4f, 2.7f) * (1f - Smooth(_t, 2.95f, 3.25f));
            float _squash = Bump(_t, Hit - 0.02f, Hit + 0.22f);
            Put(_i, _place, Facing(_lean, _heading, _spin), new Vector3(1f + 0.30f * _squash, 1f + 0.30f * _squash, 1f - 0.45f * _squash),
                _t < Hit ? 0.35f + 0.75f * Smooth(_t, 1.05f, 1.50f) : 0.75f * Smooth(_t, 2.15f, 3.05f),
                _t < Hit ? 2.1f : Mix(1.2f, 2.8f, Smooth(_t, 2.6f, 3.4f)), _flees < 1f, _seconds, 1f - Smooth(_t, 0f, 0.12f));
        }

        private void CardHolds(float _t)
        {
            float _since = _t - PowerActTimeline.CorruptorBump;
            float _rings = _since > 0f ? Mathf.Exp(-_since * 5.5f) : 0f;
            Target.Pose(new CardRot.Look
            {
                Fade = 1f,
                Offset = new Vector3(0f, 0.12f, -0.05f) * _rings,
                TiltX = 0.10f * Mathf.Sin(_since * 34f) * _rings,
                TiltZ = 0.07f * Mathf.Sin(_since * 29f) * _rings,
            }, _t);
            Particles.Puff(40, _since, Target.Middle + Vector3.up * 0.3f, ActParticles.Look.Smoke, Dust, 2.4f, 1.6f, 0.8f, 0.38f, 0.16f);
        }

        // ---- one creature ----------------------------------------------------------------------------------------

        // _mouth: 0 shut, 1 wide open. _tempo: wing beats against those at rest. _settle: how much of its last pose it keeps.
        private void Put(int _i, Vector3 _place, Quaternion _pose, Vector3 _scale, float _mouth, float _tempo, bool _seen, float _seconds, float _settle = 0f)
        {
            Creature _creature = creatures[_i];
            if (_creature.body.gameObject.activeSelf != _seen)
            {
                _creature.body.gameObject.SetActive(_seen);
            }
            Beat(_i, restingBeat * _tempo, _seconds, _seen);
            if (!_seen)
            {
                return;
            }
            Shown++;
            _creature.body.SetPositionAndRotation(_place, _settle > 0f ? Quaternion.Slerp(_pose, _creature.body.rotation, _settle) : _pose);
            _creature.body.localScale = _scale;
            Flap(_creature.wings, _beat[_i] % 1f);
            foreach (SkinnedMeshRenderer _part in _creature.mouths) // after the wings: their clip also holds the mouth, wide open
            {
                _part.SetBlendShapeWeight(0, Mathf.Clamp01(1f - _mouth) * 100f); // the artist's key: 1 = shut
            }
            Shade(_i, _place.y);
        }

        // Moves the wings on, and starts a beat's sound just early enough for its clap to fall on the wings' own.
        private void Beat(int _i, float _perSecond, float _seconds, bool _seen)
        {
            _beat[_i] += _perSecond * _seconds;
            int _clapsNow = Mathf.FloorToInt(_beat[_i] + _perSecond * WingLead - PowerActTimeline.WingClap);
            if (_clapsNow > _claps[_i])
            {
                _claps[_i] = _clapsNow;
                if (_seen && (Acting || State.InUse))
                {
                    PlayShort(PowerActSound.Wing, Mathf.Pow(10f, WingVolume(_i) / 20f));
                }
            }
            if (_beat[_i] >= 1f)
            {
                _beat[_i] -= 1f;
                _claps[_i]--;
            }
        }

        // dB: the voted balance of the film. Nothing while nobody is using the power (Beat).
        private float WingVolume(int _i)
        {
            if (!Acting)
            {
                return WingAsideVolume;
            }
            if (_i == _diver)
            {
                return ActSuccess || ActTime < PowerActTimeline.CorruptorBump ? 0f
                    : ActTime < DiverFleesAt ? -2f : -14f * DiverFlees(ActTime);
            }
            return ActSuccess || ActTime < WatcherFleesAt - 0.1f ? WingAsideVolume : -4f - 18f * WatcherFlees(ActTime);
        }

        // The lamp hangs just over the camera: a creature that rises to it would burn to white. Its colour goes down as the
        // light on it goes up, so its skin still reads.
        private void Shade(int _i, float _height)
        {
            float _lampOver = Mathf.Max(1f, Eye.y - Foot.y), _left = Mathf.Clamp01((Eye.y - _height) / _lampOver);
            float _colour = Mathf.Pow(_left, 2.6f);
            foreach (SkinnedMeshRenderer _part in _skins[_i])
            {
                _part.GetPropertyBlock(_block, 0); // 0: the slime of a copied power is a second material
                _block.SetColor(BaseColourId, new Color(_colour, _colour, _colour, 1f));
                _part.SetPropertyBlock(_block, 0);
            }
        }

        private static void Flap(Animation _wings, float _share)
        {
            if (!_wings || !_wings.clip)
            {
                return;
            }
            AnimationState _state = _wings[_wings.clip.name];
            _state.enabled = true;
            _state.weight = 1f;
            _state.speed = 0f;
            _state.normalizedTime = _share;
            _wings.Sample();
        }
    }
}
