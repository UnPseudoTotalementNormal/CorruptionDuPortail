using GameLogic;
using Network;
using Network.Player;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using VoiceSystem;
using CorruptionDuPortail.Domain;

namespace Avatars
{
    /// <summary>
    /// Floats the owning player's pseudo above their 3D avatar's head. PURE presentation, client-local: it
    /// reads already-replicated values (<see cref="PlayerAvatar.ownerClientId"/> + the lobby name table) and
    /// adds NO RPC / NetworkVariable / server state (NFR3 — server authority untouched).
    ///
    /// Design rules (Poyo, 2026-07-13), encoded in <see cref="NameplatePolicy"/>:
    ///  • shown for OTHER players only — never the local player's OWN avatar (you don't see your own head in
    ///    first-person);
    ///  • shown ONLY while the local camera is first-person (FreeRoam walk-around OR the seated Embodied vote
    ///    with the first-person node live), gated on the shared <see cref="CameraModeChannel"/> — the same
    ///    predicate the <see cref="AvatarCameraArbiter"/> uses.
    ///
    /// The label is a REAL <see cref="TextMeshPro"/> child placed in the PlayerAvatar prefab (wired into
    /// <see cref="_label"/>) — you keep its TRANSFORM (position/scale) in the editor. Its FONT SIZE is driven by
    /// <see cref="_fontSize"/>: this component runs in edit mode too (<c>[ExecuteAlways]</c>) so tweaking that
    /// field updates the label's font size live, WYSIWYG. At runtime it also fills the text, gates visibility,
    /// and billboards the label toward the camera. Parent the label under the avatar ROOT (not a rig bone) so
    /// head yaw/pitch never drags it. In the seated view every name takes the same height on screen, near or far
    /// (mockups noms-chats v1: N1); walking around, the label keeps its transform.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(PlayerAvatar))]
    public class AvatarNameplate : MonoBehaviour
    {
        [Tooltip("Shared camera-mode channel (same asset AvatarCameraArbiter writes). Gates first-person visibility.")]
        [SerializeField] private CameraModeChannel _cameraModeChannel;

        [Tooltip("The world-space label child (a TextMeshPro placed in the prefab). Position it above the head " +
                 "here in the editor — this component fills its text, sizes it, shows/hides it, and faces it to " +
                 "the camera.")]
        [SerializeField] private TextMeshPro _label;

        [Tooltip("Font size applied to the label. Driven by the script (live in edit mode); you keep the child's transform.")]
        [SerializeField] private float _fontSize = 8f;

        [Tooltip("Seated view: share of the screen's height a name's font takes, near or far (mockups noms-chats v1: N1).")]
        [SerializeField] private float _seatedScreenShare = 0.038f;

        [Tooltip("Art of the microphone drawn after the name while this player speaks (mockups logo-micro v1: A1 + B3).")]
        [SerializeField] private VoiceActivityChannel _voiceActivity;

        [Tooltip("Height of that microphone, in ems of the name.")]
        [SerializeField] private float _micHeightEm = 0.8f;
        [Tooltip("Lit, so the microphone above the cat takes the room's light like the cat (Poyo, 2026-12-18).")]
        [SerializeField] private Material _micMaterial;

        private PlayerAvatar _avatar;
        private readonly MicCue _micCue = new();
        private Transform _micRoot;
        private SpriteRenderer _micIcon;
        private SpriteRenderer[] _micNear;
        private SpriteRenderer[] _micFar;
        private LobbyPlayerInfoHolder _holder;
        private Camera _cam;

        private bool _initialized;
        private bool _localSuppressed; // this is my OWN avatar → never show a plate
        private bool _hiddenForReveal;
        private Vector3 _labelScale = Vector3.one;

        /// <summary>The chained cat shows no name while it floats (its card says it): T19, mockups noms-chats v1.</summary>
        public void SetHiddenForReveal(bool _hidden)
        {
            if (_hiddenForReveal == _hidden)
            {
                return;
            }
            _hiddenForReveal = _hidden;
            Diagnostics.Logs.GameLog.Info("avatar", "avatar.nameplate.reveal", "seat", _avatar != null ? _avatar.ownerClientId.Value : 0UL, "hidden", _hidden);
        }

        private void Awake()
        {
            _avatar = GetComponent<PlayerAvatar>();
            if (_label != null)
            {
                _labelScale = _label.transform.localScale;
            }
            if (Application.isPlaying)
            {
                SetLabelActive(false); // hidden until the first-person gate says otherwise
            }
        }

