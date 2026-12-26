#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using Avatars;
using ChatSystem;
using Cysharp.Threading.Tasks;
using Extensions;
using GameLogic;
using GameLogic.GameStates;
using Smartphone;
using TMPro;
using TooltipSystem;
using UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Autoplay
{
    /// <summary>
    /// Real-input "tour" (<c>-autoplay-real-input-tour</c>): once per game on each process (at night, while none of its
    /// seats is awake), the seat with a screen goes
    /// through the in-game interfaces a player uses besides powers and votes, by mouse and keyboard only: a tooltip
    /// (hover), the pause menu (button, audio slider, close), the tablet (Tab, an arrow swipe, the chat app: channel tab
    /// and input field, Tab again), and at the vote recap the emote wheel (hold T, turn, release). Each step journals
    /// <c>tour.&lt;step&gt; ok|miss</c> next to the usual <c>input.click</c> / <c>input.miss</c>.
    /// Not covered (known gaps): typing / sending in the chat (TMP_InputField reads IMGUI events, send needs a legacy
    /// Return), the notes ribbon (not placed in any scene).
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private bool tourDone;
        // Sections of the night tour already done (tooltip, pause, tablet): a tour cut short by a seat waking up resumes
        // at the next idle moment from the first section not done, instead of never reaching the tablet.
        private int tourSectionsDone;
        private int tourResumes;
        private const int MaxTourResumes = 6;
        // -autoplay-tour-after-turn: this process's own seat was awake during the current phase.
        private bool controlledWokeThisState;
        private bool emoteTourDone;
        private bool dayStandDone;
        private bool pauseRecapDone;

        private void UpdateTour(GameState _state)
        {
            if (options.tourDayStand && !dayStandDone && options.realInput != null && !inputBusy && _state is VoteState _day)
            {
                dayStandDone = true;
                inputBusy = true; // at once: the bots vote within seconds and an early full vote ends the phase
                _day.voteTimer = Mathf.Max(_day.voteTimer, 90f);
                RunDayStandTour().Forget();
                return;
            }
            if (options.tourPauseRecap && !pauseRecapDone && options.realInput != null && !inputBusy && _state is AwakeningRecapState)
            {
                pauseRecapDone = true;
                inputBusy = true;
                RunPauseRecapTour().Forget();
                return;
            }
            if (UpdateFreeCameraTour(_state) || UpdateMouseSensitivityTour(_state) || UpdateMeMarkTour(_state) || UpdateImageQualityTour(_state))
            {
                return;
            }
            if (!options.realInputTour || options.realInput == null || inputBusy)
            {
                return;
            }

            // Night, while none of this process's seats is awake (a fake-role layer on the host, a sleeping seat on a
            // client): free cursor, board view, no full-screen overlay (the recap's journal covers the HUD by design).
            // The process's own seat (the host's 0, not a possessed bot): its power is what the tour must see on the board.
            if (options.tourAfterTurn && _state is AwakeningState && OwnSeatAwake())
            {
                controlledWokeThisState = true;
            }
            if (!tourDone && _state is AwakeningState && Time.time - stateEnterGameTime > options.thinkDelay
                && (options.tourTooltipOnTurn ? OwnSeatAwake() : !AnyControlledAwake())
                && (!options.tourAfterTurn || controlledWokeThisState)
                && (options.tourFromDay <= 0 || CompositionRoot.For(networkManager).GameManager is not { } _gm || _gm.currentDay >= options.tourFromDay))
            {
                tourDone = true;
                inputBusy = true;
                RunTour().Forget();
            }
            else if (!emoteTourDone && _state is VoteRecapState && CursorLocked && Time.time - stateEnterGameTime > options.thinkDelay)
            {
                emoteTourDone = true;
                inputBusy = true;
                RunEmoteTour().Forget();
            }
        }

        // A seat of this process woke up: its turn comes first (the tour holds the pointer meanwhile).
        private bool TourInterrupted()
        {
            if (!AnyControlledAwake())
            {
                return false;
            }
            if (tourResumes < MaxTourResumes)
            {
                tourResumes++;
                tourDone = false; // picked up again once no seat of this process is awake
                TourStep("paused", true, $"reason=seat-awake sectionsDone={tourSectionsDone} resume={tourResumes}");
                return true;
            }
            TourStep("aborted", false, $"reason=seat-awake sectionsDone={tourSectionsDone}");
            return true;
        }

        private bool OwnSeatAwake() => characterManager.GetCharacters(false)
            .Any(_c => _c && _c.ownerClientId.Value == networkManager.LocalClientId && _c.isAwakened.Value);

        private bool AnyControlledAwake() => characterManager.GetCharacters(false)
            .Any(_c => _c && !_c.isFake && controlledIds.Contains(_c.ownerClientId.Value) && _c.isAwakened.Value);

        private void TourStep(string _step, bool _ok, string _detail = "")
            => Journal.Record($"tour.{_step}", $"{(_ok ? "ok" : "miss")}{(string.IsNullOrEmpty(_detail) ? "" : " " + _detail)}");

        private async UniTaskVoid RunTour()
        {
            try
            {
                // The host shows its own seat (no possessed bot) for the tour: LocalSeat is the possessed one.
                await PrepareSeat(networkManager.LocalClientId);
                if (options.tourSheetWord)
                {
                    await TourSheetWord();
                    return;
                }
                if (options.tourTooltipOnTurn)
                {
                    // « Vous vous éveillez » passes over the table first.
                    await UniTask.Delay(TimeSpan.FromSeconds(4), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    await TourTooltip();
                    return;
                }
                if (options.tourRolePage)
                {
                    await TourBarRole();
                    await TourTablet();
                    return;
                }
                if (tourSectionsDone < 1)
                {
                    await TourTooltip();
                    tourSectionsDone = 1;
                    if (TourInterrupted())
                    {
                        return;
                    }
                }
                if (tourSectionsDone < 2)
                {
                    await TourPause();
                    tourSectionsDone = 2;
                    if (TourInterrupted())
                    {
                        return;
                    }
                }
                await TourTablet();
                tourSectionsDone = 3;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception _exception)
            {
                Journal.Record("tour.error", $"{_exception.GetType().Name}: {_exception.Message}");
                Debug.LogException(_exception);
            }
            finally
            {
                inputBusy = false;
            }
        }

        // -autoplay-tour-day-stand: from the chair by day, the reticle takes what lies on the small table beside it
        // (MessageStationStand): the letter says its bubble, the rule book then the tablet open and close.
        private async UniTaskVoid RunDayStandTour()
        {
            try
            {
                await PrepareSeat(LocalSeat);
                await UniTask.Delay(TimeSpan.FromSeconds(4), DelayType.Realtime, PlayerLoopTiming.Update, Cancel); // the day comes up first
                var _stand = FindAnyObjectByType<Presentation.MessageStationStand>();
                var _book = FindAnyObjectByType<UI.RoleBook.RoleBookController>();
                var _tablet = FindAnyObjectByType<SmartphoneController>();
                GameObject Thing(string _name) => _stand == null ? null : _stand.GetComponentsInChildren<HoverTooltipComponent>()
                    .FirstOrDefault(_t => _t.name == _name)?.gameObject;
                GameObject _letter = Thing("Envelope3D_Send"), _bookThing = Thing("RuleBook"), _tabletThing = Thing("Tablet");
                if (_letter == null || _bookThing == null || _tabletThing == null || _book == null || _tablet == null)
                {
                    TourStep("day-stand", false, $"stand={_stand != null} letter={_letter != null} book={_bookThing != null} tablet={_tabletThing != null}");
                    return;
                }

                bool _told = await HoverTarget(_letter, "day-letter", 0.6f) && TooltipManager.instance.IsTooltipOpenForGameObject(_letter);
                await DayStandCapture("letter");
                TourStep("day-letter", _told, $"reticle={CursorLocked}");

                await HoverTarget(_bookThing, "day-book", 0.6f);
                await DayStandCapture("book");
                bool _opened = await ClickTarget(_bookThing, "day-book-open", () => _book.IsOpen);
                TourStep("day-book-open", _opened);
                if (_opened)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(1.5f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel); // the cover swings
                    await DayStandCapture("book-open");
                    TourStep("day-book-close", await PressKeyFor(Key.Escape, "day-book-close", () => !_book.IsOpen));
                    if (_book.IsOpen) _book.Close(); // never leave it over the game
                    await UniTask.Delay(TimeSpan.FromSeconds(1), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                }

                await HoverTarget(_tabletThing, "day-tablet", 0.6f);
                await DayStandCapture("tablet");
                _opened = await ClickTarget(_tabletThing, "day-tablet-open", () => _tablet.IsOpen);
                TourStep("day-tablet-open", _opened);
                if (_opened)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(1), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    await DayStandCapture("tablet-open");
                    await TourRolePage(_tablet, "day-role-page");
                    TourStep("day-tablet-close", await PressKeyFor(Key.Tab, "day-tablet-close", () => !_tablet.IsOpen));
                    if (_tablet.IsOpen) _tablet.TryClosePanel();
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception _exception)
            {
                Journal.Record("tour.error", $"{_exception.GetType().Name}: {_exception.Message}");
                Debug.LogException(_exception);
            }
            finally
            {
                inputBusy = false;
            }
        }

        // -autoplay-tour-pause-recap (2026-12-22: « si le récapitulatif de la nuit arrive pendant qu'il est ouvert, Échap ne
        // le ferme plus »): the pause menu opened with Escape while the recap still counts the corruption, its journal then
        // arrives under the menu. The playtest report window over both still keeps its Escape; the next one closes the menu
        // and leaves the journal, which nobody can skip.
        private async UniTaskVoid RunPauseRecapTour()
        {
            PanelComponent _panel = null;
            try
            {
                _panel = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_p => _p.name == "PausePanel");
                var _journal = FindAnyObjectByType<UI.MessageJournal.MessageJournalController>();
                if (_panel == null || _journal == null)
                {
                    TourStep("pause-recap-open", false, $"panel={_panel != null} journal={_journal != null}");
                    return;
                }
                await UniTask.Delay(TimeSpan.FromSeconds(1), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                bool _opened = await PressKeyFor(Key.Escape, "pause-recap-open", () => _panel.isPanelOpen);
                TourStep("pause-recap-open", _opened && !_journal.IsOpen, $"pause={_panel.isPanelOpen} journal={_journal.IsOpen}");
                if (!_opened)
                {
                    return;
                }

                float _deadline = Time.realtimeSinceStartup + 20f;
                while (!_journal.IsOpen && Time.realtimeSinceStartup < _deadline)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
                }
                await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-pause-recap-under", 0f);
                TourStep("pause-recap-under", _journal.IsOpen && _panel.isPanelOpen, $"pause={_panel.isPanelOpen} journal={_journal.IsOpen}");
                await UniTask.Delay(TimeSpan.FromSeconds(0.2f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);

#if CDP_PLAYTEST_LOGS
                // Above the menu, the one window that keeps its Escape: it closes alone, the menu stays.
                var _report = FindAnyObjectByType<Diagnostics.Logs.BugReportWindow>();
                if (_report != null && await PressKeyFor(Key.F8, "pause-recap-report-open", () => _report.IsOpen))
                {
                    bool _reportClosed = await PressKeyFor(Key.Escape, "pause-recap-report-close", () => !_report.IsOpen);
                    await UniTask.DelayFrame(3, PlayerLoopTiming.Update, Cancel);
                    TourStep("pause-recap-report", _reportClosed && _panel.isPanelOpen, $"report={_report.IsOpen} pause={_panel.isPanelOpen}");
                }
                else
                {
                    TourStep("pause-recap-report", false, _report == null ? "reason=no-window" : "reason=not-opened");
                }
#endif

                bool _closed = await PressKeyFor(Key.Escape, "pause-recap-escape", () => !_panel.isPanelOpen);
                await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-pause-recap-escape", 0f);
                TourStep("pause-recap-escape", _closed && !_panel.isPanelOpen && _journal.IsOpen,
                    $"pause={_panel.isPanelOpen} journal={_journal.IsOpen}");
                await UniTask.Delay(TimeSpan.FromSeconds(0.2f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception _exception)
            {
                Journal.Record("tour.error", $"{_exception.GetType().Name}: {_exception.Message}");
                Debug.LogException(_exception);
            }
            finally
            {
                if (_panel && _panel.isPanelOpen)
                {
                    _panel.ClosePanel(); // never leave the pause menu over the game
                }
                inputBusy = false;
            }
        }

        private async UniTask DayStandCapture(string _what)
        {
            capture.Request($"tour-day-{_what}", 0f);
            await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
        }

        // A trigger the pointer can reach, the richest first: a power with keywords (bubble + keyword cards), then any
        // power or text with a description, then a title alone (counters).
        private static HoverTooltipComponent ReachableTooltipTrigger()
        {
            return FindObjectsByType<HoverTooltipComponent>(FindObjectsSortMode.None)
                .Where(_t => _t.isActiveAndEnabled && _t.HasContent)
                .OrderByDescending(_t => LeadsToBook(_t) ? 3 : (_t.Description ?? string.Empty).Contains("<link") ? 2 : string.IsNullOrEmpty(_t.Description) ? 0 : 1)
                .FirstOrDefault(_t => AutoplayUiLocator.Locate(_t.gameObject) is var _p && _p.found && string.IsNullOrEmpty(_p.reason));
        }

        // A bubble with a keyword the role book defines (« En chaîne », « corruption »): its card opens the book (A2).
        private static bool LeadsToBook(HoverTooltipComponent _trigger)
        {
            TooltipLinkParser _parser = TooltipManager.instance != null ? TooltipManager.instance.tooltipLinkParser : null;
            if (_parser == null) return false;
            foreach (string _id in new CorruptionDuPortail.Domain.TooltipLinkFormatter().ExtractLinkIds(_trigger.Description))
            {
                TooltipReference _reference = _parser.GetTooltipReference(_id);
                if (_reference != null && CorruptionDuPortail.Domain.RoleBookGlossary.FromTooltipKeyword(_id, _reference.sourceTitle) != null) return true;
            }
            return false;
        }

        private async UniTask TourTooltip()
        {
            if (!string.IsNullOrEmpty(options.tourTooltipTargets))
            {
                await TourNamedTooltips(options.tourTooltipTargets.Split(',').Select(_n => _n.Trim()).Where(_n => _n.Length > 0).ToArray());
                return;
            }
            // Wait (bounded) for something with a tooltip to be on screen and reachable (power bar, role cards…).
            HoverTooltipComponent _trigger = null;
            float _waitUntil = Time.realtimeSinceStartup + 6f;
            while (_trigger == null && Time.realtimeSinceStartup < _waitUntil)
            {
                _trigger = ReachableTooltipTrigger();
                if (_trigger == null)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(0.25f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                }
            }
            if (_trigger == null || TooltipManager.instance == null)
            {
                // Evidence: which triggers exist and why none is reachable (hidden HUD, off-screen, covered…).
                string _seen = string.Join(", ", FindObjectsByType<HoverTooltipComponent>(FindObjectsSortMode.None)
                    .Take(6)
                    .Select(_t => $"{AutoplayUiLocator.PathOf(_t.gameObject)}:{(_t.isActiveAndEnabled ? AutoplayUiLocator.Locate(_t.gameObject).reason ?? "ok" : "inactive")}"));
                TourStep("tooltip", false, $"reason=no-visible-trigger manager={(TooltipManager.instance != null)} " +
                                           $"locked={CursorLocked} triggers=[{_seen}]");
                return;
            }

            bool _hovered = await HoverTarget(_trigger.gameObject, "tooltip", 0f);
            // The host's power bar is rebuilt at every possession switch (the bar shows the possessed seat's powers):
            // a trigger can vanish under the pointer. Try fresh ones, bounded.
            for (int _retry = 0; _trigger == null && _retry < 5; _retry++)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(0.3f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                _trigger = ReachableTooltipTrigger();
                _hovered = _trigger != null && await HoverTarget(_trigger.gameObject, "tooltip", 0f);
            }
            if (_trigger == null)
            {
                TourStep("tooltip", false, "reason=target-destroyed");
                return;
            }
            float _deadline = Time.realtimeSinceStartup + options.clickEffectTimeout;
            while (_hovered && !TooltipManager.instance.IsTooltipOpenForGameObject(_trigger.gameObject) && Time.realtimeSinceStartup < _deadline)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
            }
            bool _open = _hovered && TooltipManager.instance.IsTooltipOpenForGameObject(_trigger.gameObject);
            TourStep("tooltip", _open, $"target={AutoplayUiLocator.PathOf(_trigger.gameObject)}");
            if (_open)
            {
                // The bubble fades in (0.12 s): shoot once it is fully there.
                capture.Request("tour-tooltip", 0.2f);
                await TourTooltipStill(_trigger);
                await TourTooltipBook();
            }
            // Leave it: back to a corner, so the tooltip closes before the next step.
            await VirtualInput.MoveTo(new Vector2(4f, Screen.height - 4f), options.pointerMoveSeconds).WithCancellation(Cancel);
        }

        // The dwell on an open bubble, the pointer still: the bubble must not move by itself, whatever its object does
        // (2026-12-26: it went up and down with the corruptors). "object" is how far the top of the object itself went
        // meanwhile: 0 says that nothing moved, so that nothing was checked. Nothing without -autoplay-tour-dwell.
        private async UniTask TourTooltipStill(HoverTooltipComponent _trigger)
        {
            if (options.tourDwellSeconds <= 0f)
            {
                return;
            }
            await UniTask.Delay(TimeSpan.FromSeconds(0.3f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel); // it slides in
            if (_trigger == null)
            {
                return; // the bar was built again under the pointer
            }
            _trigger.TryGetComponent(out Board.UI.PowerBar.PowerBarObject3D _object);
            string _what = _object != null && _object.power != null ? _object.power.GetType().Name : _trigger.name;
            Rect? _covered = null;
            float _low = float.PositiveInfinity, _high = float.NegativeInfinity;
            int _frames = 0;
            for (float _until = Time.realtimeSinceStartup + options.tourDwellSeconds; Time.realtimeSinceStartup < _until;)
            {
                await UniTask.NextFrame(PlayerLoopTiming.PostLateUpdate, Cancel);
                if (_trigger == null || TooltipManager.instance.BubblePlace is not Vector2 _place) break;
                _covered = _covered is Rect _r ? Rect.MinMaxRect(Mathf.Min(_r.xMin, _place.x), Mathf.Min(_r.yMin, _place.y),
                    Mathf.Max(_r.xMax, _place.x), Mathf.Max(_r.yMax, _place.y)) : new Rect(_place, Vector2.zero);
                _frames++;
                if (_object != null && TopOnScreen(_object.Visual) is float _top)
                {
                    _low = Mathf.Min(_low, _top);
                    _high = Mathf.Max(_high, _top);
                }
            }
            Vector2 _moved = _covered?.size ?? Vector2.zero;
            TourStep("tooltip-still", _frames > 0 && _moved.magnitude < 1f, FormattableString.Invariant(
                $"target={_what} moved={_moved.x:F1}x{_moved.y:F1}px object={Mathf.Max(0f, _high - _low):F0}px at={_covered?.center.x:F0},{_covered?.center.y:F0} frames={_frames}"));
        }

        private static float? TopOnScreen(Transform _model)
        {
            Bounds? _all = null;
            foreach (Renderer _renderer in _model != null ? _model.GetComponentsInChildren<Renderer>() : Array.Empty<Renderer>())
            {
                if (!_renderer.enabled || _renderer is ParticleSystemRenderer) continue;
                Bounds _bounds = _all ?? _renderer.bounds;
                _bounds.Encapsulate(_renderer.bounds);
                _all = _bounds;
            }
            return _all is Bounds _box && _box.TryGetScreenBounds(Camera.main, out Vector2 _size, out Vector2 _centre)
                ? _centre.y + _size.y / 2f : (float?)null;
        }

        // Maquettes livre-personnages v1, A2: a keyword card of the open bubble whose word the book defines takes a click
        // and opens the book on that word; Échap closes the book. Free cursor only (the reticle cannot reach a slip).
        private async UniTask TourTooltipBook()
        {
            UI.RoleBook.RoleBookController _book = FindAnyObjectByType<UI.RoleBook.RoleBookController>();
            TooltipBookLink _card = FindObjectsByType<TooltipBookLink>(FindObjectsSortMode.None)
                .FirstOrDefault(_l => _l.isActiveAndEnabled && _l.LeadsToWord);
            if (_book == null || _card == null || CursorLocked)
            {
                TourStep("tooltip-book", false, $"reason={(_book == null ? "no-book" : _card == null ? "no-book-word" : "cursor-locked")}");
                return;
            }
            bool _opened = await ClickTarget(_card.gameObject, "tooltip-book", () => _book.IsOpen);
            TourStep("tooltip-book", _opened, $"card={_card.name}");
            if (!_opened)
            {
                return;
            }
            capture.Request("tour-tooltip-book", 1.2f); // the cover swing and the lit word
            await UniTask.Delay(TimeSpan.FromSeconds(1.5f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            await TourDwell();
            bool _closed = await PressKeyFor(Key.Escape, "tooltip-book-close", () => !_book.IsOpen);
            TourStep("tooltip-book-close", _closed);
            if (!_closed)
            {
                _book.Close(); // never leave the book over the game (later clicks would all miss)
            }
        }

        // -autoplay-tour-tooltip-targets: each named trigger in turn, the pointer going straight from one to the next
        // (no stop in a corner: neighbouring triggers must hand the bubble over without covering each other).
        private async UniTask TourNamedTooltips(string[] _names)
        {
            // "Name*" = every trigger of that name that has something to say (every marked card), richest first.
            var _queue = new List<(string name, HoverTooltipComponent trigger)>();
            foreach (string _entry in _names)
            {
                bool _all = _entry.EndsWith("*");
                string _name = _all ? _entry.Substring(0, _entry.Length - 1) : _entry;
                // Several triggers share a name (every card is "Card(Clone)"): the richest one, as the default tour does.
                var _matches = FindObjectsByType<HoverTooltipComponent>(FindObjectsSortMode.None)
                    .Where(_t => _t.name == _name && _t.isActiveAndEnabled && _t.HasContent)
                    .OrderByDescending(_t => (_t.Description ?? string.Empty).Length)
                    .ToList();
                if (_matches.Count == 0) _queue.Add((_name, null));
                else if (_all) _queue.AddRange(_matches.Select(_t => (_name, _t)));
                else _queue.Add((_name, _matches[0]));
            }
            foreach (var (_name, _trigger) in _queue)
            {
                if (_trigger == null || TooltipManager.instance == null)
                {
                    TourStep("tooltip", false, $"reason=no-trigger name={_name}");
                    continue;
                }
                bool _hovered = await HoverTarget(_trigger.gameObject, "tooltip", 0f);
                float _deadline = Time.realtimeSinceStartup + options.clickEffectTimeout;
                while (_hovered && !TooltipManager.instance.IsTooltipOpenForGameObject(_trigger.gameObject) && Time.realtimeSinceStartup < _deadline)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
                }
                bool _open = _hovered && TooltipManager.instance.IsTooltipOpenForGameObject(_trigger.gameObject);
                TourStep("tooltip", _open, $"target={AutoplayUiLocator.PathOf(_trigger.gameObject)}");
                if (_open)
                {
                    capture.Request($"tour-tooltip-{_name}", 0.2f);
                    await TourTooltipStill(_trigger);
                }
            }
            await VirtualInput.MoveTo(new Vector2(4f, Screen.height - 4f), options.pointerMoveSeconds).WithCancellation(Cancel);
        }

        private async UniTask TourPause()
        {
            GameObject _pauseButton = GameObject.Find("PauseButton");
            PanelComponent _panel = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(_p => _p.name == "PausePanel");
            if (_panel == null)
            {
                TourStep("pause", false, "reason=no-pause-panel");
                return;
            }

            bool _opened = await ClickTarget(_pauseButton, "pause-open", () => _panel.isPanelOpen);
            TourStep("pause-open", _opened);
            if (!_opened)
            {
                return;
            }
            try
            {
                await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-pause", 0f);
                if (options.tourAudioSlider)
                {
                    await TourSlider(_panel);
                }

                // The options' menus (mockups micro v2 O1): Essais shows the trial page under the words, then Audio again.
                Transform _essais = FindInPause(_panel.transform, "TabEssais");
                GameObject _trial = FindInPause(_panel.transform, "TrialPanel")?.gameObject;
                bool _trials = await ClickTarget(_essais ? _essais.gameObject : null, "pause-options-trials",
                    () => _trial != null && _trial.activeInHierarchy);
                TourStep("pause-options-trials", _trials);
                if (_trials)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    capture.Request("tour-pause-trials", 0f);
                    await UniTask.Delay(TimeSpan.FromSeconds(0.3f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    Transform _audioTab = FindInPause(_panel.transform, "TabAudio");
                    bool _back = await ClickTarget(_audioTab ? _audioTab.gameObject : null, "pause-options-audio",
                        () => !_trial.activeInHierarchy);
                    TourStep("pause-options-audio", _back);
                }

                await TourVoicePlayers(_panel);

                Transform _exit = FindInPause(_panel.transform, "ExitButton");
                bool _closed = await ClickTarget(_exit ? _exit.gameObject : null, "pause-close", () => !_panel.isPanelOpen);
                TourStep("pause-close", _closed);

                // Escape opens and closes it too (PauseMenuInput, shown by the key hints).
                await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                await TourDwell();
                bool _escOpened = await PressKeyFor(Key.Escape, "pause-escape-open", () => _panel.isPanelOpen);
                TourStep("pause-escape-open", _escOpened);
                if (_escOpened)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    await TourDwell();
                    bool _escClosed = await PressKeyFor(Key.Escape, "pause-escape-close", () => !_panel.isPanelOpen);
                    TourStep("pause-escape-close", _escClosed);
                }

                await TourPauseBook(_pauseButton, _panel);
            }
            finally
            {
                if (_panel && _panel.isPanelOpen)
                {
                    _panel.ClosePanel(); // never leave the pause menu over the game (later clicks would all miss)
                }
            }
        }

        // Maquettes livre-personnages v1, A1: « Livre » in the pause menu opens the role book over the game; Échap closes
        // the book and must not reopen the pause menu behind it.
        private async UniTask TourPauseBook(GameObject _pauseButton, PanelComponent _panel)
        {
            UI.RoleBook.RoleBookController _book = FindAnyObjectByType<UI.RoleBook.RoleBookController>();
            if (_book == null)
            {
                TourStep("pause-book-open", false, "reason=no-book");
                return;
            }
            await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            if (!await ClickTarget(_pauseButton, "pause-book-menu", () => _panel.isPanelOpen))
            {
                TourStep("pause-book-open", false, "reason=pause-menu-closed");
                return;
            }
            await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            Transform _entry = FindInPause(_panel.transform, "RoleBookButton");
            bool _opened = await ClickTarget(_entry ? _entry.gameObject : null, "pause-book-open", () => _book.IsOpen);
            TourStep("pause-book-open", _opened, _entry ? "" : "reason=no-entry");
            if (!_opened)
            {
                return;
            }
            capture.Request("tour-pause-book", 1.2f);
            await UniTask.Delay(TimeSpan.FromSeconds(1.5f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            await TourDwell();
            bool _closed = await PressKeyFor(Key.Escape, "pause-book-escape", () => !_book.IsOpen);
            await UniTask.Delay(TimeSpan.FromSeconds(0.5f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            TourStep("pause-book-escape", _closed && !_panel.isPanelOpen, $"pauseReopened={_panel.isPanelOpen}");
            if (!_closed)
            {
                _book.Close();
            }
        }

        // An audio slider moved by a click on its track; the user's own volume (PlayerPrefs) is always put back.
        // « Voix par joueur » (mockups reglages-vocal v2 S1 + B1 + L1): Vocal by its word, the row under « Voix des autres »
        // opens the page in place of Vocal's rows, one slider per other real player; Escape goes back to Vocal and the
        // pause menu stays; « Retour » goes back too. Without another real player the row is not there (step skipped).
        private async UniTask TourVoicePlayers(PanelComponent _panel)
        {
            Transform _vocal = FindInPause(_panel.transform, "TabVocal");
            Transform _row = FindInPause(_panel.transform, "VoicePlayers");
            Transform _page = FindInPause(_panel.transform, "VoicePlayersPage");
            Transform _micro = FindInPause(_panel.transform, "Micro");
            if (_vocal == null || _row == null || _page == null || _micro == null)
            {
                TourStep("pause-voice-players", false, "reason=not-in-panel");
                return;
            }
            bool _onVocal = await ClickTarget(_vocal.gameObject, "pause-options-vocal", () => _micro.gameObject.activeInHierarchy);
            await UniTask.Delay(TimeSpan.FromSeconds(0.7f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            if (!_onVocal || !_row.gameObject.activeInHierarchy)
            {
                TourStep("pause-voice-players-row", false, $"reason={(_onVocal ? "alone" : "no-vocal")}");
                return;
            }
            TourStep("pause-voice-players-row", true);
            capture.Request("tour-pause-vocal", 0f);
            await UniTask.Delay(TimeSpan.FromSeconds(0.3f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            try
            {
                GameObject _word = _row.GetComponentInChildren<Button>(true).gameObject;
                bool _opened = await ClickTarget(_word, "pause-voice-players-open",
                    () => _page.gameObject.activeInHierarchy && !_micro.gameObject.activeInHierarchy);
                int _sliders = _page.GetComponentsInChildren<Slider>().Length;
                TourStep("pause-voice-players-open", _opened && _sliders > 0, $"players={_sliders}");
                if (!_opened)
                {
                    return;
                }
                await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-pause-voice-players", 0f);
                await UniTask.Delay(TimeSpan.FromSeconds(0.3f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                await TourDwell();

                // Escape: one step back, the pause menu stays open on Vocal.
                await PressKeyFor(Key.Escape, "pause-voice-players-escape", () => !_page.gameObject.activeInHierarchy);
                await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                bool _escaped = !_page.gameObject.activeInHierarchy && _micro.gameObject.activeInHierarchy && _panel.isPanelOpen;
                TourStep("pause-voice-players-escape", _escaped, $"pauseOpen={_panel.isPanelOpen} page={_page.gameObject.activeInHierarchy}");
                if (!_panel.isPanelOpen)
                {
                    return;
                }

                // « Retour » does the same.
                if (await ClickTarget(_word, "pause-voice-players-reopen", () => _page.gameObject.activeInHierarchy))
                {
                    Transform _back = FindInPause(_page, "Back");
                    GameObject _backWord = _back ? _back.GetComponentInChildren<Button>(true).gameObject : null;
                    bool _returned = await ClickTarget(_backWord, "pause-voice-players-back",
                        () => !_page.gameObject.activeInHierarchy && _micro.gameObject.activeInHierarchy);
                    TourStep("pause-voice-players-back", _returned);
                }
            }
            finally
            {
                Transform _audio = FindInPause(_panel.transform, "TabAudio");
                if (_panel && _panel.isPanelOpen && _audio)
                {
                    await ClickTarget(_audio.gameObject, "pause-options-audio-again", () => !_micro.gameObject.activeInHierarchy);
                }
            }
        }

        private async UniTask TourSlider(PanelComponent _panel)
        {
            Slider _slider = _panel.GetComponentsInChildren<Slider>().FirstOrDefault(_s => _s.isActiveAndEnabled && _s.interactable);
            Canvas _canvas = _slider ? _slider.GetComponentInParent<Canvas>() : null;
            if (_slider == null || _canvas == null)
            {
                TourStep("pause-slider", false, "reason=no-slider");
                return;
            }

            float _before = _slider.value;
            try
            {
                var _rect = (RectTransform)_slider.transform;
                Vector3[] _corners = new Vector3[4];
                _rect.GetWorldCorners(_corners);
                Canvas _root = _canvas.rootCanvas;
                Camera _camera = _root.renderMode == RenderMode.ScreenSpaceOverlay ? null : _root.worldCamera;
                Vector2 _min = RectTransformUtility.WorldToScreenPoint(_camera, _corners[0]);
                Vector2 _max = RectTransformUtility.WorldToScreenPoint(_camera, _corners[2]);
                float _fraction = _slider.normalizedValue > 0.5f ? 0.3f : 0.7f;
                Vector2 _point = new(Mathf.Lerp(_min.x, _max.x, _fraction), (_min.y + _max.y) * 0.5f);
                bool _moved = await ClickAt(_slider.gameObject, _point, "pause-slider", () => !Mathf.Approximately(_slider.value, _before));
                TourStep("pause-slider", _moved, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "slider={0} {1:0.00}->{2:0.00}", AutoplayUiLocator.PathOf(_slider.gameObject), _before, _slider.value));
            }
            finally
            {
                if (_slider && !Mathf.Approximately(_slider.value, _before))
                {
                    _slider.value = _before;
                }
            }
        }

        private async UniTask TourTablet()
        {
            SmartphoneController _tablet = FindAnyObjectByType<SmartphoneController>();
            if (_tablet == null)
            {
                TourStep("tablet-open", false, "reason=no-tablet");
                return;
            }

            await TourChat(_tablet);

            await TourDwell();
            bool _opened = _tablet.IsOpen || await PressKeyFor(Key.Tab, "tablet-open", () => _tablet.IsOpen);
            TourStep("tablet-open", _opened);
            if (!_opened)
            {
                return;
            }
            try
            {
                await TourTabletApps(_tablet);
            }
            finally
            {
                if (_tablet && _tablet.IsOpen)
                {
                    _tablet.TryClosePanel(); // never leave the tablet up over the game
                }
            }
        }

        private async UniTask TourTabletApps(SmartphoneController _tablet)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            capture.Request("tour-tablet", 0f);
            await TourDwell();
            await TourRolePage(_tablet, "role-page");
            if (options.tourRolePage)
            {
                return;
            }

            SmartphoneApp _first = _tablet.currentApp;
            // The notes, on the left of the table: since the chat left the tablet nothing is on its right during a game.
            bool _swiped = await PressKeyFor(Key.LeftArrow, "tablet-swipe", () => _tablet.currentApp != _first);
            TourStep("tablet-swipe", _swiped, $"{_first?.name} -> {_tablet.currentApp?.name}");
            // Back on the table: the rest of the tour (N opens the notes) starts from there.
            if (_swiped) await PressKeyFor(Key.RightArrow, "tablet-swipe-back", () => _tablet.currentApp == _first);

            await TourPauseOverTablet(_tablet);

            await TourNotes(_tablet);

            await TourDwell();
            bool _closed = _tablet.IsOpen && await PressKeyFor(Key.Tab, "tablet-close", () => !_tablet.IsOpen);
            TourStep("tablet-close", _closed);
            await TourDwell();
        }

        // Maquettes livre-fiche v1: a click on a character of the bar opens the role book on its role's page. The first
        // capture is taken while the cover and the sheet move.
        private async UniTask TourBarRole()
        {
            var _face = FindObjectsByType<Board.UI.CharacterBar.CharactersBarObject>(FindObjectsSortMode.None)
                .FirstOrDefault(_o => _o.isActiveAndEnabled && _o.playerCharacter != null && _o.playerCharacter.role != null);
            if (_face == null)
            {
                TourStep("bar-role", false, $"reason=no-character phase={PhaseName()}");
                return;
            }
            string _asked = _face.playerCharacter.role.roleName.ToString();
            bool _opened = await ClickTarget(_face.gameObject, "bar-role", BookOpen);
            await TourBookPage("bar-role", _asked, _opened);
            if (!_opened) return;
            await TourDwell();
            bool _closed = await PressKeyFor(Key.Escape, "bar-role-escape", () => !BookOpen());
            if (BookOpen()) Book().Close(); // never leave it over the game
            TourStep("bar-role-escape", _closed);
            await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
        }

        // The role on the right at night (Poyo, 2026-12-26: « le texte fait rien quand on clique dessus »): one of its red words
        // shows its card under the pointer, and a click as long as a hand's opens the book on it. Twice: the second click comes
        // after the book was opened and closed. Then, on a client, what still covers the sheet at several window sizes.
        private async UniTask TourSheetWord()
        {
            var _sheet = FindAnyObjectByType<UI.RoleCard.NightRoleSheetController>();
            UnityEngine.UIElements.VisualElement _root = _sheet != null ? _sheet.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement : null;
            var _word = _root != null ? UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(_root, null, UI.RoleBook.RoleBookTextFlow.KeywordClass) : null;
            if (_word == null || CursorLocked || !_sheet.IsAvailable)
            {
                TourStep("sheet-word", false, $"reason={(_word == null ? "no-word" : CursorLocked ? "cursor-locked" : "no-sheet")} role={_sheet?.BoundRole?.roleName}");
                return;
            }
            bool _wasAway = _sheet.IsSlidAway; // the player's own choice (PlayerPrefs): given back below
            if (_wasAway)
            {
                _sheet.Toggle("autoplay");
                await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            }
            for (int _try = 1; _try <= 2; _try++)
            {
                float _scale = Screen.width / _word.panel.visualTree.layout.width;
                Vector2 _centre = _word.worldBound.center * _scale;
                await VirtualInput.MoveTo(new Vector2(_centre.x, Screen.height - _centre.y), 0.5f).WithCancellation(Cancel);
                await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                var _card = UnityEngine.UIElements.UQueryExtensions.Q(_root, "night-sheet-keyword-card");
                bool _hover = _card != null && _card.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.Flex;
                capture.Request($"tour-sheet-word-hover-{_try}", 0f);
                await TourDwell();

                await VirtualInput.LeftDown().WithCancellation(Cancel);
                await UniTask.Delay(TimeSpan.FromSeconds(0.1f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                await VirtualInput.LeftUp().WithCancellation(Cancel);
                float _deadline = Time.realtimeSinceStartup + options.clickEffectTimeout;
                while (!BookOpen() && Time.realtimeSinceStartup < _deadline) await UniTask.Yield(PlayerLoopTiming.Update, Cancel);

                bool _opened = BookOpen();
                await UniTask.Delay(TimeSpan.FromSeconds(1.2f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request($"tour-sheet-word-click-{_try}", 0f);
                TourStep("sheet-word", _opened && _hover, $"try={_try} word={_word.text} card={_hover} book={_opened} page={(_opened ? Book().CurrentPage : "-")} phase={PhaseName()}");
                await TourDwell();
                if (_opened && !await PressKeyFor(Key.Escape, "sheet-word-escape", () => !BookOpen())) Book().Close();
                await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                await VirtualInput.MoveTo(ScreenCentre, options.pointerMoveSeconds).WithCancellation(Cancel); // off the word, as a hand is
            }
            if (!networkManager.IsHost) await ProbeSheetCover(_sheet, _root);
            if (_wasAway) _sheet.Toggle("autoplay");
        }

        // Every 5 % of the sheet, at the window sizes players use: nothing of the night's table may take the pointer from it.
        private async UniTask ProbeSheetCover(UI.RoleCard.NightRoleSheetController _sheet, UnityEngine.UIElements.VisualElement _root)
        {
            int _width = Screen.width, _height = Screen.height;
            foreach (Vector2Int _size in new[] { new Vector2Int(1280, 720), new Vector2Int(1280, 800), new Vector2Int(896, 554), new Vector2Int(1024, 768), new Vector2Int(1290, 540) })
            {
                Screen.SetResolution(_size.x, _size.y, FullScreenMode.Windowed);
                await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                Rect _box = UnityEngine.UIElements.UQueryExtensions.Q(_root, "night-role-sheet").worldBound;
                float _scale = Screen.width / _root.panel.visualTree.layout.width;
                var _covers = new SortedDictionary<string, int>();
                int _points = 0, _table = 0;
                for (float _u = 0.025f; _u < 1f; _u += 0.05f)
                {
                    for (float _v = 0.025f; _v < 1f; _v += 0.05f)
                    {
                        Vector2 _at = new Vector2(_box.x + _box.width * _u, _box.y + _box.height * _v) * _scale;
                        _points++;
                        if (_sheet.Backdrop.BlockedReason(_at) != null) _covers[_sheet.Backdrop.LastCover] = _covers.TryGetValue(_sheet.Backdrop.LastCover, out int _n) ? _n + 1 : 1;
                        var _hits = new List<UnityEngine.EventSystems.RaycastResult>();
                        UnityEngine.EventSystems.EventSystem.current.RaycastAll(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                            { position = new Vector2(_at.x, Screen.height - _at.y) }, _hits);
                        if (_hits.Any(_h => _h.module is GraphicRaycaster && _h.module.eventCamera != null)) _table++;
                    }
                }
                TourStep("sheet-cover", _covers.Count == 0, $"window={Screen.width}x{Screen.height} points={_points} covered=[{string.Join(",", _covers.Select(_c => _c.Key + ":" + _c.Value))}] overTheTable={_table}");
                capture.Request($"tour-sheet-cover-{_size.x}x{_size.y}", 0f);
                await UniTask.Delay(TimeSpan.FromSeconds(0.2f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            }
            Screen.SetResolution(_width, _height, FullScreenMode.Windowed);
        }

        // The book just asked for: one capture on the way, one on the page, once nothing moves any more.
        private async UniTask TourBookPage(string _step, string _asked, bool _opened)
        {
            capture.Request($"tour-{_step}-opening", 0.15f);
            float _from = Time.realtimeSinceStartup;
            while (BookOpen() && Book().IsMoving && Time.realtimeSinceStartup < _from + 5f)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
            }
            float _took = Time.realtimeSinceStartup - _from;
            await UniTask.Delay(TimeSpan.FromSeconds(0.5f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            capture.Request($"tour-{_step}", 0f);
            string _shown = Book()?.CurrentPage;
            TourStep(_step, _opened && _shown == _asked, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "phase={0} asked={1} shown={2} seconds={3:0.00}", PhaseName(), _asked, _shown, _took));
        }

        // Task « Voir les rôles depuis la tablette en cliquant dessus » (Wouh): a click on the Mage Occulte at the top of
        // the tablet's table opens the book on its page. Escape closes the book alone (the tablet stays, the pause menu
        // does not open); Tab puts the tablet away with the book. The tablet is up again at the end.
        private async UniTask TourRolePage(SmartphoneController _tablet, string _step)
        {
            RawImage _raw = FindObjectsByType<RawImage>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(_r => _r.name == "InfoTableRawImage");
            bool OnTable() => _tablet.currentApp != null && _raw != null && _raw.transform.IsChildOf(_tablet.currentApp.transform);
            foreach (Key _arrow in new[] { Key.RightArrow, Key.LeftArrow })
            {
                for (int _i = 0; _i < 4 && !OnTable(); _i++)
                {
                    SmartphoneApp _was = _tablet.currentApp;
                    if (!await PressKeyFor(_arrow, "tablet-swipe", () => _tablet.currentApp != _was)) break;
                }
            }
            await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            UnityEngine.UIElements.Label Head() => AutoplayUiLocator.UitkElement("InfoTableUITK", _r =>
            {
                List<UnityEngine.UIElements.Label> _heads = UnityEngine.UIElements.UQueryExtensions
                    .Query<UnityEngine.UIElements.Label>(_r, className: "info-table__role-head").ToList();
                return _heads.FirstOrDefault(_h => _h.text.Contains("Mage Occulte")) ?? _heads.FirstOrDefault();
            }) as UnityEngine.UIElements.Label;
            if (!OnTable() || Head() == null)
            {
                TourStep(_step, false, $"reason={(OnTable() ? "no-role-head" : "table-not-reached")} app={_tablet.currentApp?.name}");
                return;
            }

            string _head = Head().text;
            string _asked = characterManager.GetCharacters(false)
                .Where(_c => _c != null && _c.role != null).Select(_c => _c.role.roleName.ToString())
                .FirstOrDefault(_n => _head.StartsWith(CorruptionDuPortail.Domain.Localization.Loc.Tr(_n)));
            bool _opened = await ClickUitk(Head, _step, BookOpen, _raw);
            await TourBookPage(_step, _asked, _opened);
            if (!_opened) return;
            await TourDwell();

            PanelComponent _pause = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(_p => _p.name == "PausePanel");
            bool _escaped = await PressKeyFor(Key.Escape, $"{_step}-escape", () => !BookOpen());
            await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            capture.Request($"tour-{_step}-closed", 0f);
            bool _pauseOpen = _pause != null && _pause.isPanelOpen;
            TourStep($"{_step}-escape", _escaped && _tablet.IsOpen && OnTable() && !_pauseOpen,
                $"page={BookOpen()} tablet={_tablet.IsOpen} pause={_pauseOpen}");

            bool _again = await ClickUitk(Head, $"{_step}-again", BookOpen, _raw);
            await TourDwell();
            bool _away = _again && await PressKeyFor(Key.Tab, $"{_step}-tab", () => !_tablet.IsOpen && !BookOpen());
            TourStep($"{_step}-tab", _away, $"page={BookOpen()} tablet={_tablet.IsOpen}");
            await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            if (!_tablet.IsOpen) await PressKeyFor(Key.Tab, $"{_step}-back", () => _tablet.IsOpen);
            await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            await TourBookOverTablet(_tablet, $"{_step}-book");
        }

        // The book open over the tablet (Poyo, 2026-12-24): an arrow turns its page and leaves the tablet on its screen;
        // Escape closes the book alone. The capture shows the time left above it, never the vote's big number under it.
        private async UniTask TourBookOverTablet(SmartphoneController _tablet, string _step)
        {
            var _book = FindAnyObjectByType<UI.RoleBook.RoleBookController>();
            if (_book == null || !_tablet.IsOpen)
            {
                TourStep(_step, false, $"reason={(_book == null ? "no-book" : "tablet-closed")}");
                return;
            }
            SmartphoneApp _app = _tablet.currentApp;
            _book.Open();
            await UniTask.Delay(TimeSpan.FromSeconds(1.5f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            int _page = _book.CurrentSpread;
            bool _turned = await PressKeyFor(Key.RightArrow, $"{_step}-arrow", () => _book.CurrentSpread == _page + 1);
            await UniTask.Delay(TimeSpan.FromSeconds(1.2f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            capture.Request($"tour-{_step}", 0f);
            TourStep(_step, _turned && _tablet.IsOpen && _tablet.currentApp == _app,
                $"phase={PhaseName()} page={_page}->{_book.CurrentSpread} app={_app?.name}->{_tablet.currentApp?.name}");
            await TourDwell();
            bool _closed = await PressKeyFor(Key.Escape, $"{_step}-escape", () => !_book.IsOpen);
            if (_book.IsOpen) _book.Close(); // never leave it over the game
            await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            TourStep($"{_step}-escape", _closed && _tablet.IsOpen, $"tablet={_tablet.IsOpen}");
        }

        private string PhaseName()
        {
            GameManager _game = CompositionRoot.For(networkManager).GameManager;
            return _game != null ? _game.GetGameState(_game.currentGameStateIndex.Value)?.GetType().Name : "none";
        }

        // Playtest 2026-12-06 (« le menu pause se superpose avec le menu tab, on ne peut interagir qu'avec TAB »), and Poyo's
        // rule: the pause menu is above everything, on screen and under the mouse, the game takes no input while it is
        // open, and the tablet under it stays as it was. Escape over the tablet opens the menu with the tablet still up;
        // every point of the screen reaches the menu first; Tab and an arrow do nothing; a click on the menu's « Essais »
        // tab works; Escape closes the menu and the tablet is still there.
        private async UniTask TourPauseOverTablet(SmartphoneController _tablet)
        {
            PanelComponent _panel = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(_p => _p.name == "PausePanel");
            if (_panel == null || !_tablet.IsOpen)
            {
                TourStep("pause-over-tablet", false, _panel == null ? "reason=no-pause-panel" : "reason=tablet-closed");
                return;
            }
            try
            {
                await TourDwell();
                bool _opened = await PressKeyFor(Key.Escape, "pause-over-tablet", () => _panel.isPanelOpen);
                await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-pause-over-tablet", 0f);
                TourStep("pause-over-tablet", _opened && _panel.isPanelOpen && _tablet.IsOpen,
                    $"pause={_panel.isPanelOpen} tablet={_tablet.IsOpen}");
                if (!_panel.isPanelOpen)
                {
                    return;
                }

                // The mouse: on a grid over the whole screen, the first thing the event system reaches is the menu.
                int _points = 0, _onMenu = 0;
                string _firstMiss = null;
                for (int _x = 1; _x <= 9; _x++)
                {
                    for (int _y = 1; _y <= 7; _y++)
                    {
                        Vector2 _point = new(Screen.width * _x / 10f, Screen.height * _y / 8f);
                        GameObject _hit = AutoplayUiLocator.TopHit(_point);
                        _points++;
                        if (_hit != null && _hit.transform.IsChildOf(_panel.transform))
                        {
                            _onMenu++;
                        }
                        else
                        {
                            _firstMiss ??= string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0},{1:0}->{2}",
                                _point.x, _point.y, AutoplayUiLocator.PathOf(_hit));
                        }
                    }
                }
                TourStep("pause-mouse-on-top", _onMenu == _points, $"onMenu={_onMenu}/{_points} firstMiss={_firstMiss ?? "none"}");

                // The game's keys: Tab and an arrow leave the tablet as it is under the menu.
                SmartphoneApp _app = _tablet.currentApp;
                await TourDwell();
                bool _tabActed = await PressKeyFor(Key.Tab, "pause-tab-blocked", () => !_tablet.IsOpen || !_panel.isPanelOpen);
                bool _arrowActed = await PressKeyFor(Key.LeftArrow, "pause-arrow-blocked", () => _tablet.currentApp != _app);
                await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-pause-keys-blocked", 0f);
                TourStep("pause-keys-blocked", !_tabActed && !_arrowActed && _tablet.IsOpen && _panel.isPanelOpen
                    && _tablet.currentApp == _app, $"tab={_tabActed} arrow={_arrowActed} pause={_panel.isPanelOpen} tablet={_tablet.IsOpen}");

                // A real click on the menu, the tablet behind it.
                Transform _essais = FindInPause(_panel.transform, "TabEssais");
                GameObject _trial = FindInPause(_panel.transform, "TrialPanel")?.gameObject;
                bool _clicked = await ClickTarget(_essais ? _essais.gameObject : null, "pause-click-over-tablet",
                    () => _trial != null && _trial.activeInHierarchy);
                TourStep("pause-click-over-tablet", _clicked);
                if (_clicked)
                {
                    Transform _audioTab = FindInPause(_panel.transform, "TabAudio");
                    await ClickTarget(_audioTab ? _audioTab.gameObject : null, "pause-click-over-tablet-back", () => !_trial.activeInHierarchy);
                }

                // Escape again: the menu goes, the tablet is still there.
                await TourDwell();
                bool _closed = await PressKeyFor(Key.Escape, "pause-close-over-tablet", () => !_panel.isPanelOpen);
                await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-pause-closed-tablet-kept", 0f);
                TourStep("pause-close-tablet-kept", _closed && !_panel.isPanelOpen && _tablet.IsOpen,
                    $"pause={_panel.isPanelOpen} tablet={_tablet.IsOpen}");
            }
            finally
            {
                if (_panel && _panel.isPanelOpen)
                {
                    _panel.ClosePanel(); // never leave the pause menu over the game
                }
            }
        }

        // The written chat on the left of the screen (maquettes chat-ecrit v1 E1, v2 T1 + N1), at night with a free cursor: Enter
        // opens the sentence, Tab goes round the tabs without touching the tablet, N and the arrows stay in the text, Escape drops
        // the sentence without opening the pause menu, Enter sends to « Général » and the line shows; a tab takes a real click.
        // The characters themselves are the known gap (IMGUI keystrokes): the text is set, the keys are real ones.
        private async UniTask TourChat(SmartphoneController _tablet)
        {
            ChatHud _chat = FindAnyObjectByType<ChatHud>();
            if (_chat == null || _chat.View == null)
            {
                TourStep("chat-open", false, "reason=no-chat");
                return;
            }
            int _everything = CorruptionDuPortail.Domain.ChatFeed<ChatMessage>.All, _general = (int)ChatWindowIDs.General;
            PanelComponent _pause = FindAnyObjectByType<UI.KeyHints.PauseMenuInput>()?.GetComponentInChildren<PanelComponent>(true);
            bool PauseOpen() => UI.KeyHints.PauseMenuInput.GamePaused || (_pause != null && _pause.isPanelOpen);
            try
            {
                capture.Request("tour-chat-rest", 0f);
                await TourDwell();
                bool _opened = await PressKeyFor(Key.Enter, "chat-open", () => _chat.IsWriting && _chat.View.Input.isFocused);
                TourStep("chat-open", _opened, $"tab={_chat.Feed.Tab} channel={_chat.Feed.WriteChannel}");
                if (!_opened) return;

                _chat.View.Input.text = "attendez";
                await UniTask.Delay(TimeSpan.FromSeconds(0.6f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-chat-writing", 0f);
                await TourDwell();

                int _tabs = _chat.Feed.Tabs.Count;
                bool _round = true;
                for (int _i = 0; _i < _tabs; _i++)
                {
                    int _next = _chat.Feed.NextTab;
                    _round &= await PressKeyFor(Key.Tab, "chat-tab-key", () => _chat.Feed.Tab == _next);
                }
                TourStep("chat-tab-key", _round && _chat.Feed.Tab == _everything && !_tablet.IsOpen,
                    $"tabs={_tabs} tab={_chat.Feed.Tab} tablet={_tablet.IsOpen}");

                var _views = Board.BoardCameraSystem.BoardCameraManager.instance;
                var _view = _views != null ? _views.CurrentBoardCameraId : default;
                await VirtualInput.PressKey(Key.N).WithCancellation(Cancel);
                await VirtualInput.PressKey(Key.LeftArrow).WithCancellation(Cancel);
                await VirtualInput.PressKey(Key.UpArrow).WithCancellation(Cancel);
                await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                bool _still = _views == null || _views.CurrentBoardCameraId == _view;
                TourStep("chat-typing-keys", !_tablet.IsOpen && _chat.IsWriting && _still,
                    $"tablet={_tablet.IsOpen} writing={_chat.IsWriting} viewStill={_still}");

                bool _dropped = await PressKeyFor(Key.Escape, "chat-escape", () => !_chat.IsWriting);
                await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                TourStep("chat-escape", _dropped && !PauseOpen() && _chat.View.Input.text.Length == 0,
                    $"writing={_chat.IsWriting} pause={PauseOpen()} draft={_chat.View.Input.text.Length}");

                // To the general channel, whatever private one the player has: a real sentence of a real game.
                const string _sentence = "je passe mon tour, on en parle demain";
                bool _again = await PressKeyFor(Key.Enter, "chat-reopen", () => _chat.IsWriting && _chat.View.Input.isFocused);
                if (_again)
                {
                    _chat.SelectTab(_general, "tour");
                    _chat.View.Input.text = _sentence;
                    bool _closed = await PressKeyFor(Key.Enter, "chat-send", () => !_chat.IsWriting);
                    float _deadline = Time.realtimeSinceStartup + 3f;
                    while (!_chat.View.LineTexts.Any(_l => _l.Contains(_sentence)) && Time.realtimeSinceStartup < _deadline)
                    {
                        await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
                    }
                    bool _shown = _chat.View.LineTexts.Any(_l => _l.Contains(_sentence));
                    await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    TourStep("chat-send", _closed && _shown && !_chat.IsWriting, $"closed={_closed} shown={_shown} writing={_chat.IsWriting}");
                }
                else
                {
                    TourStep("chat-send", false, "reason=not-reopened");
                }

                // Something new in a channel that is not displayed: its name lights up with the count until it is read (N1). A
                // line of the server's own, received by the real event while « Général » is displayed.
                int _server = (int)ChatWindowIDs.Server;
                if (_chat.Feed.Tab != _general) _chat.SelectTab(_general, "tour");
                int _before = _chat.Feed.Unread(_server);
                chatManager.AddMessageLocal(CorruptionDuPortail.Domain.Localization.Loc.Token("Quelqu'un est venu vous voir..."),
                    ChatManager.SERVER_CLIENT_ID, _server);
                await UniTask.Delay(TimeSpan.FromSeconds(1.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-chat-waiting", 0f);
                await TourDwell();
                bool _lit = _chat.Feed.Tab == _general && _chat.Feed.Unread(_server) == _before + 1;
                bool _read = await ClickTarget(_chat.View.TabObject(_server), "chat-waiting-click", () => _chat.Feed.Tab == _server);
                TourStep("chat-waiting", _lit && _read && _chat.Feed.Unread(_server) == 0,
                    $"lit={_lit} read={_read} unread={_chat.Feed.Unread(_server)}");

                bool _clicked = await ClickTarget(_chat.View.TabObject(_everything), "chat-tab-click", () => _chat.Feed.Tab == _everything);
                TourStep("chat-tab-click", _clicked, $"tab={_chat.Feed.Tab}");
                capture.Request("tour-chat-sent", 0f);
                await TourDwell();
            }
            finally
            {
                if (_chat && _chat.IsWriting) _chat.CancelWriting();
            }
        }

        // The tablet's notes (maquettes bloc-notes v1 N1 + L1 + A2): N slides the notes in from the left, the field takes
        // the keyboard, Tab, N and the arrows then stay in the text (the tablet neither closes nor moves), and N again,
        // once the field is left, puts the tablet away. Typing itself is the known gap (IMGUI keystrokes): the text is set.
        private async UniTask TourNotes(SmartphoneController _tablet)
        {
            var _notes = FindAnyObjectByType<Smartphone.Apps.Notes.NotesAppPresenter>();
            SmartphoneApp _app = _notes != null ? _notes.App : null;
            if (_app == null || !_app.isActive)
            {
                TourStep("notes-key", false, _app == null ? "reason=no-notes" : "reason=notes-inactive");
                return;
            }
            bool _onNotes = await PressKeyFor(Key.N, "notes-key", () => _tablet.IsOpen && _tablet.currentApp == _app);
            TourStep("notes-key", _onNotes, $"app={_tablet.currentApp?.name}");
            if (!_onNotes)
            {
                return;
            }
            TMP_InputField _field = _app.GetComponentInChildren<TMP_InputField>();
            try
            {
                if (_field != null && string.IsNullOrEmpty(_field.text))
                {
                    _field.text = "Mistigri dit être le Messager. Il a vu Nyx passer chez lui la nuit 1.\n" +
                                  "Kaelan vote contre Wouh pour la deuxième fois.\n" +
                                  "pomme2terre ne dit rien depuis hier, à surveiller.";
                }
                await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                capture.Request("tour-notes", 0f);
                await TourDwell();

                bool _focused = await ClickTarget(_field ? _field.gameObject : null, "notes-field", () => _field.isFocused);
                TourStep("notes-field", _focused);
                if (_focused)
                {
                    await VirtualInput.PressKey(Key.Tab).WithCancellation(Cancel);
                    await VirtualInput.PressKey(Key.N).WithCancellation(Cancel);
                    await VirtualInput.PressKey(Key.RightArrow).WithCancellation(Cancel);
                    await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    bool _stayed = _tablet.IsOpen && _tablet.currentApp == _app;
                    TourStep("notes-typing-keys", _stayed,
                        $"open={_tablet.IsOpen} app={_tablet.currentApp?.name} focused={_field.isFocused}");
                }
            }
            finally
            {
                if (_field && _field.isFocused)
                {
                    _field.DeactivateInputField();
                    UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
                }
            }
            await UniTask.Delay(TimeSpan.FromSeconds(0.3f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
            int _length = _field ? _field.text.Length : -1;
            bool _kept = PlayerPrefs.GetString("cdp.notes.text", string.Empty).Length == _length;
            TourStep("notes-kept", _kept, $"length={_length}");
            bool _closed = await PressKeyFor(Key.N, "notes-close", () => !_tablet.IsOpen);
            TourStep("notes-close", _closed);
            // Back up for the rest of the tour (its last step puts the tablet away with Tab).
            if (_closed)
            {
                bool _reopened = await PressKeyFor(Key.Tab, "notes-reopen", () => _tablet.IsOpen);
                // Put away on the notes, Tab opens it on the players' table (Wouh, 2026-12-19).
                bool _onTable = _tablet.currentApp != null && _tablet.currentApp.GetComponentsInChildren<RawImage>(true).Any(_r => _r.name == "InfoTableRawImage");
                TourStep("tab-opens-table", _reopened && _onTable, $"app={_tablet.currentApp?.name}");
            }
        }

        // Emote wheel: hold T (first-person live), turn the virtual stick with mouse deltas, release on a slot.
        private async UniTaskVoid RunEmoteTour()
        {
            try
            {
                EmoteWheelInput _wheel = FindAnyObjectByType<EmoteWheelInput>();
                EmotePlaybackController _playback = _wheel ? _wheel.GetComponent<EmotePlaybackController>() : null;
                if (_wheel == null || _playback == null)
                {
                    TourStep("emote", false, "reason=no-wheel");
                    return;
                }

                bool _started = false;
                Action _onStarted = () => _started = true;
                _playback.EmoteStarted += _onStarted;
                try
                {
                    await EmoteWheelGesture(_wheel);
                    float _until = Time.realtimeSinceStartup + options.clickEffectTimeout;
                    while (!_started && Time.realtimeSinceStartup < _until)
                    {
                        await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
                    }
                    if (_started)
                    {
                        // What the player sees of their own emote once the blend into the orbit view is over.
                        await UniTask.Delay(TimeSpan.FromSeconds(0.8f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                        capture.Request("tour-emote-view", 0f);
                        RecordEmoteView();
                    }
                }
                finally
                {
                    _playback.EmoteStarted -= _onStarted;
                }
                TourStep("emote", _started);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception _exception)
            {
                InputError("emote", _exception);
            }
            finally
            {
                inputBusy = false;
            }
        }

        // What renders the emote view: every enabled camera, and the local cat's renderers (shown, layer, bounds).
        private void RecordEmoteView()
        {
            var _text = new System.Text.StringBuilder();
            foreach (Camera _camera in Camera.allCameras)
            {
                _text.Append($"cam {_camera.name} depth={_camera.depth} pos={_camera.transform.position} fwd={_camera.transform.forward} " +
                             $"mask={_camera.cullingMask} near={_camera.nearClipPlane} far={_camera.farClipPlane} | ");
            }
            Avatars.AvatarManager _manager = Avatars.AvatarManager.For(Unity.Netcode.NetworkManager.Singleton);
            if (_manager != null)
            {
                foreach (Avatars.PlayerAvatar _avatar in _manager.GetAvatars())
                {
                    if (_avatar == null || !_avatar.IsOwner) continue;
                    _text.Append($"own root={_avatar.transform.position} scale={_avatar.transform.lossyScale} active={_avatar.gameObject.activeInHierarchy} | ");
                    foreach (Renderer _renderer in _avatar.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!_renderer.gameObject.activeInHierarchy) continue;
                        _text.Append($"{_renderer.name} on={_renderer.enabled} layer={_renderer.gameObject.layer} c={_renderer.bounds.center} e={_renderer.bounds.extents}; ");
                    }
                }
            }
            Journal.Record("tour.emote-view", _text.ToString());
        }

        // Hold the wheel's key (E), turn the virtual stick with mouse deltas, release (the key is released even when cancelled).
        private async UniTask EmoteWheelGesture(EmoteWheelInput _wheel)
        {
            try
            {
                await VirtualInput.KeyDown(_wheel.OpenKey).WithCancellation(Cancel);
                float _deadline = Time.realtimeSinceStartup + 1f;
                while (!_wheel.IsOpen && Time.realtimeSinceStartup < _deadline)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
                }
                TourStep("emote-open", _wheel.IsOpen);
                if (_wheel.IsOpen)
                {
                    if (Cursor.lockState == CursorLockMode.Locked)
                    {
                        for (int _i = 0; _i < 12; _i++)
                        {
                            await VirtualInput.Look(new Vector2(25f, 0f)).WithCancellation(Cancel); // locked: delta stick
                        }
                    }
                    else
                    {
                        // Cursor not locked (the window guard frees it while the player window has the focus): the
                        // wheel reads the pointer's direction from the screen centre.
                        await VirtualInput.MoveTo(ScreenCentre + new Vector2(Screen.height * 0.25f, 0f), options.pointerMoveSeconds)
                            .WithCancellation(Cancel);
                    }
                    capture.Request("tour-emote-wheel", 0f);
                    await UniTask.Delay(TimeSpan.FromSeconds(0.2f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                    // What the wheel will read on release (evidence when no emote plays).
                    object _view = _wheel.GetType().GetField("wheel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.GetValue(_wheel);
                    object _count = _view?.GetType().GetProperty("Count")?.GetValue(_view);
                    Journal.Record("tour.emote-state", $"emotes={_count ?? "?"} lock={Cursor.lockState} pointer={VirtualInput.Position.x:0},{VirtualInput.Position.y:0} " +
                                                       $"screen={Screen.width}x{Screen.height}");
                }
            }
            finally
            {
                VirtualInput.ReleaseKey(_wheel.OpenKey);
            }
        }

        // -autoplay-tour-dwell: leave the current state on screen a little longer (videos).
        private UniTask TourDwell() => options.tourDwellSeconds > 0f
            ? UniTask.Delay(TimeSpan.FromSeconds(options.tourDwellSeconds), DelayType.Realtime, PlayerLoopTiming.Update, Cancel)
            : UniTask.CompletedTask;

        // Press a key and wait for its effect: input.click with mode=key, or input.miss reason=no-effect.
        private async UniTask<bool> PressKeyFor(Key _key, string _action, Func<bool> _effect)
        {
            await VirtualInput.PressKey(_key).WithCancellation(Cancel);
            float _deadline = Time.realtimeSinceStartup + options.clickEffectTimeout;
            while (!_effect())
            {
                if (Time.realtimeSinceStartup > _deadline)
                {
                    Journal.Record("input.miss", $"{_action} key={_key} mode=key reason=no-effect");
                    return false;
                }
                await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
            }
            Journal.Record("input.click", $"{_action} key={_key} mode=key");
            return true;
        }

        // Click a given point of a target (slider track): the real raycast must reach the target there.
        private async UniTask<bool> ClickAt(GameObject _target, Vector2 _point, string _action, Func<bool> _effect)
        {
            await VirtualInput.MoveTo(_point, options.pointerMoveSeconds).WithCancellation(Cancel);
            GameObject _hit = AutoplayUiLocator.TopHit(_point);
            string _where = string.Format(System.Globalization.CultureInfo.InvariantCulture, "target={0} pos={1:0},{2:0} hit={3} mode=pointer",
                AutoplayUiLocator.PathOf(_target), _point.x, _point.y, AutoplayUiLocator.PathOf(_hit));
            if (_hit == null || !(_hit == _target || _hit.transform.IsChildOf(_target.transform)))
            {
                Journal.Record("input.miss", $"{_action} {_where} reason=occluded");
                return false;
            }

            await VirtualInput.Click().WithCancellation(Cancel);
            Journal.Record("input.click", $"{_action} {_where}");
            float _deadline = Time.realtimeSinceStartup + options.clickEffectTimeout;
            while (!_effect())
            {
                if (Time.realtimeSinceStartup > _deadline)
                {
                    Journal.Record("input.miss", $"{_action} {_where} reason=no-effect");
                    return false;
                }
                await UniTask.Yield(PlayerLoopTiming.Update, Cancel);
            }
            return true;
        }

        // The pause menu's words sit in a list under the panel since T9 (maquettes menus v1 P3): look at every depth.
        private static Transform FindInPause(Transform _panel, string _name)
        {
            foreach (Transform _t in _panel.GetComponentsInChildren<Transform>(true))
            {
                if (_t.name == _name) return _t;
            }
            return null;
        }

        /// <summary>
        /// Real-input leave (lever quit-at with real input): pause button, then the pause menu's Leave button, as a
        /// player leaves. True once the client is disconnected; false = the caller shuts down directly.
        /// </summary>
        public async UniTask<bool> LeaveThroughPauseMenu()
        {
            await AcquireInput();
            try
            {
                GameObject _pauseButton = GameObject.Find("PauseButton");
                PanelComponent _panel = FindObjectsByType<PanelComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_p => _p.name == "PausePanel");
                if (_panel == null || !await ClickTarget(_pauseButton, "leave-pause", () => _panel.isPanelOpen))
                {
                    return false;
                }
                await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime, PlayerLoopTiming.Update, Cancel);
                Transform _leave = FindInPause(_panel.transform, "LeaveGameButton");
                return await ClickTarget(_leave ? _leave.gameObject : null, "leave-button",
                    () => networkManager == null || !networkManager.IsConnectedClient);
            }
            finally
            {
                inputBusy = false;
            }
        }
    }
}
#endif
