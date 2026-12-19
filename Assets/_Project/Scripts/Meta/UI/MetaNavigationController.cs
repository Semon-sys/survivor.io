using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Root navigation controller for MainMenu.unity.
    /// Manages Persistent Top Bar (Account Level/XP, Energy + live regen timer, Gold, Gems),
    /// Persistent Bottom 5-Tab Nav Bar (Shop, Equipment, Battle, Talents, Trials) with live Red Dots,
    /// animated Toast Banner, Generic Reward Summary Popup, Simulated 2s Rewarded Ad Overlay,
    /// and Simulated Store IAP Confirmation Popup.
    /// </summary>
    public sealed class MetaNavigationController : MonoBehaviour
    {
        public const int TabShop = 0;
        public const int TabEquipment = 1;
        public const int TabBattle = 2;
        public const int TabTalents = 3;
        public const int TabTrials = 4;

        [Header("Persistent Top Bar")]
        [SerializeField] private TMP_Text accountLevelText;
        [SerializeField] private Image accountXpFillImage;
        [SerializeField] private TMP_Text energyText;
        [SerializeField] private TMP_Text energyTimerText;
        [SerializeField] private Button energyPlusButton;
        [SerializeField] private TMP_Text goldText;
        [SerializeField] private TMP_Text gemsText;
        [SerializeField] private Button gemsPlusButton;

        [Header("Persistent Bottom Nav Bar (0:Shop 1:Equip 2:Battle 3:Talents 4:Trials)")]
        [SerializeField] private Button[] tabButtons = new Button[5];
        [SerializeField] private GameObject[] tabRoots = new GameObject[5];
        [SerializeField] private Image[] tabBackgrounds = new Image[5];
        [SerializeField] private GameObject[] tabRedDots = new GameObject[5];
        [SerializeField] private Color activeTabColor = new Color(0.98f, 0.72f, 0.18f, 1f);
        [SerializeField] private Color inactiveTabColor = new Color(0.18f, 0.22f, 0.30f, 0.95f);

        [Header("Toast Banner")]
        [SerializeField] private GameObject toastRoot;
        [SerializeField] private CanvasGroup toastCanvasGroup;
        [SerializeField] private TMP_Text toastText;
        [SerializeField] private float toastDurationSeconds = 2.4f;

        [Header("Generic Reward Summary Popup")]
        [SerializeField] private GameObject rewardPopupRoot;
        [SerializeField] private TMP_Text rewardPopupTitleText;
        [SerializeField] private TMP_Text rewardPopupBodyText;
        [SerializeField] private Transform rewardPopupGridRoot;
        [SerializeField] private MetaItemSlotUI rewardItemTemplate;
        [SerializeField] private Button rewardPopupConfirmButton;

        [Header("Simulated Rewarded Ad Overlay")]
        [SerializeField] private GameObject adOverlayRoot;
        [SerializeField] private TMP_Text adTitleText;
        [SerializeField] private TMP_Text adCountdownText;
        [SerializeField] private Image adProgressFillImage;
        [SerializeField] private Button adSkipCancelButton;

        [Header("Simulated Store IAP Popup")]
        [SerializeField] private GameObject iapPopupRoot;
        [SerializeField] private TMP_Text iapTitleText;
        [SerializeField] private TMP_Text iapPriceText;
        [SerializeField] private TMP_Text iapDisclaimerText;
        [SerializeField] private Button iapConfirmButton;
        [SerializeField] private Button iapCancelButton;

        private readonly List<MetaItemSlotUI> _spawnedRewardSlots = new List<MetaItemSlotUI>(12);
        private UnityEngine.Events.UnityAction[] _tabActions;

        private int _activeTabIndex = TabBattle;
        private bool _subscribed;
        private bool _listenersWired;

        // Timer accumulators (1Hz updates for zero per-frame GC)
        private float _secondAccumulator;
        private int _lastDisplayedEnergyTimer = -1;

        // Toast animation state
        private float _toastTimer;

        // Simulated Ad state
        private bool _adPlaying;
        private float _adDuration;
        private float _adRemaining;
        private int _lastAdCountdownInt = -1;
        private string _adPlacementId;
        private Action _pendingAdComplete;
        private Action<string> _pendingAdFail;

        // Simulated IAP state
        private Action _pendingIapConfirm;
        private Action<string> _pendingIapCancel;

        public int ActiveTabIndex => _activeTabIndex;
        public bool IsAdPlaying => _adPlaying;
        public string ActiveAdPlacementId => _adPlacementId;
        public bool IsRewardPopupOpen => rewardPopupRoot != null && rewardPopupRoot.activeSelf;
        public bool IsIapPopupOpen => iapPopupRoot != null && iapPopupRoot.activeSelf;

        private void Awake()
        {
            WireListeners();
            HideAllOverlaysImmediate();
        }

        private void OnEnable()
        {
            SubscribeEvents();
            SelectTab(_activeTabIndex);
            Refresh();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            UnwireListeners();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // 1Hz top-bar energy regen tick & countdown refresh
            _secondAccumulator += dt;
            if (_secondAccumulator >= 1f)
            {
                _secondAccumulator -= 1f;
                MetaServices.TimeEnergy?.Tick();
                RefreshEnergyCountdownOnly();
            }

            // Toast fade/hide timer
            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (toastCanvasGroup != null)
                {
                    toastCanvasGroup.alpha = _toastTimer < 0.35f
                        ? Mathf.Clamp01(_toastTimer / 0.35f)
                        : 1f;
                }

                if (_toastTimer <= 0f && toastRoot != null)
                {
                    toastRoot.SetActive(false);
                }
            }

            // Simulated 2s Rewarded Ad countdown
            if (_adPlaying)
            {
                _adRemaining -= dt;
                if (adProgressFillImage != null && _adDuration > 0.01f)
                {
                    adProgressFillImage.fillAmount = Mathf.Clamp01(1f - (_adRemaining / _adDuration));
                }

                int ceilSeconds = Mathf.Max(0, Mathf.CeilToInt(_adRemaining));
                if (ceilSeconds != _lastAdCountdownInt)
                {
                    _lastAdCountdownInt = ceilSeconds;
                    if (adCountdownText != null)
                    {
                        adCountdownText.text = ceilSeconds > 0
                            ? "Reward in " + ceilSeconds + "s..."
                            : "Reward ready!";
                    }
                }

                if (_adRemaining <= 0f)
                {
                    CompleteSimulatedAd();
                }
            }
        }

        public void SetupTopBarReferences(
            TMP_Text accountLevel,
            Image accountXpFill,
            TMP_Text energyLabel,
            TMP_Text energyTimerLabel,
            Button energyPlusBtn,
            TMP_Text goldLabel,
            TMP_Text gemsLabel,
            Button gemsPlusBtn)
        {
            UnwireListeners();

            accountLevelText = accountLevel;
            accountXpFillImage = accountXpFill;
            energyText = energyLabel;
            energyTimerText = energyTimerLabel;
            energyPlusButton = energyPlusBtn;
            goldText = goldLabel;
            gemsText = gemsLabel;
            gemsPlusButton = gemsPlusBtn;

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupNavigationReferences(
            Button[] bottomTabButtons,
            GameObject[] tabRootPanels,
            Image[] tabBgImages,
            GameObject[] tabRedDotPips)
        {
            UnwireListeners();

            tabButtons = bottomTabButtons;
            tabRoots = tabRootPanels;
            tabBackgrounds = tabBgImages;
            tabRedDots = tabRedDotPips;

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupOverlayReferences(
            GameObject toastPanel,
            CanvasGroup toastGroup,
            TMP_Text toastMessage,
            GameObject rewardPanel,
            TMP_Text rewardTitle,
            TMP_Text rewardBody,
            Transform rewardGridRoot,
            MetaItemSlotUI rewardSlotTemplate,
            Button rewardConfirmBtn,
            GameObject adPanel,
            TMP_Text adTitle,
            TMP_Text adCountdown,
            Image adProgressFill,
            Button adCancelBtn,
            GameObject iapPanel,
            TMP_Text iapTitle,
            TMP_Text iapPrice,
            TMP_Text iapDisclaimer,
            Button iapConfirmBtn,
            Button iapCancelBtn)
        {
            UnwireListeners();

            toastRoot = toastPanel;
            toastCanvasGroup = toastGroup;
            toastText = toastMessage;

            rewardPopupRoot = rewardPanel;
            rewardPopupTitleText = rewardTitle;
            rewardPopupBodyText = rewardBody;
            rewardPopupGridRoot = rewardGridRoot;
            rewardItemTemplate = rewardSlotTemplate;
            rewardPopupConfirmButton = rewardConfirmBtn;

            adOverlayRoot = adPanel;
            adTitleText = adTitle;
            adCountdownText = adCountdown;
            adProgressFillImage = adProgressFill;
            adSkipCancelButton = adCancelBtn;

            iapPopupRoot = iapPanel;
            iapTitleText = iapTitle;
            iapPriceText = iapPrice;
            iapDisclaimerText = iapDisclaimer;
            iapConfirmButton = iapConfirmBtn;
            iapCancelButton = iapCancelBtn;

            if (Application.isPlaying)
            {
                WireListeners();
                HideAllOverlaysImmediate();
            }
        }

        public void SelectTab(int index)
        {
            int maxTabs = tabRoots != null && tabRoots.Length > 0 ? tabRoots.Length : 5;
            int clamped = Mathf.Clamp(index, 0, maxTabs - 1);
            _activeTabIndex = clamped;

            if (tabRoots != null)
            {
                for (int i = 0; i < tabRoots.Length; i++)
                {
                    if (tabRoots[i] != null)
                    {
                        tabRoots[i].SetActive(i == clamped);
                    }
                }
            }

            if (tabBackgrounds != null)
            {
                for (int i = 0; i < tabBackgrounds.Length; i++)
                {
                    if (tabBackgrounds[i] != null)
                    {
                        tabBackgrounds[i].color = i == clamped ? activeTabColor : inactiveTabColor;
                    }
                }
            }
        }

        public void Refresh()
        {
            RefreshTopBar();
            RefreshRedDots();
        }

        public void RefreshTopBar()
        {
            ISaveService save = MetaServices.Save;
            ITimeEnergyService timeEnergy = MetaServices.TimeEnergy;

            if (save != null && save.IsLoaded && save.Data != null)
            {
                PlayerProfileSave profile = save.Data.profile;
                if (profile != null)
                {
                    if (accountLevelText != null)
                    {
                        accountLevelText.text = "Lv." + Mathf.Max(1, profile.accountLevel);
                    }

                    if (accountXpFillImage != null)
                    {
                        int required = Mathf.Max(1, save.GetXpRequiredForNextLevel(profile.accountLevel));
                        accountXpFillImage.fillAmount = Mathf.Clamp01((float)profile.accountXp / required);
                    }
                }

                int energy = save.GetCurrency(CurrencyType.Energy);
                int cap = timeEnergy != null ? timeEnergy.EnergyCap : 30;
                if (energyText != null)
                {
                    energyText.text = energy + "/" + cap;
                }

                if (goldText != null)
                {
                    goldText.text = MetaUIHelper.FormatNumber(save.GetCurrency(CurrencyType.Gold));
                }

                if (gemsText != null)
                {
                    gemsText.text = MetaUIHelper.FormatNumber(save.GetCurrency(CurrencyType.Gems));
                }
            }

            _lastDisplayedEnergyTimer = -1;
            RefreshEnergyCountdownOnly();
        }

        public void RefreshRedDots()
        {
            if (tabRedDots == null)
            {
                return;
            }

            IRedDotRegistry dots = MetaServices.RedDots;
            SetTabDot(TabShop, dots != null && dots.HasRedDot(RedDotCategory.Shop));

            bool equipDot = dots != null && (
                dots.HasRedDot(RedDotCategory.Equipment)
                || dots.HasRedDot(RedDotCategory.Pets)
                || dots.HasRedDot(RedDotCategory.TechParts)
                || dots.HasRedDot(RedDotCategory.Survivors));
            SetTabDot(TabEquipment, equipDot);

            bool battleDot = dots != null && (
                dots.HasRedDot(RedDotCategory.Battle)
                || dots.HasRedDot(RedDotCategory.Patrol)
                || dots.HasRedDot(RedDotCategory.Missions)
                || dots.HasRedDot(RedDotCategory.Mail)
                || dots.HasRedDot(RedDotCategory.Login));
            SetTabDot(TabBattle, battleDot);

            SetTabDot(TabTalents, dots != null && dots.HasRedDot(RedDotCategory.Talents));
            SetTabDot(TabTrials, false);
        }

        public void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            if (toastText != null)
            {
                toastText.text = message;
            }

            if (toastRoot != null)
            {
                toastRoot.SetActive(true);
            }

            if (toastCanvasGroup != null)
            {
                toastCanvasGroup.alpha = 1f;
            }

            _toastTimer = Mathf.Max(0.8f, toastDurationSeconds);
        }

        public void ShowRewardPopup(RewardBundle bundle)
        {
            if (bundle == null || bundle.IsEmpty)
            {
                return;
            }

            if (rewardPopupTitleText != null)
            {
                rewardPopupTitleText.text = string.IsNullOrEmpty(bundle.sourceTitle)
                    ? "Rewards Claimed!"
                    : bundle.sourceTitle;
            }

            if (rewardPopupBodyText != null)
            {
                rewardPopupBodyText.text = MetaUIHelper.FormatRewardSummary(bundle, "\n");
            }

            PopulateRewardGrid(bundle);

            if (rewardPopupRoot != null)
            {
                rewardPopupRoot.SetActive(true);
            }
        }

        public void CloseRewardPopup()
        {
            if (rewardPopupRoot != null)
            {
                rewardPopupRoot.SetActive(false);
            }
        }

        public void ShowSimulatedAd(string placementId, float durationSeconds, Action onComplete, Action<string> onFail)
        {
            if (_adPlaying)
            {
                onFail?.Invoke("Another ad is already playing.");
                return;
            }

            _adPlaying = true;
            _adPlacementId = placementId;
            _adDuration = Mathf.Max(0.5f, durationSeconds);
            _adRemaining = _adDuration;
            _lastAdCountdownInt = -1;
            _pendingAdComplete = onComplete;
            _pendingAdFail = onFail;

            if (adTitleText != null)
            {
                adTitleText.text = "Simulated Sponsored Video";
            }

            if (adProgressFillImage != null)
            {
                adProgressFillImage.fillAmount = 0f;
            }

            if (adOverlayRoot != null)
            {
                adOverlayRoot.SetActive(true);
            }
        }

        public void CancelSimulatedAd()
        {
            if (!_adPlaying)
            {
                return;
            }

            _adPlaying = false;
            Action<string> failCallback = _pendingAdFail;
            _pendingAdComplete = null;
            _pendingAdFail = null;

            if (adOverlayRoot != null)
            {
                adOverlayRoot.SetActive(false);
            }

            failCallback?.Invoke("Video ad skipped before reward.");
            ShowToast("Video closed early — no reward granted.");
        }

        public void ShowSimulatedIap(string productId, string title, string priceLabel, Action onConfirm, Action<string> onCancel)
        {
            _pendingIapConfirm = onConfirm;
            _pendingIapCancel = onCancel;

            if (iapTitleText != null)
            {
                iapTitleText.text = string.IsNullOrEmpty(title) ? productId : title;
            }

            if (iapPriceText != null)
            {
                iapPriceText.text = string.IsNullOrEmpty(priceLabel) ? "$0.99" : priceLabel;
            }

            if (iapDisclaimerText != null)
            {
                iapDisclaimerText.text = "Sandbox Test Store — No real money will be charged.";
            }

            if (iapPopupRoot != null)
            {
                iapPopupRoot.SetActive(true);
            }
        }

        public void ConfirmSimulatedIap()
        {
            Action confirm = _pendingIapConfirm;
            _pendingIapConfirm = null;
            _pendingIapCancel = null;

            if (iapPopupRoot != null)
            {
                iapPopupRoot.SetActive(false);
            }

            confirm?.Invoke();
        }

        public void CancelSimulatedIap()
        {
            Action<string> cancel = _pendingIapCancel;
            _pendingIapConfirm = null;
            _pendingIapCancel = null;

            if (iapPopupRoot != null)
            {
                iapPopupRoot.SetActive(false);
            }

            cancel?.Invoke("Purchase cancelled.");
        }

        private void CompleteSimulatedAd()
        {
            _adPlaying = false;
            Action complete = _pendingAdComplete;
            _pendingAdComplete = null;
            _pendingAdFail = null;

            if (adOverlayRoot != null)
            {
                adOverlayRoot.SetActive(false);
            }

            complete?.Invoke();
        }

        private void RefreshEnergyCountdownOnly()
        {
            if (energyTimerText == null)
            {
                return;
            }

            ISaveService save = MetaServices.Save;
            ITimeEnergyService timeEnergy = MetaServices.TimeEnergy;
            if (save == null || !save.IsLoaded || timeEnergy == null)
            {
                energyTimerText.text = string.Empty;
                return;
            }

            int current = save.GetCurrency(CurrencyType.Energy);
            int cap = timeEnergy.EnergyCap;
            if (energyText != null)
            {
                energyText.text = current + "/" + cap;
            }

            if (current >= cap)
            {
                if (_lastDisplayedEnergyTimer != 0)
                {
                    _lastDisplayedEnergyTimer = 0;
                    energyTimerText.text = "MAX";
                }
                return;
            }

            int remaining = Mathf.Max(0, timeEnergy.SecondsUntilNextEnergy);
            if (remaining != _lastDisplayedEnergyTimer)
            {
                _lastDisplayedEnergyTimer = remaining;
                energyTimerText.text = MetaUIHelper.FormatMMSS(remaining);
            }
        }

        private void PopulateRewardGrid(RewardBundle bundle)
        {
            if (rewardPopupGridRoot == null || rewardItemTemplate == null)
            {
                return;
            }

            rewardItemTemplate.gameObject.SetActive(false);

            int slotCursor = 0;

            if (bundle.currencies != null)
            {
                for (int i = 0; i < bundle.currencies.Count; i++)
                {
                    CurrencyAmount entry = bundle.currencies[i];
                    if (entry.amount <= 0)
                    {
                        continue;
                    }

                    MetaItemSlotUI slot = GetOrCreateRewardSlot(slotCursor++);
                    slot.BindCurrencyReward(entry.currency, entry.amount);
                }
            }

            if (bundle.equipmentDrops != null)
            {
                for (int i = 0; i < bundle.equipmentDrops.Count; i++)
                {
                    EquipmentRewardGrant drop = bundle.equipmentDrops[i];
                    EquipmentItemSO def = MetaServices.Equipment != null
                        ? MetaServices.Equipment.GetDefinition(drop.itemId)
                        : MetaServices.Database != null ? MetaServices.Database.FindEquipment(drop.itemId) : null;

                    MetaItemSlotUI slot = GetOrCreateRewardSlot(slotCursor++);
                    slot.BindEquipmentReward(drop, def);
                }
            }

            if (bundle.moduleDrops != null)
            {
                for (int i = 0; i < bundle.moduleDrops.Count; i++)
                {
                    ModuleItemRewardGrant drop = bundle.moduleDrops[i];
                    if (string.IsNullOrEmpty(drop.itemId))
                    {
                        continue;
                    }

                    MetaItemSlotUI slot = GetOrCreateRewardSlot(slotCursor++);
                    slot.BindModuleReward(drop);
                }
            }

            for (int i = slotCursor; i < _spawnedRewardSlots.Count; i++)
            {
                if (_spawnedRewardSlots[i] != null)
                {
                    _spawnedRewardSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private MetaItemSlotUI GetOrCreateRewardSlot(int index)
        {
            while (_spawnedRewardSlots.Count <= index)
            {
                MetaItemSlotUI instance = Instantiate(rewardItemTemplate, rewardPopupGridRoot);
                _spawnedRewardSlots.Add(instance);
            }

            MetaItemSlotUI slot = _spawnedRewardSlots[index];
            slot.gameObject.SetActive(true);
            return slot;
        }

        private void SetTabDot(int index, bool visible)
        {
            if (tabRedDots != null && index >= 0 && index < tabRedDots.Length && tabRedDots[index] != null)
            {
                tabRedDots[index].SetActive(visible);
            }
        }

        private void HideAllOverlaysImmediate()
        {
            if (toastRoot != null)
            {
                toastRoot.SetActive(false);
            }

            if (rewardPopupRoot != null)
            {
                rewardPopupRoot.SetActive(false);
            }

            if (adOverlayRoot != null)
            {
                adOverlayRoot.SetActive(false);
            }

            if (iapPopupRoot != null)
            {
                iapPopupRoot.SetActive(false);
            }
        }

        private void OnEnergyPlusClicked()
        {
            IGemAndAdStoreService store = MetaServices.GemStore;
            if (store != null && store.GetAdRewardRemaining("ad_free_energy", 2) > 0)
            {
                store.WatchAdForReward("ad_free_energy", CurrencyType.Energy, 15, 2, null);
                return;
            }

            SelectTab(TabShop);
            ShowToast("Visit Shop for more Energy & Supplies!");
        }

        private void OnGemsPlusClicked()
        {
            SelectTab(TabShop);
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
            MetaEvents.OnProfileChanged += HandleProfileChanged;
            MetaEvents.OnRedDotsUpdated += HandleRedDotsUpdated;
            MetaEvents.OnToastRequested += HandleToastRequested;
            MetaEvents.OnRewardPopupRequested += HandleRewardPopupRequested;
            MetaEvents.OnNavigateTabRequested += HandleNavigateTabRequested;
            MetaEvents.OnSimulatedAdRequested += HandleSimulatedAdRequested;
            MetaEvents.OnSimulatedIapRequested += HandleSimulatedIapRequested;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            MetaEvents.OnProfileChanged -= HandleProfileChanged;
            MetaEvents.OnRedDotsUpdated -= HandleRedDotsUpdated;
            MetaEvents.OnToastRequested -= HandleToastRequested;
            MetaEvents.OnRewardPopupRequested -= HandleRewardPopupRequested;
            MetaEvents.OnNavigateTabRequested -= HandleNavigateTabRequested;
            MetaEvents.OnSimulatedAdRequested -= HandleSimulatedAdRequested;
            MetaEvents.OnSimulatedIapRequested -= HandleSimulatedIapRequested;
            _subscribed = false;
        }

        private void HandleCurrencyChanged(CurrencyType type, int newAmount) => RefreshTopBar();
        private void HandleProfileChanged() => RefreshTopBar();
        private void HandleRedDotsUpdated() => RefreshRedDots();
        private void HandleToastRequested(string message) => ShowToast(message);
        private void HandleRewardPopupRequested(RewardBundle bundle) => ShowRewardPopup(bundle);
        private void HandleNavigateTabRequested(int tabIndex) => SelectTab(tabIndex);
        private void HandleSimulatedAdRequested(string placementId, float duration, Action onComplete, Action<string> onFail)
            => ShowSimulatedAd(placementId, duration, onComplete, onFail);
        private void HandleSimulatedIapRequested(string productId, string title, string price, Action onConfirm, Action<string> onCancel)
            => ShowSimulatedIap(productId, title, price, onConfirm, onCancel);

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (energyPlusButton != null)
            {
                energyPlusButton.onClick.AddListener(OnEnergyPlusClicked);
            }

            if (gemsPlusButton != null)
            {
                gemsPlusButton.onClick.AddListener(OnGemsPlusClicked);
            }

            if (tabButtons != null)
            {
                _tabActions = new UnityEngine.Events.UnityAction[tabButtons.Length];
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    if (tabButtons[i] != null)
                    {
                        int capturedIndex = i;
                        UnityEngine.Events.UnityAction action = () => SelectTab(capturedIndex);
                        _tabActions[i] = action;
                        tabButtons[i].onClick.AddListener(action);
                    }
                }
            }

            if (rewardPopupConfirmButton != null)
            {
                rewardPopupConfirmButton.onClick.AddListener(CloseRewardPopup);
            }

            if (adSkipCancelButton != null)
            {
                adSkipCancelButton.onClick.AddListener(CancelSimulatedAd);
            }

            if (iapConfirmButton != null)
            {
                iapConfirmButton.onClick.AddListener(ConfirmSimulatedIap);
            }

            if (iapCancelButton != null)
            {
                iapCancelButton.onClick.AddListener(CancelSimulatedIap);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (energyPlusButton != null)
            {
                energyPlusButton.onClick.RemoveListener(OnEnergyPlusClicked);
            }

            if (gemsPlusButton != null)
            {
                gemsPlusButton.onClick.RemoveListener(OnGemsPlusClicked);
            }

            if (tabButtons != null && _tabActions != null)
            {
                int len = Mathf.Min(tabButtons.Length, _tabActions.Length);
                for (int i = 0; i < len; i++)
                {
                    if (tabButtons[i] != null && _tabActions[i] != null)
                    {
                        tabButtons[i].onClick.RemoveListener(_tabActions[i]);
                    }
                }
            }

            if (rewardPopupConfirmButton != null)
            {
                rewardPopupConfirmButton.onClick.RemoveListener(CloseRewardPopup);
            }

            if (adSkipCancelButton != null)
            {
                adSkipCancelButton.onClick.RemoveListener(CancelSimulatedAd);
            }

            if (iapConfirmButton != null)
            {
                iapConfirmButton.onClick.RemoveListener(ConfirmSimulatedIap);
            }

            if (iapCancelButton != null)
            {
                iapCancelButton.onClick.RemoveListener(CancelSimulatedIap);
            }

            _listenersWired = false;
        }
    }
}
