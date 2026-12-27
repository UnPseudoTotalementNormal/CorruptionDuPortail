using System;
using Avatars;
using CorruptionDuPortail.Domain;
using DG.Tweening;
using Diagnostics.Logs;
using GameLogic;
using GameLogic.GameStates;
using TMPro;
using TooltipSystem;
using UI;
using UI.BoardUI;
using UI.KeyHints;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;

namespace FX.Letter
{
    /// <summary>
    /// Writing the anonymous letter (Poyo, 2026-12-26: « le papier qu'on va glisser dans la lettre avec une petite animation » ;
    /// maquettes message-anonyme v1: F1, E2, G1 and G2 together). A click on the envelope of the small table brings it before the
    /// player: it opens, the sheet comes out and unfolds, the rest of the game is blurred as for a choice. « Envoyer », or the
    /// sheet pulled down by hand, folds it back in, and the closed envelope leaves for the candle where <see cref="LetterSendOff"/>
    /// burns it. Right click, Escape or the key hint puts it away, the draft is kept. The timing is
    /// <see cref="LetterWritingTimeline"/>'s. Local only: nobody sees anybody write.
    /// </summary>
    [DefaultExecutionOrder(10001)] // after the camera has moved for this picture (MatchBaseCameraProjection: 10000)
    public sealed class LetterWriting : MonoBehaviour
    {
        public enum Step { Table, Opening, Writing, PuttingAway, Sending }

        [Header("The game (lane A, wired in GameScene)")]
        [SerializeField] private GameManager _gameManager;
        [SerializeField] private AvatarCameraArbiter _arbiter;
        [SerializeField] private LetterSendOff _sendOff;
        [Tooltip("The veil over the game, shared with the player and role choices.")]
        [SerializeField] private CanvasGroup _frost;
        [Tooltip("What that veil shows while the letter is up: the game blurred (maquettes message-anonyme v1, F1).")]
        [SerializeField] private GameObject _blurredVeil;
        [Tooltip("What it shows for a choice: the game darkened.")]
        [SerializeField] private GameObject _choiceVeil;

        [Header("On the screen's canvas")]
        [Tooltip("1600 x 900, in the middle of the screen: scaled to its height, like the letter behind it.")]
        [SerializeField] private RectTransform _stage;
        [Tooltip("Takes every click meant for the board while the letter is up.")]
        [SerializeField] private CanvasGroup _screen;
        [Tooltip("« Envoyer ».")]
        [SerializeField] private CanvasGroup _controls;
        [SerializeField] private CustomButton _sendButton;
        [SerializeField] private LetterField _field;
        [Tooltip("The sheet's place: the field's own rectangle.")]
        [SerializeField] private RectTransform _sheetArea;
        [Tooltip("Same font and width as the field: finds the biggest writing that fits.")]
        [SerializeField] private TMP_Text _measure;
        [Tooltip("The cursor: a thin stroke of pen. The field's own is at its thinnest six pixels wide on a line this tall.")]
        [SerializeField] private UnityEngine.UI.Image _cursor;

        [Header("Papers")]
        [SerializeField] private Material _envelopePaper;
        [SerializeField] private Material _wax;
        [SerializeField] private Material _sheetPaper;
        [Tooltip("The dark around the letter, over the blurred game.")]
        [SerializeField] private Material _dark;
        [Tooltip("The burning letter's mesh: the seal comes from it.")]
        [SerializeField] private Mesh _burningLetter;
        [SerializeField] private Color _envelopeBottom = new Color(0.741f, 0.702f, 0.612f, 1f);

