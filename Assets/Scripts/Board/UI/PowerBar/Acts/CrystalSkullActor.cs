using CorruptionDuPortail.Domain;
using UnityEngine;
using UnityEngine.Rendering;
using static CorruptionDuPortail.Domain.ActCurves;

namespace Board.UI.PowerBar.Acts
{
    /// <summary>
    /// The Repentant's crystal skull (maquettes objets-animes v1). F1: while it can be used it begs for it, it shakes, hops on
    /// the spot, looks at the player and leaps towards him, its eyes red. G2: when it is used, the card opens and its ghost
    /// rises straight through it, laughs and fades; the skull then stays still, its eyes empty (asset tracker).
    /// It leans back so its eyes are seen from above: upright, it was a red egg.
    /// </summary>
    public class CrystalSkullActor : PowerObjectActor
    {
        [Tooltip("The skull's middle; its model is under it.")]
        [SerializeField] private Transform body;
        [SerializeField] private Material ghostMaterial;

        private const float RestHeight = 0.95f;
        private const float WakeSeconds = 0.6f;
        private const int GhostSortingOrder = 10;

        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int ClockId = Shader.PropertyToID("_Clock");
        private static readonly int CentreId = Shader.PropertyToID("_Centre");
        private static readonly int BaseColourId = Shader.PropertyToID("_BaseColor");
        private static readonly Color EyeRed = new Color(1f, 0.10f, 0.05f).linear;
        private static readonly Color EyeHeart = new Color(1f, 0.70f, 0.48f).linear;
        private static readonly Color GhostEye = new Color(1f, 0.23f, 0.09f).linear;
        private static readonly Color GhostEyeHeart = new Color(1f, 0.89f, 0.69f).linear;
        private static readonly Color Smoke = new Color(1f, 0.23f, 0.13f).linear;
        private static readonly Color Rot = new Color(1f, 0.10f, 0.03f).linear;
        private static readonly Color Ember = new Color(1f, 0.29f, 0.13f).linear;

        // Its hops in one loop: when, how long, how high.
        private static readonly Vector3[] Hops =
        {
            new Vector3(0.95f, 0.42f, 0.9f), new Vector3(1.50f, 0.40f, 1.1f), new Vector3(3.05f, 0.36f, 0.8f),
            new Vector3(3.50f, 0.36f, 0.8f), new Vector3(3.95f, 0.52f, 2.0f),
        };

        private MeshRenderer _skull;
        private Material _crystal;
        private Material _smoke;
        private Transform _ghost;
        private MeshRenderer _ghostRenderer;
        private float _begs; // 0 = still, eyes empty
        private float _loop;

        public override PowerActKind Kind => PowerActKind.Skull;
        /// <summary>How wide the ghost is, in world units (tests).</summary>
        public float GhostWidth => _ghostRenderer.bounds.size.x;
        /// <summary>How red its eyes are (tests).</summary>
        public float Eyes { get; private set; }

        protected override void OnBound()
        {
            _skull = System.Array.Find(body.GetComponentsInChildren<MeshRenderer>(true), _x => !_x.GetComponent<SeaweedStrands>());
            _crystal = new Material(_skull.sharedMaterial) { hideFlags = HideFlags.DontSave };
            _skull.sharedMaterial = _crystal;
            BuildGhost(_skull.GetComponent<MeshFilter>());
            _begs = State.Usable ? 1f : 0f;
        }

        // Out of the power object: neither outlined, nor coated, nor hovered.
        private void BuildGhost(MeshFilter _model)
        {
            if (_ghost)
            {
                return;
            }
            _smoke = new Material(ghostMaterial) { hideFlags = HideFlags.DontSave };
            _smoke.SetVector(CentreId, _model.transform.InverseTransformPoint(body.position));
            var _object = new GameObject("SkullGhost") { layer = gameObject.layer };
            _ghost = _object.transform;
            var _mesh = new GameObject("Mesh") { layer = gameObject.layer };
            _mesh.transform.SetParent(_ghost, false);
            _mesh.transform.localPosition = body.InverseTransformPoint(_model.transform.position);
            _mesh.transform.localRotation = Quaternion.Inverse(body.rotation) * _model.transform.rotation;
            // Against the body, not in world units: the power bar gives its objects their size after they are built.
            _mesh.transform.localScale = Vector3.one * (_model.transform.lossyScale.x / body.lossyScale.x);
            _mesh.AddComponent<MeshFilter>().sharedMesh = _model.sharedMesh;
            _ghostRenderer = _mesh.AddComponent<MeshRenderer>();
            _ghostRenderer.sharedMaterial = _smoke;
            _ghostRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _ghostRenderer.receiveShadows = false;
            _ghostRenderer.sortingOrder = GhostSortingOrder;
            _object.SetActive(false);
        }

        protected override void OnUnbound()
        {
            if (_ghost)
            {
                DestroySafely(_ghost.gameObject);
            }
            if (_crystal)
            {
                DestroySafely(_crystal);
                DestroySafely(_smoke);
            }
        }

