using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace FX.Letter
{
    /// <summary>What a burning letter is made of (wired on <see cref="LetterSendOff"/>).</summary>
    [Serializable]
    public sealed class LetterBurnKit
    {
        [Tooltip("The envelope, its seal and the sheet inside, cut fine enough to roll up (Tools > Letter > Rebuild burning letter).")]
        public Mesh mesh;
        public ComputeShader fluid;
        public Material paper;
        public Material seal;
        public Material fire;
        public Material ash;
        [Tooltip("Seconds from the first corner to the last one.")]
        public float seconds = 1.75f;
        [Tooltip("Light thrown on the room at its fullest, before the player's eyes / on the small table.")]
        public float roomLight = 105f;
        public float tableLight = 5f;
        public LetterFireSim.Tuning flames = new LetterFireSim.Tuning();
    }

    /// <summary>
    /// One letter burning, from its start to its last spark: the pose (<see cref="LetterFlight"/>), the paper, the flames
    /// (<see cref="LetterFireSim"/>), the scraps (<see cref="LetterAshes"/>) and the light it throws on the room.
    /// Stepped by its owner, so the studio of the maquettes films exactly what the game plays.
    /// </summary>
    public sealed class LetterBurn : IDisposable
    {
        private static readonly int NowId = Shader.PropertyToID("_Now"), SecondsId = Shader.PropertyToID("_Seconds"), ClockId = Shader.PropertyToID("_Clock");
        private static readonly int BendId = Shader.PropertyToID("_Bend"), ExposeId = Shader.PropertyToID("_Expose"), FillId = Shader.PropertyToID("_Fill");
        private static readonly int FieldId = Shader.PropertyToID("_BurnField"), FireId = Shader.PropertyToID("_Fire"), FireLightId = Shader.PropertyToID("_FireLight");
        private const float LongestStep = 1f / 40f;
        private const int MostSteps = 3;

        private readonly LetterBurnKit _kit;
        private readonly LetterFlight _flight;
        private readonly LetterBurnField _field;
        private readonly Texture2D _fieldTexture;
        private readonly LetterFireSim _flames; // null on a card without compute shaders: the paper and the sparks still burn
        private readonly LetterAshes _ashes;
        private readonly Material _paper, _seal, _fire, _ash;
        private readonly GameObject _root, _letter;
        private readonly Mesh _sheet;
        private readonly Light _light;
        private readonly Vector3[] _corners = new Vector3[4];
        private readonly Vector3 _eye;
        private float _level;
        private bool _lightPlaced;

        public float Clock { get; private set; }
        /// <summary>The front: 0 when the corner takes fire, 1 when the last corner does.</summary>
        public float Now => (Clock - _flight.LitAt) / _kit.seconds;
        public bool IsLit => Now >= 0f;
        /// <summary>Nothing left to see: no paper, no flame, no spark.</summary>
        public bool IsOver => Now > 1.35f && _ashes.Alive == 0 && _level < 0.01f;
        public Transform Letter => _letter.transform;

        public LetterBurn(LetterBurnKit _kit, LetterFlight _flight, LetterBurnField _field, Vector3 _eye, Transform _parent, bool _fine)
        {
            this._kit = _kit;
            this._flight = _flight;
            this._field = _field;
            this._eye = _eye;
            bool _onTable = _flight.OnTable;
            _root = new GameObject("BurningLetter") { hideFlags = HideFlags.DontSave };
            _root.transform.SetParent(_parent, false);
            _fieldTexture = _field.ToTexture();
            _paper = Copy(_kit.paper);
            _seal = Copy(_kit.seal);
            _fire = Copy(_kit.fire);
            _ash = Copy(_kit.ash);
            _letter = Part("Letter", _kit.mesh, true, _paper, _seal);
            _ashes = new LetterAshes(_field, _onTable ? 150 : 190, _onTable ? 70 : 90, 0.22f, 7);
            Part("Ashes", _ashes.Mesh, false, _ash);
            _sheet = new Mesh { name = "LetterFlames", hideFlags = HideFlags.DontSave };
            if (LetterFireSim.Supported && _kit.fluid != null)
            {
                _flames = new LetterFireSim(_kit.fluid, _fieldTexture, _kit.flames, _onTable ? new Vector2(2.6f, 2.6f) : new Vector2(2.1f, 2.5f),
                    new Vector2(0.5f, _onTable ? 0.34f : 0.30f), _fine ? 192 : 112, _fine ? 576 : 320);
                Part("Flames", _sheet, false, _fire);
            }
            _light = new GameObject("Light").AddComponent<Light>();
            _light.transform.SetParent(_root.transform, false);
            _light.color = new Color(1f, 0.56f, 0.22f);
            _light.range = 16f;
            _light.intensity = 0f;
            _light.shadows = LightShadows.None;
            // Behind the letter and turned to the room: from in front of it, it would burn the paper out white.
            _light.type = _onTable ? LightType.Point : LightType.Spot;
            _light.spotAngle = 165f;
            _light.innerSpotAngle = 90f;
            Advance(0f);
        }

        public void Dispose()
        {
            _flames?.Dispose();
            foreach (UnityEngine.Object _made in new UnityEngine.Object[] { _paper, _seal, _fire, _ash, _fieldTexture, _sheet, _ashes.Mesh, _root })
            {
                LetterFireSim.Discard(_made);
            }
        }

        private Material Copy(Material _of)
        {
            var _material = new Material(_of) { hideFlags = HideFlags.DontSave };
            if (_material.HasProperty(FieldId)) _material.SetTexture(FieldId, _fieldTexture);
            return _material;
        }

        private GameObject Part(string _name, Mesh _mesh, bool _solid, params Material[] _materials)
        {
            var _part = new GameObject(_name) { hideFlags = HideFlags.DontSave };
            _part.transform.SetParent(_root.transform, false);
            _part.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var _renderer = _part.AddComponent<MeshRenderer>();
            _renderer.sharedMaterials = _materials;
            _renderer.shadowCastingMode = _solid ? ShadowCastingMode.On : ShadowCastingMode.Off;
            _renderer.receiveShadows = _solid;
            return _part;
        }

        /// <summary>A slow picture is made of several short steps, so the fire flows the same.</summary>
        public void Step(float _dt)
        {
            int _steps = Mathf.Clamp(Mathf.CeilToInt(_dt / LongestStep), 1, MostSteps);
            for (int i = 0; i < _steps; i++)
            {
                Advance(_dt / _steps);
            }
        }

        private void Advance(float _dt)
        {
            Clock += _dt;
            float _now = Now;
            LetterFlight.Pose _pose = _flight.At(Clock);
            _letter.transform.SetPositionAndRotation(_pose.at, _pose.turn);
            _letter.transform.localScale = Vector3.one * _pose.scale;
            _letter.SetActive(_now < 1.5f);
            Show(_paper, _pose, _now);
            Show(_seal, _pose, _now);

            float _width = LetterFlight.Size.x * _pose.scale;
            Vector3 _side = _pose.turn * Vector3.right * _width, _top = _pose.turn * Vector3.up * (LetterFlight.Size.y * _pose.scale);
            Vector3 _corner = _pose.at - 0.5f * _side - 0.5f * _top, _toEye = (_eye - _pose.at).normalized;
            Vector3 _rise = (_flight.Rise - Vector3.Dot(_flight.Rise, _toEye) * _toEye).normalized;
            if (_flames != null)
            {
                _flames.Place(_pose.at, _width, _eye, _flight.Rise, 0.10f * _width);
                if (_now > -0.02f && _dt > 0f) _flames.Step(_dt, _now, _eye, _corner, _side, _top);
                _corners[0] = _flames.Origin;
                _corners[1] = _flames.Origin + _flames.Up;
                _corners[2] = _flames.Origin + _flames.Up + _flames.Right;
                _corners[3] = _flames.Origin + _flames.Right;
                _sheet.vertices = _corners;
                if (_sheet.triangles.Length == 0)
                {
                    _sheet.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                    _sheet.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                }
                _sheet.RecalculateBounds();
                _fire.SetTexture(FireId, _flames.Fire);
            }
            _ashes.Step(_dt, _now, _width, _corner, _side, _top, _rise, _eye, Clock);
            Shine(_dt, _now, _width, _corner, _side, _top, _rise, _toEye);
        }

        private void Show(Material _material, in LetterFlight.Pose _pose, float _now)
        {
            _material.SetFloat(NowId, _now);
            _material.SetFloat(SecondsId, _kit.seconds);
            _material.SetFloat(ClockId, Clock);
            _material.SetVector(BendId, _pose.bend);
            _material.SetFloat(ExposeId, _pose.expose);
            _material.SetFloat(FillId, _pose.fill);
        }

        // The light follows what burns, flickers with it and goes out with it.
        private void Shine(float _dt, float _now, float _width, Vector3 _corner, Vector3 _side, Vector3 _top, Vector3 _rise, Vector3 _toEye)
        {
            float _power = _flight.OnTable ? _kit.tableLight : _kit.roomLight;
            if (_now > 0f && _field.Middle(_now, out Vector2 _middle))
            {
                Vector3 _to = _corner + _side * _middle.x + _top * _middle.y + _rise * (0.22f * _width) + _toEye * ((_flight.OnTable ? 0.35f : -0.06f) * _width);
                _light.transform.position = _lightPlaced ? Vector3.Lerp(_light.transform.position, _to, 1f - Mathf.Exp(-_dt * 26f)) : _to;
                _light.transform.rotation = Quaternion.LookRotation(-_toEye, _side);
                _lightPlaced = true;
            }
            float _flicker = 0.75f + 0.36f * Mathf.PerlinNoise(Clock * 9f, 0.3f) + 0.14f * Mathf.PerlinNoise(Clock * 23f, 4f);
            float _want = _now < 0f ? 0f : Mathf.Min(1.4f, _field.Burning(_now)) * _flicker;
            _level = Mathf.Lerp(_level, _want, 1f - Mathf.Exp(-_dt * 14f));
            _light.intensity = _level * _power;
            _light.enabled = _level > 0.001f;
            _ash.SetColor(FireLightId, _light.color * (Mathf.Min(1f, _level) * 1.2f));
        }
    }
}
