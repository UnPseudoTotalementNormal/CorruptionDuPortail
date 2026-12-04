using System.Collections.Generic;
using Avatars;
using Board;
using Characters;
using GameLogic;
using GameLogic.GameStates;
using Unity.Netcode;
using CorruptionDuPortail.Domain;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;

namespace Presentation
{
    /// <summary>
    /// T23, the vote in first person (mockups jour-pov v1 H2, v2 A2 + M2 + M3, choices in memory "T23"): by day the player
    /// votes by clicking a cat (the seated reticle); the cards on screen are only to look at.
    ///  • Pointing at a cat (or at its card) swells its light and makes its card stand out (H2).
    ///  • Once the local player has voted, their voted player's card stays raised (M2) and the cat keeps an outline
    ///    (M3), seen by them alone. Who has voted shows on everyone's card ("A voté", A2, the cards' vote panel).
    ///  • "Valider pour voter" (Wouh's list, point 2; mockups valider-vote v1 G2 S1 F1 A1 C1): a vote goes out only
    ///    after the click is held a second on the cat (or on the skip puck), a ring filling around the paw
    ///    (<see cref="HoldProgress"/>); its card rises and the cat is outlined from the start of the hold, for the holder
    ///    alone. Let go or look away before and nothing goes out; nothing shows to the others
    ///    before it goes out; once out it stays final.
    /// Local presentation; the vote itself goes through <see cref="VoteState.OnPlayerVoted"/> (the server decides).
    /// </summary>
    public class DayCatVoting : MonoBehaviour
    {
        private const float ScanSeconds = 0.25f;

        // Lane A: scene-wired, narrowed to the slices read here.
        [SerializeField] private GameManager _gameManager;
        [SerializeField] private CharacterManager _characterManager;
        [SerializeField] private BoardManager _boardManager;
        [SerializeField] private CameraModeChannel _cameraMode;
        [SerializeField] private DayScreenRows _rows;
        [SerializeField] private CatSpotlights _spotlights;

        private IGameStateQuery Query => _gameManager;
        private ICharacterQuery CharacterQuery => _characterManager;

        private readonly List<CatPointerTarget> _targets = new();
        private CatPointerTarget _pointed;
        private ulong? _cardPointedSeat;
        private CatPointerTarget _outlined;
        private float _nextScan;
        private bool _interactable;
        private readonly VoteHold _hold = new();
        private System.Func<bool> _skipAimed; // set while the hold is on the skip puck
        // G2: the cat held (or just voted for, until the server's answer comes back) shows as voted for me alone.
        private ulong? _castPending;
        private ulong? _shownHold;

        private void Awake()
        {
            Assert.IsNotNull(_gameManager, "DayCatVoting._gameManager is not wired — wire the GameManager in GameScene.");
            Assert.IsNotNull(_characterManager, "DayCatVoting._characterManager is not wired — wire the CharacterManager in GameScene.");
            Assert.IsNotNull(_boardManager, "DayCatVoting._boardManager is not wired — wire the BoardManager in GameScene.");
            Assert.IsNotNull(_cameraMode, "DayCatVoting._cameraMode is not wired — wire the CameraModeChannel asset.");
            Assert.IsNotNull(_rows, "DayCatVoting._rows is not wired — wire the DayScreenRows in GameScene.");
        }

        private void OnEnable()
        {
            if (_boardManager != null)
            {
                _boardManager.onCardHovered += OnCardHovered;
                _boardManager.onCardUnhovered += OnCardUnhovered;
            }
        }

        private void OnDisable()
        {
            if (_boardManager != null)
            {
                _boardManager.onCardHovered -= OnCardHovered;
                _boardManager.onCardUnhovered -= OnCardUnhovered;
            }
        }

        private void OnDestroy()
        {
            foreach (CatPointerTarget _target in _targets)
            {
                if (_target != null)
                {
                    Unsubscribe(_target);
                }
            }
            _targets.Clear();
        }

        /// <summary>Whether the day's skip button works right now: by day, during the vote, the local player not voted yet.</summary>
        public bool SkipReachable
        {
            get
            {
                if (_cameraMode.Current != CameraMode.Embodied) return false;
                VoteState _vote = Query.GetGameState(Query.currentGameStateIndex.Value) as VoteState;
                Character _local = CharacterQuery.GetLocalCharacter(false);
                return _vote != null && _local != null && !_local.isEliminated.Value && !_local.isFake
                       && !_vote.HasVoted(_local.ownerClientId.Value);
            }
        }

