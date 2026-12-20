using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Shop
{
    [Serializable]
    public readonly struct GemPackDefinition
    {
        public readonly string productId;
        public readonly string displayName;
        public readonly string priceLabel;
        public readonly int baseGems;

        public GemPackDefinition(string productId, string displayName, string priceLabel, int baseGems)
        {
            this.productId = productId;
            this.displayName = displayName;
            this.priceLabel = priceLabel;
            this.baseGems = baseGems;
        }
    }

    [Serializable]
    public readonly struct AdRewardOfferDefinition
    {
        public readonly string placementId;
        public readonly string displayName;
        public readonly CurrencyType currency;
        public readonly int amount;
        public readonly int dailyCap;

        public AdRewardOfferDefinition(
            string placementId,
            string displayName,
            CurrencyType currency,
            int amount,
            int dailyCap)
        {
            this.placementId = placementId;
            this.displayName = displayName;
            this.currency = currency;
            this.amount = amount;
            this.dailyCap = dailyCap;
        }
    }

    /// <summary>
    /// Handles IAP Gem Packages (with automatic 2x First-Time Bonus), the one-time Starter Bundle,
    /// and the "Watch Video to Earn" rewarded ad store panel (Free Gems, Free Gold, Free Energy).
    /// </summary>
    public sealed class GemAndAdStore : MonoBehaviour, IGemAndAdStoreService
    {
        public const string StarterBundleProductId = "bundle_starter";
        public const string StarterBundleDisplayName = "Starter Bundle";
        public const string StarterBundlePriceLabel = "$2.99";
        public const int StarterBundleGems = 1200;
        public const int StarterBundleSGradeKeys = 3;
        public const int StarterBundleGold = 10000;
        public const string StarterBundleWeaponItemId = "eq_wpn_kunai";
        public const ItemRarity StarterBundleWeaponRarity = ItemRarity.Excellent;

        public const string AdPlacementFreeGems = "ad_free_gems";
        public const string AdPlacementFreeGold = "ad_free_gold";
        public const string AdPlacementFreeEnergy = "ad_free_energy";

        public static readonly GemPackDefinition[] GemPacks =
        {
            new GemPackDefinition("gems_80", "Handful of Gems", "$0.99", 80),
            new GemPackDefinition("gems_500", "Pouch of Gems", "$4.99", 500),
            new GemPackDefinition("gems_1200", "Bag of Gems", "$9.99", 1200),
            new GemPackDefinition("gems_2500", "Crate of Gems", "$19.99", 2500),
            new GemPackDefinition("gems_6500", "Vault of Gems", "$49.99", 6500)
        };

        public static readonly AdRewardOfferDefinition[] AdRewardOffers =
        {
            new AdRewardOfferDefinition(AdPlacementFreeGems, "Free Gems", CurrencyType.Gems, 50, 3),
            new AdRewardOfferDefinition(AdPlacementFreeGold, "Free Gold", CurrencyType.Gold, 1500, 3),
            new AdRewardOfferDefinition(AdPlacementFreeEnergy, "Free Energy", CurrencyType.Energy, 15, 2)
        };

        private bool _isIapPending;
        private bool _isAdPending;

        public bool IsStarterBundlePurchased
        {
            get
            {
                IIAPService iap = MetaServices.IAP;
                if (iap != null)
                {
                    return !iap.HasFirstTimeBonus(StarterBundleProductId);
                }

                ISaveService save = MetaServices.Save;
                if (save == null || !save.IsLoaded || save.Data == null || save.Data.shop == null)
                {
                    return false;
                }

                List<string> ids = save.Data.shop.purchasedFirstTimeIapIds;
                return ids != null && ids.Contains(StarterBundleProductId);
            }
        }

        private void Awake()
        {
            if (MetaServices.GemStore is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.GemStore = this;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.GemStore, this))
            {
                MetaServices.GemStore = null;
            }
        }

        /// <summary>
        /// Idempotent bootstrap entry point. Safe to call from AppBootstrap or Awake.
        /// Guards against duplicate scene reloads clobbering the DontDestroyOnLoad singleton.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.GemStore is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.GemStore = this;
            _isIapPending = false;
            _isAdPending = false;
        }

        public bool HasFirstTimeBonus(string productId)
        {
            if (string.IsNullOrEmpty(productId))
            {
                return false;
            }

            IIAPService iap = MetaServices.IAP;
            return iap != null && iap.HasFirstTimeBonus(productId);
        }

        public void PurchaseGemPack(
            string productId,
            string displayName,
            string priceLabel,
            int baseGems,
            Action<RewardBundle> onComplete)
        {
            RecoverStaleIapPendingFlag();
            if (_isIapPending)
            {
                MetaEvents.RaiseToastRequested("Please complete or cancel the current purchase first.");
                onComplete?.Invoke(null);
                return;
            }

            ISaveService save = MetaServices.Save;
            IIAPService iap = MetaServices.IAP;
            if (save == null || !save.IsLoaded || iap == null)
            {
                MetaEvents.RaiseToastRequested("Store service is unavailable.");
                onComplete?.Invoke(null);
                return;
            }

            if (string.IsNullOrEmpty(productId) || baseGems <= 0)
            {
                MetaEvents.RaiseToastRequested("Invalid gem package.");
                onComplete?.Invoke(null);
                return;
            }

            // Capture 2x First-Time Bonus eligibility BEFORE PurchaseProduct marks the product purchased.
            bool hasFirstTimeBonus = iap.HasFirstTimeBonus(productId);
            string resolvedName = string.IsNullOrEmpty(displayName) ? $"{baseGems} Gems" : displayName;
            string resolvedPrice = string.IsNullOrEmpty(priceLabel) ? "$0.99" : priceLabel;

            _isIapPending = true;
            try
            {
                iap.PurchaseProduct(
                    productId,
                    resolvedName,
                    resolvedPrice,
                    onSuccess: () =>
                    {
                        _isIapPending = false;

                        int totalGems = hasFirstTimeBonus ? baseGems * 2 : baseGems;
                        RewardBundle bundle = new RewardBundle
                        {
                            sourceTitle = hasFirstTimeBonus
                                ? $"{resolvedName} (2x First-Time Bonus!)"
                                : resolvedName
                        };
                        bundle.AddCurrency(CurrencyType.Gems, totalGems);

                        EnsureFirstTimeProductRecorded(save, productId);
                        save.GrantRewardBundle(bundle, emitPopup: true);

                        onComplete?.Invoke(bundle);
                    },
                    onCancelOrFail: reason =>
                    {
                        _isIapPending = false;
                        if (!string.IsNullOrEmpty(reason))
                        {
                            MetaEvents.RaiseToastRequested(reason);
                        }

                        onComplete?.Invoke(null);
                    });
            }
            catch (Exception ex)
            {
                _isIapPending = false;
                Debug.LogException(ex);
                MetaEvents.RaiseToastRequested("Purchase failed. Please try again.");
                onComplete?.Invoke(null);
            }
        }

        public void PurchaseStarterBundle(Action<RewardBundle> onComplete)
        {
            RecoverStaleIapPendingFlag();
            if (_isIapPending)
            {
                MetaEvents.RaiseToastRequested("Please complete or cancel the current purchase first.");
                onComplete?.Invoke(null);
                return;
            }

            ISaveService save = MetaServices.Save;
            IIAPService iap = MetaServices.IAP;
            if (save == null || !save.IsLoaded || iap == null)
            {
                MetaEvents.RaiseToastRequested("Store service is unavailable.");
                onComplete?.Invoke(null);
                return;
            }

            if (IsStarterBundlePurchased)
            {
                MetaEvents.RaiseToastRequested("Starter Bundle already purchased!");
                onComplete?.Invoke(null);
                return;
            }

            string kunaiItemId = ResolveStarterWeaponId();

            _isIapPending = true;
            try
            {
                iap.PurchaseProduct(
                    StarterBundleProductId,
                    StarterBundleDisplayName,
                    StarterBundlePriceLabel,
                    onSuccess: () =>
                    {
                        _isIapPending = false;

                        RewardBundle bundle = new RewardBundle
                        {
                            sourceTitle = StarterBundleDisplayName
                        };
                        bundle.AddCurrency(CurrencyType.Gems, StarterBundleGems);
                        bundle.AddCurrency(CurrencyType.SGradeKey, StarterBundleSGradeKeys);
                        bundle.AddCurrency(CurrencyType.Gold, StarterBundleGold);
                        bundle.AddEquipment(kunaiItemId, StarterBundleWeaponRarity);

                        EnsureFirstTimeProductRecorded(save, StarterBundleProductId);
                        save.GrantRewardBundle(bundle, emitPopup: true);

                        onComplete?.Invoke(bundle);
                    },
                    onCancelOrFail: reason =>
                    {
                        _isIapPending = false;
                        if (!string.IsNullOrEmpty(reason))
                        {
                            MetaEvents.RaiseToastRequested(reason);
                        }

                        onComplete?.Invoke(null);
                    });
            }
            catch (Exception ex)
            {
                _isIapPending = false;
                Debug.LogException(ex);
                MetaEvents.RaiseToastRequested("Starter Bundle purchase failed. Please try again.");
                onComplete?.Invoke(null);
            }
        }

        public int GetAdRewardRemaining(string placementId, int dailyCap)
        {
            if (string.IsNullOrEmpty(placementId) || dailyCap <= 0)
            {
                return 0;
            }

            IAdService ads = MetaServices.Ads;
            if (ads != null)
            {
                return Mathf.Max(0, ads.GetRemainingDailyAds(placementId, dailyCap));
            }

            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null || save.Data.shop == null)
            {
                return dailyCap;
            }

            List<DailyAdCounter> counters = save.Data.shop.adWatchCountsToday;
            if (counters != null)
            {
                for (int i = 0; i < counters.Count; i++)
                {
                    if (counters[i].placementId == placementId)
                    {
                        return Mathf.Max(0, dailyCap - counters[i].countToday);
                    }
                }
            }

            return dailyCap;
        }

        public void WatchAdForReward(
            string placementId,
            CurrencyType currency,
            int amount,
            int dailyCap,
            Action<RewardBundle> onComplete)
        {
            RecoverStaleAdPendingFlag();
            if (_isAdPending)
            {
                MetaEvents.RaiseToastRequested("An ad is already playing.");
                onComplete?.Invoke(null);
                return;
            }

            ISaveService save = MetaServices.Save;
            IAdService ads = MetaServices.Ads;
            if (save == null || !save.IsLoaded || ads == null)
            {
                MetaEvents.RaiseToastRequested("Ad service is unavailable.");
                onComplete?.Invoke(null);
                return;
            }

            if (string.IsNullOrEmpty(placementId) || amount <= 0 || dailyCap <= 0)
            {
                MetaEvents.RaiseToastRequested("Invalid ad reward offer.");
                onComplete?.Invoke(null);
                return;
            }

            if (GetAdRewardRemaining(placementId, dailyCap) <= 0)
            {
                MetaEvents.RaiseToastRequested("Daily ad limit reached. Come back tomorrow!");
                onComplete?.Invoke(null);
                return;
            }

            if (!ads.IsAdReady(placementId))
            {
                MetaEvents.RaiseToastRequested("Ad is loading, please try again shortly.");
                onComplete?.Invoke(null);
                return;
            }

            _isAdPending = true;
            try
            {
                ads.ShowRewardedAd(
                    placementId,
                    onRewarded: () =>
                    {
                        _isAdPending = false;

                        RewardBundle bundle = new RewardBundle
                        {
                            sourceTitle = "Video Ad Reward"
                        };
                        bundle.AddCurrency(currency, amount);

                        if (currency == CurrencyType.Energy && MetaServices.TimeEnergy != null)
                        {
                            MetaServices.TimeEnergy.AddEnergy(amount, allowOverflow: true);
                            save.MarkDirty(true);
                            RefreshRedDots();
                            MetaEvents.RaiseRewardPopupRequested(bundle);
                        }
                        else
                        {
                            save.GrantRewardBundle(bundle, emitPopup: true);
                        }

                        onComplete?.Invoke(bundle);
                    },
                    onFailed: reason =>
                    {
                        _isAdPending = false;
                        if (!string.IsNullOrEmpty(reason))
                        {
                            MetaEvents.RaiseToastRequested(reason);
                        }

                        onComplete?.Invoke(null);
                    });
            }
            catch (Exception ex)
            {
                _isAdPending = false;
                Debug.LogException(ex);
                MetaEvents.RaiseToastRequested("Ad failed to start. Please try again.");
                onComplete?.Invoke(null);
            }
        }

        private void RecoverStaleIapPendingFlag()
        {
            if (_isIapPending && (!MetaEvents.HasSimulatedIapListeners || (SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance != null && !SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance.IsIapPopupOpen)))
            {
                _isIapPending = false;
            }
        }

        private void RecoverStaleAdPendingFlag()
        {
            if (_isAdPending && (!MetaEvents.HasSimulatedAdListeners || (SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance != null && !SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance.IsAdPlaying)))
            {
                _isAdPending = false;
            }
        }

        private static string ResolveStarterWeaponId()
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null)
            {
                return StarterBundleWeaponItemId;
            }

            EquipmentItemSO kunai = db.FindEquipment(StarterBundleWeaponItemId);
            if (kunai != null)
            {
                return kunai.itemId;
            }

            if (db.equipmentItems != null)
            {
                for (int i = 0; i < db.equipmentItems.Length; i++)
                {
                    EquipmentItemSO item = db.equipmentItems[i];
                    if (item != null && item.slot == EquipmentSlot.Weapon && !string.IsNullOrEmpty(item.itemId))
                    {
                        return item.itemId;
                    }
                }
            }

            return StarterBundleWeaponItemId;
        }

        private static void EnsureFirstTimeProductRecorded(ISaveService save, string productId)
        {
            if (save == null || save.Data == null || string.IsNullOrEmpty(productId))
            {
                return;
            }

            if (save.Data.shop == null)
            {
                save.Data.shop = new ShopPitySave();
            }

            if (save.Data.shop.purchasedFirstTimeIapIds == null)
            {
                save.Data.shop.purchasedFirstTimeIapIds = new List<string>();
            }

            if (!save.Data.shop.purchasedFirstTimeIapIds.Contains(productId))
            {
                save.Data.shop.purchasedFirstTimeIapIds.Add(productId);
            }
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
    }
}
