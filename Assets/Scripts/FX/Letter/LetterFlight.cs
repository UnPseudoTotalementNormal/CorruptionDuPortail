using UnityEngine;

namespace FX.Letter
{
    /// <summary>Where the sent letter burns (maquettes lettre-brule v1).</summary>
    public enum LetterStage
    {
        /// <summary>It takes fire at the candle, then comes up to the player.</summary>
        Candle,
        /// <summary>It comes up to the player and takes fire by itself.</summary>
        Front,
        /// <summary>It burns where it lies, on the small table.</summary>
        Table,
    }

    /// <summary>The way of the sent letter: its pose at each moment, when it takes fire, which way its flames go.</summary>
    public sealed class LetterFlight
    {
        public struct Pose
        {
            public Vector3 at;
            public Quaternion turn;
            public float scale;
            /// <summary>Share of the room's light it takes (close to the lamps it would burn out white).</summary>
            public float expose;
            /// <summary>Light it carries itself, so it never goes grey between two lamps.</summary>
            public float fill;
            /// <summary>How it bends in the air (LetterPaper's _Bend).</summary>
            public Vector3 bend;
        }

        /// <summary>The player's view: places are given in pixels of a 1600 x 900 screen.</summary>
        public readonly struct View
        {
            public readonly Vector3 Eye;
            public readonly Quaternion Turn;
            private readonly float _slope;

            public View(Vector3 _eye, Quaternion _turn, float _fieldOfView)
            {
                Eye = _eye;
                Turn = _turn;
                _slope = Mathf.Tan(_fieldOfView * 0.5f * Mathf.Deg2Rad) / 450f;
            }

            public Vector3 At(float _x, float _y, float _depth) =>
                Eye + Turn * new Vector3((_x - 800f) * _slope * _depth, (450f - _y) * _slope * _depth, _depth);
        }

        /// <summary>The envelope's size as it lies on the table (LetterBurn.asset).</summary>
        public static readonly Vector2 Size = new Vector2(1.545f, 0.867f);

        private const float ToCandle = 0.60f, LeavesCandle = 0.70f, BeforeEyes = 1.55f, ToEyes = 0.66f;
        private const float AtCandleScale = 1.75f, FromCandleScale = 2.6f, FrontScale = 2.75f;
        private const float OwnLight = 0.38f;

        private readonly LetterStage _stage;
        private readonly View _view;
        private readonly Vector3 _rest;
        private readonly Quaternion _lying;
        private readonly Quaternion _dip;
        private readonly Vector3 _atFlame;
        private readonly Vector3 _hold;

        /// <summary>Seconds after the start when its corner takes fire.</summary>
        public float LitAt { get; }
        /// <summary>Which way the flames go up, as the player sees them.</summary>
        public Vector3 Rise { get; }
        public bool OnTable => _stage == LetterStage.Table;

        public LetterFlight(LetterStage _stage, View _view, Vector3 _rest, Quaternion _lying, Vector3 _flame)
        {
            this._stage = _stage;
            this._view = _view;
            this._rest = _rest;
            this._lying = _lying;
            _dip = _view.Turn * Quaternion.Euler(4f, -6f, 16f);
            _atFlame = _flame - _dip * new Vector3(Size.x * 0.485f, -Size.y * 0.47f, 0f) * AtCandleScale;
            _hold = _stage == LetterStage.Candle ? _view.At(830, 470, 7.4f) : _view.At(600, 500, 7f);
            LitAt = _stage == LetterStage.Candle ? ToCandle : _stage == LetterStage.Front ? 0.62f : 0.15f;
            Rise = OnTable ? Vector3.up : _view.Turn * Vector3.up;
        }

        public Pose At(float t)
        {
            switch (_stage)
            {
                case LetterStage.Table:
                    return new Pose { at = _rest, turn = _lying, scale = 1f, expose = 1f };
                case LetterStage.Front:
                {
                    float k = Ease(0f, ToEyes, t), _over = Over(t, ToEyes);
                    Vector3 _at = Vector3.Lerp(_rest, _hold, k) + _view.Turn * new Vector3(0f, 0.5f, -0.9f) * _over;
                    return Held(_at, k, _over, Mathf.Lerp(1f, FrontScale, k), Mathf.Max(0f, t - 0.55f));
                }
                default:
                {
                    float _rising = Ease(LeavesCandle, BeforeEyes, t);
                    if (_rising <= 0f)
                    {
                        float k = Ease(0f, ToCandle, t), _over = Over(t, ToCandle);
                        return new Pose
                        {
                            at = Vector3.Lerp(_rest, _atFlame, k) + _view.Turn * new Vector3(0f, 0.8f, -1.2f) * _over,
                            turn = Quaternion.Slerp(_lying, _dip, k) * Quaternion.Euler(-18f * _over, 14f * _over, 0f),
                            scale = Mathf.Lerp(1f, AtCandleScale, k),
                            expose = Mathf.Lerp(1f, 0.5f, k),
                            fill = OwnLight * Mathf.Clamp01(t / 0.15f),
                            bend = new Vector3(0.16f * _over, 0.08f * _over, 0.04f * _over),
                        };
                    }
                    Pose _held = Held(_hold, 1f, 0f, FromCandleScale, Mathf.Max(0f, t - LeavesCandle));
                    _held.at = Vector3.Lerp(_atFlame, _held.at, _rising);
                    _held.turn = Quaternion.Slerp(_dip, _held.turn, _rising);
                    _held.scale = Mathf.Lerp(AtCandleScale, FromCandleScale, _rising);
                    _held.expose = Mathf.Lerp(0.5f, _held.expose, _rising);
                    _held.bend *= _rising;
                    return _held;
                }
            }
        }

        // Before the player's eyes: it leans, sways and floats up a little.
        private Pose Held(Vector3 _at, float k, float _over, float _scale, float _after) => new Pose
        {
            at = _at + _view.Turn * new Vector3(Mathf.Sin(_after * 1.7f) * 0.05f, _after * 0.10f, 0f),
            turn = _view.Turn * Quaternion.Euler(-22f * _over + (7f + Mathf.Sin(_after * 2.1f) * 2f) * k,
                16f * _over + (-9f + Mathf.Sin(_after * 1.6f + 1f) * 3f) * k, -10f * _over + (-5f + Mathf.Sin(_after * 1.3f) * 1.5f) * k),
            scale = _scale,
            expose = Mathf.Lerp(1f, 0.15f, k),
            fill = OwnLight * Mathf.Clamp01(k * 4f),
            bend = new Vector3(0.22f * _over + 0.06f * k, 0.10f * _over, 0.05f * k),
        };

        private static float Over(float t, float _until) => Mathf.Sin(Mathf.Clamp01(t / _until) * Mathf.PI);

        private static float Ease(float _from, float _to, float t)
        {
            t = Mathf.Clamp01((t - _from) / (_to - _from));
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }
    }
}