        /// <summary>The local player's vote stands for nobody (during the vote and its recap).</summary>
        public bool LocalSkipped
        {
            get
            {
                VoteState _vote = DayVote();
                return _vote != null && _vote.VotedFor(CharacterQuery.GetLocalClientId()) == VoteState.SKIP_VOTE_ID;
            }
        }

        /// <summary>The reticle is on the skip puck (set by <see cref="DaySkipTable"/>): the cat seated behind it is not the
        /// target, so "Maintenir : voter" does not show over the puck's own hint.</summary>
        public bool SkipPointed { get; set; }

        /// <summary>0 → 1 while the click is held on a cat or the skip puck (the ring around the paw); 0 otherwise.</summary>
        public float HoldProgress => _hold.Progress;

        /// <summary>
        /// T27 + S1: the button went down on the day's skip puck (<see cref="DaySkipTable"/>); held a second while
        /// <paramref name="_aimed"/> stays true, it votes for nobody.
        /// </summary>
        public void BeginSkipHold(System.Func<bool> _aimed, string _source)
        {
            if (!HoldButtonDown())
            {
                return; // a free cursor's click arrives on the release, after the hold its press already ran
            }
            if (!SkipReachable)
            {
                Diagnostics.Logs.GameLog.Info("vote", "vote.skip.refused", "reason", LocalSkipped ? "already-skipped" : "cannot-vote");
                return;
            }
            if (_hold.Target == VoteState.SKIP_VOTE_ID)
            {
                return; // the reticle's click and the cursor's press of the same press
            }
            _skipAimed = _aimed;
            _hold.Begin(VoteState.SKIP_VOTE_ID);
            Diagnostics.Logs.GameLog.Info("vote", "vote.hold.start", "to", VoteState.SKIP_VOTE_ID, "skip", true, "source", _source);
        }

        private void Update()
        {
            UpdateHold();
            bool _day = _cameraMode.Current == CameraMode.Embodied;
            ulong? _holdShown = HeldCat();
            if (_holdShown != _shownHold)
            {
                _shownHold = _holdShown;
                UpdateMyVote(_day); // at once: the card rises and the outline comes as the hold starts
            }
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + ScanSeconds;
                ScanAvatars();
                UpdateMyVote(_day);
            }
            if (_day != _interactable)
            {
                _interactable = _day;
                foreach (CatPointerTarget _target in _targets)
                {
                    if (_target != null) _target.SetInteractable(_day && !(_target.Avatar != null && _target.Avatar.IsOwner));
                }
                if (!_day)
                {
                    _pointed = null;
                    _cardPointedSeat = null;
                    ShowPointed();
                }
            }
        }

        // ---- the cats

        private void ScanAvatars()
        {
            _targets.RemoveAll(_target => _target == null);
            AvatarManager _manager = AvatarManager.For(NetworkManager.Singleton);
            if (_manager == null)
            {
                return;
            }
            foreach (PlayerAvatar _avatar in _manager.GetAvatars())
            {
                CatPointerTarget _target = _avatar != null ? _avatar.GetComponentInChildren<CatPointerTarget>(true) : null;
                if (_target == null || _targets.Contains(_target))
                {
                    continue;
                }
                _targets.Add(_target);
                _target.Entered += OnCatEntered;
                _target.Exited += OnCatExited;
                _target.Clicked += OnCatClicked;
                _target.Pressed += OnCatPressed;
                _target.SetInteractable(_interactable && !_avatar.IsOwner);
            }
        }

        private void Unsubscribe(CatPointerTarget _target)
        {
            _target.Entered -= OnCatEntered;
            _target.Exited -= OnCatExited;
            _target.Clicked -= OnCatClicked;
            _target.Pressed -= OnCatPressed;
        }

        private void OnCatEntered(CatPointerTarget _target)
        {
            if (!_interactable || _target.Avatar == null || _target.Avatar.IsOwner)
            {
                return;
            }
            _pointed = _target;
            ShowPointed();
        }

        private void OnCatExited(CatPointerTarget _target)
        {
            if (_pointed == _target)
            {
                _pointed = null;
                ShowPointed();
            }
        }

