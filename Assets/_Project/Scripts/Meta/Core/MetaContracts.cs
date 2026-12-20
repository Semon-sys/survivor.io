using System;
using System.Collections.Generic;
using SurvivorIO.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    public enum CurrencyType
    {
        Gold = 0,
        Gems = 1,
        Energy = 2,
        ArmyKey = 3,
        EDFKey = 4,
        SGradeKey = 5,
        DesignWeapon = 6,
        DesignNecklace = 7,
        DesignGloves = 8,
        DesignSuit = 9,
        DesignBelt = 10,
        DesignBoots = 11,
        PetKey = 12,
        TechKey = 13,
        SurvivorTicket = 14,
        PetCookie = 15,
        EnergyEssence = 16
    }

    public enum EquipmentSlot
    {
        Weapon = 0,
        Necklace = 1,
        Gloves = 2,
        Suit = 3,
        Belt = 4,
        Boots = 5
    }

    public enum ItemRarity
    {
        Common = 0,     // Grey
        Good = 1,       // Green
        Better = 2,     // Blue
        Excellent = 3,  // Purple
        Epic = 4,       // Yellow
        Legend = 5      // Red
    }

    public enum ItemGrade
    {
        Normal = 0,
        SGrade = 1
    }

    public enum ItemCategory
    {
        Equipment = 0,
        Design = 1,
        Key = 2,
        Pet = 3,
        TechPart = 4,
        Collectible = 5
    }

    public enum ChestType
    {
        ArmyCrate = 0,
        EDFSupplies = 1,
        SGradeSupplies = 2,
        PetSupplies = 3,
        TechPartCrate = 4,
        SurvivorCapsule = 5
    }

    public enum TalentStatType
    {
        FlatAtk = 0,
        FlatHp = 1,
        PatrolYieldPct = 2,
        HealOnLevelUp = 3,
        MoveSpeedPct = 4,
        CritChancePct = 5
    }

    public enum MissionType
    {
        OpenChests = 0,
        DoQuickPatrol = 1,
        KillEnemies = 2,
        UpgradeGear = 3,
        WatchAd = 4,
        PlayBattle = 5
    }

    public enum RedDotCategory
    {
        Shop = 0,
        Equipment = 1,
        Battle = 2,
        Patrol = 3,
        Missions = 4,
        Mail = 5,
        Login = 6,
        Talents = 7,
        Pets = 8,
        TechParts = 9,
        Survivors = 10
    }

    public enum EquipmentSortMode
    {
        ByRarity = 0,
        BySlot = 1,
        ByLevel = 2
    }

    public static class MetaSlotUtility
    {
        public const int EquipmentSlotCount = 6;

        public static CurrencyType GetDesignCurrency(EquipmentSlot slot)
        {
            switch (slot)
            {
                case EquipmentSlot.Weapon: return CurrencyType.DesignWeapon;
                case EquipmentSlot.Necklace: return CurrencyType.DesignNecklace;
                case EquipmentSlot.Gloves: return CurrencyType.DesignGloves;
                case EquipmentSlot.Suit: return CurrencyType.DesignSuit;
                case EquipmentSlot.Belt: return CurrencyType.DesignBelt;
                case EquipmentSlot.Boots: return CurrencyType.DesignBoots;
                default: return CurrencyType.DesignWeapon;
            }
        }

        public static bool IsAttackSlot(EquipmentSlot slot)
        {
            return slot == EquipmentSlot.Weapon
                || slot == EquipmentSlot.Necklace
                || slot == EquipmentSlot.Gloves;
        }

        public static Color GetRarityColor(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return new Color(0.62f, 0.67f, 0.74f, 1f);
                case ItemRarity.Good: return new Color(0.28f, 0.82f, 0.40f, 1f);
                case ItemRarity.Better: return new Color(0.24f, 0.62f, 1.00f, 1f);
                case ItemRarity.Excellent: return new Color(0.68f, 0.34f, 0.96f, 1f);
                case ItemRarity.Epic: return new Color(0.98f, 0.78f, 0.20f, 1f);
                case ItemRarity.Legend: return new Color(0.96f, 0.28f, 0.26f, 1f);
                default: return Color.white;
            }
        }

        public static float GetRarityStatMultiplier(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return 1.00f;
                case ItemRarity.Good: return 1.25f;
                case ItemRarity.Better: return 1.55f;
                case ItemRarity.Excellent: return 2.00f;
                case ItemRarity.Epic: return 2.60f;
                case ItemRarity.Legend: return 3.50f;
                default: return 1.00f;
            }
        }

        public static int GetRarityMaxLevel(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return 20;
                case ItemRarity.Good: return 30;
                case ItemRarity.Better: return 40;
                case ItemRarity.Excellent: return 50;
                case ItemRarity.Epic: return 70;
                case ItemRarity.Legend: return 100;
                default: return 20;
            }
        }
    }

    [Serializable]
    public struct MetaSkillModifier
    {
        public string sourceId;
        public string modifierKey;
        public float magnitude;
        public ItemCategory sourceCategory;
    }

    [Serializable]
    public struct PlayerMetaStats
    {
        public const float ReferenceBaseAtk = 100f;
        public const float ReferenceBaseHp = 100f;

        public float flatAtk;
        public float flatHp;
        public float pctAtk;
        public float pctHp;
        public float moveSpeedPct;
        public float critChance;
        public float critDamageBonus;
        public float healOnLevelUp;
        public float patrolYieldBonusPct;
        public WeaponId startingWeaponId;
        public string activeSurvivorId;
        public string activePetId;
        public List<MetaSkillModifier> skillModifiers;

        public float TotalAtk => Mathf.Max(1f, (ReferenceBaseAtk + flatAtk) * (1f + pctAtk));
        public float TotalHp => Mathf.Max(10f, (ReferenceBaseHp + flatHp) * (1f + pctHp));

        /// <summary>
        /// Normalized multiplier relative to ReferenceBaseAtk (never feeds raw flat ATK as multiplier).
        /// </summary>
        public float GameplayDamageMultiplier => Mathf.Max(0.25f, TotalAtk / ReferenceBaseAtk);

        /// <summary>
        /// Flat HP bonus above PlayerController's ReferenceBaseHp (100).
        /// </summary>
        public float GameplayMaxHpBonus => Mathf.Max(0f, TotalHp - ReferenceBaseHp);

        public static PlayerMetaStats CreateDefault()
        {
            return new PlayerMetaStats
            {
                flatAtk = 0f,
                flatHp = 0f,
                pctAtk = 0f,
                pctHp = 0f,
                moveSpeedPct = 0f,
                critChance = 0f,
                critDamageBonus = 0f,
                healOnLevelUp = 0f,
                patrolYieldBonusPct = 0f,
                startingWeaponId = WeaponId.Kunai,
                activeSurvivorId = "surv_common",
                activePetId = null,
                skillModifiers = new List<MetaSkillModifier>(8)
            };
        }
    }

    [Serializable]
    public struct CurrencyAmount
    {
        public CurrencyType currency;
        public int amount;

        public CurrencyAmount(CurrencyType currency, int amount)
        {
            this.currency = currency;
            this.amount = amount;
        }
    }

    [Serializable]
    public struct EquipmentRewardGrant
    {
        public string itemId;
        public ItemRarity rarity;
        public string grantedInstanceId;

        public EquipmentRewardGrant(string itemId, ItemRarity rarity, string grantedInstanceId = null)
        {
            this.itemId = itemId;
            this.rarity = rarity;
            this.grantedInstanceId = grantedInstanceId;
        }
    }

    [Serializable]
    public struct ModuleItemRewardGrant
    {
        public ItemCategory category;
        public string itemId;
        public ItemRarity rarity;
        public int quantityOrShards;
        public string grantedInstanceId;

        public ModuleItemRewardGrant(
            ItemCategory category,
            string itemId,
            ItemRarity rarity,
            int quantityOrShards = 1,
            string grantedInstanceId = null)
        {
            this.category = category;
            this.itemId = itemId;
            this.rarity = rarity;
            this.quantityOrShards = quantityOrShards;
            this.grantedInstanceId = grantedInstanceId;
        }
    }

    [Serializable]
    public class RewardBundle
    {
        public string sourceTitle;
        public int accountXp;
        public List<CurrencyAmount> currencies = new List<CurrencyAmount>();
        public List<EquipmentRewardGrant> equipmentDrops = new List<EquipmentRewardGrant>();
        public List<ModuleItemRewardGrant> moduleDrops = new List<ModuleItemRewardGrant>();

        public bool IsEmpty => accountXp <= 0
            && (currencies == null || currencies.Count == 0)
            && (equipmentDrops == null || equipmentDrops.Count == 0)
            && (moduleDrops == null || moduleDrops.Count == 0);

        public void AddModuleDrop(
            ItemCategory category,
            string itemId,
            ItemRarity rarity,
            int quantityOrShards = 1,
            string grantedInstanceId = null)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return;
            }

            if (moduleDrops == null)
            {
                moduleDrops = new List<ModuleItemRewardGrant>();
            }

            moduleDrops.Add(new ModuleItemRewardGrant(category, itemId, rarity, quantityOrShards, grantedInstanceId));
        }

        public void AddCurrency(CurrencyType type, int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            if (currencies == null)
            {
                currencies = new List<CurrencyAmount>();
            }

            for (int i = 0; i < currencies.Count; i++)
            {
                if (currencies[i].currency == type)
                {
                    CurrencyAmount entry = currencies[i];
                    entry.amount += amount;
                    currencies[i] = entry;
                    return;
                }
            }

            currencies.Add(new CurrencyAmount(type, amount));
        }

        public void AddEquipment(string itemId, ItemRarity rarity, string grantedInstanceId = null)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return;
            }

            if (equipmentDrops == null)
            {
                equipmentDrops = new List<EquipmentRewardGrant>();
            }

            equipmentDrops.Add(new EquipmentRewardGrant(itemId, rarity, grantedInstanceId));
        }
    }

    // -------------------------------------------------------------------------
    // Versioned Persistent Save Schema (v1) — Unity JsonUtility Compatible
    // -------------------------------------------------------------------------

    [Serializable]
    public class SaveData
    {
        public int schemaVersion = 1;
        public PlayerProfileSave profile = new PlayerProfileSave();
        public WalletSave wallet = new WalletSave();
        public EnergyPatrolSave energyPatrol = new EnergyPatrolSave();
        public EquipmentInventorySave inventory = new EquipmentInventorySave();
        public ShopPitySave shop = new ShopPitySave();
        public MissionProgressSave missions = new MissionProgressSave();
        public MailAndLoginSave mailAndLogin = new MailAndLoginSave();
        public TalentSave talents = new TalentSave();
        public SettingsSave settings = new SettingsSave();

        // Reserved future-proof containers (Pets, Tech Parts, Collectibles, Survivors)
        public PetModuleSave petModule = new PetModuleSave();
        public TechPartModuleSave techPartModule = new TechPartModuleSave();
        public CollectibleModuleSave collectibleModule = new CollectibleModuleSave();
        public SurvivorModuleSave survivorModule = new SurvivorModuleSave();
    }

    [Serializable]
    public class PlayerProfileSave
    {
        public string playerId = "SV-100001";
        public int accountLevel = 1;
        public int accountXp = 0;
        public int highestChapterUnlocked = 1;
        public int selectedChapterIndex = 1;
        public int totalKillsAllTime = 0;
        public List<string> claimedChapterMilestones = new List<string>();
        public List<ChapterBestRecord> chapterRecords = new List<ChapterBestRecord>();
    }

    [Serializable]
    public struct ChapterBestRecord
    {
        public int chapterIndex;
        public float bestSurvivalSeconds;
        public bool cleared;
    }

    [Serializable]
    public class WalletSave
    {
        public List<CurrencyAmount> balances = new List<CurrencyAmount>();
    }

    [Serializable]
    public class EnergyPatrolSave
    {
        public long lastEnergyRegenUtc;
        public long patrolStartUtc;
        public long lastDailyResetUtcDay;
        public int quickPatrolEnergyUsedToday;
        public int quickPatrolAdUsedToday;
    }

    [Serializable]
    public class EquipmentInstanceData
    {
        public string instanceId;
        public string itemId;
        public EquipmentSlot slot;
        public ItemRarity rarity;
        public ItemGrade grade;
        public int level = 1;
        public int investedGold;
        public int investedDesigns;
    }

    [Serializable]
    public class EquipmentInventorySave
    {
        public List<EquipmentInstanceData> ownedItems = new List<EquipmentInstanceData>();
        public string[] equippedInstanceIds = new string[MetaSlotUtility.EquipmentSlotCount];
    }

    [Serializable]
    public struct DailyShopSlotState
    {
        public string offerId;
        public string displayName;
        public CurrencyType costCurrency;
        public int costAmount;
        public bool isFreeOffer;
        public bool isEquipmentOffer;
        public CurrencyType rewardCurrency;
        public int rewardAmount;
        public string rewardEquipmentItemId;
        public ItemRarity rewardEquipmentRarity;
        public bool purchased;
    }

    [Serializable]
    public struct DailyAdCounter
    {
        public string placementId;
        public int countToday;
        public long lastWatchUtc;
    }

    [Serializable]
    public class ShopPitySave
    {
        public int edfPityCounter;
        public int sGradeExcellentPityCounter;
        public int sGradeGuaranteedPityCounter;
        public int petExcellentPityCounter;
        public int techExcellentPityCounter;
        public int survivorGuaranteedPityCounter;
        public bool freeArmyAdUsedToday;
        public bool freePetAdUsedToday;
        public bool dailyShopRefreshedByAdToday;
        public List<DailyShopSlotState> dailyOffers = new List<DailyShopSlotState>();
        public List<string> purchasedFirstTimeIapIds = new List<string>();
        public List<DailyAdCounter> adWatchCountsToday = new List<DailyAdCounter>();
    }

    [Serializable]
    public struct MissionStateEntry
    {
        public string missionId;
        public int progress;
        public bool claimed;
    }

    [Serializable]
    public class MissionProgressSave
    {
        public int dailyActivityPoints;
        public int weeklyActivityPoints;
        public long lastWeeklyResetUtcWeek;
        public List<MissionStateEntry> missions = new List<MissionStateEntry>();
        public List<int> claimedDailyChests = new List<int>();
        public List<int> claimedWeeklyChests = new List<int>();
    }

    [Serializable]
    public class MailMessageData
    {
        public string mailId;
        public string title;
        public string body;
        public long sentUtc;
        public bool isRead;
        public bool isClaimed;
        public List<CurrencyAmount> attachments = new List<CurrencyAmount>();
    }

    [Serializable]
    public class MailAndLoginSave
    {
        public int loginDaysClaimed;
        public long lastLoginClaimUtcDay;
        public List<MailMessageData> inbox = new List<MailMessageData>();
        public List<string> redeemedGiftCodes = new List<string>();
    }

    [Serializable]
    public struct TalentLevelEntry
    {
        public string talentId;
        public int level;
    }

    [Serializable]
    public class TalentSave
    {
        public List<TalentLevelEntry> levels = new List<TalentLevelEntry>();
    }

    [Serializable]
    public class SettingsSave
    {
        public float bgmVolume = 0.7f;
        public float sfxVolume = 0.85f;
        public bool hapticsEnabled = true;
        public bool showVirtualJoystick = true;
        public bool reducedVfx = false;
    }

    // Future-proof module save containers (Pets, Tech Parts, Collectibles)
    [Serializable]
    public class FutureModuleItemSave
    {
        public string instanceId;
        public string itemId;
        public ItemRarity rarity;
        public int level = 1;
        public int stars = 0;
        public int investedGold = 0;
        public int investedMaterials = 0;
    }

    [Serializable]
    public class PetModuleSave
    {
        public bool unlocked;
        public string equippedPetInstanceId;
        public List<FutureModuleItemSave> ownedPets = new List<FutureModuleItemSave>();
    }

    [Serializable]
    public class TechPartModuleSave
    {
        public bool unlocked;
        public string[] attackSlotIds = new string[3];
        public string[] defenseSlotIds = new string[3];
        public List<FutureModuleItemSave> ownedParts = new List<FutureModuleItemSave>();
    }

    [Serializable]
    public class CollectibleModuleSave
    {
        public bool unlocked;
        public List<FutureModuleItemSave> ownedCollectibles = new List<FutureModuleItemSave>();
    }

    [Serializable]
    public class SurvivorSaveEntry
    {
        public string survivorId;
        public bool unlocked;
        public int level = 1;
        public int stars = 1;
        public int shards = 0;
    }

    [Serializable]
    public class SurvivorModuleSave
    {
        public string selectedSurvivorId = "surv_common";
        public List<SurvivorSaveEntry> ownedSurvivors = new List<SurvivorSaveEntry>();
    }

    // -------------------------------------------------------------------------
    // Active Run Handoff Payload (MainMenu -> MainGame -> MainMenu)
    // -------------------------------------------------------------------------

    [Serializable]
    public class ActiveRunPayload
    {
        public bool launchedFromMeta;
        public int chapterIndex = 1;
        public string chapterName = "Chapter 1";
        public float chapterDurationSeconds = 300f;
        public float enemyHpMultiplier = 1f;
        public float enemySpeedMultiplier = 1f;
        public float rewardMultiplier = 1f;
        public PlayerMetaStats metaStats = PlayerMetaStats.CreateDefault();
        public string equippedWeaponName = "Kunai";
        public string selectedSurvivorId = "surv_common";
        public string equippedPetId;
        public ItemRarity equippedPetRarity = ItemRarity.Common;
        public int equippedPetLevel = 1;
        public int equippedPetStars = 0;
        public bool isUnlimitedMode;
        public float playerPowerScore;
        public int biomeIndex;
        public int trialMutatorId;
        public string trialModeName;
        public bool isDailyChallenge;
        public bool isEndersEcho;
    }

    // -------------------------------------------------------------------------
    // Meta Service Interfaces
    // -------------------------------------------------------------------------

    public interface IStatProvider
    {
        string ProviderId { get; }
        ItemCategory Category { get; }
        void ContributeStats(ref PlayerMetaStats accumulator);
    }

    public interface IRedDotProvider
    {
        RedDotCategory Category { get; }
        bool HasRedDot();
    }

    public interface ISaveService
    {
        SaveData Data { get; }
        bool IsLoaded { get; }
        string SaveFilePath { get; }
        void LoadOrCreate();
        void SaveNow();
        void MarkDirty(bool immediate = false);
        void ResetSave();
        int GetCurrency(CurrencyType type);
        bool TrySpendCurrency(CurrencyType type, int amount);
        void AddCurrency(CurrencyType type, int amount);
        void AddAccountXp(int xp);
        int GetXpRequiredForNextLevel(int accountLevel);
        void GrantRewardBundle(RewardBundle bundle, bool emitPopup = false);
    }

    public interface ITimeEnergyService
    {
        long CurrentUtcSeconds { get; }
        long CurrentUtcDay { get; }
        long CurrentUtcWeek { get; }
        int EnergyCap { get; }
        int SecondsPerEnergy { get; }
        int SecondsUntilNextEnergy { get; }
        long PatrolElapsedSeconds { get; }
        bool CanAffordEnergy(int cost);
        bool TrySpendEnergy(int cost);
        void AddEnergy(int amount, bool allowOverflow = true);
        void Tick();
        void CheckDailyReset();
    }

    public interface IAdService
    {
        bool IsAdReady(string placementId);
        int GetRemainingDailyAds(string placementId, int dailyCap);
        void ShowRewardedAd(string placementId, Action onRewarded, Action<string> onFailed = null);
    }

    public interface IIAPService
    {
        bool HasFirstTimeBonus(string productId);
        void PurchaseProduct(string productId, string displayName, string priceLabel, Action onSuccess, Action<string> onCancelOrFail = null);
    }

    public interface IStatAggregator
    {
        PlayerMetaStats CurrentStats { get; }
        void RegisterProvider(IStatProvider provider);
        void UnregisterProvider(IStatProvider provider);
        void Recalculate();
    }

    public interface IEquipmentService : IStatProvider, IRedDotProvider
    {
        IReadOnlyList<EquipmentInstanceData> OwnedItems { get; }
        EquipmentInstanceData GetEquippedItem(EquipmentSlot slot);
        EquipmentInstanceData GetItemByInstanceId(string instanceId);
        EquipmentItemSO GetDefinition(string itemId);
        EquipmentInstanceData AddEquipment(string itemId, ItemRarity rarity, bool autoEquipIfEmpty = false);
        bool Equip(string instanceId);
        bool Unequip(EquipmentSlot slot);
        bool IsEquipped(string instanceId);
        int GetUpgradeGoldCost(EquipmentInstanceData item);
        int GetUpgradeDesignCost(EquipmentInstanceData item);
        bool CanUpgrade(string instanceId);
        bool TryUpgrade(string instanceId);
        bool CanLevelDown(string instanceId);
        bool TryLevelDown(string instanceId, out int refundedGold, out int refundedDesigns);
        bool CanMerge(string primaryInstanceId, string fodderAId, string fodderBId);
        bool TryMerge(string primaryInstanceId, string fodderAId, string fodderBId, out int refundedGold, out int refundedDesigns);
        int MergeAllLowTiers(out int totalRefundedGold, out int totalRefundedDesigns);
        float ComputeItemStatValue(EquipmentInstanceData item);
        void GetSortedInventory(List<EquipmentInstanceData> output, EquipmentSortMode sortMode);
        int EquipBestAll();
        void BeginBatch();
        void EndBatch();
    }

    public interface IPatrolService : IRedDotProvider
    {
        int QuickPatrolEnergyCost { get; }
        int QuickPatrolDailyEnergyLimit { get; }
        int QuickPatrolDailyAdLimit { get; }
        int QuickPatrolEnergyRemainingToday { get; }
        int QuickPatrolAdRemainingToday { get; }
        long GetCappedPatrolElapsedSeconds();
        RewardBundle PreviewIdlePatrolRewards();
        RewardBundle ClaimIdlePatrol();
        RewardBundle PreviewQuickPatrolRewards();
        bool TryClaimQuickPatrolWithEnergy(out RewardBundle rewards);
        void ClaimQuickPatrolWithAd(Action<RewardBundle> onComplete);
    }

    public interface IChapterService : IRedDotProvider
    {
        int ChapterCount { get; }
        int HighestUnlockedChapter { get; }
        int SelectedChapterIndex { get; }
        ChapterConfigSO GetChapter(int chapterIndex);
        ChapterConfigSO GetSelectedChapter();
        void SelectChapter(int chapterIndex);
        bool IsMilestoneUnlocked(int chapterIndex, int milestoneIdx);
        bool IsMilestoneClaimed(int chapterIndex, int milestoneIdx);
        bool TryClaimMilestone(int chapterIndex, int milestoneIdx, out RewardBundle rewards);
        bool TryStartSelectedChapter();
        bool TryStartUnlimitedMode();
        bool TryStartDailyChallenge(int mutatorId);
        bool TryStartEndersEcho();
        RewardBundle RecordRunResult(int chapterIndex, float survivalSeconds, int kills, bool victory);
    }

    public interface IMissionService : IRedDotProvider
    {
        int DailyActivityPoints { get; }
        int WeeklyActivityPoints { get; }
        void ReportProgress(MissionType type, int delta = 1);
        int GetMissionProgress(string missionId);
        bool IsMissionClaimed(string missionId);
        bool CanClaimMission(string missionId);
        bool TryClaimMission(string missionId, out RewardBundle rewards);
        bool IsActivityChestClaimed(bool isWeekly, int thresholdPoints);
        bool CanClaimActivityChest(bool isWeekly, int thresholdPoints);
        bool TryClaimActivityChest(bool isWeekly, int thresholdPoints, out RewardBundle rewards);
    }

    public interface ITalentService : IStatProvider, IRedDotProvider
    {
        int GetTalentLevel(string talentId);
        int GetUpgradeGoldCost(TalentConfigSO config);
        bool CanUpgradeTalent(string talentId, out string lockReason);
        bool TryUpgradeTalent(string talentId);
    }

    public interface IMailAndLoginService : IRedDotProvider
    {
        IReadOnlyList<MailMessageData> Inbox { get; }
        int UnclaimedMailCount { get; }
        int LoginDaysClaimed { get; }
        bool CanClaimTodayLogin { get; }
        bool TryClaimMail(string mailId, out RewardBundle rewards);
        RewardBundle ClaimAllMail();
        bool TryClaimDailyLogin(out RewardBundle rewards);
        RewardBundle PreviewLoginDayReward(int dayIndex1Based);
    }

    public interface ISettingsAndCodesService
    {
        SettingsSave Settings { get; }
        void SetBgmVolume(float volume);
        void SetSfxVolume(float volume);
        void SetHapticsEnabled(bool enabled);
        void SetShowVirtualJoystick(bool visible);
        void SetReducedVfx(bool reduced);
        void ApplyAudioSettings();
        string CopyPlayerIdToClipboard();
        bool TryRedeemGiftCode(string rawCode, out RewardBundle rewards, out string message);
    }

    public interface IChestGachaService : IRedDotProvider
    {
        int EdfPullsUntilExcellent { get; }
        int SGradePullsUntilExcellent { get; }
        int SGradePullsUntilSGrade { get; }
        int PetPullsUntilExcellent { get; }
        int TechPullsUntilExcellent { get; }
        int SurvivorPullsUntilGuaranteed { get; }
        bool CanWatchFreeArmyAdToday { get; }
        bool CanWatchFreePetAdToday { get; }
        ChestConfigSO GetChestConfig(ChestType type);
        bool TryOpenChest(ChestType type, int count, out RewardBundle rewards, out string failReason);
        void OpenFreeArmyChestWithAd(Action<RewardBundle> onComplete);
        void OpenFreePetChestWithAd(Action<RewardBundle> onComplete);
    }

    public interface IDailyShopService
    {
        IReadOnlyList<DailyShopSlotState> Offers { get; }
        bool CanRefreshWithAdToday { get; }
        void EnsureOffersGenerated();
        bool TryBuyOffer(int offerIndex, out RewardBundle rewards, out string failReason);
        void RefreshWithAd(Action onRefreshed);
    }

    public interface IGemAndAdStoreService
    {
        void PurchaseGemPack(string productId, string displayName, string priceLabel, int baseGems, Action<RewardBundle> onComplete);
        void PurchaseStarterBundle(Action<RewardBundle> onComplete);
        int GetAdRewardRemaining(string placementId, int dailyCap);
        void WatchAdForReward(string placementId, CurrencyType currency, int amount, int dailyCap, Action<RewardBundle> onComplete);
    }

    public interface IRedDotRegistry
    {
        void Register(IRedDotProvider provider);
        void Unregister(IRedDotProvider provider);
        bool HasRedDot(RedDotCategory category);
        void RefreshAll();
    }

    public interface IPetService : IStatProvider, IRedDotProvider
    {
        IReadOnlyList<FutureModuleItemSave> OwnedPets { get; }
        FutureModuleItemSave GetEquippedPet();
        FutureModuleItemSave GetPetByInstanceId(string instanceId);
        PetDefinitionSO GetDefinition(string petId);
        FutureModuleItemSave AddPet(string petId, ItemRarity rarity, bool autoEquipIfEmpty = true);
        bool EquipPet(string instanceId);
        bool IsEquipped(string instanceId);
        int GetUpgradeGoldCost(FutureModuleItemSave pet);
        int GetUpgradeCookieCost(FutureModuleItemSave pet);
        bool CanUpgradePet(string instanceId);
        bool TryUpgradePet(string instanceId);
        bool CanLevelDownPet(string instanceId);
        bool TryLevelDownPet(string instanceId, out int refundedGold, out int refundedCookies);
        bool CanMergePet(string primaryId, string fodderAId, string fodderBId);
        bool TryMergePet(string primaryId, string fodderAId, string fodderBId, out int refundedGold, out int refundedCookies);
        int MergeAllPets(out int totalRefundedGold, out int totalRefundedCookies);
        float ComputePetAtk(FutureModuleItemSave pet);
        float ComputePetHp(FutureModuleItemSave pet);
        void BeginBatch();
        void EndBatch();
    }

    public interface ITechPartService : IStatProvider, IRedDotProvider
    {
        IReadOnlyList<FutureModuleItemSave> OwnedParts { get; }
        FutureModuleItemSave GetSlottedPart(bool isAttackSlot, int slotIndex);
        FutureModuleItemSave GetPartByInstanceId(string instanceId);
        TechPartDefinitionSO GetDefinition(string partId);
        FutureModuleItemSave AddTechPart(string partId, ItemRarity rarity, bool autoEquipIfSlotFree = true);
        bool EquipTechPart(string instanceId);
        bool UnequipTechPart(bool isAttackSlot, int slotIndex);
        bool IsSlotted(string instanceId);
        bool TryMergeTechPart(string primaryId, string fodderAId, string fodderBId);
        int MergeAllTechParts();
        float ComputePartStat(FutureModuleItemSave part);
        float ComputePartResonanceMagnitude(FutureModuleItemSave part);
        void BeginBatch();
        void EndBatch();
    }

    public interface ISurvivorService : IStatProvider, IRedDotProvider
    {
        string SelectedSurvivorId { get; }
        SurvivorDefinitionSO GetDefinition(string survivorId);
        SurvivorSaveEntry GetSaveEntry(string survivorId);
        IReadOnlyList<SurvivorDefinitionSO> AllDefinitions { get; }
        void AddSurvivorShards(string survivorId, int shards);
        bool CanUnlock(string survivorId);
        bool TryUnlockSurvivor(string survivorId);
        bool SelectSurvivor(string survivorId);
        int GetUpgradeGoldCost(string survivorId);
        int GetUpgradeEssenceCost(string survivorId);
        bool CanUpgradeLevel(string survivorId);
        bool TryUpgradeLevel(string survivorId);
        int GetStarUpShardCost(string survivorId);
        bool CanStarUp(string survivorId);
        bool TryStarUp(string survivorId);
        float ComputeSurvivorAtk(string survivorId);
        float ComputeSurvivorHp(string survivorId);
        void BeginBatch();
        void EndBatch();
    }

    /// <summary>
    /// Persistent service locator populated by AppBootstrap (DontDestroyOnLoad).
    /// All scene-scoped MainMenu UI views resolve services here rather than Inspector links to AppBootstrap.
    /// </summary>
    public static class MetaServices
    {
        public static MetaGameDatabaseSO Database { get; set; }
        public static ISaveService Save { get; set; }
        public static ITimeEnergyService TimeEnergy { get; set; }
        public static IAdService Ads { get; set; }
        public static IIAPService IAP { get; set; }
        public static IStatAggregator Stats { get; set; }
        public static IEquipmentService Equipment { get; set; }
        public static IPetService Pets { get; set; }
        public static ITechPartService TechParts { get; set; }
        public static ISurvivorService Survivors { get; set; }
        public static IPatrolService Patrol { get; set; }
        public static IChapterService Chapters { get; set; }
        public static IMissionService Missions { get; set; }
        public static ITalentService Talents { get; set; }
        public static IMailAndLoginService MailLogin { get; set; }
        public static ISettingsAndCodesService Settings { get; set; }
        public static IChestGachaService Chests { get; set; }
        public static IDailyShopService DailyShop { get; set; }
        public static IGemAndAdStoreService GemStore { get; set; }
        public static IRedDotRegistry RedDots { get; set; }
        public static ActiveRunPayload ActiveRun { get; set; }

        public static bool IsBootstrapped => Save != null && Save.IsLoaded;
    }

    /// <summary>
    /// Persistent Meta Event Bus.
    /// IMPORTANT: Never wipe listeners globally (no ClearAllListeners) so DontDestroyOnLoad services survive scene reloads.
    /// Every scene-scoped UI script MUST unsubscribe only its own handlers in OnDisable/OnDestroy.
    /// </summary>
    public static class MetaEvents
    {
        public static event Action<CurrencyType, int> OnCurrencyChanged;
        public static event Action OnInventoryChanged;
        public static event Action<PlayerMetaStats> OnStatsRecalculated;
        public static event Action OnRedDotsUpdated;
        public static event Action<string> OnToastRequested;
        public static event Action<RewardBundle> OnRewardPopupRequested;
        public static event Action OnProfileChanged;
        public static event Action OnSettingsChanged;
        public static event Action<int> OnNavigateTabRequested;
        public static event Action<string, float, Action, Action<string>> OnSimulatedAdRequested;
        public static event Action<string, string, string, Action, Action<string>> OnSimulatedIapRequested;
        public static event Action<string, Action> OnSceneLoadRequested;
        public static event Action<RewardBundle, long> OnOfflinePatrolWelcomeRequested;

        public static bool HasSimulatedAdListeners => OnSimulatedAdRequested != null;
        public static bool HasSimulatedIapListeners => OnSimulatedIapRequested != null;
        public static bool HasSceneLoadListeners => OnSceneLoadRequested != null;
        public static bool HasOfflinePatrolWelcomeListeners => OnOfflinePatrolWelcomeRequested != null;

        public static void RaiseCurrencyChanged(CurrencyType type, int newAmount) => OnCurrencyChanged?.Invoke(type, newAmount);
        public static void RaiseInventoryChanged() => OnInventoryChanged?.Invoke();
        public static void RaiseStatsRecalculated(PlayerMetaStats stats) => OnStatsRecalculated?.Invoke(stats);
        public static void RaiseRedDotsUpdated() => OnRedDotsUpdated?.Invoke();
        public static void RaiseToastRequested(string message) => OnToastRequested?.Invoke(message);
        public static void RaiseRewardPopupRequested(RewardBundle bundle) => OnRewardPopupRequested?.Invoke(bundle);
        public static void RaiseProfileChanged() => OnProfileChanged?.Invoke();
        public static void RaiseSettingsChanged() => OnSettingsChanged?.Invoke();
        public static void RaiseNavigateTabRequested(int tabIndex) => OnNavigateTabRequested?.Invoke(tabIndex);
        public static void RaiseSimulatedAdRequested(string placementId, float durationSeconds, Action onComplete, Action<string> onFail)
            => OnSimulatedAdRequested?.Invoke(placementId, durationSeconds, onComplete, onFail);
        public static void RaiseSimulatedIapRequested(string productId, string title, string priceLabel, Action onConfirm, Action<string> onCancel)
            => OnSimulatedIapRequested?.Invoke(productId, title, priceLabel, onConfirm, onCancel);
        public static void RaiseSceneLoadRequested(string sceneName, Action onBeforeLoad = null)
            => OnSceneLoadRequested?.Invoke(sceneName, onBeforeLoad);
        public static void RaiseOfflinePatrolWelcomeRequested(RewardBundle previewBundle, long elapsedSeconds)
            => OnOfflinePatrolWelcomeRequested?.Invoke(previewBundle, elapsedSeconds);
    }
}
