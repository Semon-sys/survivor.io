using System;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Reusable visual tile for displaying an equipment instance, reward currency, or empty gear slot.
    /// Supports rarity frame coloring, item sprite, S-Grade badge, level/quantity label, equipped badge, and click callback.
    /// </summary>
    public sealed class MetaItemSlotUI : MonoBehaviour
    {
        [SerializeField] private Image frameImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private GameObject sGradeBadge;
        [SerializeField] private TMP_Text primaryLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private GameObject equippedBadge;
        [SerializeField] private GameObject selectedHighlight;
        [SerializeField] private Button button;

        [SerializeField] private Color emptyFrameColor = new Color(0.14f, 0.16f, 0.20f, 0.88f);

        private Action _onClickCallback;
        private string _boundInstanceId;
        private bool _buttonWired;
        private Sprite _defaultFrameSprite;

        public string BoundInstanceId => _boundInstanceId;
        public Button Button => button;

        private void Awake()
        {
            if (frameImage != null && _defaultFrameSprite == null)
            {
                _defaultFrameSprite = frameImage.sprite;
            }
            WireButton();
        }

        private void OnDestroy()
        {
            if (button != null)
            {
                button.onClick.RemoveListener(HandleClick);
            }
            _buttonWired = false;
        }

        public void SetupReferences(
            Image frame,
            Image icon,
            GameObject sBadge,
            TMP_Text levelOrQtyLabel,
            GameObject equippedIndicator,
            Button slotButton,
            TMP_Text optionalSubtitleLabel = null,
            GameObject optionalSelectedHighlight = null)
        {
            if (button != null && _buttonWired)
            {
                button.onClick.RemoveListener(HandleClick);
                _buttonWired = false;
            }

            frameImage = frame;
            iconImage = icon;
            sGradeBadge = sBadge;
            primaryLabel = levelOrQtyLabel;
            equippedBadge = equippedIndicator;
            button = slotButton;
            subtitleLabel = optionalSubtitleLabel;
            selectedHighlight = optionalSelectedHighlight;

            if (Application.isPlaying)
            {
                WireButton();
            }
        }

        public void SetEmpty(string emptyLabelText, Action onClick = null, Sprite silhouette = null)
        {
            _boundInstanceId = null;
            _onClickCallback = onClick;
            WireButton();

            if (frameImage != null)
            {
                Sprite baseFrame = _defaultFrameSprite != null ? _defaultFrameSprite : MetaUIHelper.GetRarityFrame(ItemRarity.Common);
                if (baseFrame != null)
                {
                    frameImage.sprite = baseFrame;
                }
                frameImage.color = emptyFrameColor;
            }

            if (iconImage != null)
            {
                iconImage.sprite = silhouette;
                iconImage.enabled = silhouette != null;
                iconImage.color = silhouette != null ? new Color(1f, 1f, 1f, 0.38f) : Color.white;
            }

            if (sGradeBadge != null)
            {
                sGradeBadge.SetActive(false);
            }

            if (equippedBadge != null)
            {
                equippedBadge.SetActive(false);
            }

            if (selectedHighlight != null)
            {
                selectedHighlight.SetActive(false);
            }

            if (primaryLabel != null)
            {
                primaryLabel.text = string.IsNullOrEmpty(emptyLabelText) ? "Empty" : emptyLabelText;
            }

            if (subtitleLabel != null)
            {
                subtitleLabel.text = string.Empty;
            }

            if (button != null)
            {
                button.interactable = onClick != null;
            }
        }

        public void BindEquipment(
            EquipmentInstanceData instance,
            EquipmentItemSO definition,
            bool isEquipped,
            Action onClick,
            bool isSelected = false)
        {
            if (instance == null)
            {
                SetEmpty(string.Empty, onClick);
                return;
            }

            _boundInstanceId = instance.instanceId;
            _onClickCallback = onClick;
            WireButton();

            ApplyRarityFrame(instance.rarity);

            if (iconImage != null)
            {
                Sprite sprite = definition != null ? definition.icon : null;
                iconImage.sprite = sprite;
                iconImage.color = Color.white;
                iconImage.enabled = sprite != null;
            }

            if (sGradeBadge != null)
            {
                bool isSGrade = instance.grade == ItemGrade.SGrade || (definition != null && definition.grade == ItemGrade.SGrade);
                sGradeBadge.SetActive(isSGrade);
            }

            if (equippedBadge != null)
            {
                equippedBadge.SetActive(isEquipped);
            }

            if (selectedHighlight != null)
            {
                selectedHighlight.SetActive(isSelected);
            }

            if (primaryLabel != null)
            {
                primaryLabel.text = "Lv." + Mathf.Max(1, instance.level);
            }

            if (subtitleLabel != null)
            {
                subtitleLabel.text = definition != null && !string.IsNullOrEmpty(definition.displayName)
                    ? definition.displayName
                    : MetaUIHelper.GetSlotDisplayName(instance.slot);
            }

            if (button != null)
            {
                button.interactable = onClick != null;
            }
        }

        public void BindEquipmentReward(EquipmentRewardGrant grant, EquipmentItemSO definition, Action onClick = null)
        {
            _boundInstanceId = grant.grantedInstanceId;
            _onClickCallback = onClick;
            WireButton();

            ApplyRarityFrame(grant.rarity);

            if (iconImage != null)
            {
                Sprite sprite = definition != null ? definition.icon : null;
                iconImage.sprite = sprite;
                iconImage.color = Color.white;
                iconImage.enabled = sprite != null;
            }

            if (sGradeBadge != null)
            {
                sGradeBadge.SetActive(definition != null && definition.grade == ItemGrade.SGrade);
            }

            if (equippedBadge != null)
            {
                equippedBadge.SetActive(false);
            }

            if (selectedHighlight != null)
            {
                selectedHighlight.SetActive(false);
            }

            if (primaryLabel != null)
            {
                primaryLabel.text = MetaUIHelper.GetRarityDisplayName(grant.rarity);
            }

            if (subtitleLabel != null)
            {
                subtitleLabel.text = definition != null && !string.IsNullOrEmpty(definition.displayName)
                    ? definition.displayName
                    : grant.itemId;
            }

            if (button != null)
            {
                button.interactable = onClick != null;
            }
        }

        public void BindCurrencyReward(CurrencyType currency, int amount, Sprite icon = null, Action onClick = null)
        {
            _boundInstanceId = null;
            _onClickCallback = onClick;
            WireButton();

            if (frameImage != null)
            {
                Sprite baseFrame = _defaultFrameSprite != null ? _defaultFrameSprite : MetaUIHelper.GetRarityFrame(ItemRarity.Common);
                if (baseFrame != null)
                {
                    frameImage.sprite = baseFrame;
                }
                frameImage.color = MetaUIHelper.GetCurrencyBadgeColor(currency);
            }

            if (iconImage != null)
            {
                Sprite resolvedIcon = icon != null ? icon : MetaUIHelper.GetCurrencyIcon(currency);
                iconImage.sprite = resolvedIcon;
                iconImage.color = Color.white;
                iconImage.enabled = resolvedIcon != null;
            }

            if (sGradeBadge != null)
            {
                sGradeBadge.SetActive(false);
            }

            if (equippedBadge != null)
            {
                equippedBadge.SetActive(false);
            }

            if (selectedHighlight != null)
            {
                selectedHighlight.SetActive(false);
            }

            if (primaryLabel != null)
            {
                primaryLabel.text = "x" + MetaUIHelper.FormatNumber(amount);
            }

            if (subtitleLabel != null)
            {
                subtitleLabel.text = MetaUIHelper.GetCurrencyShortName(currency);
            }

            if (button != null)
            {
                button.interactable = onClick != null;
            }
        }

        public void BindCustom(
            string instanceId,
            ItemRarity rarity,
            Sprite icon,
            bool isSGrade,
            bool isEquipped,
            string primaryText,
            string subtitleText,
            Action onClick = null,
            bool isSelected = false)
        {
            _boundInstanceId = instanceId;
            _onClickCallback = onClick;
            WireButton();

            ApplyRarityFrame(rarity);

            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.color = Color.white;
                iconImage.enabled = icon != null;
            }

            if (sGradeBadge != null)
            {
                sGradeBadge.SetActive(isSGrade);
            }

            if (equippedBadge != null)
            {
                equippedBadge.SetActive(isEquipped);
            }

            if (selectedHighlight != null)
            {
                selectedHighlight.SetActive(isSelected);
            }

            if (primaryLabel != null)
            {
                primaryLabel.text = primaryText ?? string.Empty;
            }

            if (subtitleLabel != null)
            {
                subtitleLabel.text = subtitleText ?? string.Empty;
            }

            if (button != null)
            {
                button.interactable = onClick != null;
            }
        }

        public void BindModuleReward(ModuleItemRewardGrant drop, Action onClick = null)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            Sprite sprite = null;
            string displayName = drop.itemId ?? string.Empty;
            string primaryText = MetaUIHelper.GetRarityDisplayName(drop.rarity);
            bool isSGrade = false;

            if (drop.category == ItemCategory.Pet)
            {
                PetDefinitionSO pet = db != null ? db.FindPet(drop.itemId) : MetaServices.Pets?.GetDefinition(drop.itemId);
                if (pet != null)
                {
                    sprite = pet.icon;
                    if (!string.IsNullOrEmpty(pet.displayName))
                    {
                        displayName = pet.displayName;
                    }
                }
            }
            else if (drop.category == ItemCategory.TechPart)
            {
                TechPartDefinitionSO tech = db != null ? db.FindTechPart(drop.itemId) : MetaServices.TechParts?.GetDefinition(drop.itemId);
                if (tech != null)
                {
                    sprite = tech.icon;
                    if (!string.IsNullOrEmpty(tech.displayName))
                    {
                        displayName = tech.displayName;
                    }
                }
            }
            else
            {
                SurvivorDefinitionSO survivor = db != null
                    ? db.FindSurvivor(drop.itemId)
                    : MetaServices.Survivors?.GetDefinition(drop.itemId);
                if (survivor != null)
                {
                    sprite = survivor.portraitIcon;
                    if (!string.IsNullOrEmpty(survivor.displayName))
                    {
                        displayName = survivor.displayName;
                    }

                    isSGrade = survivor.grade == ItemGrade.SGrade;
                    primaryText = "x" + Mathf.Max(1, drop.quantityOrShards) + " Shards";
                }
            }

            BindCustom(
                drop.grantedInstanceId,
                drop.rarity,
                sprite,
                isSGrade,
                false,
                primaryText,
                displayName,
                onClick,
                false);
        }

        public void SetSelected(bool selected)
        {
            if (selectedHighlight != null)
            {
                selectedHighlight.SetActive(selected);
            }
        }

        private void ApplyRarityFrame(ItemRarity rarity)
        {
            if (frameImage == null)
            {
                return;
            }

            Sprite raritySprite = MetaUIHelper.GetRarityFrame(rarity);
            if (raritySprite != null)
            {
                frameImage.sprite = raritySprite;
                frameImage.color = Color.white;
            }
            else
            {
                frameImage.color = MetaSlotUtility.GetRarityColor(rarity);
            }
        }

        private void WireButton()
        {
            if (button != null && !_buttonWired)
            {
                button.onClick.AddListener(HandleClick);
                _buttonWired = true;
            }
        }

        private void HandleClick()
        {
            MetaUIHelper.PlayUiClick();
            _onClickCallback?.Invoke();
        }
    }
}