        // The reticle's click arrives on the press; a free cursor's on the release (its press came as Pressed).
        private void OnCatClicked(CatPointerTarget _target) => BeginCatHold(_target, "click");

        private void OnCatPressed(CatPointerTarget _target) => BeginCatHold(_target, "press");

        private void BeginCatHold(CatPointerTarget _target, string _source)
        {
            if (!HoldButtonDown())
            {
                return; // a free cursor's click arrives on the release, after the hold its press already ran
            }
            if (!_interactable || _target.Avatar == null)
            {
                Diagnostics.Logs.GameLog.Info("vote", "vote.cat.refused", "reason", _interactable ? "no-avatar" : "not-interactable");
                return;
            }
            ulong _seat = _target.Avatar.ownerClientId.Value;
            string _refusal = VoteRefusal(_seat, out VoteState _vote);
            if (_refusal != null)
            {
                Diagnostics.Logs.GameLog.Info("vote", "vote.cat.refused", "to", _seat, "reason", _refusal);
                return;
            }
            if (_hold.Target == _seat)
            {
                return; // the reticle's click and the cursor's press of the same press
            }
            _skipAimed = null;
            _hold.Begin(_seat);
            Diagnostics.Logs.GameLog.Info("vote", "vote.hold.start", "to", _seat, "skip", false, "source", _source);
        }

        // ---- the hold (valider-vote v1 G2): one second, button down, on the same target

        private static bool HoldButtonDown()
            => (Mouse.current != null && Mouse.current.leftButton.isPressed)
               || (Gamepad.current != null && Gamepad.current.buttonSouth.isPressed);

        private void UpdateHold()
        {
            if (_hold.Target == null)
            {
                return;
            }
            ulong _target = _hold.Target.Value;
            bool _skip = _target == VoteState.SKIP_VOTE_ID;
            float _progress = _hold.Progress;
            // The vote closed or the target became unvotable (chained by a late event, the vote ended) mid-hold: drop it.
            string _refusal = _skip ? (SkipReachable ? null : "cannot-skip") : VoteRefusal(_target, out _);
            if (_refusal == null && !_interactable && !_skip) _refusal = "not-interactable";
            if (_refusal != null)
            {
                _hold.Cancel();
                Diagnostics.Logs.GameLog.Info("vote", "vote.hold.cancel", "to", _target, "reason", _refusal, "progress", _progress);
                return;
            }
            bool _aimed = _skip ? _skipAimed != null && _skipAimed() : PointedSeat() == _target;
            switch (_hold.Tick(Time.unscaledDeltaTime, HoldButtonDown(), _aimed))
            {
                case VoteHoldStep.Released:
                    Diagnostics.Logs.GameLog.Info("vote", "vote.hold.cancel", "to", _target, "reason", "released", "progress", _progress);
                    break;
                case VoteHoldStep.AimLost:
                    Diagnostics.Logs.GameLog.Info("vote", "vote.hold.cancel", "to", _target, "reason", "aim-lost", "progress", _progress);
                    break;
                case VoteHoldStep.Done:
                    _castPending = _skip ? null : _target;
                    Diagnostics.Logs.GameLog.Info("vote", _skip ? "vote.skip.button" : "vote.cat.click", "to", _target);
                    ((VoteState)Query.GetGameState(Query.currentGameStateIndex.Value)).OnPlayerVoted(_target);
                    break;
            }
        }

        // The cat a hold runs on, or the one just voted for while the server's answer is on its way (no flicker of the
        // raised card between the end of the hold and the vote coming back).
        private ulong? HeldCat()
        {
            if (_hold.Target != null && _hold.Target.Value != VoteState.SKIP_VOTE_ID)
            {
                return _hold.Target;
            }
            if (_castPending != null)
            {
                VoteState _vote = DayVote();
                if (_vote == null || _vote.VotedFor(CharacterQuery.GetLocalClientId()) != null)
                {
                    _castPending = null; // the vote is back (or over): the real vote shows from now on
                }
            }
            return _castPending;
        }

        // The seat under the reticle or the pointer: its cat, or its card.
        private ulong? PointedSeat()
            => _pointed != null && _pointed.Avatar != null ? _pointed.Avatar.ownerClientId.Value : _cardPointedSeat;

