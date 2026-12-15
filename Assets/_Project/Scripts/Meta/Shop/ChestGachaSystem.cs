using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Shop
{
    /// <summary>
    /// Handles Supply Chest opening (Army Crate, EDF Supplies, S-Grade Supplies),
    /// weighted rarity drops, persistent Excellent / S-Grade pity counters,
    /// daily free Army Crate ad pull, and Shop red-dot aggregation.
    /// </summary>
    public sealed class ChestGachaSystem : MonoBehaviour, IChestGachaService
    {
        public const string FreeArmyAdPlacementId = "free_army_crate";
        public const int DefaultEdfExcellentPity = 10;
        public const int DefaultSGradeExcellentPity = 10;
        public const int DefaultSGradeGuaranteedPity = 50;

        [Header("S-Grade Drop Tuning")]
        [SerializeField, Range(0f, 1f)]
        private float sGradeNaturalChanceOnExcellent = 0.20f;

        private readonly List<EquipmentItemSO> _normalPoolBuffer = new List<EquipmentItemSO>(16);
        private readonly List<EquipmentItemSO> _sGradePoolBuffer = new List<EquipmentItemSO>(8);
        private readonly List<EquipmentItemSO> _allPoolBuffer = new List<EquipmentItemSO>(20);

        private bool _registeredRedDot;
        private bool _isAwaitingFreeAd;

        public RedDotCategory Category => RedDotCategory.Shop;

        public int EdfPullsUntilExcellent
        {
            get
            {
                ChestConfigSO config = GetChestConfig(ChestType.EDFSupplies);
                int interval = GetEdfExcellentPityInterval(config);
                ShopPitySave shop = GetShopSave();
                int counter = shop != null ? Mathf.Max(0, shop.edfPityCounter) : 0;
                return Mathf.Max(1, interval - counter);
            }
        }

        public int SGradePullsUntilExcellent
        {
            get
            {
                ChestConfigSO config = GetChestConfig(ChestType.SGradeSupplies);
                int interval = GetSGradeExcellentPityInterval(config);
                ShopPitySave shop = GetShopSave();
                int counter = shop != null ? Mathf.Max(0, shop.sGradeExcellentPityCounter) : 0;
                return Mathf.Max(1, interval - counter);
            }
        }

        public int SGradePullsUntilSGrade
        {
            get
            {
                ChestConfigSO config = GetChestConfig(ChestType.SGradeSupplies);
                int interval = GetSGradeGuaranteedPityInterval(config);
                ShopPitySave shop = GetShopSave();
                int counter = shop != null ? Mathf.Max(0, shop.sGradeGuaranteedPityCounter) : 0;
                return Mathf.Max(1, interval - counter);
            }
        }

        public bool CanWatchFreeArmyAdToday
        {
            get
            {
                ShopPitySave shop = GetShopSave();
                if (shop == null || shop.freeArmyAdUsedToday)
                {
                    return false;
                }

                ChestConfigSO config = GetChestConfig(ChestType.ArmyCrate);
                return config == null || config.allowDailyFreeAd;
            }
        }

        private void Awake()
        {
            Initialize();
        }

        private void Start()
        {
            TryRegisterRedDotProvider();
        }

        private void OnDestroy()
        {
            if (_registeredRedDot && MetaServices.RedDots != null)
            {
                MetaServices.RedDots.Unregister(this);
                _registeredRedDot = false;
            }

            if (ReferenceEquals(MetaServices.Chests, this))
            {
                MetaServices.Chests = null;
            }
        }

        /// <summary>
        /// Idempotent bootstrap entry point. Safe to call from AppBootstrap or Awake.
        /// </summary>
        public void Initialize()
        {
            MetaServices.Chests = this;
            TryRegisterRedDotProvider();
        }

        public ChestConfigSO GetChestConfig(ChestType type)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            return db != null ? db.FindChest(type) : null;
        }

        public bool TryOpenChest(ChestType type, int count, out RewardBundle rewards, out string failReason)
        {
            rewards = null;
            failReason = string.Empty;

            if (count != 1 && count != 10)
            {
                failReason = "Only 1x or 10x chest pulls are supported.";
                return false;
            }

            ISaveService save = MetaServices.Save;
            IEquipmentService equipment = MetaServices.Equipment;
            MetaGameDatabaseSO db = MetaServices.Database;

            if (save == null || !save.IsLoaded || save.Data == null)
            {
                failReason = "Save data is not loaded.";
                return false;
            }

            if (equipment == null || db == null)
            {
                failReason = "Equipment or database service is unavailable.";
                return false;
            }

            ChestConfigSO config = GetChestConfig(type);
            if (config == null)
            {
                failReason = $"Missing chest configuration for {type}.";
                return false;
            }

            if (db.equipmentItems == null || db.equipmentItems.Length == 0)
            {
                failReason = "No equipment items configured in database.";
                return false;
            }

            // Predictable payment rule:
            // Prefer spending `count` Keys if player holds enough; otherwise spend Gems.
            int ownedKeys = save.GetCurrency(config.keyCurrency);
            int gemCost = GetGemCost(config, count);

            if (ownedKeys >= count)
            {
                if (!save.TrySpendCurrency(config.keyCurrency, count))
                {
                    failReason = $"Not enough {GetKeyDisplayName(config.keyCurrency)}.";
                    return false;
                }
            }
            else if (gemCost > 0 && save.GetCurrency(CurrencyType.Gems) >= gemCost)
            {
                if (!save.TrySpendCurrency(CurrencyType.Gems, gemCost))
                {
                    failReason = "Not enough Gems.";
                    return false;
                }
            }
            else
            {
                failReason = $"Need {count} {GetKeyDisplayName(config.keyCurrency)} or {gemCost} Gems.";
                return false;
            }

            string title = string.IsNullOrEmpty(config.displayName)
                ? $"{type} ({count}x)"
                : $"{config.displayName} ({count}x)";

            rewards = ExecuteChestPulls(config, count, title);
            return rewards != null && !rewards.IsEmpty;
        }

        public void OpenFreeArmyChestWithAd(Action<RewardBundle> onComplete)
        {
            if (_isAwaitingFreeAd)
            {
                onComplete?.Invoke(null);
                return;
            }

            if (!CanWatchFreeArmyAdToday)
            {
                MetaEvents.RaiseToastRequested("Daily free Army Crate already claimed.");
                onComplete?.Invoke(null);
                return;
            }

            ISaveService save = MetaServices.Save;
            IEquipmentService equipment = MetaServices.Equipment;
            MetaGameDatabaseSO db = MetaServices.Database;
            IAdService ads = MetaServices.Ads;

            if (save == null || !save.IsLoaded || equipment == null || db == null || ads == null)
            {
                MetaEvents.RaiseToastRequested("Ad or chest service is currently unavailable.");
                onComplete?.Invoke(null);
                return;
            }

            ChestConfigSO config = GetChestConfig(ChestType.ArmyCrate);
            if (config == null)
            {
                MetaEvents.RaiseToastRequested("Army Crate configuration is missing.");
                onComplete?.Invoke(null);
                return;
            }

            if (!ads.IsAdReady(FreeArmyAdPlacementId))
            {
                MetaEvents.RaiseToastRequested("Ad is loading, please try again shortly.");
                onComplete?.Invoke(null);
                return;
            }

            _isAwaitingFreeAd = true;
            ads.ShowRewardedAd(
                FreeArmyAdPlacementId,
                onRewarded: () =>
                {
                    _isAwaitingFreeAd = false;

                    ShopPitySave shop = GetShopSave();
                    if (shop == null || shop.freeArmyAdUsedToday)
                    {
                        onComplete?.Invoke(null);
                        return;
                    }

                    shop.freeArmyAdUsedToday = true;
                    RewardBundle bundle = ExecuteChestPulls(config, 1, "Free Army Crate");
                    onComplete?.Invoke(bundle);
                },
                onFailed: reason =>
                {
                    _isAwaitingFreeAd = false;
                    if (!string.IsNullOrEmpty(reason))
                    {
                        MetaEvents.RaiseToastRequested(reason);
                    }

                    onComplete?.Invoke(null);
                });
        }

        public bool HasRedDot()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null)
            {
                return false;
            }

            if (CanWatchFreeArmyAdToday)
            {
                return true;
            }

            if (save.GetCurrency(CurrencyType.ArmyKey) >= 1
                || save.GetCurrency(CurrencyType.EDFKey) >= 1
                || save.GetCurrency(CurrencyType.SGradeKey) >= 1)
            {
                return true;
            }

            MetaGameDatabaseSO db = MetaServices.Database;
            if (db != null && db.chestConfigs != null)
            {
                for (int i = 0; i < db.chestConfigs.Length; i++)
                {
                    ChestConfigSO cfg = db.chestConfigs[i];
                    if (cfg != null && save.GetCurrency(cfg.keyCurrency) >= 1)
                    {
                        return true;
                    }
                }
            }

            ShopPitySave shop = save.Data.shop;
            if (shop != null && shop.dailyOffers != null)
            {
                for (int i = 0; i < shop.dailyOffers.Count; i++)
                {
                    if (shop.dailyOffers[i].isFreeOffer && !shop.dailyOffers[i].purchased)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private RewardBundle ExecuteChestPulls(ChestConfigSO config, int count, string sourceTitle)
        {
            ISaveService save = MetaServices.Save;
            IEquipmentService equipment = MetaServices.Equipment;
            ShopPitySave shop = GetShopSave();

            RebuildItemPoolBuffers(config);

            RewardBundle bundle = new RewardBundle
            {
                sourceTitle = sourceTitle
            };

            for (int i = 0; i < count; i++)
            {
                RollSinglePull(config, shop, out EquipmentItemSO rolledDef, out ItemRarity rolledRarity);
                if (rolledDef == null || string.IsNullOrEmpty(rolledDef.itemId))
                {
                    continue;
                }

                EquipmentInstanceData instance = equipment.AddEquipment(
                    rolledDef.itemId,
                    rolledRarity,
                    autoEquipIfEmpty: false);

                string grantedInstanceId = instance != null ? instance.instanceId : null;
                bundle.AddEquipment(rolledDef.itemId, rolledRarity, grantedInstanceId);
            }

            MetaServices.Missions?.ReportProgress(MissionType.OpenChests, count);
            save.MarkDirty(true);
            RefreshRedDots();

            return bundle;
        }

        private void RollSinglePull(
            ChestConfigSO config,
            ShopPitySave shop,
            out EquipmentItemSO rolledDef,
            out ItemRarity rolledRarity)
        {
            rolledDef = null;
            rolledRarity = ItemRarity.Common;

            switch (config.chestType)
            {
                case ChestType.ArmyCrate:
                {
                    rolledRarity = RollWeightedRarity(config, ItemRarity.Common);
                    rolledDef = PickNormalItem();
                    break;
                }

                case ChestType.EDFSupplies:
                {
                    int excellentInterval = GetEdfExcellentPityInterval(config);
                    bool forcedExcellent = false;

                    if (shop != null)
                    {
                        shop.edfPityCounter++;
                        forcedExcellent = shop.edfPityCounter >= excellentInterval;
                    }

                    rolledRarity = forcedExcellent
                        ? ItemRarity.Excellent
                        : RollWeightedRarity(config, ItemRarity.Good);

                    if (shop != null && rolledRarity >= ItemRarity.Excellent)
                    {
                        shop.edfPityCounter = 0;
                    }

                    rolledDef = PickNormalItem();
                    break;
                }

                case ChestType.SGradeSupplies:
                {
                    int excellentInterval = GetSGradeExcellentPityInterval(config);
                    int sGradeInterval = GetSGradeGuaranteedPityInterval(config);

                    bool forcedExcellent = false;
                    bool forcedSGrade = false;

                    if (shop != null)
                    {
                        shop.sGradeExcellentPityCounter++;
                        shop.sGradeGuaranteedPityCounter++;

                        forcedExcellent = shop.sGradeExcellentPityCounter >= excellentInterval;
                        forcedSGrade = shop.sGradeGuaranteedPityCounter >= sGradeInterval;
                    }

                    if (forcedSGrade)
                    {
                        rolledRarity = ItemRarity.Excellent;
                        rolledDef = PickSGradeItem();

                        if (shop != null)
                        {
                            shop.sGradeGuaranteedPityCounter = 0;
                            shop.sGradeExcellentPityCounter = 0;
                        }
                    }
                    else
                    {
                        rolledRarity = forcedExcellent
                            ? ItemRarity.Excellent
                            : RollWeightedRarity(config, ItemRarity.Good);

                        bool naturalSGrade = rolledRarity >= ItemRarity.Excellent
                            && _sGradePoolBuffer.Count > 0
                            && UnityEngine.Random.value < sGradeNaturalChanceOnExcellent;

                        if (naturalSGrade)
                        {
                            rolledDef = PickSGradeItem();
                            rolledRarity = ItemRarity.Excellent;
                        }
                        else
                        {
                            rolledDef = PickNormalItem();
                        }

                        bool isSGradeResult = naturalSGrade || (rolledDef != null && rolledDef.grade == ItemGrade.SGrade);
                        if (isSGradeResult)
                        {
                            if (rolledRarity < ItemRarity.Excellent)
                            {
                                rolledRarity = ItemRarity.Excellent;
                            }

                            if (shop != null)
                            {
                                shop.sGradeGuaranteedPityCounter = 0;
                                shop.sGradeExcellentPityCounter = 0;
                            }
                        }
                        else if (shop != null && rolledRarity >= ItemRarity.Excellent)
                        {
                            shop.sGradeExcellentPityCounter = 0;
                        }
                    }

                    break;
                }

                default:
                {
                    rolledRarity = RollWeightedRarity(config, ItemRarity.Common);
                    rolledDef = PickNormalItem();
                    break;
                }
            }
        }

        private void RebuildItemPoolBuffers(ChestConfigSO config)
        {
            _normalPoolBuffer.Clear();
            _sGradePoolBuffer.Clear();
            _allPoolBuffer.Clear();

            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.equipmentItems == null)
            {
                return;
            }

            for (int i = 0; i < db.equipmentItems.Length; i++)
            {
                EquipmentItemSO item = db.equipmentItems[i];
                if (item == null || string.IsNullOrEmpty(item.itemId))
                {
                    continue;
                }

                _allPoolBuffer.Add(item);
                if (item.grade == ItemGrade.SGrade)
                {
                    _sGradePoolBuffer.Add(item);
                }
                else
                {
                    _normalPoolBuffer.Add(item);
                }
            }

            // If ChestConfigSO explicitly defines sGradePoolItemIds, use that exact curated pool.
            if (config != null && config.sGradePoolItemIds != null && config.sGradePoolItemIds.Length > 0)
            {
                int explicitCount = 0;
                for (int i = 0; i < config.sGradePoolItemIds.Length; i++)
                {
                    EquipmentItemSO resolved = db.FindEquipment(config.sGradePoolItemIds[i]);
                    if (resolved != null)
                    {
                        if (explicitCount == 0)
                        {
                            _sGradePoolBuffer.Clear();
                        }

                        _sGradePoolBuffer.Add(resolved);
                        explicitCount++;
                    }
                }
            }
        }

        private EquipmentItemSO PickNormalItem()
        {
            if (_normalPoolBuffer.Count > 0)
            {
                return _normalPoolBuffer[UnityEngine.Random.Range(0, _normalPoolBuffer.Count)];
            }

            if (_allPoolBuffer.Count > 0)
            {
                return _allPoolBuffer[UnityEngine.Random.Range(0, _allPoolBuffer.Count)];
            }

            return null;
        }

        private EquipmentItemSO PickSGradeItem()
        {
            if (_sGradePoolBuffer.Count > 0)
            {
                return _sGradePoolBuffer[UnityEngine.Random.Range(0, _sGradePoolBuffer.Count)];
            }

            return PickNormalItem();
        }

        private static ItemRarity RollWeightedRarity(ChestConfigSO config, ItemRarity fallbackRarity)
        {
            if (config != null && config.rarityWeights != null && config.rarityWeights.Length > 0)
            {
                float totalWeight = 0f;
                for (int i = 0; i < config.rarityWeights.Length; i++)
                {
                    if (config.rarityWeights[i].weight > 0f)
                    {
                        totalWeight += config.rarityWeights[i].weight;
                    }
                }

                if (totalWeight > 0f)
                {
                    float roll = UnityEngine.Random.Range(0f, totalWeight);
                    float cumulative = 0f;

                    for (int i = 0; i < config.rarityWeights.Length; i++)
                    {
                        float w = config.rarityWeights[i].weight;
                        if (w <= 0f)
                        {
                            continue;
                        }

                        cumulative += w;
                        if (roll <= cumulative)
                        {
                            return config.rarityWeights[i].rarity;
                        }
                    }

                    return config.rarityWeights[config.rarityWeights.Length - 1].rarity;
                }
            }

            // Fallback weights when ChestConfigSO has no rarityWeights populated.
            float r = UnityEngine.Random.value;
            if (config != null && config.chestType == ChestType.ArmyCrate)
            {
                if (r < 0.65f) return ItemRarity.Common;
                if (r < 0.93f) return ItemRarity.Good;
                return ItemRarity.Better;
            }

            if (config != null && (config.chestType == ChestType.EDFSupplies || config.chestType == ChestType.SGradeSupplies))
            {
                if (r < 0.62f) return ItemRarity.Good;
                if (r < 0.90f) return ItemRarity.Better;
                return ItemRarity.Excellent;
            }

            return fallbackRarity;
        }

        private static int GetGemCost(ChestConfigSO config, int count)
        {
            if (count == 10)
            {
                return config.gemCostTen > 0 ? config.gemCostTen : config.gemCostSingle * 10;
            }

            return Mathf.Max(0, config.gemCostSingle);
        }

        private static int GetEdfExcellentPityInterval(ChestConfigSO config)
        {
            return config != null && config.excellentPityInterval > 0
                ? config.excellentPityInterval
                : DefaultEdfExcellentPity;
        }

        private static int GetSGradeExcellentPityInterval(ChestConfigSO config)
        {
            return config != null && config.excellentPityInterval > 0
                ? config.excellentPityInterval
                : DefaultSGradeExcellentPity;
        }

        private static int GetSGradeGuaranteedPityInterval(ChestConfigSO config)
        {
            return config != null && config.sGradePityInterval > 0
                ? config.sGradePityInterval
                : DefaultSGradeGuaranteedPity;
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

        private void TryRegisterRedDotProvider()
        {
            if (_registeredRedDot || MetaServices.RedDots == null)
            {
                return;
            }

            MetaServices.RedDots.Register(this);
            _registeredRedDot = true;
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

        private static string GetKeyDisplayName(CurrencyType keyCurrency)
        {
            switch (keyCurrency)
            {
                case CurrencyType.ArmyKey: return "Army Key(s)";
                case CurrencyType.EDFKey: return "EDF Key(s)";
                case CurrencyType.SGradeKey: return "S-Grade Key(s)";
                default: return keyCurrency.ToString();
            }
        }
    }
}
