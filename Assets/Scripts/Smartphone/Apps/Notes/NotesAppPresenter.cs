using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using GameLogic;
using Localization;
using TMPro;
using Unity.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore;
using UnityEngine.UI;

namespace Smartphone.Apps.Notes
{
    /// <summary>
    /// The tablet's notes (Wouh's list, point 9; maquettes bloc-notes v1): one more page of the tablet, left of the
    /// players' table (N1), a cream ruled sheet pinned like the role cards (L1), N opens it straight away
    /// (<see cref="Avatars.TabletToggleInput"/>, A2). Only the player sees it: nothing goes over the network. Kept on the
    /// player's PC under the game's id, so a reconnection finds them again; the next game wipes them
    /// (<see cref="PlayerNotes"/>). Reachable only during a game: in the lobby the carousel skips it.
    ///
    /// Built in code at startup (like the key hints and the night parchment), sizes from the mockup's 1106 x 689 screen
    /// scaled to the tablet's 1444 x 913 canvas. While the player types, the game's keys stay in the text: they all check
    /// <see cref="Presentation.DayScreenRows.IsTyping"/> (a focused TMP field).
    /// </summary>
    public class NotesAppPresenter : MonoBehaviour
    {
        // Mockup (bloc-notes v1, L1) on a 1106 x 689 tablet screen, scaled by 1444 / 1106.
        private const float Scale = 1444f / 1106f;
        private static readonly Color ScreenColor = new Color32(0x19, 0x18, 0x1a, 0xff);
        private static readonly Color PaperColor = new Color32(240, 229, 203, 255);
        private static readonly Color InkColor = new Color32(0x2e, 0x1d, 0x10, 0xff);
        private static readonly Color RuleColor = new Color32(120, 95, 60, 90); // rgba(120,95,60,.35)
        private static readonly Color PinLight = new Color32(0xd5, 0x50, 0x4a, 0xff);
        private static readonly Color PinDark = new Color32(0x7c, 0x12, 0x16, 0xff);
        private static readonly Color SelectionColor = new Color32(120, 95, 60, 90);
        // The sheet: left 150, top 40, 806 x 600 on the mockup's screen.
        private static readonly Vector2 SheetMin = new(150f / 1106f, 1f - 640f / 689f);
        private static readonly Vector2 SheetMax = new(956f / 1106f, 1f - 40f / 689f);
        private const float PadTop = 22f * Scale, PadRight = 34f * Scale, PadBottom = 20f * Scale, PadLeft = 46f * Scale;
        private const float TitleSize = 30f * Scale, TitleGap = 6f * Scale;
        private const float TextSize = 25f * Scale, LineHeight = 38f * Scale;
        private const float PinSize = 14f * Scale;
        private const string GameIdPref = "cdp.notes.game";
        private const string TextPref = "cdp.notes.text";

        [SerializeField] private SmartphoneApp _app;
        [SerializeField] private SmartphoneController _smartphone;
        [Tooltip("The title's font (IM Fell English, like the role cards).")]
        [SerializeField] private TMP_FontAsset _titleFont;
        [Tooltip("The notes' font (EB Garamond).")]
        [SerializeField] private TMP_FontAsset _textFont;

        private TMP_InputField _input;
        private RectTransform _textRect;
        private RectTransform _rules;
        private float _firstRuleFromTop;
        private string _gameId;
        private FixedString64Bytes _readGameId;
        private bool _gameRead;
        private bool _dirty;

        /// <summary>The notes' page, for the N key.</summary>
        public SmartphoneApp App => _app;

        private void Awake()
        {
            if (_app == null) _app = GetComponent<SmartphoneApp>();
            Build();
            _app.isActive = false; // until a game's id is read
            _app.onPanelOpened += OnOpened;
            _app.onPanelClosed += StopTyping;
            if (_smartphone != null) _smartphone.onPanelClosed += StopTyping;
        }

        private void OnDestroy()
        {
            if (_app != null)
            {
                _app.onPanelOpened -= OnOpened;
                _app.onPanelClosed -= StopTyping;
            }
            if (_smartphone != null) _smartphone.onPanelClosed -= StopTyping;
            Save();
        }

