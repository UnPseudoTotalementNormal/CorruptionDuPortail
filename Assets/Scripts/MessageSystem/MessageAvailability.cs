namespace MessageSystem
{
    /// <summary>Where the local player stands with anonymous messages, told by the letter's bubble on hover.</summary>
    public enum MessageStatus
    {
        /// <summary>Night, a message left, none sent yet tonight: the letter can be sent now.</summary>
        CanSend,
        /// <summary>A message left, but only at night.</summary>
        NightOnly,
        /// <summary>Already sent one tonight (one per night, the Robot's case).</summary>
        SentTonight,
        /// <summary>No message left for the rest of the game.</summary>
        NoneLeft,
    }

    /// <summary>
    /// When a player may send an anonymous message: at night, with messages left, once per night. Shared by the send
    /// button and the letter's bubble, so the bubble says exactly what the button does.
    /// </summary>
    public static class MessageAvailability
    {
        /// <summary>From this many messages left, the player has no limit but one per night (PInfiniteMessage, the Robot).</summary>
        public const int UnlimitedFrom = int.MaxValue / 2;

        public static bool CanSend(bool _isNight, int _messagesLeft, bool _hasSentThisTurn) =>
            _isNight && _messagesLeft > 0 && !_hasSentThisTurn;

        public static bool IsUnlimited(int _messagesLeft) => _messagesLeft >= UnlimitedFrom;

        public static MessageStatus Status(bool _isNight, int _messagesLeft, bool _hasSentThisTurn)
        {
            if (_messagesLeft <= 0) return MessageStatus.NoneLeft;
            if (_hasSentThisTurn) return MessageStatus.SentTonight;
            return _isNight ? MessageStatus.CanSend : MessageStatus.NightOnly;
        }
    }
}
