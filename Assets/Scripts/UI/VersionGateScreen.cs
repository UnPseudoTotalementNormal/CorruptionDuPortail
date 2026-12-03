using System;
using CorruptionDuPortail.Domain;
using CorruptionDuPortail.Domain.Localization;
using Cysharp.Threading.Tasks;
using Diagnostics.Logs;
using Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The main menu's blocking notice (maquettes version-obsolete v1, votes A1 + B1, 2026-12-03): the menu background
/// darkened under the title, the message and the buttons as words in IM Fell, like the pause menu. Shows the anti-crack
/// version check (checking, obsolete build = only « Quitter », minimum unreadable = « Réessayer » + « Quitter ») and the
/// Steam notice (« Steam n'est pas lancé »), which took the same look. Built in code over everything else (own overlay
/// canvas), so no menu button can be reached behind it. Created by <see cref="LoginMenu"/>; MainMenu finds it in the scene.
/// </summary>
public class VersionGateScreen : MonoBehaviour
{
    public const string CheckingMessage = "Vérification de la version"; // loc
    public const string ObsoleteMessage = "Cette version du jeu n'est plus à jour. Télécharge la dernière version pour jouer."; // loc
    public const string UnreachableMessage = "Impossible de vérifier la version du jeu. Vérifie ta connexion, puis réessaie."; // loc

    private static readonly Color Ink = new Color32(0xf1, 0xe2, 0xc6, 0xff);
    private static readonly Color Hover = new Color32(0xe8, 0xa3, 0x3c, 0xff);

    private enum State { Hidden, Checking, Obsolete, Unreachable, Steam }

    private State state = State.Hidden;
    private Canvas canvas;
    private TMP_Text message;
    private Button retryButton;
    private Button quitButton;
    private Action retry;
    private int dots;
    private float nextDot;

    public static VersionGateScreen Create(Sprite background, TMP_FontAsset font)
    {
        var _root = new GameObject("VersionGateScreen", typeof(RectTransform));
        var _screen = _root.AddComponent<VersionGateScreen>();
        _screen.Build(background, font);
        return _screen;
    }

    /// <summary>
    /// Checks the minimum version, then runs <paramref name="onAllowed"/>. At launch the « Vérification » state shows while it
    /// waits; on a menu click nothing shows unless the build is refused (no flash on every click).
    /// </summary>
    public void Gate(string moment, bool showChecking, Action onAllowed)
    {
        if (MinimumVersionCheck.IsExempt)
        {
            onAllowed?.Invoke();
            return;
        }
        GateAsync(moment, showChecking, onAllowed).Forget();
    }

    private async UniTaskVoid GateAsync(string moment, bool showChecking, Action onAllowed)
    {
        if (showChecking)
        {
            Show(State.Checking, null);
        }
        MinimumVersionGate.Verdict _verdict = await MinimumVersionCheck.Run(moment);
        if (this == null)
        {
            return; // the menu scene was left meanwhile
        }
        switch (_verdict)
        {
            case MinimumVersionGate.Verdict.Allowed:
                Hide();
                onAllowed?.Invoke();
                break;
            case MinimumVersionGate.Verdict.Obsolete:
                Show(State.Obsolete, null);
                break;
            default:
                Show(State.Unreachable, () => GateAsync("retry", true, onAllowed).Forget());
                break;
        }
    }

    public void ShowSteamNotice(Action onRetry) => Show(State.Steam, onRetry);

    public void Hide()
    {
        state = State.Hidden;
        canvas.enabled = false;
    }

    private void Show(State _state, Action onRetry)
    {
        state = _state;
        retry = onRetry;
        canvas.enabled = true;
        retryButton.gameObject.SetActive(_state == State.Unreachable || _state == State.Steam);
        quitButton.gameObject.SetActive(_state != State.Checking);
        dots = 0;
        Write();
    }

    private void Write()
    {
        message.text = state switch
        {
            State.Checking => Loc.Tr(CheckingMessage) + new string('.', dots),
            State.Obsolete => Loc.Tr(ObsoleteMessage),
            State.Unreachable => Loc.Tr(UnreachableMessage),
            State.Steam => Loc.Tr(Network.Steam.SteamRuntime.NotRunningMessage),
            _ => string.Empty,
        };
        retryButton.GetComponentInChildren<TMP_Text>(true).text = Loc.Tr("Réessayer");
        quitButton.GetComponentInChildren<TMP_Text>(true).text = Loc.Tr("Quitter");
    }

    private void Update()
    {
        if (state != State.Checking || Time.unscaledTime < nextDot)
        {
            return;
        }
        nextDot = Time.unscaledTime + 0.3f;
        dots = (dots + 1) % 4;
        Write();
    }

    private void OnEnable() => Loc.LanguageChanged += Write;

    private void OnDisable() => Loc.LanguageChanged -= Write;

