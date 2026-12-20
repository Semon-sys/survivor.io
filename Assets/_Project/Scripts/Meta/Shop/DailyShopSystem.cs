using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Shop
{
    /// <summary>
    /// Manages the 6 daily rotating shop offers stored in SaveData.shop.dailyOffers,
    /// including Slot 0 Free Daily Gift, Slot Designs, Equipment piece, discounted Keys,
    /// and 1x/day rewarded ad refresh.
    /// </summary>
    public sealed class DailyShopSystem : MonoBehaviour, IDailyShopService
    {
        public const string RefreshAdPlacementId = "daily_shop_refresh";
        public const int DailyOfferCount = 6;

        private static readonly DailyShopSlotState[] EmptyOffers = Array.Empty<DailyShopSlotState>();

        private static readonly EquipmentSlot[] AttackDesignSlots =
        {
            EquipmentSlot.Weapon,
            EquipmentSlot.Necklace,
            EquipmentSlot.Gloves
        };

        private static readonly EquipmentSlot[] DefenseDesignSlots =
        {
            EquipmentSlot.Suit,
            EquipmentSlot.Belt,
            EquipmentSlot.Boots
        };

        private readonly List<EquipmentItemSO> _equipmentPoolBuffer = new List<EquipmentItemSO>(16);
        private bool _isAwaitingRefreshAd;

        public IReadOnlyList<DailyShopSlotState> Offers
        {
            get
            {
                ShopPitySave shop = GetShopSave();
                if (shop == null)
                {
                    return EmptyOffers;
                }

                if (shop.dailyOffers == null || shop.dailyOffers.Count < DailyOfferCount)
                {
                    EnsureOffersGenerated();
                }

                return shop.dailyOffers != null ? shop.dailyOffers : (IReadOnlyList<DailyShopSlotState>)EmptyOffers;
            }
        }

        public bool CanRefreshWithAdToday
        {
            get
            {
                ShopPitySave shop = GetShopSave();
                return shop != null && !shop.dailyShopRefreshedByAdToday;
            }
        }

        private void Awake()
        {
            if (MetaServices.DailyShop is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.DailyShop = this;
        }

        private void Start()
        {
            if (!ReferenceEquals(MetaServices.DailyShop, this))
            {
                return;
            }

            EnsureOffersGenerated();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.DailyShop, this))
            {
                MetaServices.DailyShop = null;
            }
        }

        /// <summary>
        /// Idempotent bootstrap entry point. Safe to call from AppBootstrap or Awake.
        /// Guards against duplicate scene reloads clobbering the DontDestroyOnLoad singleton.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.DailyShop is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.DailyShop = this;
            _isAwaitingRefreshAd = false;
            if (MetaServices.Save != null && MetaServices.Save.IsLoaded)
            {
                EnsureOffersGenerated();
            }
        }

        public void EnsureOffersGenerated()
        {
            ShopPitySave shop = GetShopSave();
            if (shop == null)
            {
                return;
            }

            if (shop.dailyOffers == null)
            {
                shop.dailyOffers = new List<DailyShopSlotState>(DailyOfferCount);
            }

            if (shop.dailyOffers.Count < DailyOfferCount)
            {
                GenerateOffersInternal(shop, markImmediateSave: false);
            }
        }

        /// <summary>
        /// Forces regeneration of all 6 daily shop slots (useful on UTC reset or tests).
        /// </summary>
        public void RegenerateOffers(bool markImmediateSave = true)
        {
            ShopPitySave shop = GetShopSave();
            if (shop == null)
            {
                return;
            }

            GenerateOffersInternal(shop, markImmediateSave);
        }

        public bool TryBuyOffer(int offerIndex, out RewardBundle rewards, out string failReason)
        {
            rewards = null;
            failReason = string.Empty;

            ISaveService save = MetaServices.Save;
            ShopPitySave shop = GetShopSave();
            if (save == null || !save.IsLoaded || shop == null)
            {
                failReason = "Save data is not loaded.";
                return false;
            }

            EnsureOffersGenerated();

            if (shop.dailyOffers == null || offerIndex < 0 || offerIndex >= shop.dailyOffers.Count)
            {
                failReason = "Invalid shop offer.";
                return false;
            }

            DailyShopSlotState slot = shop.dailyOffers[offerIndex];
            if (slot.purchased)
            {
                failReason = "Offer already purchased.";
                return false;
            }

            if (!slot.isFreeOffer && slot.costAmount > 0)
            {
                if (!save.TrySpendCurrency(slot.costCurrency, slot.costAmount))
                {
                    failReason = $"Not enough {GetCurrencyDisplayName(slot.costCurrency)}.";
                    return false;
                }
            }

            rewards = new RewardBundle
            {
                sourceTitle = slot.isFreeOffer ? "Daily Free Gift" : "Daily Shop Purchase"
            };

            if (slot.isEquipmentOffer)
            {
                string itemId = string.IsNullOrEmpty(slot.rewardEquipmentItemId)
                    ? "eq_wpn_kunai"
                    : slot.rewardEquipmentItemId;
                rewards.AddEquipment(itemId, slot.rewardEquipmentRarity);
            }
            else
            {
                rewards.AddCurrency(slot.rewardCurrency, Mathf.Max(1, slot.rewardAmount));
            }

            slot.purchased = true;
            shop.dailyOffers[offerIndex] = slot;

            save.GrantRewardBundle(rewards, emitPopup: true);

            return true;
        }

        public void RefreshWithAd(Action onRefreshed)
        {
            if (_isAwaitingRefreshAd && (!MetaEvents.HasSimulatedAdListeners || (SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance != null && !SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance.IsAdPlaying)))
            {
                _isAwaitingRefreshAd = false;
            }

            if (_isAwaitingRefreshAd)
            {
                MetaEvents.RaiseToastRequested("An ad is already playing.");
                return;
            }

            if (!CanRefreshWithAdToday)
            {
                MetaEvents.RaiseToastRequested("Daily Shop ad refresh already used today.");
                return;
            }

            IAdService ads = MetaServices.Ads;
            if (ads == null)
            {
                MetaEvents.RaiseToastRequested("Ad service is unavailable.");
                return;
            }

            if (!ads.IsAdReady(RefreshAdPlacementId))
            {
                MetaEvents.RaiseToastRequested("Ad is loading, please try again shortly.");
                return;
            }

            _isAwaitingRefreshAd = true;
            try
            {
                ads.ShowRewardedAd(
                    RefreshAdPlacementId,
                    onRewarded: () =>
                    {
                        _isAwaitingRefreshAd = false;

                        ShopPitySave shop = GetShopSave();
                        if (shop == null || shop.dailyShopRefreshedByAdToday)
                        {
                            return;
                        }

                        shop.dailyShopRefreshedByAdToday = true;
                        GenerateOffersInternal(shop, markImmediateSave: true);
                        MetaEvents.RaiseToastRequested("Daily Shop refreshed!");
                        onRefreshed?.Invoke();
                    },
                    onFailed: reason =>
                    {
                        _isAwaitingRefreshAd = false;
                        if (!string.IsNullOrEmpty(reason))
                        {
                            MetaEvents.RaiseToastRequested(reason);
                        }
                    });
            }
            catch (Exception ex)
            {
                _isAwaitingRefreshAd = false;
                Debug.LogException(ex);
                MetaEvents.RaiseToastRequested("Ad failed to start. Please try again.");
            }
        }

        private void GenerateOffersInternal(ShopPitySave shop, bool markImmediateSave)
        {
            if (shop.dailyOffers == null)
            {
                shop.dailyOffers = new List<DailyShopSlotState>(DailyOfferCount);
            }
            else
            {
                shop.dailyOffers.Clear();
            }

            long utcDay = MetaServices.TimeEnergy != null ? MetaServices.TimeEnergy.CurrentUtcDay : 0L;
            string refreshTag = shop.dailyShopRefreshedByAdToday ? "r1" : "r0";

            // Slot 0: Free Daily Gift (50 Gems or 500 Gold)
            bool freeGems = UnityEngine.Random.value < 0.5f;
            shop.dailyOffers.Add(new DailyShopSlotState
            {
                offerId = $"daily_0_{utcDay}_{refreshTag}",
                displayName = freeGems ? "Free 50 Gems" : "Free 500 Gold",
                costCurrency = CurrencyType.Gold,
                costAmount = 0,
                isFreeOffer = true,
                isEquipmentOffer = false,
                rewardCurrency = freeGems ? CurrencyType.Gems : CurrencyType.Gold,
                rewardAmount = freeGems ? 50 : 500,
                rewardEquipmentItemId = string.Empty,
                rewardEquipmentRarity = ItemRarity.Common,
                purchased = false
            });

            // Slot 1: 5 Attack Slot Designs for 400 Gold
            EquipmentSlot attackSlot = AttackDesignSlots[UnityEngine.Random.Range(0, AttackDesignSlots.Length)];
            shop.dailyOffers.Add(new DailyShopSlotState
            {
                offerId = $"daily_1_{utcDay}_{refreshTag}",
                displayName = $"5 {attackSlot} Designs",
                costCurrency = CurrencyType.Gold,
                costAmount = 400,
                isFreeOffer = false,
                isEquipmentOffer = false,
                rewardCurrency = MetaSlotUtility.GetDesignCurrency(attackSlot),
                rewardAmount = 5,
                rewardEquipmentItemId = string.Empty,
                rewardEquipmentRarity = ItemRarity.Common,
                purchased = false
            });

            // Slot 2: Pet Cookies OR Energy Essence (for Gold) to relieve pet/survivor upgrade starvation
            bool slot2Cookies = UnityEngine.Random.value < 0.5f;
            shop.dailyOffers.Add(new DailyShopSlotState
            {
                offerId = $"daily_2_{utcDay}_{refreshTag}",
                displayName = slot2Cookies ? "12 Pet Cookies" : "12 Energy Essence",
                costCurrency = CurrencyType.Gold,
                costAmount = 450,
                isFreeOffer = false,
                isEquipmentOffer = false,
                rewardCurrency = slot2Cookies ? CurrencyType.PetCookie : CurrencyType.EnergyEssence,
                rewardAmount = 12,
                rewardEquipmentItemId = string.Empty,
                rewardEquipmentRarity = ItemRarity.Common,
                purchased = false
            });

            // Slot 3: Random Common or Good Equipment piece for Gold (600–1,200 Gold)
            EquipmentItemSO equipDef = PickRandomDailyEquipment();
            bool rollGood = UnityEngine.Random.value < 0.45f;
            ItemRarity equipRarity = rollGood ? ItemRarity.Good : ItemRarity.Common;
            int equipGoldCost = rollGood ? 1200 : 600;
            string equipId = equipDef != null ? equipDef.itemId : "eq_wpn_kunai";
            string equipName = equipDef != null && !string.IsNullOrEmpty(equipDef.displayName)
                ? equipDef.displayName
                : "Kunai";

            shop.dailyOffers.Add(new DailyShopSlotState
            {
                offerId = $"daily_3_{utcDay}_{refreshTag}",
                displayName = $"{equipRarity} {equipName}",
                costCurrency = CurrencyType.Gold,
                costAmount = equipGoldCost,
                isFreeOffer = false,
                isEquipmentOffer = true,
                rewardCurrency = CurrencyType.Gold,
                rewardAmount = 1,
                rewardEquipmentItemId = equipId,
                rewardEquipmentRarity = equipRarity,
                purchased = false
            });

            // Slot 4: Discounted EDF Key for 200 Gems
            shop.dailyOffers.Add(new DailyShopSlotState
            {
                offerId = $"daily_4_{utcDay}_{refreshTag}",
                displayName = "EDF Key (Discount)",
                costCurrency = CurrencyType.Gems,
                costAmount = 200,
                isFreeOffer = false,
                isEquipmentOffer = false,
                rewardCurrency = CurrencyType.EDFKey,
                rewardAmount = 1,
                rewardEquipmentItemId = string.Empty,
                rewardEquipmentRarity = ItemRarity.Common,
                purchased = false
            });

            // Slot 5: Discounted S-Grade Key for 240 Gems OR complementary Essence/Cookies OR Defense Designs for Gold
            float slot5Roll = UnityEngine.Random.value;
            if (slot5Roll < 0.45f)
            {
                shop.dailyOffers.Add(new DailyShopSlotState
                {
                    offerId = $"daily_5_{utcDay}_{refreshTag}",
                    displayName = "S-Grade Key (20% Off)",
                    costCurrency = CurrencyType.Gems,
                    costAmount = 240,
                    isFreeOffer = false,
                    isEquipmentOffer = false,
                    rewardCurrency = CurrencyType.SGradeKey,
                    rewardAmount = 1,
                    rewardEquipmentItemId = string.Empty,
                    rewardEquipmentRarity = ItemRarity.Common,
                    purchased = false
                });
            }
            else if (slot5Roll < 0.80f)
            {
                bool offerEssence = slot2Cookies;
                shop.dailyOffers.Add(new DailyShopSlotState
                {
                    offerId = $"daily_5_{utcDay}_{refreshTag}",
                    displayName = offerEssence ? "18 Energy Essence" : "18 Pet Cookies",
                    costCurrency = CurrencyType.Gold,
                    costAmount = 650,
                    isFreeOffer = false,
                    isEquipmentOffer = false,
                    rewardCurrency = offerEssence ? CurrencyType.EnergyEssence : CurrencyType.PetCookie,
                    rewardAmount = 18,
                    rewardEquipmentItemId = string.Empty,
                    rewardEquipmentRarity = ItemRarity.Common,
                    purchased = false
                });
            }
            else
            {
                EquipmentSlot defenseSlot = DefenseDesignSlots[UnityEngine.Random.Range(0, DefenseDesignSlots.Length)];
                shop.dailyOffers.Add(new DailyShopSlotState
                {
                    offerId = $"daily_5_{utcDay}_{refreshTag}",
                    displayName = $"10 {defenseSlot} Designs",
                    costCurrency = CurrencyType.Gold,
                    costAmount = 750,
                    isFreeOffer = false,
                    isEquipmentOffer = false,
                    rewardCurrency = MetaSlotUtility.GetDesignCurrency(defenseSlot),
                    rewardAmount = 10,
                    rewardEquipmentItemId = string.Empty,
                    rewardEquipmentRarity = ItemRarity.Common,
                    purchased = false
                });
            }

            MetaServices.Save?.MarkDirty(markImmediateSave);
            RefreshRedDots();
        }

        private EquipmentItemSO PickRandomDailyEquipment()
        {
            _equipmentPoolBuffer.Clear();

            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.equipmentItems == null || db.equipmentItems.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < db.equipmentItems.Length; i++)
            {
                EquipmentItemSO item = db.equipmentItems[i];
                if (item != null && !string.IsNullOrEmpty(item.itemId) && item.grade == ItemGrade.Normal)
                {
                    _equipmentPoolBuffer.Add(item);
                }
            }

            if (_equipmentPoolBuffer.Count == 0)
            {
                for (int i = 0; i < db.equipmentItems.Length; i++)
                {
                    EquipmentItemSO item = db.equipmentItems[i];
                    if (item != null && !string.IsNullOrEmpty(item.itemId))
                    {
                        _equipmentPoolBuffer.Add(item);
                    }
                }
            }

            if (_equipmentPoolBuffer.Count == 0)
            {
                return null;
            }

            return _equipmentPoolBuffer[UnityEngine.Random.Range(0, _equipmentPoolBuffer.Count)];
        }

        private static ShopPitySave GetShopSave()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null)
            {
                return null;
            }

            if (save.Data.shop == null)
            {
                save.Data.shop = new ShopPitySave();
            }

            return save.Data.shop;
        }

        private static void RefreshRedDots()
        {
            if (MetaServices.RedDots != null)
            {
                MetaServices.RedDots.RefreshAll();
            }
            else
            {
                MetaEvents.RaiseRedDotsUpdated();
            }
        }

        private static string GetCurrencyDisplayName(CurrencyType currency)
        {
            switch (currency)
            {
                case CurrencyType.Gold: return "Gold";
                case CurrencyType.Gems: return "Gems";
                case CurrencyType.Energy: return "Energy";
                default: return currency.ToString();
            }
        }
    }
}
