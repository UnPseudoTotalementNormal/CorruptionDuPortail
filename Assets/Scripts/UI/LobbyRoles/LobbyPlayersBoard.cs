using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using GameLogic;
using Network.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UIElements;
using CorruptionDuPortail.Domain;
using VoiceSystem;

namespace UI.LobbyRoles
{
    /// <summary>
    /// The lobby's players, on a small cork board at the left of the screen where the old "Connected Players" panel
    /// stood (mockup tools/maquettes/attribution-roles v9 J1, kraft of v10 K1): one kraft label pinned per player, its
    /// pseudo, and a red tick once that player is ready. Read-only: nothing on it takes a click (root and children
    /// pickingMode=Ignore), so it never steals the tablet's pointer.
    ///
    /// Source = the replicated player census (<c>LobbyPlayerInfoHolder</c>, same as the tablet's
    /// <see cref="GameLobbyRolesDataSource"/>), resolved through the CompositionRoot; rebuilt on every roster change,
    /// which includes a player's ready flag.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class LobbyPlayersBoard : MonoBehaviour
    {
        private const string RootName = "lobby-players";
        private const string TagClass = "lobby-players__tag";
        private const string NameClass = "lobby-players__name";
        private const string TickClass = "lobby-players__tick";

        // Scatter keys of the labels (PinnedPaper): offset by the client id so a label keeps its look when another
        // player leaves, and stays clear of the tablet's own keys.
        private const int KeyBase = 1000;

        [SerializeField] private UIDocument _document;
        [Tooltip("Who you hear now: a microphone next to their label (mockups logo-micro v1: L1, waves of B3).")]
        [SerializeField] private VoiceActivityChannel _voiceActivity;

        // Microphone beside a label, in panel pixels (the pseudo is 20px), and its ink (cream on the cork, mockup L1).
        private const float MicHeight = 18f;
        private static readonly Color MicInk = new Color32(243, 232, 204, 255);

        private sealed class LabelMic
        {
            public ulong ClientId;
            public VisualElement Root;
            public VisualElement[] Near;
            public VisualElement[] Far;
            public readonly MicCue Cue = new();
        }

        private readonly List<LabelMic> _mics = new();

        private Network.LobbyPlayerInfoHolder _lobby;
        // The lobby screen's CanvasGroup (LobbyUI): a state UI hides by fading it to 0, which a UIDocument ignores, so
        // the board copies its alpha (it stayed on screen for the whole game otherwise).
        private CanvasGroup _screenGroup;
        private float _shownAlpha = -1f;
        private VisualElement _shownRoot;

        private void Start()
        {
            if (_document == null) _document = GetComponent<UIDocument>();
            _screenGroup = GetComponentInParent<CanvasGroup>(true);
            ResolveWhenReadyAsync(this.GetCancellationTokenOnDestroy()).Forget();
        }

        private void LateUpdate()
        {
            TickMics();
            VisualElement docRoot = _document != null ? _document.rootVisualElement : null;
            if (docRoot == null) return;
            float alpha = _screenGroup != null ? _screenGroup.alpha : 1f;
            // A re-enabled UIDocument builds a new root: apply again then.
            if (docRoot == _shownRoot && Mathf.Approximately(alpha, _shownAlpha)) return;
            _shownRoot = docRoot;
            _shownAlpha = alpha;
            docRoot.style.opacity = alpha;
            docRoot.style.display = alpha > 0.001f ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private async UniTaskVoid ResolveWhenReadyAsync(CancellationToken _token)
        {
            await UniTask.WaitUntil(
                () => NetworkManager.Singleton != null
                      && CompositionRoot.For(NetworkManager.Singleton).LobbyPlayerInfoHolder != null
                      && CompositionRoot.For(NetworkManager.Singleton).LobbyPlayerInfoHolder.playerInfos != null,
                cancellationToken: _token);

            if (_token.IsCancellationRequested) return;

            _lobby = CompositionRoot.For(NetworkManager.Singleton).LobbyPlayerInfoHolder;
            _lobby.onRosterChanged += Rebuild;
            Rebuild();
        }

        private void OnEnable() => Rebuild();

        private void OnDestroy()
        {
            if (_lobby != null) _lobby.onRosterChanged -= Rebuild;
        }

        /// <summary>One label to show: the pseudo as every name surface shows it, ready or not, and the client id that keys its look.</summary>
        internal readonly struct Entry
        {
            public readonly string Pseudo;
            public readonly bool Ready;
            public readonly ulong ClientId;

            public Entry(string pseudo, bool ready, ulong clientId)
            {
                Pseudo = pseudo;
                Ready = ready;
                ClientId = clientId;
            }
        }

        private void Rebuild()
        {
            // Unity-safe null check: a destroyed holder is not C#-null (teardown).
            if (_lobby == null) return;
            var entries = new List<Entry>();
            foreach (PlayerInfo info in _lobby.playerInfos)
            {
                if (info.hasLeft) continue;
                entries.Add(new Entry(_lobby.GetDisplayPseudo(info.playerClientId), info.isReady, info.playerClientId));
            }
            Show(entries);
        }

        // Network-free, so the board can be rendered offscreen from the editor with sample players.
        internal void Show(IReadOnlyList<Entry> entries)
        {
            if (_document == null) return;
            VisualElement docRoot = _document.rootVisualElement;
            VisualElement root = docRoot != null ? docRoot.Q<VisualElement>(RootName) : null;
            if (root == null) return;

            docRoot.pickingMode = PickingMode.Ignore;
            root.pickingMode = PickingMode.Ignore;
            root.Clear();
            _mics.Clear();
            foreach (Entry entry in entries) root.Add(BuildTag(entry));
        }

        private VisualElement BuildTag(Entry entry)
        {
            int key = KeyBase + (int)(entry.ClientId % 100000);

            var tag = new VisualElement { pickingMode = PickingMode.Ignore };
            tag.AddToClassList(TagClass);
            var name = new Label(entry.Pseudo) { pickingMode = PickingMode.Ignore };
            name.AddToClassList(NameClass);
            tag.Add(name);
            if (entry.Ready)
            {
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.AddToClassList(TickClass);
                tag.Add(tick);
            }
            AddMic(tag, entry.ClientId);
            PinnedPaper.Pin(tag, PinnedPaper.PinX(key));
            PinnedPaper.Rest(tag, key);
            return tag;
        }

        // ---- The microphone of who speaks (mockups logo-micro v1: L1 + B3) ----

        private void AddMic(VisualElement tag, ulong clientId)
        {
            if (_voiceActivity == null || _voiceActivity.Mic == null) return;
            // Hung on the label's right edge, at mid-height: it leans with the label.
            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.style.position = Position.Absolute;
            root.style.left = Length.Percent(100);
            root.style.top = Length.Percent(50);
            root.style.width = 0;
            root.style.height = 0;
            root.style.display = DisplayStyle.None;
            tag.Add(root);

            float centre = (VoiceActivityChannel.FarOffset + VoiceActivityChannel.FarWidth * 0.5f) * MicHeight + 2f;
            Part(root, _voiceActivity.Mic, centre, VoiceActivityChannel.MicAspect, 1f, false);
            var mic = new LabelMic
            {
                ClientId = clientId,
                Root = root,
                Near = new[]
                {
                    Part(root, _voiceActivity.ArcNear, centre - VoiceActivityChannel.NearOffset * MicHeight, VoiceActivityChannel.NearWidth, VoiceActivityChannel.NearHeight, true),
                    Part(root, _voiceActivity.ArcNear, centre + VoiceActivityChannel.NearOffset * MicHeight, VoiceActivityChannel.NearWidth, VoiceActivityChannel.NearHeight, false),
                },
                Far = new[]
                {
                    Part(root, _voiceActivity.ArcFar, centre - VoiceActivityChannel.FarOffset * MicHeight, VoiceActivityChannel.FarWidth, VoiceActivityChannel.FarHeight, true),
                    Part(root, _voiceActivity.ArcFar, centre + VoiceActivityChannel.FarOffset * MicHeight, VoiceActivityChannel.FarWidth, VoiceActivityChannel.FarHeight, false),
                },
            };
            _mics.Add(mic);
        }

        private static VisualElement Part(VisualElement root, Sprite sprite, float centreX, float width, float height, bool mirrored)
        {
            var part = new VisualElement { pickingMode = PickingMode.Ignore };
            part.style.position = Position.Absolute;
            part.style.width = width * MicHeight;
            part.style.height = height * MicHeight;
            part.style.left = centreX - width * MicHeight * 0.5f;
            part.style.top = -height * MicHeight * 0.5f;
            part.style.backgroundImage = new StyleBackground(sprite);
            part.style.unityBackgroundImageTintColor = MicInk;
            if (mirrored) part.style.scale = new Scale(new Vector3(-1f, 1f, 1f));
            root.Add(part);
            return part;
        }

        private void TickMics()
        {
            if (_voiceActivity == null || _mics.Count == 0) return;
            float dt = Time.unscaledDeltaTime;
            foreach (LabelMic mic in _mics)
            {
                if (mic.Cue.Update(_voiceActivity.LevelOf(mic.ClientId), dt))
                {
                    Diagnostics.Logs.GameLog.Info("voice", "voice.mic", "seat", mic.ClientId, "surface", "lobby", "shown", mic.Cue.Visible);
                    mic.Root.style.display = mic.Cue.Visible ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (!mic.Cue.Visible) continue;
                foreach (VisualElement near in mic.Near) near.style.opacity = (float)mic.Cue.Near;
                foreach (VisualElement far in mic.Far) far.style.opacity = (float)mic.Cue.Far;
            }
        }
    }
}
