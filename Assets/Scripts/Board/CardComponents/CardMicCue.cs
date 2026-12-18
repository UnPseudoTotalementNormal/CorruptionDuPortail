using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VoiceSystem;

namespace Board.CardComponents
{
    /// <summary>
    /// At night, the microphone after the pseudo of a card whose player you hear (mockups logo-micro v1: N1, with the
    /// waves of B3). By day it stays off: the microphone is above the cat then (A1). Reads the shared
    /// <see cref="VoiceActivityChannel"/>, which only holds the voices this client plays, so an Élu never sees an
    /// anomaly's microphone. Visual only, no network state.
    /// </summary>
    public class CardMicCue : MonoBehaviour
    {
        [SerializeField] private Card _card;
        [Tooltip("Who you hear now, and the microphone's art.")]
        [SerializeField] private VoiceActivityChannel _voiceActivity;
        [Tooltip("Height of the microphone, in ems of the pseudo.")]
        [SerializeField] private float _micHeightEm = 0.95f;
        [Tooltip("Lit like the rest of the card, without the alpha cut-off, so the waves keep fading (Poyo, 2026-12-18: every icon takes the room's light).")]
        [SerializeField] private Material _litMaterial;

        private readonly MicCue _cue = new();
        private Part[] _parts;

        /// <summary>Autoplay: the microphone is on this card now, and whose it is.</summary>
        internal bool MicShown => _cue.Visible;
        internal ulong Seat { get; private set; }

        /// <summary>Autoplay: which pseudo carries a visible microphone (front / back), with its place.</summary>
        internal string SidesShown
        {
            get
            {
                if (_parts == null) return "parts=none";
                var _text = new System.Text.StringBuilder();
                string[] _names = { "front", "back" };
                for (int _i = 0; _i < _parts.Length; _i++)
                {
                    Part _p = _parts[_i];
                    if (_p == null) { _text.Append(_names[_i]).Append("=missing "); continue; }
                    _text.Append(_names[_i]).Append('=').Append(_p.Root.gameObject.activeInHierarchy ? "on" : "off")
                        .Append("(text=").Append(_p.Text.gameObject.activeInHierarchy ? "on" : "off")
                        .Append(" x=").Append(_p.Root.localPosition.x.ToString("0.0"))
                        .Append(" h=").Append(_p.Mic.rectTransform.sizeDelta.y.ToString("0.0")).Append(") ");
                }
                return _text.ToString().TrimEnd();
            }
        }

        // One microphone per pseudo of the card (front and back side).
        private sealed class Part
        {
            public TMP_Text Text;
            public RectTransform Root;
            public Image Mic;
            public Image[] Near;
            public Image[] Far;
        }

        private void Awake()
        {
            if (_card == null)
            {
                _card = GetComponent<Card>();
            }
        }

        private void LateUpdate()
        {
            if (_card == null || _voiceActivity == null)
            {
                return;
            }
            Characters.Character _player = _card.characterInfo;
            bool _hasPlayer = _player != null && !_player.isFake;
            ulong _seat = _hasPlayer ? _player.ownerClientId.Value : 0UL;
            Seat = _seat;
            float _level = _hasPlayer && _voiceActivity.Night ? _voiceActivity.LevelOf(_seat) : 0f;
            if (_cue.Update(_level, Time.unscaledDeltaTime))
            {
                GameLog.Info("voice", "voice.mic", "seat", _seat, "surface", "card", "shown", _cue.Visible);
            }
            Show();
        }

        private void Show()
        {
            if (!_cue.Visible && _parts == null)
            {
                return;
            }
            if (_parts == null)
            {
                Build();
            }
            foreach (Part _part in _parts)
            {
                if (_part == null)
                {
                    continue;
                }
                bool _wasOn = _part.Root.gameObject.activeSelf;
                if (!_cue.Visible || !TryTextBounds(_part.Text, out Bounds _text))
                {
                    _part.Root.gameObject.SetActive(false);
                    continue;
                }
                _part.Root.gameObject.SetActive(true);
                float _height = _micHeightEm * _part.Text.fontSize;
                Place(_part, new Vector3(_text.max.x + VoiceActivityChannel.Lead * _height, _text.center.y, 0f), !_wasOn);
                Size(_part.Mic, VoiceActivityChannel.MicAspect * _height, _height, 0f);
                Size(_part.Near[0], VoiceActivityChannel.NearWidth * _height, VoiceActivityChannel.NearHeight * _height, -VoiceActivityChannel.NearOffset * _height);
                Size(_part.Near[1], VoiceActivityChannel.NearWidth * _height, VoiceActivityChannel.NearHeight * _height, VoiceActivityChannel.NearOffset * _height);
                Size(_part.Far[0], VoiceActivityChannel.FarWidth * _height, VoiceActivityChannel.FarHeight * _height, -VoiceActivityChannel.FarOffset * _height);
                Size(_part.Far[1], VoiceActivityChannel.FarWidth * _height, VoiceActivityChannel.FarHeight * _height, VoiceActivityChannel.FarOffset * _height);
                Color _ink = _part.Text.color;
                Paint(_part.Mic, _ink, 1f);
                foreach (Image _i in _part.Near) Paint(_i, _ink, (float)_cue.Near);
                foreach (Image _i in _part.Far) Paint(_i, _ink, (float)_cue.Far);
            }
        }

