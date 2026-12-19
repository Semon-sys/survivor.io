using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Battle
{
    /// <summary>
    /// Handles Idle Patrol (up to 24h accumulation) and Quick Patrol (instant 300-minute yield via Energy or Ad).
    /// </summary>
    public sealed class PatrolSystem : MonoBehaviour, IPatrolService
    {
        public const long MaxPatrolSeconds = 86400L;            // 24 hours
        public const long RedDotThresholdSeconds = 1800L;       // 30 minutes
        public const long MinClaimableSeconds = 60L;            // 1 minute minimum to claim idle patrol
        public const long QuickPatrolDurationSeconds = 18000L;  // 300 minutes (5 hours)
        public const long SecondsPerEquipmentDrop = 14400L;     // 1 gear piece per 4 hours

        private const int QuickPatrolCostEnergy = 15;
        private const int DailyEnergyLimit = 3;
        private const int DailyAdLimit = 1;
        private const string QuickPatrolAdPlacement = "quick_patrol";

        private readonly List<EquipmentItemSO> _normalPoolCache = new List<EquipmentItemSO>(16);
        private bool _isRegistered;

        public RedDotCategory Category => RedDotCategory.Patrol;
        public int QuickPatrolEnergyCost => QuickPatrolCostEnergy;
        public int QuickPatrolDailyEnergyLimit => DailyEnergyLimit;
        public int QuickPatrolDailyAdLimit => DailyAdLimit;

        public int QuickPatrolEnergyRemainingToday
        {
            get
            {
                SaveData data = GetSaveData();
                if (data == null || data.energyPatrol == null)
                {
                    return 0;
                }

                return Mathf.Max(0, DailyEnergyLimit - data.energyPatrol.quickPatrolEnergyUsedToday);
            }
        }

        public int QuickPatrolAdRemainingToday
        {
            get
            {
                SaveData data = GetSaveData();
                if (data == null || data.energyPatrol == null)
                {
                    return 0;
                }

                return Mathf.Max(0, DailyAdLimit - data.energyPatrol.quickPatrolAdUsedToday);
            }
        }

        private void Awake()
        {
            if (MetaServices.Patrol == null || ReferenceEquals(MetaServices.Patrol, this))
            {
                MetaServices.Patrol = this;
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (_isRegistered)
            {
                MetaServices.RedDots?.Unregister(this);
                _isRegistered = false;
            }

            if (ReferenceEquals(MetaServices.Patrol, this))
            {
                MetaServices.Patrol = null;
            }
        }

        /// <summary>
        /// Idempotent startup registration invoked by AppBootstrap after core services are ready.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Patrol == null || ReferenceEquals(MetaServices.Patrol, this))
            {
                MetaServices.Patrol = this;
            }

            if (!ReferenceEquals(MetaServices.Patrol, this))
            {
                return;
            }

            if (!_isRegistered && MetaServices.RedDots != null)
            {
                MetaServices.RedDots.Register(this);
                _isRegistered = true;
            }
        }

        public long GetCappedPatrolElapsedSeconds()
        {
            if (MetaServices.TimeEnergy != null)
            {
                long elapsed = MetaServices.TimeEnergy.PatrolElapsedSeconds;
                if (elapsed < 0L)
                {
                    return 0L;
                }

                return elapsed > MaxPatrolSeconds ? MaxPatrolSeconds : elapsed;
            }

            SaveData data = GetSaveData();
            if (data == null || data.energyPatrol == null || data.energyPatrol.patrolStartUtc <= 0L)
            {
                return 0L;
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long raw = now - data.energyPatrol.patrolStartUtc;
            if (raw < 0L)
            {
                return 0L;
            }

            return raw > MaxPatrolSeconds ? MaxPatrolSeconds : raw;
        }

        public RewardBundle PreviewIdlePatrolRewards()
        {
            long elapsed = GetCappedPatrolElapsedSeconds();
            return BuildPatrolRewards(elapsed, "Patrol Rewards", deterministicPreview: true);
        }

        public RewardBundle ClaimIdlePatrol()
        {
            SaveData data = GetSaveData();
            if (data == null || data.energyPatrol == null)
            {
                return new RewardBundle { sourceTitle = "Patrol Rewards" };
            }

            MetaServices.TimeEnergy?.CheckDailyReset();

            long elapsed = GetCappedPatrolElapsedSeconds();
            if (elapsed < MinClaimableSeconds)
            {
                MetaEvents.RaiseToastRequested("Patrol loot is still accumulating...");
                return new RewardBundle { sourceTitle = "Patrol Rewards" };
            }

            RewardBundle bundle = BuildPatrolRewards(elapsed, "Patrol Rewards", deterministicPreview: false);
            data.energyPatrol.patrolStartUtc = GetCurrentUtcSeconds();

            MetaServices.Save.GrantRewardBundle(bundle, true);
            return bundle;
        }

        public RewardBundle PreviewQuickPatrolRewards()
        {
            return BuildPatrolRewards(QuickPatrolDurationSeconds, "Quick Patrol (5h)", deterministicPreview: true);
        }

        public bool TryClaimQuickPatrolWithEnergy(out RewardBundle rewards)
        {
            rewards = null;
            SaveData data = GetSaveData();
            if (data == null || data.energyPatrol == null)
            {
                return false;
            }

            MetaServices.TimeEnergy?.CheckDailyReset();

            if (QuickPatrolEnergyRemainingToday <= 0)
            {
                MetaEvents.RaiseToastRequested("Quick Patrol Energy limit reached for today!");
                return false;
            }

            if (MetaServices.TimeEnergy == null || !MetaServices.TimeEnergy.TrySpendEnergy(QuickPatrolCostEnergy))
            {
                MetaEvents.RaiseToastRequested("Not enough Energy!");
                return false;
            }

            rewards = BuildPatrolRewards(QuickPatrolDurationSeconds, "Quick Patrol Rewards", deterministicPreview: false);
            data.energyPatrol.quickPatrolEnergyUsedToday++;

            MetaServices.Missions?.ReportProgress(MissionType.DoQuickPatrol, 1);
            MetaServices.Save.GrantRewardBundle(rewards, true);
            return true;
        }

        public void ClaimQuickPatrolWithAd(Action<RewardBundle> onComplete)
        {
            SaveData data = GetSaveData();
            if (data == null || data.energyPatrol == null)
            {
                onComplete?.Invoke(null);
                return;
            }

            MetaServices.TimeEnergy?.CheckDailyReset();

            if (QuickPatrolAdRemainingToday <= 0)
            {
                MetaEvents.RaiseToastRequested("Quick Patrol Ad already claimed today!");
                onComplete?.Invoke(null);
                return;
            }

            if (MetaServices.Ads == null)
            {
                MetaEvents.RaiseToastRequested("Ad service unavailable.");
                onComplete?.Invoke(null);
                return;
            }

            MetaServices.Ads.ShowRewardedAd(
                QuickPatrolAdPlacement,
                () =>
                {
                    SaveData latest = GetSaveData();
                    if (latest == null || latest.energyPatrol == null || QuickPatrolAdRemainingToday <= 0)
                    {
                        onComplete?.Invoke(null);
                        return;
                    }

                    latest.energyPatrol.quickPatrolAdUsedToday++;
                    RewardBundle rewards = BuildPatrolRewards(QuickPatrolDurationSeconds, "Quick Patrol (Ad) Rewards", deterministicPreview: false);

                    MetaServices.Missions?.ReportProgress(MissionType.DoQuickPatrol, 1);
                    MetaServices.Save.GrantRewardBundle(rewards, true);
                    onComplete?.Invoke(rewards);
                },
                failReason =>
                {
                    if (!string.IsNullOrEmpty(failReason))
                    {
                        MetaEvents.RaiseToastRequested(failReason);
                    }

                    onComplete?.Invoke(null);
                });
        }

        public bool HasRedDot()
        {
            SaveData data = GetSaveData();
            if (data == null || data.energyPatrol == null)
            {
                return false;
            }

            return GetCappedPatrolElapsedSeconds() >= RedDotThresholdSeconds || QuickPatrolAdRemainingToday > 0;
        }

        private RewardBundle BuildPatrolRewards(long durationSeconds, string title, bool deterministicPreview)
        {
            RewardBundle bundle = new RewardBundle { sourceTitle = title };
            if (durationSeconds <= 0L)
            {
                return bundle;
            }

            SaveData data = GetSaveData();
            int highestChapter = data != null && data.profile != null
                ? Mathf.Max(1, data.profile.highestChapterUnlocked)
                : 1;

            ChapterConfigSO chapter = MetaServices.Database != null
                ? MetaServices.Database.FindChapter(highestChapter)
                : null;

            float goldPerHour = chapter != null && chapter.patrolGoldPerHour > 0
                ? chapter.patrolGoldPerHour
                : 180f + (highestChapter - 1) * 90f;

            float xpPerHour = chapter != null && chapter.patrolXpPerHour > 0
                ? chapter.patrolXpPerHour
                : 25f + (highestChapter - 1) * 10f;

            float patrolYieldBonus = MetaServices.Stats != null
                ? Mathf.Max(0f, MetaServices.Stats.CurrentStats.patrolYieldBonusPct)
                : 0f;
            float yieldMultiplier = 1f + patrolYieldBonus;

            float hours = durationSeconds / 3600f;
            int gold = Mathf.FloorToInt(goldPerHour * hours * yieldMultiplier);
            if (durationSeconds >= MinClaimableSeconds && gold < 1)
            {
                gold = 1;
            }

            int accountXp = Mathf.FloorToInt(xpPerHour * hours * yieldMultiplier);
            if (durationSeconds >= MinClaimableSeconds && accountXp < 1)
            {
                accountXp = 1;
            }

            bundle.accountXp = accountXp;
            bundle.AddCurrency(CurrencyType.Gold, gold);

            // P2-12 Economy: Steady Pet Cookie & Energy Essence yields from Idle & Quick Patrol.
            int petCookies = Mathf.FloorToInt(hours * (1.2f + highestChapter * 0.45f) * yieldMultiplier);
            if (durationSeconds >= RedDotThresholdSeconds && petCookies < 1)
            {
                petCookies = 1;
            }
            if (petCookies > 0)
            {
                bundle.AddCurrency(CurrencyType.PetCookie, petCookies);
            }

            int energyEssence = Mathf.FloorToInt(hours * (1.4f + highestChapter * 0.5f) * yieldMultiplier);
            if (durationSeconds >= RedDotThresholdSeconds && energyEssence < 1)
            {
                energyEssence = 1;
            }
            if (energyEssence > 0)
            {
                bundle.AddCurrency(CurrencyType.EnergyEssence, energyEssence);
            }

            // Slot designs scale with elapsed time, chapter progression, and patrol yield bonus.
            int totalDesigns = Mathf.FloorToInt((durationSeconds / 1800f) * (0.75f + highestChapter * 0.25f) * yieldMultiplier);
            if (totalDesigns > 0)
            {
                int bucketCount = Mathf.Min(totalDesigns, 3);
                int basePerBucket = totalDesigns / bucketCount;
                int remainder = totalDesigns % bucketCount;

                for (int i = 0; i < bucketCount; i++)
                {
                    int amount = basePerBucket + (i < remainder ? 1 : 0);
                    EquipmentSlot slot = deterministicPreview
                        ? (EquipmentSlot)((highestChapter + i) % MetaSlotUtility.EquipmentSlotCount)
                        : (EquipmentSlot)UnityEngine.Random.Range(0, MetaSlotUtility.EquipmentSlotCount);

                    bundle.AddCurrency(MetaSlotUtility.GetDesignCurrency(slot), amount);
                }
            }

            // Common/Good equipment drops: 1 per 4h (so Quick Patrol 5h always grants at least 1 piece).
            int equipmentDrops = (int)(durationSeconds / SecondsPerEquipmentDrop);
            if (equipmentDrops > 6)
            {
                equipmentDrops = 6;
            }

            if (equipmentDrops > 0)
            {
                RefreshNormalEquipmentPool();
                if (_normalPoolCache.Count > 0)
                {
                    float goodChance = Mathf.Clamp(0.20f + (highestChapter - 1) * 0.04f, 0.20f, 0.45f);
                    for (int i = 0; i < equipmentDrops; i++)
                    {
                        EquipmentItemSO itemDef = deterministicPreview
                            ? _normalPoolCache[(highestChapter + i) % _normalPoolCache.Count]
                            : _normalPoolCache[UnityEngine.Random.Range(0, _normalPoolCache.Count)];

                        ItemRarity rarity = deterministicPreview
                            ? (i == 0 && highestChapter >= 4 ? ItemRarity.Good : ItemRarity.Common)
                            : (UnityEngine.Random.value < goodChance ? ItemRarity.Good : ItemRarity.Common);

                        bundle.AddEquipment(itemDef.itemId, rarity);
                    }
                }
            }

            return bundle;
        }

        private void RefreshNormalEquipmentPool()
        {
            _normalPoolCache.Clear();
            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.equipmentItems == null)
            {
                return;
            }

            for (int i = 0; i < db.equipmentItems.Length; i++)
            {
                EquipmentItemSO item = db.equipmentItems[i];
                if (item != null && !string.IsNullOrEmpty(item.itemId) && item.grade == ItemGrade.Normal)
                {
                    _normalPoolCache.Add(item);
                }
            }

            // Fallback if database only contains non-normal items.
            if (_normalPoolCache.Count == 0)
            {
                for (int i = 0; i < db.equipmentItems.Length; i++)
                {
                    EquipmentItemSO item = db.equipmentItems[i];
                    if (item != null && !string.IsNullOrEmpty(item.itemId))
                    {
                        _normalPoolCache.Add(item);
                    }
                }
            }
        }

        private static SaveData GetSaveData()
        {
            return MetaServices.Save != null && MetaServices.Save.IsLoaded ? MetaServices.Save.Data : null;
        }

        private static long GetCurrentUtcSeconds()
        {
            return MetaServices.TimeEnergy != null
                ? MetaServices.TimeEnergy.CurrentUtcSeconds
                : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }
    }
}