    private void OnRetryClicked()
    {
        GameLog.Info("net", "version.screen.retry", "state", state.ToString());
        Action _retry = retry;
        _retry?.Invoke();
    }

    private void OnQuitClicked()
    {
        GameLog.Info("net", "version.screen.quit", "state", state.ToString());
        Application.Quit();
    }

    private void Build(Sprite background, TMP_FontAsset font)
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 2000; // over the login canvas (1000) and every menu panel
        var _scaler = gameObject.AddComponent<CanvasScaler>();
        _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        _scaler.referenceResolution = new Vector2(1600, 900);
        _scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        Image _bg = Stretch(new GameObject("Background", typeof(RectTransform)).AddComponent<Image>());
        _bg.sprite = background;
        _bg.color = background != null ? Color.white : Color.black;

        // Darkened, lighter over the title (top 60 %) and almost black under it, where the words are (maquette A1).
        Image _shade = Stretch(new GameObject("Shade", typeof(RectTransform)).AddComponent<Image>());
        _shade.sprite = ShadeSprite();

        message = Text("Message", font, 44, new Vector2(260, 600), new Vector2(1340, 740));
        message.alignment = TextAlignmentOptions.Top;

        var _row = new GameObject("Buttons", typeof(RectTransform));
        _row.transform.SetParent(transform, false);
        var _rowRect = (RectTransform)_row.transform;
        Place(_rowRect, new Vector2(300, 760), new Vector2(1300, 830));
        var _layout = _row.AddComponent<HorizontalLayoutGroup>();
        _layout.spacing = 90;
        _layout.childAlignment = TextAnchor.MiddleCenter;
        _layout.childControlWidth = true;
        _layout.childControlHeight = true;
        _layout.childForceExpandWidth = false;
        retryButton = WordButton(_rowRect, font, OnRetryClicked);
        quitButton = WordButton(_rowRect, font, OnQuitClicked);

        Hide();
    }

    private T Stretch<T>(T graphic) where T : Graphic
    {
        graphic.transform.SetParent(transform, false);
        var _rect = (RectTransform)graphic.transform;
        _rect.anchorMin = Vector2.zero;
        _rect.anchorMax = Vector2.one;
        _rect.offsetMin = Vector2.zero;
        _rect.offsetMax = Vector2.zero;
        return graphic;
    }

    /// <summary>Places a rect by its corners in the 1600 × 900 reference, measured from the top left.</summary>
    private static void Place(RectTransform rect, Vector2 topLeft, Vector2 bottomRight)
    {
        rect.anchorMin = new Vector2(topLeft.x / 1600f, 1f - bottomRight.y / 900f);
        rect.anchorMax = new Vector2(bottomRight.x / 1600f, 1f - topLeft.y / 900f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private TMP_Text Text(string name, TMP_FontAsset font, float size, Vector2 topLeft, Vector2 bottomRight)
    {
        var _text = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        _text.transform.SetParent(transform, false);
        Place((RectTransform)_text.transform, topLeft, bottomRight);
        _text.font = font;
        _text.fontSize = size;
        _text.color = Ink;
        _text.alignment = TextAlignmentOptions.Center;
        _text.textWrappingMode = TextWrappingModes.Normal;
        _text.raycastTarget = false;
        return _text;
    }

    private static Button WordButton(RectTransform row, TMP_FontAsset font, Action onClick)
    {
        var _text = new GameObject("Word", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        _text.transform.SetParent(row, false);
        _text.font = font;
        _text.fontSize = 50;
        _text.color = Color.white; // the button's tint gives the ink and hover colours
        _text.alignment = TextAlignmentOptions.Center;
        _text.textWrappingMode = TextWrappingModes.NoWrap;
        var _button = _text.gameObject.AddComponent<Button>();
        _button.targetGraphic = _text;
        ColorBlock _colors = _button.colors;
        _colors.normalColor = Ink;
        _colors.highlightedColor = Hover;
        _colors.selectedColor = Ink;
        _colors.pressedColor = Hover * 0.8f;
        _colors.colorMultiplier = 1f;
        _colors.fadeDuration = 0.08f;
        _button.colors = _colors;
        _button.onClick.AddListener(() => onClick());
        return _button;
    }

    private static Sprite ShadeSprite()
    {
        const int Height = 64;
        var _tex = new Texture2D(1, Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int _y = 0; _y < Height; _y++)
        {
            float _fromTop = 1f - (_y + 0.5f) / Height; // 0 at the top of the screen
            float _alpha = Mathf.Lerp(0.35f, 0.88f, Mathf.InverseLerp(0.6f, 0.71f, _fromTop));
            _tex.SetPixel(0, _y, new Color(0.03f, 0.016f, 0.008f, _alpha));
        }
        _tex.Apply();
        return Sprite.Create(_tex, new Rect(0, 0, 1, Height), new Vector2(0.5f, 0.5f));
    }
}
