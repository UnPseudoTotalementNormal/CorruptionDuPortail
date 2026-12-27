using System;
using System.Collections.Generic;
using AudioSystem;
using Characters.Powers;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using FMODUnity;
using UI.BoardUI;
using UnityEngine;

namespace Board.UI.PowerBar.Acts
{
    /// <summary>What an object of the power bar needs to know of its power to look right between two uses.</summary>
    public readonly struct PowerObjectState
    {
        public readonly int UsesLeft;
        public readonly bool Usable;
        /// <summary>Targeted Corruption will also tell the target's role (Embrace of Shadows not used this turn).</summary>
        public readonly bool TellsRole;
        /// <summary>The player took it and is picking his target.</summary>
        public readonly bool InUse;

        public PowerObjectState(int _usesLeft, bool _usable, bool _tellsRole, bool _inUse = false)
        {
            UsesLeft = _usesLeft;
            Usable = _usable;
            TellsRole = _tellsRole;
            InUse = _inUse;
        }
    }

    /// <summary>
    /// A power object that moves (asset tracker of the artist, maquettes objets-animes v1): what it does while it waits on
    /// the table, and what it does to the target's card when its power is used. On the root of the object's prefab
    /// (PropsAssetBuilder), brought to life by <see cref="PowerBarObject3D"/>. Local presentation only: each pose is a
    /// function of the time, nothing here decides anything.
    ///
    /// Heights are world units over the table, at the object's own foot. The night's camera looks almost straight down (78 degrees), so a thing
    /// that rises must follow the line of sight to stay over its card: <see cref="Over"/>.
    /// </summary>
    public abstract class PowerObjectActor : MonoBehaviour, IPowerActPlayer
    {
        /// <summary>The FMOD event of one of its sounds.</summary>
        [Serializable]
        public struct Voice
        {
            public PowerActSound sound;
            public EventReference reference;
        }

        [SerializeField] protected Material particleMaterial;
        [SerializeField] protected Material cardRotMaterial;
        [Tooltip("Its sounds (skill sound-maker, recipe power-acts), set by PropsAssetBuilder.")]
        [SerializeField] private Voice[] voices = Array.Empty<Voice>();

        private Func<PowerObjectState> _read;
        private Action _onFinished;
        private bool _pickerSeenClosed;
        private bool _destroyed;
        private int _cuesHeard;

        public abstract PowerActKind Kind { get; }

        /// <summary>The camera's place: the night's camera by default (still renders and tests give their own).</summary>
        public Vector3? EyeOverride { get; set; }

        /// <summary>Each sound it makes, with its volume from 0 to 1 (tests, autoplay).</summary>
        public event Action<PowerActSound, float> onSound;

        public bool Acting => ActTime >= 0f;
        /// <summary>Seconds since the target was picked, -1 between two uses (autoplay).</summary>
        public float ActSeconds => ActTime;
        public bool InUse => State.InUse;
        public float ActSecondsLeft => Acting ? Mathf.Max(0f, PowerActTimeline.Length(Kind, ActSuccess) - ActTime) : 0f;

        protected float Clock { get; private set; }
        /// <summary>Seconds since the target was picked, -1 between two uses.</summary>
        protected float ActTime { get; private set; } = -1f;
        protected bool ActSuccess { get; private set; }
        protected CardRot Target { get; private set; }
        protected ActParticles Particles { get; private set; }
        protected PowerObjectState State { get; private set; }

        protected Vector3 Foot => transform.position;
        protected Vector3 Eye => EyeOverride ?? (Camera.main ? Camera.main.transform.position : Foot + Vector3.up * 15f);

        public void Bind(Power _power) => Bind(() => _power
            ? new PowerObjectState(_power.powerUseLeft.Value, _power.CanUse(true), _power.TellsRoleNow, _power.isCurrentlyUsed)
            : new PowerObjectState(0, false, false));

        public void Bind(Func<PowerObjectState> _state)
        {
            _read = _state;
            State = _read();
            if (!Particles)
            {
                Particles = ActParticles.Create(name + "Particles", particleMaterial, gameObject.layer);
            }
            OnBound();
            Step(0f);
        }