        private const float BiggestWriting = 62f, SmallestWriting = 15f, LineSpacing = 1.24f, WritingRoom = 370f;
        private const float CursorWidth = 2.6f, CursorHeight = 0.92f, CursorRise = 0.26f, BlinkSeconds = 1f, BlinkOn = 0.55f; // height and rise: shares of the writing
        private const float SpringBack = 2.6f; // shares of the slide per second, once the sheet is let go
        private const float ShakeSeconds = 0.32f, ShakePixels = 9f;
        private const float SheetDepth = 2.5f; // between the back of the envelope and its pocket (pixels)
        private const string AboveBlurLayer = "AboveBlur";
        private static readonly int ToStageId = Shader.PropertyToID("_ToStage"), InkId = Shader.PropertyToID("_Ink"), InkStrengthId = Shader.PropertyToID("_InkStrength");
        private static readonly int SheetRectId = Shader.PropertyToID("_SheetRect"), FoldRectId = Shader.PropertyToID("_FoldRect"), LiftId = Shader.PropertyToID("_SheetLift");
        private static readonly int BackColorId = Shader.PropertyToID("_BackColor"), LevelId = Shader.PropertyToID("_Level"), RoomId = Shader.PropertyToID("_Room");
        // What the burning letter looks like as it takes over at the candle, against this one: a little
        // paler on the player's own turn, half as light while another plays (measured on the film of the game, 2026-12-26).
        private static readonly Vector4 LitRoom = new Vector4(1.09f, 1.26f, 1.48f, 1f), DarkRoom = new Vector4(0.52f, 0.56f, 0.82f, 1f);
        private static readonly Vector4 Nowhere = new Vector4(-9999f, -9999f, -9998f, -9998f);

        private IGameStateQuery Query => _gameManager;

        private Canvas _canvas;
        private Transform _root;
        private LetterEnvelope _envelope;
        private LetterSheet _sheet;
        private LetterInk _ink;
        private Material _outside, _bottom, _seal, _page, _around;
        private Mesh _aroundMesh;
        private LetterFlight _flight;
        private float _clock, _pull, _shake;
        private bool _held, _fullLogged;
        private int _inkToDraw, _inkScale, _cursorAt;
        private float _cursorMoved;

        /// <summary>Sends the text to the server; false when it was refused (set by the message panel, which logs why).</summary>
        public Func<string, bool> Send { get; set; }

        public Step Now { get; private set; }
        public bool IsOpen => Now != Step.Table;
        /// <summary>The letter can be put away: its key hint shows.</summary>
        public bool BackAvailable => Now == Step.Opening || Now == Step.Writing;
        public TMP_InputField Field => _field;
        /// <summary>How far the player's hand has pulled the sheet into the envelope (0 to 1).</summary>
        public float PullShare => _pull;
        /// <summary>The texture of what is written (autoplay, tests).</summary>
        public Texture Page => _ink?.Page;

        private void Awake()
        {
            Assert.IsNotNull(_gameManager, "LetterWriting._gameManager is not wired — wire it in GameScene (the composition root).");
            Assert.IsNotNull(_arbiter, "LetterWriting._arbiter is not wired — wire the AvatarCameraArbiter in GameScene.");
            Assert.IsNotNull(_sendOff, "LetterWriting._sendOff is not wired — wire the LetterSendOff in GameScene.");
            Assert.IsNotNull(_frost, "LetterWriting._frost is not wired — wire the FrostCanvas in GameScene.");
            Assert.IsNotNull(_blurredVeil, "LetterWriting._blurredVeil is not wired — wire the FrostCanvas's LetterBackground in GameScene.");
            Assert.IsNotNull(_choiceVeil, "LetterWriting._choiceVeil is not wired — wire the FrostCanvas's Background in GameScene.");
            Assert.IsNotNull(_field, "LetterWriting._field is not wired — wire the sheet's field in GameScene.");
            Assert.IsNotNull(_burningLetter, "LetterWriting._burningLetter is not wired — wire LetterBurn.asset.");
            _canvas = _stage.GetComponentInParent<Canvas>(true).rootCanvas;
            _field.CanPull = CanPull;
            _field.Pulled += OnPulled;
            _field.onValueChanged.AddListener(OnTyped);
            _sendButton.onButtonClicked += OnSendClicked;
            Leave();
        }

