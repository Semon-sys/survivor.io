using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Settings, Player Profile ID, Gift Code Redemption, and Save Reset (double-click confirm) modal view.
    /// Uses uGUI Slider / Toggle / TMP_InputField / Button only.
    /// </summary>
    public sealed class SettingsModalView : MonoBehaviour
    {
        [Header("Root & Close")]
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private Button closeButton;

        [Header("Audio Sliders")]
        [SerializeField] private Slider bgmSlider;
        [SerializeField] private TMP_Text bgmValueText;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private TMP_Text sfxValueText;

        [Header("Gameplay Toggles")]
        [SerializeField] private Toggle hapticsToggle;
        [SerializeField] private Toggle joystickToggle;
        [SerializeField] private Toggle reducedVfxToggle;

        [Header("Player ID & Gift Code")]
        [SerializeField] private TMP_Text playerIdText;
        [SerializeField] private Button copyIdButton;
        [SerializeField] private TMP_InputField giftCodeInput;
        [SerializeField] private Button redeemGiftCodeButton;
        [SerializeField] private TMP_Text giftCodeFeedbackText;

        [Header("Reset Save (Double-Click Confirm)")]
        [SerializeField] private Button resetSaveButton;
        [SerializeField] private TMP_Text resetSaveButtonText;

        private bool _awaitingResetConfirm;
        private float _resetConfirmTimeout;
        private bool _suppressCallbacks;
        private bool _subscribed;
        private bool _listenersWired;

        public bool IsOpen => modalRoot != null ? modalRoot.activeSelf : gameObject.activeSelf;

        private void Awake()
        {
            WireListeners();
            if (modalRoot != null && modalRoot != gameObject)
            {
                modalRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            SubscribeEvents();
            Refresh();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            CancelResetConfirmation();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            UnwireListeners();
        }

        private void Update()
        {
            if (_awaitingResetConfirm)
            {
                _resetConfirmTimeout -= Time.unscaledDeltaTime;
                if (_resetConfirmTimeout <= 0f)
                {
                    CancelResetConfirmation();
                }
            }
        }

        public void SetupReferences(
            GameObject root,
            Button closeBtn,
            Slider bgm,
            TMP_Text bgmLabel,
            Slider sfx,
            TMP_Text sfxLabel,
            Toggle haptics,
            Toggle joystick,
            Toggle reducedVfx,
            TMP_Text playerIdLabel,
            Button copyIdBtn,
            TMP_InputField giftInput,
            Button redeemBtn,
            TMP_Text giftFeedback,
            Button resetBtn,
            TMP_Text resetBtnLabel)
        {
            UnwireListeners();

            modalRoot = root;
            closeButton = closeBtn;
            bgmSlider = bgm;
            bgmValueText = bgmLabel;
            sfxSlider = sfx;
            sfxValueText = sfxLabel;
            hapticsToggle = haptics;
            joystickToggle = joystick;
            reducedVfxToggle = reducedVfx;
            playerIdText = playerIdLabel;
            copyIdButton = copyIdBtn;
            giftCodeInput = giftInput;
            redeemGiftCodeButton = redeemBtn;
            giftCodeFeedbackText = giftFeedback;
            resetSaveButton = resetBtn;
            resetSaveButtonText = resetBtnLabel;

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void OpenModal()
        {
            CancelResetConfirmation();
            if (giftCodeFeedbackText != null)
            {
                giftCodeFeedbackText.text = string.Empty;
            }

            if (modalRoot != null)
            {
                modalRoot.SetActive(true);
            }
            else
            {
                gameObject.SetActive(true);
            }

            Refresh();
        }

        public void CloseModal()
        {
            CancelResetConfirmation();
            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        public void Refresh()
        {
            ISettingsAndCodesService settingsService = MetaServices.Settings;
            SettingsSave s = settingsService != null ? settingsService.Settings : null;

            _suppressCallbacks = true;
            if (s != null)
            {
                if (bgmSlider != null)
                {
                    bgmSlider.SetValueWithoutNotify(s.bgmVolume);
                }

                if (bgmValueText != null)
                {
                    bgmValueText.text = Mathf.RoundToInt(s.bgmVolume * 100f) + "%";
                }

                if (sfxSlider != null)
                {
                    sfxSlider.SetValueWithoutNotify(s.sfxVolume);
                }

                if (sfxValueText != null)
                {
                    sfxValueText.text = Mathf.RoundToInt(s.sfxVolume * 100f) + "%";
                }

                if (hapticsToggle != null)
                {
                    hapticsToggle.SetIsOnWithoutNotify(s.hapticsEnabled);
                }

                if (joystickToggle != null)
                {
                    joystickToggle.SetIsOnWithoutNotify(s.showVirtualJoystick);
                }

                if (reducedVfxToggle != null)
                {
                    reducedVfxToggle.SetIsOnWithoutNotify(s.reducedVfx);
                }
            }
            _suppressCallbacks = false;

            if (playerIdText != null)
            {
                string id = MetaServices.Save != null && MetaServices.Save.Data?.profile != null
                    ? MetaServices.Save.Data.profile.playerId
                    : "SV-100001";
                playerIdText.text = "Player ID: " + id;
            }

            if (resetSaveButtonText != null && !_awaitingResetConfirm)
            {
                resetSaveButtonText.text = "RESET SAVE DATA";
            }
        }

        public void CopyPlayerId()
        {
            ISettingsAndCodesService settingsService = MetaServices.Settings;
            string copied = settingsService != null ? settingsService.CopyPlayerIdToClipboard() : string.Empty;
            if (!string.IsNullOrEmpty(copied))
            {
                MetaEvents.RaiseToastRequested("Copied Player ID: " + copied);
            }
        }

        public void RedeemGiftCode()
        {
            string rawCode = giftCodeInput != null ? giftCodeInput.text : string.Empty;
            RedeemGiftCode(rawCode);
        }

        public void RedeemGiftCode(string rawCode)
        {
            ISettingsAndCodesService settingsService = MetaServices.Settings;
            if (settingsService == null)
            {
                return;
            }

            bool ok = settingsService.TryRedeemGiftCode(rawCode, out RewardBundle rewards, out string message);
            if (giftCodeFeedbackText != null)
            {
                giftCodeFeedbackText.text = message;
            }

            MetaEvents.RaiseToastRequested(message);
            if (ok)
            {
                if (giftCodeInput != null)
                {
                    giftCodeInput.text = string.Empty;
                }

                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
            }
        }

        public void OnResetSaveClicked()
        {
            if (!_awaitingResetConfirm)
            {
                _awaitingResetConfirm = true;
                _resetConfirmTimeout = 4.5f;
                if (resetSaveButtonText != null)
                {
                    resetSaveButtonText.text = "TAP AGAIN TO CONFIRM RESET";
                }
                MetaEvents.RaiseToastRequested("Tap Reset again within 4s to wipe progress!");
                return;
            }

            CancelResetConfirmation();
            MetaServices.Save?.ResetSave();
            MetaServices.Stats?.Recalculate();
            MetaServices.RedDots?.RefreshAll();
            MetaEvents.RaiseProfileChanged();
            MetaEvents.RaiseInventoryChanged();
            MetaEvents.RaiseRedDotsUpdated();
            MetaEvents.RaiseToastRequested("Save data reset to fresh starter profile!");
            Refresh();
        }

        private void CancelResetConfirmation()
        {
            _awaitingResetConfirm = false;
            _resetConfirmTimeout = 0f;
            if (resetSaveButtonText != null)
            {
                resetSaveButtonText.text = "RESET SAVE DATA";
            }
        }

        private void OnBgmChanged(float value)
        {
            if (_suppressCallbacks)
            {
                return;
            }

            MetaServices.Settings?.SetBgmVolume(value);
            if (bgmValueText != null)
            {
                bgmValueText.text = Mathf.RoundToInt(value * 100f) + "%";
            }
        }

        private void OnSfxChanged(float value)
        {
            if (_suppressCallbacks)
            {
                return;
            }

            MetaServices.Settings?.SetSfxVolume(value);
            if (sfxValueText != null)
            {
                sfxValueText.text = Mathf.RoundToInt(value * 100f) + "%";
            }
        }

        private void OnHapticsChanged(bool enabled)
        {
            if (!_suppressCallbacks)
            {
                MetaServices.Settings?.SetHapticsEnabled(enabled);
            }
        }

        private void OnJoystickChanged(bool enabled)
        {
            if (!_suppressCallbacks)
            {
                MetaServices.Settings?.SetShowVirtualJoystick(enabled);
            }
        }

        private void OnReducedVfxChanged(bool enabled)
        {
            if (!_suppressCallbacks)
            {
                MetaServices.Settings?.SetReducedVfx(enabled);
            }
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnSettingsChanged += HandleSettingsChanged;
            MetaEvents.OnProfileChanged += HandleSettingsChanged;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnSettingsChanged -= HandleSettingsChanged;
            MetaEvents.OnProfileChanged -= HandleSettingsChanged;
            _subscribed = false;
        }

        private void HandleSettingsChanged()
        {
            if (IsOpen)
            {
                Refresh();
            }
        }

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (closeButton != null)
            {
                closeButton.onClick.AddListener(CloseModal);
            }

            if (bgmSlider != null)
            {
                bgmSlider.onValueChanged.AddListener(OnBgmChanged);
            }

            if (sfxSlider != null)
            {
                sfxSlider.onValueChanged.AddListener(OnSfxChanged);
            }

            if (hapticsToggle != null)
            {
                hapticsToggle.onValueChanged.AddListener(OnHapticsChanged);
            }

            if (joystickToggle != null)
            {
                joystickToggle.onValueChanged.AddListener(OnJoystickChanged);
            }

            if (reducedVfxToggle != null)
            {
                reducedVfxToggle.onValueChanged.AddListener(OnReducedVfxChanged);
            }

            if (copyIdButton != null)
            {
                copyIdButton.onClick.AddListener(CopyPlayerId);
            }

            if (redeemGiftCodeButton != null)
            {
                redeemGiftCodeButton.onClick.AddListener(RedeemGiftCode);
            }

            if (resetSaveButton != null)
            {
                resetSaveButton.onClick.AddListener(OnResetSaveClicked);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(CloseModal);
            }

            if (bgmSlider != null)
            {
                bgmSlider.onValueChanged.RemoveListener(OnBgmChanged);
            }

            if (sfxSlider != null)
            {
                sfxSlider.onValueChanged.RemoveListener(OnSfxChanged);
            }

            if (hapticsToggle != null)
            {
                hapticsToggle.onValueChanged.RemoveListener(OnHapticsChanged);
            }

            if (joystickToggle != null)
            {
                joystickToggle.onValueChanged.RemoveListener(OnJoystickChanged);
            }

            if (reducedVfxToggle != null)
            {
                reducedVfxToggle.onValueChanged.RemoveListener(OnReducedVfxChanged);
            }

            if (copyIdButton != null)
            {
                copyIdButton.onClick.RemoveListener(CopyPlayerId);
            }

            if (redeemGiftCodeButton != null)
            {
                redeemGiftCodeButton.onClick.RemoveListener(RedeemGiftCode);
            }

            if (resetSaveButton != null)
            {
                resetSaveButton.onClick.RemoveListener(OnResetSaveClicked);
            }

            _listenersWired = false;
        }
    }
}