        /// <summary>Plays the power's effect on this card. False when it cannot: what the player learnt then shows at once.</summary>
        public bool TryAct(Card _target, bool _success, Action _finished)
        {
            if (_read == null || !_target || !isActiveAndEnabled)
            {
                return false;
            }
            if (Acting)
            {
                Finish("used-again");
            }
            ActTime = 0f;
            ActSuccess = _success;
            _onFinished = _finished;
            _pickerSeenClosed = false;
            _cuesHeard = 0;
            Target = CardRot.On(_target, cardRotMaterial);
            OnActStarted();
            return true;
        }

        private void Update()
        {
            if (_read == null)
            {
                return;
            }
            if (Acting && AnotherPickOpened())
            {
                Finish("picker-open");
            }
            Step(Time.deltaTime);
        }

        // The pick that started this act may still be closing; the next one takes the cards: the act ends there.
        private bool AnotherPickOpened()
        {
            bool _open = CardPickerManager.instance != null && CardPickerManager.instance.IsPickerActive;
            _pickerSeenClosed |= !_open;
            return _open && _pickerSeenClosed;
        }

        /// <summary>Moves everything this many seconds on.</summary>
        public void Step(float _seconds)
        {
            State = _read();
            Clock += _seconds;
            Particles.Begin();
            if (Acting)
            {
                ActTime += _seconds;
                PlayCues();
                if (ActTime >= PowerActTimeline.Length(Kind, ActSuccess))
                {
                    Finish("played");
                }
            }
            Pose(_seconds);
            Particles.End();
        }

        /// <summary>Ends the act now: the card gets its plain look back and what was held shows.</summary>
        public void Finish(string _reason)
        {
            if (!Acting)
            {
                return;
            }
            GameLog.Info("power", "power.act.end", "object", name, "seconds", ActTime, "reason", _reason, "sounds", _cuesHeard);
            StopCues();
            ActTime = -1f;
            if (Target)
            {
                Target.Clear();
            }
            Target = null;
            if (!_destroyed)
            {
                OnActEnded();
            }
            Action _finished = _onFinished;
            _onFinished = null;
            _finished?.Invoke();
        }

        private void OnDestroy()
        {
            _destroyed = true;
            Finish("destroyed");
            if (Particles)
            {
                DestroySafely(Particles.gameObject);
            }
            OnUnbound();
        }

        protected static void DestroySafely(UnityEngine.Object _object)
        {
            if (Application.isPlaying)
            {
                Destroy(_object);
            }
            else
            {
                DestroyImmediate(_object);
            }
        }

        protected virtual void OnBound() { }
        protected virtual void OnUnbound() { }
        protected virtual void OnActStarted() { }
        protected virtual void OnActEnded() { }

        /// <summary>Puts every part where it is at this instant. <paramref name="_seconds"/>: since the last call.</summary>
        protected abstract void Pose(float _seconds);

        // ---- what is heard: only by the player who used the power, like all the rest -----------------------------------

        // The act's sounds, each at its moment. Kept by name so that an act cut short fades them out (StopCues).
        private void PlayCues()
        {
            IReadOnlyList<PowerActCue> _cues = PowerActTimeline.Cues(Kind, ActSuccess);
            for (; _cuesHeard < _cues.Count && ActTime >= _cues[_cuesHeard].At; _cuesHeard++)
            {
                PowerActSound _sound = _cues[_cuesHeard].Sound;
                onSound?.Invoke(_sound, 1f);
                bool _known = TryGetVoice(_sound, out EventReference _reference);
                if (_known && GameAudioManager.instance != null)
                {
                    GameAudioManager.instance.PlayEventInstance(_reference, KeyOf(_sound));
                }
                GameLog.Info("power", "power.act.sound", "sound", _sound, "seconds", ActTime, "planned", _cues[_cuesHeard].At, "known", _known);
            }
        }