        protected override void OnActEnded()
        {
            _begs = 0f;
            _ghost.gameObject.SetActive(false);
        }

        protected override void Pose(float _seconds)
        {
            if (!Acting)
            {
                _begs = Mathf.MoveTowards(_begs, State.Usable ? 1f : 0f, _seconds / WakeSeconds);
            }
            _loop = _begs > 0f ? (_loop + _seconds) % PowerActTimeline.BeggingLoop : 0f;

            float _on = Ease(_begs);
            Beg(_loop, _on, out Vector3 _place, out Quaternion _pose, out Vector3 _scale, out float _eyes);
            float _dull = 1f - _on;
            if (Acting && Target)
            {
                Cast(ActTime, out Vector3 _castPlace, out Quaternion _castPose, out float _castEyes, out _dull);
                float _k = Smooth(ActTime, 0f, 0.22f); // from wherever its last hop had taken it
                _place = Vector3.Lerp(_place, _castPlace, _k);
                _pose = Quaternion.Slerp(_pose, _castPose, _k);
                _scale = Vector3.Lerp(_scale, Vector3.one, _k);
                _eyes = Mix(_eyes, _castEyes, _k);
                Haunt(ActTime);
                CardOpens(ActTime);
            }

            body.SetPositionAndRotation(_place, _pose);
            body.localScale = _scale;
            _crystal.SetColor(BaseColourId, Color.white * (1f - _dull * 0.55f));
            Eyes = _eyes;
            LightEyes(body, 1f, _eyes, EyeRed, EyeHeart, 0.78f, 1f);
        }

        // ---- begging (F1) ----------------------------------------------------------------------------------------

        private void Beg(float _t, float _on, out Vector3 _place, out Quaternion _pose, out Vector3 _scale, out float _eyes)
        {
            const float Turn = Mathf.PI * 2f / PowerActTimeline.BeggingLoop;
            float _height = 0f, _squash = 0f;
            foreach (Vector3 _hop in Hops)
            {
                float _x = Share(_t, _hop.x, _hop.x + _hop.y);
                _height += _hop.z * 4f * _x * (1f - _x);
                float _landed = _t - _hop.x - _hop.y;
                _squash += _landed > 0f ? Mathf.Exp(-_landed * 14f) * 0.16f : _t < _hop.x ? 0.14f * Smooth(_t, _hop.x - 0.16f, _hop.x - 0.02f) : 0f;
            }
            _height *= _on;
            _squash *= _on;
            float _shake = (Bump(_t, 0.1f, 0.9f) + Bump(_t, 2.1f, 3.0f) + Bump(_t, 4.7f, 5.6f)) * 0.035f * _on;
            float _glance = -0.55f * Bump(_t, 1.9f, 3.0f) * _on;
            float _aside = (-0.45f * Smooth(_t, 0.95f, 1.37f) + 0.75f * Smooth(_t, 1.50f, 1.90f) - 0.30f * Smooth(_t, 3.05f, 3.40f)) * _on;
            float _nod = Mathf.Sin(_t * Turn * 2f) * _on;

            _place = Over(Foot, RestHeight + _height) + new Vector3(_aside + _shake * Mathf.Sin(_t * 88f), 0f, _shake * Mathf.Cos(_t * 71f));
            _pose = Facing(Mix(0.20f, 0.32f + 0.11f * _nod + 0.12f * _height, _on), new Vector3(-_glance * 1.2f, 0f, 1f),
                Mix(0.30f, 0.16f * _nod + _shake * 3f * Mathf.Sin(_t * 64f) + _glance * 0.6f, _on));
            _scale = new Vector3(1f + _squash * 0.7f, 1f + _squash * 0.7f, 1f - _squash);
            _eyes = (0.85f + 0.25f * Mathf.Sin(_t * Turn * 5f) + 0.7f * Bump(_t, 3.95f, 4.8f)) * _on;
        }

        // ---- used (G2) -------------------------------------------------------------------------------------------

        private void Cast(float _t, out Vector3 _place, out Quaternion _pose, out float _eyes, out float _dull)
        {
            float _called = Smooth(_t, 0f, 0.25f), _ends = Smooth(_t, 3.6f, 4.4f), _left = 1f - _ends;
            float _shake = 0.04f * _left * (0.4f + _called);
            Vector3 _to = (Target.Middle - Foot).normalized;
            _place = Over(Foot, RestHeight + 0.35f * _called * _left) + new Vector3(_shake * Mathf.Sin(_t * 88f), 0f, _shake * Mathf.Cos(_t * 71f));
            _pose = Facing(Mix(0.34f, 0.20f, _ends), Vector3.Lerp(Vector3.forward, _to, _called * _left * 0.8f),
                _shake * 3f * Mathf.Sin(_t * 64f) + 0.30f * _ends);
            _eyes = (0.9f + 0.3f * Mathf.Sin(_t * 5f) + _called) * _left;
            _dull = _ends;
        }