        private void OnDestroy()
        {
            if (_field != null)
            {
                _field.CanPull = null;
                _field.Pulled -= OnPulled;
                _field.onValueChanged.RemoveListener(OnTyped);
            }
            if (_sendButton != null) _sendButton.onButtonClicked -= OnSendClicked;
            _envelope?.Dispose();
            _sheet?.Dispose();
            _ink?.Dispose();
            foreach (UnityEngine.Object _made in new UnityEngine.Object[] { _outside, _bottom, _seal, _page, _around, _aroundMesh, _root != null ? _root.gameObject : null }) LetterFireSim.Discard(_made);
        }

        private void OnDisable()
        {
            if (IsOpen) Cut("disabled");
        }

        // ---- what the player does ----

        /// <summary>A click on the envelope: it comes, with the draft left in it.</summary>
        public void Open()
        {
            if (Now != Step.Table)
            {
                GameLog.Info("message", "letter.open.refused", "reason", Now);
                return;
            }
            if (Camera.main == null)
            {
                GameLog.Warn("message", "letter.open.refused", "reason", "no-camera");
                return;
            }
            Build();
            _sendOff.Take();
            Now = Step.Opening;
            _clock = _pull = _shake = 0f;
            _held = _fullLogged = false;
            _root.gameObject.SetActive(true);
            _stage.gameObject.SetActive(true);
            _screen.blocksRaycasts = true;
            _arbiter.SetOverlayOpen(this, true);
            _frost.DOKill();
            Blur(true);
            if (TooltipManager.instance) TooltipManager.instance.SetPickerVeil(true);
            // The keyboard is the letter's at once: what is typed while the sheet comes out is written on it, never a game key.
            _field.interactable = true;
            _field.ActivateInputField();
            _field.MoveTextEnd(false);
            OnTyped(_field.text);
            GameLog.Info("message", "letter.open", "draft", _field.text.Length);
        }

        /// <summary>The back: right click, Escape, or the key hint clicked.</summary>
        public void RequestBack(string _source)
        {
            if (!BackAvailable || PauseMenuInput.GamePaused)
            {
                GameLog.Info("message", "letter.back.refused", "source", _source, "reason", BackAvailable ? "paused" : Now.ToString());
                return;
            }
            PutAway(_source);
        }

        private void PutAway(string _reason)
        {
            GameLog.Info("message", "letter.putaway", "reason", _reason, "draft", _field.text.Length, "bytes", AnonymousLetter.BytesOf(_field.text));
            Now = Step.PuttingAway;
            _clock = Mathf.Min(_clock, (float)LetterWritingTimeline.OpenSeconds);
            _pull = 0f;
            _held = false;
            LeaveKeyboard();
        }

        private void OnSendClicked() => AskSend("button", 0f);

        /// <summary>Sends what is written, the sheet already <paramref name="_from"/> seconds on its way in.</summary>
        public bool AskSend(string _source, float _from)
        {
            if (Now != Step.Writing && Now != Step.Opening)
            {
                GameLog.Info("message", "letter.send.refused", "source", _source, "reason", Now);
                return false;
            }
            string _text = AnonymousLetter.ToSend(_field.text);
            if (AnonymousLetter.IsBlank(_text) || Send == null || !Send(_text))
            {
                GameLog.Info("message", "letter.send.refused", "source", _source, "reason", AnonymousLetter.IsBlank(_text) ? "blank" : "not-taken");
                _shake = ShakeSeconds;
                return false;
            }
            GameLog.Info("message", "letter.send", "source", _source, "from", _from, "size", _field.textComponent.fontSize);
            Now = Step.Sending;
            _clock = _from;
            _pull = 0f;
            _held = false;
            _flight = null;
            LeaveKeyboard();
            return true;
        }

        private bool CanPull()
        {
            string _refusal = Now != Step.Writing ? Now.ToString() : PauseMenuInput.GamePaused ? "paused" : AnonymousLetter.IsBlank(_field.text) ? "blank" : null;
            GameLog.Info("message", _refusal == null ? "letter.pull" : "letter.pull.refused", "reason", _refusal ?? "none");
            if (_refusal == "blank") _shake = ShakeSeconds;
            return _refusal == null;
        }

