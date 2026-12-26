using System;
using System.Collections.Generic;
using Avatars;
using Characters;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using Diagnostics.Logs;
using Network;
using TMPro;
using UI.KeyHints;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace ChatSystem
{
    /// <summary>
    /// The written chat and the server's messages, always on the left of the screen (Wouh, 2026-12-07 and 19: small, never
    /// in front of the cats, out of the tablet). Maquettes chat-ecrit v1 F1 (bare text in the corner), D1 (pale when nobody
    /// writes), E1 (Tab goes to the next channel while writing), W1 (« Entrée pour écrire » under it), v2 T1 (a tab « Tout »
    /// then one per channel), N1 (the name of a channel where something new waits lights up, with the count).
    ///
    /// Enter opens the sentence, Enter sends it, Escape drops it. By day the mouse turns the head: tabs change with Enter
    /// then Tab; at night they are clicked too. While the player types, the game's keys stay in the text: they all check
    /// <see cref="Presentation.DayScreenRows.IsTyping"/> (a focused TMP field). What is shown and counted:
    /// <see cref="ChatFeed{TMessage}"/>; how it looks: <see cref="ChatHudView"/>; who may read what: the server
    /// (<see cref="ChatManager"/>).
    /// </summary>
    public class ChatHud : MonoBehaviour
    {
        /// <summary>One sentence. Far under the network message's 512 bytes, whatever the letters.</summary>
        public const int MaxCharacters = 120;

        private const int Everything = ChatFeed<ChatMessage>.All;
        private const float QuietSeconds = 8f; // then the chat goes pale (D1)
        private const string InkSource = "Lié par l'encre"; // loc

        // The mockup's inks once seen through the scene camera: its tone mapping and vignette dull them and a thin letter never
        // fills its pixels, so they are written deeper here and the text's material is brighter (its Face Color). In order, on
        // screen: #f4eee4, #eadcbf, #f3d79c, #f0b49a, #ee8f7e, then the lit names #f6d98f, #f6b596, #f68d79.
        internal static readonly Color Bright = new Color32(0xff, 0xff, 0xf2, 0xff);
        internal static readonly Color Cream = new Color32(0xff, 0xdd, 0xa8, 0xff);
        internal static readonly Color ServerGold = new Color32(0xff, 0xd2, 0x7d, 0xff);
        private static readonly Color InkRose = new Color32(0xff, 0xa3, 0x88, 0xff);
        private static readonly Color AnomalyRed = new Color32(0xff, 0x70, 0x60, 0xff);
        // The same, brighter: a tab's name while something new waits there.
        private static readonly Color ServerLit = new Color32(0xff, 0xd7, 0x70, 0xff);
        private static readonly Color InkLit = new Color32(0xff, 0x9a, 0x77, 0xff);
        private static readonly Color AnomalyLit = new Color32(0xff, 0x6e, 0x5b, 0xff);

        // Lane A: wired in GameScene.
        [SerializeField] private ChatManager _chatManager;
        [SerializeField] private CharacterManager _characterManager;
        [Tooltip("The scene camera (CameraBrain): it draws the chat after the world, under the selection blur.")]
        [SerializeField] private Camera _sceneCamera;
        [Tooltip("Another window up (the book, a role's page, the bug report): Enter is not for the chat.")]
        [SerializeField] private AvatarCameraArbiter _arbiter;
        [Tooltip("The shared FrostCanvas CanvasGroup: while the blur is up, the chat under it takes no key and no click.")]
        [SerializeField] private CanvasGroup _frostCanvasGroup;
        [SerializeField] private TMP_FontAsset _font;
        [Tooltip("EB Garamond with the soft dark shadow that keeps the text readable over the room.")]
        [SerializeField] private Material _textMaterial;
        [Tooltip("The Anomalies' logo, in front of what they say among themselves (drawn at 48 px: the card's own crawls at this size).")]
        [SerializeField] private Sprite _anomalyIcon;
        [Tooltip("The Messager's telephone, in front of what comes by the ink (drawn at 48 px too).")]
        [SerializeField] private Sprite _inkIcon;

        private ICharacterQuery CharacterQuery => _characterManager;

        private readonly ChatFeed<ChatMessage> _feed = new((int)ChatWindowIDs.General, (int)ChatWindowIDs.Server);
        private readonly List<ChatHudView.Line> _lines = new();
        private readonly List<ChatHudView.Tab> _tabs = new();
        private ChatHudView _view;
        private bool _writing;
        private int _openedFrame = -10, _closedFrame = -10;
        private float _lastLifeAt;

        /// <summary>The sentence is open: the keyboard belongs to the chat.</summary>
        public bool IsWriting => _writing;

        /// <summary>What is displayed, what waits, where a sentence would go (autoplay, tests).</summary>
        public ChatFeed<ChatMessage> Feed => _feed;

        /// <summary>What is on screen (autoplay, tests).</summary>
        public ChatHudView View => _view;

        private void Awake()
        {
            Assert.IsNotNull(_chatManager, "ChatHud._chatManager is not wired — wire the ChatManager in GameScene.");
            Assert.IsNotNull(_characterManager, "ChatHud._characterManager is not wired — wire the CharacterManager in GameScene.");
            Assert.IsNotNull(_sceneCamera, "ChatHud._sceneCamera is not wired — wire CameraBrain in GameScene.");
            Assert.IsNotNull(_arbiter, "ChatHud._arbiter is not wired — wire the AvatarCameraArbiter in GameScene.");
            Assert.IsNotNull(_frostCanvasGroup, "ChatHud._frostCanvasGroup is not wired — wire the FrostCanvas in GameScene.");
            Assert.IsNotNull(_font, "ChatHud._font is not wired — wire EBGaramond SDF.");
            Assert.IsNotNull(_textMaterial, "ChatHud._textMaterial is not wired — wire EBGaramond SDF Chat.");
        }

        private void Start()
        {
            _view = new ChatHudView(_sceneCamera, _font, _textMaterial);
            _view.Build(transform);
            _view.TabClicked += OnTabClicked;
            _view.AreaClicked += OnAreaClicked;
            _view.Input.onSubmit.AddListener(OnSubmit);
            _view.Input.onEndEdit.AddListener(OnEndEdit);

            foreach (int _chatId in _chatManager.discoveredChatIds) _feed.Open(_chatId);
            _chatManager.onChatMessageReceived += OnMessage;
            _chatManager.onChatDiscovered += OnChannelOpened;
            _chatManager.onChatUndiscovered += OnChannelClosed;
            KeepEnterForTheChat();
            Refresh();
            _lastLifeAt = Time.unscaledTime;
            GameLog.Info("chat", "chat.hud.start", "channels", _feed.Tabs.Count - 1);
        }

        private void OnDestroy()
        {
            if (_chatManager != null)
            {
                _chatManager.onChatMessageReceived -= OnMessage;
                _chatManager.onChatDiscovered -= OnChannelOpened;
                _chatManager.onChatUndiscovered -= OnChannelClosed;
            }
            _view?.Dispose();
        }

        private void OnEnable() => Loc.LanguageChanged += Refresh;

        private void OnDisable() => Loc.LanguageChanged -= Refresh;

        // The event system also gives Enter to whatever was clicked last (« Je suis prêt », « Fin de tour »): opening the chat
        // would click it again. Nothing else in the game scene is driven by Enter.
        private static void KeepEnterForTheChat()
        {
            InputSystemUIInputModule _module = EventSystem.current != null
                ? EventSystem.current.GetComponent<InputSystemUIInputModule>()
                : null;
            if (_module != null) _module.submit = null;
            GameLog.Info("chat", "chat.hud.enter", "module", _module != null);
        }

        // ---- keys ----

        private void Update()
        {
            Keyboard _keyboard = Keyboard.current;
            if (_writing) UpdateWriting(_keyboard);
            else if (_keyboard != null && (_keyboard.enterKey.wasPressedThisFrame || _keyboard.numpadEnterKey.wasPressedThisFrame)
                     && Time.frameCount > _closedFrame + 1) // not the Enter that has just sent a sentence
            {
                TryOpen("key");
            }
            _view.SetPale(!_writing && Time.unscaledTime - _lastLifeAt > QuietSeconds);
            _view.SetClickable(!IsCovered);
            _view.Tick(Time.unscaledDeltaTime);
        }

        private bool IsCovered => _frostCanvasGroup.alpha > 0.01f;

        private void UpdateWriting(Keyboard _keyboard)
        {
            if (PauseMenuInput.GamePaused || IsCovered)
            {
                Close(PauseMenuInput.GamePaused ? "paused" : "blur", true);
                return;
            }
            if (_keyboard != null && Time.frameCount > _openedFrame + 1)
            {
                // The field takes Enter and Escape itself (OnSubmit, OnEndEdit), before this runs. Still here: a keyboard it does
                // not hear (a field reads the system's key events, not the Input System's).
                if (_keyboard.escapeKey.wasPressedThisFrame)
                {
                    Close("escape", false);
                    return;
                }
                if (_keyboard.enterKey.wasPressedThisFrame || _keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    Send(_view.Input.text);
                    return;
                }
            }
            if (_keyboard != null && _keyboard.tabKey.wasPressedThisFrame) SelectTab(_feed.NextTab, "key");
            if (Mouse.current != null)
            {
                float _wheel = Mouse.current.scroll.ReadValue().y;
                if (_wheel != 0f) _view.Scroll(Mathf.Sign(_wheel) * 2f);
            }
            if (_view.Input.isFocused || Time.frameCount <= _openedFrame + 2) return;
            // The field lost the keyboard to a click. By day the click was for the room (the cursor is locked): keep writing. At
            // night too when it was on the chat itself (a tab); anywhere else the player went back to the game.
            bool _onChat = Pointer.current != null && _view.Contains(Pointer.current.position.ReadValue());
            if (_arbiter.WantsLockedCursor || _onChat) Focus();
            else Close("focus-lost", true);
        }

        /// <summary>Opens the sentence. False, and why in the logs, when Enter is for something else.</summary>
        public bool TryOpen(string _source)
        {
            string _refusal = PauseMenuInput.GamePaused ? "paused"
                : IsCovered ? "blur"
                : Presentation.DayScreenRows.IsTyping() ? "typing-elsewhere"
                : _arbiter.IsOverlayOpenBesides(this) ? "window-open"
                : null;
            if (_refusal != null)
            {
                GameLog.Info("chat", "chat.hud.open.refused", "source", _source, "reason", _refusal);
                return false;
            }
            _writing = true;
            _lastLifeAt = Time.unscaledTime;
            _view.SetWriting(true);
            ShowChannel();
            Focus();
            _openedFrame = Time.frameCount;
            GameLog.Info("chat", "chat.hud.open", "source", _source, "channel", _feed.WriteChannel, "tab", TabName(_feed.Tab),
                "draft", _view.Input.text.Length);
            return true;
        }

        private void Focus()
        {
            _view.Input.ActivateInputField();
            _view.Input.MoveTextEnd(false);
        }

        // keepDraft: the player was interrupted (a click elsewhere, the pause): his sentence is there next time.
        private void Close(string _reason, bool _keepDraft)
        {
            if (!_writing) return;
            _writing = false;
            _closedFrame = Time.frameCount;
            _lastLifeAt = Time.unscaledTime;
            if (!_keepDraft) _view.Input.SetTextWithoutNotify(string.Empty);
            int _draft = _view.Input.text.Length;
            if (_view.Input.isFocused) _view.Input.DeactivateInputField();
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == _view.Input.gameObject)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            _view.SetWriting(false);
            GameLog.Info("chat", "chat.hud.close", "reason", _reason, "draft", _draft);
        }

        /// <summary>Drops the sentence (the autoplay tour never leaves it open over the game).</summary>
        public void CancelWriting() => Close("cancelled", false);

        private void OnSubmit(string _text)
        {
            if (!_writing) return;
            if (Time.frameCount <= _openedFrame + 1 && string.IsNullOrEmpty(_text))
            {
                Focus(); // the Enter that opened the sentence also reached the field
                return;
            }
            Send(_text);
        }

        // Escape: the sentence is dropped. (Enter also ends the edit, after OnSubmit closed the sentence.)
        private void OnEndEdit(string _text)
        {
            if (_writing && _view.Input.wasCanceled) Close("escape", false);
        }

        /// <summary>Sends the sentence to the channel written in front of it, then closes it.</summary>
        public void Send(string _text)
        {
            int _channel = _feed.WriteChannel;
            string _sentence = (_text ?? string.Empty).Trim();
            if (_sentence.Length == 0)
            {
                Close("empty", false);
                return;
            }
            if (!_feed.CanWrite)
            {
                GameLog.Info("chat", "chat.hud.send.refused", "channel", _channel, "reason", "read-only", "chars", _sentence.Length);
                Close("read-only", true);
                return;
            }
            if (_chatManager.activeChatId != _channel) _chatManager.ChangeActiveChat(_channel);
            _chatManager.TrySendChatMessage(_sentence);
            _feed.Sent(_channel);
            GameLog.Info("chat", "chat.hud.send", "channel", _channel, "tab", TabName(_feed.Tab), "chars", _sentence.Length);
            Close("sent", false);
        }

        // ---- tabs ----

        private void OnTabClicked(int _tab)
        {
            if (PauseMenuInput.GamePaused || IsCovered) return; // nothing reaches the chat then, whatever sent the click
            SelectTab(_tab, "click");
            if (_writing) Focus();
        }

        private void OnAreaClicked()
        {
            if (!_writing) TryOpen("click");
            else Focus();
        }

        /// <summary>Displays a tab: what waited there is read.</summary>
        public void SelectTab(int _tab, string _source)
        {
            int _from = _feed.Tab, _unread = _feed.Unread(_tab);
            if (!_feed.Select(_tab))
            {
                GameLog.Warn("chat", "chat.hud.tab.refused", "tab", _tab, "source", _source, "reason", "unknown");
                return;
            }
            _lastLifeAt = Time.unscaledTime;
            GameLog.Info("chat", "chat.hud.tab", "from", TabName(_from), "to", TabName(_tab), "unread", _unread, "source", _source);
            _chatManager.ChangeActiveChat(_feed.WriteChannel); // its sound, and where TrySendChatMessage goes
            Refresh();
        }

        private static string TabName(int _tab) => _tab == Everything ? "all" : _tab.ToString();

        // ---- messages and channels ----

        private void OnMessage(ChatMessage _message)
        {
            bool _own = _message.senderClientId != GameValues.CHAT_SERVER_CLIENT_ID
                        && _message.senderClientId == CharacterQuery.GetLocalClientId();
            bool _shown = _feed.Add(_message, _message.chatId, _own);
            _view.SetSilent(false);
            _lastLifeAt = Time.unscaledTime;
            if (_shown) _view.AddLine(LineOf(_message));
            else
            {
                RefreshTabs();
                GameLog.Info("chat", "chat.hud.waiting", "channel", _message.chatId, "unread", _feed.Unread(_message.chatId),
                    "tab", TabName(_feed.Tab));
            }
        }

        private void OnChannelOpened(int _chatId)
        {
            if (!_feed.Open(_chatId)) return;
            GameLog.Info("chat", "chat.hud.channel.open", "channel", _chatId);
            RefreshTabs();
            if (_writing) ShowChannel();
        }

        // A secret channel closed under the sentence: never let it slip into the channel everyone reads.
        private void OnChannelClosed(int _chatId)
        {
            bool _wasWritten = _writing && _feed.WriteChannel == _chatId;
            bool _wasShown = _feed.Close(_chatId);
            GameLog.Info("chat", "chat.hud.channel.close", "channel", _chatId, "shown", _wasShown, "writing", _wasWritten);
            if (_wasWritten) Close("channel-closed", false);
            if (_wasShown) Refresh();
            else
            {
                RefreshTabs();
                if (_writing) ShowChannel();
            }
        }

        // ---- words ----

        private void Refresh()
        {
            if (_view == null) return;
            _lines.Clear();
            foreach (ChatFeed<ChatMessage>.Entry _entry in _feed.Displayed()) _lines.Add(LineOf(_entry.Message));
            _view.SetLines(_lines);
            RefreshTabs();
            ShowChannel();
        }

        private void RefreshTabs()
        {
            _tabs.Clear();
            int _inks = 0;
            foreach (int _tab in _feed.Tabs)
            {
                if (KindOf(_tab) == Kind.Ink) _inks++;
                _tabs.Add(new ChatHudView.Tab(_tab, LabelOf(_tab, _inks), LitOf(_tab), _feed.Unread(_tab), _tab == _feed.Tab));
            }
            _view.SetTabs(_tabs);
        }

        private void ShowChannel()
        {
            int _channel = _feed.WriteChannel;
            int _next = _feed.NextTab, _inks = 0;
            foreach (int _tab in _feed.Tabs)
            {
                if (KindOf(_tab) == Kind.Ink) _inks++;
                if (_tab == _next) break;
            }
            _view.SetChannel(TitleOf(_channel), KindOf(_channel) == Kind.General ? Bright : ColorOf(_channel), IconOf(_channel),
                _feed.CanWrite, Loc.Tr("Tab : {0}", LabelOf(_next, _inks)));
        }

        private ChatHudView.Line LineOf(ChatMessage _message)
        {
            Color _color = ColorOf(_message.chatId);
            // T36: the server writes tokens, read here in this player's language. A player's own words are never translated,
            // can never pass for a token, and never for a layout tag either.
            if (_message.senderClientId == GameValues.CHAT_SERVER_CLIENT_ID)
            {
                // On the Messager's line, the server speaks in that channel's ink (maquettes messager-appel v2).
                return new ChatHudView.Line(Plain(Loc.Resolve(_message.message.ToString())),
                    KindOf(_message.chatId) == Kind.Ink ? _color : ServerGold, true, null);
            }
            string _name = LobbyPlayerInfoHolder.instance != null
                ? LobbyPlayerInfoHolder.instance.GetDisplayPseudo(_message.senderClientId)
                : Loc.Tr(PseudoDisplay.MissingLabel);
            string _said = Plain(Loc.StripMarks(_message.message.ToString()));
            string _head = Plain(Loc.Tr("{0} :", _name));
            string _text = KindOf(_message.chatId) == Kind.General
                ? $"<color=#{ColorUtility.ToHtmlStringRGB(Bright)}>{_head}</color> {_said}" // loc-ok: the name goes through Loc.Tr
                : $"{_head} {_said}"; // loc-ok: the name goes through Loc.Tr
            return new ChatHudView.Line(_text, _color, false, IconOf(_message.chatId));
        }

        internal static string Plain(string _text) =>
            $"<noparse>{_text.Replace("</noparse>", string.Empty, StringComparison.OrdinalIgnoreCase)}</noparse>"; // loc-ok: a tag

        private enum Kind { Everything, General, Server, Anomalies, Ink }

        // Every other channel is one of the Messager's (PBoundByInk gives them their ids).
        private static Kind KindOf(int _tab) => _tab switch
        {
            Everything => Kind.Everything,
            (int)ChatWindowIDs.General => Kind.General,
            (int)ChatWindowIDs.Server => Kind.Server,
            (int)ChatWindowIDs.AnomalyOnly => Kind.Anomalies,
            _ => Kind.Ink,
        };

        // A player can be tied by two inks at once (the Messager's and an Incomplet's): the second one is numbered.
        private static string LabelOf(int _tab, int _inkRank) => KindOf(_tab) switch
        {
            Kind.Everything => Loc.Tr("Tout"),
            Kind.Ink => _inkRank > 1 ? $"{Loc.Tr("Encre")} {new string('I', _inkRank)}" : Loc.Tr("Encre"),
            _ => TitleOf(_tab),
        };

        private static string TitleOf(int _tab) => KindOf(_tab) switch
        {
            Kind.General => Loc.Tr("Général"),
            Kind.Server => Loc.Tr("Serveur"),
            Kind.Anomalies => Loc.Tr("Anomalies"),
            _ => Loc.Tr(InkSource),
        };

        private static Color ColorOf(int _tab) => KindOf(_tab) switch
        {
            Kind.Server => ServerGold,
            Kind.Anomalies => AnomalyRed,
            Kind.Ink => InkRose,
            _ => Cream,
        };

        private static Color LitOf(int _tab) => KindOf(_tab) switch
        {
            Kind.Server => ServerLit,
            Kind.Anomalies => AnomalyLit,
            Kind.Ink => InkLit,
            _ => Bright,
        };

        private Sprite IconOf(int _tab) => KindOf(_tab) switch
        {
            Kind.Ink => _inkIcon,
            Kind.Anomalies => _anomalyIcon,
            _ => null,
        };
    }
}