        private void Update()
        {
            GameManager _manager = GameManager.instance;
            FixedString64Bytes _current = _manager != null && _manager.IsSpawned ? _manager.logGameId.Value : default;
            if (!_gameRead || _current != _readGameId)
            {
                _gameRead = true;
                _readGameId = _current;
                OnGameChanged(_current.ToString());
            }
        }

        private void LateUpdate()
        {
            // The rules scroll with the text (the field moves its text up as the notes grow past the sheet).
            if (_rules != null && _textRect != null)
            {
                _rules.anchoredPosition = new Vector2(0f, _textRect.anchoredPosition.y - _firstRuleFromTop);
            }
        }

        private void OnGameChanged(string _current)
        {
            _gameId = _current;
            string _kept = PlayerPrefs.GetString(GameIdPref, string.Empty);
            PlayerNotes.Decision _decision = PlayerNotes.For(_kept, _current);
            switch (_decision)
            {
                case PlayerNotes.Decision.NoGame:
                    StopTyping();
                    _app.isActive = false;
                    break;
                case PlayerNotes.Decision.Keep:
                    _input.SetTextWithoutNotify(PlayerNotes.Clean(PlayerPrefs.GetString(TextPref, string.Empty)));
                    _app.isActive = true;
                    break;
                case PlayerNotes.Decision.Wipe:
                    _input.SetTextWithoutNotify(string.Empty);
                    PlayerPrefs.SetString(GameIdPref, _current);
                    PlayerPrefs.SetString(TextPref, string.Empty);
                    PlayerPrefs.Save();
                    _app.isActive = true;
                    break;
            }
            // The length only, never what the player wrote.
            GameLog.Info("ui", "notes.game", "decision", _decision, "game", _current, "length", _input.text.Length);
        }

        private void OnOpened()
        {
            GameLog.Info("ui", "notes.open", "length", _input.text.Length);
        }

        private void OnValueChanged(string _text)
        {
            if (string.IsNullOrEmpty(_gameId))
            {
                return;
            }
            PlayerPrefs.SetString(TextPref, PlayerNotes.Clean(_text));
            _dirty = true;
        }

        private void OnEndEdit(string _text)
        {
            GameLog.Info("ui", "notes.edit.end", "length", _text.Length);
            Save();
        }

        private void Save()
        {
            if (!_dirty)
            {
                return;
            }
            _dirty = false;
            PlayerPrefs.Save();
        }

        // The tablet put away or swiped to another page: the keyboard goes back to the game.
        private void StopTyping()
        {
            if (_input == null || !_input.isFocused)
            {
                return;
            }
            _input.DeactivateInputField();
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == _input.gameObject)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            GameLog.Info("ui", "notes.typing.stop", "reason", "page-left");
        }

        // A click on the sheet outside the text (the title, the margins) starts typing at the end.
        private void OnSheetClicked()
        {
            if (!_app.IsOpen || _input.isFocused)
            {
                return;
            }
            _input.ActivateInputField();
            _input.MoveTextEnd(false);
            GameLog.Info("ui", "notes.typing.start", "from", "sheet");
        }

        // Tab writes nothing (maquettes bloc-notes v1: Tab stays in the text, like the other keys).
        private static char ValidateChar(string _text, int _index, char _added) => _added == '\t' ? '\0' : _added;

        // ---- build ----