        /// <summary>
        /// Mockups touches-jour v1 D1: the seated reticle is on a cat a hold would vote for right now, so "Maintenir :
        /// voter" shows under it (valider-vote v1 G2). Never once the local player has voted (a vote is final).
        /// </summary>
        public bool PointedVotable
        {
            get
            {
                if (!_interactable || _pointed == null || _pointed.Avatar == null || SkipPointed) return false;
                // Like the skip key: an eliminated (or fake) local player has no vote to cast.
                Character _local = CharacterQuery.GetLocalCharacter(false);
                if (_local == null || _local.isEliminated.Value || _local.isFake) return false;
                return VoteRefusal(_pointed.Avatar.ownerClientId.Value, out _) == null;
            }
        }

        // Why a click on this seat's cat would not vote (null = it would), shared by the click and the aim hint.
        private string VoteRefusal(ulong _seat, out VoteState _vote)
        {
            _vote = Query.GetGameState(Query.currentGameStateIndex.Value) as VoteState;
            if (_vote == null)
            {
                return "no-vote"; // the recap: the votes are in
            }
            ulong _me = CharacterQuery.GetLocalClientId();
            if (_seat == _me)
            {
                return "self";
            }
            if (_vote.HasVoted(_me))
            {
                return "already-voted"; // a vote is final
            }
            // Same rule as the cards' vote buttons: a chained or eliminated player cannot be voted for.
            Character _character = CharacterQuery.GetCharacter(_seat, false);
            if (_character == null) return "no-character";
            if (_character.isFake) return "fake";
            if (_character.isEliminated.Value) return "eliminated";
            if (_character.isChained.Value) return "chained";
            return null;
        }

        // ---- the cards: pointing at a card points at its cat too (a free cursor reaches them)

        private void OnCardHovered(Card _card)
        {
            if (_interactable && _card != null && _card.visualComponents.inScreenRow)
            {
                _cardPointedSeat = DayScreenRows.SeatOf(_card);
                ShowPointed();
            }
        }

        private void OnCardUnhovered(Card _card)
        {
            if (_cardPointedSeat != null && DayScreenRows.SeatOf(_card) == _cardPointedSeat)
            {
                _cardPointedSeat = null;
                ShowPointed();
            }
        }

        // H2: the pointed cat's light swells, its card stands out in the row.
        private void ShowPointed()
        {
            ulong? _seat = PointedSeat();
            if (_spotlights != null)
            {
                _spotlights.Boosted = _seat != null ? AvatarOf(_seat.Value) : null;
            }
            _rows.SetLitSeat(_seat);
        }

        // ---- my vote, for me alone (M2 + M3)

        private void UpdateMyVote(bool _day)
        {
            ulong? _votedFor = null;
            if (_day)
            {
                VoteState _vote = DayVote();
                ulong? _target = _vote != null ? _vote.VotedFor(CharacterQuery.GetLocalClientId()) : null;
                if (_target != null && _target.Value != VoteState.SKIP_VOTE_ID)
                {
                    _votedFor = _target;
                }
                else if (_target == null)
                {
                    _votedFor = HeldCat(); // G2: shown from the start of the hold, for me alone
                }
            }
            _rows.SetRaisedSeat(_votedFor);
            CatPointerTarget _cat = _votedFor != null ? TargetOf(_votedFor.Value) : null;
            if (_cat != _outlined)
            {
                if (_outlined != null) _outlined.SetOutlined(false);
                _outlined = _cat;
                if (_outlined != null) _outlined.SetOutlined(true);
            }
        }

        // The vote whose votes stand: during the vote and its recap.
        public VoteState DayVote()
        {
            GameState _state = Query.GetGameState(Query.currentGameStateIndex.Value);
            if (_state is VoteState _vote)
            {
                return _vote;
            }
            if (_state is VoteRecapState)
            {
                foreach (GameState _candidate in Query.GetGameStates(typeof(VoteState)))
                {
                    if (_candidate is VoteState _found) return _found;
                }
            }
            return null;
        }

        private CatPointerTarget TargetOf(ulong _seat)
        {
            foreach (CatPointerTarget _target in _targets)
            {
                if (_target != null && _target.Avatar != null && _target.Avatar.ownerClientId.Value == _seat)
                {
                    return _target;
                }
            }
            return null;
        }

        private PlayerAvatar AvatarOf(ulong _seat)
        {
            CatPointerTarget _target = TargetOf(_seat);
            return _target != null ? _target.Avatar : null;
        }
    }
}