        private void OnPulled(float _share, bool _stillHeld)
        {
            if (Now != Step.Writing)
            {
                return;
            }
            _held = _stillHeld;
            _pull = _share;
            if (_stillHeld)
            {
                return;
            }
            bool _in = _share >= (float)LetterWritingTimeline.PullEnough;
            GameLog.Info("message", "letter.pull.end", "share", _share, "in", _in);
            if (_in) AskSend("pull", _share * (float)LetterWritingTimeline.SlideSeconds);
        }

        // ---- what is written ----

        private void OnTyped(string _text)
        {
            (string _kept, int _cursor) = AnonymousLetter.Cut(_text, _field.stringPosition, _candidate => LinesOf(_candidate, SmallestWriting) * SmallestWriting * LineSpacing <= WritingRoom);
            if (_kept != _text)
            {
                if (!_fullLogged) GameLog.Info("message", "letter.full", "typed", _text.Length, "kept", _kept.Length, "bytes", AnonymousLetter.BytesOf(_kept));
                _fullLogged = true; // once per opening
                _field.SetTextWithoutNotify(_kept);
                _field.stringPosition = _cursor;
            }
            _field.textComponent.fontSize = SizeFor(_kept);
            _sendButton.SetInteractable(!AnonymousLetter.IsBlank(_kept));
            _inkToDraw = 2; // twice: a letter new to the font reaches its atlas after this picture
        }

        // The biggest writing that holds on the sheet: a word is read from afar, five hundred letters still fit.
        private float SizeFor(string _text)
        {
            float _least = SmallestWriting, _most = BiggestWriting;
            if (Holds(_text, _most)) return _most;
            while (_most - _least > 1f)
            {
                float _middle = Mathf.Floor((_least + _most) * 0.5f);
                if (Holds(_text, _middle)) _least = _middle;
                else _most = _middle;
            }
            return _least;
        }

        private bool Holds(string _text, float _size) => LinesOf(_text, _size) * _size * LineSpacing <= WritingRoom;

        private int LinesOf(string _text, float _size)
        {
            _measure.fontSize = _size;
            _measure.text = _text + "\u200B"; // loc-ok: the player's own words, an empty last line counts
            _measure.ForceMeshUpdate(true);
            return _measure.textInfo.lineCount;
        }

        private void LeaveKeyboard()
        {
            if (_field.isFocused) _field.DeactivateInputField();
            _field.interactable = false;
            var _events = UnityEngine.EventSystems.EventSystem.current;
            if (_events != null && _events.currentSelectedGameObject == _field.gameObject) _events.SetSelectedGameObject(null);
        }

        // ---- every picture ----

