#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Characters;
using Characters.Powers;
using Characters.Powers.Interfaces;
using ChatSystem;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Powers;
using GameLogic;
using GameLogic.GameStates;
using Network;
using UI.BoardUI.Selection;
using Unity.Netcode;
using UI.BoardUI;
using UnityEngine;
using UnityEngine.EventSystems;
using Board;
using Board.UI;
using Cysharp.Threading.Tasks;
using Unpseudo.Autoplay;

namespace Autoplay
{
    [Serializable]
    public sealed class AutoplayOptions
    {
        [Tooltip("Game seconds a bot waits before acting (after waking, between two powers, at vote start).")]
        public float thinkDelay = 1.5f;
        [Tooltip("Game seconds before a power still in use is cancelled.")]
        public float powerTimeout = 15f;
        public double powerUseProbability = 1.0;
        public double voteProbability = 1.0;
        [Tooltip("Scenario lever: these seats always skip the vote (no roll), so a scenario can both chain someone for " +
                 "sure (vote probability 1 for the others) and still exercise the Skip button.")]
        public ulong[] voteSkipIds = Array.Empty<ulong>();
        [Tooltip("Scenario lever: a bot that skips the vote casts the Skip vote (what the Skip button sends) instead of " +
                 "abstaining, so a vote where everyone skips closes after 5 s instead of its whole timer.")]
        public bool voteSkipCast;
        [Tooltip("Possess the acting bot's identity so the host screen shows what that player sees (local-only feedback).")]
        public bool possessActor = true;
        public bool captureOnVerdict = true;
        [Tooltip("Game seconds after a power verdict at which a screenshot is taken (a burst catches the feedback animation).")]
        public float[] verdictCaptureDelays = { 0.15f, 0.5f, 1.2f };

        [Tooltip("Let the REAL card picker show (blur veil, lifted cards) instead of answering selections invisibly; " +
                 "each opening is captured in a burst, then a valid card is hovered and clicked through its pointer handlers.")]
        public bool visualPicker;
        [Tooltip("Game seconds after a picker opens at which a capture is taken.")]
        public float[] pickerCaptureDelays = { 0f, 0.1f, 0.25f, 0.5f, 1f };
        [Tooltip("Game seconds the chosen card stays hovered (captured) before the click.")]
        public float pickerHoverDwell = 0.6f;
        [Tooltip("Scenario lever picker-hover-tour: before its pick, a role picker's first, middle and last card are " +
                 "hovered in turn, each captured (the fan's hover layout: grown card, neighbours aside, all on screen).")]
        public bool pickerHoverTour;
        [Tooltip("Scenario lever picker-film <words>: a choice whose sentence holds these words journals picker.film when it opens, for -autoplay-record.")]
        public string pickerFilm;
        [Tooltip("Scenario lever picker-hover-tour-dwell: with picker-hover-tour, every card is hovered left to right, " +
                 "each this many game seconds (0.35 checks them all within the power's time, 0.9 at timescale 1 reads on a video). 0 = first, middle and last card, 0.7 s each.")]
        public float pickerHoverTourDwell;
        [Tooltip("Scenario lever picker-fan-climb: before its pick, the mouse goes from each card's strip of a role " +
                 "picker's fan up to the middle of the risen card, which must keep it.")]
        public bool pickerFanClimb;
        [Tooltip("Scenario lever picker-back <n>: the first n picker steps that offer the back are left with it instead " +
                 "of picked (maquettes bouton-retour v1), alternately with Backspace and a click on its key hint; each step " +
                 "without a back is journaled picker.back.none. 0 = never.")]
        public int pickerBack;
        [Tooltip("Scenario lever picker-back-step2: picker-back only leaves a second step (a card pinned on the right) " +
                 "and the step its back reopens, so a whole step-back sequence is seen: role -> player -> closed.")]
        public bool pickerBackStep2;
        [Tooltip("Scenario lever picker-back-portal: picker-back only leaves a step opened while the portal is taken down.")]
        public bool pickerBackPortal;

        [Tooltip("Scenario lever role-card-dwell: real seconds the lobby's role detail overlay stays open (lobby-ui).")]
        public float roleCardDwell = 0.5f;

        [Tooltip("Scenario lever: when set, every bot votes for the living player whose role name contains this text " +
                 "(forces a situation to happen, e.g. chain the Mage to exercise the portal). Empty = random legal votes.")]
        public string voteFocusRole;

        [Tooltip("Scenario lever: target picks prefer a valid candidate matching this (client | host | bot | fake | " +
                 "role-name fragment); random among all valid ones when none matches. Empty = random legal targets.")]
        public string targetFocus;
        [Tooltip("Restricts targetFocus to picks made while a power whose name contains this text is used.")]
        public string targetFocusPower;
        /// <summary>Lever role-guess: "right,wrong": how the next guesses of a target's role turn out; the power is used again while some are left.</summary>
        public string roleGuess;
        [Tooltip("Scenario lever: per-power target focus, \"<power text>=<focus>;…\" (first matching power wins, before " +
                 "targetFocus). Lets a chain of copies aim each step (e.g. Réincarnation=Imposteur;Mélange=fake).")]
        public string targetMap;
        [Tooltip("Scenario lever: \"<power text>:<day>,…\" — bots keep a matching power unused before that day (an " +
                 "Incomplet that reincarnates on day 3, after Ugës used his copies).")]
        public string holdPowers;

        [Tooltip("Scenario lever: every controlled player writes one tokenized line per phase in each private chat " +
                 "channel it belongs to; every process journals what it receives (chat.sent / chat.recv / chat.members).")]
        public bool chat;

        [Tooltip("Chat on screen (-autoplay-chat-words): every player also writes in « Général », in plain sentences, so the chat on " +
                 "the left of the captures reads like a real game's.")]
        public bool chatWords;

        [Tooltip("Test-only speed lever: put fake roles (seats with no player) back to sleep shortly after they wake, " +
                 "instead of the game's frame-random fake skip that often waits for the whole layer timer.")]
        public bool fastFakes;
        [Tooltip("Game seconds a fake role stays awake when fastFakes is on.")]
        public float fakeSleepDelay = 1f;

        [Tooltip("Real-input mode (-autoplay-real-input): virtual mouse / keyboard driving the real UI. Null = direct calls.")]
        [NonSerialized] public AutoplayVirtualInput realInput;
        [Tooltip("Lobby-only real input (-autoplay-lobby-ui without real-input): the tablet is driven by mouse, the game directly.")]
        [NonSerialized] public AutoplayVirtualInput lobbyInput;
        [Tooltip("With the real-input tour, at night: only a role's page from the tablet's table, then the book over the tablet " +
                 "(-autoplay-tour-role-page). The whole tour outlasts the first night, its tablet part then runs by day.")]
        public bool tourRolePage;
        [Tooltip("With the real-input tour, at night: only a red word of the role sheet on the right, hovered then clicked (-autoplay-tour-sheet-word).")]
        public bool tourSheetWord;

