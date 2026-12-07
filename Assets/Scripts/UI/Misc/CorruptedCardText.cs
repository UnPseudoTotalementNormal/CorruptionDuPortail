#region

using Board;
using Characters;
using CorruptionDuPortail.Domain;
using DG.Tweening;
using GameLogic;
using TMPro;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.UI;
using Lotus = CorruptionDuPortail.Domain.CardPseudoMarks.Lotus;

#endregion

/// <summary>
/// A card's pseudo, for the local viewer (Wouh's idea of 2026-11-22, mockups lotus-pseudo v1: L1 in the top-right corner,
/// C2, S2, A2 without the drop). Its colour tells the camp the viewer knows (red Anomaly, gold Innocent, orange Loner,
/// pale when unknown); the corruption the viewer knows is a lotus in the card's top-right corner (rotten = corrupted,
/// green = healthy). It used to turn the pseudo red. The lotus blooms with a red glow when it turns rotten in front of
/// the viewer. Rules: <see cref="CardPseudoMarks"/>.
/// </summary>
public class CardCorruptedText : MonoBehaviour
{
    [Header("Pseudo colour per camp the viewer knows")]
    [SerializeField] private Color anomalyColor = new(0.72f, 0.16f, 0.18f, 1f);
    [SerializeField] private Color innocentColor = new(0.64705884f, 0.5372549f, 0.14901961f, 1f);
    [SerializeField] private Color lonerColor = new(0.74f, 0.42f, 0.13f, 1f);
    [SerializeField] private Color unknownColor = new(0.6f, 0.57f, 0.52f, 1f);

    [Header("Lotus in the card's top-right corner")]
    [SerializeField] private Sprite healthyLotus;
    [SerializeField] private Sprite corruptedLotus;
    [SerializeField] private Sprite glowSprite;
    [SerializeField] private Color glowColor = new(0.85f, 0.15f, 0.12f, 0.9f);
    [Tooltip("Parent of the lotus (the card side's canvas); its top-right corner is the anchor. Empty: the pseudo's holder.")]
    [SerializeField] private RectTransform lotusCorner;
    [Tooltip("The faction logo of this side, in the same corner: the lotus moves to its left while it shows.")]
    [SerializeField] private Image factionLogo;
    [Tooltip("Centre of the lotus from the top-right corner, faction logo hidden.")]
    [SerializeField] private Vector2 cornerPosition = new(-62f, -65f);
    [Tooltip("Centre of the lotus from the top-right corner, left of a shown faction logo.")]
    [SerializeField] private Vector2 besideLogoPosition = new(-166f, -65f);
    [SerializeField] private float lotusSize = 90f;

    private Card card;
    private TMP_Text tmpText;
    private Image lotusImage;
    private Image glowImage;
    private Sequence bloom;
    private Character boundCharacter;
    private Lotus shownLotus = Lotus.None;
    private Lotus loggedLotus = Lotus.None;
    private bool isBackSide;
    private bool hasShown;
    private bool pseudoShown;

    private void Awake()
    {
        tmpText = GetComponent<TMP_Text>();
        card = GetComponentInParent<Card>();
        // The back of the card carries the same pseudo and lotus: only the front one writes the log line.
        isBackSide = gameObject.name.StartsWith("Back");
        Assert.IsNotNull(card, "Card component is missing in the parent object");
    }

    private void Start()
    {
        card.onCardSetInfo += Bind;
        if (card.characterInfo != null) Bind(card.characterInfo);
    }

    private void OnDestroy()
    {
        bloom?.Kill();
        if (card == null) return;
        card.onCardSetInfo -= Bind;
        Unbind();
    }

    // The pseudo is emptied while the role is shown alone: the lotus goes with it. A string check, no allocation.
    private void LateUpdate()
    {
        if (lotusImage != null && lotusImage.enabled)
        {
            Vector2 _at = LogoShown() ? besideLogoPosition : cornerPosition;
            if (lotusImage.rectTransform.anchoredPosition != _at)
            {
                lotusImage.rectTransform.anchoredPosition = _at;
                glowImage.rectTransform.anchoredPosition = _at;
            }
        }
        bool _shown = !string.IsNullOrEmpty(tmpText.text);
        if (_shown == pseudoShown) return;
        pseudoShown = _shown;
        Refresh();
    }

    private void Bind(Character _character)
    {
        // The card sets its info again on every refresh: same player = same lotus, nothing to redraw or log.
        if (_character != null && _character == boundCharacter) { Refresh(); return; }
        Unbind();
        boundCharacter = _character;
        if (_character == null) return;
        card.GameInfoRevealer.onCharacterInfoRevealedChanged += Refresh;
        _character.isCorrupted.OnValueChanged += OnFlagChanged;
        _character.isKnownChosen.OnValueChanged += OnFlagChanged;
        _character.onRoleUpdated += Refresh;
        hasShown = false;
        Refresh();
    }

    private void Unbind()
    {
        if (boundCharacter == null) return;
        if (card.GameInfoRevealer != null) card.GameInfoRevealer.onCharacterInfoRevealedChanged -= Refresh;
        boundCharacter.isCorrupted.OnValueChanged -= OnFlagChanged;
        boundCharacter.isKnownChosen.OnValueChanged -= OnFlagChanged;
        boundCharacter.onRoleUpdated -= Refresh;
        boundCharacter = null;
    }

