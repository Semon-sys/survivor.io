using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Shop
{
    /// <summary>
    /// Handles all 6 Supply Chest & Gacha Banners (Army Crate, EDF Supplies, S-Grade Supplies,
    /// Pet Supplies, Tech Part Crate, Survivor Capsule), weighted rarity drops, persistent
    /// pity counters, daily free Army/Pet ad pulls, and Shop red-dot aggregation.
    /// </summary>
    public sealed class ChestGachaSystem : MonoBehaviour, IChestGachaService
    {
        public const string FreeArmyAdPlacementId = "free_army_crate";
        public const string FreePetAdPlacementId = "free_pet_chest";

        public const int DefaultEdfExcellentPity = 10;
        public const int DefaultSGradeExcellentPity = 10;
        public const int DefaultSGradeGuaranteedPity = 50;
        public const int DefaultPetExcellentPity = 10;
        public const int DefaultTechExcellentPity = 10;
        public const int DefaultSurvivorGuaranteedPity = 10;

        public const int DefaultPetSingleGems = 250;
        public const int DefaultPetTenGems = 2280;
        public const int DefaultTechSingleGems = 200;
        public const int DefaultTechTenGems = 1800;
        public const int DefaultSurvivorSingleGems = 300;
        public const int DefaultSurvivorTenGems = 2680;

        public const int BonusPetCookiesPerPull = 3;
        public const int BonusEnergyEssencePerPull = 5;
        public const int SurvivorNormalMinShards = 5;
        public const int SurvivorNormalMaxShards = 10;
        public const int SurvivorJackpotShards = 15;
        public const string SurvivorShardsGrantedMarker = "shards_granted";

        private const string CommonSurvivorId = "surv_common";

        [Header("Drop Tuning")]
        [SerializeField, Range(0f, 1f)]
        private float sGradeNaturalChanceOnExcellent = 0.20f;

        [SerializeField, Range(0f, 1f)]
        private float survivorNaturalJackpotChance = 0.10f;

        private readonly List<EquipmentItemSO> _normalPoolBuffer = new List<EquipmentItemSO>(16);
        private readonly List<EquipmentItemSO> _sGradePoolBuffer = new List<EquipmentItemSO>(8);
        private readonly List<EquipmentItemSO> _allPoolBuffer = new List<EquipmentItemSO>(20);
        private readonly List<PetDefinitionSO> _petPoolBuffer = new List<PetDefinitionSO>(8);
        private readonly List<TechPartDefinitionSO> _techPoolBuffer = new List<TechPartDefinitionSO>(12);
        private readonly List<SurvivorDefinitionSO> _allSurvivorPoolBuffer = new List<SurvivorDefinitionSO>(8);
        private readonly List<SurvivorDefinitionSO> _rareSurvivorPoolBuffer = new List<SurvivorDefinitionSO>(6);

        private IRedDotRegistry _registeredRedDots;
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

        public int PetPullsUntilExcellent
        {
            get
            {
                ChestConfigSO config = GetChestConfig(ChestType.PetSupplies);
                int interval = GetPetExcellentPityInterval(config);
                ShopPitySave shop = GetShopSave();
                int counter = shop != null ? Mathf.Max(0, shop.petExcellentPityCounter) : 0;
                return Mathf.Max(1, interval - counter);
            }
        }

        public int TechPullsUntilExcellent
        {
            get
            {
                ChestConfigSO config = GetChestConfig(ChestType.TechPartCrate);
                int interval = GetTechExcellentPityInterval(config);
                ShopPitySave shop = GetShopSave();
                int counter = shop != null ? Mathf.Max(0, shop.techExcellentPityCounter) : 0;
                return Mathf.Max(1, interval - counter);
            }
        }

        public int SurvivorPullsUntilGuaranteed
        {
            get
            {
                ChestConfigSO config = GetChestConfig(ChestType.SurvivorCapsule);
                int interval = GetSurvivorGuaranteedPityInterval(config);
                ShopPitySave shop = GetShopSave();
                int counter = shop != null ? Mathf.Max(0, shop.survivorGuaranteedPityCounter) : 0;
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

        public bool CanWatchFreePetAdToday
        {
            get
            {
                ShopPitySave shop = GetShopSave();
                if (shop == null || shop.freePetAdUsedToday)
                {
                    return false;
                }

                ChestConfigSO config = GetChestConfig(ChestType.PetSupplies);
                return config == null || config.allowDailyFreeAd;
            }
        }

        private void Awake()
        {
            if (MetaServices.Chests == null || ReferenceEquals(MetaServices.Chests, this))
            {
                MetaServices.Chests = this;
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (_registeredRedDots != null)
            {
                _registeredRedDots.Unregister(this);
                _registeredRedDots = null;
            }

            if (ReferenceEquals(MetaServices.Chests, this))
            {
                MetaServices.Chests = null;
            }
        }

        /// <summary>
        /// Idempotent bootstrap entry point. Safe to call from AppBootstrap or Start.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Chests is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.Chests = this;
            TryRegisterRedDotProvider();
        }

        public static int ComputeProratedGemCost(int fullCost, int ownedKeys, int count)
        {
            if (count <= 0 || ownedKeys >= count || fullCost <= 0)
            {
                return 0;
            }

            if (ownedKeys <= 0)
            {
                return fullCost;
            }

            return Mathf.Max(1, Mathf.CeilToInt(fullCost * ((count - ownedKeys) / (float)count)));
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
            MetaGameDatabaseSO db = MetaServices.Database;

            if (save == null || !save.IsLoaded || save.Data == null)
            {
                failReason = "Save data is not loaded.";
                return false;
            }

            if (db == null)
            {
                failReason = "Game database service is unavailable.";
                return false;
            }

            ChestConfigSO config = GetChestConfig(type);

            if (!ValidateBannerAvailability(type, config, db, out failReason))
            {
                return false;
            }

            // Hybrid payment rule:
            // 1) If player holds >= count Keys/Tickets, spend count Keys/Tickets.
            // 2) For 10x pulls with 1..9 partial keys, allow spending all owned keys + prorated Gems top-up!
            // 3) Otherwise spend full gemCost.
            CurrencyType keyCurrency = GetKeyCurrency(type, config);
            int ownedKeys = save.GetCurrency(keyCurrency);
            int gemCost = GetGemCost(type, config, count);

            if (ownedKeys >= count)
            {
                if (!save.TrySpendCurrency(keyCurrency, count))
                {
                    failReason = $"Not enough {GetKeyDisplayName(keyCurrency)}.";
                    return false;
                }
            }
            else if (count == 10 && ownedKeys > 0 && gemCost > 0)
            {
                int proratedGems = ComputeProratedGemCost(gemCost, ownedKeys, count);
                if (save.GetCurrency(CurrencyType.Gems) < proratedGems)
                {
                    failReason = $"Need {ownedKeys} {GetKeyDisplayName(keyCurrency)} + {proratedGems} Gems.";
                    return false;
                }

                if (!save.TrySpendCurrency(keyCurrency, ownedKeys))
                {
                    failReason = $"Not enough {GetKeyDisplayName(keyCurrency)}.";
                    return false;
                }

                if (!save.TrySpendCurrency(CurrencyType.Gems, proratedGems))
                {
                    save.AddCurrency(keyCurrency, ownedKeys);
                    failReason = "Not enough Gems.";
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
                failReason = $"Need {count} {GetKeyDisplayName(keyCurrency)} or {gemCost} Gems.";
                return false;
            }

            string bannerName = config != null && !string.IsNullOrEmpty(config.displayName)
                ? config.displayName
                : GetDefaultBannerName(type);
            string title = $"{bannerName} ({count}x)";

            rewards = ExecuteChestPulls(type, config, count, title);
            return rewards != null && !rewards.IsEmpty;
        }

        public void OpenFreeArmyChestWithAd(Action<RewardBundle> onComplete)
        {
            RecoverStaleAdFlag();
            if (_isAwaitingFreeAd)
            {
                MetaEvents.RaiseToastRequested("An ad is already playing.");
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
            try
            {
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
                        RewardBundle bundle = ExecuteChestPulls(ChestType.ArmyCrate, config, 1, "Free Army Crate");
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
            catch (Exception ex)
            {
                _isAwaitingFreeAd = false;
                Debug.LogException(ex);
                MetaEvents.RaiseToastRequested("Ad failed to start. Please try again.");
                onComplete?.Invoke(null);
            }
        }

        public void OpenFreePetChestWithAd(Action<RewardBundle> onComplete)
        {
            RecoverStaleAdFlag();
            if (_isAwaitingFreeAd)
            {
                MetaEvents.RaiseToastRequested("An ad is already playing.");
                onComplete?.Invoke(null);
                return;
            }

            if (!CanWatchFreePetAdToday)
            {
                MetaEvents.RaiseToastRequested("Daily free Pet Supplies already claimed.");
                onComplete?.Invoke(null);
                return;
            }

            ISaveService save = MetaServices.Save;
            IPetService pets = MetaServices.Pets;
            MetaGameDatabaseSO db = MetaServices.Database;
            IAdService ads = MetaServices.Ads;

            if (save == null || !save.IsLoaded || pets == null || db == null || ads == null)
            {
                MetaEvents.RaiseToastRequested("Ad or pet service is currently unavailable.");
                onComplete?.Invoke(null);
                return;
            }

            if (db.petDefinitions == null || db.petDefinitions.Length == 0)
            {
                MetaEvents.RaiseToastRequested("No pets configured in database.");
                onComplete?.Invoke(null);
                return;
            }

            if (!ads.IsAdReady(FreePetAdPlacementId))
            {
                MetaEvents.RaiseToastRequested("Ad is loading, please try again shortly.");
                onComplete?.Invoke(null);
                return;
            }

            ChestConfigSO config = GetChestConfig(ChestType.PetSupplies);

            _isAwaitingFreeAd = true;
            try
            {
                ads.ShowRewardedAd(
                    FreePetAdPlacementId,
                    onRewarded: () =>
                    {
                        _isAwaitingFreeAd = false;

                        ShopPitySave shop = GetShopSave();
                        if (shop == null || shop.freePetAdUsedToday)
                        {
                            onComplete?.Invoke(null);
                            return;
                        }

                        shop.freePetAdUsedToday = true;
                        RewardBundle bundle = ExecuteChestPulls(ChestType.PetSupplies, config, 1, "Free Pet Supplies");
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
            catch (Exception ex)
            {
                _isAwaitingFreeAd = false;
                Debug.LogException(ex);
                MetaEvents.RaiseToastRequested("Ad failed to start. Please try again.");
                onComplete?.Invoke(null);
            }
        }

        private void RecoverStaleAdFlag()
        {
            if (_isAwaitingFreeAd && (!MetaEvents.HasSimulatedAdListeners || (SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance != null && !SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance.IsAdPlaying)))
            {
                _isAwaitingFreeAd = false;
            }
        }

        public bool HasRedDot()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null)
            {
                return false;
            }

            if (CanWatchFreeArmyAdToday || CanWatchFreePetAdToday)
            {
                return true;
            }

            if (save.GetCurrency(CurrencyType.ArmyKey) >= 1
                || save.GetCurrency(CurrencyType.EDFKey) >= 1
                || save.GetCurrency(CurrencyType.SGradeKey) >= 1
                || save.GetCurrency(CurrencyType.PetKey) >= 1
                || save.GetCurrency(CurrencyType.TechKey) >= 1
                || save.GetCurrency(CurrencyType.SurvivorTicket) >= 1)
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

        private static bool ValidateBannerAvailability(
            ChestType type,
            ChestConfigSO config,
            MetaGameDatabaseSO db,
            out string failReason)
        {
            failReason = string.Empty;

            switch (type)
            {
                case ChestType.PetSupplies:
                {
                    if (MetaServices.Pets == null)
                    {
                        failReason = "Pet service is unavailable.";
                        return false;
                    }

                    if (db.petDefinitions == null || db.petDefinitions.Length == 0)
                    {
                        failReason = "No pet definitions configured in database.";
                        return false;
                    }

                    return true;
                }

                case ChestType.TechPartCrate:
                {
                    if (MetaServices.TechParts == null)
                    {
                        failReason = "Tech Part service is unavailable.";
                        return false;
                    }

                    if (db.techPartDefinitions == null || db.techPartDefinitions.Length == 0)
                    {
                        failReason = "No tech part definitions configured in database.";
                        return false;
                    }

                    return true;
                }

                case ChestType.SurvivorCapsule:
                {
                    if (MetaServices.Survivors == null)
                    {
                        failReason = "Survivor service is unavailable.";
                        return false;
                    }

                    if (db.survivorDefinitions == null || db.survivorDefinitions.Length == 0)
                    {
                        failReason = "No survivor definitions configured in database.";
                        return false;
                    }

                    return true;
                }

                default:
                {
                    if (MetaServices.Equipment == null)
                    {
                        failReason = "Equipment service is unavailable.";
                        return false;
                    }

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

                    return true;
                }
            }
        }

        private RewardBundle ExecuteChestPulls(ChestType type, ChestConfigSO config, int count, string sourceTitle)
        {
            ISaveService save = MetaServices.Save;
            ShopPitySave shop = GetShopSave();

            RewardBundle bundle = new RewardBundle
            {
                sourceTitle = sourceTitle
            };

            bool batchFlushed = false;
            switch (type)
            {
                case ChestType.PetSupplies:
                    batchFlushed = ExecutePetPulls(config, shop, save, count, bundle);
                    break;

                case ChestType.TechPartCrate:
                    batchFlushed = ExecuteTechPartPulls(config, shop, count, bundle);
                    break;

                case ChestType.SurvivorCapsule:
                    batchFlushed = ExecuteSurvivorPulls(config, shop, save, count, bundle);
                    break;

                default:
                    batchFlushed = ExecuteEquipmentPulls(config, shop, count, bundle);
                    break;
            }

            if (!batchFlushed)
            {
                MetaServices.Missions?.ReportProgress(MissionType.OpenChests, count);
                save.MarkDirty(true);
                RefreshRedDots();
            }

            return bundle;
        }

        private bool ExecuteEquipmentPulls(ChestConfigSO config, ShopPitySave shop, int count, RewardBundle bundle)
        {
            IEquipmentService equipment = MetaServices.Equipment;
            if (equipment == null)
            {
                return false;
            }

            RebuildItemPoolBuffers(config);

            equipment.BeginBatch();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    RollSingleEquipmentPull(config, shop, out EquipmentItemSO rolledDef, out ItemRarity rolledRarity);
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
            }
            finally
            {
                equipment.EndBatch();
            }

            return true;
        }

        private bool ExecutePetPulls(ChestConfigSO config, ShopPitySave shop, ISaveService save, int count, RewardBundle bundle)
        {
            IPetService pets = MetaServices.Pets;
            RebuildPetPoolBuffer();
            if (_petPoolBuffer.Count == 0 || pets == null)
            {
                return false;
            }

            int excellentInterval = GetPetExcellentPityInterval(config);
            int totalBonusCookies = 0;

            pets.BeginBatch();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    bool forcedExcellent = false;
                    if (shop != null)
                    {
                        shop.petExcellentPityCounter++;
                        forcedExcellent = shop.petExcellentPityCounter >= excellentInterval;
                    }

                    ItemRarity rolledRarity = forcedExcellent
                        ? ItemRarity.Excellent
                        : RollWeightedRarity(config, ItemRarity.Common, ChestType.PetSupplies);

                    if (shop != null && rolledRarity >= ItemRarity.Excellent)
                    {
                        shop.petExcellentPityCounter = 0;
                    }

                    PetDefinitionSO rolledPet = _petPoolBuffer[UnityEngine.Random.Range(0, _petPoolBuffer.Count)];
                    FutureModuleItemSave instance = pets.AddPet(rolledPet.petId, rolledRarity, autoEquipIfEmpty: true);
                    string instId = instance != null ? instance.instanceId : null;

                    bundle.AddModuleDrop(ItemCategory.Pet, rolledPet.petId, rolledRarity, 1, instId);
                    totalBonusCookies += BonusPetCookiesPerPull;
                }

                if (totalBonusCookies > 0)
                {
                    save.AddCurrency(CurrencyType.PetCookie, totalBonusCookies);
                    bundle.AddCurrency(CurrencyType.PetCookie, totalBonusCookies);
                }

                MetaServices.Missions?.ReportProgress(MissionType.OpenChests, count);
            }
            finally
            {
                pets.EndBatch();
            }

            return true;
        }

        private bool ExecuteTechPartPulls(ChestConfigSO config, ShopPitySave shop, int count, RewardBundle bundle)
        {
            ITechPartService techParts = MetaServices.TechParts;
            RebuildTechPoolBuffer();
            if (_techPoolBuffer.Count == 0 || techParts == null)
            {
                return false;
            }

            int excellentInterval = GetTechExcellentPityInterval(config);

            techParts.BeginBatch();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    bool forcedExcellent = false;
                    if (shop != null)
                    {
                        shop.techExcellentPityCounter++;
                        forcedExcellent = shop.techExcellentPityCounter >= excellentInterval;
                    }

                    ItemRarity rolledRarity = forcedExcellent
                        ? ItemRarity.Excellent
                        : RollWeightedRarity(config, ItemRarity.Common, ChestType.TechPartCrate);

                    if (shop != null && rolledRarity >= ItemRarity.Excellent)
                    {
                        shop.techExcellentPityCounter = 0;
                    }

                    TechPartDefinitionSO rolledPart = _techPoolBuffer[UnityEngine.Random.Range(0, _techPoolBuffer.Count)];
                    FutureModuleItemSave instance = techParts.AddTechPart(rolledPart.partId, rolledRarity, autoEquipIfSlotFree: true);
                    string instId = instance != null ? instance.instanceId : null;

                    bundle.AddModuleDrop(ItemCategory.TechPart, rolledPart.partId, rolledRarity, 1, instId);
                }

                MetaServices.Missions?.ReportProgress(MissionType.OpenChests, count);
            }
            finally
            {
                techParts.EndBatch();
            }

            return true;
        }

        private bool ExecuteSurvivorPulls(ChestConfigSO config, ShopPitySave shop, ISaveService save, int count, RewardBundle bundle)
        {
            ISurvivorService survivors = MetaServices.Survivors;
            RebuildSurvivorPoolBuffers();
            if (_allSurvivorPoolBuffer.Count == 0 || survivors == null)
            {
                return false;
            }

            int guaranteedInterval = GetSurvivorGuaranteedPityInterval(config);
            int totalBonusEssence = 0;

            survivors.BeginBatch();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    bool forcedJackpot = false;
                    if (shop != null)
                    {
                        shop.survivorGuaranteedPityCounter++;
                        forcedJackpot = shop.survivorGuaranteedPityCounter >= guaranteedInterval;
                    }

                    bool naturalJackpot = !forcedJackpot
                        && _rareSurvivorPoolBuffer.Count > 0
                        && UnityEngine.Random.value < survivorNaturalJackpotChance;

                    bool isJackpot = forcedJackpot || naturalJackpot;

                    SurvivorDefinitionSO rolledSurvivor;
                    int shardCount;
                    ItemRarity displayRarity;

                    if (isJackpot)
                    {
                        if (shop != null)
                        {
                            shop.survivorGuaranteedPityCounter = 0;
                        }

                        rolledSurvivor = _rareSurvivorPoolBuffer.Count > 0
                            ? _rareSurvivorPoolBuffer[UnityEngine.Random.Range(0, _rareSurvivorPoolBuffer.Count)]
                            : _allSurvivorPoolBuffer[UnityEngine.Random.Range(0, _allSurvivorPoolBuffer.Count)];
                        shardCount = SurvivorJackpotShards;
                        displayRarity = rolledSurvivor.grade == ItemGrade.SGrade
                            ? ItemRarity.Legend
                            : ItemRarity.Epic;
                    }
                    else
                    {
                        rolledSurvivor = _allSurvivorPoolBuffer[UnityEngine.Random.Range(0, _allSurvivorPoolBuffer.Count)];
                        shardCount = UnityEngine.Random.Range(SurvivorNormalMinShards, SurvivorNormalMaxShards + 1);
                        if (rolledSurvivor.grade == ItemGrade.SGrade)
                        {
                            displayRarity = ItemRarity.Epic;
                        }
                        else if (string.Equals(rolledSurvivor.survivorId, CommonSurvivorId, StringComparison.Ordinal))
                        {
                            displayRarity = ItemRarity.Better;
                        }
                        else
                        {
                            displayRarity = ItemRarity.Excellent;
                        }
                    }

                    survivors.AddSurvivorShards(rolledSurvivor.survivorId, shardCount);
                    bundle.AddModuleDrop(
                        ItemCategory.Collectible,
                        rolledSurvivor.survivorId,
                        displayRarity,
                        shardCount,
                        SurvivorShardsGrantedMarker);

                    totalBonusEssence += BonusEnergyEssencePerPull;
                }

                if (totalBonusEssence > 0)
                {
                    save.AddCurrency(CurrencyType.EnergyEssence, totalBonusEssence);
                    bundle.AddCurrency(CurrencyType.EnergyEssence, totalBonusEssence);
                }

                MetaServices.Missions?.ReportProgress(MissionType.OpenChests, count);
            }
            finally
            {
                survivors.EndBatch();
            }

            return true;
        }

        private void RollSingleEquipmentPull(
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
                    rolledRarity = RollWeightedRarity(config, ItemRarity.Common, ChestType.ArmyCrate);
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
                        : RollWeightedRarity(config, ItemRarity.Good, ChestType.EDFSupplies);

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
                            : RollWeightedRarity(config, ItemRarity.Good, ChestType.SGradeSupplies);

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
                    rolledRarity = RollWeightedRarity(config, ItemRarity.Common, config.chestType);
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

        private void RebuildPetPoolBuffer()
        {
            _petPoolBuffer.Clear();
            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.petDefinitions == null)
            {
                return;
            }

            for (int i = 0; i < db.petDefinitions.Length; i++)
            {
                PetDefinitionSO def = db.petDefinitions[i];
                if (def != null && !string.IsNullOrEmpty(def.petId))
                {
                    _petPoolBuffer.Add(def);
                }
            }
        }

        private void RebuildTechPoolBuffer()
        {
            _techPoolBuffer.Clear();
            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.techPartDefinitions == null)
            {
                return;
            }

            for (int i = 0; i < db.techPartDefinitions.Length; i++)
            {
                TechPartDefinitionSO def = db.techPartDefinitions[i];
                if (def != null && !string.IsNullOrEmpty(def.partId))
                {
                    _techPoolBuffer.Add(def);
                }
            }
        }

        private void RebuildSurvivorPoolBuffers()
        {
            _allSurvivorPoolBuffer.Clear();
            _rareSurvivorPoolBuffer.Clear();

            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.survivorDefinitions == null)
            {
                return;
            }

            for (int i = 0; i < db.survivorDefinitions.Length; i++)
            {
                SurvivorDefinitionSO def = db.survivorDefinitions[i];
                if (def == null || string.IsNullOrEmpty(def.survivorId))
                {
                    continue;
                }

                _allSurvivorPoolBuffer.Add(def);
                if (!string.Equals(def.survivorId, CommonSurvivorId, StringComparison.Ordinal))
                {
                    _rareSurvivorPoolBuffer.Add(def);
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

        private static ItemRarity RollWeightedRarity(ChestConfigSO config, ItemRarity fallbackRarity, ChestType chestType)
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

            // Fallback weights when ChestConfigSO is absent or has no rarityWeights populated.
            float r = UnityEngine.Random.value;
            if (chestType == ChestType.ArmyCrate)
            {
                if (r < 0.65f) return ItemRarity.Common;
                if (r < 0.93f) return ItemRarity.Good;
                return ItemRarity.Better;
            }

            if (chestType == ChestType.EDFSupplies || chestType == ChestType.SGradeSupplies)
            {
                if (r < 0.62f) return ItemRarity.Good;
                if (r < 0.90f) return ItemRarity.Better;
                return ItemRarity.Excellent;
            }

            if (chestType == ChestType.PetSupplies || chestType == ChestType.TechPartCrate)
            {
                if (r < 0.50f) return ItemRarity.Common;
                if (r < 0.80f) return ItemRarity.Good;
                if (r < 0.94f) return ItemRarity.Better;
                return ItemRarity.Excellent;
            }

            return fallbackRarity;
        }

        private static CurrencyType GetKeyCurrency(ChestType type, ChestConfigSO config)
        {
            if (config != null)
            {
                return config.keyCurrency;
            }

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

        private static int GetGemCost(ChestType type, ChestConfigSO config, int count)
        {
            if (config != null)
            {
                if (count == 10)
                {
                    if (config.gemCostTen > 0) return config.gemCostTen;
                    if (config.gemCostSingle > 0) return config.gemCostSingle * 10;
                }
                else if (config.gemCostSingle > 0)
                {
                    return config.gemCostSingle;
                }
            }

            switch (type)
            {
                case ChestType.PetSupplies:
                    return count == 10 ? DefaultPetTenGems : DefaultPetSingleGems;
                case ChestType.TechPartCrate:
                    return count == 10 ? DefaultTechTenGems : DefaultTechSingleGems;
                case ChestType.SurvivorCapsule:
                    return count == 10 ? DefaultSurvivorTenGems : DefaultSurvivorSingleGems;
                default:
                    return 0;
            }
        }

        private static string GetDefaultBannerName(ChestType type)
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

        private static int GetPetExcellentPityInterval(ChestConfigSO config)
        {
            return config != null && config.excellentPityInterval > 0
                ? config.excellentPityInterval
                : DefaultPetExcellentPity;
        }

        private static int GetTechExcellentPityInterval(ChestConfigSO config)
        {
            return config != null && config.excellentPityInterval > 0
                ? config.excellentPityInterval
                : DefaultTechExcellentPity;
        }

        private static int GetSurvivorGuaranteedPityInterval(ChestConfigSO config)
        {
            if (config != null)
            {
                if (config.excellentPityInterval > 0) return config.excellentPityInterval;
                if (config.sGradePityInterval > 0) return config.sGradePityInterval;
            }

            return DefaultSurvivorGuaranteedPity;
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
            IRedDotRegistry redDots = MetaServices.RedDots;
            if (ReferenceEquals(_registeredRedDots, redDots))
            {
                return;
            }

            _registeredRedDots?.Unregister(this);
            _registeredRedDots = redDots;
            _registeredRedDots?.Register(this);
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
                case CurrencyType.PetKey: return "Pet Key(s)";
                case CurrencyType.TechKey: return "Tech Key(s)";
                case CurrencyType.SurvivorTicket: return "Survivor Ticket(s)";
                default: return keyCurrency.ToString();
            }
        }
    }
}
