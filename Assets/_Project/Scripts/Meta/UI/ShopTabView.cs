using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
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

        private static readonly GemPackSpec[] StorePacks = new GemPackSpec[]
        {
            new GemPackSpec("bundle_starter", "Starter Survivor Bundle", "$2.99", 1200, true),
            new GemPackSpec("gems_80", "Handful of Gems", "$0.99", 80),
            new GemPackSpec("gems_500", "Pouch of Gems", "$4.99", 500),
            new GemPackSpec("gems_1200", "Chest of Gems", "$9.99", 1200),
            new GemPackSpec("gems_2500", "Crate of Gems", "$19.99", 2500)
        };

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
        [SerializeField] private MetaCardRowUI[] iapPackCards = new MetaCardRowUI[5];

        [Header("Chest Reveal Modal")]
        [SerializeField] private GameObject chestRevealModalRoot;
        [SerializeField] private TMP_Text chestRevealTitleText;
        [SerializeField] private Transform chestRevealGridRoot;
        [SerializeField] private MetaItemSlotUI chestRevealCardTemplate;
        [SerializeField] private Button chestRevealConfirmButton;

        private readonly List<MetaItemSlotUI> _pooledRevealCards = new List<MetaItemSlotUI>(10);
        private UnityEngine.Events.UnityAction[] _chest1xActions;
        private UnityEngine.Events.UnityAction[] _chest10xActions;
        private UnityEngine.Events.UnityAction[] _chestFreeAdActions;
        private bool _subscribed;
        private bool _listenersWired;

        public bool IsChestRevealOpen => chestRevealModalRoot != null && chestRevealModalRoot.activeSelf;

        private void Awake()
        {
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

        public void Refresh()
        {
            RefreshDailyShopSection();
            RefreshSupplyChestsSection();
            RefreshVideoRewardsSection();
            RefreshGemStoreSection();
        }

        public void BuyDailyOffer(int offerIndex)
        {
            IDailyShopService daily = MetaServices.DailyShop;
            if (daily == null)
            {
                return;
            }

            if (daily.TryBuyOffer(offerIndex, out RewardBundle rewards, out string failReason))
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
                Refresh();
            }
            else if (!string.IsNullOrEmpty(failReason))
            {
                MetaEvents.RaiseToastRequested(failReason);
            }
        }

        public void RefreshDailyShopWithAd()
        {
            IDailyShopService daily = MetaServices.DailyShop;
            if (daily == null)
            {
                return;
            }

            if (!daily.CanRefreshWithAdToday)
            {
                MetaEvents.RaiseToastRequested("Daily Shop Ad Refresh already used today!");
                return;
            }

            daily.RefreshWithAd(() =>
            {
                MetaEvents.RaiseToastRequested("Daily Shop offers refreshed!");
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

            if (chests.TryOpenChest(chestType, count, out RewardBundle rewards, out string failReason))
            {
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
                    ShowChestRevealModal(rewards);
                }
                Refresh();
            });
        }

        public void OpenFreePetChestAd()
        {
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
                    ShowChestRevealModal(rewards);
                }
                Refresh();
            });
        }

        public void WatchAdFreeGems()
        {
            MetaServices.GemStore?.WatchAdForReward("ad_free_gems", CurrencyType.Gems, 50, 3, _ => Refresh());
        }

        public void WatchAdFreeGold()
        {
            MetaServices.GemStore?.WatchAdForReward("ad_free_gold", CurrencyType.Gold, 1500, 3, _ => Refresh());
        }

        public void WatchAdFreeEnergy()
        {
            MetaServices.GemStore?.WatchAdForReward("ad_free_energy", CurrencyType.Energy, 15, 2, _ => Refresh());
        }

        public void PurchaseStorePack(int packIndex)
        {
            if (packIndex < 0 || packIndex >= StorePacks.Length)
            {
                return;
            }

            IGemAndAdStoreService store = MetaServices.GemStore;
            if (store == null)
            {
                return;
            }

            GemPackSpec pack = StorePacks[packIndex];
            if (pack.isStarterBundle)
            {
                store.PurchaseStarterBundle(_ => Refresh());
            }
            else
            {
                store.PurchaseGemPack(pack.productId, pack.title, pack.priceLabel, pack.baseGems, _ => Refresh());
            }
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

            if (chestRevealGridRoot != null && chestRevealCardTemplate != null)
            {
                int slotIdx = 0;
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
                        card.BindCurrencyReward(curr.currency, curr.amount);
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

            if (chestRevealModalRoot != null)
            {
                chestRevealModalRoot.SetActive(true);
            }
        }

        public void CloseChestRevealModal()
        {
            if (chestRevealModalRoot != null)
            {
                chestRevealModalRoot.SetActive(false);
            }
        }

        private void RefreshDailyShopSection()
        {
            IDailyShopService daily = MetaServices.DailyShop;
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
                            ? new Color(0.14f, 0.16f, 0.21f, 0.85f)
                            : new Color(0.19f, 0.24f, 0.34f, 0.96f));
                }
            }

            bool canRefresh = daily != null && daily.CanRefreshWithAdToday;
            if (dailyAdRefreshButton != null)
            {
                dailyAdRefreshButton.interactable = canRefresh;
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

                if (card.open1xButtonText != null)
                {
                    string unit1 = keyCurr == CurrencyType.SurvivorTicket ? "1 TKT" : "1 KEY";
                    card.open1xButtonText.text = keys >= 1
                        ? "OPEN 1x (" + unit1 + ")"
                        : "OPEN 1x (" + gemSingle + " Gems)";
                }

                if (card.open10xButtonText != null)
                {
                    string unit10 = keyCurr == CurrencyType.SurvivorTicket ? "10 TKTS" : "10 KEYS";
                    card.open10xButtonText.text = keys >= 10
                        ? "OPEN 10x (" + unit10 + ")"
                        : "OPEN 10x (" + gemTen + " Gems)";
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
            IGemAndAdStoreService store = MetaServices.GemStore;

            int gemsRem = store != null ? store.GetAdRewardRemaining("ad_free_gems", 3) : 0;
            if (adFreeGemsButtonText != null)
            {
                adFreeGemsButtonText.text = string.Format("Free +50 Gems ({0}/3)", gemsRem);
            }
            if (adFreeGemsButton != null)
            {
                adFreeGemsButton.interactable = gemsRem > 0;
            }

            int goldRem = store != null ? store.GetAdRewardRemaining("ad_free_gold", 3) : 0;
            if (adFreeGoldButtonText != null)
            {
                adFreeGoldButtonText.text = string.Format("Free +1,500 Gold ({0}/3)", goldRem);
            }
            if (adFreeGoldButton != null)
            {
                adFreeGoldButton.interactable = goldRem > 0;
            }

            int energyRem = store != null ? store.GetAdRewardRemaining("ad_free_energy", 2) : 0;
            if (adFreeEnergyButtonText != null)
            {
                adFreeEnergyButtonText.text = string.Format("Free +15 Energy ({0}/2)", energyRem);
            }
            if (adFreeEnergyButton != null)
            {
                adFreeEnergyButton.interactable = energyRem > 0;
            }
        }

        private void RefreshGemStoreSection()
        {
            if (iapPackCards == null)
            {
                return;
            }

            IIAPService iap = MetaServices.IAP;
            int count = Mathf.Min(iapPackCards.Length, StorePacks.Length);
            for (int i = 0; i < count; i++)
            {
                MetaCardRowUI card = iapPackCards[i];
                if (card == null)
                {
                    continue;
                }

                GemPackSpec pack = StorePacks[i];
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

                card.Bind(
                    pack.title,
                    subtitle,
                    "Sandbox Test Store",
                    starterOwned ? "PURCHASED" : pack.priceLabel,
                    !starterOwned,
                    () => PurchaseStorePack(capturedIndex),
                    -1f,
                    badge,
                    pack.isStarterBundle
                        ? new Color(0.32f, 0.22f, 0.42f, 0.96f)
                        : new Color(0.18f, 0.24f, 0.34f, 0.96f));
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

            _listenersWired = false;
        }
    }
}
