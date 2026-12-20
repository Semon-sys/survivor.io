using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Reusable card/row visual widget used across Missions, Mail, Talents, Shop offers, and Trials.
    /// Avoids duplicating MonoBehaviour row boilerplates while keeping Unity serialization 100% strongly typed.
    /// </summary>
    public sealed class MetaCardRowUI : MonoBehaviour
    {
        [SerializeField] private Image backgroundImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private TMP_Text detailText;
        [SerializeField] private Image progressFillImage;
        [SerializeField] private GameObject badgeObject;
        [SerializeField] private TMP_Text badgeText;
        [SerializeField] private Button actionButton;
        [SerializeField] private TMP_Text actionButtonText;

        private Action _onActionClicked;
        private bool _buttonWired;

        public Button ActionButton => actionButton;

        private void Awake()
        {
            WireButton();
        }

        private void OnDestroy()
        {
            if (actionButton != null)
            {
                actionButton.onClick.RemoveListener(HandleActionClick);
            }
            _buttonWired = false;
        }

        public void SetupReferences(
            Image background,
            Image icon,
            TMP_Text title,
            TMP_Text subtitle,
            TMP_Text detail,
            Image progressFill,
            GameObject badge,
            TMP_Text badgeLabel,
            Button button,
            TMP_Text buttonLabel)
        {
            if (actionButton != null && _buttonWired)
            {
                actionButton.onClick.RemoveListener(HandleActionClick);
                _buttonWired = false;
            }

            backgroundImage = background;
            iconImage = icon;
            titleText = title;
            subtitleText = subtitle;
            detailText = detail;
            progressFillImage = progressFill;
            badgeObject = badge;
            badgeText = badgeLabel;
            actionButton = button;
            actionButtonText = buttonLabel;

            if (Application.isPlaying)
            {
                WireButton();
            }
        }

        public void Bind(
            string title,
            string subtitle,
            string detail,
            string buttonLabel,
            bool buttonInteractable,
            Action onClick,
            float progressNormalized = -1f,
            string badge = null,
            Color? backgroundColor = null,
            Sprite icon = null,
            Color? buttonColor = null)
        {
            _onActionClicked = onClick;
            WireButton();

            if (titleText != null)
            {
                titleText.text = title ?? string.Empty;
            }

            if (subtitleText != null)
            {
                subtitleText.text = subtitle ?? string.Empty;
            }

            if (detailText != null)
            {
                detailText.text = detail ?? string.Empty;
            }

            if (progressFillImage != null)
            {
                bool showProgress = progressNormalized >= 0f;
                progressFillImage.gameObject.SetActive(showProgress);
                if (showProgress)
                {
                    progressFillImage.fillAmount = Mathf.Clamp01(progressNormalized);
                }
            }

            if (badgeObject != null)
            {
                bool showBadge = !string.IsNullOrEmpty(badge);
                badgeObject.SetActive(showBadge);
                if (showBadge && badgeText != null)
                {
                    badgeText.text = badge;
                }
            }
            else if (badgeText != null)
            {
                badgeText.text = badge ?? string.Empty;
            }

            if (backgroundImage != null && backgroundColor.HasValue)
            {
                backgroundImage.color = backgroundColor.Value;
            }

            if (iconImage != null)
            {
                if (icon != null)
                {
                    iconImage.sprite = icon;
                    iconImage.enabled = true;
                }
                else
                {
                    iconImage.enabled = iconImage.sprite != null;
                }
            }

            if (actionButton != null)
            {
                actionButton.interactable = buttonInteractable;
                if (buttonColor.HasValue)
                {
                    MetaUIHelper.ApplyButtonColor(actionButton, buttonColor.Value);
                }
                else if (!buttonInteractable)
                {
                    MetaUIHelper.ApplyButtonColor(actionButton, MetaUIHelper.ColorBtnDisabled);
                }
            }

            if (actionButtonText != null)
            {
                actionButtonText.text = buttonLabel ?? string.Empty;
            }
        }

        private void WireButton()
        {
            if (actionButton != null && !_buttonWired)
            {
                actionButton.onClick.AddListener(HandleActionClick);
                _buttonWired = true;
            }
        }

        private void HandleActionClick()
        {
            MetaUIHelper.PlayUiClick();
            _onActionClicked?.Invoke();
        }
    }
}