        /// <summary>The text's bounds once TextMeshPro has laid it out (before that they hold int.MinValue).</summary>
        internal static bool TryTextBounds(TMP_Text _text, out Bounds _bounds)
        {
            _bounds = _text.textBounds;
            if (Mathf.Abs(_bounds.max.x) < 1e5f && Mathf.Abs(_bounds.center.y) < 1e5f)
            {
                return true;
            }
            _text.ForceMeshUpdate();
            _bounds = _text.textBounds;
            return Mathf.Abs(_bounds.max.x) < 1e5f && Mathf.Abs(_bounds.center.y) < 1e5f;
        }

        // At the text's point, in the text's own units, wherever the microphone hangs in the hierarchy.
        private static void Place(Part _part, Vector3 _local, bool _raise)
        {
            RectTransform _text = _part.Text.rectTransform;
            if (_part.Root.parent == _text)
            {
                _part.Root.localPosition = _local;
                return;
            }
            if (_raise)
            {
                _part.Root.SetAsLastSibling(); // above what the canvas gained since
            }
            _part.Root.position = _text.TransformPoint(_local);
            _part.Root.rotation = _text.rotation;
            Vector3 _own = _text.lossyScale;
            Vector3 _parent = _part.Root.parent.lossyScale;
            _part.Root.localScale = new Vector3(Ratio(_own.x, _parent.x), Ratio(_own.y, _parent.y), Ratio(_own.z, _parent.z));
        }

        private static float Ratio(float _a, float _b) => Mathf.Abs(_b) > 1e-6f ? _a / _b : 1f;

        private static void Size(Image _image, float _width, float _height, float _x)
        {
            RectTransform _rt = _image.rectTransform;
            _rt.sizeDelta = new Vector2(_width, _height);
            _rt.localPosition = new Vector3(_x, 0f, 0f);
        }

        private static void Paint(Image _image, Color _ink, float _alpha)
        {
            _ink.a *= _alpha;
            _image.color = _ink;
        }

        private void Build()
        {
            CardVisualComponents _visuals = _card.visualComponents;
            _parts = new[]
            {
                BuildPart(_visuals != null ? _visuals.cardPlayerPseudo : null),
                BuildPart(_visuals != null ? _visuals.bsCardPlayerPseudo : null),
            };
        }

        private Part BuildPart(TMP_Text _text)
        {
            if (_text == null || _voiceActivity.Mic == null)
            {
                return null;
            }
            var _root = new GameObject("Mic", typeof(RectTransform));
            _root.layer = _text.gameObject.layer;
            var _rt = (RectTransform)_root.transform;
            // A pseudo shown on its own (the back side, inside its CanvasGroup) carries the microphone. On the front the
            // ribbon and the faction emblem are drawn after the pseudo and hid it: there it hangs last in the front's canvas,
            // following the pseudo (logo-micro N1, autoplay voice-mic-night 2026-12-04).
            bool _inGroup = _text.GetComponentInParent<CanvasGroup>(true) != null;
            Canvas _canvas = _text.canvas;
            _rt.SetParent(_inGroup || _canvas == null ? _text.rectTransform : _canvas.transform, false);
            _rt.SetAsLastSibling();
            _rt.sizeDelta = Vector2.zero;
            return new Part
            {
                Text = _text,
                Root = _rt,
                Mic = AddImage(_rt, _litMaterial, _voiceActivity.Mic, false),
                Near = new[] { AddImage(_rt, _litMaterial, _voiceActivity.ArcNear, true), AddImage(_rt, _litMaterial, _voiceActivity.ArcNear, false) },
                Far = new[] { AddImage(_rt, _litMaterial, _voiceActivity.ArcFar, true), AddImage(_rt, _litMaterial, _voiceActivity.ArcFar, false) },
            };
        }

        private static Image AddImage(RectTransform _parent, Material _material, Sprite _sprite, bool _mirrored)
        {
            var _go = new GameObject(_sprite != null ? _sprite.name : "Mic part", typeof(RectTransform), typeof(Image));
            _go.layer = _parent.gameObject.layer;
            var _rt = (RectTransform)_go.transform;
            _rt.SetParent(_parent, false);
            _rt.localScale = new Vector3(_mirrored ? -1f : 1f, 1f, 1f);
            var _image = _go.GetComponent<Image>();
            _image.sprite = _sprite;
            _image.material = _material;
            _image.raycastTarget = false; // never steals the card's hover or click
            return _image;
        }
    }
}
