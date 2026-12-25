#if UNITY_EDITOR || CDP_PLAYTEST_LOGS
using UnityEngine;

namespace Avatars
{
    /// <summary>What the player asks of the free camera during one frame.</summary>
    public struct FreeCameraControls
    {
        /// <summary>Right, up (the world's), forward, each from -1 to 1.</summary>
        public Vector3 Move;
        /// <summary>The mouse's motion.</summary>
        public Vector2 Look;
        /// <summary>Wheel notches: up flies faster.</summary>
        public float SpeedSteps;
        /// <summary>Wheel notches: up closes in.</summary>
        public float ZoomSteps;
        public bool Fast;
    }

    /// <summary>
    /// The free camera's flight, without a scene: every move eases in and out (a cinematic has no jerk), the same at any
    /// frame rate. The rooms and cats are big (a seated cat is about 15 m high): the speeds are in proportion.
    /// </summary>
    public sealed class FreeCameraFlight
    {
        public const float DefaultSpeed = 12f;
        public const float MinSpeed = 0.5f;
        public const float MaxSpeed = 150f;
        public const float MinFieldOfView = 5f;
        public const float MaxFieldOfView = 100f;
        private const float FastFactor = 3f;
        private const float SpeedStep = 1.25f;
        private const float ZoomStep = 0.9f;
        private const float DegreesPerPixel = 0.1f;
        private const float MaxPitch = 89f;
        private const float MaxStepSeconds = 0.1f; // a hitch never throws the camera across the room
        private const float MoveEaseSeconds = 0.25f;
        private const float LookEaseSeconds = 0.08f;
        private const float ZoomEaseSeconds = 0.2f;

        private Vector3 _velocity;
        private float _yaw;
        private float _pitch;
        private float _aimedYaw;
        private float _aimedPitch;
        private float _aimedFieldOfView;

        public Vector3 Position { get; private set; }
        public Quaternion Rotation => Quaternion.Euler(_pitch, _yaw, 0f);
        public float FieldOfView { get; private set; } = 60f;
        /// <summary>Metres per second, kept from one flight to the next.</summary>
        public float Speed { get; private set; } = DefaultSpeed;

        /// <summary>Starts from a view, at rest and level (a roll is dropped).</summary>
        public void Begin(Vector3 _position, Quaternion _rotation, float _fieldOfView)
        {
            Vector3 _angles = _rotation.eulerAngles;
            Position = _position;
            _velocity = Vector3.zero;
            _yaw = _aimedYaw = _angles.y;
            _pitch = _aimedPitch = Mathf.Clamp(Mathf.DeltaAngle(0f, _angles.x), -MaxPitch, MaxPitch);
            FieldOfView = _aimedFieldOfView = Mathf.Clamp(_fieldOfView, MinFieldOfView, MaxFieldOfView);
        }

        public void Step(FreeCameraControls _controls, float _seconds)
        {
            float _dt = Mathf.Clamp(_seconds, 0f, MaxStepSeconds);

            Speed = Mathf.Clamp(Speed * Mathf.Pow(SpeedStep, _controls.SpeedSteps), MinSpeed, MaxSpeed);
            _aimedFieldOfView = Mathf.Clamp(_aimedFieldOfView * Mathf.Pow(ZoomStep, _controls.ZoomSteps), MinFieldOfView, MaxFieldOfView);
            FieldOfView = Mathf.Lerp(FieldOfView, _aimedFieldOfView, Ease(_dt, ZoomEaseSeconds));

            // Zoomed in, the same hand motion turns less: the picture slides at the same pace on screen.
            float _degrees = DegreesPerPixel * FieldOfView / 60f;
            _aimedYaw += _controls.Look.x * _degrees;
            _aimedPitch = Mathf.Clamp(_aimedPitch - _controls.Look.y * _degrees, -MaxPitch, MaxPitch);
            float _turn = Ease(_dt, LookEaseSeconds);
            _yaw = Mathf.Lerp(_yaw, _aimedYaw, _turn);
            _pitch = Mathf.Lerp(_pitch, _aimedPitch, _turn);

            Vector3 _direction = Rotation * new Vector3(_controls.Move.x, 0f, _controls.Move.z) + Vector3.up * _controls.Move.y;
            Vector3 _wanted = Vector3.ClampMagnitude(_direction, 1f) * (Speed * (_controls.Fast ? FastFactor : 1f));
            _velocity = Vector3.Lerp(_velocity, _wanted, Ease(_dt, MoveEaseSeconds));
            Position += _velocity * _dt;
        }

        // The share of the way covered in _dt, whatever the frame rate.
        private static float Ease(float _dt, float _easeSeconds) => 1f - Mathf.Exp(-_dt / _easeSeconds);
    }
}
#endif