        [Tooltip("Real-input tour (-autoplay-real-input-tour): tooltip, pause menu, tablet, chat app, emote wheel, once per game.")]
        public bool realInputTour;
        [Tooltip("Real-input tour (-autoplay-tour-dwell <real seconds>): extra time each tablet / pause menu state stays on screen, for a video. 0 = none.")]
        public float tourDwellSeconds;
        [Tooltip("Real-input tour (-autoplay-tour-tooltip-targets <name,name…>): hover these tooltip triggers (GameObject names) in order, the pointer going straight from one to the next, instead of the richest one. Empty = the richest.")]
        public string tourTooltipTargets;
        [Tooltip("Real-input tour (-autoplay-tour-day <N>): the night tour waits for night N (T9: the card marks exist from the second night). 0 = the first night.")]
        public int tourFromDay;
        [Tooltip("Real-input tour (-autoplay-tour-after-turn): the night tour waits until this process's own seat has had its turn that night (then for a moment where no seat it plays is awake: a fake-role layer) (what its power did is then on the board, e.g. the Robot's hack).")]
        public bool tourAfterTurn;
        [Tooltip("Real-input tour (-autoplay-tour-tooltip-on-turn): only the tooltips, while this process's own seat plays its turn (its power objects have their uses and move), before it acts.")]
        public bool tourTooltipOnTurn;
        [Tooltip("Day stand (-autoplay-tour-day-stand, real input): at the first vote, from the chair, the reticle takes what lies on the small table beside it: the letter's bubble, the rule book and the tablet opened then closed (journal tour.day-*).")]
        public bool tourDayStand;
        [Tooltip("Pause over the recap (-autoplay-tour-pause-recap, real input): Escape opens the pause menu just before the night recap's journal, the journal arrives under it, Escape must close the menu and leave the journal (journal tour.pause-recap-*).")]
        public bool tourPauseRecap;
        [Tooltip("Free camera (-autoplay-tour-free-camera, real input): Ctrl + Shift + F10 by the first night and at the first vote, the flight with the real keys and mouse, no interface in the picture, the game's keys blocked, then back with Escape or the shortcut (journal tour.free-camera-*).")]
        public bool tourFreeCamera;
        [Tooltip("Mouse sensitivity (-autoplay-tour-mouse-sensitivity, real input): at the first vote, the view turned by a known move of the mouse, the paw of Options > Affichage dragged, the same move again (journal tour.mouse-sensitivity-*). PlayerPrefs put back.")]
        public bool tourMouseSensitivity;
        [Tooltip("« Moi » over the player's own card (-autoplay-tour-me-mark, real input): on the first night the pointer on the card and off (the mark stays), at the first vote the head turned from side to side (it stays), then the row of cards put away and back (it goes with the card, then returns) (journal tour.me-mark-*).")]
        public bool tourMeMark;
        [Tooltip("Image quality tour (-autoplay-tour-image-quality): AutoplayDriverImageQuality.")]
        public bool tourImageQuality;
        [Tooltip("This peer starts in the middle of a phase (a rejoin): no state hash for that first phase, the host sampled it before the peer was back.")]
        public bool joinedMidPhase;
        [Tooltip("Tour: move an audio slider (PlayerPrefs are shared by every process of a run: the host only).")]
        public bool tourAudioSlider;
        [Tooltip("Real seconds the pointer takes to glide to a target.")]
        public float pointerMoveSeconds = 0.25f;
        [Tooltip("Mouse wheel amount per scroll step (Input System units; one OS notch reads as 1 after normalization).")]
        public float wheelNotch = 1f;
        [Tooltip("Real seconds a covered target is waited for (an animation settling) before the click counts as an input.miss.")]
        public float occludedWaitSeconds = 1.5f;
        [Tooltip("Real seconds a click has to produce its game effect before it counts as an input.miss.")]
        public float clickEffectTimeout = 2f;
        [Tooltip("Reticle aiming (locked cursor): look corrections allowed to bring the target under the reticle.")]
        public int aimMaxSteps = 16;
        [Tooltip("Reticle aiming: frames waited for the damped camera to settle after a correction.")]
        public int aimSettleFrames = 40;
        [Tooltip("Reticle aiming: real seconds the reticle rests on the target before the click (hover dwell).")]
        public float aimSettleSeconds = 0.25f;
        [Tooltip("Real seconds a view switch (arrow key) takes to blend before the target is checked again.")]
        public float viewBlendSeconds = 0.8f;

        [Tooltip("Card visibility probe (-autoplay-card-visibility <layouts>, host, first vote): layouts to measure, " +
                 "\"cur\" = the game's own; see AutoplayDriverVisibility.ParseLayouts. Empty = off.")]
        public string cardVisibility;
        [Tooltip("Board card arrangement to play (-autoplay-card-layout RaisedLeft|Centred|CentredTop). Empty = the scene's.")]
        public string cardLayout;
        [Tooltip("Views the card visibility probe measures: top, powers, fps-rest (seated, head at rest), fps (head turned to each card); -hover = the card hovered first.")]
        public string cardVisibilityViews = "top,top-hover,fps,fps-hover";
        [Tooltip("Real seconds after the vote starts before the board is measured (cards shown, vote panels out).")]
        public float cardVisibilitySettle = 4f;
        [Tooltip("Real seconds a view switch gets to blend before a view is measured.")]
        public float cardVisibilityBlend = 1.5f;
        [Tooltip("Seated view variant to play (-autoplay-seated-view \"h=1.5,pitch=12,r=22,scale=0.8,round=1,stand=1\"): " +
                 "camera height offset, rest pitch, remote seat radius, seated cat scale, round table, standing cards. " +
                 "Missing keys keep the scene's values. Local presentation only, never saved. Empty = off.")]
        public string seatedView;
        [Tooltip("Seated view surroundings (-autoplay-seated-black 0|1), board task T11: 0 = the room stays visible in first " +
                 "person, 1 = pitch black around the table (the scene's default). Local presentation only. Empty = off.")]
        public string seatedBlack;
        [Tooltip("POV tour (-autoplay-pov-tour): the first vote's seated view head at rest / left / right / up, room shown, " +
                 "pitch black without then with the light per cat, each followed by a head sweep (record it with -autoplay-record \"pov\\.sweep:10\").")]
        public bool povTour;
        [Tooltip("Lamp cost (-autoplay-lamp-cost): the time of a frame of the first vote with the day's lamp, its air coarser, " +
                 "without its air, without its dust, without the lamp (journal lamp.cost), at 1920 x 1080 and not held back by the screen's rate.")]
        public bool lampCost;
        [Tooltip("Live bench of the graphics settings (-autoplay-gfx-live folder), AutoplayDriverGraphics.")]
        public string gfxLive;
        [Tooltip("POV tour (-autoplay-pov-gaze-host): every client holds its head turned toward the host's cat instead of touring, " +
                 "so the host's captures show who looks at it (Wouh 2026-11-15: a cat looking at us seemed to look beside us).")]
        public bool povGazeHost;
        [Tooltip("POV tour (-autoplay-pov-necks): the clients hold their head up, down, turned; the host films their necks close " +
                 "(AutoplayDriverNecks).")]
        public bool povNecks;
        [Tooltip("POV tour (-autoplay-pov-fovs 54.5,80,85): after the tour, the rest / left / right looks (black) again at each " +
                 "of these vertical fields, captures pov-fov<value>-<look> (Poyo 2026-11-26: « augmenter le fov en pov »).")]
        public string povFovs;
        [Tooltip("POV tour (-autoplay-pov-rows-off): after the black looks, the same looks again with the day rows sent " +
                 "under the screen (pov-black-norows-<look>), the room behind the day UI for a mockup.")]
        public bool povRowsOff;
        [Tooltip("POV tour: game seconds of the head sweep left to right (then half of it up).")]
        public float povSweepSeconds = 6f;
        [Tooltip("Turn captures (-autoplay-turn-captures), board task T21: clean captures at night when this process's seat " +
                 "wakes (turn-mine-*) and while it sleeps through another layer (turn-other-*).")]
        public bool turnCaptures;
        [Tooltip("The Messager's call (-autoplay-ink-answer no): the players of this process let the phone ring instead of picking up.")]
        public string inkAnswer;
        [Tooltip("The burning letter (-autoplay-letter-burn candle,front,candle-asleep): one real message per word on the first night, each journalled letter.film just before it is sent.")]
        public string letterBurn;
        [Tooltip("-autoplay-letter-only: the run stops once the letters have burnt.")]
        public bool letterOnly;
        [Tooltip("Voice probe (-autoplay-voice-probe host|client), board task T22: every process swaps Steam Voice for a " +
                 "synthetic voice sent through the real voice path; the named side talks in the day, every listener " +
                 "journals the speaker's mouth (voice.probe) and captures his cat.")]
        public string voiceProbe;
        [Tooltip("Voice probe (-autoplay-voice-wav <file.wav>): the synthetic vowel becomes this recorded voice, sent through " +
                 "the real microphone chain (cleaning, limiter, Opus) instead of a 4-byte stand-in. A relative path is " +
                 "looked up from the project's root.")]
        public string voiceWav;
        [Tooltip("Voice probe (-autoplay-voice-record): this process writes everything its FMOD mixer plays into " +
                 "fmodoutput.wav in its run folder instead of the speakers, to listen to a voice as a player hears it.")]
        public bool voiceRecord;
        [Tooltip("-autoplay-record-sound: this process writes everything its FMOD mixer plays, the whole game, into " +
                 "fmodoutput.wav in its run folder instead of the speakers. Real time only: not together with a film.")]
        public bool soundRecord;
        [Tooltip("Voice probe (-autoplay-voice-mic <FMOD device name>): the talker opens this real microphone with the " +
                 "game's own capture (FMOD recording, cleaning, Opus), e.g. a virtual microphone a voice is played into.")]
        public string voiceMic;
        /// <summary>With <see cref="voiceWav"/> or <see cref="voiceMic"/>: the talker presses the key 2 s and lets go 1 s
        /// instead of holding it (each press and each release is a start and an end of sentence).</summary>
        public bool voiceKeys;
        /// <summary>With <see cref="voiceProbe"/>: the talker, once in the lobby and before it talks, opens the pause menu,
        /// clicks « Vocal » in its options and closes the pause menu, as a player checking his microphone does
        /// (playtest 2026-12-19: nobody heard anyone in game afterwards).</summary>
        public bool voiceOptions;
    }

    /// <summary>
    /// Autoplay brain (dev builds / editor only). On the host it plays the host's own id and the simulated bots
    /// (id &gt;= 100); on a real network client it plays that client's own seat only — both through the same code
    /// paths a human uses: <see cref="Power.CanUse"/> +
    /// <see cref="Power.StartUse"/> (targets answered by <see cref="AutoplaySelectionAutopilot"/>), the vote state
    /// method, sleep, and the Mage's portal click. Records its decisions in the run's <see cref="AutoplayJournal"/> and
    /// requests captures at power verdicts and picker openings; phase tracking / phase captures are the runner's job.
    /// </summary>
    public sealed partial class AutoplayDriver : MonoBehaviour
    {
        private sealed class BotTurn
        {
            public float idleSince;
            public Power active;
            public float activeSince;
            public bool done;
            public readonly HashSet<Power> tried = new();
            // Real-input mode: the power's click is in flight (not started yet), and whether it fell back to a
            // direct StartUse (then nothing else drives UsingPowerUpdate: PowerUsageManager only tracks clicked powers).
            public bool clicking;
            public bool direct;
        }

