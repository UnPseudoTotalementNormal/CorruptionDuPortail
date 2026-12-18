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
/// the viewer. The Innocent logo is that green lotus (mockups icones-factions v1, I2): on a known Innocent's card the logo
/// itself turns rotten instead of a second lotus beside it; a known Loner's logo rusts the same way (v2, R3). Rules: <see cref="CardPseudoMarks"/>.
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
    [Tooltip("The Loner logo once corrupted (mockups icones-factions v2, R3): the logo itself rusts instead of a lotus beside it.")]
    [SerializeField] private Sprite rustedLonerLogo;
    [Tooltip("Holds the logo's place when the viewer knows the corruption but not the camp (mockups icones-factions v3, D1 with a question mark): the lotus goes beside it.")]
    [SerializeField] private Sprite unknownCampLogo;
    [SerializeField] private Color glowColor = new(0.85f, 0.15f, 0.12f, 0.9f);
    [Tooltip("Parent of the lotus (the card side's canvas); its top-right corner is the anchor. Empty: the pseudo's holder.")]
    [SerializeField] private RectTransform lotusCorner;
    [Tooltip("The faction logo of this side, in the same corner: the lotus moves to its left while it shows, or the logo itself tells the corruption on a known Innocent or Loner.")]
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
    private Image unknownCampImage;
    private Sequence bloom;
    private Character boundCharacter;
    private Lotus shownLotus = Lotus.None;
    private Lotus loggedLotus = Lotus.None;
    private bool shownInLogo;
    private FactionType shownFaction = FactionType.unknown;
    private bool loggedInLogo;
    private bool merged;
    private Sprite logoBeforeSwap;
    private RectTransform bloomTarget;
    private Vector3 bloomTargetScale = Vector3.one;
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
        KillBloom();
        if (card == null) return;
        card.onCardSetInfo -= Bind;
        Unbind();
    }

    // The pseudo is emptied while the role is shown alone: the lotus goes with it. A string check, no allocation.
    // The faction logo is set by the card's own updaters at any time: the lotus follows it here, every frame, cheaply.
    private void LateUpdate()
    {
        bool _shown = !string.IsNullOrEmpty(tmpText.text);
        if (_shown != pseudoShown)
        {
            pseudoShown = _shown;
            Refresh();
        }
        if (hasShown) Apply();
    }

    /// <summary>Puts the lotus where it belongs this frame: inside the Innocent logo (I2), else beside the logo or alone in
    /// the corner. Idempotent.</summary>
    private void Apply()
    {
        bool _logo = LogoShown();
        bool _merged = shownInLogo && _logo;
        if (_merged != merged)
        {
            merged = _merged;
            KillBloom();
        }
        SyncLogoSprite(_merged);

        bool _separate = shownLotus != Lotus.None && !_merged && pseudoShown;
        // D1: the camp is unknown, so the logo's place is empty; the "?" medallion fills it and the lotus goes beside it.
        bool _unknownCamp = _separate && !_logo && CardPseudoMarks.UnknownCampMedallion(shownFaction, shownLotus)
                            && unknownCampLogo != null && factionLogo != null;
        ShowUnknownCamp(_unknownCamp);
        if (!_separate)
        {
            if (lotusImage != null) lotusImage.enabled = false;
            return;
        }
        EnsureImages();
        Vector2 _at = _logo || _unknownCamp ? besideLogoPosition : cornerPosition;
        if (lotusImage.rectTransform.anchoredPosition != _at)
        {
            lotusImage.rectTransform.anchoredPosition = _at;
            glowImage.rectTransform.anchoredPosition = _at;
        }
        Sprite _sprite = LotusSprite(shownLotus);
        if (lotusImage.sprite != _sprite) lotusImage.sprite = _sprite;
        lotusImage.enabled = true;
    }

    // The "?" medallion is our own image, a twin of the faction logo (same place, size, scale and lit material), so the
    // card's updaters that switch the logo on and off never fight with it.
    private void ShowUnknownCamp(bool _show)
    {
        if (!_show)
        {
            if (unknownCampImage != null) unknownCampImage.enabled = false;
            return;
        }
        if (unknownCampImage == null)
        {
            RectTransform _logo = factionLogo.rectTransform;
            var _go = new GameObject("UnknownCampLogo", typeof(RectTransform), typeof(Image));
            var _rect = (RectTransform)_go.transform;
            _rect.SetParent(_logo.parent, false);
            _rect.SetSiblingIndex(_logo.GetSiblingIndex() + 1);
            _rect.anchorMin = _logo.anchorMin;
            _rect.anchorMax = _logo.anchorMax;
            _rect.pivot = _logo.pivot;
            _rect.sizeDelta = _logo.sizeDelta;
            _rect.anchoredPosition = _logo.anchoredPosition;
            _rect.localScale = _logo.localScale;
            unknownCampImage = _go.GetComponent<Image>();
            unknownCampImage.sprite = unknownCampLogo;
            unknownCampImage.material = factionLogo.material;
            unknownCampImage.preserveAspect = true;
            unknownCampImage.raycastTarget = false;
        }
        unknownCampImage.enabled = true;
    }

    // The logo shows the lotus while merged, and gets its own sprite back after (the updaters may also rewrite it).
    private void SyncLogoSprite(bool _merged)
    {
        if (factionLogo == null) return;
        Sprite _current = factionLogo.sprite;
        bool _ours = _current != null && (_current == healthyLotus || _current == corruptedLotus || _current == rustedLonerLogo);
        if (_merged)
        {
            if (!_ours) logoBeforeSwap = _current;
            // A healthy Loner keeps its own logo; every other merged state shows the sprite that tells the corruption.
            Sprite _want = LogoSprite();
            if (_want == null) _want = logoBeforeSwap;
            if (_want != null && _current != _want) factionLogo.sprite = _want;
        }
        else if (_ours && logoBeforeSwap != null)
        {
            factionLogo.sprite = logoBeforeSwap;
        }
    }

    // The sprite the merged logo shows: the Innocent logo is the lotus itself, the Loner logo rusts (null = its own).
    private Sprite LogoSprite() => shownFaction == FactionType.marginal
        ? (shownLotus == Lotus.Corrupted ? rustedLonerLogo : null)
        : LotusSprite(shownLotus);

    private Sprite LotusSprite(Lotus _lotus) =>
        _lotus == Lotus.Corrupted ? corruptedLotus : _lotus == Lotus.Healthy ? healthyLotus : null;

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
        bool _inLogo = CardPseudoMarks.LotusInLogo(_known, _lotus);
        // Logged only when what the card tells changes, once per card (front side): not when the card is drawn again nor
        // when the pseudo is hidden a moment (role shown alone). Those lines flooded the "board" per-minute cap.
        if ((_lotus != loggedLotus || _inLogo != loggedInLogo) && !isBackSide)
            Diagnostics.Logs.GameLog.Info("board", "card.lotus", "player", _character.ownerClientId.Value,
                "lotus", _lotus.ToString(), "was", loggedLotus.ToString(), "camp", _known.ToString(),
                "inLogo", _inLogo, "unknownCamp", CardPseudoMarks.UnknownCampMedallion(_known, _lotus), "bloom", hasShown && _lotus == Lotus.Corrupted && loggedLotus != Lotus.Corrupted);
        loggedLotus = _lotus;
        loggedInLogo = _inLogo;

        // The lotus inside the Innocent logo stays with the logo while the pseudo hides; the one beside it goes.
        if (!pseudoShown && !_inLogo) _lotus = Lotus.None;
        if (hasShown && _lotus == shownLotus && _inLogo == shownInLogo && _known == shownFaction) return;

        // Bloom only when it turns rotten in front of the viewer, never when the card is first drawn.
        bool _bloom = hasShown && _lotus == Lotus.Corrupted && shownLotus != Lotus.Corrupted;
        shownLotus = _lotus;
        shownInLogo = _inLogo;
        shownFaction = _known;
        hasShown = true;
        KillBloom();
        Apply();
        if (_bloom) Bloom();
    }

    private Color ColorOf(FactionType _faction) => _faction switch
    {
        FactionType.anomaly => anomalyColor,
        FactionType.chosen => innocentColor,
        FactionType.marginal => lonerColor,
        _ => unknownColor,
    };

    // A2: grows past its size in 0.35 s, settles in 0.15 s, a red glow rises and fades behind it. No drop (his vote).
    // The lotus that blooms is the Innocent logo itself when merged (I2), else the lotus image.
    private void Bloom()
    {
        RectTransform _target = merged && factionLogo != null ? factionLogo.rectTransform
            : lotusImage != null && lotusImage.enabled ? lotusImage.rectTransform : null;
        if (_target == null) return;
        EnsureImages();
        // The glow rises behind the lotus that blooms: just under the logo when merged, under the lotus image otherwise.
        RectTransform _glow = glowImage.rectTransform;
        if (merged)
        {
            _glow.SetParent(factionLogo.transform.parent, true);
            _glow.SetSiblingIndex(factionLogo.transform.GetSiblingIndex());
            _glow.position = factionLogo.rectTransform.TransformPoint(factionLogo.rectTransform.rect.center);
        }
        else
        {
            _glow.SetParent(lotusImage.transform.parent, true);
            _glow.SetSiblingIndex(lotusImage.transform.GetSiblingIndex());
            _glow.anchoredPosition = lotusImage.rectTransform.anchoredPosition;
        }
        // The logo has its own scale in the prefab (1.26): the bloom grows to it, never to 1.
        bloomTarget = _target;
        bloomTargetScale = _target.localScale;
        _target.localScale = Vector3.zero;
        glowImage.enabled = glowSprite != null;
        glowImage.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
        bloom = DOTween.Sequence()
            .Append(_target.DOScale(bloomTargetScale * 1.18f, 0.35f).SetEase(Ease.OutCubic))
            .Append(_target.DOScale(bloomTargetScale, 0.15f).SetEase(Ease.InOutSine))
            .Insert(0f, glowImage.DOFade(glowColor.a, 0.25f))
            .Insert(0.25f, glowImage.DOFade(0f, 0.6f))
            .OnComplete(() => { if (glowImage != null) glowImage.enabled = false; bloomTarget = null; })
            .SetLink(gameObject);
    }

    // A bloom cut short leaves its target at its own size and the glow out (the logo is not ours to leave shrunk).
    private void KillBloom()
    {
        bloom?.Kill();
        bloom = null;
        if (bloomTarget != null) bloomTarget.localScale = bloomTargetScale;
        bloomTarget = null;
        if (glowImage != null) glowImage.enabled = false;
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
        // The lotus takes the room's light like the logo beside it (Poyo, 2026-12-18: every icon is lit, else it glows
        // out of the dark card). The red glow stays unlit: it is a light itself.
        if (factionLogo != null) lotusImage.material = factionLogo.material;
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