        // Keep the label's font size in sync with _fontSize the moment it's edited in the Inspector (edit mode).
        private void OnValidate() => ApplyFontSize();

        // Font-size drive. Runs in edit mode too (ExecuteAlways) so the size is WYSIWYG; only writes on a real
        // change so it never spams the editor dirty flag.
        private void ApplyFontSize()
        {
            if (_label == null)
            {
                return;
            }
            if (!Mathf.Approximately(_label.fontSize, _fontSize))
            {
                _label.fontSize = _fontSize;
            }
        }

        // Lazy init: the avatar's NetworkObject must be spawned (so ownerClientId + IsOwner are meaningful) AND
        // the lobby holder must be resolvable (so the pseudo exists). Both hold shortly after the avatar spawns
        // in a live match; we simply retry until then.
        private void Update()
        {
            ApplyFontSize(); // edit mode + play: keep the label sized

            // Everything below is runtime-only — ExecuteAlways would otherwise run the network/gate logic in the
            // editor (NetworkManager is null there), and hide the label you are trying to tune.
            if (!Application.isPlaying)
            {
                return;
            }

            if (_initialized || _avatar == null || !_avatar.IsSpawned)
            {
                return;
            }

            if (_holder == null)
            {
                // Resolve via the composition root only (mirrors Character.cs:50 — the DI seam, NOT the static
                // `.instance` façade). Null-tolerant: if the lobby holder is not registered yet, retry next frame.
                NetworkManager _nm = _avatar.NetworkManager;
                _holder = _nm != null ? CompositionRoot.For(_nm).LobbyPlayerInfoHolder : null;
                if (_holder == null)
                {
                    return; // holder not up yet — try again next frame
                }
            }

            Initialize();
        }

        private void Initialize()
        {
            _initialized = true;

            // Never show the local player's own nameplate.
            if (_avatar.IsOwner)
            {
                _localSuppressed = true;
                SetLabelActive(false);
                return;
            }

            if (_holder != null)
            {
                _holder.onRosterChanged += RefreshText;
            }
            RefreshText();
        }

        private void RefreshText()
        {
            if (_label == null)
            {
                return;
            }
            _label.text = NameplatePolicy.ResolveLabel(ResolvePseudo());
        }

        private string ResolvePseudo()
        {
            if (_holder == null)
            {
                return string.Empty;
            }
            return _holder.GetPlayerInfo(_avatar.ownerClientId.Value).playerName.ToString();
        }

        private bool IsFirstPerson() =>
            _cameraModeChannel != null &&
            (_cameraModeChannel.Current == CameraMode.FreeRoam || _cameraModeChannel.SeatedFirstPersonLive);

        private Camera ResolveCamera()
        {
            if (_cam == null || !_cam.isActiveAndEnabled)
            {
                _cam = Camera.main;
            }
            return _cam;
        }

        private void SetLabelActive(bool _active)
        {
            if (_label != null && _label.gameObject.activeSelf != _active)
            {
                _label.gameObject.SetActive(_active);
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || !_initialized || _localSuppressed || _label == null)
            {
                return;
            }

            bool _show = NameplatePolicy.ShouldShow(false, IsFirstPerson()) && !_hiddenForReveal
                         && !UI.KeyHints.PauseMenuInput.FreeCameraOn; // filmed without the names
            SetLabelActive(_show);
            TickMic(_show);
            if (!_show)
            {
                return;
            }

            Camera _camera = ResolveCamera();
            if (_camera == null)
            {
                return;
            }

            // Billboard only — height/size come from the label child's transform in the prefab. Uses the
            // project's proven face-camera math (mirrors CharactersBarObject.GetFaceCameraRotation): the text
            // front is visible from the opposite side, so forward points AWAY from the camera; camera up keeps
            // the text upright.
            Transform _t = _label.transform;
            Vector3 _awayFromCamera = _t.position - _camera.transform.position;
            _t.rotation = Quaternion.LookRotation(_awayFromCamera, _camera.transform.up);
            ApplyScale(_t, _camera, _awayFromCamera);
        }

