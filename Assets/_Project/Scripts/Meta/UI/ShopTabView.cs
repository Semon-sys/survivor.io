using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using SurvivorIO.Meta.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Shop Tab vertical ScrollRect controller covering 4 sections:
    /// 1) Daily Shop (6 offer cards + Ad Refresh 1/1),
    /// 2) Supply Chests (Army Crate, EDF Supplies, S-Grade Supplies with live Keys, Gems, Pity counters, 1x/10x/Free Ad),
    /// 3) Watch Video to Earn (Free Gems +50, Free Gold +1,500, Free Energy +15 with daily remaining caps),
    /// 4) Gem Store IAP (Starter Bundle + Gem packages with 2x FIRST TIME badges),
    /// plus the Chest Reveal Modal (1x or 10x equipment drop cards with rarity glow & S-Grade badge).
    /// </summary>
    public sealed class ShopTabView : MonoBehaviour
    {
        [Serializable]
        public sealed class ChestCardRefs
        {
            public ChestType chestType;
            public TMP_Text titleText;
            public TMP_Text keyAndCostText;
            public TMP_Text pityCounterText;
            public Button open1xButton;
            public TMP_Text open1xButtonText;
            public Button open10xButton;
            public TMP_Text open10xButtonText;
            public Button freeAdButton;
            public TMP_Text freeAdButtonText;
        }

        private readonly struct GemPackSpec
        {
            public readonly string productId;
            public readonly string title;
            public readonly string priceLabel;
            public readonly int baseGems;
            public readonly bool isStarterBundle;

            public GemPackSpec(string productId, string title, string priceLabel, int baseGems, bool isStarterBundle = false)
            {
                this.productId = productId;
                this.title = title;
                this.priceLabel = priceLabel;
                this.baseGems = baseGems;
                this.isStarterBundle = isStarterBundle;
            }
        }

        private readonly List<GemPackSpec> _storePacks = new List<GemPackSpec>(8);

        [Header("Section 1: Daily Shop")]
        [SerializeField] private MetaCardRowUI[] dailyOfferCards = new MetaCardRowUI[6];
        [SerializeField] private Button dailyAdRefreshButton;
        [SerializeField] private TMP_Text dailyAdRefreshButtonText;

        [Header("Section 2: Supply Chests (Army, EDF, S-Grade, Pet, Tech, Survivor)")]
        [SerializeField] private ChestCardRefs[] chestCards = new ChestCardRefs[6];

        [Header("Section 3: Watch Video to Earn")]
        [SerializeField] private Button adFreeGemsButton;
        [SerializeField] private TMP_Text adFreeGemsButtonText;
        [SerializeField] private Button adFreeGoldButton;
        [SerializeField] private TMP_Text adFreeGoldButtonText;
        [SerializeField] private Button adFreeEnergyButton;
        [SerializeField] private TMP_Text adFreeEnergyButtonText;

        [Header("Section 4: Gem Store (IAP)")]
        [SerializeField] private MetaCardRowUI[] iapPackCards = new MetaCardRowUI[6];

        [Header("Chest Reveal Modal")]
        [SerializeField] private GameObject chestRevealModalRoot;
        [SerializeField] private TMP_Text chestRevealTitleText;
        [SerializeField] private Transform chestRevealGridRoot;
        [SerializeField] private MetaItemSlotUI chestRevealCardTemplate;
        [SerializeField] private Button chestRevealConfirmButton;
        [SerializeField] private Button chestRevealSkipButton;
        [SerializeField] private Button chestRevealOpenAgainButton;
        [SerializeField] private TMP_Text chestRevealOpenAgainButtonText;

        private readonly List<MetaItemSlotUI> _pooledRevealCards = new List<MetaItemSlotUI>(12);
        private readonly List<bool> _revealCardIsJackpot = new List<bool>(12);
        private readonly List<MetaCardRowUI> _runtimeIapCards = new List<MetaCardRowUI>(8);
        private UnityEngine.Events.UnityAction[] _chest1xActions;
        private UnityEngine.Events.UnityAction[] _chest10xActions;
        private UnityEngine.Events.UnityAction[] _chestFreeAdActions;
        private bool _subscribed;
        private bool _listenersWired;

        // Animated gacha reveal + Open Again state
        private bool _revealAnimating;
        private float _revealElapsed;
        private int _revealActiveCount;
        private int _lastRevealSoundIdx = -1;
        private ChestType _lastOpenedChestType = ChestType.ArmyCrate;
        private int _lastOpenedChestCount = 1;
        private bool _hasLastOpenedChest;

        public bool IsChestRevealOpen => chestRevealModalRoot != null && chestRevealModalRoot.activeSelf;

        private void Awake()
        {
            BuildDynamicStorePackList();
            WireListeners();
            if (chestRevealCardTemplate != null)
            {
                chestRevealCardTemplate.gameObject.SetActive(false);
            }

            if (chestRevealModalRoot != null)
            {
                chestRevealModalRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            BuildDynamicStorePackList();
            SubscribeEvents();
            MetaServices.DailyShop?.EnsureOffersGenerated();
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
            if (!_revealAnimating || !IsChestRevealOpen)
            {
                return;
            }

            _revealElapsed += Time.unscaledDeltaTime;
            const float stagger = 0.085f;
            const float popDuration = 0.18f;
            bool anyRemaining = false;

            for (int i = 0; i < _revealActiveCount; i++)
            {
                if (i >= _pooledRevealCards.Count || _pooledRevealCards[i] == null)
                {
                    continue;
                }

                float localT = (_revealElapsed - (i * stagger)) / popDuration;
                if (localT < 0f)
                {
                    _pooledRevealCards[i].transform.localScale = Vector3.zero;
                    anyRemaining = true;
                    continue;
                }

                if (i > _lastRevealSoundIdx)
                {
                    _lastRevealSoundIdx = i;
                    bool isJackpot = i < _revealCardIsJackpot.Count && _revealCardIsJackpot[i];
                    if (isJackpot)
                    {
                        MetaUIHelper.PlayGachaRevealSfx();
                    }
                    else
                    {
                        MetaUIHelper.PlayUiClick();
                    }
                }

                if (localT >= 1f)
                {
                    _pooledRevealCards[i].transform.localScale = Vector3.one;
                }
                else
                {
                    float scale = localT < 0.7f
                        ? Mathf.Lerp(0.12f, 1.14f, localT / 0.7f)
                        : Mathf.Lerp(1.14f, 1f, (localT - 0.7f) / 0.3f);
                    _pooledRevealCards[i].transform.localScale = new Vector3(scale, scale, 1f);
                    anyRemaining = true;
                }
            }

            if (!anyRemaining)
            {
                FinishRevealAnimationState();
            }
        }

        public void SetupDailyShopReferences(
            MetaCardRowUI[] sixOfferCards,
            Button adRefreshBtn,
            TMP_Text adRefreshBtnLabel)
        {
            UnwireListeners();

            dailyOfferCards = sixOfferCards;
            dailyAdRefreshButton = adRefreshBtn;
            dailyAdRefreshButtonText = adRefreshBtnLabel;

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupSupplyChestReferences(ChestCardRefs[] threeChestCards)
        {
            UnwireListeners();
            chestCards = threeChestCards;
            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupVideoAndIapReferences(
            Button freeGemsBtn,
            TMP_Text freeGemsBtnLabel,
            Button freeGoldBtn,
            TMP_Text freeGoldBtnLabel,
            Button freeEnergyBtn,
            TMP_Text freeEnergyBtnLabel,
            MetaCardRowUI[] storePackCards)
        {
            UnwireListeners();

            adFreeGemsButton = freeGemsBtn;
            adFreeGemsButtonText = freeGemsBtnLabel;
            adFreeGoldButton = freeGoldBtn;
            adFreeGoldButtonText = freeGoldBtnLabel;
            adFreeEnergyButton = freeEnergyBtn;
            adFreeEnergyButtonText = freeEnergyBtnLabel;
            iapPackCards = storePackCards;
            _runtimeIapCards.Clear();

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupChestRevealReferences(
            GameObject modalRoot,
            TMP_Text modalTitle,
            Transform gridRoot,
            MetaItemSlotUI cardTemplate,
            Button confirmBtn)
        {
            UnwireListeners();

            chestRevealModalRoot = modalRoot;
            chestRevealTitleText = modalTitle;
            chestRevealGridRoot = gridRoot;
            chestRevealCardTemplate = cardTemplate;
            chestRevealConfirmButton = confirmBtn;

            if (chestRevealCardTemplate != null)
            {
                chestRevealCardTemplate.gameObject.SetActive(false);
            }

            if (chestRevealModalRoot != null)
            {
                chestRevealModalRoot.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupChestRevealExtras(Button skipBtn, Button openAgainBtn, TMP_Text openAgainLabel = null)
        {
            UnwireListeners();
            chestRevealSkipButton = skipBtn;
            chestRevealOpenAgainButton = openAgainBtn;
            chestRevealOpenAgainButtonText = openAgainLabel;
            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void Refresh()
        {
            RefreshDailyShopSection();
            RefreshSupplyChestsSection();
            RefreshVideoRewardsSection();
            RefreshGemStoreSection();
        }

        public void BuyDailyOffer(int offerIndex)
        {
            IDailyShopService daily = ResolveDailyShopService();
            if (daily == null)
            {
                MetaEvents.RaiseToastRequested("Daily Shop service is unavailable.");
                return;
            }

            // P2-12: Require Gem-Spend Confirmation before spending Gems on Daily Shop offers
            IReadOnlyList<DailyShopSlotState> offers = daily.Offers;
            if (offers != null && offerIndex >= 0 && offerIndex < offers.Count)
            {
                DailyShopSlotState offer = offers[offerIndex];
                if (!offer.purchased && !offer.isFreeOffer && offer.costCurrency == CurrencyType.Gems && offer.costAmount > 0)
                {
                    int ownedGems = MetaServices.Save != null ? MetaServices.Save.GetCurrency(CurrencyType.Gems) : 0;
                    if (ownedGems >= offer.costAmount && MetaNavigationController.ActiveInstance != null)
                    {
                        int capturedIndex = offerIndex;
                        string msg = string.Format(
                            "Spend {0} Gems to purchase\n<b>{1}</b>?",
                            MetaUIHelper.FormatExact(offer.costAmount),
                            offer.displayName);
                        MetaNavigationController.ActiveInstance.ShowGemConfirmation(
                            "CONFIRM GEM PURCHASE",
                            msg,
                            offer.costAmount,
                            () => ExecuteBuyDailyOffer(capturedIndex));
                        return;
                    }
                }
            }

            ExecuteBuyDailyOffer(offerIndex);
        }

        private void ExecuteBuyDailyOffer(int offerIndex)
        {
            IDailyShopService daily = ResolveDailyShopService();
            if (daily == null)
            {
                MetaEvents.RaiseToastRequested("Daily Shop service is unavailable.");
                return;
            }

            // P1-18: DailyShopSystem.TryBuyOffer emits RewardPopup via GrantRewardBundle(emitPopup: true)
            if (daily.TryBuyOffer(offerIndex, out _, out string failReason))
            {
                MetaUIHelper.PlayClaimSfx();
                Refresh();
            }
            else if (!string.IsNullOrEmpty(failReason))
            {
                MetaEvents.RaiseToastRequested(failReason);
            }
        }

        public void RefreshDailyShopWithAd()
        {
            MetaUIHelper.PlayUiClick();
            IDailyShopService daily = ResolveDailyShopService();
            if (daily == null)
            {
                MetaEvents.RaiseToastRequested("Daily Shop service is unavailable.");
                return;
            }

            if (!daily.CanRefreshWithAdToday)
            {
                MetaEvents.RaiseToastRequested("Daily Shop Ad Refresh already used today!");
                return;
            }

            // P1-18: DailyShopSystem.RefreshWithAd already raises the refreshed toast
            daily.RefreshWithAd(() =>
            {
                Refresh();
            });
        }

        public void OpenChest(ChestType chestType, int count)
        {
            IChestGachaService chests = MetaServices.Chests;
            if (chests == null)
            {
                return;
            }

            // P2-12: Require Gem-Spend Confirmation whenever opening a chest will spend Gems (keys < count)
            ChestConfigSO cfg = chests.GetChestConfig(chestType);
            CurrencyType keyCurr = cfg != null ? cfg.keyCurrency : GetFallbackKeyCurrency(chestType);
            int keys = MetaServices.Save != null ? MetaServices.Save.GetCurrency(keyCurr) : 0;
            int gemCost = count >= 10
                ? (cfg != null ? cfg.gemCostTen : GetFallbackGemCost(chestType, true))
                : (cfg != null ? cfg.gemCostSingle : GetFallbackGemCost(chestType, false));

            if (keys < count && gemCost > 0)
            {
                bool isHybrid = count == 10 && keys > 0;
                int effectiveGemCost = isHybrid
                    ? Mathf.Max(1, Mathf.CeilToInt(gemCost * ((count - keys) / (float)count)))
                    : gemCost;
                int ownedGems = MetaServices.Save != null ? MetaServices.Save.GetCurrency(CurrencyType.Gems) : 0;
                if (ownedGems >= effectiveGemCost && MetaNavigationController.ActiveInstance != null)
                {
                    string chestTitle = cfg != null && !string.IsNullOrEmpty(cfg.displayName)
                        ? cfg.displayName
                        : GetFallbackChestTitle(chestType);
                    string msg = isHybrid
                        ? string.Format(
                            "Use <b>{0} {1}</b> + <b>{2} Gems</b>\nto open {3}x {4}?",
                            keys,
                            MetaUIHelper.GetCurrencyShortName(keyCurr),
                            MetaUIHelper.FormatExact(effectiveGemCost),
                            count,
                            chestTitle)
                        : string.Format(
                            "Spend <b>{0} Gems</b> to open {1}x {2}?",
                            MetaUIHelper.FormatExact(effectiveGemCost),
                            count,
                            chestTitle);
                    ChestType capturedType = chestType;
                    int capturedCount = count;
                    MetaNavigationController.ActiveInstance.ShowGemConfirmation(
                        "CONFIRM CHEST OPEN",
                        msg,
                        effectiveGemCost,
                        () => ExecuteOpenChest(capturedType, capturedCount));
                    return;
                }
            }

            ExecuteOpenChest(chestType, count);
        }

        private void ExecuteOpenChest(ChestType chestType, int count)
        {
            IChestGachaService chests = MetaServices.Chests;
            if (chests == null)
            {
                return;
            }

            if (chests.TryOpenChest(chestType, count, out RewardBundle rewards, out string failReason))
            {
                _lastOpenedChestType = chestType;
                _lastOpenedChestCount = count;
                _hasLastOpenedChest = true;
                ShowChestRevealModal(rewards);
                Refresh();
            }
            else if (!string.IsNullOrEmpty(failReason))
            {
                MetaEvents.RaiseToastRequested(failReason);
            }
        }

        public void OpenFreeArmyChestAd()
        {
            MetaUIHelper.PlayUiClick();
            IChestGachaService chests = MetaServices.Chests;
            if (chests == null)
            {
                return;
            }

            if (!chests.CanWatchFreeArmyAdToday)
            {
                MetaEvents.RaiseToastRequested("Daily Free Army Crate ad already claimed today!");
                return;
            }

            chests.OpenFreeArmyChestWithAd(rewards =>
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    _lastOpenedChestType = ChestType.ArmyCrate;
                    _lastOpenedChestCount = 1;
                    _hasLastOpenedChest = true;
                    ShowChestRevealModal(rewards);
                }
                Refresh();
            });
        }

        public void OpenFreePetChestAd()
        {
            MetaUIHelper.PlayUiClick();
            IChestGachaService chests = MetaServices.Chests;
            if (chests == null)
            {
                return;
            }

            if (!chests.CanWatchFreePetAdToday)
            {
                MetaEvents.RaiseToastRequested("Daily Free Pet Supplies ad already claimed today!");
                return;
            }

            chests.OpenFreePetChestWithAd(rewards =>
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    _lastOpenedChestType = ChestType.PetSupplies;
                    _lastOpenedChestCount = 1;
                    _hasLastOpenedChest = true;
                    ShowChestRevealModal(rewards);
                }
                Refresh();
            });
        }

        public void WatchAdFreeGems()
        {
            MetaUIHelper.PlayUiClick();
            IGemAndAdStoreService store = ResolveGemStoreService();
            if (store == null)
            {
                MetaEvents.RaiseToastRequested("Store service is unavailable.");
                return;
            }

            store.WatchAdForReward("ad_free_gems", CurrencyType.Gems, 50, 3, _ => Refresh());
        }

        public void WatchAdFreeGold()
        {
            MetaUIHelper.PlayUiClick();
            IGemAndAdStoreService store = ResolveGemStoreService();
            if (store == null)
            {
                MetaEvents.RaiseToastRequested("Store service is unavailable.");
                return;
            }

            store.WatchAdForReward("ad_free_gold", CurrencyType.Gold, 1500, 3, _ => Refresh());
        }

        public void WatchAdFreeEnergy()
        {
            MetaUIHelper.PlayUiClick();
            IGemAndAdStoreService store = ResolveGemStoreService();
            if (store == null)
            {
                MetaEvents.RaiseToastRequested("Store service is unavailable.");
                return;
            }

            store.WatchAdForReward("ad_free_energy", CurrencyType.Energy, 15, 2, _ => Refresh());
        }

        public void PurchaseStorePack(int packIndex)
        {
            BuildDynamicStorePackList();
            if (packIndex < 0 || packIndex >= _storePacks.Count)
            {
                return;
            }

            IGemAndAdStoreService store = ResolveGemStoreService();
            if (store == null)
            {
                MetaEvents.RaiseToastRequested("Store service is unavailable.");
                return;
            }

            GemPackSpec pack = _storePacks[packIndex];
            if (pack.isStarterBundle)
            {
                store.PurchaseStarterBundle(_ => Refresh());
            }
            else
            {
                store.PurchaseGemPack(pack.productId, pack.title, pack.priceLabel, pack.baseGems, _ => Refresh());
            }
        }

        private static IGemAndAdStoreService ResolveGemStoreService()
        {
            if (MetaServices.GemStore != null)
            {
                return MetaServices.GemStore;
            }

            GemAndAdStore found = FindFirstObjectByType<GemAndAdStore>();
            if (found != null)
            {
                found.Initialize();
            }

            return MetaServices.GemStore;
        }

        private static IDailyShopService ResolveDailyShopService()
        {
            if (MetaServices.DailyShop != null)
            {
                return MetaServices.DailyShop;
            }

            DailyShopSystem found = FindFirstObjectByType<DailyShopSystem>();
            if (found != null)
            {
                found.Initialize();
            }

            return MetaServices.DailyShop;
        }

        public void ShowChestReveal(RewardBundle bundle) => ShowChestRevealModal(bundle);

        public void ShowChestRevealModal(RewardBundle bundle)
        {
            if (bundle == null || bundle.IsEmpty)
            {
                return;
            }

            if (chestRevealTitleText != null)
            {
                chestRevealTitleText.text = string.IsNullOrEmpty(bundle.sourceTitle)
                    ? "Supply Crate Opened!"
                    : bundle.sourceTitle;
            }

            _revealCardIsJackpot.Clear();
            int slotIdx = 0;

            if (chestRevealGridRoot != null && chestRevealCardTemplate != null)
            {
                if (bundle.equipmentDrops != null)
                {
                    for (int i = 0; i < bundle.equipmentDrops.Count; i++)
                    {
                        EquipmentRewardGrant drop = bundle.equipmentDrops[i];
                        EquipmentItemSO def = MetaServices.Equipment != null
                            ? MetaServices.Equipment.GetDefinition(drop.itemId)
                            : MetaServices.Database != null ? MetaServices.Database.FindEquipment(drop.itemId) : null;

                        MetaItemSlotUI card = GetOrCreateRevealCard(slotIdx++);
                        card.BindEquipmentReward(drop, def);
                        card.transform.localScale = Vector3.zero;
                        bool isJackpot = drop.rarity >= ItemRarity.Excellent || (def != null && def.grade == ItemGrade.SGrade);
                        _revealCardIsJackpot.Add(isJackpot);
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

                        MetaItemSlotUI card = GetOrCreateRevealCard(slotIdx++);
                        card.BindModuleReward(drop);
                        card.transform.localScale = Vector3.zero;
                        _revealCardIsJackpot.Add(drop.rarity >= ItemRarity.Excellent);
                    }
                }

                if (bundle.currencies != null)
                {
                    for (int i = 0; i < bundle.currencies.Count; i++)
                    {
                        CurrencyAmount curr = bundle.currencies[i];
                        if (curr.amount <= 0)
                        {
                            continue;
                        }

                        MetaItemSlotUI card = GetOrCreateRevealCard(slotIdx++);
                        card.BindCurrencyReward(curr.currency, curr.amount, MetaUIHelper.GetCurrencyIcon(curr.currency));
                        card.transform.localScale = Vector3.zero;
                        _revealCardIsJackpot.Add(false);
                    }
                }

                for (int i = slotIdx; i < _pooledRevealCards.Count; i++)
                {
                    if (_pooledRevealCards[i] != null)
                    {
                        _pooledRevealCards[i].gameObject.SetActive(false);
                    }
                }
            }

            _revealActiveCount = slotIdx;
            _revealElapsed = 0f;
            _lastRevealSoundIdx = -1;
            _revealAnimating = slotIdx > 0;

            if (chestRevealSkipButton != null)
            {
                chestRevealSkipButton.gameObject.SetActive(_revealAnimating && slotIdx > 1);
            }

            RefreshRevealOpenAgainButton();

            if (chestRevealModalRoot != null)
            {
                chestRevealModalRoot.SetActive(true);
                chestRevealModalRoot.transform.SetAsLastSibling();
                if (chestRevealModalRoot.TryGetComponent(out CanvasGroup cg))
                {
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }
            }
        }

        public void SkipChestRevealAnimation()
        {
            MetaUIHelper.PlayUiClick();
            for (int i = 0; i < _revealActiveCount && i < _pooledRevealCards.Count; i++)
            {
                if (_pooledRevealCards[i] != null)
                {
                    _pooledRevealCards[i].transform.localScale = Vector3.one;
                }
            }

            FinishRevealAnimationState();
        }

        public void OpenLastChestAgain()
        {
            MetaUIHelper.PlayUiClick();
            if (!_hasLastOpenedChest)
            {
                CloseChestRevealModal();
                return;
            }

            SkipChestRevealAnimation();
            OpenChest(_lastOpenedChestType, _lastOpenedChestCount);
        }

        public void CloseChestRevealModal()
        {
            MetaUIHelper.PlayUiClick();
            _revealAnimating = false;
            if (chestRevealModalRoot != null)
            {
                chestRevealModalRoot.SetActive(false);
            }
        }

        private void FinishRevealAnimationState()
        {
            _revealAnimating = false;
            if (chestRevealSkipButton != null)
            {
                chestRevealSkipButton.gameObject.SetActive(false);
            }
        }

        private void RefreshRevealOpenAgainButton()
        {
            if (chestRevealOpenAgainButton == null)
            {
                return;
            }

            chestRevealOpenAgainButton.gameObject.SetActive(_hasLastOpenedChest);
            if (!_hasLastOpenedChest)
            {
                return;
            }

            IChestGachaService chests = MetaServices.Chests;
            ISaveService save = MetaServices.Save;
            ChestConfigSO cfg = chests != null ? chests.GetChestConfig(_lastOpenedChestType) : null;
            CurrencyType keyCurr = cfg != null ? cfg.keyCurrency : GetFallbackKeyCurrency(_lastOpenedChestType);
            int keys = save != null ? save.GetCurrency(keyCurr) : 0;
            int gemCost = _lastOpenedChestCount >= 10
                ? (cfg != null ? cfg.gemCostTen : GetFallbackGemCost(_lastOpenedChestType, true))
                : (cfg != null ? cfg.gemCostSingle : GetFallbackGemCost(_lastOpenedChestType, false));

            bool useKeys = keys >= _lastOpenedChestCount;
            bool isHybrid = !useKeys && _lastOpenedChestCount == 10 && keys > 0;
            int effectiveGems = isHybrid
                ? Mathf.Max(1, Mathf.CeilToInt(gemCost * ((_lastOpenedChestCount - keys) / (float)_lastOpenedChestCount)))
                : gemCost;
            bool canAfford = useKeys || (save != null && save.GetCurrency(CurrencyType.Gems) >= effectiveGems);
            MetaUIHelper.ApplyButtonColor(
                chestRevealOpenAgainButton,
                useKeys ? MetaUIHelper.ColorBtnGreen : (canAfford ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnDisabled));

            if (chestRevealOpenAgainButtonText != null)
            {
                string unitShort = keyCurr == CurrencyType.SurvivorTicket ? "TKT" : "KEY";
                string costStr = useKeys
                    ? (_lastOpenedChestCount + " " + unitShort)
                    : (isHybrid
                        ? string.Format("{0} {1}+{2}G", keys, unitShort, effectiveGems)
                        : (effectiveGems + " Gems"));
                chestRevealOpenAgainButtonText.text = string.Format("OPEN {0}x AGAIN ({1})", _lastOpenedChestCount, costStr);
            }
        }

        private void RefreshDailyShopSection()
        {
            IDailyShopService daily = ResolveDailyShopService();
            IReadOnlyList<DailyShopSlotState> offers = daily != null ? daily.Offers : null;

            if (dailyOfferCards != null)
            {
                for (int i = 0; i < dailyOfferCards.Length; i++)
                {
                    MetaCardRowUI card = dailyOfferCards[i];
                    if (card == null)
                    {
                        continue;
                    }

                    if (offers == null || i >= offers.Count)
                    {
                        card.gameObject.SetActive(false);
                        continue;
                    }

                    card.gameObject.SetActive(true);
                    DailyShopSlotState offer = offers[i];
                    int capturedIndex = i;
                    string rewardDesc = offer.isEquipmentOffer
                        ? MetaUIHelper.GetRarityDisplayName(offer.rewardEquipmentRarity) + " Gear"
                        : "+" + MetaUIHelper.FormatExact(offer.rewardAmount) + " " + MetaUIHelper.GetCurrencyShortName(offer.rewardCurrency);
                    string costLabel = offer.purchased
                        ? "SOLD OUT"
                        : (offer.isFreeOffer
                            ? "FREE"
                            : MetaUIHelper.FormatExact(offer.costAmount) + " " + MetaUIHelper.GetCurrencyShortName(offer.costCurrency));

                    Sprite offerIcon = null;
                    if (offer.isEquipmentOffer)
                    {
                        EquipmentItemSO eqDef = MetaServices.Database != null
                            ? MetaServices.Database.FindEquipment(offer.rewardEquipmentItemId)
                            : MetaServices.Equipment?.GetDefinition(offer.rewardEquipmentItemId);
                        offerIcon = eqDef != null ? eqDef.icon : null;
                    }
                    else
                    {
                        offerIcon = MetaUIHelper.GetCurrencyIcon(offer.rewardCurrency);
                    }

                    bool canAfford = offer.isFreeOffer
                        || (MetaServices.Save != null && MetaServices.Save.GetCurrency(offer.costCurrency) >= offer.costAmount);
                    Color btnColor = offer.purchased
                        ? MetaUIHelper.ColorBtnDisabled
                        : (offer.isFreeOffer
                            ? MetaUIHelper.ColorBtnGreen
                            : (canAfford
                                ? (offer.costCurrency == CurrencyType.Gems ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnBlue)
                                : MetaUIHelper.ColorBtnDisabled));

                    card.Bind(
                        offer.displayName,
                        rewardDesc,
                        offer.isFreeOffer ? "Daily Freebie" : "Daily Deal",
                        costLabel,
                        !offer.purchased,
                        () => BuyDailyOffer(capturedIndex),
                        -1f,
                        offer.isFreeOffer && !offer.purchased ? "FREE" : (offer.purchased ? "SOLD" : null),
                        offer.purchased
                            ? MetaUIHelper.ColorCardGlassDim
                            : MetaUIHelper.ColorCardGlassActive,
                        offerIcon,
                        btnColor);
                }
            }

            bool canRefresh = daily != null && daily.CanRefreshWithAdToday;
            if (dailyAdRefreshButton != null)
            {
                dailyAdRefreshButton.interactable = canRefresh;
                MetaUIHelper.ApplyButtonColor(dailyAdRefreshButton, canRefresh ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            }

            if (dailyAdRefreshButtonText != null)
            {
                dailyAdRefreshButtonText.text = canRefresh ? "Ad Refresh (1/1)" : "Ad Refresh (0/1)";
            }
        }

        private void RefreshSupplyChestsSection()
        {
            if (chestCards == null)
            {
                return;
            }

            IChestGachaService chests = MetaServices.Chests;
            ISaveService save = MetaServices.Save;

            for (int i = 0; i < chestCards.Length; i++)
            {
                ChestCardRefs card = chestCards[i];
                if (card == null)
                {
                    continue;
                }

                ChestConfigSO cfg = chests != null ? chests.GetChestConfig(card.chestType) : null;
                CurrencyType keyCurr = cfg != null ? cfg.keyCurrency : GetFallbackKeyCurrency(card.chestType);
                int keys = save != null ? save.GetCurrency(keyCurr) : 0;
                int gemSingle = cfg != null ? cfg.gemCostSingle : GetFallbackGemCost(card.chestType, false);
                int gemTen = cfg != null ? cfg.gemCostTen : GetFallbackGemCost(card.chestType, true);

                if (card.titleText != null)
                {
                    card.titleText.text = cfg != null && !string.IsNullOrEmpty(cfg.displayName)
                        ? cfg.displayName
                        : GetFallbackChestTitle(card.chestType);
                }

                if (card.keyAndCostText != null)
                {
                    string keyName = MetaUIHelper.GetCurrencyShortName(keyCurr);
                    card.keyAndCostText.text = string.Format("Keys: {0} ({1})  |  1x: {2} Gems  |  10x: {3} Gems", keys, keyName, gemSingle, gemTen);
                }

                if (card.pityCounterText != null)
                {
                    card.pityCounterText.text = FormatChestPity(card.chestType, chests);
                }

                int ownedGems = save != null ? save.GetCurrency(CurrencyType.Gems) : 0;

                if (card.open1xButton != null)
                {
                    bool useKey1 = keys >= 1;
                    bool canAfford1 = useKey1 || ownedGems >= gemSingle;
                    MetaUIHelper.ApplyButtonColor(
                        card.open1xButton,
                        useKey1 ? MetaUIHelper.ColorBtnGreen : (canAfford1 ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnDisabled));
                }

                if (card.open1xButtonText != null)
                {
                    string unit1 = keyCurr == CurrencyType.SurvivorTicket ? "1 TKT" : "1 KEY";
                    card.open1xButtonText.text = keys >= 1
                        ? "OPEN 1x (" + unit1 + ")"
                        : "OPEN 1x (" + gemSingle + " Gems)";
                }

                bool useKey10 = keys >= 10;
                bool isHybrid10 = !useKey10 && keys > 0;
                int effectiveGem10 = isHybrid10
                    ? Mathf.Max(1, Mathf.CeilToInt(gemTen * ((10 - keys) / 10f)))
                    : gemTen;

                if (card.open10xButton != null)
                {
                    bool canAfford10 = useKey10 || ownedGems >= effectiveGem10;
                    MetaUIHelper.ApplyButtonColor(
                        card.open10xButton,
                        useKey10 ? MetaUIHelper.ColorBtnGreen : (canAfford10 ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnDisabled));
                }

                if (card.open10xButtonText != null)
                {
                    string unit10 = keyCurr == CurrencyType.SurvivorTicket ? "10 TKTS" : "10 KEYS";
                    string unitShort = keyCurr == CurrencyType.SurvivorTicket ? "TKT" : "KEY";
                    card.open10xButtonText.text = useKey10
                        ? "OPEN 10x (" + unit10 + ")"
                        : (isHybrid10
                            ? string.Format("OPEN 10x ({0} {1} + {2}G)", keys, unitShort, effectiveGem10)
                            : "OPEN 10x (" + gemTen + " Gems)");
                }

                if (card.freeAdButton != null)
                {
                    bool isArmyAd = card.chestType == ChestType.ArmyCrate && (cfg == null || cfg.allowDailyFreeAd);
                    bool isPetAd = card.chestType == ChestType.PetSupplies && (cfg == null || cfg.allowDailyFreeAd);
                    bool allowAd = isArmyAd || isPetAd;
                    card.freeAdButton.gameObject.SetActive(allowAd);
                    if (allowAd)
                    {
                        bool canAd = chests != null && (isArmyAd ? chests.CanWatchFreeArmyAdToday : chests.CanWatchFreePetAdToday);
                        card.freeAdButton.interactable = canAd;
                        MetaUIHelper.ApplyButtonColor(card.freeAdButton, canAd ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
                        if (card.freeAdButtonText != null)
                        {
                            card.freeAdButtonText.text = canAd ? "FREE AD (1/1)" : "FREE AD (0/1)";
                        }
                    }
                }
            }
        }

        private string FormatChestPity(ChestType type, IChestGachaService chests)
        {
            if (chests == null)
            {
                return string.Empty;
            }

            switch (type)
            {
                case ChestType.ArmyCrate:
                    return "Guaranteed Common - Better Equipment";
                case ChestType.EDFSupplies:
                    return string.Format("{0} pulls to guaranteed Excellent", chests.EdfPullsUntilExcellent);
                case ChestType.SGradeSupplies:
                    return string.Format("{0} pulls to Excellent  |  {1} pulls to S-Grade!", chests.SGradePullsUntilExcellent, chests.SGradePullsUntilSGrade);
                case ChestType.PetSupplies:
                    return string.Format("{0} pulls to guaranteed Excellent Pet", chests.PetPullsUntilExcellent);
                case ChestType.TechPartCrate:
                    return string.Format("{0} pulls to guaranteed Excellent Tech", chests.TechPullsUntilExcellent);
                case ChestType.SurvivorCapsule:
                    return string.Format("{0} pulls to Rare/S-Grade Jackpot!", chests.SurvivorPullsUntilGuaranteed);
                default:
                    return string.Empty;
            }
        }

        private static CurrencyType GetFallbackKeyCurrency(ChestType type)
        {
            switch (type)
            {
                case ChestType.ArmyCrate: return CurrencyType.ArmyKey;
                case ChestType.EDFSupplies: return CurrencyType.EDFKey;
                case ChestType.SGradeSupplies: return CurrencyType.SGradeKey;
                case ChestType.PetSupplies: return CurrencyType.PetKey;
                case ChestType.TechPartCrate: return CurrencyType.TechKey;
                case ChestType.SurvivorCapsule: return CurrencyType.SurvivorTicket;
                default: return CurrencyType.ArmyKey;
            }
        }

        private static int GetFallbackGemCost(ChestType type, bool isTenPull)
        {
            switch (type)
            {
                case ChestType.ArmyCrate: return isTenPull ? 720 : 80;
                case ChestType.EDFSupplies: return isTenPull ? 2680 : 300;
                case ChestType.SGradeSupplies: return isTenPull ? 2680 : 300;
                case ChestType.PetSupplies: return isTenPull ? 2280 : 250;
                case ChestType.TechPartCrate: return isTenPull ? 1800 : 200;
                case ChestType.SurvivorCapsule: return isTenPull ? 2680 : 300;
                default: return isTenPull ? 720 : 80;
            }
        }

        private static string GetFallbackChestTitle(ChestType type)
        {
            switch (type)
            {
                case ChestType.ArmyCrate: return "Army Crate";
                case ChestType.EDFSupplies: return "EDF Supplies";
                case ChestType.SGradeSupplies: return "S-Grade Supplies";
                case ChestType.PetSupplies: return "Pet Supplies";
                case ChestType.TechPartCrate: return "Tech Part Crate";
                case ChestType.SurvivorCapsule: return "Survivor Capsule";
                default: return type.ToString();
            }
        }

        private void RefreshVideoRewardsSection()
        {
            IGemAndAdStoreService store = ResolveGemStoreService();
            Color cardActiveBg = MetaUIHelper.ColorCardGlassActive;
            Color cardEmptyBg = MetaUIHelper.ColorCardGlassDim;
            Color textActive = MetaUIHelper.ColorTextPrimary;
            Color textMuted = MetaUIHelper.ColorTextMuted;

            int gemsRem = store != null ? store.GetAdRewardRemaining("ad_free_gems", 3) : 0;
            if (adFreeGemsButtonText != null)
            {
                adFreeGemsButtonText.text = string.Format("Free +50 Gems\n({0}/3)", gemsRem);
                adFreeGemsButtonText.color = gemsRem > 0 ? textActive : textMuted;
            }
            if (adFreeGemsButton != null)
            {
                adFreeGemsButton.interactable = gemsRem > 0;
                MetaUIHelper.ApplyButtonColor(adFreeGemsButton, gemsRem > 0 ? cardActiveBg : cardEmptyBg);
            }

            int goldRem = store != null ? store.GetAdRewardRemaining("ad_free_gold", 3) : 0;
            if (adFreeGoldButtonText != null)
            {
                adFreeGoldButtonText.text = string.Format("Free +1,500 Gold\n({0}/3)", goldRem);
                adFreeGoldButtonText.color = goldRem > 0 ? textActive : textMuted;
            }
            if (adFreeGoldButton != null)
            {
                adFreeGoldButton.interactable = goldRem > 0;
                MetaUIHelper.ApplyButtonColor(adFreeGoldButton, goldRem > 0 ? cardActiveBg : cardEmptyBg);
            }

            int energyRem = store != null ? store.GetAdRewardRemaining("ad_free_energy", 2) : 0;
            if (adFreeEnergyButtonText != null)
            {
                adFreeEnergyButtonText.text = string.Format("Free +15 Energy\n({0}/2)", energyRem);
                adFreeEnergyButtonText.color = energyRem > 0 ? textActive : textMuted;
            }
            if (adFreeEnergyButton != null)
            {
                adFreeEnergyButton.interactable = energyRem > 0;
                MetaUIHelper.ApplyButtonColor(adFreeEnergyButton, energyRem > 0 ? cardActiveBg : cardEmptyBg);
            }
        }

        private void BuildDynamicStorePackList()
        {
            if (_storePacks.Count > 0)
            {
                return;
            }

            _storePacks.Add(new GemPackSpec(
                GemAndAdStore.StarterBundleProductId,
                GemAndAdStore.StarterBundleDisplayName,
                GemAndAdStore.StarterBundlePriceLabel,
                GemAndAdStore.StarterBundleGems,
                true));

            GemPackDefinition[] packs = GemAndAdStore.GemPacks;
            if (packs != null)
            {
                for (int i = 0; i < packs.Length; i++)
                {
                    GemPackDefinition def = packs[i];
                    _storePacks.Add(new GemPackSpec(def.productId, def.displayName, def.priceLabel, def.baseGems, false));
                }
            }
        }

        private void RefreshGemStoreSection()
        {
            BuildDynamicStorePackList();
            if ((iapPackCards == null || iapPackCards.Length == 0) && _runtimeIapCards.Count == 0)
            {
                return;
            }

            // Ensure runtime card pool covers all 6 packs (including Vault of Gems) even if older scene wired 5
            if (_runtimeIapCards.Count == 0 && iapPackCards != null)
            {
                for (int i = 0; i < iapPackCards.Length; i++)
                {
                    if (iapPackCards[i] != null)
                    {
                        _runtimeIapCards.Add(iapPackCards[i]);
                    }
                }
            }

            if (_runtimeIapCards.Count > 0 && _runtimeIapCards.Count < _storePacks.Count)
            {
                MetaCardRowUI template = _runtimeIapCards[_runtimeIapCards.Count - 1];
                Transform parent = template != null ? template.transform.parent : null;
                while (_runtimeIapCards.Count < _storePacks.Count && template != null && parent != null)
                {
                    MetaCardRowUI extra = Instantiate(template, parent);
                    extra.name = "GemPackCard_" + _runtimeIapCards.Count;
                    _runtimeIapCards.Add(extra);
                }
            }

            IIAPService iap = MetaServices.IAP;
            Sprite gemIcon = MetaUIHelper.GetCurrencyIcon(CurrencyType.Gems);
            Sprite sKeyIcon = MetaUIHelper.GetCurrencyIcon(CurrencyType.SGradeKey);

            int count = Mathf.Min(_runtimeIapCards.Count, _storePacks.Count);
            for (int i = 0; i < count; i++)
            {
                MetaCardRowUI card = _runtimeIapCards[i];
                if (card == null)
                {
                    continue;
                }

                card.gameObject.SetActive(true);
                GemPackSpec pack = _storePacks[i];
                bool hasFirstTime = iap != null && iap.HasFirstTimeBonus(pack.productId);
                bool starterOwned = pack.isStarterBundle && iap != null && !hasFirstTime;
                int capturedIndex = i;

                string subtitle = pack.isStarterBundle
                    ? "1,200 Gems + 3 S-Keys + 10K Gold + Excellent Kunai"
                    : (hasFirstTime
                        ? string.Format("{0} + {0} BONUS Gems!", MetaUIHelper.FormatExact(pack.baseGems))
                        : MetaUIHelper.FormatExact(pack.baseGems) + " Gems");

                string badge = pack.isStarterBundle
                    ? (starterOwned ? "OWNED" : "BEST VALUE")
                    : (hasFirstTime ? "2x FIRST TIME" : null);

                Color btnColor = starterOwned
                    ? MetaUIHelper.ColorBtnDisabled
                    : (pack.isStarterBundle ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnGreen);

                string detailText = pack.isStarterBundle
                    ? (starterOwned ? "Claimed on this account" : "One-Time Starter Pack")
                    : (hasFirstTime ? "2x First-Time Bonus Active!" : "Instant Delivery");

                card.Bind(
                    pack.title,
                    subtitle,
                    detailText,
                    starterOwned ? "PURCHASED" : pack.priceLabel,
                    !starterOwned,
                    () => PurchaseStorePack(capturedIndex),
                    -1f,
                    badge,
                    pack.isStarterBundle
                        ? MetaUIHelper.ColorCardGlassHighlight
                        : MetaUIHelper.ColorCardGlassActive,
                    pack.isStarterBundle && sKeyIcon != null ? sKeyIcon : gemIcon,
                    btnColor);
            }

            for (int i = count; i < _runtimeIapCards.Count; i++)
            {
                if (_runtimeIapCards[i] != null)
                {
                    _runtimeIapCards[i].gameObject.SetActive(false);
                }
            }
        }

        private MetaItemSlotUI GetOrCreateRevealCard(int index)
        {
            while (_pooledRevealCards.Count <= index)
            {
                MetaItemSlotUI instance = Instantiate(chestRevealCardTemplate, chestRevealGridRoot);
                _pooledRevealCards.Add(instance);
            }

            MetaItemSlotUI card = _pooledRevealCards[index];
            card.gameObject.SetActive(true);
            return card;
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
            MetaEvents.OnInventoryChanged += HandleRefreshEvent;
            MetaEvents.OnRedDotsUpdated += HandleRefreshEvent;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            MetaEvents.OnInventoryChanged -= HandleRefreshEvent;
            MetaEvents.OnRedDotsUpdated -= HandleRefreshEvent;
            _subscribed = false;
        }

        private void HandleCurrencyChanged(CurrencyType type, int amount) => Refresh();
        private void HandleRefreshEvent() => Refresh();

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (dailyAdRefreshButton != null)
            {
                dailyAdRefreshButton.onClick.AddListener(RefreshDailyShopWithAd);
            }

            if (chestCards != null)
            {
                _chest1xActions = new UnityEngine.Events.UnityAction[chestCards.Length];
                _chest10xActions = new UnityEngine.Events.UnityAction[chestCards.Length];
                _chestFreeAdActions = new UnityEngine.Events.UnityAction[chestCards.Length];
                for (int i = 0; i < chestCards.Length; i++)
                {
                    ChestCardRefs card = chestCards[i];
                    if (card == null)
                    {
                        continue;
                    }

                    ChestType capturedType = card.chestType;
                    if (card.open1xButton != null)
                    {
                        UnityEngine.Events.UnityAction open1 = () => OpenChest(capturedType, 1);
                        _chest1xActions[i] = open1;
                        card.open1xButton.onClick.AddListener(open1);
                    }

                    if (card.open10xButton != null)
                    {
                        UnityEngine.Events.UnityAction open10 = () => OpenChest(capturedType, 10);
                        _chest10xActions[i] = open10;
                        card.open10xButton.onClick.AddListener(open10);
                    }

                    if (card.freeAdButton != null)
                    {
                        UnityEngine.Events.UnityAction freeAd = capturedType == ChestType.PetSupplies
                            ? (UnityEngine.Events.UnityAction)OpenFreePetChestAd
                            : OpenFreeArmyChestAd;
                        _chestFreeAdActions[i] = freeAd;
                        card.freeAdButton.onClick.AddListener(freeAd);
                    }
                }
            }

            if (adFreeGemsButton != null)
            {
                adFreeGemsButton.onClick.AddListener(WatchAdFreeGems);
            }

            if (adFreeGoldButton != null)
            {
                adFreeGoldButton.onClick.AddListener(WatchAdFreeGold);
            }

            if (adFreeEnergyButton != null)
            {
                adFreeEnergyButton.onClick.AddListener(WatchAdFreeEnergy);
            }

            if (chestRevealConfirmButton != null)
            {
                chestRevealConfirmButton.onClick.AddListener(CloseChestRevealModal);
            }

            if (chestRevealSkipButton != null)
            {
                chestRevealSkipButton.onClick.AddListener(SkipChestRevealAnimation);
            }

            if (chestRevealOpenAgainButton != null)
            {
                chestRevealOpenAgainButton.onClick.AddListener(OpenLastChestAgain);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (dailyAdRefreshButton != null)
            {
                dailyAdRefreshButton.onClick.RemoveListener(RefreshDailyShopWithAd);
            }

            if (chestCards != null)
            {
                for (int i = 0; i < chestCards.Length; i++)
                {
                    ChestCardRefs card = chestCards[i];
                    if (card == null)
                    {
                        continue;
                    }

                    if (card.open1xButton != null && _chest1xActions != null && i < _chest1xActions.Length && _chest1xActions[i] != null)
                    {
                        card.open1xButton.onClick.RemoveListener(_chest1xActions[i]);
                    }

                    if (card.open10xButton != null && _chest10xActions != null && i < _chest10xActions.Length && _chest10xActions[i] != null)
                    {
                        card.open10xButton.onClick.RemoveListener(_chest10xActions[i]);
                    }

                    if (card.freeAdButton != null && _chestFreeAdActions != null && i < _chestFreeAdActions.Length && _chestFreeAdActions[i] != null)
                    {
                        card.freeAdButton.onClick.RemoveListener(_chestFreeAdActions[i]);
                    }
                }
            }

            if (adFreeGemsButton != null)
            {
                adFreeGemsButton.onClick.RemoveListener(WatchAdFreeGems);
            }

            if (adFreeGoldButton != null)
            {
                adFreeGoldButton.onClick.RemoveListener(WatchAdFreeGold);
            }

            if (adFreeEnergyButton != null)
            {
                adFreeEnergyButton.onClick.RemoveListener(WatchAdFreeEnergy);
            }

            if (chestRevealConfirmButton != null)
            {
                chestRevealConfirmButton.onClick.RemoveListener(CloseChestRevealModal);
            }

            if (chestRevealSkipButton != null)
            {
                chestRevealSkipButton.onClick.RemoveListener(SkipChestRevealAnimation);
            }

            if (chestRevealOpenAgainButton != null)
            {
                chestRevealOpenAgainButton.onClick.RemoveListener(OpenLastChestAgain);
            }

            _listenersWired = false;
        }
    }
}
