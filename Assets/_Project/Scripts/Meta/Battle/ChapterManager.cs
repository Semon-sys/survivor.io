using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SurvivorIO.Meta.Battle
{
    /// <summary>
    /// Manages chapter selection, 5m/10m/15m survival milestone chests, launching MainGame,
    /// and recording post-run results & rewards.
    /// </summary>
    public sealed class ChapterManager : MonoBehaviour, IChapterService
    {
        public const string MainGameSceneName = "MainGame";
        private const float FullChapterDurationSeconds = 900f; // 15 minutes

        private readonly List<EquipmentItemSO> _normalDropPool = new List<EquipmentItemSO>(16);

        public int ChapterCount
        {
            get
            {
                MetaGameDatabaseSO db = MetaServices.Database;
                return db != null && db.chapterConfigs != null ? db.chapterConfigs.Length : 0;
            }
        }

        public int HighestUnlockedChapter
        {
            get
            {
                int maxChapters = Mathf.Max(1, ChapterCount);
                SaveData data = GetSaveData();
                int unlocked = data != null && data.profile != null ? data.profile.highestChapterUnlocked : 1;
                return Mathf.Clamp(unlocked, 1, maxChapters);
            }
        }

        public int SelectedChapterIndex
        {
            get
            {
                int highest = HighestUnlockedChapter;
                SaveData data = GetSaveData();
                int selected = data != null && data.profile != null ? data.profile.selectedChapterIndex : 1;
                return Mathf.Clamp(selected, 1, highest);
            }
        }

        private void Awake()
        {
            if (MetaServices.Chapters == null || ReferenceEquals(MetaServices.Chapters, this))
            {
                MetaServices.Chapters = this;
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.Chapters, this))
            {
                MetaServices.Chapters = null;
            }
        }

        /// <summary>
        /// Idempotent startup registration invoked by AppBootstrap after core services are ready.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Chapters == null || ReferenceEquals(MetaServices.Chapters, this))
            {
                MetaServices.Chapters = this;
            }

            if (!ReferenceEquals(MetaServices.Chapters, this))
            {
                return;
            }

            SaveData data = GetSaveData();
            if (data != null && data.profile != null)
            {
                int maxChapters = Mathf.Max(1, ChapterCount);
                data.profile.highestChapterUnlocked = Mathf.Clamp(data.profile.highestChapterUnlocked, 1, maxChapters);
                data.profile.selectedChapterIndex = Mathf.Clamp(data.profile.selectedChapterIndex, 1, data.profile.highestChapterUnlocked);
            }
        }

        public ChapterConfigSO GetChapter(int chapterIndex)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null)
            {
                return null;
            }

            return db.FindChapter(Mathf.Max(1, chapterIndex));
        }

        public ChapterConfigSO GetSelectedChapter()
        {
            return GetChapter(SelectedChapterIndex);
        }

        public void SelectChapter(int chapterIndex)
        {
            SaveData data = GetSaveData();
            if (data == null || data.profile == null)
            {
                return;
            }

            int highest = HighestUnlockedChapter;
            int maxChapters = Mathf.Max(1, ChapterCount);
            if (chapterIndex > highest && chapterIndex <= maxChapters)
            {
                MetaEvents.RaiseToastRequested($"Clear Chapter {highest} to unlock Chapter {chapterIndex}!");
            }

            int clamped = Mathf.Clamp(chapterIndex, 1, highest);
            if (data.profile.selectedChapterIndex == clamped)
            {
                return;
            }

            data.profile.selectedChapterIndex = clamped;
            MetaServices.Save.MarkDirty(false);
            MetaEvents.RaiseProfileChanged();
        }

        public ChapterBestRecord GetChapterRecord(int chapterIndex)
        {
            SaveData data = GetSaveData();
            if (data == null || data.profile == null || data.profile.chapterRecords == null)
            {
                return new ChapterBestRecord { chapterIndex = chapterIndex, bestSurvivalSeconds = 0f, cleared = false };
            }

            List<ChapterBestRecord> records = data.profile.chapterRecords;
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i].chapterIndex == chapterIndex)
                {
                    return records[i];
                }
            }

            return new ChapterBestRecord { chapterIndex = chapterIndex, bestSurvivalSeconds = 0f, cleared = false };
        }

        public bool IsMilestoneUnlocked(int chapterIndex, int milestoneIdx)
        {
            ChapterConfigSO chapter = GetChapter(chapterIndex);
            if (chapter == null || chapter.milestoneMinutes == null || milestoneIdx < 0 || milestoneIdx >= chapter.milestoneMinutes.Length)
            {
                return false;
            }

            ChapterBestRecord record = GetChapterRecord(chapterIndex);
            if (record.cleared)
            {
                return true;
            }

            float requiredSeconds = chapter.milestoneMinutes[milestoneIdx] * 60f;
            return record.bestSurvivalSeconds >= requiredSeconds;
        }

        public bool IsMilestoneClaimed(int chapterIndex, int milestoneIdx)
        {
            SaveData data = GetSaveData();
            if (data == null || data.profile == null || data.profile.claimedChapterMilestones == null)
            {
                return false;
            }

            string key = BuildMilestoneKey(chapterIndex, milestoneIdx);
            return data.profile.claimedChapterMilestones.Contains(key);
        }

        public bool TryClaimMilestone(int chapterIndex, int milestoneIdx, out RewardBundle rewards)
        {
            rewards = null;
            SaveData data = GetSaveData();
            if (data == null || data.profile == null)
            {
                return false;
            }

            if (IsMilestoneClaimed(chapterIndex, milestoneIdx))
            {
                return false;
            }

            if (!IsMilestoneUnlocked(chapterIndex, milestoneIdx))
            {
                ChapterConfigSO lockedCh = GetChapter(chapterIndex);
                float reqMin = lockedCh != null && lockedCh.milestoneMinutes != null && milestoneIdx >= 0 && milestoneIdx < lockedCh.milestoneMinutes.Length
                    ? lockedCh.milestoneMinutes[milestoneIdx]
                    : (milestoneIdx + 1) * 5f;
                MetaEvents.RaiseToastRequested($"Survive {reqMin:0} minutes in Chapter {chapterIndex} to unlock!");
                return false;
            }

            ChapterConfigSO chapter = GetChapter(chapterIndex);
            if (chapter == null)
            {
                return false;
            }

            float minutes = chapter.milestoneMinutes != null && milestoneIdx < chapter.milestoneMinutes.Length
                ? chapter.milestoneMinutes[milestoneIdx]
                : (milestoneIdx + 1) * 5f;

            int gems = chapter.milestoneGemRewards != null && milestoneIdx < chapter.milestoneGemRewards.Length
                ? chapter.milestoneGemRewards[milestoneIdx]
                : (milestoneIdx + 1) * 50;

            int gold = chapter.milestoneGoldRewards != null && milestoneIdx < chapter.milestoneGoldRewards.Length
                ? chapter.milestoneGoldRewards[milestoneIdx]
                : (milestoneIdx + 1) * 300;

            rewards = new RewardBundle
            {
                sourceTitle = $"Chapter {chapterIndex} ({minutes:0}m Chest)"
            };
            rewards.AddCurrency(CurrencyType.Gems, gems);
            rewards.AddCurrency(CurrencyType.Gold, gold);

            if (data.profile.claimedChapterMilestones == null)
            {
                data.profile.claimedChapterMilestones = new List<string>();
            }

            data.profile.claimedChapterMilestones.Add(BuildMilestoneKey(chapterIndex, milestoneIdx));

            MetaServices.Save.GrantRewardBundle(rewards, true);
            MetaServices.Save.MarkDirty(true);
            MetaEvents.RaiseProfileChanged();
            MetaServices.RedDots?.RefreshAll();
            return true;
        }

        public bool TryStartSelectedChapter()
        {
            SaveData data = GetSaveData();
            if (data == null || data.profile == null)
            {
                MetaEvents.RaiseToastRequested("Save data not ready.");
                return false;
            }

            ChapterConfigSO chapter = GetSelectedChapter();
            if (chapter == null)
            {
                MetaEvents.RaiseToastRequested("Chapter data missing.");
                return false;
            }

            if (chapter.chapterIndex > HighestUnlockedChapter)
            {
                MetaEvents.RaiseToastRequested($"Chapter {chapter.chapterIndex} is locked!");
                return false;
            }

            int energyCost = Mathf.Max(0, chapter.energyCost);
            if (energyCost > 0)
            {
                if (MetaServices.TimeEnergy == null || !MetaServices.TimeEnergy.TrySpendEnergy(energyCost))
                {
                    MetaEvents.RaiseToastRequested("Not enough Energy!");
                    return false;
                }
            }

            // Ensure aggregated stats reflect all equipped gear and unlocked talents before combat launch.
            MetaServices.Stats?.Recalculate();
            PlayerMetaStats statsSnapshot = MetaServices.Stats != null
                ? MetaServices.Stats.CurrentStats
                : PlayerMetaStats.CreateDefault();

            string equippedWeaponName = ResolveEquippedWeaponName();
            string selectedSurvivorId = MetaServices.Survivors != null && !string.IsNullOrEmpty(MetaServices.Survivors.SelectedSurvivorId)
                ? MetaServices.Survivors.SelectedSurvivorId
                : (!string.IsNullOrEmpty(statsSnapshot.activeSurvivorId) ? statsSnapshot.activeSurvivorId : "surv_common");
            FutureModuleItemSave equippedPet = MetaServices.Pets != null ? MetaServices.Pets.GetEquippedPet() : null;

            float powerScore = statsSnapshot.TotalAtk + statsSnapshot.TotalHp * 0.35f;

            MetaServices.ActiveRun = new ActiveRunPayload
            {
                launchedFromMeta = true,
                chapterIndex = chapter.chapterIndex,
                chapterName = string.IsNullOrEmpty(chapter.chapterName) ? $"Chapter {chapter.chapterIndex}" : chapter.chapterName,
                enemyHpMultiplier = Mathf.Max(0.1f, chapter.difficultyHpMult),
                enemySpeedMultiplier = Mathf.Max(0.1f, chapter.difficultySpeedMult),
                rewardMultiplier = Mathf.Max(0.1f, chapter.rewardMultiplier),
                metaStats = statsSnapshot,
                equippedWeaponName = equippedWeaponName,
                selectedSurvivorId = selectedSurvivorId,
                equippedPetId = equippedPet != null ? equippedPet.itemId : statsSnapshot.activePetId,
                equippedPetRarity = equippedPet != null ? equippedPet.rarity : ItemRarity.Common,
                equippedPetLevel = equippedPet != null ? Mathf.Max(1, equippedPet.level) : 1,
                equippedPetStars = equippedPet != null ? Mathf.Max(0, equippedPet.stars) : 0,
                isUnlimitedMode = false,
                playerPowerScore = powerScore
            };

            MetaServices.Missions?.ReportProgress(MissionType.PlayBattle, 1);

            Time.timeScale = 1f;
            MetaServices.Save.SaveNow();
            SceneManager.LoadScene(MainGameSceneName);
            return true;
        }

        public bool TryStartUnlimitedMode()
        {
            SaveData data = GetSaveData();
            if (data == null || data.profile == null)
            {
                MetaEvents.RaiseToastRequested("Save data not ready.");
                return false;
            }

            // Free 0-Energy endless build & DPS tester!
            MetaServices.Stats?.Recalculate();
            PlayerMetaStats statsSnapshot = MetaServices.Stats != null
                ? MetaServices.Stats.CurrentStats
                : PlayerMetaStats.CreateDefault();

            string equippedWeaponName = ResolveEquippedWeaponName();
            string selectedSurvivorId = MetaServices.Survivors != null && !string.IsNullOrEmpty(MetaServices.Survivors.SelectedSurvivorId)
                ? MetaServices.Survivors.SelectedSurvivorId
                : (!string.IsNullOrEmpty(statsSnapshot.activeSurvivorId) ? statsSnapshot.activeSurvivorId : "surv_common");
            FutureModuleItemSave equippedPet = MetaServices.Pets != null ? MetaServices.Pets.GetEquippedPet() : null;
            float powerScore = statsSnapshot.TotalAtk + statsSnapshot.TotalHp * 0.35f;

            MetaServices.ActiveRun = new ActiveRunPayload
            {
                launchedFromMeta = true,
                chapterIndex = Mathf.Max(1, HighestUnlockedChapter),
                chapterName = "Unlimited DPS Sandbox",
                enemyHpMultiplier = 1.0f,
                enemySpeedMultiplier = 1.0f,
                rewardMultiplier = 0.75f,
                metaStats = statsSnapshot,
                equippedWeaponName = equippedWeaponName,
                selectedSurvivorId = selectedSurvivorId,
                equippedPetId = equippedPet != null ? equippedPet.itemId : statsSnapshot.activePetId,
                equippedPetRarity = equippedPet != null ? equippedPet.rarity : ItemRarity.Common,
                equippedPetLevel = equippedPet != null ? Mathf.Max(1, equippedPet.level) : 1,
                equippedPetStars = equippedPet != null ? Mathf.Max(0, equippedPet.stars) : 0,
                isUnlimitedMode = true,
                playerPowerScore = powerScore
            };

            Time.timeScale = 1f;
            MetaServices.Save.SaveNow();
            SceneManager.LoadScene(MainGameSceneName);
            return true;
        }

        public RewardBundle RecordRunResult(int chapterIndex, float survivalSeconds, int kills, bool victory)
        {
            int safeChapter = Mathf.Max(1, chapterIndex);
            float safeSeconds = Mathf.Max(0f, survivalSeconds);
            int safeKills = Mathf.Max(0, kills);

            ChapterConfigSO chapter = GetChapter(safeChapter);
            float rewardMult = chapter != null && chapter.rewardMultiplier > 0f
                ? chapter.rewardMultiplier
                : 1f + (safeChapter - 1) * 0.35f;
            int baseGold = chapter != null && chapter.baseGoldReward > 0 ? chapter.baseGoldReward : 450;
            int baseXp = chapter != null && chapter.baseXpReward > 0 ? chapter.baseXpReward : 80;

            float timeRatio = Mathf.Clamp(safeSeconds / FullChapterDurationSeconds, 0.1f, 1.5f);
            float victoryBonus = victory ? 1.5f : 1.0f;

            int goldReward = Mathf.Max(25, Mathf.RoundToInt((baseGold * timeRatio * rewardMult + safeKills * 0.5f * rewardMult) * victoryBonus));
            int xpReward = Mathf.Max(10, Mathf.RoundToInt(baseXp * timeRatio * rewardMult * victoryBonus));

            RewardBundle bundle = new RewardBundle
            {
                sourceTitle = victory ? $"Chapter {safeChapter} Victory!" : $"Chapter {safeChapter} Summary",
                accountXp = xpReward
            };
            bundle.AddCurrency(CurrencyType.Gold, goldReward);

            // Grant slot designs scaled by run duration and victory bonus.
            int totalDesigns = Mathf.Max(1, Mathf.RoundToInt((1f + timeRatio * 4f) * victoryBonus));
            int slotsToGrant = totalDesigns >= 4 ? 2 : 1;
            int firstBatch = totalDesigns / slotsToGrant;
            int secondBatch = totalDesigns - firstBatch;

            EquipmentSlot slotA = (EquipmentSlot)UnityEngine.Random.Range(0, MetaSlotUtility.EquipmentSlotCount);
            bundle.AddCurrency(MetaSlotUtility.GetDesignCurrency(slotA), firstBatch);
            if (slotsToGrant > 1 && secondBatch > 0)
            {
                EquipmentSlot slotB = (EquipmentSlot)(((int)slotA + UnityEngine.Random.Range(1, MetaSlotUtility.EquipmentSlotCount)) % MetaSlotUtility.EquipmentSlotCount);
                bundle.AddCurrency(MetaSlotUtility.GetDesignCurrency(slotB), secondBatch);
            }

            // Bonus random equipment drops for meaningful runs or chapter clears.
            int equipDropCount = victory ? 2 : (safeSeconds >= 180f || safeKills >= 50 ? 1 : 0);
            if (equipDropCount > 0)
            {
                RefreshNormalDropPool();
                if (_normalDropPool.Count > 0)
                {
                    float goodChance = victory
                        ? Mathf.Clamp(0.35f + (safeChapter - 1) * 0.05f, 0.35f, 0.65f)
                        : Mathf.Clamp(0.15f + (safeChapter - 1) * 0.03f, 0.15f, 0.35f);

                    for (int i = 0; i < equipDropCount; i++)
                    {
                        EquipmentItemSO def = _normalDropPool[UnityEngine.Random.Range(0, _normalDropPool.Count)];
                        ItemRarity rarity = UnityEngine.Random.value < goodChance ? ItemRarity.Good : ItemRarity.Common;
                        bundle.AddEquipment(def.itemId, rarity);
                    }
                }
            }

            SaveData data = GetSaveData();
            if (data != null && data.profile != null)
            {
                UpdateChapterRecord(data.profile, safeChapter, safeSeconds, victory);

                if (victory)
                {
                    int maxChapters = ChapterCount > 0 ? ChapterCount : safeChapter + 1;
                    int nextChapter = Mathf.Min(maxChapters, safeChapter + 1);
                    if (nextChapter > data.profile.highestChapterUnlocked)
                    {
                        data.profile.highestChapterUnlocked = nextChapter;
                    }
                }

                data.profile.totalKillsAllTime += safeKills;

                if (safeKills > 0)
                {
                    MetaServices.Missions?.ReportProgress(MissionType.KillEnemies, safeKills);
                }

                // Grant without popup so EndScreenController displays the earned rewards directly.
                MetaServices.Save.GrantRewardBundle(bundle, false);
                MetaServices.Save.SaveNow();
                MetaEvents.RaiseProfileChanged();
                MetaServices.RedDots?.RefreshAll();
            }

            return bundle;
        }

        private static void UpdateChapterRecord(PlayerProfileSave profile, int chapterIndex, float survivalSeconds, bool victory)
        {
            if (profile.chapterRecords == null)
            {
                profile.chapterRecords = new List<ChapterBestRecord>();
            }

            for (int i = 0; i < profile.chapterRecords.Count; i++)
            {
                if (profile.chapterRecords[i].chapterIndex == chapterIndex)
                {
                    ChapterBestRecord rec = profile.chapterRecords[i];
                    if (survivalSeconds > rec.bestSurvivalSeconds)
                    {
                        rec.bestSurvivalSeconds = survivalSeconds;
                    }

                    if (victory)
                    {
                        rec.cleared = true;
                    }

                    profile.chapterRecords[i] = rec;
                    return;
                }
            }

            profile.chapterRecords.Add(new ChapterBestRecord
            {
                chapterIndex = chapterIndex,
                bestSurvivalSeconds = survivalSeconds,
                cleared = victory
            });
        }

        private void RefreshNormalDropPool()
        {
            _normalDropPool.Clear();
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
                    _normalDropPool.Add(item);
                }
            }

            if (_normalDropPool.Count == 0)
            {
                for (int i = 0; i < db.equipmentItems.Length; i++)
                {
                    EquipmentItemSO item = db.equipmentItems[i];
                    if (item != null && !string.IsNullOrEmpty(item.itemId))
                    {
                        _normalDropPool.Add(item);
                    }
                }
            }
        }

        private static string ResolveEquippedWeaponName()
        {
            if (MetaServices.Equipment == null)
            {
                return "Kunai";
            }

            EquipmentInstanceData weapon = MetaServices.Equipment.GetEquippedItem(EquipmentSlot.Weapon);
            if (weapon == null)
            {
                return "Kunai";
            }

            EquipmentItemSO def = MetaServices.Equipment.GetDefinition(weapon.itemId);
            return def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : "Kunai";
        }

        private static string BuildMilestoneKey(int chapterIndex, int milestoneIdx)
        {
            return $"ch{chapterIndex}_m{milestoneIdx}";
        }

        private static SaveData GetSaveData()
        {
            return MetaServices.Save != null && MetaServices.Save.IsLoaded ? MetaServices.Save.Data : null;
        }
    }
}
