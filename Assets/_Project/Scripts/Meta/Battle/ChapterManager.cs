using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SurvivorIO.Meta.Battle
{
    /// <summary>
    /// Manages chapter selection, proportional chapter milestone chests (33%/66%/100% of chapter duration),
    /// launching MainGame (Chapters, Unlimited Sandbox, Daily Mega Challenge, Ender's Echo), and recording post-run results.
    /// </summary>
    public sealed class ChapterManager : MonoBehaviour, IChapterService
    {
        public const string MainGameSceneName = "MainGame";
        public const float EndersEchoDurationSeconds = 180f; // 3-minute Boss DPS trial
        private const float DefaultChapterDurationSeconds = 300f; // 5 minutes max

        private readonly List<EquipmentItemSO> _normalDropPool = new List<EquipmentItemSO>(16);
        private bool _isRedDotRegistered;

        public RedDotCategory Category => RedDotCategory.Battle;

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
            if (_isRedDotRegistered)
            {
                MetaServices.RedDots?.Unregister(this);
                _isRedDotRegistered = false;
            }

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

            if (!_isRedDotRegistered && MetaServices.RedDots != null)
            {
                MetaServices.RedDots.Register(this);
                _isRedDotRegistered = true;
            }

            SaveData data = GetSaveData();
            if (data != null && data.profile != null)
            {
                int maxChapters = Mathf.Max(1, ChapterCount);
                data.profile.highestChapterUnlocked = Mathf.Clamp(data.profile.highestChapterUnlocked, 1, maxChapters);
                data.profile.selectedChapterIndex = Mathf.Clamp(data.profile.selectedChapterIndex, 1, data.profile.highestChapterUnlocked);
            }
        }

        public bool HasRedDot()
        {
            int highest = HighestUnlockedChapter;
            for (int ch = 1; ch <= highest; ch++)
            {
                ChapterConfigSO cfg = GetChapter(ch);
                int milestoneCount = cfg != null && cfg.milestoneMinutes != null ? cfg.milestoneMinutes.Length : 3;
                for (int m = 0; m < milestoneCount; m++)
                {
                    if (IsMilestoneUnlocked(ch, m) && !IsMilestoneClaimed(ch, m))
                    {
                        return true;
                    }
                }
            }

            return false;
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

        public float GetMilestoneThresholdSeconds(int chapterIndex, int milestoneIdx)
        {
            ChapterConfigSO chapter = GetChapter(chapterIndex);
            if (chapter != null)
            {
                return chapter.GetMilestoneThresholdSeconds(milestoneIdx);
            }

            int clampedIdx = Mathf.Clamp(milestoneIdx, 0, 2);
            return Mathf.Round(DefaultChapterDurationSeconds * ((clampedIdx + 1f) / 3f));
        }

        public bool IsMilestoneUnlocked(int chapterIndex, int milestoneIdx)
        {
            ChapterConfigSO chapter = GetChapter(chapterIndex);
            int milestoneCount = chapter != null && chapter.milestoneMinutes != null && chapter.milestoneMinutes.Length > 0
                ? chapter.milestoneMinutes.Length
                : 3;
            if (chapter == null || milestoneIdx < 0 || milestoneIdx >= milestoneCount)
            {
                return false;
            }

            ChapterBestRecord record = GetChapterRecord(chapterIndex);
            if (record.cleared)
            {
                return true;
            }

            float requiredSeconds = chapter.GetMilestoneThresholdSeconds(milestoneIdx);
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
                float reqSeconds = GetMilestoneThresholdSeconds(chapterIndex, milestoneIdx);
                MetaEvents.RaiseToastRequested($"Survive {FormatMilestoneDuration(reqSeconds)} in Chapter {chapterIndex} to unlock!");
                return false;
            }

            ChapterConfigSO chapter = GetChapter(chapterIndex);
            if (chapter == null)
            {
                return false;
            }

            float thresholdSeconds = chapter.GetMilestoneThresholdSeconds(milestoneIdx);

            int gems = chapter.milestoneGemRewards != null && milestoneIdx < chapter.milestoneGemRewards.Length
                ? chapter.milestoneGemRewards[milestoneIdx]
                : (milestoneIdx + 1) * 50;

            int gold = chapter.milestoneGoldRewards != null && milestoneIdx < chapter.milestoneGoldRewards.Length
                ? chapter.milestoneGoldRewards[milestoneIdx]
                : (milestoneIdx + 1) * 300;

            rewards = new RewardBundle
            {
                sourceTitle = $"Chapter {chapterIndex} ({FormatMilestoneDuration(thresholdSeconds)} Chest)"
            };
            rewards.AddCurrency(CurrencyType.Gems, gems);
            rewards.AddCurrency(CurrencyType.Gold, gold);

            if (data.profile.claimedChapterMilestones == null)
            {
                data.profile.claimedChapterMilestones = new List<string>();
            }

            data.profile.claimedChapterMilestones.Add(BuildMilestoneKey(chapterIndex, milestoneIdx));

            MetaServices.Save.GrantRewardBundle(rewards, true);
            MetaEvents.RaiseProfileChanged();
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

            ActiveRunPayload payload = BuildBaseRunPayload(
                chapterIndex: chapter.chapterIndex,
                chapterName: string.IsNullOrEmpty(chapter.chapterName) ? $"Chapter {chapter.chapterIndex}" : chapter.chapterName,
                enemyHpMult: Mathf.Max(0.1f, chapter.difficultyHpMult),
                enemySpeedMult: Mathf.Max(0.1f, chapter.difficultySpeedMult),
                rewardMult: Mathf.Max(0.1f, chapter.rewardMultiplier),
                biomeIndex: Mathf.Clamp(chapter.chapterIndex - 1, 0, 5),
                chapterDurationSeconds: chapter.GetEffectiveDurationSeconds());

            MetaServices.ActiveRun = payload;
            MetaServices.Missions?.ReportProgress(MissionType.PlayBattle, 1);

            LaunchMainGameScene();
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

            // Pure 0-Energy endless build & DPS sandbox (no chapter progression or loot exploit).
            ActiveRunPayload payload = BuildBaseRunPayload(
                chapterIndex: Mathf.Max(1, SelectedChapterIndex),
                chapterName: "Unlimited DPS Sandbox",
                enemyHpMult: 1.0f,
                enemySpeedMult: 1.0f,
                rewardMult: 0f,
                biomeIndex: Mathf.Clamp(SelectedChapterIndex - 1, 0, 5));

            payload.isUnlimitedMode = true;
            payload.trialModeName = "Unlimited DPS Sandbox";

            MetaServices.ActiveRun = payload;
            LaunchMainGameScene();
            return true;
        }

        public bool TryStartDailyChallenge(int mutatorId)
        {
            SaveData data = GetSaveData();
            if (data == null || data.profile == null)
            {
                MetaEvents.RaiseToastRequested("Save data not ready.");
                return false;
            }

            int resolvedMutator = mutatorId;
            if (resolvedMutator < 1 || resolvedMutator > 3)
            {
                long utcDay = MetaServices.TimeEnergy != null
                    ? MetaServices.TimeEnergy.CurrentUtcDay
                    : DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400L;
                resolvedMutator = (int)(Math.Abs(utcDay) % 3L) + 1;
            }

            string trialName;
            float hpMult;
            float speedMult;
            switch (resolvedMutator)
            {
                case 1:
                    trialName = "Daily Challenge: Turbo (1.5x Speed)";
                    hpMult = 1.10f;
                    speedMult = 1.00f; // WaveDirector.ApplyTrialMutator(1) applies 1.5x enemy speed
                    break;
                case 2:
                    trialName = "Daily Challenge: Glass Cannon (2x ATK / 0.6x HP)";
                    hpMult = 1.00f; // WaveDirector.ApplyTrialMutator(2) applies 1.5x enemy DMG / 0.85x HP
                    speedMult = 1.05f;
                    break;
                default:
                    resolvedMutator = 3;
                    trialName = "Daily Challenge: Double Boss Rush";
                    hpMult = 1.10f;
                    speedMult = 1.10f;
                    break;
            }

            int baseChapter = Mathf.Max(1, SelectedChapterIndex);
            ActiveRunPayload payload = BuildBaseRunPayload(
                chapterIndex: baseChapter,
                chapterName: trialName,
                enemyHpMult: hpMult,
                enemySpeedMult: speedMult,
                rewardMult: 1.35f,
                biomeIndex: (resolvedMutator + 1) % 6);

            payload.isDailyChallenge = true;
            payload.trialMutatorId = resolvedMutator;
            payload.trialModeName = trialName;

            MetaServices.ActiveRun = payload;
            MetaServices.Missions?.ReportProgress(MissionType.PlayBattle, 1);

            LaunchMainGameScene();
            return true;
        }

        public bool TryStartEndersEcho()
        {
            SaveData data = GetSaveData();
            if (data == null || data.profile == null)
            {
                MetaEvents.RaiseToastRequested("Save data not ready.");
                return false;
            }

            int baseChapter = Mathf.Max(1, SelectedChapterIndex);
            ActiveRunPayload payload = BuildBaseRunPayload(
                chapterIndex: baseChapter,
                chapterName: "Ender's Echo (3m Boss Trial)",
                enemyHpMult: 1.35f,
                enemySpeedMult: 1.10f,
                rewardMult: 1.50f,
                biomeIndex: 5,
                chapterDurationSeconds: EndersEchoDurationSeconds);

            payload.isEndersEcho = true;
            payload.trialMutatorId = 4;
            payload.trialModeName = "Ender's Echo (3m Boss Trial)";

            MetaServices.ActiveRun = payload;
            MetaServices.Missions?.ReportProgress(MissionType.PlayBattle, 1);

            LaunchMainGameScene();
            return true;
        }

        public RewardBundle RecordRunResult(int chapterIndex, float survivalSeconds, int kills, bool victory)
        {
            int safeChapter = Mathf.Max(1, chapterIndex);
            float safeSeconds = Mathf.Max(0f, survivalSeconds);
            int safeKills = Mathf.Max(0, kills);

            ActiveRunPayload activeRun = MetaServices.ActiveRun;

            // P1-8: Unlimited Mode is a pure 0-Energy sandbox — never grant chapter loot,
            // never update chapterRecords, highestChapterUnlocked, or PlayBattle chapter milestones.
            if (activeRun != null && activeRun.isUnlimitedMode)
            {
                return new RewardBundle
                {
                    sourceTitle = "Unlimited Sandbox Summary"
                };
            }

            // Trial Modes (Daily Mega Challenge & Ender's Echo): award Trial loot without touching main chapter progression.
            if (activeRun != null && (activeRun.isDailyChallenge || activeRun.isEndersEcho))
            {
                return RecordTrialRunResult(activeRun, safeChapter, safeSeconds, safeKills, victory);
            }

            ChapterConfigSO chapter = GetChapter(safeChapter);
            float rewardMult = chapter != null && chapter.rewardMultiplier > 0f
                ? chapter.rewardMultiplier
                : 1f + (safeChapter - 1) * 0.35f;
            int baseGold = chapter != null && chapter.baseGoldReward > 0 ? chapter.baseGoldReward : 450;
            int baseXp = chapter != null && chapter.baseXpReward > 0 ? chapter.baseXpReward : 80;

            float chapterDuration = chapter != null ? chapter.GetEffectiveDurationSeconds() : DefaultChapterDurationSeconds;
            float timeRatio = Mathf.Clamp(safeSeconds / chapterDuration, 0.1f, 1.5f);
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

            // P2-12 Economy: Grant Pet Cookies & Energy Essence on meaningful chapter runs.
            if (victory || safeSeconds >= 30f || safeKills >= 10)
            {
                int petCookies = Mathf.Max(1, Mathf.RoundToInt((2f + safeChapter * 0.8f) * timeRatio * victoryBonus));
                int essence = Mathf.Max(1, Mathf.RoundToInt((2.5f + safeChapter * 0.9f) * timeRatio * victoryBonus));
                bundle.AddCurrency(CurrencyType.PetCookie, petCookies);
                bundle.AddCurrency(CurrencyType.EnergyEssence, essence);
            }

            // Bonus random equipment drops for meaningful runs or chapter clears.
            int equipDropCount = victory ? 2 : (safeSeconds >= chapterDuration * 0.5f || safeKills >= 50 ? 1 : 0);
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
                // GrantRewardBundle already executes SaveNow() and RedDots.RefreshAll().
                MetaServices.Save.GrantRewardBundle(bundle, false);
                MetaEvents.RaiseProfileChanged();
            }

            return bundle;
        }

        private RewardBundle RecordTrialRunResult(
            ActiveRunPayload activeRun,
            int safeChapter,
            float safeSeconds,
            int safeKills,
            bool victory)
        {
            bool isEndersEcho = activeRun.isEndersEcho;
            bool trialCleared = victory || (isEndersEcho && safeSeconds >= EndersEchoDurationSeconds) || (!isEndersEcho && safeSeconds >= 180f);
            float durationTarget = isEndersEcho ? EndersEchoDurationSeconds : 300f;
            float progressRatio = Mathf.Clamp(safeSeconds / durationTarget, 0.15f, 1.25f);
            float clearBonus = trialCleared ? 1.5f : 1.0f;

            string title = isEndersEcho
                ? (trialCleared ? "Ender's Echo Boss Chest!" : "Ender's Echo Summary")
                : (trialCleared ? "Daily Challenge Victory!" : "Daily Challenge Summary");

            RewardBundle bundle = new RewardBundle
            {
                sourceTitle = title,
                accountXp = Mathf.Max(20, Mathf.RoundToInt(90f * progressRatio * clearBonus))
            };

            int gold = Mathf.Max(120, Mathf.RoundToInt((500f + safeChapter * 120f) * progressRatio * clearBonus + safeKills * 0.6f));
            int cookies = Mathf.Max(2, Mathf.RoundToInt((4f + safeChapter) * progressRatio * clearBonus));
            int essence = Mathf.Max(3, Mathf.RoundToInt((5f + safeChapter) * progressRatio * clearBonus));

            bundle.AddCurrency(CurrencyType.Gold, gold);
            bundle.AddCurrency(CurrencyType.PetCookie, cookies);
            bundle.AddCurrency(CurrencyType.EnergyEssence, essence);

            if (isEndersEcho)
            {
                int bonusGems = trialCleared ? 150 : Mathf.FloorToInt(40f * progressRatio);
                if (bonusGems > 0)
                {
                    bundle.AddCurrency(CurrencyType.Gems, bonusGems);
                }

                if (trialCleared)
                {
                    bundle.AddCurrency(CurrencyType.PetKey, 1);
                    bundle.AddCurrency(CurrencyType.TechKey, 1);
                }
            }
            else
            {
                int bonusGems = trialCleared ? 120 : Mathf.FloorToInt(30f * progressRatio);
                if (bonusGems > 0)
                {
                    bundle.AddCurrency(CurrencyType.Gems, bonusGems);
                }

                EquipmentSlot designSlot = (EquipmentSlot)UnityEngine.Random.Range(0, MetaSlotUtility.EquipmentSlotCount);
                bundle.AddCurrency(MetaSlotUtility.GetDesignCurrency(designSlot), trialCleared ? 6 : 2);
            }

            SaveData data = GetSaveData();
            if (data != null && data.profile != null)
            {
                data.profile.totalKillsAllTime += safeKills;
                if (safeKills > 0)
                {
                    MetaServices.Missions?.ReportProgress(MissionType.KillEnemies, safeKills);
                }

                MetaServices.Save.GrantRewardBundle(bundle, false);
                MetaEvents.RaiseProfileChanged();
            }

            return bundle;
        }

        private ActiveRunPayload BuildBaseRunPayload(
            int chapterIndex,
            string chapterName,
            float enemyHpMult,
            float enemySpeedMult,
            float rewardMult,
            int biomeIndex,
            float chapterDurationSeconds = DefaultChapterDurationSeconds)
        {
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

            return new ActiveRunPayload
            {
                launchedFromMeta = true,
                chapterIndex = chapterIndex,
                chapterName = chapterName,
                chapterDurationSeconds = Mathf.Clamp(chapterDurationSeconds > 0f ? chapterDurationSeconds : DefaultChapterDurationSeconds, 120f, 300f),
                enemyHpMultiplier = enemyHpMult,
                enemySpeedMultiplier = enemySpeedMult,
                rewardMultiplier = rewardMult,
                metaStats = statsSnapshot,
                equippedWeaponName = equippedWeaponName,
                selectedSurvivorId = selectedSurvivorId,
                equippedPetId = equippedPet != null ? equippedPet.itemId : statsSnapshot.activePetId,
                equippedPetRarity = equippedPet != null ? equippedPet.rarity : ItemRarity.Common,
                equippedPetLevel = equippedPet != null ? Mathf.Max(1, equippedPet.level) : 1,
                equippedPetStars = equippedPet != null ? Mathf.Max(0, equippedPet.stars) : 0,
                isUnlimitedMode = false,
                playerPowerScore = powerScore,
                biomeIndex = biomeIndex,
                trialMutatorId = 0,
                trialModeName = string.Empty,
                isDailyChallenge = false,
                isEndersEcho = false
            };
        }

        private static void LaunchMainGameScene()
        {
            Time.timeScale = 1f;
            MetaServices.Save?.SaveNow();

            if (MetaEvents.HasSceneLoadListeners)
            {
                MetaEvents.RaiseSceneLoadRequested(MainGameSceneName, null);
            }
            else
            {
                SceneManager.LoadScene(MainGameSceneName);
            }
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

        private static string FormatMilestoneDuration(float totalSeconds)
        {
            int clamped = Mathf.Max(0, Mathf.RoundToInt(totalSeconds));
            int mins = clamped / 60;
            int secs = clamped - mins * 60;
            return $"{mins}:{secs:00}";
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
