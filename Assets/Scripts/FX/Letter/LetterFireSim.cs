using System;
using UnityEngine;

namespace FX.Letter
{
    /// <summary>
    /// The burning letter's flames: runs the fluid of LetterFire.compute on a sheet facing the eye, around the letter. Fuel
    /// comes off the paper where the front passes, hot air carries it up, it burns out at a steady pace. The sheet follows the
    /// letter; what already burns stays behind in the air.
    /// </summary>
    public sealed class LetterFireSim : IDisposable
    {
        [Serializable]
        public sealed class Tuning
        {
            [Tooltip("How strongly the heat rises.")] public float lift = 12f;
            [Tooltip("Small swirls given back to the flow.")] public float swirl = 13f;
            [Tooltip("The air of the room, never still.")] public float stir = 0.55f;
            public float damping = 0.4f;
            [Tooltip("How fast the fuel burns: higher = shorter flames.")] public float burn = 3.3f;
            [Range(0f, 1f)] public float uneven = 0.9f;
            public float cooling = 2.6f;
            public float smoke = 0.8f;
            [Tooltip("How long the paper feeds the flame behind the front (0 to 1 of the burn).")] public float feed = 0.16f;
        }

        private const int PressureRounds = 28;
        private const int FireRounds = 3; // in one go, the fuel burns by visible steps

        private readonly ComputeShader _fluid;
        private readonly Texture _field;
        private readonly Tuning _tuning;
        private readonly Vector2 _domain; // letter widths
        private readonly Vector2 _anchor; // where the letter's middle is on the sheet
        private readonly int _flowWidth, _flowHeight, _fireWidth, _fireHeight;
        private RenderTexture _velocity, _velocityNext, _fire, _fireNext, _pressure, _pressureNext, _divergence;
        private Vector3 _origin, _right, _up;
        private Vector4 _shift = new Vector4(1, 1, 0, 0);
        private bool _placed;
        private float _clock;
        private float _nowBefore;

        public Texture Fire => _fire;
        /// <summary>The sheet in the world: its lower left corner and its two full sides.</summary>
        public Vector3 Origin => _origin;
        public Vector3 Right => _right;
        public Vector3 Up => _up;

        public static bool Supported => SystemInfo.supportsComputeShaders && SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf);

        public LetterFireSim(ComputeShader _fluid, Texture _field, Tuning _tuning, Vector2 _domain, Vector2 _anchor, int _flow, int _detail)
        {
            this._fluid = _fluid;
            this._field = _field;
            this._tuning = _tuning;
            this._domain = _domain;
            this._anchor = _anchor;
            _flowWidth = _flow;
            _flowHeight = Mathf.RoundToInt(_flow * _domain.y / _domain.x / 8f) * 8;
            _fireWidth = _detail;
            _fireHeight = Mathf.RoundToInt(_detail * _domain.y / _domain.x / 8f) * 8;
            _velocity = NewTexture(_flowWidth, _flowHeight, RenderTextureFormat.ARGBHalf);
            _velocityNext = NewTexture(_flowWidth, _flowHeight, RenderTextureFormat.ARGBHalf);
            _fire = NewTexture(_fireWidth, _fireHeight, RenderTextureFormat.ARGBHalf);
            _fireNext = NewTexture(_fireWidth, _fireHeight, RenderTextureFormat.ARGBHalf);
            _pressure = NewTexture(_flowWidth, _flowHeight, RenderTextureFormat.RFloat);
            _pressureNext = NewTexture(_flowWidth, _flowHeight, RenderTextureFormat.RFloat);
            _divergence = NewTexture(_flowWidth, _flowHeight, RenderTextureFormat.RFloat);
            RenderTexture _active = RenderTexture.active;
            foreach (RenderTexture _texture in All())
            {
                RenderTexture.active = _texture;
                GL.Clear(false, true, Color.clear);
            }
            RenderTexture.active = _active;
        }

        public void Dispose()
        {
            foreach (RenderTexture _texture in All())
            {
                _texture.Release();
                Discard(_texture);
            }
        }