        public AutoplayJournal Journal { get; private set; }
        public GameState CurrentState { get; private set; }
        public float CurrentStateRealSince { get; private set; }

        private NetworkManager networkManager;
        private CharacterManager characterManager;
        private HashSet<ulong> controlledIds;
        private IAutoplayPolicy policy;
        private AutoplayOptions options;
        private AutoplaySelectionAutopilot autopilot;
        private AutoplayCapture capture;
        private bool running;
        private ulong? possessedId;

        private readonly Dictionary<ulong, BotTurn> turns = new();
        private readonly HashSet<ulong> votedThisState = new();
        private readonly HashSet<ulong> portalTried = new();
        private readonly Dictionary<Power, Action<PowerVerdict>> verdictHandlers = new();
        private float stateEnterGameTime;
        private float lastPortalClick;
        private bool portalTitleNoted;
        private int awakeningLayer = -1;
        private float layerStartGame;
        private float layerStartReal;
        private readonly Dictionary<Character, float> fakeAwakeSince = new();
        private bool pickerHandling;
        private int pickerOpenCount;
        private int pickerBacksDone;
        private bool pickerLastBackWasStep2;
        private GameInfoRevealer revealer;
        private readonly Dictionary<string, string> knownLevels = new();
        private ChatManager chatManager;
        private int chatSequence;
        private readonly HashSet<string> chatSentThisState = new();
        private readonly Dictionary<int, string> chatMembersRecorded = new();

        public void Begin(NetworkManager _networkManager, IEnumerable<ulong> _controlledIds, IAutoplayPolicy _policy,
            AutoplayOptions _options, AutoplayJournal _journal, AutoplayCapture _capture)
        {
            networkManager = _networkManager;
            characterManager = CompositionRoot.For(_networkManager).CharacterManager;
            controlledIds = new HashSet<ulong>(_controlledIds);
            policy = _policy;
            options = _options ?? new AutoplayOptions();
            Journal = _journal;
            capture = _capture;

            autopilot = new AutoplaySelectionAutopilot(characterManager, policy, Journal)
            {
                TargetFocus = options.targetFocus,
                TargetFocusPower = options.targetFocusPower,
                TargetMap = AutoplaySelectionAutopilot.ParseTargetMap(options.targetMap),
            };
            autopilot.SetRoleGuesses(options.roleGuess);
            if (!options.visualPicker)
            {
                // Visual runs keep the real picker on screen; the driver clicks its cards instead (UpdateVisualPicker).
                SelectionFlowService.instance.Autopilot = autopilot;
            }
            running = true;
            BeginInput();

            // What each controlled player knows about the others (server ledger slices since NET-10): journaled on
            // every change so a scenario can prove that a reveal reached the right screen (e.g. a client-cast power).
            revealer = CompositionRoot.For(_networkManager).GameInfoRevealer;
            if (revealer != null)
            {
                revealer.onCharacterInfoRevealedChanged += OnKnowledgeChanged;
            }

            // Every chat line this process receives is journaled (chat.recv), lever or not: power feedback such as
            // the Orpheline's contact line arrives through the chat. Writing is the "chat" lever (UpdateChat).
            chatManager = ChatManager.instance;
            if (chatManager != null)
            {
                chatManager.onChatMessageReceived += OnChatReceived;
            }

            Journal.Record("autoplay.begin", $"controlled=[{string.Join(",", controlledIds.OrderBy(_id => _id))}]");
        }

        public void End()
        {
            if (!running)
            {
                return;
            }

            EndInput(); // in-flight clicks stop here, before the session goes away

            running = false;
            if (revealer != null)
            {
                revealer.onCharacterInfoRevealedChanged -= OnKnowledgeChanged;
            }
            if (chatManager != null)
            {
                chatManager.onChatMessageReceived -= OnChatReceived;
            }
            if (SelectionFlowService.instance.Autopilot == autopilot)
            {
                SelectionFlowService.instance.Autopilot = null;
            }

            foreach (KeyValuePair<Power, Action<PowerVerdict>> _handler in verdictHandlers)
            {
                if (_handler.Key)
                {
                    _handler.Key.onPowerVerdict -= _handler.Value;
                }
            }
            verdictHandlers.Clear();

            if (possessedId.HasValue && characterManager)
            {
                characterManager.SetPossessedIdentity(null);
            }
            possessedId = null;
        }

        private void OnDestroy() => End();

        /// <summary>One line per real player: id, role, faction and final flags.</summary>
        public IEnumerable<string> DescribeRoster()
        {
            if (!characterManager)
            {
                return Array.Empty<string>();
            }

            return characterManager.GetCharacters(false)
                .Where(_c => _c && !_c.isFake)
                .OrderBy(_c => _c.ownerClientId.Value)
                .Select(_c => $"{_c.ownerClientId.Value} {_c.role?.roleName} faction={_c.role?.factionType} " +
                              $"chained={_c.isChained.Value} corrupted={_c.isCorrupted.Value} healed={_c.isHealed.Value}")
                .ToList();
        }

        private void Update()
        {
            if (!running || networkManager == null || !(networkManager.IsServer || networkManager.IsConnectedClient))
            {
                return;
            }

            autopilot.Pump();
            if (options.visualPicker)
            {
                UpdateVisualPicker();
            }

            GameManager _gameManager = CompositionRoot.For(networkManager).GameManager;
            if (_gameManager == null || !_gameManager.IsSpawned)
            {
                return;
            }

            GameState _state = _gameManager.GetGameState(_gameManager.currentGameStateIndex.Value);
            if (_state != CurrentState)
            {
                OnStateEntered(_state);
            }

            if (options.chat || options.chatWords)
            {
                UpdateChat(_gameManager, _state);
            }

            if (networkManager.IsServer)
            {
                TrackReservedSeats(_gameManager);
                TrackChatMembership();
            }

            UpdateTour(_state);
            UpdateCardVisibility(_state);
            UpdateSurroundings(_state);
            UpdateTurnCaptures(_state);
            UpdateGraphicsBench(_state);
            UpdateLetter(_state);
            UpdateInkCall(_state);
            UpdateVoiceProbe(_state);
            UpdateSounds();

            switch (_state)
            {
                case AwakeningState _:
                    UpdateAwakening();
                    break;
                case VoteState _:
                    UpdateVote(_gameManager);
                    break;
                case TakeDownThePortalState _portal:
                    UpdatePortal(_gameManager, _portal);
                    break;
            }
        }

        // One event per awakening layer (who woke, real seat or fake role) and its duration: where the night's time goes.
        private void TrackAwakeningLayer(AwakeningState _awakening)
        {
            if (_awakening.currentAwakeningIndex == awakeningLayer)
            {
                return;
            }

            EndAwakeningLayer();
            awakeningLayer = _awakening.currentAwakeningIndex;
            layerStartGame = Time.time;
            layerStartReal = Time.realtimeSinceStartup;
            string _who = string.Join(",", _awakening.currentlyAwakenedCharacters.Where(_c => _c)
                .Select(_c => $"{(_c.isFake ? "fake" : _c.ownerClientId.Value.ToString())}:{_c.role?.roleName}"));
            Journal.Record("awake.layer", $"#{awakeningLayer} [{_who}]");
        }

        private void EndAwakeningLayer()
        {
            if (awakeningLayer < 0)
            {
                return;
            }

            Journal.Record("awake.layer.end", string.Format(CultureInfo.InvariantCulture, "#{0} game={1:0.0}s real={2:0.0}s",
                awakeningLayer, Time.time - layerStartGame, Time.realtimeSinceStartup - layerStartReal));
            awakeningLayer = -1;
        }

        private void SleepFakesEarly()
        {
            foreach (Character _fake in characterManager.GetCharacters(false))
            {
                if (!_fake || !_fake.isFake)
                {
                    continue;
                }

                if (!_fake.isAwakened.Value)
                {
                    fakeAwakeSince.Remove(_fake);
                    continue;
                }

                if (!fakeAwakeSince.TryGetValue(_fake, out float _since))
                {
                    fakeAwakeSince[_fake] = Time.time;
                    continue;
                }

                if (Time.time - _since >= options.fakeSleepDelay)
                {
                    fakeAwakeSince.Remove(_fake);
                    Journal.Record("fake.sleep", string.Format(CultureInfo.InvariantCulture, "{0} after {1:0.0}s", _fake.role?.roleName, Time.time - _since));
                    _fake.SleepCharacterServerRpc(); // what the game's own fake skip calls, just earlier
                }
            }
        }

        // Rejoin: seats the server keeps for mid-game leavers (seat.reserved when one appears, seat.released when it goes:
        // expired then chained, or taken back by a rejoin).
        private readonly HashSet<ulong> reservedSeatsSeen = new();

        // Host: who belongs to which private chat channel, journaled on every change ("chat.grant" / "chat.revoke
        // <chatId> <seat>"): a channel a rejoined player no longer has must have been revoked while he was away.
        private readonly Dictionary<ulong, HashSet<int>> chatMembershipSeen = new();

