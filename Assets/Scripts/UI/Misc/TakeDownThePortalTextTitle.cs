#region

using Characters;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using Diagnostics.Logs;
using GameLogic;
using GameLogic.GameStates;
using Localization;
using TMPro;
using Unity.Netcode;
using UnityEngine;

#endregion

/// <summary>"Abyss doit abattre le portail.": the name of the Anomaly really doing it, on every player's screen.</summary>
public class TakeDownThePortalTextTitle : MonoBehaviour
{
    [SerializeField] private TMP_Text textTitle;

    private TakeDownThePortalState state;

    public string ShownText => textTitle.text;

    private void Start()
    {
        state = (TakeDownThePortalState)GetComponentInParent<StateUI>().owningGameState;
        state.onStateStartClient += Refresh;
        Loc.LanguageChanged += Refresh; // the name is cut out of the translated role name: read again
        Refresh();
    }

    private void OnDestroy()
    {
        Loc.LanguageChanged -= Refresh;
        if (state != null)
        {
            state.onStateStartClient -= Refresh;
        }
    }

    private void Refresh()
    {
        // The prefab's sample sentence names Va'ahl: never left on screen (every client read it, whoever the Anomaly was).
        textTitle.text = string.Empty;
        ulong _carrierId = state.playingCarrierId;
        if (_carrierId == TakeDownThePortalState.NoCarrier)
        {
            return;
        }

        // Story 12.3: prefab-resident UI leaf (StateUI prefab) — a [SerializeField] can't ref the scene
        // CharacterManager, so it resolves through the sanctioned CompositionRoot.For(Singleton) instead of the
        // CharacterManager God-Object façade. Behaviour-identical (one production NM).
        Character _carrier = CompositionRoot.For(NetworkManager.Singleton).CharacterQuery.GetCharacter(_carrierId);
        if (_carrier == null || _carrier.role == null)
        {
            GameLog.Warn("portal", "portal.title.missing", "seat", _carrierId, "reason", _carrier == null ? "no-character" : "no-role");
            return;
        }

        string _roleName = _carrier.role.roleName.ToString();
        textTitle.SetLoc("{0} doit abattre le portail.", RoleNames.WithoutTitle(Loc.Tr(_roleName)));
        GameLog.Info("portal", "portal.title", "seat", _carrierId, "role", _roleName);
    }
}
