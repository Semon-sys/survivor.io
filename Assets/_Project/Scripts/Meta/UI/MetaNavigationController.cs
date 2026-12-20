using System;
using System.Collections;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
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

        private static readonly string[] LoadingTips =
        {
            "Tip: Pair Kunai + Koga Ninja Scroll at Lv.5 to unlock Spirit Shuriken!",
            "Tip: Level Down refunds 100% of Gold & Designs — experiment freely with new gear!",
            "Tip: Merge 3 identical gear pieces to raise rarity and unlock powerful tier perks.",
            "Tip: Equip Attack & Defense Tech Parts to supercharge your favorite weapons.",
            "Tip: Claim Idle Patrol loot daily and check Missions for bonus Gems & Keys!",
            "Tip: Use Equip Best on the Gear tab to instantly wear your strongest loadout."
        };

        public static MetaNavigationController ActiveInstance { get; private set; }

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
        [SerializeField] private Sprite tabActiveSprite;
        [SerializeField] private Sprite tabInactiveSprite;
        [SerializeField] private Color activeTabColor = new Color(0.32f, 0.35f, 0.41f, 0.98f);
        [SerializeField] private Color inactiveTabColor = new Color(0.11f, 0.12f, 0.15f, 0.92f);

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

        [Header("Gem Spend Confirmation Modal")]
        [SerializeField] private GameObject gemConfirmRoot;
        [SerializeField] private TMP_Text gemConfirmTitleText;
        [SerializeField] private TMP_Text gemConfirmBodyText;
        [SerializeField] private Button gemConfirmOkButton;
        [SerializeField] private Button gemConfirmCancelButton;

        [Header("Offline Patrol Welcome Back Modal")]
        [SerializeField] private GameObject offlineWelcomeRoot;
        [SerializeField] private TMP_Text offlineWelcomeTimeText;
        [SerializeField] private TMP_Text offlineWelcomeBodyText;
        [SerializeField] private Transform offlineWelcomeGridRoot;
        [SerializeField] private MetaItemSlotUI offlineWelcomeSlotTemplate;
        [SerializeField] private Button offlineWelcomeClaimButton;
        [SerializeField] private Button offlineWelcomeCloseButton;

        [Header("Async Loading Transition Overlay")]
        [SerializeField] private GameObject loadingOverlayRoot;
        [SerializeField] private Image loadingProgressFillImage;
        [SerializeField] private TMP_Text loadingTipText;
        [SerializeField] private TMP_Text loadingStatusText;

        private readonly List<MetaItemSlotUI> _spawnedRewardSlots = new List<MetaItemSlotUI>(12);
        private readonly List<MetaItemSlotUI> _spawnedWelcomeSlots = new List<MetaItemSlotUI>(12);
        private UnityEngine.Events.UnityAction[] _tabActions;

        // Cached sibling views for Back-key stack (resolved lazily via GetComponentInChildren)
        private ShopTabView _cachedShopView;
        private EquipmentTabView _cachedEquipView;
        private PatrolModalView _cachedPatrolModal;
        private MissionsModalView _cachedMissionsModal;
        private MailAndLoginModalView _cachedMailModal;
        private SettingsModalView _cachedSettingsModal;
        private bool _backStackResolved;

        private int _activeTabIndex = TabBattle;
        private bool _subscribed;
        private bool _listenersWired;
        private float _lastBackExitTapTime = -10f;
        private bool _isLoadingScene;

        // Timer accumulators (1Hz updates for zero per-frame GC)
        private float _secondAccumulator;
        private int _lastDisplayedEnergyTimer = -1;

        // Toast animation state
        private float _toastTimer;

        // Zero-GC tab fade-in state (0.14s smooth unscaled transition)
        private const float TabFadeDurationSeconds = 0.14f;
        private CanvasGroup[] _tabCanvasGroups;
        private CanvasGroup _fadingTabGroup;
        private float _tabFadeElapsed;
        private bool _isFadingTab;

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

        // Gem Spend Confirmation state
        private Action _pendingGemConfirmOk;
        private Action _pendingGemConfirmCancel;

        public int ActiveTabIndex => _activeTabIndex;
        public bool IsAdPlaying => _adPlaying;
        public string ActiveAdPlacementId => _adPlacementId;
        public bool IsRewardPopupOpen => rewardPopupRoot != null && rewardPopupRoot.activeSelf;
        public bool IsIapPopupOpen => iapPopupRoot != null && iapPopupRoot.activeSelf;
        public bool IsGemConfirmOpen => gemConfirmRoot != null && gemConfirmRoot.activeSelf;
        public bool IsOfflineWelcomeOpen => offlineWelcomeRoot != null && offlineWelcomeRoot.activeSelf;
        public bool IsLoadingScene => _isLoadingScene;

        private void Awake()
        {
            ActiveInstance = this;
            CaptureInitialTabSprites();
            CacheTabCanvasGroups();
            WireListeners();
            HideAllOverlaysImmediate();
        }

        private void OnEnable()
        {
            SubscribeEvents();
            SelectTabInternal(_activeTabIndex, playAudio: false);
            Refresh();
        }

        private void OnDisable()
        {
            FinishActiveTabFadeImmediate();
            CancelPendingCallbacksOnDestroy();
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(ActiveInstance, this))
            {
                ActiveInstance = null;
            }

            // P0-2: Cancel any pending Ad / IAP / GemConfirm callbacks so DontDestroyOnLoad services never softlock!
            CancelPendingCallbacksOnDestroy();

            UnsubscribeEvents();
            UnwireListeners();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // P2-4: Android Back / Keyboard Escape handling
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                HandleBackKeyPressed();
            }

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

            // Smooth 0.14s zero-GC tab fade-in
            if (_isFadingTab)
            {
                if (_fadingTabGroup == null)
                {
                    _isFadingTab = false;
                }
                else
                {
                    _tabFadeElapsed += dt;
                    float t = Mathf.Clamp01(_tabFadeElapsed / TabFadeDurationSeconds);
                    float inv = 1f - t;
                    _fadingTabGroup.alpha = 1f - (inv * inv * inv);
                    if (t >= 1f)
                    {
                        _fadingTabGroup.alpha = 1f;
                        _fadingTabGroup = null;
                        _isFadingTab = false;
                    }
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
            CaptureInitialTabSprites();
            CacheTabCanvasGroups();

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupTabSprites(Sprite activeSprite, Sprite inactiveSprite)
        {
            tabActiveSprite = activeSprite;
            tabInactiveSprite = inactiveSprite;
            if (Application.isPlaying)
            {
                ApplyTabVisuals(_activeTabIndex);
            }
        }

        public void SetupExtraOverlays(
            GameObject gemConfirmPanel,
            TMP_Text gemConfirmTitle,
            TMP_Text gemConfirmBody,
            Button gemConfirmOkBtn,
            Button gemConfirmCancelBtn,
            GameObject offlineWelcomePanel,
            TMP_Text offlineWelcomeTime,
            TMP_Text offlineWelcomeBody,
            Transform offlineWelcomeGrid,
            MetaItemSlotUI offlineWelcomeSlotTmpl,
            Button offlineWelcomeClaimBtn,
            Button offlineWelcomeCloseBtn,
            GameObject loadingPanel,
            Image loadingProgressFill,
            TMP_Text loadingTipLabel,
            TMP_Text loadingStatusLabel)
        {
            UnwireListeners();

            gemConfirmRoot = gemConfirmPanel;
            gemConfirmTitleText = gemConfirmTitle;
            gemConfirmBodyText = gemConfirmBody;
            gemConfirmOkButton = gemConfirmOkBtn;
            gemConfirmCancelButton = gemConfirmCancelBtn;

            offlineWelcomeRoot = offlineWelcomePanel;
            offlineWelcomeTimeText = offlineWelcomeTime;
            offlineWelcomeBodyText = offlineWelcomeBody;
            offlineWelcomeGridRoot = offlineWelcomeGrid;
            offlineWelcomeSlotTemplate = offlineWelcomeSlotTmpl;
            offlineWelcomeClaimButton = offlineWelcomeClaimBtn;
            offlineWelcomeCloseButton = offlineWelcomeCloseBtn;

            loadingOverlayRoot = loadingPanel;
            loadingProgressFillImage = loadingProgressFill;
            loadingTipText = loadingTipLabel;
            loadingStatusText = loadingStatusLabel;

            if (offlineWelcomeSlotTemplate != null)
            {
                offlineWelcomeSlotTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
                HideExtraOverlaysImmediate();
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
            SelectTabInternal(index, playAudio: true);
        }

        private void SelectTabInternal(int index, bool playAudio)
        {
            int maxTabs = tabRoots != null && tabRoots.Length > 0 ? tabRoots.Length : 5;
            int clamped = Mathf.Clamp(index, 0, maxTabs - 1);
            bool changed = clamped != _activeTabIndex;
            _activeTabIndex = clamped;

            if (playAudio && changed)
            {
                MetaUIHelper.PlayTabSwitchSfx();
            }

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

            if (Application.isPlaying && changed)
            {
                BeginTabFadeIn(clamped);
            }
            else
            {
                FinishActiveTabFadeImmediate();
            }

            ApplyTabVisuals(clamped);
        }

        private void CacheTabCanvasGroups()
        {
            FinishActiveTabFadeImmediate();

            if (tabRoots == null || tabRoots.Length == 0)
            {
                _tabCanvasGroups = null;
                return;
            }

            if (_tabCanvasGroups == null || _tabCanvasGroups.Length != tabRoots.Length)
            {
                _tabCanvasGroups = new CanvasGroup[tabRoots.Length];
            }

            for (int i = 0; i < tabRoots.Length; i++)
            {
                GameObject root = tabRoots[i];
                if (root == null)
                {
                    _tabCanvasGroups[i] = null;
                    continue;
                }

                if (!root.TryGetComponent(out CanvasGroup cg) && Application.isPlaying)
                {
                    cg = root.AddComponent<CanvasGroup>();
                }

                _tabCanvasGroups[i] = cg;
            }
        }

        private void BeginTabFadeIn(int tabIndex)
        {
            FinishActiveTabFadeImmediate();

            if (tabRoots == null || tabIndex < 0 || tabIndex >= tabRoots.Length)
            {
                return;
            }

            if (_tabCanvasGroups == null || _tabCanvasGroups.Length != tabRoots.Length)
            {
                CacheTabCanvasGroups();
            }

            CanvasGroup cg = _tabCanvasGroups != null && tabIndex < _tabCanvasGroups.Length
                ? _tabCanvasGroups[tabIndex]
                : null;

            if (cg == null && tabRoots[tabIndex] != null)
            {
                tabRoots[tabIndex].TryGetComponent(out cg);
                if (_tabCanvasGroups != null && tabIndex < _tabCanvasGroups.Length)
                {
                    _tabCanvasGroups[tabIndex] = cg;
                }
            }

            if (cg == null)
            {
                return;
            }

            cg.alpha = 0f;
            _fadingTabGroup = cg;
            _tabFadeElapsed = 0f;
            _isFadingTab = true;
        }

        private void FinishActiveTabFadeImmediate()
        {
            if (_fadingTabGroup != null)
            {
                _fadingTabGroup.alpha = 1f;
                _fadingTabGroup = null;
            }

            _tabFadeElapsed = 0f;
            _isFadingTab = false;
        }

        private void ApplyTabVisuals(int activeIndex)
        {
            if (tabBackgrounds == null)
            {
                return;
            }

            bool hasBothSprites = tabActiveSprite != null && tabInactiveSprite != null;
            for (int i = 0; i < tabBackgrounds.Length; i++)
            {
                Image bg = tabBackgrounds[i];
                if (bg == null)
                {
                    continue;
                }

                bool isActive = i == activeIndex;
                if (hasBothSprites)
                {
                    bg.sprite = isActive ? tabActiveSprite : tabInactiveSprite;
                    bg.color = isActive ? MetaUIHelper.ColorTabSpriteActive : MetaUIHelper.ColorTabSpriteInactive;
                }
                else
                {
                    bg.color = isActive ? activeTabColor : inactiveTabColor;
                }
            }
        }

        private void CaptureInitialTabSprites()
        {
            if (tabBackgrounds == null || tabBackgrounds.Length == 0)
            {
                return;
            }

            if (tabActiveSprite == null && TabBattle < tabBackgrounds.Length && tabBackgrounds[TabBattle] != null)
            {
                tabActiveSprite = tabBackgrounds[TabBattle].sprite;
            }

            if (tabInactiveSprite == null)
            {
                for (int i = 0; i < tabBackgrounds.Length; i++)
                {
                    if (i != TabBattle && tabBackgrounds[i] != null && tabBackgrounds[i].sprite != null)
                    {
                        if (tabBackgrounds[i].sprite != tabActiveSprite)
                        {
                            tabInactiveSprite = tabBackgrounds[i].sprite;
                            break;
                        }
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
                toastRoot.transform.SetAsLastSibling();
            }

            if (toastCanvasGroup != null)
            {
                toastCanvasGroup.alpha = 1f;
                toastCanvasGroup.blocksRaycasts = false;
                toastCanvasGroup.interactable = false;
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
                WireListeners();
                ActivateModalToFront(rewardPopupRoot);
            }
        }

        public void CloseRewardPopup()
        {
            MetaUIHelper.PlayUiClick();
            if (rewardPopupRoot != null)
            {
                rewardPopupRoot.SetActive(false);
            }
        }

        public void ShowGemConfirmation(string title, string message, int gemCost, Action onConfirm, Action onCancel = null)
        {
            EnsureGemConfirmModalExists();
            _pendingGemConfirmOk = onConfirm;
            _pendingGemConfirmCancel = onCancel;

            if (gemConfirmTitleText != null)
            {
                gemConfirmTitleText.text = string.IsNullOrEmpty(title) ? "CONFIRM GEM SPEND" : title;
            }

            if (gemConfirmBodyText != null)
            {
                gemConfirmBodyText.text = string.IsNullOrEmpty(message)
                    ? string.Format("Spend {0} Gems to continue?", MetaUIHelper.FormatExact(gemCost))
                    : message;
            }

            if (gemConfirmRoot != null)
            {
                WireListeners();
                ActivateModalToFront(gemConfirmRoot);
            }
            else
            {
                Action confirm = _pendingGemConfirmOk;
                _pendingGemConfirmOk = null;
                _pendingGemConfirmCancel = null;
                confirm?.Invoke();
            }
        }

        public void ConfirmGemSpend()
        {
            MetaUIHelper.PlayUiClick();
            Action confirm = _pendingGemConfirmOk;
            _pendingGemConfirmOk = null;
            _pendingGemConfirmCancel = null;

            if (gemConfirmRoot != null)
            {
                gemConfirmRoot.SetActive(false);
            }

            confirm?.Invoke();
        }

        public void CancelGemSpend()
        {
            MetaUIHelper.PlayUiClick();
            Action cancel = _pendingGemConfirmCancel;
            _pendingGemConfirmOk = null;
            _pendingGemConfirmCancel = null;

            if (gemConfirmRoot != null)
            {
                gemConfirmRoot.SetActive(false);
            }

            cancel?.Invoke();
        }

        public void ShowOfflinePatrolWelcome(RewardBundle previewBundle, long elapsedSeconds)
        {
            if (previewBundle == null || previewBundle.IsEmpty)
            {
                return;
            }

            if (offlineWelcomeRoot == null)
            {
                ResolveBackStackViews();
                if (_cachedPatrolModal != null)
                {
                    _cachedPatrolModal.OpenModal();
                    ShowToast("Welcome back! Idle Patrol rewards are ready!");
                }
                else
                {
                    ShowRewardPopup(previewBundle);
                }
                return;
            }

            if (offlineWelcomeTimeText != null)
            {
                offlineWelcomeTimeText.text = "You were away for " + MetaUIHelper.FormatHHMMSS(elapsedSeconds);
            }

            if (offlineWelcomeBodyText != null)
            {
                offlineWelcomeBodyText.text = MetaUIHelper.FormatRewardSummary(previewBundle, "\n");
            }

            PopulateSlotGrid(
                previewBundle,
                offlineWelcomeGridRoot,
                offlineWelcomeSlotTemplate != null ? offlineWelcomeSlotTemplate : rewardItemTemplate,
                _spawnedWelcomeSlots);

            WireListeners();
            ActivateModalToFront(offlineWelcomeRoot);
        }

        public void ClaimOfflinePatrolWelcome()
        {
            MetaUIHelper.PlayClaimSfx();
            if (offlineWelcomeRoot != null)
            {
                offlineWelcomeRoot.SetActive(false);
            }

            MetaServices.Patrol?.ClaimIdlePatrol();
            Refresh();
        }

        public void CloseOfflinePatrolWelcome()
        {
            MetaUIHelper.PlayUiClick();
            if (offlineWelcomeRoot != null)
            {
                offlineWelcomeRoot.SetActive(false);
            }
        }

        public void ShowLoadingAndLoadScene(string sceneName, string tipText = null, Action onBeforeLoad = null)
        {
            if (_isLoadingScene || string.IsNullOrEmpty(sceneName))
            {
                return;
            }

            StartCoroutine(LoadSceneAsyncRoutine(sceneName, tipText, onBeforeLoad));
        }

        private IEnumerator LoadSceneAsyncRoutine(string sceneName, string tipText, Action onBeforeLoad)
        {
            _isLoadingScene = true;

            if (loadingOverlayRoot != null)
            {
                loadingOverlayRoot.SetActive(true);
                loadingOverlayRoot.transform.SetAsLastSibling();
            }

            if (loadingTipText != null)
            {
                loadingTipText.text = !string.IsNullOrEmpty(tipText)
                    ? tipText
                    : LoadingTips[UnityEngine.Random.Range(0, LoadingTips.Length)];
            }

            if (loadingProgressFillImage != null)
            {
                loadingProgressFillImage.fillAmount = 0.08f;
            }

            if (loadingStatusText != null)
            {
                loadingStatusText.text = "LOADING... 0%";
            }

            // Give one frame for the overlay to render smoothly before heavy scene load begins
            yield return null;

            onBeforeLoad?.Invoke();

            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
            if (op == null)
            {
                _isLoadingScene = false;
                if (loadingOverlayRoot != null)
                {
                    loadingOverlayRoot.SetActive(false);
                }
                yield break;
            }

            op.allowSceneActivation = false;
            float elapsed = 0f;
            const float minTransitionSeconds = 0.35f;

            while (!op.isDone)
            {
                elapsed += Time.unscaledDeltaTime;
                float rawProgress = Mathf.Clamp01(op.progress / 0.9f);
                float visualProgress = Mathf.Min(rawProgress, Mathf.Clamp01(elapsed / minTransitionSeconds));

                if (loadingProgressFillImage != null)
                {
                    loadingProgressFillImage.fillAmount = Mathf.Max(0.08f, visualProgress);
                }

                if (loadingStatusText != null)
                {
                    loadingStatusText.text = "LOADING... " + Mathf.RoundToInt(visualProgress * 100f) + "%";
                }

                if (op.progress >= 0.9f && elapsed >= minTransitionSeconds)
                {
                    if (loadingProgressFillImage != null)
                    {
                        loadingProgressFillImage.fillAmount = 1f;
                    }
                    if (loadingStatusText != null)
                    {
                        loadingStatusText.text = "DEPLOYING... 100%";
                    }
                    op.allowSceneActivation = true;
                }

                yield return null;
            }

            _isLoadingScene = false;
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
                WireListeners();
                ActivateModalToFront(adOverlayRoot);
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
            // Cleanly resolve any stale pending IAP callback before replacing it.
            if (_pendingIapCancel != null)
            {
                Action<string> previousCancel = _pendingIapCancel;
                _pendingIapConfirm = null;
                _pendingIapCancel = null;
                previousCancel.Invoke("Replaced by a new purchase request.");
            }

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
                WireListeners();
                if (iapConfirmButton != null)
                {
                    iapConfirmButton.interactable = true;
                }
                if (iapCancelButton != null)
                {
                    iapCancelButton.interactable = true;
                }
                ActivateModalToFront(iapPopupRoot);
            }
            else
            {
                // Fallback if IAP modal root is unassigned so purchases never softlock.
                ConfirmSimulatedIap();
            }
        }

        private static void ActivateModalToFront(GameObject modalRoot)
        {
            if (modalRoot == null)
            {
                return;
            }

            modalRoot.SetActive(true);
            modalRoot.transform.SetAsLastSibling();
            if (modalRoot.TryGetComponent(out CanvasGroup cg))
            {
                cg.interactable = true;
                cg.blocksRaycasts = true;
            }
        }

        public void ConfirmSimulatedIap()
        {
            MetaUIHelper.PlayClaimSfx();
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
            MetaUIHelper.PlayUiClick();
            Action<string> cancel = _pendingIapCancel;
            _pendingIapConfirm = null;
            _pendingIapCancel = null;

            if (iapPopupRoot != null)
            {
                iapPopupRoot.SetActive(false);
            }

            cancel?.Invoke("Purchase cancelled.");
        }

        private void CancelPendingCallbacksOnDestroy()
        {
            if (_adPlaying || _pendingAdFail != null || _pendingAdComplete != null)
            {
                _adPlaying = false;
                Action<string> adFail = _pendingAdFail;
                _pendingAdComplete = null;
                _pendingAdFail = null;
                adFail?.Invoke("Ad cancelled due to scene change.");
            }

            if (_pendingIapCancel != null || _pendingIapConfirm != null)
            {
                Action<string> iapCancel = _pendingIapCancel;
                _pendingIapConfirm = null;
                _pendingIapCancel = null;
                iapCancel?.Invoke("Purchase cancelled due to scene change.");
            }

            if (_pendingGemConfirmCancel != null || _pendingGemConfirmOk != null)
            {
                Action gemCancel = _pendingGemConfirmCancel;
                _pendingGemConfirmOk = null;
                _pendingGemConfirmCancel = null;
                gemCancel?.Invoke();
            }
        }

        private void HandleBackKeyPressed()
        {
            if (_isLoadingScene)
            {
                return;
            }

            // 1. Highest-priority global overlays
            if (_adPlaying)
            {
                CancelSimulatedAd();
                return;
            }

            if (IsIapPopupOpen)
            {
                CancelSimulatedIap();
                return;
            }

            if (IsGemConfirmOpen)
            {
                CancelGemSpend();
                return;
            }

            if (IsOfflineWelcomeOpen)
            {
                CloseOfflinePatrolWelcome();
                return;
            }

            if (IsRewardPopupOpen)
            {
                CloseRewardPopup();
                return;
            }

            // 2. Tab-scoped modals & sub-modes
            ResolveBackStackViews();

            if (_cachedShopView != null && _cachedShopView.IsChestRevealOpen)
            {
                _cachedShopView.CloseChestRevealModal();
                return;
            }

            if (_cachedEquipView != null && _cachedEquipView.IsInspectorOpen)
            {
                _cachedEquipView.CloseInspector();
                return;
            }

            if (_cachedEquipView != null && _cachedEquipView.IsMergeModeActive)
            {
                _cachedEquipView.SetMergeMode(false);
                return;
            }

            if (_cachedPatrolModal != null && _cachedPatrolModal.IsOpen)
            {
                _cachedPatrolModal.CloseModal();
                return;
            }

            if (_cachedMissionsModal != null && _cachedMissionsModal.IsOpen)
            {
                _cachedMissionsModal.CloseModal();
                return;
            }

            if (_cachedMailModal != null && _cachedMailModal.IsOpen)
            {
                _cachedMailModal.CloseModal();
                return;
            }

            if (_cachedSettingsModal != null && _cachedSettingsModal.IsOpen)
            {
                _cachedSettingsModal.CloseModal();
                return;
            }

            // 3. Return to Battle tab if on another tab
            if (_activeTabIndex != TabBattle)
            {
                SelectTab(TabBattle);
                return;
            }

            // 4. Double-tap Back on Battle tab to quit
            float now = Time.unscaledTime;
            if (now - _lastBackExitTapTime <= 2.2f)
            {
                Application.Quit();
            }
            else
            {
                _lastBackExitTapTime = now;
                ShowToast("Press Back again to exit.");
            }
        }

        private void ResolveBackStackViews()
        {
            if (_backStackResolved)
            {
                return;
            }

            Transform searchRoot = transform.root != null ? transform.root : transform;
            _cachedShopView = searchRoot.GetComponentInChildren<ShopTabView>(true);
            _cachedEquipView = searchRoot.GetComponentInChildren<EquipmentTabView>(true);
            _cachedPatrolModal = searchRoot.GetComponentInChildren<PatrolModalView>(true);
            _cachedMissionsModal = searchRoot.GetComponentInChildren<MissionsModalView>(true);
            _cachedMailModal = searchRoot.GetComponentInChildren<MailAndLoginModalView>(true);
            _cachedSettingsModal = searchRoot.GetComponentInChildren<SettingsModalView>(true);
            _backStackResolved = true;
        }

        private void EnsureGemConfirmModalExists()
        {
            if (gemConfirmRoot != null)
            {
                return;
            }

            // Runtime-safe fallback dialog if scene has not been rebuilt with GemConfirmModal yet
            Transform parent = iapPopupRoot != null && iapPopupRoot.transform.parent != null
                ? iapPopupRoot.transform.parent
                : transform;

            GameObject backdrop = new GameObject("GemConfirmModalFallback", typeof(RectTransform), typeof(Image));
            backdrop.transform.SetParent(parent, false);
            RectTransform backdropRt = backdrop.GetComponent<RectTransform>();
            backdropRt.anchorMin = Vector2.zero;
            backdropRt.anchorMax = Vector2.one;
            backdropRt.offsetMin = Vector2.zero;
            backdropRt.offsetMax = Vector2.zero;
            Image backdropImg = backdrop.GetComponent<Image>();
            backdropImg.color = MetaUIHelper.ColorScrimGlass;

            GameObject card = new GameObject("Card", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(backdrop.transform, false);
            RectTransform cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(780f, 420f);
            Image cardImg = card.GetComponent<Image>();
            cardImg.color = MetaUIHelper.ColorModalGlass;

            GameObject titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(card.transform, false);
            RectTransform titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -26f);
            titleRt.sizeDelta = new Vector2(-48f, 64f);
            TextMeshProUGUI titleTmp = titleGo.GetComponent<TextMeshProUGUI>();
            titleTmp.text = "CONFIRM GEM SPEND";
            titleTmp.fontSize = 36f;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.color = MetaUIHelper.ColorTextPrimary;
            titleTmp.alignment = TextAlignmentOptions.Center;

            GameObject bodyGo = new GameObject("Body", typeof(RectTransform), typeof(TextMeshProUGUI));
            bodyGo.transform.SetParent(card.transform, false);
            RectTransform bodyRt = bodyGo.GetComponent<RectTransform>();
            bodyRt.anchorMin = new Vector2(0f, 0.30f);
            bodyRt.anchorMax = new Vector2(1f, 0.78f);
            bodyRt.offsetMin = new Vector2(36f, 0f);
            bodyRt.offsetMax = new Vector2(-36f, 0f);
            TextMeshProUGUI bodyTmp = bodyGo.GetComponent<TextMeshProUGUI>();
            bodyTmp.fontSize = 26f;
            bodyTmp.color = Color.white;
            bodyTmp.alignment = TextAlignmentOptions.Center;
            bodyTmp.textWrappingMode = TextWrappingModes.Normal;

            Button cancelBtn = CreateFallbackButton("CancelBtn", card.transform, new Vector2(-175f, 68f), new Vector2(300f, 84f), MetaUIHelper.ColorBtnDisabled, "CANCEL");
            Button okBtn = CreateFallbackButton("ConfirmBtn", card.transform, new Vector2(175f, 68f), new Vector2(300f, 84f), MetaUIHelper.ColorBtnGreen, "SPEND GEMS");

            UnwireListeners();
            gemConfirmRoot = backdrop;
            gemConfirmTitleText = titleTmp;
            gemConfirmBodyText = bodyTmp;
            gemConfirmOkButton = okBtn;
            gemConfirmCancelButton = cancelBtn;
            gemConfirmRoot.SetActive(false);
            WireListeners();
        }

        private static Button CreateFallbackButton(string name, Transform parent, Vector2 anchoredPos, Vector2 size, Color bgColor, string labelText)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            Image img = go.GetComponent<Image>();
            img.color = bgColor;
            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = img;

            GameObject lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblGo.transform.SetParent(go.transform, false);
            RectTransform lblRt = lblGo.GetComponent<RectTransform>();
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = Vector2.zero;
            lblRt.offsetMax = Vector2.zero;
            TextMeshProUGUI tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = labelText;
            tmp.fontSize = 26f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;

            return btn;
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
            PopulateSlotGrid(bundle, rewardPopupGridRoot, rewardItemTemplate, _spawnedRewardSlots);
        }

        private static void PopulateSlotGrid(
            RewardBundle bundle,
            Transform gridRoot,
            MetaItemSlotUI template,
            List<MetaItemSlotUI> pool)
        {
            if (gridRoot == null || template == null || bundle == null)
            {
                return;
            }

            template.gameObject.SetActive(false);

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

                    MetaItemSlotUI slot = GetOrCreateSlot(pool, template, gridRoot, slotCursor++);
                    slot.BindCurrencyReward(entry.currency, entry.amount, MetaUIHelper.GetCurrencyIcon(entry.currency));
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

                    MetaItemSlotUI slot = GetOrCreateSlot(pool, template, gridRoot, slotCursor++);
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

                    MetaItemSlotUI slot = GetOrCreateSlot(pool, template, gridRoot, slotCursor++);
                    slot.BindModuleReward(drop);
                }
            }

            for (int i = slotCursor; i < pool.Count; i++)
            {
                if (pool[i] != null)
                {
                    pool[i].gameObject.SetActive(false);
                }
            }
        }

        private static MetaItemSlotUI GetOrCreateSlot(List<MetaItemSlotUI> pool, MetaItemSlotUI template, Transform parent, int index)
        {
            while (pool.Count <= index)
            {
                MetaItemSlotUI instance = Instantiate(template, parent);
                pool.Add(instance);
            }

            MetaItemSlotUI slot = pool[index];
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

            HideExtraOverlaysImmediate();
        }

        private void HideExtraOverlaysImmediate()
        {
            if (gemConfirmRoot != null)
            {
                gemConfirmRoot.SetActive(false);
            }

            if (offlineWelcomeRoot != null)
            {
                offlineWelcomeRoot.SetActive(false);
            }

            if (loadingOverlayRoot != null)
            {
                loadingOverlayRoot.SetActive(false);
            }
        }

        private void OnEnergyPlusClicked()
        {
            MetaUIHelper.PlayUiClick();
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
            MetaUIHelper.PlayUiClick();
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
            MetaEvents.OnSceneLoadRequested += HandleSceneLoadRequested;
            MetaEvents.OnOfflinePatrolWelcomeRequested += HandleOfflinePatrolWelcomeRequested;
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
            MetaEvents.OnSceneLoadRequested -= HandleSceneLoadRequested;
            MetaEvents.OnOfflinePatrolWelcomeRequested -= HandleOfflinePatrolWelcomeRequested;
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
        private void HandleSceneLoadRequested(string sceneName, Action onBeforeLoad)
            => ShowLoadingAndLoadScene(sceneName, null, onBeforeLoad);
        private void HandleOfflinePatrolWelcomeRequested(RewardBundle previewBundle, long elapsedSeconds)
            => ShowOfflinePatrolWelcome(previewBundle, elapsedSeconds);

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

            if (gemConfirmOkButton != null)
            {
                gemConfirmOkButton.onClick.AddListener(ConfirmGemSpend);
            }

            if (gemConfirmCancelButton != null)
            {
                gemConfirmCancelButton.onClick.AddListener(CancelGemSpend);
            }

            if (offlineWelcomeClaimButton != null)
            {
                offlineWelcomeClaimButton.onClick.AddListener(ClaimOfflinePatrolWelcome);
            }

            if (offlineWelcomeCloseButton != null)
            {
                offlineWelcomeCloseButton.onClick.AddListener(CloseOfflinePatrolWelcome);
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

            if (gemConfirmOkButton != null)
            {
                gemConfirmOkButton.onClick.RemoveListener(ConfirmGemSpend);
            }

            if (gemConfirmCancelButton != null)
            {
                gemConfirmCancelButton.onClick.RemoveListener(CancelGemSpend);
            }

            if (offlineWelcomeClaimButton != null)
            {
                offlineWelcomeClaimButton.onClick.RemoveListener(ClaimOfflinePatrolWelcome);
            }

            if (offlineWelcomeCloseButton != null)
            {
                offlineWelcomeCloseButton.onClick.RemoveListener(CloseOfflinePatrolWelcome);
            }

            _listenersWired = false;
        }
    }
}
