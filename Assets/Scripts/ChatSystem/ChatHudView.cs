using System;
using System.Collections.Generic;
using Localization;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ChatSystem
{
    /// <summary>
    /// Draws the written chat in the bottom left corner (maquettes chat-ecrit v1 F1 + D1 + W1, v2 T1 + N1): bare text, no
    /// frame; a row of tabs, three lines, « Entrée pour écrire » under them. The only corner no cat crosses by day, free
    /// under the small table at night and under the players' board in the lobby. While the player writes it grows to ten
    /// lines over a soft shade. Left alone it goes pale, except the name of a channel where something new waits.
    ///
    /// On the ScreenUI layer like the night role sheet: drawn after the 3D world, under the selection blur, the tablet and
    /// the pause menu (Poyo, 2026-12-16). Built in code, sizes from the mockup drawn at 1600 x 900. Plain class (lane B),
    /// created and ticked by <see cref="ChatHud"/>, which owns what is shown and every key.
    /// </summary>
    public sealed class ChatHudView
    {
        /// <summary>Over the day's cards (-1, 0): while writing, the chat passes in front of the bottom of the first ones.</summary>
        public const int CanvasSortingOrder = 5;

        private static readonly Vector2 ReferenceResolution = new(1600f, 900f);
        private static readonly Vector2 Corner = new(16f, 8f);
        private const float Width = 340f;
        private const float TextSize = 20f, LineHeight = 23f;
        private const float RestLines = 3f * LineHeight + 2f;
        private const float WritingLinesMin = 2f * LineHeight, WritingLinesMax = 10f * LineHeight + 2f;
        private const float RestRow = 24f, RestGap = 2f, WritingRow = 32f, WritingGap = 6f;
        private const float TabSize = 18f, TabHeight = 23f, TabGap = 15f, TabsGap = 3f;
        private const float SmallSize = 17f, IconSize = 19f, IconSpace = 24f;
        private const float WriteSeconds = 0.28f, GlideSeconds = 0.3f, FadeInSeconds = 0.35f;
        private const float PaleSeconds = 1.2f, WakeSeconds = 0.25f, TabColorSeconds = 0.3f;
        private const float BounceSeconds = 1f, BounceHeight = 3f, BounceScale = 0.14f;
        private const int MaxLines = 100;

        private static Color Cream => ChatHud.Cream;
        private static Color Bright => ChatHud.Bright;
        private static Color Gold => ChatHud.ServerGold;
        private static readonly Color Shade = new Color32(8, 5, 4, 0xff);
        // The mockup's opacities, seen in a browser. The game blends in linear space (KeyHintsHud): light ink on a dark room
        // looks brighter, a dark shade looks thinner.
        private const float TabIdle = 0.58f, TabPale = 0.32f, TabOnPale = 0.5f, Pale = 0.5f, Quiet = 0.55f, RuleAlpha = 0.45f, ShadeAlpha = 0.84f;

        public readonly struct Line
        {
            public readonly string Text;
            public readonly Color Color;
            public readonly bool Italic;
            public readonly Sprite Icon;

            public Line(string text, Color color, bool italic, Sprite icon)
            {
                Text = text;
                Color = color;
                Italic = italic;
                Icon = icon;
            }
        }

        public readonly struct Tab
        {
            public readonly int Id;
            public readonly string Label;
            /// <summary>The channel's own colour, worn by its name while something new waits there.</summary>
            public readonly Color Lit;
            public readonly int Unread;
            public readonly bool On;

            public Tab(int id, string label, Color lit, int unread, bool on)
            {
                Id = id;
                Label = label;
                Lit = lit;
                Unread = unread;
                On = on;
            }
        }

        private sealed class LineView
        {
            public RectTransform Rect;
            public TextMeshProUGUI Text;
            public Image Icon;
            public float Height;
            public float Alpha = 1f;
        }

        private sealed class TabView
        {
            public RectTransform Rect;
            public TextMeshProUGUI Text;
            public Image Underline;
            public Tab State;
            public Color Color;
            public float X, TargetX, Rule;
            public float Bounce = -1f;
        }

        /// <summary>A tab was clicked (its id).</summary>
        public event Action<int> TabClicked;

        /// <summary>The block was clicked outside the tabs and the sentence being typed.</summary>
        public event Action AreaClicked;

        public Canvas Canvas { get; private set; }
        public TMP_InputField Input { get; private set; }
        public RectTransform Root { get; private set; }

        private readonly Camera _camera;
        private readonly TMP_FontAsset _font;
        private readonly Material _material;
        private readonly Dictionary<Color, Material> _litMaterials = new();
        private readonly List<LineView> _lines = new();
        private readonly List<TabView> _tabs = new();

        private GraphicRaycaster _raycaster;
        private RectTransform _window, _pile, _tabRow;
        private CanvasGroup _windowGroup, _rowGroup, _writeGroup, _shadeGroup, _restGroup;
        private TextMeshProUGUI _channel, _next, _readOnly;
        private Image _channelIcon, _ruleImage;
        private Sprite _shadeSprite;
        private bool _writing, _pale, _silent = true;
        private float _write, _paleness, _tabsWidth, _tabsScale = 1f, _rest, _windowHeight, _content, _glide, _scroll;

        public ChatHudView(Camera camera, TMP_FontAsset font, Material material)
        {
            _camera = camera;
            _font = font;
            _material = material;
        }

        // ---- what the chat shows ----

        /// <summary>The texts of the lines shown, oldest first (tests, autoplay).</summary>
        public IEnumerable<string> LineTexts
        {
            get
            {
                foreach (LineView _line in _lines) yield return _line.Text.GetParsedText();
            }
        }

        /// <summary>Where a tab is on screen, null when it is not there (autoplay clicks it for real).</summary>
        public GameObject TabObject(int _id) => _tabs.Find(_t => _t.State.Id == _id)?.Rect.gameObject;

        /// <summary>The block's top edge above the bottom of the screen, at 1600 x 900 (tests: the corner stays free).</summary>
        public float Height => RowTop + _windowHeight + TabsGap + TabHeight;

        /// <summary>Another tab, another language: every line again, at the latest one.</summary>
        public void SetLines(IReadOnlyList<Line> _all)
        {
            foreach (LineView _line in _lines) Dispose(_line.Rect.gameObject);
            _lines.Clear();
            for (int _i = Mathf.Max(0, _all.Count - MaxLines); _i < _all.Count; _i++) _lines.Add(NewLine(_all[_i]));
            _glide = 0f;
            _scroll = 0f;
            PlaceLines();
        }

        /// <summary>A new message: it fades in at the bottom while the older ones glide up. A player reading further up keeps
        /// his place.</summary>
        public void AddLine(Line _new)
        {
            LineView _line = NewLine(_new);
            _line.Alpha = 0f;
            _lines.Add(_line);
            if (_lines.Count > MaxLines)
            {
                Dispose(_lines[0].Rect.gameObject);
                _lines.RemoveAt(0);
            }
            if (_scroll > 0f) _scroll += _line.Height;
            else _glide += _line.Height;
            PlaceLines();
        }

        public void SetTabs(IReadOnlyList<Tab> _wanted)
        {
            for (int _i = _tabs.Count - 1; _i >= 0; _i--)
            {
                bool _kept = false;
                foreach (Tab _tab in _wanted) _kept |= _tab.Id == _tabs[_i].State.Id;
                if (_kept) continue;
                Dispose(_tabs[_i].Rect.gameObject);
                _tabs.RemoveAt(_i);
            }
            float _x = 0f;
            for (int _i = 0; _i < _wanted.Count; _i++)
            {
                Tab _tab = _wanted[_i];
                TabView _view = _tabs.Find(_t => _t.State.Id == _tab.Id);
                bool _new = _view == null;
                if (_new)
                {
                    _view = NewTab(_tab.Id);
                    _tabs.Add(_view);
                }
                if (_tab.Unread > _view.State.Unread) _view.Bounce = 0f;
                _view.State = _tab;
                _view.Text.fontSharedMaterial = _tab.Unread > 0 ? LitMaterial(_tab.Lit) : _material;
                _view.Text.text = _tab.Unread > 0 ? $"{_tab.Label} {_tab.Unread}" : _tab.Label; // loc-ok: the label went through Loc.Tr
                float _width = _view.Text.GetPreferredValues().x;
                _view.Rect.sizeDelta = new Vector2(_width, TabHeight);
                _view.TargetX = _x + _width * 0.5f;
                if (_new)
                {
                    _view.X = _view.TargetX;
                    _view.Color = TabColor(_view);
                }
                _x += _width + TabGap;
            }
            _tabsWidth = _x - TabGap;
        }

        /// <summary>Opens or closes the sentence being typed; the block grows and shrinks smoothly.</summary>
        public void SetWriting(bool _on)
        {
            _writing = _on;
            if (!_on) _scroll = 0f;
            Input.gameObject.SetActive(_on);
        }

        /// <summary>The name in front of the sentence, in its channel's colour, and the tab the Tab key goes to.</summary>
        public void SetChannel(string _name, Color _color, Sprite _icon, bool _canWrite, string _nextTab)
        {
            _channel.text = $"{_name} ›"; // loc-ok: the name went through Loc.Tr
            _channel.color = _color;
            _channelIcon.enabled = _icon != null;
            _channelIcon.sprite = _icon;
            _next.text = _nextTab; // loc-ok: already translated
            _ruleImage.color = Faded(_color, RuleAlpha);
            Input.textComponent.color = _color;
            Input.readOnly = !_canWrite;
            Input.textComponent.enabled = _canWrite;
            Input.customCaretColor = true;
            Input.caretColor = _canWrite ? Gold : Color.clear;
            _readOnly.enabled = !_canWrite;

            float _left = _icon != null ? IconSpace : 0f;
            float _nameWidth = _channel.GetPreferredValues().x, _nextWidth = _next.GetPreferredValues().x;
            Place(_channel.rectTransform, _left, _nameWidth);
            Place(_next.rectTransform, Width - _nextWidth, _nextWidth);
            float _start = _left + _nameWidth + 8f;
            Place((RectTransform)Input.transform, _start, Width - _nextWidth - 8f - _start);
            Place(_readOnly.rectTransform, _start, Width - _nextWidth - 8f - _start);
        }

        /// <summary>Nobody said anything yet (the lobby): no empty lines between the tabs and « Entrée pour écrire ». Every tab
        /// after that keeps its three lines, so that the row of tabs stays in place under the mouse.</summary>
        public void SetSilent(bool _on) => _silent = _on;

        /// <summary>Pale when nobody wrote for a while (D1): as quiet as the key hints, still readable.</summary>
        public void SetPale(bool _on) => _pale = _on;

        /// <summary>Under the selection blur, no click reaches the chat.</summary>
        public void SetClickable(bool _on) => _raycaster.enabled = _on;

        /// <summary>Further up (positive) or down in what was said, while writing.</summary>
        public void Scroll(float _lineCount)
            => _scroll = Mathf.Clamp(_scroll + _lineCount * LineHeight, 0f, Mathf.Max(0f, _content - _windowHeight));

        public bool Contains(Vector2 _screenPoint) => RectTransformUtility.RectangleContainsScreenPoint(Root, _screenPoint, _camera);

        // ---- movement ----

        public void Tick(float _dt)
        {
            _write = Mathf.MoveTowards(_write, _writing ? 1f : 0f, _dt / WriteSeconds);
            float _open = Mathf.SmoothStep(0f, 1f, _write);
            _paleness = Mathf.MoveTowards(_paleness, _pale ? 1f : 0f, _dt / (_pale ? PaleSeconds : WakeSeconds));

            _rest = Mathf.MoveTowards(_rest, _silent ? 0f : RestLines, RestLines * _dt / WriteSeconds);
            float _writingHeight = _silent ? 0f : Mathf.Clamp(_content + 2f, WritingLinesMin, WritingLinesMax);
            _windowHeight = Mathf.Lerp(_rest, _writingHeight, _open);
            _glide = Mathf.MoveTowards(_glide, 0f, Mathf.Max(_glide, LineHeight * 0.5f) * _dt / (GlideSeconds * 0.5f));
            _scroll = Mathf.Clamp(_scroll, 0f, Mathf.Max(0f, _content - _windowHeight));
            _pile.anchoredPosition = new Vector2(0f, -_glide - _scroll);
            foreach (LineView _line in _lines)
            {
                if (_line.Alpha >= 1f) continue;
                _line.Alpha = Mathf.MoveTowards(_line.Alpha, 1f, _dt / FadeInSeconds);
                ShowAlpha(_line);
            }

            float _quiet = Mathf.Lerp(1f, Light(Pale), _paleness);
            _windowGroup.alpha = _quiet;
            _rowGroup.alpha = _quiet;
            _shadeGroup.alpha = _open;
            // One after the other: they share the same line.
            _writeGroup.alpha = Mathf.Clamp01(_open * 2f - 1f);
            _restGroup.alpha = Mathf.Clamp01(1f - _open * 2f);
            TickTabs(_dt);
            Layout();
        }

        private void TickTabs(float _dt)
        {
            // An Anomaly tied by two inks has six tabs: the row shrinks rather than run over the day's cork board.
            _tabsScale = Mathf.Lerp(_tabsScale, Mathf.Min(1f, Width / Mathf.Max(1f, _tabsWidth)), 1f - Mathf.Exp(-_dt * 14f));
            _tabRow.localScale = Vector3.one * _tabsScale;
            foreach (TabView _tab in _tabs)
            {
                _tab.X = Mathf.Lerp(_tab.X, _tab.TargetX, 1f - Mathf.Exp(-_dt * 14f));
                // The fade to pale is already in the target: follow it closely, the other changes in a third of a second.
                Color _target = TabColor(_tab);
                _tab.Color = Vector4.MoveTowards(_tab.Color, _target, _dt * 2f / TabColorSeconds);
                _tab.Text.color = _tab.Color;
                _tab.Rule = Mathf.MoveTowards(_tab.Rule, _tab.State.On ? 1f : 0f, _dt / 0.2f);
                _tab.Underline.color = new Color(_tab.Color.r, _tab.Color.g, _tab.Color.b, _tab.Color.a * _tab.Rule);

                float _hop = 0f;
                if (_tab.Bounce >= 0f)
                {
                    _tab.Bounce += _dt / BounceSeconds;
                    if (_tab.Bounce >= 1f) _tab.Bounce = -1f;
                    else _hop = Mathf.Abs(Mathf.Sin(_tab.Bounce * 2f * Mathf.PI)); // twice
                }
                _tab.Rect.anchoredPosition = new Vector2(_tab.X, _hop * BounceHeight);
                _tab.Rect.localScale = Vector3.one * (1f + _hop * BounceScale);
            }
        }

        private Color TabColor(TabView _tab)
        {
            if (_tab.State.Unread > 0) return _tab.State.Lit; // lit until it is read, also when the rest went pale
            if (_tab.State.On) return Faded(Bright, Mathf.Lerp(1f, TabOnPale, _paleness));
            return Faded(Cream, Mathf.Lerp(TabIdle, TabPale, _paleness));
        }

        private float RowTop => Mathf.Lerp(RestRow + RestGap, WritingRow + WritingGap, Mathf.SmoothStep(0f, 1f, _write));

        private void Layout()
        {
            float _bottom = RowTop;
            _window.anchoredPosition = new Vector2(0f, _bottom);
            _window.sizeDelta = new Vector2(Width, _windowHeight);
            _tabRow.anchoredPosition = new Vector2(0f, _bottom + _windowHeight + TabsGap);
            Root.sizeDelta = new Vector2(Width, Height);
        }

        private void PlaceLines()
        {
            float _y = 0f;
            for (int _i = _lines.Count - 1; _i >= 0; _i--)
            {
                _lines[_i].Rect.anchoredPosition = new Vector2(0f, _y);
                _y += _lines[_i].Height;
                ShowAlpha(_lines[_i]);
            }
            _content = _y;
        }

        private static void ShowAlpha(LineView _line)
        {
            _line.Text.canvasRenderer.SetAlpha(_line.Alpha);
            if (_line.Icon != null) _line.Icon.canvasRenderer.SetAlpha(_line.Alpha);
        }

        // ---- build ----

        public void Build(Transform _parent)
        {
            var _canvasObject = new GameObject("ChatCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasObject.transform.SetParent(_parent, false);
            int _layer = Presentation.ScreenUiLayer.Index;
            if (_layer < 0) Diagnostics.Logs.GameLog.Warn("chat", "chat.hud.no-layer", "layer", Presentation.ScreenUiLayer.Name);
            _canvasObject.layer = _layer >= 0 ? _layer : _parent.gameObject.layer;
            Canvas = _canvasObject.GetComponent<Canvas>();
            _raycaster = _canvasObject.GetComponent<GraphicRaycaster>();
            Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            Canvas.worldCamera = _camera;
            // Right past the near plane, like the night role sheet: no table, cat or candle stands in front of it.
            Canvas.planeDistance = _camera.nearClipPlane + 0.02f;
            Canvas.sortingOrder = CanvasSortingOrder;
            Canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2
                | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            var _scaler = _canvasObject.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = ReferenceResolution;
            _scaler.matchWidthOrHeight = 0.5f;

            Root = NewRect("Chat", _canvasObject.transform);
            Root.anchoredPosition = Corner;

            RectTransform _shadeRect = NewRect("Shade", Root);
            _shadeRect.anchorMin = Vector2.zero;
            _shadeRect.anchorMax = Vector2.one;
            _shadeRect.offsetMin = new Vector2(-16f, -8f);
            _shadeRect.offsetMax = new Vector2(34f, 26f);
            _shadeSprite = ShadeSprite();
            var _shadeImage = _shadeRect.gameObject.AddComponent<Image>();
            _shadeImage.sprite = _shadeSprite;
            _shadeImage.type = Image.Type.Sliced;
            _shadeImage.color = Shade;
            _shadeImage.raycastTarget = false;
            _shadeGroup = NewGroup(_shadeRect, 0f);

            // The whole block takes the click: it opens the sentence, and nothing under it is clicked by mistake.
            RectTransform _hit = NewRect("Hit", Root);
            Stretch(_hit);
            var _hitImage = _hit.gameObject.AddComponent<Image>();
            _hitImage.color = Color.clear;
            _hit.gameObject.AddComponent<ChatClickArea>().Clicked = () => AreaClicked?.Invoke();

            _window = NewRect("Lines", Root);
            _windowGroup = NewGroup(_window, 1f);
            var _mask = _window.gameObject.AddComponent<RectMask2D>();
            // Wider for the slant and the shadow of the letters; a little lower at the top, or the feet of the line above show.
            _mask.padding = new Vector4(-14f, 0f, -14f, 4f);
            _pile = NewRect("Pile", _window);
            _pile.sizeDelta = new Vector2(Width, 0f);

            _tabRow = NewRect("Tabs", Root);
            _tabRow.sizeDelta = new Vector2(Width, TabHeight);

            BuildRow();
            Layout();
        }

        private void BuildRow()
        {
            RectTransform _row = NewRect("Row", Root);
            _row.sizeDelta = new Vector2(Width, RestRow);
            _rowGroup = NewGroup(_row, 1f);

            TextMeshProUGUI _rest = NewText("Rest", _row, SmallSize, Faded(Cream, Quiet));
            _rest.rectTransform.sizeDelta = new Vector2(Width, RestRow);
            _rest.alignment = TextAlignmentOptions.Left;
            _rest.SetLoc("Entrée pour écrire");
            _restGroup = NewGroup(_rest.rectTransform, 1f);

            RectTransform _sentence = NewRect("Writing", _row);
            _sentence.sizeDelta = new Vector2(Width, WritingRow);
            _writeGroup = NewGroup(_sentence, 0f);
            RectTransform _rule = NewRect("Rule", _sentence);
            _rule.anchoredPosition = new Vector2(0f, WritingRow - 1f);
            _rule.sizeDelta = new Vector2(Width, 1f);
            _ruleImage = _rule.gameObject.AddComponent<Image>();
            _ruleImage.raycastTarget = false;

            RectTransform _iconRect = NewRect("Icon", _sentence);
            _iconRect.anchoredPosition = new Vector2(0f, (WritingRow - 4f - IconSize) * 0.5f);
            _iconRect.sizeDelta = new Vector2(IconSize, IconSize);
            _channelIcon = _iconRect.gameObject.AddComponent<Image>();
            _channelIcon.preserveAspect = true;
            _channelIcon.raycastTarget = false;

            _channel = NewRowText("Channel", _sentence, TextSize, Bright);
            _next = NewRowText("Next", _sentence, SmallSize, Faded(Cream, 0.6f));
            _readOnly = NewRowText("ReadOnly", _sentence, TabSize, Faded(Cream, 0.6f));
            _readOnly.fontStyle = FontStyles.Italic;
            _readOnly.SetLoc("on ne lui répond pas");

            // Built inactive, so the field starts with its text and viewport already wired.
            RectTransform _field = NewRect("Field", _sentence);
            _field.gameObject.SetActive(false);
            _field.sizeDelta = new Vector2(100f, WritingRow - 4f);
            RectTransform _area = NewRect("Text Area", _field);
            Stretch(_area);
            _area.gameObject.AddComponent<RectMask2D>().padding = new Vector4(-4f, -4f, 0f, -4f);
            TextMeshProUGUI _text = NewText("Text", _area, TextSize, Bright);
            Stretch(_text.rectTransform);
            _text.alignment = TextAlignmentOptions.Left;
            _text.richText = false;
            Input = _field.gameObject.AddComponent<TMP_InputField>();
            Input.textViewport = _area;
            Input.textComponent = _text;
            Input.lineType = TMP_InputField.LineType.SingleLine;
            Input.characterLimit = ChatHud.MaxCharacters;
            Input.richText = false;
            Input.onFocusSelectAll = false; // a sentence kept from before goes on, it is not replaced
            Input.caretWidth = 2;
            Input.selectionColor = new Color(Gold.r, Gold.g, Gold.b, 0.3f);
            Input.navigation = new Navigation { mode = Navigation.Mode.None };
            Input.transition = Selectable.Transition.None;
            var _hit = _field.gameObject.AddComponent<Image>();
            _hit.color = Color.clear;
            Input.targetGraphic = _hit;
        }

        private LineView NewLine(Line _line)
        {
            var _view = new LineView { Rect = NewRect("Line", _pile) };
            TextMeshProUGUI _text = NewText("Text", _view.Rect, TextSize, _line.Color);
            _text.textWrappingMode = TextWrappingModes.Normal;
            _text.alignment = TextAlignmentOptions.TopLeft;
            _text.lineSpacing = (LineHeight - NaturalHeight(TextSize)) / (TextSize * 0.01f); // hundredths of an em
            if (_line.Italic) _text.fontStyle = FontStyles.Italic;
            _text.rectTransform.sizeDelta = new Vector2(Width, LineHeight);
            _text.text = _line.Icon != null ? $"<space={IconSpace}px>{_line.Text}" : _line.Text; // loc-ok: written by ChatHud, translated there
            _text.ForceMeshUpdate(true);
            int _count = Mathf.Max(1, _text.textInfo.lineCount);
            _view.Text = _text;
            _view.Height = _count * LineHeight;
            _view.Rect.sizeDelta = new Vector2(Width, _view.Height);
            // The line's box is tighter than the font's own: the extra is shared above and under, like the mockup.
            _text.rectTransform.sizeDelta = new Vector2(Width, _view.Height);
            _text.rectTransform.anchoredPosition = new Vector2(0f, (NaturalHeight(TextSize) - LineHeight) * 0.5f);
            if (_line.Icon != null)
            {
                RectTransform _iconRect = NewRect("Icon", _view.Rect);
                _iconRect.sizeDelta = new Vector2(IconSize, IconSize);
                _iconRect.anchoredPosition = new Vector2(0f, _view.Height - LineHeight + (LineHeight - IconSize) * 0.5f);
                _view.Icon = _iconRect.gameObject.AddComponent<Image>();
                _view.Icon.sprite = _line.Icon;
                _view.Icon.preserveAspect = true;
                _view.Icon.raycastTarget = false;
            }
            return _view;
        }

        private TabView NewTab(int _id)
        {
            var _view = new TabView { Rect = NewRect("Tab", _tabRow) };
            _view.Rect.pivot = new Vector2(0.5f, 0f);
            _view.Text = NewText("Label", _view.Rect, TabSize, Cream);
            Stretch(_view.Text.rectTransform);
            _view.Text.alignment = TextAlignmentOptions.Center;
            _view.Text.richText = false;
            RectTransform _underline = NewRect("Underline", _view.Rect);
            _underline.anchorMax = new Vector2(1f, 0f);
            _underline.sizeDelta = new Vector2(0f, 1f);
            _view.Underline = _underline.gameObject.AddComponent<Image>();
            _view.Underline.raycastTarget = false;
            RectTransform _hit = NewRect("Hit", _view.Rect);
            Stretch(_hit);
            _hit.offsetMin = new Vector2(-TabGap * 0.5f, -2f);
            _hit.offsetMax = new Vector2(TabGap * 0.5f, 4f);
            _hit.gameObject.AddComponent<Image>().color = Color.clear;
            _view.Rect.gameObject.AddComponent<ChatClickArea>().Clicked = () => TabClicked?.Invoke(_id);
            return _view;
        }

        private float NaturalHeight(float _size)
        {
            FaceInfo _face = _font.faceInfo;
            return _face.lineHeight * (_size / _face.pointSize);
        }

        // The name of a channel where something waits glows in its own colour.
        private Material LitMaterial(Color _color)
        {
            if (_litMaterials.TryGetValue(_color, out Material _lit)) return _lit;
            _lit = new Material(_material) { name = "Chat (lit)" };
            _lit.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(_color.r, _color.g, _color.b, 0.28f));
            _litMaterials[_color] = _lit;
            return _lit;
        }

        // Dark on the left, gone on the right and at the top; one texel is one unit, so the soft edges keep their width.
        private static Sprite ShadeSprite()
        {
            const int _size = 72, _right = 62, _top = 44;
            var _texture = new Texture2D(_size, _size, TextureFormat.RGBA32, false)
            {
                name = "ChatShade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var _pixels = new Color32[_size * _size];
            for (int _y = 0; _y < _size; _y++)
            {
                for (int _x = 0; _x < _size; _x++)
                {
                    float _a = ShadeAlpha * Mathf.Clamp01((_size - _x - 0.5f) / _right) * Mathf.Clamp01((_size - _y - 0.5f) / _top);
                    _pixels[_y * _size + _x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Dark(_a) * 255f));
                }
            }
            _texture.SetPixels32(_pixels);
            _texture.Apply(false, true);
            return Sprite.Create(_texture, new Rect(0f, 0f, _size, _size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(1f, 1f, _right, _top));
        }

        private static float Light(float _seen) => Mathf.Pow(_seen, 2.2f);

        private static float Dark(float _seen) => 1f - Mathf.Pow(1f - _seen, 2.2f);

        private static Color Faded(Color _color, float _seen) => new(_color.r, _color.g, _color.b, Light(_seen));

        private TextMeshProUGUI NewRowText(string _name, Transform _parent, float _size, Color _color)
        {
            TextMeshProUGUI _text = NewText(_name, _parent, _size, _color);
            _text.alignment = TextAlignmentOptions.Left;
            _text.rectTransform.sizeDelta = new Vector2(100f, WritingRow - 4f);
            return _text;
        }

        private TextMeshProUGUI NewText(string _name, Transform _parent, float _size, Color _color)
        {
            RectTransform _rect = NewRect(_name, _parent);
            var _text = _rect.gameObject.AddComponent<TextMeshProUGUI>();
            _text.font = _font;
            _text.fontSharedMaterial = _material;
            _text.fontSize = _size;
            _text.color = _color;
            _text.textWrappingMode = TextWrappingModes.NoWrap;
            _text.raycastTarget = false;
            return _text;
        }

        private static void Place(RectTransform _rect, float _x, float _width)
        {
            _rect.anchoredPosition = new Vector2(_x, _rect.anchoredPosition.y);
            _rect.sizeDelta = new Vector2(Mathf.Max(0f, _width), _rect.sizeDelta.y);
        }

        private static CanvasGroup NewGroup(RectTransform _rect, float _alpha)
        {
            var _group = _rect.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = _alpha;
            return _group;
        }

        // Everything is placed from its bottom left corner.
        private static RectTransform NewRect(string _name, Transform _parent)
        {
            var _rect = (RectTransform)new GameObject(_name, typeof(RectTransform)).transform;
            _rect.SetParent(_parent, false);
            _rect.gameObject.layer = _parent.gameObject.layer;
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = Vector2.zero;
            _rect.pivot = Vector2.zero;
            _rect.anchoredPosition = Vector2.zero;
            return _rect;
        }

        private static void Stretch(RectTransform _rect)
        {
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = Vector2.one;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }

        public void Dispose()
        {
            foreach (Material _lit in _litMaterials.Values) Dispose(_lit);
            _litMaterials.Clear();
            if (_shadeSprite != null)
            {
                Dispose(_shadeSprite.texture);
                Dispose(_shadeSprite);
            }
            if (Canvas != null) Dispose(Canvas.gameObject);
        }

        // Destroy in play, at once in the editor's tests.
        private static void Dispose(Object _target)
        {
            if (_target == null) return;
            if (Application.isPlaying) Object.Destroy(_target);
            else Object.DestroyImmediate(_target);
        }
    }
}