        private void StopCues()
        {
            if (GameAudioManager.instance == null)
            {
                return;
            }
            IReadOnlyList<PowerActCue> _cues = PowerActTimeline.Cues(Kind, ActSuccess);
            for (int _i = 0; _i < _cuesHeard && _i < _cues.Count; _i++)
            {
                GameAudioManager.instance.StopEventInstance(KeyOf(_cues[_i].Sound));
            }
        }

        /// <summary>A short sound that is not at a moment of the act, at this volume (0 to 1).</summary>
        protected void PlayShort(PowerActSound _sound, float _volume)
        {
            onSound?.Invoke(_sound, _volume);
            if (TryGetVoice(_sound, out EventReference _reference) && GameAudioManager.instance != null)
            {
                GameAudioManager.instance.PlayOneShot(_reference, _volume);
            }
        }

        private static string KeyOf(PowerActSound _sound) => "PowerAct" + _sound;

        private bool TryGetVoice(PowerActSound _sound, out EventReference _reference)
        {
            foreach (Voice _voice in voices)
            {
                if (_voice.sound == _sound && !_voice.reference.IsNull)
                {
                    _reference = _voice.reference;
                    return true;
                }
            }
            _reference = default;
            return false;
        }

        // ---- where things are ------------------------------------------------------------------------------------

        protected Vector3 At(float _x, float _height, float _z) => Foot + new Vector3(_x, _height, _z);

        /// <summary>The point at this height that the camera sees exactly over <paramref name="_point"/> of the table.</summary>
        protected Vector3 Over(Vector3 _point, float _height, float _towardsPlayer = 0f)
        {
            Vector3 _eye = Eye, _line = _point - _eye;
            float _k = Mathf.Abs(_line.y) < 0.01f ? 1f : (Foot.y + _height - _eye.y) / _line.y;
            return _eye + _line * _k + Vector3.back * _towardsPlayer;
        }

        /// <summary>A place just out of the screen on the left, at this share of its height (0 = bottom).</summary>
        protected Vector3 OutOnTheLeft(float _screenHeight, float _height)
        {
            Camera _camera = Camera.main;
            if (EyeOverride == null && _camera && _camera.transform.forward.y < -0.5f)
            {
                Ray _ray = _camera.ViewportPointToRay(new Vector3(-0.10f, _screenHeight, 0f));
                float _reach = (Foot.y + _height - _ray.origin.y) / _ray.direction.y;
                return _ray.origin + _ray.direction * _reach;
            }
            return new Vector3(-21.5f, Foot.y + _height, Mathf.Lerp(-9.5f, 9.5f, _screenHeight));
        }

        // Lying on its back, its face to the camera and the top of its head up the screen: how a model that looks along -Z and
        // stands along +Y shows its face to a camera that looks (almost) straight down.
        private static readonly Quaternion FaceUp = Quaternion.LookRotation(Vector3.down, Vector3.forward);

        /// <summary>
        /// Face to the camera, then leaning by <paramref name="_lean"/> radians towards a direction of the table (a quarter
        /// turn: flies that way; half a turn: face down). <paramref name="_turn"/>: around the line of sight.
        /// </summary>
        protected static Quaternion Facing(float _lean, Vector3 _towards, float _turn = 0f, float _roll = 0f)
        {
            Vector3 _flat = new Vector3(_towards.x, 0f, _towards.z);
            _flat = _flat.sqrMagnitude < 1e-6f ? Vector3.forward : _flat.normalized;
            return Quaternion.AngleAxis(_lean * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, _flat))
                   * Quaternion.AngleAxis(-_turn * Mathf.Rad2Deg, Vector3.up) * FaceUp
                   * Quaternion.AngleAxis(_roll * Mathf.Rad2Deg, Vector3.forward);
        }

        /// <summary>From one point to another by way of a third, <paramref name="_k"/> from 0 to 1.</summary>
        protected static Vector3 Arc(Vector3 _from, Vector3 _by, Vector3 _to, float _k) =>
            (1f - _k) * (1f - _k) * _from + 2f * _k * (1f - _k) * _by + _k * _k * _to;
    }
}