        private void Build()
        {
            var _root = (RectTransform)transform;

            Image _screen = NewImage("Screen", _root, ScreenColor);
            Stretch(_screen.rectTransform);
            _screen.raycastTarget = true;

            Image _sheet = NewImage("Sheet", _root, PaperColor);
            RectTransform _sheetRect = _sheet.rectTransform;
            _sheetRect.anchorMin = SheetMin;
            _sheetRect.anchorMax = SheetMax;
            _sheetRect.offsetMin = Vector2.zero;
            _sheetRect.offsetMax = Vector2.zero;
            var _shadow = _sheet.gameObject.AddComponent<Shadow>();
            _shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            _shadow.effectDistance = new Vector2(0f, -4f * Scale);
            var _button = _sheet.gameObject.AddComponent<Button>();
            _button.transition = Selectable.Transition.None;
            var _navigation = new Navigation { mode = Navigation.Mode.None };
            _button.navigation = _navigation;
            _button.onClick.AddListener(OnSheetClicked);

            // The pin, top middle, half over the sheet's edge.
            var _pin = NewRect("Pin", _sheetRect);
            _pin.anchorMin = _pin.anchorMax = new Vector2(0.5f, 1f);
            _pin.pivot = new Vector2(0.5f, 0.5f);
            _pin.sizeDelta = new Vector2(PinSize, PinSize);
            _pin.anchoredPosition = new Vector2(0f, 6f * Scale - PinSize * 0.5f);
            var _pinImage = _pin.gameObject.AddComponent<RawImage>();
            _pinImage.texture = PinTexture();
            _pinImage.raycastTarget = false;

            var _title = NewRect("Title", _sheetRect);
            _title.anchorMin = new Vector2(0f, 1f);
            _title.anchorMax = new Vector2(1f, 1f);
            _title.pivot = new Vector2(0.5f, 1f);
            _title.offsetMin = new Vector2(PadLeft, -PadTop - TitleSize * 1.3f);
            _title.offsetMax = new Vector2(-PadRight, -PadTop);
            var _titleText = _title.gameObject.AddComponent<TextMeshProUGUI>();
            _titleText.font = _titleFont;
            _titleText.fontSize = TitleSize;
            _titleText.fontStyle = FontStyles.SmallCaps; // the mockup's IM Fell English SC
            _titleText.color = InkColor;
            _titleText.alignment = TextAlignmentOptions.BottomLeft;
            _titleText.raycastTarget = false;
            _titleText.SetLoc("Mes notes");

            // The field: built inactive, so it starts with its text and viewport already wired.
            var _fieldObject = new GameObject("Field", typeof(RectTransform));
            _fieldObject.SetActive(false);
            var _field = (RectTransform)_fieldObject.transform;
            _field.SetParent(_sheetRect, false);
            _field.anchorMin = Vector2.zero;
            _field.anchorMax = Vector2.one;
            _field.offsetMin = new Vector2(PadLeft, PadBottom);
            _field.offsetMax = new Vector2(-PadRight, -PadTop - TitleSize * 1.3f - TitleGap);

            var _area = NewRect("Text Area", _field);
            Stretch(_area);
            _area.gameObject.AddComponent<RectMask2D>();

            _rules = NewRect("Rules", _area);
            _rules.anchorMin = new Vector2(0f, 1f);
            _rules.anchorMax = new Vector2(1f, 1f);
            _rules.pivot = new Vector2(0.5f, 1f);
            const int _ruleCount = 60;
            _rules.sizeDelta = new Vector2(0f, LineHeight * _ruleCount);
            var _rulesImage = _rules.gameObject.AddComponent<RawImage>();
            _rulesImage.texture = RuleTexture();
            _rulesImage.uvRect = new Rect(0f, 0f, 1f, _ruleCount);
            _rulesImage.raycastTarget = false;

            _textRect = NewRect("Text", _area);
            Stretch(_textRect);
            var _text = _textRect.gameObject.AddComponent<TextMeshProUGUI>();
            _text.font = _textFont;
            _text.fontSize = TextSize;
            _text.color = InkColor;
            _text.richText = false;
            _text.textWrappingMode = TextWrappingModes.Normal;
            _text.alignment = TextAlignmentOptions.TopLeft;
            _text.lineSpacing = LineSpacingFor(_text);
            _text.raycastTarget = false;

            _input = _fieldObject.AddComponent<TMP_InputField>();
            _input.textViewport = _area;
            _input.textComponent = _text;
            _input.lineType = TMP_InputField.LineType.MultiLineNewline;
            _input.characterLimit = PlayerNotes.MaxLength;
            _input.richText = false;
            _input.restoreOriginalTextOnEscape = false; // Échap stops typing, it never throws the notes away
            _input.caretColor = InkColor;
            _input.customCaretColor = true;
            _input.caretWidth = 2;
            _input.selectionColor = SelectionColor;
            _input.navigation = _navigation;
            _input.transition = Selectable.Transition.None;
            _input.onValidateInput = ValidateChar;
            _input.onValueChanged.AddListener(OnValueChanged);
            _input.onEndEdit.AddListener(OnEndEdit);
            // A transparent hit area over the whole field: a click anywhere in it places the caret.
            var _hit = _fieldObject.AddComponent<Image>();
            _hit.color = Color.clear;
            _input.targetGraphic = _hit;
            _fieldObject.SetActive(true);

            _firstRuleFromTop = FirstRuleFromTop(_text);
        }