        private void Update()
        {
            if (Now == Step.Table)
            {
                return;
            }
            if (_sendOff.TableHidden)
            {
                Cut("table-hidden");
                return;
            }
            if (!BackAvailable)
            {
                return;
            }
            if (CardPickerManager.instance != null && CardPickerManager.instance.IsPickerActive)
            {
                Cut("picker-open"); // a choice asked by the server: the veil is its own now
                return;
            }
            if (Query.GetGameState(Query.currentGameStateIndex.Value) is not AwakeningState)
            {
                PutAway("night-over");
                return;
            }
            if (PauseMenuInput.GamePaused)
            {
                return;
            }
            if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) RequestBack("right-click");
            else if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) RequestBack("escape");
            else if (Now == Step.Writing && !_held && !_field.isFocused) _field.ActivateInputField(); // a click beside the sheet: still writing
        }

        private void LateUpdate()
        {
            if (Now == Step.Table)
            {
                return;
            }
            Camera _camera = Camera.main;
            if (_camera == null)
            {
                Cut("no-camera");
                return;
            }
            Advance(Time.deltaTime);
            if (Now != Step.Table) Show(_camera);
        }

        private void Advance(float _seconds)
        {
            _shake = Mathf.Max(0f, _shake - _seconds);
            switch (Now)
            {
                case Step.Opening:
                    _clock += _seconds;
                    if (_clock >= (float)LetterWritingTimeline.OpenSeconds) Now = Step.Writing;
                    break;
                case Step.Writing:
                    if (!_held) _pull = Mathf.Max(0f, _pull - _seconds * SpringBack);
                    break;
                case Step.PuttingAway:
                    _clock -= _seconds;
                    if (_clock <= 0f)
                    {
                        _sendOff.PutBack();
                        Leave();
                    }
                    break;
                case Step.Sending:
                    _clock += _seconds;
                    if (_clock >= (float)LetterWritingTimeline.LeaveSeconds && _flight == null) _flight = _sendOff.Aim();
                    if (_clock >= (float)LetterWritingTimeline.CandleSeconds)
                    {
                        _field.SetTextWithoutNotify(string.Empty);
                        _sendOff.Burn(_flight);
                        Leave();
                    }
                    break;
            }
        }

        // Cut short: the day falls, a choice opens. Nothing is lost: a sent message is sent, a draft stays.
        private void Cut(string _reason)
        {
            GameLog.Info("message", "letter.cut", "step", Now, "reason", _reason, "clock", _clock);
            if (Now == Step.Sending) _field.SetTextWithoutNotify(string.Empty);
            LeaveKeyboard();
            _sendOff.PutBack();
            Leave();
            if (_reason == "picker-open") _frost.alpha = 1f;
        }

        private void Leave()
        {
            bool _was = Now != Step.Table;
            Now = Step.Table;
            _flight = null;
            if (_root != null) _root.gameObject.SetActive(false);
            _stage.gameObject.SetActive(false);
            _screen.blocksRaycasts = false;
            if (!_was)
            {
                return;
            }
            _frost.alpha = 0f;
            Blur(false);
            _arbiter.SetOverlayOpen(this, false);
            if (TooltipManager.instance) TooltipManager.instance.SetPickerVeil(false);
        }

        private void Blur(bool _on)
        {
            _blurredVeil.SetActive(_on);
            _choiceVeil.SetActive(!_on);
        }

        /// <summary>What this instant looks like.</summary>
        private LetterWritingFrame Frame()
        {
            if (Now == Step.Sending) return LetterWritingTimeline.Sending(_clock);
            if (Now == Step.Writing) return _pull > 0f ? LetterWritingTimeline.Pulled(_pull) : LetterWritingTimeline.Writing;
            return LetterWritingTimeline.Opening(_clock);
        }

        private void Show(Camera _camera)
        {
            LetterWritingFrame _frame = Frame();
            _frost.alpha = (float)_frame.Veil;
            _around.SetFloat(LevelId, (float)_frame.Veil);
            _controls.alpha = (float)_frame.Controls;
            _controls.interactable = _controls.blocksRaycasts = Now == Step.Writing && _pull <= 0f;
            _screen.blocksRaycasts = Now != Step.Sending || _frame.Veil > 0.5;
            float _fit = _canvas.pixelRect.height / (float)LetterWritingTimeline.ScreenHeight / Mathf.Max(0.0001f, _canvas.scaleFactor);
            _stage.localScale = new Vector3(_fit, _fit, 1f);
            DrawInk();
            PlaceCursor();

            var _view = new LetterStageView(_camera);
            _view.Hold(_root);
            LetterStagePose _pose = EnvelopePose(_view, _frame);
            Transform _paper = _envelope.Root;
            _paper.localPosition = _pose.at;
            _paper.localRotation = _pose.turn;
            _paper.localScale = Vector3.one * _pose.pixels;
            _envelope.SetFlap((float)_frame.Flap);

            float _aside = _shake > 0f ? Mathf.Sin((1f - _shake / ShakeSeconds) * Mathf.PI * 4f) * ShakePixels * (_shake / ShakeSeconds) : 0f;
            float _top = (float)(LetterWritingTimeline.ScreenHeight * 0.5 - _frame.SheetY);
            _sheet.Root.gameObject.SetActive(_frame.SheetSeen);
            _sheet.Root.localPosition = new Vector3(_aside, _top, SheetDepth);
            _sheet.SetFold((float)_frame.Fold);
            Light(_frame, _top, _aside);
        }

        // On the small table, before the player, then at the candle: a short arc and a tilt on the way.
        private LetterStagePose EnvelopePose(in LetterStageView _view, in LetterWritingFrame _frame)
        {
            var _front = new LetterStagePose
            {
                at = new Vector3(0f, (float)(LetterWritingTimeline.ScreenHeight * 0.5 - _frame.EnvelopeY), 0f),
                turn = Quaternion.identity,
                pixels = (float)LetterWritingTimeline.EnvelopeHeight / LetterFlight.Size.y,
            };
            LetterStagePose _pose = _front;
            float _way = 0f, _arc = 0f;
            if (_frame.Candle > 0 && _flight != null)
            {
                LetterFlight.Pose _meet = _flight.At(LetterSendOff.MeetsAt(_flight));
                _way = (float)_frame.Candle;
                _arc = 40f;
                _pose = LetterStagePose.Lerp(_front, _view.Seen(_meet.at, _meet.turn, _meet.scale), _way);
            }
            else if (_frame.Front < 1)
            {
                _way = (float)_frame.Front;
                _arc = 60f;
                _pose = LetterStagePose.Lerp(_view.Seen(_sendOff.TablePlace, _sendOff.Lying, 1f), _front, _way);
            }
            float _over = Mathf.Sin(Mathf.PI * _way);
            _pose.at.y += _arc * _over;
            if (_arc > 0f) _pose.turn *= Quaternion.Euler(25.8f * _over, -20f * _over, 0f);
            return _pose;
        }

        // Where the next letter goes: steady while the player types or moves, then it blinks.
        private void PlaceCursor()
        {
            int _at = _field.caretPosition;
            if (_at != _cursorAt)
            {
                _cursorAt = _at;
                _cursorMoved = Time.unscaledTime;
            }
            TMP_TextInfo _letters = _field.textComponent.textInfo;
            bool _seen = Now == Step.Writing && _pull <= 0f && _field.isFocused && _letters.characterCount > 0
                && _field.selectionStringAnchorPosition == _field.selectionStringFocusPosition // a selection shows itself
                && (Time.unscaledTime - _cursorMoved) % BlinkSeconds < BlinkOn;
            _cursor.enabled = _seen;
            if (!_seen)
            {
                return;
            }
            float _size = _field.textComponent.fontSize;
            TMP_CharacterInfo _next = _letters.characterInfo[Mathf.Clamp(_at, 0, _letters.characterCount - 1)];
            float x = _at < _letters.characterCount ? _next.origin : _next.xAdvance;
            _cursor.rectTransform.localPosition = _field.textComponent.rectTransform.localPosition + new Vector3(x, _next.baseLine + CursorRise * _size, 0f);
            _cursor.rectTransform.sizeDelta = new Vector2(CursorWidth, CursorHeight * _size);
        }

        private void DrawInk()
        {
            int _scale = LetterInk.PixelsPerUnit(Screen.height);
            if (_scale != _inkScale || _ink.IsLost)
            {
                _inkScale = _scale;
                _inkToDraw = 2;
            }
            if (_inkToDraw <= 0)
            {
                return;
            }
            _inkToDraw--;
            TMP_Text _shown = _field.text.Length == 0 ? (TMP_Text)_field.placeholder : _field.textComponent;
            _shown.ForceMeshUpdate(true);
            _ink.Draw(_sheetArea, _shown, _inkScale);
            _page.SetTexture(InkId, _ink.Page);
        }

        private void Light(in LetterWritingFrame _frame, float _top, float _aside)
        {
            Matrix4x4 _toStage = _root.worldToLocalMatrix;
            Matrix4x4 _paper = _toStage * _envelope.Root.localToWorldMatrix;
            _outside.SetMatrix(ToStageId, _paper);
            _bottom.SetMatrix(ToStageId, _paper);
            _seal.SetMatrix(ToStageId, _toStage * _envelope.Seal.localToWorldMatrix);
            _page.SetMatrix(ToStageId, _toStage * _sheet.Root.localToWorldMatrix);
            Vector4 _room = _frame.Candle > 0 ? Vector4.Lerp(Vector4.one, _sendOff.InTheDark ? DarkRoom : LitRoom, (float)_frame.Candle) : Vector4.one;
            _outside.SetVector(RoomId, _room);
            _bottom.SetVector(RoomId, _room);
            _seal.SetVector(RoomId, _room);
            Vector4 _still = Nowhere, _moving = Nowhere;
            float _folding = Mathf.SmoothStep(0f, 1f, (float)_frame.Fold * 5f);
            if (_frame.SheetSeen)
            {
                float _half = (float)LetterWritingTimeline.SheetWidth * 0.5f, _middle = (float)LetterWritingTimeline.SheetHeight * 0.5f;
                Vector4 _fold = _sheet.FoldArea;
                _still = new Vector4(_aside - _half, _top - _middle * (2f - _folding), _aside + _half, _top); // flat, the whole sheet
                _moving = new Vector4(_aside + _fold.x, _top + _fold.y, _aside + _fold.z, _top + _fold.w);
            }
            var _lift = new Vector4(-SheetDepth, _sheet.FoldLift - SheetDepth, _folding, 0f);
            Shade(_outside, _still, _moving, _lift);
            Shade(_bottom, _still, _moving, _lift);
            Shade(_seal, _still, _moving, _lift);
            Shade(_page, Nowhere, _moving, _lift); // it throws no shadow on itself, but its folding half does
        }

        private static void Shade(Material _on, Vector4 _still, Vector4 _moving, Vector4 _lift)
        {
            _on.SetVector(SheetRectId, _still);
            _on.SetVector(FoldRectId, _moving);
            _on.SetVector(LiftId, _lift);
        }

        private void Build()
        {
            if (_root != null)
            {
                return;
            }
            int _layer = LayerMask.NameToLayer(AboveBlurLayer);
            _root = new GameObject("WrittenLetter") { hideFlags = HideFlags.DontSave, layer = _layer }.transform;
            _outside = Copy(_envelopePaper);
            _bottom = Copy(_envelopePaper);
            _bottom.SetColor(BackColorId, _envelopeBottom);
            _seal = Copy(_wax);
            _page = Copy(_sheetPaper);
            _page.SetFloat(InkStrengthId, 1f);
            _envelope = new LetterEnvelope(_root, _outside, _bottom, _seal, _burningLetter, _layer);
            _sheet = new LetterSheet(_root, _page, _layer);
            _ink = new LetterInk();
            _around = Copy(_dark);
            _aroundMesh = Around();
            LetterParts.Draw("Dark", _root, _aroundMesh, _around, _layer);
        }

        // Behind the open flap, wider than any screen.
        private static Mesh Around()
        {
            const float _half = 3000f, _behind = 400f;
            Mesh _mesh = LetterParts.NewMesh("LetterDark");
            _mesh.vertices = new[] { new Vector3(-_half, _half, _behind), new Vector3(_half, _half, _behind), new Vector3(-_half, -_half, _behind), new Vector3(_half, -_half, _behind) };
            // Seen that far behind, a point of the quad shows nearer the middle: its place on the screen, not on the quad.
            const float _seen = _half * LetterStageView.Eye / (LetterStageView.Eye + _behind);
            _mesh.uv = new[] { new Vector2(-_seen, _seen), new Vector2(_seen, _seen), new Vector2(-_seen, -_seen), new Vector2(_seen, -_seen) };
            _mesh.triangles = new[] { 0, 1, 2, 1, 3, 2 };
            return _mesh;
        }

        private static Material Copy(Material _of) => new Material(_of) { hideFlags = HideFlags.DontSave };
    }
}