        internal static void Discard(UnityEngine.Object _object)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(_object);
            else UnityEngine.Object.DestroyImmediate(_object);
        }

        private RenderTexture[] All() => new[] { _velocity, _velocityNext, _fire, _fireNext, _pressure, _pressureNext, _divergence };

        private static RenderTexture NewTexture(int _width, int _height, RenderTextureFormat _format)
        {
            var _texture = new RenderTexture(_width, _height, 0, _format, RenderTextureReadWrite.Linear)
            {
                enableRandomWrite = true, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _texture.Create();
            return _texture;
        }

        /// <summary>Puts the sheet around the letter, facing the eye, its up along the rise as the eye sees it.</summary>
        public void Place(Vector3 _middle, float _width, Vector3 _eye, Vector3 _rise, float _forward)
        {
            Vector3 _toEye = (_eye - _middle).normalized;
            Vector3 _upward = (_rise - Vector3.Dot(_rise, _toEye) * _toEye).normalized;
            Vector3 _side = Vector3.Cross(_upward, -_toEye).normalized;
            Vector3 _newRight = _side * (_domain.x * _width), _newUp = _upward * (_domain.y * _width);
            Vector3 _newOrigin = _middle + _toEye * _forward - _newRight * _anchor.x - _newUp * _anchor.y;
            // The air does not follow the letter: where the new sheet reads in the old one.
            _shift = new Vector4(1, 1, 0, 0);
            if (_placed)
            {
                float _overRight = 1f / _right.sqrMagnitude, _overUp = 1f / _up.sqrMagnitude;
                Vector3 _moved = _newOrigin - _origin;
                _shift = new Vector4(Vector3.Dot(_newRight, _right) * _overRight, Vector3.Dot(_newUp, _up) * _overUp,
                    Vector3.Dot(_moved, _right) * _overRight, Vector3.Dot(_moved, _up) * _overUp);
            }
            _origin = _newOrigin;
            _right = _newRight;
            _up = _newUp;
            _placed = true;
        }

        // The eye sees the envelope through the sheet: from a point of the sheet (0 to 1) to a point of the envelope (0 to 1).
        private Matrix4x4 SheetToLetter(Vector3 _eye, Vector3 _corner, Vector3 _side, Vector3 _top) =>
            Columns(_side, _top, _corner - _eye).inverse * Columns(_right, _up, _origin - _eye);

        private static Matrix4x4 Columns(Vector3 a, Vector3 b, Vector3 c)
        {
            Matrix4x4 m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(a.x, a.y, a.z, 0));
            m.SetColumn(1, new Vector4(b.x, b.y, b.z, 0));
            m.SetColumn(2, new Vector4(c.x, c.y, c.z, 0));
            return m;
        }

        /// <param name="_now">Where the front is (0 to 1).</param>
        public void Step(float _dt, float _now, Vector3 _eye, Vector3 _corner, Vector3 _side, Vector3 _top)
        {
            _clock += _dt;
            Matrix4x4 h = SheetToLetter(_eye, _corner, _side, _top);
            _fluid.SetVector("_FlowSize", new Vector4(_flowWidth, _flowHeight, 1f / _flowWidth, 1f / _flowHeight));
            _fluid.SetVector("_FireSize", new Vector4(_fireWidth, _fireHeight, 1f / _fireWidth, 1f / _fireHeight));
            _fluid.SetVector("_Domain", new Vector4(_domain.x, _domain.y, _domain.x / _flowWidth, _clock));
            _fluid.SetVector("_Shift", _shift);
            _fluid.SetVector("_ToLetterX", h.GetRow(0));
            _fluid.SetVector("_ToLetterY", h.GetRow(1));
            _fluid.SetVector("_ToLetterW", h.GetRow(2));
            _fluid.SetVector("_Front", new Vector4(_now, _tuning.feed, 0f, 1f));
            float _advance = Mathf.Clamp(_now - _nowBefore, 0f, 0.2f) / FireRounds;
            _nowBefore = _now;
            _fluid.SetVector("_Rise", new Vector4(_tuning.lift, _tuning.swirl, _tuning.stir, _tuning.damping));
            _fluid.SetVector("_Burnout", new Vector4(_tuning.burn, _tuning.uneven, _tuning.cooling, _tuning.smoke));
            _fluid.SetFloat("_Step", _dt);
            Run("AdvectVelocity", _flowWidth, _flowHeight, ("_VelocityIn", _velocity), ("_VelocityOut", _velocityNext));
            (_velocity, _velocityNext) = (_velocityNext, _velocity);
            Run("Forces", _flowWidth, _flowHeight, ("_VelocityIn", _velocity), ("_FireIn", _fire), ("_BurnField", _field), ("_VelocityOut", _velocityNext));
            (_velocity, _velocityNext) = (_velocityNext, _velocity);
            Run("Divergence", _flowWidth, _flowHeight, ("_VelocityIn", _velocity), ("_BurnField", _field), ("_DivergenceOut", _divergence));
            for (int i = 0; i < PressureRounds; i++)
            {
                Run("Pressure", _flowWidth, _flowHeight, ("_PressureIn", _pressure), ("_DivergenceIn", _divergence), ("_PressureOut", _pressureNext));
                (_pressure, _pressureNext) = (_pressureNext, _pressure);
            }
            Run("Project", _flowWidth, _flowHeight, ("_VelocityIn", _velocity), ("_PressureIn", _pressure), ("_VelocityOut", _velocityNext));
            (_velocity, _velocityNext) = (_velocityNext, _velocity);
            _fluid.SetFloat("_Step", _dt / FireRounds);
            for (int i = 0; i < FireRounds; i++)
            {
                // The front moves on within the step too, or the side of the flames is cut in notches.
                int _left = FireRounds - 1 - i;
                _fluid.SetVector("_Front", new Vector4(_now - _left * _advance, _tuning.feed, _advance, 1f));
                _fluid.SetVector("_Domain", new Vector4(_domain.x, _domain.y, _domain.x / _flowWidth, _clock - _left * _dt / FireRounds));
                Run("AdvectFire", _fireWidth, _fireHeight, ("_VelocityIn", _velocity), ("_FireIn", _fire), ("_BurnField", _field), ("_FireOut", _fireNext));
                (_fire, _fireNext) = (_fireNext, _fire);
                _shift = new Vector4(1, 1, 0, 0); // once per move
                _fluid.SetVector("_Shift", _shift);
            }
        }

        private void Run(string _kernel, int _width, int _height, params (string name, Texture texture)[] _textures)
        {
            int k = _fluid.FindKernel(_kernel);
            foreach ((string _name, Texture _texture) in _textures)
            {
                _fluid.SetTexture(k, _name, _texture);
            }
            _fluid.Dispatch(k, (_width + 7) / 8, (_height + 7) / 8, 1);
        }
    }
}
