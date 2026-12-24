#region

using Network;
using Network.Steam;
using TMPro;
using UnityEngine;

#endregion

public class GameCodeText : MonoBehaviour
{
    private const float FadeSeconds = 0.16f; // the book's own fade in

    private TMP_Text _text;

    // The open role book (a card of the lobby tablet) would cut the code in half: it leaves the book the room, like the
    // vote's number (VoteStateUI).
    private void Update()
    {
        _text.alpha = Mathf.MoveTowards(_text.alpha, UI.RoleBook.RoleBookController.IsOnScreen ? 0f : 1f, Time.unscaledDeltaTime / FadeSeconds);
    }

    private void Awake() => _text = GetComponent<TMP_Text>();

    private void Start()
    {
        _text.text = GameCode.gameCode;
        // Steam build: "Inviter des amis" under the code (no-op in the Relay build).
        SteamInviteButton.AddUnder(transform as RectTransform);
    }
}
