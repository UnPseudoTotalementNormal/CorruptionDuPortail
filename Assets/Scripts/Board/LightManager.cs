using System;
using DG.Tweening;
using GameLogic;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>
/// The light over the table (MainLight): its colour follows the phase of the game, its strength is what the others leave of it,
/// the vote candle as it burns down and the lamp that comes on over the table on the player's turn at night. The only one that
/// writes it: two of them at once would undo each other.
/// </summary>
public class LightManager : MonoBehaviour
{
    [SerializeField] private Light mainLight;
    [SerializeField] private Color baseLightColor;
    [SerializeField] private float colorTransitionDuration = 1f;
    [SerializeField] private GameManager gameManager;

    // Story 8.2 (Epic 8 / D2): the code depends on the narrow read slice, not the whole GameManager.
    // Unity can't serialize an interface, so the field stays concrete (lane A) and the property narrows
    // it — D-NFR6's compromise (spec §3 lane A). Reads route through Query.
    private IGameStateQuery Query => gameManager;

    private float? baseIntensity;
    private float candleShare = 1f;
    private float lampShare = 1f;

    /// <summary>What the vote candle leaves of the light over the table (1 = all of it).</summary>
    public float CandleShare
    {
        get => candleShare;
        set { candleShare = value; ApplyIntensity(); }
    }

    /// <summary>What the lamp over the table leaves of it on the player's turn at night (1 = all of it).</summary>
    public float LampShare
    {
        get => lampShare;
        set { lampShare = value; ApplyIntensity(); }
    }

    private void Awake()
    {
        Assert.IsNotNull(gameManager, "LightManager.gameManager is not wired — wire it in the composition root (GameScene/prefab).");
    }

    private void ApplyIntensity()
    {
        if (mainLight == null)
        {
            return; // the scene is going away
        }
        baseIntensity ??= mainLight.intensity;
        mainLight.intensity = baseIntensity.Value * candleShare * lampShare;
    }

    private void Start()
    {
        Query.currentGameStateIndex.OnValueChanged += OnGameStateChanged;
    }

    private void OnDestroy()
    {
        // Story 11.4 lifecycle hygiene: mirror the Start subscription (subscribe-in-X ⇒ unsubscribe-in-its-teardown).
        // This was the leak recorded in 6.1; it only bites on scene reload / play-restart (domain reload disabled).
        if (gameManager != null)
        {
            Query.currentGameStateIndex.OnValueChanged -= OnGameStateChanged;
        }
    }

    private void OnGameStateChanged(int _previousValue, int _newValue)
    {
        GameState _gameState = Query.GetGameState(_newValue);
        if (!_gameState || !_gameState.useLightColorOverride)
        {
            mainLight.DOColor(baseLightColor, colorTransitionDuration);
            return;
        }

        mainLight.DOColor(_gameState.lightColorOverride, colorTransitionDuration);
    }

    private void Reset()
    {
        mainLight = GetComponent<Light>();
        baseLightColor = mainLight.color;
    }
}
