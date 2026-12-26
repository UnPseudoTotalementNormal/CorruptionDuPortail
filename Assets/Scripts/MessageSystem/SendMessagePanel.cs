using Characters;
using CorruptionDuPortail.Domain;
using FX.Letter;
using GameLogic;
using MessageSystem;
using UI.Panel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>
/// The anonymous message, from the click on the envelope to the server. What the player sees and does (the sheet, its field, the
/// slide into the envelope) is <see cref="LetterWriting"/>; here is whether a message may be written and sent.
/// </summary>
public class SendMessagePanel : NetworkBehaviour, IPanelComponent
{
    [Tooltip("The sheet the player writes on, on this same object.")]
    [SerializeField] private LetterWriting letter;
    public bool isPanelOpen => letter.IsOpen;

    // Story 7.4 lane C: NGO-spawned NetworkBehaviour resolves its CharacterManager once from the
    // composition root in OnNetworkSpawn, replacing the GameManager hub-hop and the CharacterManager
    // singleton locator. (The MessageManager singleton stays → Epic 10.)
    // Story 9.1 (Epic 9 / D3): pure-read consumer, resolves the ICharacterQuery slice directly (lane C
    // takes the interface — the composition root hands back the narrowed accessor).
    private ICharacterQuery characterManager;
    // Story 10.4 (Epic 10 / D4): MessageManager resolved once here (lane C) instead of the global.
    // Asserted (not null-tolerant): MessageManager is a GameScene NetworkBehaviour whose Awake-set
    // instance is up before this spawns, and SendMessageRpc dereferences it unconditionally on the
    // local client when the player sends — so a null here is a wiring bug, not a legitimate state.
    private MessageManager messageManager;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        characterManager = CompositionRoot.For(NetworkManager).CharacterQuery;
        Assert.IsNotNull(characterManager, "SendMessagePanel.characterManager could not be resolved from the composition root.");
        messageManager = CompositionRoot.For(NetworkManager).MessageManager;
        Assert.IsNotNull(messageManager, "SendMessagePanel.messageManager could not be resolved from the composition root.");
        Assert.IsNotNull(letter, "SendMessagePanel.letter is not wired — wire the LetterWriting in GameScene.");
        letter.Send = TrySend;
    }

    public override void OnNetworkDespawn()
    {
        if (letter != null) letter.Send = null;
        base.OnNetworkDespawn();
    }

    /// <summary>Sends what is on the sheet, as « Envoyer » does.</summary>
    public void TrySendMessageToServer() => letter.AskSend("panel", 0f);

    // The message leaves at once: the letter folding and burning afterwards is only for the eyes, the night may end meanwhile.
    private bool TrySend(string _text)
    {
        var _localCharacter = characterManager.GetLocalCharacter(false);
        if (_localCharacter == null)
        {
            Diagnostics.Logs.GameLog.Warn("message", "message.send.error", "reason", "no-local-character");
            return false;
        }
        if (_localCharacter.messageLeft.Value <= 0)
        {
            Diagnostics.Logs.GameLog.Info("message", "message.send.refused", "reason", "none-left");
            return false;
        }
        if (_localCharacter.hasSentMessageThisTurn.Value)
        {
            Diagnostics.Logs.GameLog.Info("message", "message.send.refused", "reason", "already-sent-this-turn");
            return false;
        }
        if (AnonymousLetter.IsBlank(_text) || AnonymousLetter.BytesOf(_text) > AnonymousLetter.MaxBytes)
        {
            Diagnostics.Logs.GameLog.Warn("message", "message.send.refused", "reason", AnonymousLetter.IsBlank(_text) ? "blank" : "too-long",
                "bytes", AnonymousLetter.BytesOf(_text));
            return false;
        }

        Diagnostics.Logs.GameLog.Info("message", "message.send", "from", characterManager.GetLocalClientId(),
            "chars", _text.Length, "left", _localCharacter.messageLeft.Value);
        messageManager.SendMessageRpc(characterManager.GetLocalClientId(), _text);
        OnMessageSentRpc(characterManager.GetLocalClientId(), _text);
        return true;
    }

    [Rpc(SendTo.Server)]
    public void OnMessageSentRpc(ulong _senderId, FixedString512Bytes _message)
    {
        var _character = characterManager.GetCharacter(_senderId);
        _character.messageLeft.Value -= 1;
        _character.hasSentMessageThisTurn.Value = true;
    }

    public void SwitchPanelOpen()
    {
        if (isPanelOpen)
        {
            ClosePanel();
        }
        else
        {
            TryOpenPanel();
        }
    }

    public void TryOpenPanel()
    {
        Character _localCharacter = characterManager.GetLocalCharacter(false);
        if (_localCharacter == null || _localCharacter.messageLeft.Value <= 0)
        {
            Diagnostics.Logs.GameLog.Info("message", "message.panel.refused", "reason", _localCharacter == null ? "no-local-character" : "none-left");
            return;
        }
        OpenPanel();
    }

    public void OpenPanel() => letter.Open();

    public void ClosePanel() => letter.RequestBack("panel");
}