        private void ApplyScale(Transform _t, Camera _camera, Vector3 _awayFromCamera)
        {
            if (_cameraModeChannel == null || !_cameraModeChannel.SeatedFirstPersonLive || _t.parent == null)
            {
                _t.localScale = _labelScale;
                return;
            }
            float _world = NameplatePolicy.ScaleForScreenShare(_seatedScreenShare, _camera.fieldOfView,
                Vector3.Dot(_awayFromCamera, _camera.transform.forward), _fontSize);
            float _parent = Mathf.Max(0.001f, Mathf.Abs(_t.parent.lossyScale.y));
            _t.localScale = Vector3.one * (_world / _parent);
        }

        // ---- The microphone after the name (mockups logo-micro v1: A1 + B3) ----

        private void TickMic(bool _shown)
        {
            if (!_shown)
            {
                if (_micCue.Visible)
                {
                    _micCue.Reset();
                    ShowMic();
                }
                return;
            }
            if (_micCue.Update(_avatar.VoiceLevel, Time.unscaledDeltaTime))
            {
                Diagnostics.Logs.GameLog.Info("voice", "voice.mic", "seat", _avatar.ownerClientId.Value, "surface", "name",
                    "shown", _micCue.Visible);
            }
            ShowMic();
        }

        private void ShowMic()
        {
            if (!_micCue.Visible && _micRoot == null)
            {
                return;
            }
            if (_micRoot == null && !BuildMic())
            {
                return;
            }
            _micRoot.gameObject.SetActive(_micCue.Visible);
            if (!_micCue.Visible)
            {
                return;
            }

            // After the end of the name, at the height of its middle, in the label's own plane (it billboards).
            if (!Board.CardComponents.CardMicCue.TryTextBounds(_label, out Bounds _text))
            {
                _micRoot.gameObject.SetActive(false); // not laid out yet: next frame
                return;
            }
            float _height = _micHeightEm * _fontSize * 0.1f;
            float _scale = _height / Mathf.Max(0.0001f, _micIcon.sprite.bounds.size.y);
            _micRoot.localPosition = new Vector3(_text.max.x + VoiceActivityChannel.Lead * _height, _text.center.y, 0f);
            _micRoot.localRotation = Quaternion.identity;
            _micRoot.localScale = Vector3.one * _scale;

            Color _ink = _label.color;
            Paint(_micIcon, _ink, 1f);
            foreach (SpriteRenderer _r in _micNear) Paint(_r, _ink, (float)_micCue.Near);
            foreach (SpriteRenderer _r in _micFar) Paint(_r, _ink, (float)_micCue.Far);
        }

        private static void Paint(SpriteRenderer _r, Color _ink, float _alpha)
        {
            _ink.a *= _alpha;
            _r.color = _ink;
        }

        private bool BuildMic()
        {
            if (_voiceActivity == null || _voiceActivity.Mic == null || _label == null)
            {
                return false;
            }
            var _root = new GameObject("Mic");
            _root.layer = _label.gameObject.layer;
            _micRoot = _root.transform;
            _micRoot.SetParent(_label.transform, false);
            // Offsets in the microphone sprite's own units (the root's scale sizes it).
            float _unit = _voiceActivity.Mic.bounds.size.y;
            _micIcon = AddSprite(_voiceActivity.Mic, 0f, false);
            _micNear = new[]
            {
                AddSprite(_voiceActivity.ArcNear, -VoiceActivityChannel.NearOffset * _unit, true),
                AddSprite(_voiceActivity.ArcNear, VoiceActivityChannel.NearOffset * _unit, false),
            };
            _micFar = new[]
            {
                AddSprite(_voiceActivity.ArcFar, -VoiceActivityChannel.FarOffset * _unit, true),
                AddSprite(_voiceActivity.ArcFar, VoiceActivityChannel.FarOffset * _unit, false),
            };
            return true;
        }

        private SpriteRenderer AddSprite(Sprite _sprite, float _x, bool _mirrored)
        {
            var _go = new GameObject(_sprite != null ? _sprite.name : "Mic part");
            _go.layer = _micRoot.gameObject.layer;
            _go.transform.SetParent(_micRoot, false);
            _go.transform.localPosition = new Vector3(_x, 0f, 0f);
            var _r = _go.AddComponent<SpriteRenderer>();
            _r.sprite = _sprite;
            _r.flipX = _mirrored;
            if (_micMaterial != null) _r.sharedMaterial = _micMaterial;
            return _r;
        }

        private void OnDestroy()
        {
            if (_holder != null)
            {
                _holder.onRosterChanged -= RefreshText;
            }
        }
    }
}
