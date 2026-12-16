using Characters;
using CorruptionDuPortail.Domain.Localization;
using GameLogic;
using GameLogic.GameStates;
using MessageSystem;
using UnityEngine;

namespace UI.BoardUI
{
    public class AnonymeMessageButton : CustomButton
    {
        private bool isAwakeningState = false;
        private int messagesLeft = 0;
        private bool hasSentMessageThisTurn = false;

        // Story 12.2 lane A: GameManager + CharacterManager injected as scene-wired [SerializeField]s
        // (clears the last §4a-entangled hub reads off both globals). SceneWiringGuard is the wiring control.
        [SerializeField] private GameManager gameManager;
        [SerializeField] private CharacterManager characterManager;

        // Story 11.4 lifecycle hygiene: cache the exact GameManager + character whose events/NetworkVariables
        // we subscribe to, so OnDestroy can unsubscribe from the same instances.
        private GameManager _subscribedGameManager;
        private Character _subscribedLocalCharacter;

        private void Start()
        {
            _subscribedGameManager = gameManager;
            _subscribedGameManager.onGameStarted += OnGameStarted;
            _subscribedGameManager.currentGameStateIndex.OnValueChanged += OnCurrentGameStateIndexChanged;
        }

        private void OnGameStarted()
        {
            _subscribedLocalCharacter = characterManager.GetLocalCharacter(false);
            _subscribedLocalCharacter.hasSentMessageThisTurn.OnValueChanged += OnHasSentMessageThisTurnChanged;
            _subscribedLocalCharacter.messageLeft.OnValueChanged += OnMessageLeftChanged;

            isAwakeningState = gameManager.GetGameState(gameManager.currentGameStateIndex.Value) is AwakeningState;
            messagesLeft = _subscribedLocalCharacter.messageLeft.Value;
            hasSentMessageThisTurn = _subscribedLocalCharacter.hasSentMessageThisTurn.Value;
        }

        private void OnDestroy()
        {
            // Mirror all four subscriptions (Start → onGameStarted + currentGameStateIndex,
            // OnGameStarted → hasSentMessageThisTurn + messageLeft).
            if (_subscribedGameManager != null)
            {
                _subscribedGameManager.onGameStarted -= OnGameStarted;
                _subscribedGameManager.currentGameStateIndex.OnValueChanged -= OnCurrentGameStateIndexChanged;
            }
            if (_subscribedLocalCharacter != null)
            {
                _subscribedLocalCharacter.hasSentMessageThisTurn.OnValueChanged -= OnHasSentMessageThisTurnChanged;
                _subscribedLocalCharacter.messageLeft.OnValueChanged -= OnMessageLeftChanged;
            }
        }

        private void OnCurrentGameStateIndexChanged(int _previousValue, int _newValue)
        {
            isAwakeningState = gameManager.GetGameState(_newValue) is AwakeningState;
            UpdateButtonState();
        }
        
        private void OnMessageLeftChanged(int _previousValue, int _newValue)
        {
            messagesLeft = _newValue;
            UpdateButtonState();
        }

        private void OnHasSentMessageThisTurnChanged(bool _previousValue, bool _newValue)
        {
            hasSentMessageThisTurn = _newValue;
            UpdateButtonState();
        }

        /// <summary>The letter's bubble title (French source, translated by the bubble).</summary>
        public const string BubbleTitle = "Message anonyme"; // loc (translated by the tooltip)

        /// <summary>
        /// The letter's bubble text: whether a message can be sent now, was sent tonight, or none is left; « one per
        /// night » for the Robot's unlimited messages. Read live when the bubble opens.
        /// </summary>
        public string StatusText()
        {
            Character _character = _subscribedLocalCharacter != null ? _subscribedLocalCharacter : characterManager.GetLocalCharacter(false);
            if (_character == null)
            {
                return string.Empty;
            }
            int _left = _character.messageLeft.Value;
            bool _sent = _character.hasSentMessageThisTurn.Value;
            bool _night = gameManager.GetGameState(gameManager.currentGameStateIndex.Value) is AwakeningState;
            bool _unlimited = MessageAvailability.IsUnlimited(_left);
            MessageStatus _status = MessageAvailability.Status(_night, _left, _sent);
            Diagnostics.Logs.GameLog.Info("message", "message.status.shown", "status", _status, "unlimited", _unlimited, "left", _left);
            switch (_status)
            {
                case MessageStatus.CanSend:
                    return _unlimited ? Loc.Tr("Un message par nuit : vous pouvez l'envoyer.")
                        : _left == 1 ? Loc.Tr("Il vous reste un message à envoyer.")
                        : Loc.Tr("Il vous reste {0} messages à envoyer.", _left);
                case MessageStatus.NightOnly:
                    return _unlimited ? Loc.Tr("Un message par nuit.") : Loc.Tr("Il vous reste un message, à envoyer la nuit.");
                case MessageStatus.SentTonight:
                    return _unlimited ? Loc.Tr("Un message par nuit : déjà envoyé cette nuit.") : Loc.Tr("Déjà envoyé cette nuit.");
                default:
                    return Loc.Tr("Plus de message à envoyer.");
            }
        }

        private void UpdateButtonState()
        {
            bool _canSend = MessageAvailability.CanSend(isAwakeningState, messagesLeft, hasSentMessageThisTurn);
            if (_canSend != enabled)
            {
                // Edge only: why the anonymous-message button (and its 3D model) accepts or refuses clicks now.
                Diagnostics.Logs.GameLog.Info("message", "message.availability", "can", _canSend, "awakening", isAwakeningState,
                    "left", messagesLeft, "sentThisTurn", hasSentMessageThisTurn);
            }
            enabled = _canSend;
        }
    }
}