        private void Haunt(float _t)
        {
            float _there = Mathf.Min(Smooth(_t, 0.55f, 1.1f), 1f - Smooth(_t, 2.7f, 3.5f));
            bool _seen = _there > 0.005f;
            if (_ghost.gameObject.activeSelf != _seen)
            {
                _ghost.gameObject.SetActive(_seen);
            }
            Vector3 _card = Target.Middle;
            float _fades = Smooth(_t, 2.6f, 3.6f), _laughs = Bump(_t, 1.75f, 2.75f);
            if (_seen)
            {
                float _height = Mix(-1.5f, 2.4f, Smooth(_t, 0.6f, 1.9f)) + 3f * _fades;
                float _grown = 1.28f * (1f + 0.5f * _fades);
                Vector3 _place = Over(_card, _height);
                // Straight at the player, wherever its card is on the table.
                Quaternion _atHim = Quaternion.FromToRotation(Vector3.up, (Eye - _place).normalized);
                _ghost.SetPositionAndRotation(_place, _atHim * Facing(0.22f, Vector3.forward, 0.10f * Mathf.Sin(_t * 24f) * _laughs));
                _ghost.localScale = Vector3.one * _grown;
                _smoke.SetFloat(StrengthId, _there * 1.25f);
                _smoke.SetFloat(DissolveId, _fades * 0.95f);
                _smoke.SetFloat(ClockId, _t);
                LightEyes(_ghost, _grown, _there * (1f - _fades), GhostEye, GhostEyeHeart, 0.72f, 0.8f);
            }
            for (int _i = 0; _i < 110; _i++)
            {
                float _leaves = 0.6f + 2.2f * Hash(_i), _q = Share(_t, _leaves, _leaves + 0.9f + 0.5f * Hash(_i + 3));
                if (_q <= 0f || _q >= 1f)
                {
                    continue;
                }
                float _angle = Hash(_i + 1) * Mathf.PI * 2f, _reach = 0.7f + _q * 1.1f;
                Particles.Add(_card + new Vector3(Mathf.Cos(_angle) * _reach, 0.3f + _q * 1.6f, Mathf.Sin(_angle) * _reach), 0.9f + 1.3f * _q,
                    0.055f * Mathf.Sin(Mathf.PI * _q), ActParticles.Look.Smoke, Smoke);
            }
            Particles.Add(_card + Vector3.up * 0.1f, 6.5f, 0.22f * Bump(_t, 0.45f, 2.6f), ActParticles.Look.Glow, Rot);
        }

        private void CardOpens(float _t)
        {
            float _lifted = Bump(_t, 0.5f, 1.6f), _reveal = PowerActTimeline.Reveal(Kind, true);
            Target.Pose(new CardRot.Look
            {
                Veins = 0.98f * Smooth(_t, 0.7f, 1.9f),
                Fade = 1f - Smooth(_t, 2.9f, 4.1f),
                Hole = 0.36f * Smooth(_t, 0.55f, 0.85f) * (1f - Smooth(_t, 1.15f, 1.6f)),
                Heat = 0.10f * _lifted,
                Offset = Vector3.up * (0.10f * _lifted),
                TiltX = 0.03f * Mathf.Sin(_t * 40f) * _lifted,
                TiltZ = 0.02f * Mathf.Sin(_t * 44f) * _lifted,
            }, _t);
            // where the lotus of the vision appears
            Vector3 _mark = Target.Middle + new Vector3(-Target.Size.x * 0.32f, 0.3f, -Target.Size.y * 0.35f);
            Particles.Puff(40, _t - _reveal, _mark, ActParticles.Look.Spark, Ember, 0.9f, 1.6f, 0.7f, 0.10f, 1f);
        }

        // ---- eyes ------------------------------------------------------------------------------------------------

        // Two glows in the sockets, weaker when the face turns away from the camera.
        private void LightEyes(Transform _head, float _scale, float _strength, Color _colour, Color _heart, float _depth, float _wide)
        {
            Vector3 _face = _head.rotation * Vector3.back;
            float _seen = Mathf.Clamp01(Vector3.Dot(_face, (Eye - _head.position).normalized) * 1.6f - 0.15f);
            for (int _side = -1; _side <= 1; _side += 2)
            {
                Vector3 _socket = _head.position + _head.rotation * (new Vector3(0.37f * _side, 0.05f, -_depth) * _scale);
                Particles.Add(_socket, _wide * _scale * (0.7f + 0.45f * _strength), 0.85f * _strength * _seen, ActParticles.Look.Glow, _colour);
                Particles.Add(_socket, _scale * (0.34f + 0.16f * _strength), Mathf.Clamp(_strength * 1.4f, 0f, 1.6f) * _seen, ActParticles.Look.Glow, _heart);
            }
        }
    }
}
