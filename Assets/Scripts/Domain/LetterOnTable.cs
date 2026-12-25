namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// Whether the player's anonymous letter lies on the small table (board, Wouh, 2026-12: « après, elle n'est plus là pour
    /// les tours d'après (sauf pour le Robot qui a message infini) »). A sent letter has burnt: it is gone for the night. Who
    /// still has messages (the Robot) finds a new one there once the night table is out of sight, never popping up in view.
    /// </summary>
    public static class LetterOnTable
    {
        public static bool IsThere(int _messagesLeft, bool _sentTonight, bool _nightTableHidden) =>
            _messagesLeft > 0 && (!_sentTonight || _nightTableHidden);
    }
}
