using System;
using SurvivorIO.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Interactive upgrade option card inside the Level-Up Draft modal.
    /// Supports normal upgrades and pulsing EVO highlights driven by Time.unscaledDeltaTime while paused.
    /// </summary>
    public sealed class UpgradeCardUI : MonoBehaviour
    {
        [Header("Card Core")]
        [SerializeField] private Button selectButton;
        [SerializeField] private Image cardBackground;
        [SerializeField] private Sprite normalCardSprite;
        [SerializeField] private Sprite evoCardSprite;
        [SerializeField] private Color normalCardTint = Color.white;
        [SerializeField] private Color evoCardTint = new Color(1f, 0.94f, 0.72f, 1f);
        [SerializeField] private Image evoGlowOverlay;

        [Header("Content")]
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text descriptionText;

        [Header("Badge")]
        [SerializeField] private GameObject badgeRoot;
        [SerializeField] private Image badgeBackground;
        [SerializeField] private TMP_Text badgeText;
        [SerializeField] private Color newBadgeColor = new Color(0.16f, 0.78f, 0.42f, 1f);
        [SerializeField] private Color levelBadgeColor = new Color(0.20f, 0.56f, 0.96f, 1f);
        [SerializeField] private Color evoBadgeColor = new Color(0.95f, 0.24f, 0.22f, 1f);

        [Header("Star Pips (5)")]
        [SerializeField] private Image[] starImages;
        [SerializeField] private Sprite starFilledSprite;
        [SerializeField] private Sprite starEmptySprite;
        [SerializeField] private Color starFilledColor = new Color(1f, 0.85f, 0.20f, 1f);
        [SerializeField] private Color starEmptyColor = new Color(0.35f, 0.38f, 0.46f, 0.65f);
        [SerializeField] private Color starEvoColor = new Color(1f, 0.32f, 0.22f, 1f);

        [Header("Synergy Indicator")]
        [SerializeField] private GameObject synergyRoot;
        [SerializeField] private Image synergyIconImage;

        [Header("EVO Pulse Animation")]
        [SerializeField] private float evoPulseSpeed = 5.5f;
        [SerializeField] private float evoScaleAmplitude = 0.032f;
        [SerializeField] private float evoBadgeScaleAmplitude = 0.10f;

        private readonly char[] _badgeBuffer = new char[12];
        private int _cardIndex = -1;
        private Action<int> _onSelected;
        private bool _isEvoHighlighted;
        private float _pulsePhase;

        private void OnEnable()
        {
            if (selectButton != null)
            {
                selectButton.onClick.AddListener(HandleClicked);
            }
        }

        private void OnDisable()
        {
            if (selectButton != null)
            {
                selectButton.onClick.RemoveListener(HandleClicked);
            }

            ResetPulseVisuals();
        }

        private void Update()
        {
            if (!_isEvoHighlighted)
            {
                return;
            }

            _pulsePhase += Time.unscaledDeltaTime * evoPulseSpeed;
            float wave = 0.5f + 0.5f * Mathf.Sin(_pulsePhase);

            float cardScale = 1f + wave * evoScaleAmplitude;
            transform.localScale = new Vector3(cardScale, cardScale, 1f);

            if (badgeRoot != null)
            {
                float badgeScale = 1f + wave * evoBadgeScaleAmplitude;
                badgeRoot.transform.localScale = new Vector3(badgeScale, badgeScale, 1f);
            }

            if (evoGlowOverlay != null)
            {
                Color c = evoGlowOverlay.color;
                c.a = Mathf.Lerp(0.30f, 0.85f, wave);
                evoGlowOverlay.color = c;
            }
        }

        public void SetupReferences(
            Button button,
            Image background,
            Sprite normalSprite,
            Sprite evoSprite,
            Image icon,
            TMP_Text title,
            TMP_Text description,
            GameObject badgeContainer,
            Image badgeBg,
            TMP_Text badgeLabel,
            Image[] stars,
            Sprite filledStarSprite,
            Sprite emptyStarSprite,
            GameObject synergyContainer,
            Image synergyIcon,
            Image glowOverlay = null)
        {
            if (Application.isPlaying && isActiveAndEnabled && selectButton != null)
            {
                selectButton.onClick.RemoveListener(HandleClicked);
            }

            selectButton = button;
            cardBackground = background;
            normalCardSprite = normalSprite;
            evoCardSprite = evoSprite;
            iconImage = icon;
            titleText = title;
            descriptionText = description;
            badgeRoot = badgeContainer;
            badgeBackground = badgeBg;
            badgeText = badgeLabel;
            starImages = stars;
            starFilledSprite = filledStarSprite;
            starEmptySprite = emptyStarSprite;
            synergyRoot = synergyContainer;
            synergyIconImage = synergyIcon;
            evoGlowOverlay = glowOverlay;

            if (Application.isPlaying && isActiveAndEnabled && selectButton != null)
            {
                selectButton.onClick.AddListener(HandleClicked);
            }
        }

        public void Bind(int index, in UpgradeOption option, Action<int> onSelected)
        {
            _cardIndex = index;
            _onSelected = onSelected;
            _isEvoHighlighted = option.isEvo || option.kind == UpgradeKind.WeaponEvo;
            _pulsePhase = 0f;

            ResetPulseVisuals();

            if (cardBackground != null)
            {
                Sprite chosenSprite = _isEvoHighlighted
                    ? (evoCardSprite != null ? evoCardSprite : normalCardSprite)
                    : normalCardSprite;

                if (chosenSprite != null)
                {
                    cardBackground.sprite = chosenSprite;
                }

                cardBackground.color = _isEvoHighlighted ? evoCardTint : normalCardTint;
            }

            if (evoGlowOverlay != null)
            {
                evoGlowOverlay.gameObject.SetActive(_isEvoHighlighted);
            }

            if (iconImage != null)
            {
                iconImage.sprite = option.icon;
                iconImage.enabled = option.icon != null;
            }

            if (titleText != null)
            {
                titleText.text = option.title ?? string.Empty;
            }

            if (descriptionText != null)
            {
                descriptionText.text = option.description ?? string.Empty;
            }

            ApplyBadge(in option);
            ApplyStars(in option);
            ApplySynergy(in option);
        }

        private void ApplyBadge(in UpgradeOption option)
        {
            if (badgeRoot != null)
            {
                badgeRoot.SetActive(true);
            }

            if (_isEvoHighlighted)
            {
                if (badgeBackground != null) badgeBackground.color = evoBadgeColor;
                if (badgeText != null) badgeText.text = "EVO!";
                return;
            }

            bool isNew = option.kind == UpgradeKind.NewWeapon || option.kind == UpgradeKind.NewPassive;
            if (isNew)
            {
                if (badgeBackground != null) badgeBackground.color = newBadgeColor;
                if (badgeText != null) badgeText.text = "NEW";
                return;
            }

            if (badgeBackground != null) badgeBackground.color = levelBadgeColor;
            if (badgeText != null)
            {
                int len = FastCharFormatter.WritePrefixInt(_badgeBuffer, "LV ", Mathf.Max(1, option.targetLevel));
                badgeText.SetCharArray(_badgeBuffer, 0, len);
            }
        }

        private void ApplyStars(in UpgradeOption option)
        {
            if (starImages == null || starImages.Length == 0)
            {
                return;
            }

            int totalStars = starImages.Length;
            int filledCount = _isEvoHighlighted
                ? totalStars
                : Mathf.Clamp(option.targetLevel, 0, totalStars);

            for (int i = 0; i < totalStars; i++)
            {
                Image star = starImages[i];
                if (star == null)
                {
                    continue;
                }

                bool isFilled = i < filledCount;
                if (isFilled)
                {
                    if (starFilledSprite != null) star.sprite = starFilledSprite;
                    star.color = _isEvoHighlighted ? starEvoColor : starFilledColor;
                }
                else
                {
                    if (starEmptySprite != null) star.sprite = starEmptySprite;
                    star.color = starEmptyColor;
                }
            }
        }

        private void ApplySynergy(in UpgradeOption option)
        {
            bool hasSynergy = option.synergyIcon != null;

            if (synergyRoot != null)
            {
                synergyRoot.SetActive(hasSynergy);
            }

            if (synergyIconImage != null)
            {
                synergyIconImage.sprite = option.synergyIcon;
                synergyIconImage.enabled = hasSynergy;
            }
        }

        private void ResetPulseVisuals()
        {
            transform.localScale = Vector3.one;
            if (badgeRoot != null)
            {
                badgeRoot.transform.localScale = Vector3.one;
            }
        }

        private void HandleClicked()
        {
            if (_cardIndex >= 0 && _onSelected != null)
            {
                _onSelected.Invoke(_cardIndex);
            }
        }
    }
}
