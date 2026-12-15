using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Misc
{
    /// <summary>
    /// Tracks Daily and Weekly mission progress, rewards, and 20/40/60/80/100 Activity Milestone Chests.
    /// </summary>
    public sealed class MissionSystem : MonoBehaviour, IMissionService
    {
        public static readonly int[] ActivityThresholds = { 20, 40, 60, 80, 100 };

        private bool _isRegistered;

        public RedDotCategory Category => RedDotCategory.Missions;

        public int DailyActivityPoints
        {
            get
            {
                SaveData data = GetSaveData();
                return data != null && data.missions != null ? data.missions.dailyActivityPoints : 0;
            }
        }

        public int WeeklyActivityPoints
        {
            get
            {
                SaveData data = GetSaveData();
                return data != null && data.missions != null ? data.missions.weeklyActivityPoints : 0;
            }
        }

        private void Awake()
        {
            if (MetaServices.Missions == null || ReferenceEquals(MetaServices.Missions, this))
            {
                MetaServices.Missions = this;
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

            if (ReferenceEquals(MetaServices.Missions, this))
            {
                MetaServices.Missions = null;
            }
        }

        /// <summary>
        /// Idempotent startup registration invoked by AppBootstrap after core services are ready.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Missions == null || ReferenceEquals(MetaServices.Missions, this))
            {
                MetaServices.Missions = this;
            }

            if (!ReferenceEquals(MetaServices.Missions, this))
            {
                return;
            }

            if (!_isRegistered && MetaServices.RedDots != null)
            {
                MetaServices.RedDots.Register(this);
                _isRegistered = true;
            }
        }

        public void ReportProgress(MissionType type, int delta = 1)
        {
            if (delta <= 0)
            {
                return;
            }

            SaveData data = GetSaveData();
            MetaGameDatabaseSO db = MetaServices.Database;
            if (data == null || data.missions == null || db == null || db.missionConfigs == null)
            {
                return;
            }

            MetaServices.TimeEnergy?.CheckDailyReset();

            if (data.missions.missions == null)
            {
                data.missions.missions = new List<MissionStateEntry>();
            }

            bool changed = false;
            for (int i = 0; i < db.missionConfigs.Length; i++)
            {
                MissionConfigSO cfg = db.missionConfigs[i];
                if (cfg == null || cfg.missionType != type || string.IsNullOrEmpty(cfg.missionId))
                {
                    continue;
                }

                int target = Mathf.Max(1, cfg.targetCount);
                int idx = FindMissionEntryIndex(data.missions.missions, cfg.missionId);
                if (idx >= 0)
                {
                    MissionStateEntry entry = data.missions.missions[idx];
                    if (entry.claimed || entry.progress >= target)
                    {
                        continue;
                    }

                    entry.progress = Mathf.Min(target, entry.progress + delta);
                    data.missions.missions[idx] = entry;
                    changed = true;
                }
                else
                {
                    data.missions.missions.Add(new MissionStateEntry
                    {
                        missionId = cfg.missionId,
                        progress = Mathf.Min(target, delta),
                        claimed = false
                    });
                    changed = true;
                }
            }

            if (changed)
            {
                MetaServices.Save.MarkDirty(false);
                MetaServices.RedDots?.RefreshAll();
            }
        }

        public int GetMissionProgress(string missionId)
        {
            SaveData data = GetSaveData();
            if (data == null || data.missions == null || data.missions.missions == null || string.IsNullOrEmpty(missionId))
            {
                return 0;
            }

            int idx = FindMissionEntryIndex(data.missions.missions, missionId);
            return idx >= 0 ? data.missions.missions[idx].progress : 0;
        }

        public bool IsMissionClaimed(string missionId)
        {
            SaveData data = GetSaveData();
            if (data == null || data.missions == null || data.missions.missions == null || string.IsNullOrEmpty(missionId))
            {
                return false;
            }

            int idx = FindMissionEntryIndex(data.missions.missions, missionId);
            return idx >= 0 && data.missions.missions[idx].claimed;
        }

        public bool CanClaimMission(string missionId)
        {
            if (string.IsNullOrEmpty(missionId))
            {
                return false;
            }

            MetaGameDatabaseSO db = MetaServices.Database;
            MissionConfigSO cfg = db != null ? db.FindMission(missionId) : null;
            if (cfg == null)
            {
                return false;
            }

            if (IsMissionClaimed(missionId))
            {
                return false;
            }

            int target = Mathf.Max(1, cfg.targetCount);
            return GetMissionProgress(missionId) >= target;
        }

        public bool TryClaimMission(string missionId, out RewardBundle rewards)
        {
            rewards = null;
            SaveData data = GetSaveData();
            if (data == null || data.missions == null)
            {
                return false;
            }

            MetaServices.TimeEnergy?.CheckDailyReset();

            if (!CanClaimMission(missionId))
            {
                return false;
            }

            MissionConfigSO cfg = MetaServices.Database.FindMission(missionId);
            if (cfg == null)
            {
                return false;
            }

            if (data.missions.missions == null)
            {
                data.missions.missions = new List<MissionStateEntry>();
            }

            int idx = FindMissionEntryIndex(data.missions.missions, missionId);
            if (idx >= 0)
            {
                MissionStateEntry entry = data.missions.missions[idx];
                entry.claimed = true;
                data.missions.missions[idx] = entry;
            }
            else
            {
                data.missions.missions.Add(new MissionStateEntry
                {
                    missionId = missionId,
                    progress = Mathf.Max(1, cfg.targetCount),
                    claimed = true
                });
            }

            int points = Mathf.Max(0, cfg.activityPoints);
            if (cfg.isWeekly)
            {
                data.missions.weeklyActivityPoints += points;
            }
            else
            {
                data.missions.dailyActivityPoints += points;
            }

            rewards = new RewardBundle
            {
                sourceTitle = string.IsNullOrEmpty(cfg.title) ? "Mission Complete" : cfg.title
            };
            rewards.AddCurrency(CurrencyType.Gold, cfg.goldReward);
            rewards.AddCurrency(CurrencyType.Gems, cfg.gemReward);

            MetaServices.Save.GrantRewardBundle(rewards, true);
            MetaServices.Save.MarkDirty(true);
            MetaServices.RedDots?.RefreshAll();
            return true;
        }

        public bool IsActivityChestClaimed(bool isWeekly, int thresholdPoints)
        {
            SaveData data = GetSaveData();
            if (data == null || data.missions == null)
            {
                return false;
            }

            List<int> list = isWeekly ? data.missions.claimedWeeklyChests : data.missions.claimedDailyChests;
            return list != null && list.Contains(thresholdPoints);
        }

        public bool CanClaimActivityChest(bool isWeekly, int thresholdPoints)
        {
            if (!IsValidThreshold(thresholdPoints))
            {
                return false;
            }

            if (IsActivityChestClaimed(isWeekly, thresholdPoints))
            {
                return false;
            }

            int currentPoints = isWeekly ? WeeklyActivityPoints : DailyActivityPoints;
            return currentPoints >= thresholdPoints;
        }

        public bool TryClaimActivityChest(bool isWeekly, int thresholdPoints, out RewardBundle rewards)
        {
            rewards = null;
            SaveData data = GetSaveData();
            if (data == null || data.missions == null)
            {
                return false;
            }

            MetaServices.TimeEnergy?.CheckDailyReset();

            if (!CanClaimActivityChest(isWeekly, thresholdPoints))
            {
                return false;
            }

            List<int> claimedList = isWeekly ? data.missions.claimedWeeklyChests : data.missions.claimedDailyChests;
            if (claimedList == null)
            {
                claimedList = new List<int>();
                if (isWeekly)
                {
                    data.missions.claimedWeeklyChests = claimedList;
                }
                else
                {
                    data.missions.claimedDailyChests = claimedList;
                }
            }

            claimedList.Add(thresholdPoints);

            rewards = PreviewActivityChestReward(isWeekly, thresholdPoints);
            MetaServices.Save.GrantRewardBundle(rewards, true);
            MetaServices.Save.MarkDirty(true);
            MetaServices.RedDots?.RefreshAll();
            return true;
        }

        public RewardBundle PreviewActivityChestReward(bool isWeekly, int thresholdPoints)
        {
            RewardBundle bundle = new RewardBundle
            {
                sourceTitle = isWeekly
                    ? $"Weekly Activity ({thresholdPoints} pts)"
                    : $"Daily Activity ({thresholdPoints} pts)"
            };

            if (!isWeekly)
            {
                switch (thresholdPoints)
                {
                    case 20:
                        bundle.AddCurrency(CurrencyType.Gold, 300);
                        bundle.AddCurrency(CurrencyType.Gems, 20);
                        break;
                    case 40:
                        bundle.AddCurrency(CurrencyType.Gold, 500);
                        bundle.AddCurrency(CurrencyType.Gems, 30);
                        break;
                    case 60:
                        bundle.AddCurrency(CurrencyType.Gold, 800);
                        bundle.AddCurrency(CurrencyType.Gems, 50);
                        bundle.AddCurrency(CurrencyType.ArmyKey, 1);
                        break;
                    case 80:
                        bundle.AddCurrency(CurrencyType.Gold, 1200);
                        bundle.AddCurrency(CurrencyType.Gems, 60);
                        bundle.AddCurrency(CurrencyType.DesignWeapon, 2);
                        bundle.AddCurrency(CurrencyType.DesignSuit, 2);
                        break;
                    case 100:
                        bundle.AddCurrency(CurrencyType.Gold, 2000);
                        bundle.AddCurrency(CurrencyType.Gems, 100);
                        bundle.AddCurrency(CurrencyType.EDFKey, 1);
                        break;
                }
            }
            else
            {
                switch (thresholdPoints)
                {
                    case 20:
                        bundle.AddCurrency(CurrencyType.Gold, 1000);
                        bundle.AddCurrency(CurrencyType.Gems, 50);
                        break;
                    case 40:
                        bundle.AddCurrency(CurrencyType.Gold, 1500);
                        bundle.AddCurrency(CurrencyType.Gems, 80);
                        bundle.AddCurrency(CurrencyType.ArmyKey, 1);
                        break;
                    case 60:
                        bundle.AddCurrency(CurrencyType.Gold, 2500);
                        bundle.AddCurrency(CurrencyType.Gems, 120);
                        bundle.AddCurrency(CurrencyType.EDFKey, 1);
                        break;
                    case 80:
                        bundle.AddCurrency(CurrencyType.Gold, 3500);
                        bundle.AddCurrency(CurrencyType.Gems, 150);
                        bundle.AddCurrency(CurrencyType.DesignWeapon, 5);
                        bundle.AddCurrency(CurrencyType.DesignSuit, 5);
                        break;
                    case 100:
                        bundle.AddCurrency(CurrencyType.Gold, 5000);
                        bundle.AddCurrency(CurrencyType.Gems, 250);
                        bundle.AddCurrency(CurrencyType.SGradeKey, 1);
                        break;
                }
            }

            return bundle;
        }

        public bool HasRedDot()
        {
            SaveData data = GetSaveData();
            MetaGameDatabaseSO db = MetaServices.Database;
            if (data == null || data.missions == null)
            {
                return false;
            }

            if (db != null && db.missionConfigs != null)
            {
                for (int i = 0; i < db.missionConfigs.Length; i++)
                {
                    MissionConfigSO cfg = db.missionConfigs[i];
                    if (cfg != null && CanClaimMission(cfg.missionId))
                    {
                        return true;
                    }
                }
            }

            for (int i = 0; i < ActivityThresholds.Length; i++)
            {
                int threshold = ActivityThresholds[i];
                if (CanClaimActivityChest(false, threshold) || CanClaimActivityChest(true, threshold))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsValidThreshold(int thresholdPoints)
        {
            for (int i = 0; i < ActivityThresholds.Length; i++)
            {
                if (ActivityThresholds[i] == thresholdPoints)
                {
                    return true;
                }
            }

            return false;
        }

        private static int FindMissionEntryIndex(List<MissionStateEntry> entries, string missionId)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].missionId == missionId)
                {
                    return i;
                }
            }

            return -1;
        }

        private static SaveData GetSaveData()
        {
            return MetaServices.Save != null && MetaServices.Save.IsLoaded ? MetaServices.Save.Data : null;
        }
    }
}