    private void OnFlagChanged(bool _previous, bool _current) => Refresh();

    private void Refresh()
    {
        Character _character = card.characterInfo;
        if (_character == null || card.GameInfoRevealer == null) return;
        CharacterInfoReveal _info = card.GameInfoRevealer.GetCharacterInfo(_character.ownerClientId.Value);
        Role _role = _character.GetRole();
        FactionType _trueFaction = _role != null ? _role.factionType : FactionType.unknown;
        FactionType _shownFaction = card.roleInfo != null ? card.roleInfo.factionType : _trueFaction;

        FactionType _known = CardPseudoMarks.KnownFaction(_info.isRoleRevealed > RevealLevel.False, _shownFaction,
            _character.isKnownChosen.Value);
        tmpText.color = ColorOf(_known);

        Lotus _lotus = CardPseudoMarks.LotusFor(_info.isCorruptRevealed > RevealLevel.False, _character.isCorrupted.Value,
            _trueFaction, _known);
        // Logged only when what the card tells changes, once per card (front side): not when the card is drawn again nor
        // when the pseudo is hidden a moment (role shown alone). Those lines flooded the "board" per-minute cap.
        if (_lotus != loggedLotus && !isBackSide)
            Diagnostics.Logs.GameLog.Info("board", "card.lotus", "player", _character.ownerClientId.Value,
                "lotus", _lotus.ToString(), "was", loggedLotus.ToString(), "camp", _known.ToString(),
                "bloom", hasShown && _lotus == Lotus.Corrupted);
        loggedLotus = _lotus;

        if (!pseudoShown) _lotus = Lotus.None;
        if (hasShown && _lotus == shownLotus) return;

        // Bloom only when it turns rotten in front of the viewer, never when the card is first drawn.
        bool _bloom = hasShown && _lotus == Lotus.Corrupted;
        shownLotus = _lotus;
        hasShown = true;
        ShowLotus(_lotus, _bloom);
    }

    private Color ColorOf(FactionType _faction) => _faction switch
    {
        FactionType.anomaly => anomalyColor,
        FactionType.chosen => innocentColor,
        FactionType.marginal => lonerColor,
        _ => unknownColor,
    };

    private void ShowLotus(Lotus _lotus, bool _bloom)
    {
        bloom?.Kill();
        Sprite _sprite = _lotus == Lotus.Corrupted ? corruptedLotus : _lotus == Lotus.Healthy ? healthyLotus : null;
        if (_sprite == null)
        {
            if (lotusImage != null) lotusImage.enabled = false;
            if (glowImage != null) glowImage.enabled = false;
            return;
        }
        EnsureImages();
        Vector2 _at = LogoShown() ? besideLogoPosition : cornerPosition;
        lotusImage.rectTransform.anchoredPosition = _at;
        glowImage.rectTransform.anchoredPosition = _at;
        lotusImage.sprite = _sprite;
        lotusImage.enabled = true;
        lotusImage.rectTransform.localScale = Vector3.one;
        glowImage.enabled = false;
        if (!_bloom) return;

        // A2: grows past its size in 0.35 s, settles in 0.15 s, a red glow rises and fades behind it. No drop (his vote).
        lotusImage.rectTransform.localScale = Vector3.zero;
        glowImage.enabled = glowSprite != null;
        glowImage.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
        bloom = DOTween.Sequence()
            .Append(lotusImage.rectTransform.DOScale(1.18f, 0.35f).SetEase(Ease.OutCubic))
            .Append(lotusImage.rectTransform.DOScale(1f, 0.15f).SetEase(Ease.InOutSine))
            .Insert(0f, glowImage.DOFade(glowColor.a, 0.25f))
            .Insert(0.25f, glowImage.DOFade(0f, 0.6f))
            .OnComplete(() => { if (glowImage != null) glowImage.enabled = false; })
            .SetLink(gameObject);
    }

    private bool LogoShown() => factionLogo != null && factionLogo.isActiveAndEnabled && factionLogo.sprite != null
                                && factionLogo.color.a > 0.01f;

    private void EnsureImages()
    {
        if (lotusImage != null) return;
        RectTransform _corner = lotusCorner != null ? lotusCorner : (RectTransform)transform.parent;
        glowImage = NewImage("PseudoLotusGlow", _corner, lotusSize * 2.4f);
        glowImage.sprite = glowSprite;
        lotusImage = NewImage("PseudoLotus", _corner, lotusSize);
        lotusImage.preserveAspect = true;
    }

    private Image NewImage(string _name, RectTransform _parent, float _size)
    {
        var _go = new GameObject(_name, typeof(RectTransform), typeof(Image));
        var _rect = (RectTransform)_go.transform;
        _rect.SetParent(_parent, false);
        _rect.anchorMin = _rect.anchorMax = new Vector2(1f, 1f);
        _rect.pivot = new Vector2(0.5f, 0.5f);
        _rect.sizeDelta = new Vector2(_size, _size);
        _rect.anchoredPosition = cornerPosition;
        var _image = _go.GetComponent<Image>();
        _image.raycastTarget = false;
        _image.enabled = false;
        return _image;
    }
}