        private void TrackChatMembership()
        {
            if (chatManager == null)
            {
                return;
            }
            foreach (Character _character in characterManager.GetCharacters(false))
            {
                if (!_character || _character.isFake)
                {
                    continue;
                }
                ulong _seat = _character.ownerClientId.Value;
                var _now = new HashSet<int>(chatManager.ServerChannelsOf(_seat));
                if (!chatMembershipSeen.TryGetValue(_seat, out HashSet<int> _before))
                {
                    _before = new HashSet<int>();
                    chatMembershipSeen[_seat] = _before;
                }
                foreach (int _chat in _now.Where(_c => !_before.Contains(_c)).ToList())
                {
                    Journal.Record("chat.grant", $"{_chat} {_seat}");
                    _before.Add(_chat);
                }
                foreach (int _chat in _before.Where(_c => !_now.Contains(_c)).ToList())
                {
                    Journal.Record("chat.revoke", $"{_chat} {_seat}");
                    _before.Remove(_chat);
                }
            }
        }

        private void TrackReservedSeats(GameManager _gameManager)
        {
            var _now = new HashSet<ulong>(_gameManager.ReservedSeatIds);
            foreach (ulong _id in _now)
            {
                if (reservedSeatsSeen.Add(_id))
                {
                    Journal.Record("seat.reserved", $"{_id} phase={CurrentState?.GetType().Name}");
                }
            }
            foreach (ulong _id in reservedSeatsSeen.Where(_id => !_now.Contains(_id)).ToList())
            {
                reservedSeatsSeen.Remove(_id);
                Character _seat = characterManager.GetCharacters(false).FirstOrDefault(_c => _c && _c.ownerClientId.Value == _id);
                Journal.Record("seat.released", $"{_id} chained={(_seat != null && _seat.isChained.Value)} left={_gameManager.HasClientLeft(_id)}");
            }
        }

        // Per-phase bookkeeping only: the runner records the phase change and captures it.
        private void OnStateEntered(GameState _state)
        {
            EndAwakeningLayer();
            CurrentState = _state;
            CurrentStateRealSince = Time.realtimeSinceStartup;
            stateEnterGameTime = Time.time;
            controlledWokeThisState = false;
            turns.Clear();
            votedThisState.Clear();
            chatSentThisState.Clear();
            portalTried.Clear();
            lastPortalClick = float.NegativeInfinity;
            portalTitleNoted = false;
            if (options.joinedMidPhase)
            {
                options.joinedMidPhase = false; // the next phases start with everyone: compared as usual
                return;
            }
            StartCoroutine(RecordStateHash(_state));
        }

        // Desync detector: once the phase has settled, every process (host and each real client) journals a hash of
        // the same canonical view of the replicated state. tools compare them phase by phase across processes.
        private IEnumerator RecordStateHash(GameState _state)
        {
            yield return new WaitForSecondsRealtime(1.5f);
            if (!running || _state != CurrentState)
            {
                yield break;
            }

            GameManager _gameManager = CompositionRoot.For(networkManager).GameManager;
            if (_gameManager == null)
            {
                yield break;
            }

            // During the awakening players act while the processes sample, and each process samples 1.5 s after ITS
            // phase start (a client starts later by the latency): flags set in between differ by timing only (seen
            // 2026-10-06 with fast-fakes: a corruption landing between the host's and the clients' samples). They are
            // left out of the one-shot hash there; the in-game tripwire re-checks once settled, and the next phase's
            // hash compares them again.
            bool _volatilePhase = _state is AwakeningState;
            string _canonical = string.Join(";", characterManager.GetCharacters(false)
                .Where(_c => _c && !_c.isFake)
                .OrderBy(_c => _c.ownerClientId.Value)
                .Select(_c => _volatilePhase ? $"{_c.ownerClientId.Value}:{_c.role?.roleName}" :
                    $"{_c.ownerClientId.Value}:{_c.role?.roleName}:{(_c.isChained.Value ? 1 : 0)}{(_c.isCorrupted.Value ? 1 : 0)}" +
                    $"{(_c.isHealed.Value ? 1 : 0)}{(_c.isBlessed.Value ? 1 : 0)}{(_c.isEliminated.Value ? 1 : 0)}"));
            // Plus the in-game desync tripwire's public projection (roster + pseudos, characters, flags, game state,
            // roles, power lists): one hash per component, so a mismatch names the system that diverged. During the
            // awakening, players act while the processes sample (awake flags, uses left, power effects move), so a
            // one-shot sample cannot be compared there: those components are left to the in-game tripwire, which
            // re-checks after the state settles and logs [DESYNC] (an error, failing noErrors) only if it persists.
            // Lobby played through the tablet: seats toggle "Prêt" while the processes sample, so the roster (ready
            // flags) differs by timing only there.
            bool _lobbyInFlux = _state is LobbyState && options.lobbyInput != null;
            var _projection = PublicStateProjectionBuilder.Build(
                CompositionRoot.For(networkManager).LobbyPlayerInfoHolder, characterManager, _gameManager);
            _canonical += " # " + string.Join(";", DesyncDigest.ComputeComponentHashes(_projection)
                .Where(_kv => !_volatilePhase || (_kv.Key != PublicStateProjectionBuilder.CharacterFlags &&
                                                  _kv.Key != PublicStateProjectionBuilder.Powers))
                .Where(_kv => !_lobbyInFlux || _kv.Key != PublicStateProjectionBuilder.Roster)
                .OrderBy(_kv => _kv.Key, StringComparer.Ordinal)
                .Select(_kv => $"{_kv.Key}={_kv.Value:x16}"));
            string _phase = $"{_gameManager.currentGameStateIndex.Value}:{_state.GetType().Name} day={_gameManager.currentDay}";
            Journal.Record("state.hash", $"{_phase} | {StableHash(_canonical)} | {_canonical}");
            RecordCopies(_phase);
            // Every replicated value, outside the awakening (players act while the processes sample): compared by
            // compare_replication.py, it catches what the projection above does not cover.
            if (!_volatilePhase && !_lobbyInFlux)
            {
                RecordReplicatedState(_phase, _volatilePhase);
            }
        }

        private static string StableHash(string _text)
        {
            unchecked
            {
                ulong _hash = 14695981039346656037UL; // FNV-1a 64
                foreach (char _ch in _text)
                {
                    _hash = (_hash ^ _ch) * 1099511628211UL;
                }
                return _hash.ToString("x16");
            }
        }

        private void UpdateAwakening()
        {
            if (networkManager.IsServer && CurrentState is AwakeningState _awakening)
            {
                TrackAwakeningLayer(_awakening);
                if (options.fastFakes)
                {
                    SleepFakesEarly();
                }
            }

            // The player's own object still plays on this screen while the night goes on: the bots wait, or possessing the next
            // one would cut the film (in a real game the others play on their own screens).
            bool _someoneActing = turns.Values.Any(_t => _t.active != null) || inputBusy || AnActIsPlaying();

            foreach (Character _character in characterManager.GetCharacters(false))
            {
                if (!_character || _character.isFake)
                {
                    continue;
                }

                ulong _id = _character.ownerClientId.Value;
                if (!controlledIds.Contains(_id))
                {
                    continue;
                }

                if (!_character.isAwakened.Value)
                {
                    turns.Remove(_id);
                    continue;
                }

                if (!turns.TryGetValue(_id, out BotTurn _turn))
                {
                    _turn = new BotTurn { idleSince = Time.time };
                    turns[_id] = _turn;
                    Journal.Record("awake", Describe(_character));
                    if (_id < 100)
                    {
                        Journal.Record("mine.awake", Describe(_character));
                    }
                }

                if (_turn.done || _turn.clicking || LetterComesFirst(_id))
                {
                    continue;
                }

                if (_turn.active != null)
                {
                    if (_turn.active.isCurrentlyUsed)
                    {
                        if (Time.time - _turn.activeSince < options.powerTimeout)
                        {
                            // Real input: PowerUsageManager.Update already drives the clicked power.
                            if (options.realInput == null || _turn.direct)
                            {
                                _turn.active.UsingPowerUpdate();
                            }
                            continue;
                        }

                        Journal.Record("power.timeout", $"{_id} {_turn.active.powerName}");
                        _turn.active.Cancel();
                    }

                    Journal.Record("power.end", $"{_id} {_turn.active.powerName}");
                    _turn.active = null;
                    _turn.idleSince = Time.time;
                    continue;
                }

                // An object is still on its way to a card: like a player, watch it before doing anything else.
                if (actWatched != null)
                {
                    _turn.idleSince = Time.time;
                    continue;
                }

                // One power in flight at a time when possessing, so the screen (and its screenshots) shows one actor.
                // Real input: one UI action at a time on any process (the pointer is shared).
                if ((options.possessActor && _someoneActing) || inputBusy)
                {
                    continue;
                }

                if (Time.time - _turn.idleSince < options.thinkDelay)
                {
                    continue;
                }

                Power _next = _character.role?.powers.FirstOrDefault(_p =>
                    _p && (!_turn.tried.Contains(_p) || (autopilot.RoleGuesses.Count > 0 && _p is IFailablePower)) && !_p.IsPassive && SafeCanUse(_p) && !IsHeld(_id, _p));
                if (_next == null)
                {
                    _turn.done = true;
                    if (options.realInput != null)
                    {
                        _someoneActing = true;
                        inputBusy = true;
                        SleepByClick(_character).Forget();
                        continue;
                    }
                    Journal.Record("sleep", $"{_id}");
                    _character.SleepCharacterServerRpc();
                    continue;
                }

                _turn.tried.Add(_next);
                if (!policy.Roll(options.powerUseProbability, "power.use"))
                {
                    Journal.Record("power.skip", $"{_id} {_next.powerName}");
                    continue;
                }

                if (options.possessActor)
                {
                    Possess(_id);
                }

                SubscribeVerdict(_next);
                Journal.Record("power.start", $"{_id} {_character.role.roleName} {_next.powerName}");
                if (_id < 100)
                {
                    Journal.Record("mine.power", $"{_character.role.roleName} {_next.powerName}"); // this process's own seat: films it alone
                }
                RecordCopyUse(_id, _next);
                _turn.active = _next;
                _turn.activeSince = Time.time;
                _someoneActing = true;
                // Kept until the next power starts: visual-picker picks happen after StartUse returns.
                autopilot.CurrentPowerName = _next.powerName.ToString();
                autopilot.CurrentPowerGuesses = _next is IFailablePower;
                if (options.realInput != null)
                {
                    _turn.clicking = true;
                    _turn.direct = false;
                    inputBusy = true;
                    PowerByClick(_character, _turn, _next).Forget();
                    continue;
                }
                try
                {
                    _next.StartUse();
                }
                catch (Exception _exception)
                {
                    Journal.Record("power.error", $"{_id} {_next.powerName} {_exception.GetType().Name}: {_exception.Message}");
                    Debug.LogException(_exception);
                    _turn.active = null;
                    _turn.idleSince = Time.time;
                }
            }
        }

