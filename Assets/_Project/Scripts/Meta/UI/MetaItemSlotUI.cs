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

        [SerializeField] private Color emptyFrameColor = new Color(0.22f, 0.25f, 0.32f, 0.85f);

        private Action _onClickCallback;
        private string _boundInstanceId;
        private bool _buttonWired;

        public string BoundInstanceId => _boundInstanceId;
        public Button Button => button;

        private void Awake()
        {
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

        public void SetEmpty(string emptyLabelText, Action onClick = null)
        {
            _boundInstanceId = null;
            _onClickCallback = onClick;

            if (frameImage != null)
            {
                frameImage.color = emptyFrameColor;
            }

            if (iconImage != null)
            {
                iconImage.sprite = null;
                iconImage.enabled = false;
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

            if (frameImage != null)
            {
                frameImage.color = MetaSlotUtility.GetRarityColor(instance.rarity);
            }

            if (iconImage != null)
            {
                Sprite sprite = definition != null ? definition.icon : null;
                iconImage.sprite = sprite;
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

            if (frameImage != null)
            {
                frameImage.color = MetaSlotUtility.GetRarityColor(grant.rarity);
            }

            if (iconImage != null)
            {
                Sprite sprite = definition != null ? definition.icon : null;
                iconImage.sprite = sprite;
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

            if (frameImage != null)
            {
                frameImage.color = MetaUIHelper.GetCurrencyBadgeColor(currency);
            }

            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.enabled = icon != null;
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

        public void SetSelected(bool selected)
        {
            if (selectedHighlight != null)
            {
                selectedHighlight.SetActive(selected);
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
            _onClickCallback?.Invoke();
        }
    }
}