        // The extra spacing that makes TMP's line step the mockup's 38 px (scaled), whatever the font's own metrics.
        private static float LineSpacingFor(TextMeshProUGUI _text)
        {
            FaceInfo _face = _text.font.faceInfo;
            float _natural = _face.lineHeight * (_text.fontSize / _face.pointSize);
            // TMP adds lineSpacing in hundredths of an em.
            return (LineHeight - _natural) / (_text.fontSize * 0.01f);
        }

        // A rule under each line, like the mockup's (the line box's bottom, just under the descenders).
        private static float FirstRuleFromTop(TextMeshProUGUI _text)
        {
            FaceInfo _face = _text.font.faceInfo;
            float _ascender = _face.ascentLine * (_text.fontSize / _face.pointSize);
            float _descender = -_face.descentLine * (_text.fontSize / _face.pointSize);
            return _ascender + _descender + (LineHeight - _ascender - _descender) * 0.5f;
        }

        // One rule per tile, on the tile's top row: the image's top sits on the first rule, the next ones every line.
        private static Texture2D RuleTexture()
        {
            int _height = Mathf.RoundToInt(LineHeight);
            var _texture = new Texture2D(2, _height, TextureFormat.RGBA32, false)
            {
                name = "NotesRules", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear,
            };
            var _pixels = new Color32[2 * _height];
            for (int _y = 0; _y < _height; _y++)
            {
                Color32 _c = _y >= _height - 2 ? (Color32)RuleColor : new Color32(0, 0, 0, 0);
                if (_y == _height - 2) _c.a = (byte)(_c.a / 3); // a soft second row: a 1.3 px rule, no hard step
                _pixels[_y * 2] = _c;
                _pixels[_y * 2 + 1] = _c;
            }
            _texture.SetPixels32(_pixels);
            _texture.Apply(false, true);
            return _texture;
        }

        // The red pin of the role cards: a ball lit from the top left.
        private static Texture2D PinTexture()
        {
            const int _size = 64;
            var _texture = new Texture2D(_size, _size, TextureFormat.RGBA32, false)
            {
                name = "NotesPin", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var _pixels = new Color32[_size * _size];
            var _light = new Vector2(0.35f * _size, (1f - 0.30f) * _size);
            float _radius = _size * 0.5f;
            var _centre = new Vector2(_radius, _radius);
            for (int _y = 0; _y < _size; _y++)
            {
                for (int _x = 0; _x < _size; _x++)
                {
                    var _p = new Vector2(_x + 0.5f, _y + 0.5f);
                    float _edge = Mathf.Clamp01(_radius - Vector2.Distance(_p, _centre));
                    float _t = Mathf.Clamp01(Vector2.Distance(_p, _light) / (_size * 0.85f));
                    Color _c = Color.Lerp(PinLight, PinDark, _t);
                    _c.a = _edge;
                    _pixels[_y * _size + _x] = _c;
                }
            }
            _texture.SetPixels32(_pixels);
            _texture.Apply(false, true);
            return _texture;
        }

        private static Image NewImage(string _name, Transform _parent, Color _color)
        {
            RectTransform _rect = NewRect(_name, _parent);
            var _image = _rect.gameObject.AddComponent<Image>();
            _image.color = _color;
            return _image;
        }

        private static RectTransform NewRect(string _name, Transform _parent)
        {
            var _rect = (RectTransform)new GameObject(_name, typeof(RectTransform)).transform;
            _rect.SetParent(_parent, false);
            _rect.gameObject.layer = _parent.gameObject.layer;
            return _rect;
        }

        private static void Stretch(RectTransform _rect)
        {
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = Vector2.one;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }
    }
}