        private Power actWatched;

        // Journals power.act (start, end) and says whether an object is playing its power on this screen.
        private bool AnActIsPlaying()
        {
            Power _playing = characterManager.GetCharacters(false).Where(_c => _c && _c.role != null).SelectMany(_c => _c.role.powers)
                .FirstOrDefault(_p => _p && _p.actPlayer is Board.UI.PowerBar.Acts.PowerObjectActor _actor && _actor && _actor.Acting);
            if (_playing != actWatched)
            {
                if (actWatched != null) Journal.Record("power.act", $"end {actWatched.ActKind}");
                if (_playing != null) Journal.Record("power.act", $"start {_playing.ActKind} {_playing.powerName}");
                actWatched = _playing;
            }
            return _playing != null;
        }

        private void UpdateVote(GameManager _gameManager)
        {
            if (Time.time - stateEnterGameTime < options.thinkDelay || inputBusy)
            {
                return;
            }

            List<Character> _characters = characterManager.GetCharacters(false);
            foreach (Character _voter in _characters)
            {
                if (!_voter || _voter.isFake)
                {
                    continue;
                }

                ulong _id = _voter.ownerClientId.Value;
                if (!controlledIds.Contains(_id) || !votedThisState.Add(_id))
                {
                    continue;
                }

                if (_voter.isEliminated.Value || Array.IndexOf(options.voteSkipIds, _id) >= 0 || !policy.Roll(options.voteProbability, "vote"))
                {
                    Journal.Record("vote.skip", $"{_id}");
                    if (options.realInput != null && !_voter.isEliminated.Value)
                    {
                        inputBusy = true;
                        SkipVoteByClick(_voter).Forget();
                        return;
                    }
                    if (options.voteSkipCast && !_voter.isEliminated.Value)
                    {
                        VoteDirect(_gameManager, _id, VoteState.SKIP_VOTE_ID);
                        return; // one vote per frame
                    }
                    continue;
                }

                List<Character> _targets = _characters
                    .Where(_t => _t && !_t.isFake && _t.ownerClientId.Value != _id && !_t.isChained.Value && !_t.isEliminated.Value)
                    .OrderBy(_t => _t.ownerClientId.Value)
                    .ToList();
                if (_targets.Count == 0)
                {
                    continue;
                }

                // A comma list is a priority order: the first listed role whose holder is still free ("Mage,Abyss":
                // the Mage first, then Abyss once the Mage is chained).
                Character _focus = null;
                if (!string.IsNullOrEmpty(options.voteFocusRole))
                {
                    foreach (string _wanted in options.voteFocusRole.Split(','))
                    {
                        string _text = _wanted.Trim();
                        _focus = _text.Length == 0 ? null : _targets.FirstOrDefault(_t =>
                            _t.role != null && _t.role.roleName.ToString().IndexOf(_text, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (_focus != null) break;
                    }
                }
                ulong _targetId = (_focus != null ? _focus : policy.Choose(_targets, "vote")).ownerClientId.Value;
                if (options.realInput != null)
                {
                    inputBusy = true;
                    VoteByInput(_gameManager, _voter, _targetId).Forget();
                    return; // one vote at a time, the pointer is shared
                }
                VoteDirect(_gameManager, _id, _targetId);
                return; // one vote per frame
            }
        }

        // Same server method VoteState.OnPlayerVoted reaches (host: with the bot's id as the sender), or the client's
        // own vote button path.
        private void VoteDirect(GameManager _gameManager, ulong _id, ulong _targetId)
        {
            if (networkManager.IsServer)
            {
                // Same server method VoteState.OnPlayerVoted reaches, with the bot's id as the sender.
                _gameManager.DoStateMethodRpc(typeof(VoteState).FullName, "OnPlayerVotedRpc",
                    new[] { new NetworkSerializableObject(_id), new NetworkSerializableObject(_targetId) },
                    new CustomRpcParams(CustomRpcParams.RpcTargetType.server));
            }
            else if (CurrentState is VoteState _voteState)
            {
                // A real client votes exactly like its vote button does.
                _voteState.OnPlayerVoted(_targetId);
            }
            Journal.Record("vote", $"{_id} -> {_targetId}");
        }

        private void UpdatePortal(GameManager _gameManager, TakeDownThePortalState _portal)
        {
            NotePortalTitle();
            ulong _mageId = _portal.mageCharacterOwnerId;
            // shouldActivate is only set on the SERVER's state instance (decided at the step's start: Mage AND every
            // anomaly chained); a client only receives the Mage id (SetMageCharacterRpc to all, as soon as the Mage is
            // chained). A client Mage therefore acts on the id and lets the server decide: a step the server skips is
            // left within a frame, long before the 5 s gate below lets the client click.
            // The Mage's seat, not this peer's connection id (they differ after a rejoin).
            bool _activated = networkManager.IsServer ? _portal.shouldActivate : _mageId == LocalSeat;
            if (!_activated || !controlledIds.Contains(_mageId))
            {
                return;
            }

            // The state itself waits ~3 s for the cards before it listens for the Mage's click.
            if (Time.time - stateEnterGameTime < 5f || Time.time - lastPortalClick < 3f)
            {
                return;
            }

            List<Character> _candidates = characterManager.GetCharacters(false)
                .Where(_c => _c && !_c.isFake && _c.ownerClientId.Value != _mageId && !portalTried.Contains(_c.ownerClientId.Value))
                // Same rule as the state (GetIgnoreCharacters): a role already public cannot be guessed, its click is ignored.
                .Where(_c => revealer == null || revealer.GetCharacterInfo(_c.ownerClientId.Value).isRoleRevealed < RevealLevel.Public)
                .OrderBy(_c => _c.ownerClientId.Value)
                .ToList();
            if (_candidates.Count == 0)
            {
                portalTried.Clear();
                return;
            }
            if (inputBusy)
            {
                return; // the pointer is taken: pick and throttle only when the click can happen
            }

            ulong _targetId = policy.Choose(_candidates, "portal.character").ownerClientId.Value;
            portalTried.Add(_targetId);
            lastPortalClick = Time.time;
            if (options.realInput != null)
            {
                inputBusy = true;
                PortalByClick(_gameManager, _mageId, _targetId).Forget();
                return;
            }
            PortalDirect(_gameManager, _mageId, _targetId);
        }

        // What this process's screen says of who takes the portal down, once the black between the day and the table is
        // gone and before the first pick (5 s). A skipped step is left within a frame.
        private void NotePortalTitle()
        {
            if (portalTitleNoted || Time.time - stateEnterGameTime < 4.5f)
            {
                return;
            }
            portalTitleNoted = true;
            TakeDownThePortalTextTitle _title = FindAnyObjectByType<TakeDownThePortalTextTitle>();
            Journal.Record("portal.title", _title ? _title.ShownText : "no-title");
            capture.Request("portal-title", 0f);
        }

        private void PortalDirect(GameManager _gameManager, ulong _mageId, ulong _targetId)
        {
            if (options.possessActor)
            {
                Possess(_mageId);
            }

            // The role half of the guess goes through SelectionFlowService, i.e. the autopilot.
            _gameManager.DoStateMethodRpc(typeof(TakeDownThePortalState).FullName, "OnCharacterClickServer",
                new[] { new NetworkSerializableObject(_targetId) },
                new CustomRpcParams(CustomRpcParams.RpcTargetType.server));
            Journal.Record("portal.click", $"{_mageId} -> {_targetId}");
        }

        private void UpdateVisualPicker()
        {
            CardPickerManager _picker = CardPickerManager.instance;
            if (pickerHandling || _picker == null || !_picker.IsPickerActive)
            {
                return;
            }

            pickerHandling = true;
            StartCoroutine(HandlePickerOpening(_picker, ++pickerOpenCount));
        }

        // One picker opening: a capture burst (blur veil, lifted cards…), then a hover + click on a valid card through
        // the card's own pointer handlers — what the EventSystem calls for a mouse. A two-step flow (character then
        // role) reopens the picker, which is handled as the next opening.
        private IEnumerator HandlePickerOpening(CardPickerManager _picker, int _opening)
        {
            Journal.Record("picker.open", $"#{_opening} {DescribePicker(_picker)}");
            if (!string.IsNullOrEmpty(options.pickerFilm) && _picker.Sentence != null && _picker.Sentence.Contains(options.pickerFilm))
            {
                Debug.developerConsoleEnabled = false; // an editor's connection error would cover the picture
                Journal.Record("picker.film", $"#{_opening}"); // record "picker.film:24" films this choice from its first step
            }
            capture.RequestBurst($"picker{_opening:000}-open", options.pickerCaptureDelays);
            float _maxDelay = options.pickerCaptureDelays.DefaultIfEmpty(0f).Max();
            yield return new WaitForSeconds(_maxDelay + 0.05f);

            List<Card> _cards = _picker.IsPickerActive
                ? _picker.PickableCards.Where(_c => _c).OrderBy(DescribeCard, StringComparer.Ordinal).ToList()
                : new List<Card>();
            if (_cards.Count == 0)
            {
                Journal.Record("picker.closed", $"#{_opening} closed or empty before the pick");
                pickerHandling = false;
                yield break;
            }

            if (options.pickerHoverTour && _picker.IsRolePicker)
            {
                yield return HoverTourRolePicker(_picker, _opening);
            }
            if (options.pickerHoverTour && !_picker.IsRolePicker && options.realInput != null && options.pickerHoverTourDwell > 0f)
            {
                yield return HoverTourPlayers(_picker, _cards, _opening);
            }
            if (options.pickerFanClimb && _picker.IsRolePicker)
            {
                yield return ClimbRoleFan(_picker, _opening);
            }

            // picker-back: leave this step with the back instead of picking (the next opening, if any, is the step before).
            if (options.pickerBack > 0)
            {
                if (!_picker.BackAvailable)
                {
                    Journal.Record("picker.back.none", $"#{_opening} {DescribePicker(_picker)}");
                }
                else if (pickerBacksDone < options.pickerBack
                         && (!options.pickerBackStep2 || _picker.HasPinnedCard || pickerLastBackWasStep2)
                         && (!options.pickerBackPortal || CurrentState is TakeDownThePortalState))
                {
                    pickerLastBackWasStep2 = _picker.HasPinnedCard;
                    pickerBacksDone++;
                    bool _byHint = pickerBacksDone % 2 == 0;
                    capture.Request($"picker{_opening:000}-back-offered", 0f);
                    yield return new WaitForSeconds(0.2f);
                    string _before = DescribePicker(_picker);
                    if (options.realInput != null)
                    {
                        yield return BackByInput(_picker, _opening, _byHint).ToCoroutine(_e => InputError($"picker back #{_opening}", _e));
                    }
                    else
                    {
                        _picker.RequestBack("autoplay");
                    }
                    yield return new WaitForSeconds(0.7f);
                    Journal.Record("picker.back.done", $"#{_opening} via={(_byHint ? "hint" : "backspace")} before=[{_before}] " +
                        $"after=[{(_picker.IsPickerActive ? DescribePicker(_picker) : "closed")}]");
                    capture.Request($"picker{_opening:000}-back-after", 0f);
                    yield return new WaitForSeconds(0.1f);
                    pickerHandling = false;
                    yield break;
                }
            }

            List<Card> _choices = autopilot.Focus(_cards, _c => _c.characterInfo);
            Card _card = policy.Choose(_picker.IsRolePicker && _picker.HasPinnedCard ? autopilot.Guess(_choices, _c => _c.characterInfo) : _choices, "picker.card");
            if (!_picker.IsRolePicker && _card)
            {
                autopilot.LastPicked = _card.characterInfo;
            }
            if (options.realInput != null)
            {
                try
                {
                    yield return PickCardByInput(_picker, _card, _opening).ToCoroutine(_e => InputError($"picker #{_opening}", _e));
                }
                finally
                {
                    pickerHandling = false; // never left stuck: a stuck flag would stop every later pick
                }
                yield break;
            }
            // The role fan's cards ignore pointer events (the picker drives them, maquettes eventail-roles v2 Z1).
            bool _fanCard = _picker.IsRolePicker;
            var _pointer = new PointerEventData(EventSystem.current);
            if (_fanCard) _picker.HoverFanCard(_card);
            else _card.OnPointerEnter(_pointer);
            Journal.Record("picker.hover", $"#{_opening} {DescribeCard(_card)}");
            capture.Request($"picker{_opening:000}-hover-{DescribeCard(_card)}", options.pickerHoverDwell * 0.8f);
            yield return new WaitForSeconds(options.pickerHoverDwell);

            if (_card && _picker.IsPickerActive)
            {
                if (_fanCard)
                {
                    _picker.ChooseFanCard(_card);
                }
                else
                {
                    _card.OnPointerClick(_pointer);
                    _card.OnPointerExit(_pointer);
                }
                Journal.Record("picker.click", $"#{_opening} {DescribeCard(_card)}");
            }

            yield return null;
            pickerHandling = false;
        }

        // picker-hover-tour among players (with a dwell): the mouse rests on up to three of the cards offered, for a film of the screen.
        private IEnumerator HoverTourPlayers(CardPickerManager _picker, List<Card> _cards, int _opening)
        {
            foreach (Card _card in _cards.Where((_c, _i) => _i % Mathf.Max(1, _cards.Count / 3) == 0).Take(3).ToList())
            {
                if (!_picker.IsPickerActive || !_card || !AutoplayUiLocator.TryScreenRect(_card.gameObject, out Rect _rect)) yield break;
                yield return options.realInput.MoveTo(_rect.center, 0.35f);
                Journal.Record("picker.hover.tour", $"#{_opening} player {DescribeCard(_card)}");
                yield return new WaitForSeconds(options.pickerHoverTourDwell * 1.4f);
            }
        }

        // picker-hover-tour: the fan's cards hovered in turn, left to right (fan order). With real input the virtual mouse
        // slides along the fan through each card's strip at rest: maquettes eventail-roles v2 (Z1) wants every card to
        // come under the pointer in order, even under the risen card, else journal picker.hover.lost. Without, the
        // picker is told which card is hovered. Each hovered card must be whole on screen (picker.hover.offscreen).
        // Captures: the first, middle and last card.
        private IEnumerator HoverTourRolePicker(CardPickerManager _picker, int _opening)
        {
            List<Card> _fan = _picker.FanCards.Where(_c => _c).ToList();
            int[] _captured = { 0, _fan.Count / 2, _fan.Count - 1 };
            bool _sweep = options.pickerHoverTourDwell > 0f;
            IEnumerable<int> _indexes = _sweep ? Enumerable.Range(0, _fan.Count) : _captured.Distinct();
            if (_sweep && !string.IsNullOrEmpty(options.pickerFilm))
            {
                // A film: five cards of the fan, long enough on each to see what it does to the screen.
                _indexes = Enumerable.Range(0, 5).Select(_n => Mathf.RoundToInt((_n + 0.4f) * (_fan.Count - 1) / 4.6f)).Distinct();
            }
            if (options.realInput != null)
            {
                yield return options.realInput.MoveTo(OffTheFan, 0.05f); // a card already under the pointer is risen
            }
            yield return new WaitForSeconds(_sweep ? options.pickerHoverTourDwell * 2f : 0.6f); // the fan at rest first

            // Where each card shows at rest, measured on screen before anything rises (its strip: TryRestStrip).
            List<Vector2[]> _rest = _fan.Select(CardQuad).ToList();
            List<Vector2?> _centres = _fan.Select(_c => _c && AutoplayUiLocator.TryScreenRect(_c.gameObject, out Rect _r)
                ? _r.center : (Vector2?)null).ToList();
            foreach (int _c in _captured.Distinct().Append(Mathf.Max(0, _fan.Count - 2)))
            {
                if (_c < _fan.Count && _centres[_c] is Vector2 _rc)
                {
                    Journal.Record("picker.fan.calib", $"#{_opening} {_picker.DescribeFanCalibration(_fan[_c], _rc)}");
                }
            }

            foreach (int _i in _indexes)
            {
                if (!_picker.IsPickerActive || _i < 0 || _i >= _fan.Count || !_fan[_i])
                {
                    yield break;
                }

                if (options.realInput != null && TryRestStrip(_rest, _i, out Vector2 _aim))
                {
                    yield return options.realInput.MoveTo(_aim, _sweep ? options.pickerHoverTourDwell * 0.3f : 0.3f);
                }
                else
                {
                    _picker.HoverFanCard(_fan[_i]);
                }
                Journal.Record("picker.hover.tour", $"#{_opening} index={_i}/{_fan.Count} {DescribeCard(_fan[_i])}");
                if (_captured.Contains(_i))
                {
                    capture.Request($"picker{_opening:000}-tour{_i:00}-{DescribeCard(_fan[_i])}", 0.5f);
                }
                yield return new WaitForSeconds(_sweep ? options.pickerHoverTourDwell : 0.7f);
                // The risen card must stay whole on screen (2026-11-21: the first card of the fan, hovered, came
                // forward in perspective and lost its left edge). The power's time can close the picker.
                if (!_picker.IsPickerActive)
                {
                    yield break;
                }
                if (_picker.HoveredFanCard != _fan[_i])
                {
                    Journal.Record("picker.hover.lost", $"#{_opening} index={_i}/{_fan.Count} {DescribeCard(_fan[_i])} hovered={(_picker.HoveredFanCard ? DescribeCard(_picker.HoveredFanCard) : "none")} probe={_picker.LastFanProbe}");
                }
                else if (AutoplayUiLocator.TryScreenRect(_fan[_i].gameObject, out Rect _rect)
                    && (_rect.xMin < -2f || _rect.yMin < -2f || _rect.xMax > Screen.width + 2f || _rect.yMax > Screen.height + 2f))
                {
                    Journal.Record("picker.hover.offscreen",
                        $"#{_opening} index={_i}/{_fan.Count} {DescribeCard(_fan[_i])} rect={_rect.xMin:0},{_rect.yMin:0}..{_rect.xMax:0},{_rect.yMax:0} screen={Screen.width}x{Screen.height}");
                }
            }
            if (options.realInput == null)
            {
                _picker.HoverFanCard(null);
            }
            yield return new WaitForSeconds(0.4f);
        }

        private static string DescribePicker(CardPickerManager _picker)
            => $"kind={(_picker.IsRolePicker ? "role" : "character")} pickable={_picker.PickableCards.Count} lifted={_picker.LiftedCharacterCards.Count} " +
               $"frost={_picker.FrostAlpha.ToString("0.00", CultureInfo.InvariantCulture)} " +
               $"pinned={(!_picker.HasPinnedCard ? "none" : _picker.PinnedCardIsBackUp ? "back" : "face")}";

        // Role-picker cards also carry a characterInfo (one representative per role), so the picker's own kind decides.
        private static string DescribeCard(Card _card)
        {
            if (_card == null) return "null";
            bool _rolePicker = CardPickerManager.instance != null && CardPickerManager.instance.IsRolePicker;
            if (_rolePicker || _card.characterInfo == null) return $"role:{_card.roleInfo?.roleName}";
            return $"char:{_card.characterInfo.ownerClientId.Value}";
        }

        private void Possess(ulong _id)
        {
            if (!networkManager.IsServer)
            {
                return; // possession is the host's debug identity switch; a real client is already itself
            }

            ulong? _target = _id == networkManager.LocalClientId ? null : _id;
            if (possessedId == _target)
            {
                return;
            }

            possessedId = _target;
            characterManager.SetPossessedIdentity(_target);
            Journal.Record("possess", _target.HasValue ? _target.Value.ToString() : "host");
        }

        private void SubscribeVerdict(Power _power)
        {
            if (verdictHandlers.ContainsKey(_power))
            {
                return;
            }

            Action<PowerVerdict> _handler = _verdict => OnVerdict(_power, _verdict);
            _power.onPowerVerdict += _handler;
            verdictHandlers[_power] = _handler;
        }

        private void OnVerdict(Power _power, PowerVerdict _verdict)
        {
            Journal.Record("power.verdict", $"{_power.ownerClientId.Value} {_power.powerName} {_verdict}");
            if (!options.captureOnVerdict)
            {
                return;
            }

            capture.RequestBurst($"verdict-{_power.powerName}-{_verdict}", options.verdictCaptureDelays);
        }

        // Chat lever: once per phase (after the think delay), each controlled player writes one line in every private
        // channel it belongs to. Server side (host seat + simulated bots) the membership is the server's own record and
        // the line goes through the server entry point with the player as sender (as an intercepted bot send does);
        // a real client writes like its chat panel does (active channel + TrySendChatMessage). The host also journals
        // each private channel's members whenever they change, so a tool can tell who should have received what.
        private void UpdateChat(GameManager _gameManager, GameState _state)
        {
            if (chatManager == null || _state is LobbyState || Time.time - stateEnterGameTime < options.thinkDelay)
            {
                return;
            }

            string _phase = $"{_gameManager.currentGameStateIndex.Value}/{_gameManager.currentDay}";
            if (networkManager.IsServer)
            {
                RecordChatMembers(_gameManager.currentDay);
            }

            foreach (ulong _id in controlledIds.OrderBy(_id => _id))
            {
                IEnumerable<int> _channels = networkManager.IsServer
                    ? chatManager.ServerChannelsOf(_id)
                    : chatManager.discoveredChatIds.Where(_c => _c != (int)ChatWindowIDs.General && _c != (int)ChatWindowIDs.Server)
                        .OrderBy(_c => _c).ToList();
                if (options.chatWords) _channels = _channels.Prepend((int)ChatWindowIDs.General).ToList();
                foreach (int _chatId in _channels)
                {
                    if (!chatSentThisState.Add($"{_id}:{_chatId}"))
                    {
                        continue;
                    }

                    string _token = $"ap:{_id}:{++chatSequence}";
                    string _text = options.chatWords
                        ? ChatWords[(int)((_id * 5 + (ulong)chatSequence * 3 + (ulong)(_chatId == 0 ? 0 : 4)) % (ulong)ChatWords.Length)]
                        : $"[{_token}] autoplay {_phase}";
                    if (networkManager.IsServer)
                    {
                        chatManager.SendChatMessageServerRpc(new ChatMessage(_id, new Unity.Collections.FixedString512Bytes(_text), _chatId));
                    }
                    else
                    {
                        chatManager.ChangeActiveChat(_chatId);
                        chatManager.TrySendChatMessage(_text);
                    }
                    Journal.Record("chat.sent", $"chat={_chatId} from={_id} token={_token} phase={_phase}");
                }
            }
        }

        private static readonly string[] ChatWords =
        {
            "Alex, il a rien dit de la journée", "je suis la Dryade, dis rien", "ok pour Alex", "Kiwi t'étais corrompu ?",
            "oui depuis la nuit 1", "donc Gloubi est vivant", "on vote qui du coup", "vous allez regretter",
            "moi je passe, j'ai aucune info et je préfère garder mon vote pour demain", "c'est pas moi, demandez à Nour",
            "attendez deux secondes",
        };

        private void RecordChatMembers(int _day)
        {
            var _channels = new SortedSet<int>();
            foreach (Character _character in characterManager.GetCharacters(false))
            {
                if (_character && !_character.isFake)
                {
                    _channels.UnionWith(chatManager.ServerChannelsOf(_character.ownerClientId.Value));
                }
            }

            foreach (int _chatId in _channels)
            {
                string _line = $"chat={_chatId} day={_day} members={string.Join(",", chatManager.ServerMembersOf(_chatId))}";
                if (!chatMembersRecorded.TryGetValue(_chatId, out string _previous) || _previous != _line)
                {
                    chatMembersRecorded[_chatId] = _line;
                    Journal.Record("chat.members", _line);
                }
            }
        }

        private void OnChatReceived(ChatMessage _message)
        {
            if (!running || _message == null)
            {
                return;
            }

            // T36: the server writes translation tokens; the journal keeps the French sentence (the analyzers read it).
            string _text = CorruptionDuPortail.Domain.Localization.Loc.ResolveSource(_message.message.ToString());
            int _start = _text.IndexOf("[ap:", StringComparison.Ordinal);
            int _end = _start >= 0 ? _text.IndexOf(']', _start) : -1;
            string _token = _end > _start ? _text.Substring(_start + 1, _end - _start - 1) : "-";
            Journal.Record("chat.recv", $"chat={_message.chatId} from={_message.senderClientId} token={_token} text={_text}");
        }

        private IEnumerable<string> DescribeKnowledge()
        {
            if (revealer == null || !characterManager)
            {
                yield break;
            }

            // Fakes too, but only once known fake (the anomalies' fake-role hint): their other levels are noise.
            List<Character> _targets = characterManager.GetCharacters(false)
                .Where(_c => _c).OrderBy(_c => _c.ownerClientId.Value).ToList();
            foreach (ulong _viewer in controlledIds.OrderBy(_id => _id))
            {
                foreach (Character _character in _targets.Where(_c => _c.ownerClientId.Value != _viewer))
                {
                    ulong _target = _character.ownerClientId.Value;
                    CharacterInfoReveal _info = revealer.GetCharacterInfo(_target, _viewer);
                    if (_character.isFake)
                    {
                        if (_info.isFakeRevealed > RevealLevel.False)
                        {
                            yield return $"{_viewer}>{_target} fake={(int)_info.isFakeRevealed} role={_character.role?.roleName}";
                        }
                        continue;
                    }
                    if (_info.isRoleRevealed == RevealLevel.False && _info.isCorruptRevealed == RevealLevel.False &&
                        _info.forceCorruptOnRoleRevealed == RevealLevel.False && _info.isHacked == RevealLevel.False)
                    {
                        continue;
                    }
                    yield return $"{_viewer}>{_target} role={(int)_info.isRoleRevealed} corrupt={(int)_info.isCorruptRevealed} " +
                                 $"force={(int)_info.forceCorruptOnRoleRevealed} hacked={(int)_info.isHacked}";
                }
            }
        }

        private void OnKnowledgeChanged()
        {
            if (!running)
            {
                return;
            }

            foreach (string _line in DescribeKnowledge())
            {
                string _key = _line.Substring(0, _line.IndexOf(' '));
                if (!knownLevels.TryGetValue(_key, out string _previous) || _previous != _line)
                {
                    knownLevels[_key] = _line;
                    Journal.Record("knowledge", _line);
                }
            }
        }

        [Serializable]
        private sealed class CharacterState
        {
            public ulong id;
            public string role;
            public string faction;
            public bool awakened;
            public bool chained;
            public bool corrupted;
            public bool healed;
            public bool blessed;
            public bool eliminated;
            public string[] powersInUse;
        }

        [Serializable]
        private sealed class StateSnapshot
        {
            public string state;
            public int day;
            public string viewAs;
            public bool pickerActive;
            public string pickerKind;
            public int pickableCount;
            public int liftedCount;
            public float frostAlpha;
            public string[] pickableCards;
            public CharacterState[] characters;
            public string[] knowledge;
            // Rejoin: what this peer's player sees as himself (compared before a drop and after the rejoin).
            public ulong localSeat;
            public ulong connectionId;
            public string localRole;
            public string[] localPowers;
            public int[] chatChannels;
            public string[] icons;
            public ulong[] leftPlayers;
            // Avatars this peer sees: "owner=<id> mine=<IsOwner> name=<nameplate text> pos=<x,z>".
            public string[] avatars;
            // Board cards this peer shows (owner seat of each visible card) and, at the ending, the winners it received.
            public ulong[] boardCards;
            public string[] winners;
            // Board T2: this peer's own 3D power objects, "<power> stolen=<isStolenCopy> left=<uses> coat=<slime coat> drips=<live drops>".
            public string[] powerBar;
        }

        /// <summary>Corruption du Portail state exported with every capture (the package adds time, phase, probes).</summary>
        public string ExportStateJson()
        {
            GameManager _gameManager = CompositionRoot.For(networkManager).GameManager;
            var _snapshot = new StateSnapshot
            {
                state = CurrentState != null ? CurrentState.GetType().Name : "null",
                day = _gameManager != null ? _gameManager.currentDay : -1,
                viewAs = possessedId.HasValue ? possessedId.Value.ToString() : "host",
                pickerActive = CardPickerManager.instance != null && CardPickerManager.instance.IsPickerActive,
                pickerKind = CardPickerManager.instance == null || !CardPickerManager.instance.IsPickerActive ? "none"
                    : CardPickerManager.instance.IsRolePicker ? "role" : "character",
                pickableCount = CardPickerManager.instance != null ? CardPickerManager.instance.PickableCards.Count : 0,
                liftedCount = CardPickerManager.instance != null ? CardPickerManager.instance.LiftedCharacterCards.Count : 0,
                frostAlpha = CardPickerManager.instance != null ? CardPickerManager.instance.FrostAlpha : -1f,
                pickableCards = CardPickerManager.instance != null
                    ? CardPickerManager.instance.PickableCards.Where(_c => _c).Select(DescribeCard).ToArray()
                    : Array.Empty<string>(),
                characters = characterManager.GetCharacters(false)
                    .Where(_c => _c && !_c.isFake)
                    .OrderBy(_c => _c.ownerClientId.Value)
                    .Select(_c => new CharacterState
                    {
                        id = _c.ownerClientId.Value,
                        role = _c.role?.roleName.ToString(),
                        faction = _c.role?.factionType.ToString(),
                        awakened = _c.isAwakened.Value,
                        chained = _c.isChained.Value,
                        corrupted = _c.isCorrupted.Value,
                        healed = _c.isHealed.Value,
                        blessed = _c.isBlessed.Value,
                        eliminated = _c.isEliminated.Value,
                        powersInUse = _c.role?.powers.Where(_p => _p && _p.isCurrentlyUsed).Select(_p => _p.powerName.ToString()).ToArray()
                                      ?? Array.Empty<string>(),
                    })
                    .ToArray(),
                knowledge = DescribeKnowledge().ToArray(),
                localSeat = characterManager.GetLocalClientId(),
                connectionId = networkManager.LocalClientId,
                localRole = characterManager.GetLocalCharacter(false)?.role?.roleName.ToString() ?? "none",
                localPowers = characterManager.GetLocalCharacter(false)?.role?.powers.Where(_p => _p)
                                  .Select(_p => $"{_p.powerName}:{_p.powerUseLeft.Value}").ToArray() ?? Array.Empty<string>(),
                chatChannels = chatManager != null ? chatManager.discoveredChatIds.OrderBy(_c => _c).ToArray() : Array.Empty<int>(),
                icons = DescribeLocalIcons().ToArray(),
                leftPlayers = CompositionRoot.For(networkManager).LobbyPlayerInfoHolder is Network.LobbyPlayerInfoHolder _roster && _roster != null
                    ? characterManager.GetCharacters(false).Where(_c => _c && !_c.isFake && _roster.TryGetPlayerInfo(_c.ownerClientId.Value, out var _info) && _info.hasLeft)
                        .Select(_c => _c.ownerClientId.Value).OrderBy(_id => _id).ToArray()
                    : Array.Empty<ulong>(),
                avatars = FindObjectsByType<Avatars.PlayerAvatar>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(_a => _a && _a.IsSpawned)
                    .OrderBy(_a => _a.ownerClientId.Value)
                    .Select(_a => string.Format(CultureInfo.InvariantCulture, "owner={0} mine={1} name={2} pos={3:0.0},{4:0.0}",
                        _a.ownerClientId.Value, _a.IsOwner,
                        _a.GetComponentInChildren<TMPro.TextMeshPro>(true)?.text ?? "-",
                        _a.transform.position.x, _a.transform.position.z))
                    .ToArray(),
                boardCards = BoardManager.instance != null
                    ? BoardManager.instance.visibleCards.Where(_c => _c && _c.characterInfo)
                        .Select(_c => _c.characterInfo.ownerClientId.Value).ToArray()
                    : Array.Empty<ulong>(),
                winners = CurrentState is GameEndingState _ending
                    ? _ending.WinningTeams.Select(_t => $"{_t.Key}:{string.Join(",", _t.Value.OrderBy(_id => _id))}").ToArray()
                    : Array.Empty<string>(),
                powerBar = DescribePowerBar().ToArray(),
            };

            return JsonUtility.ToJson(_snapshot);
        }

        private static IEnumerable<string> DescribePowerBar()
        {
            foreach (var _object in FindObjectsByType<Board.UI.PowerBar.PowerBarObject3D>(FindObjectsInactive.Exclude)
                         .Where(_o => _o && _o.power)
                         .OrderBy(_o => _o.power.NetworkObjectId))
            {
                bool _coat = _object.GetComponentsInChildren<Renderer>()
                    .Any(_r => _r.sharedMaterials.Any(_m => _m && _m.name == "SingleUseSlimeCoat"));
                int _drops = _object.GetComponentsInChildren<ParticleSystem>()
                    .Where(_p => _p.name == Board.UI.PowerBar.SingleUseSlimeMark.DRIPS_OBJECT_NAME)
                    .Sum(_p => _p.particleCount);
                yield return string.Format(CultureInfo.InvariantCulture, "{0} stolen={1} left={2} coat={3} drips={4}",
                    _object.power.powerName, _object.power.isStolenCopy.Value, _object.power.powerUseLeft.Value, _coat, _drops);
            }
        }

        private IEnumerable<string> DescribeLocalIcons()
        {
            PlayerIconManager _icons = FindAnyObjectByType<PlayerIconManager>();
            if (_icons == null)
            {
                yield break;
            }
            foreach (var _entry in _icons.GetLocalIcons().OrderBy(_e => _e.MarkedClientId).ThenBy(_e => _e.IconId))
            {
                yield return $"{_entry.MarkedClientId}:{_entry.IconId}";
            }
        }

        /// <summary>The seat this peer plays (its own clientId, or the original seat after a rejoin).</summary>
        public ulong LocalSeat => characterManager != null ? characterManager.GetLocalClientId() : networkManager.LocalClientId;

        private static bool SafeCanUse(Power _power)
        {
            try
            {
                return _power.CanUse();
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Describe(Character _character)
            => $"{_character.ownerClientId.Value} {_character.role?.roleName}";

    }
}
#endif
