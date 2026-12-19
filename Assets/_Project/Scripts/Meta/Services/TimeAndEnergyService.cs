using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Services
{
    /// <summary>
    /// Tracks UTC Unix time, offline and live 1Hz Energy regeneration (Cap 30, +1 every 20 min),
    /// Patrol elapsed duration (capped at 24h), and UTC daily/weekly rollovers.
    /// </summary>
    public class TimeAndEnergyService : MonoBehaviour, ITimeEnergyService
    {
        public const int DefaultEnergyCap = 30;
        public const int DefaultSecondsPerEnergy = 1200; // 20 minutes
        public const long MaxPatrolSeconds = 86400L;     // 24 hours
        public const long PatrolRedDotThresholdSeconds = 1800L; // 30 minutes
        private const long SecondsPerDay = 86400L;
        private const long SecondsPerWeek = 86400L * 7L;
        private const long MondayEpochOffsetSeconds = 3L * SecondsPerDay;

        [Header("Energy & Tick Settings")]
        [SerializeField] private int energyCap = DefaultEnergyCap;
        [SerializeField] private int secondsPerEnergy = DefaultSecondsPerEnergy;

        private float tickAccumulator;
        private bool _patrolWasReady;
        private bool _offlineWelcomeTriggeredThisSession;

        public long CurrentUtcSeconds => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public long CurrentUtcDay => CurrentUtcSeconds / SecondsPerDay;
        public long CurrentUtcWeek => (CurrentUtcSeconds + MondayEpochOffsetSeconds) / SecondsPerWeek;
        public int EnergyCap => Mathf.Max(1, energyCap);
        public int SecondsPerEnergy => Mathf.Max(1, secondsPerEnergy);

        public int SecondsUntilNextEnergy
        {
            get
            {
                ISaveService save = MetaServices.Save;
                if (save == null || !save.IsLoaded)
                {
                    return 0;
                }

                if (save.GetCurrency(CurrencyType.Energy) >= EnergyCap)
                {
                    return 0;
                }

                long lastRegen = save.Data.energyPatrol.lastEnergyRegenUtc;
                long elapsed = Math.Max(0L, CurrentUtcSeconds - lastRegen);
                int remaining = SecondsPerEnergy - (int)(elapsed % SecondsPerEnergy);
                return Mathf.Clamp(remaining, 1, SecondsPerEnergy);
            }
        }

        public long PatrolElapsedSeconds
        {
            get
            {
                ISaveService save = MetaServices.Save;
                if (save == null || !save.IsLoaded)
                {
                    return 0L;
                }

                long startUtc = save.Data.energyPatrol.patrolStartUtc;
                if (startUtc <= 0L)
                {
                    return 0L;
                }

                long elapsed = CurrentUtcSeconds - startUtc;
                if (elapsed < 0L)
                {
                    return 0L;
                }

                return elapsed > MaxPatrolSeconds ? MaxPatrolSeconds : elapsed;
            }
        }

        private void Awake()
        {
            if (MetaServices.TimeEnergy == null)
            {
                MetaServices.TimeEnergy = this;
            }
        }

        /// <summary>
        /// Deterministic entry point called by AppBootstrap after SaveManager.Initialize().
        /// Performs immediate offline energy regeneration and daily/weekly rollover checks.
        /// </summary>
        public void Initialize()
        {
            MetaServices.TimeEnergy = this;
            tickAccumulator = 0f;
            _patrolWasReady = PatrolElapsedSeconds >= PatrolRedDotThresholdSeconds;
            Tick();
        }

        private void Update()
        {
            if (!_offlineWelcomeTriggeredThisSession)
            {
                TryTriggerOfflinePatrolWelcome();
            }

            tickAccumulator += Time.unscaledDeltaTime;
            if (tickAccumulator >= 1f)
            {
                tickAccumulator -= 1f;
                if (tickAccumulator > 1f)
                {
                    tickAccumulator = 0f;
                }

                Tick();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (!pauseStatus)
            {
                Tick();
            }
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.TimeEnergy, this))
            {
                MetaServices.TimeEnergy = null;
            }
        }

        public bool CanAffordEnergy(int cost)
        {
            if (cost <= 0)
            {
                return true;
            }

            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded)
            {
                return false;
            }

            return save.GetCurrency(CurrencyType.Energy) >= cost;
        }

        public bool TrySpendEnergy(int cost)
        {
            if (cost < 0)
            {
                return false;
            }

            if (cost == 0)
            {
                return true;
            }

            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded)
            {
                return false;
            }

            long nowUtc = CurrentUtcSeconds;
            RegenerateEnergy(save, nowUtc);

            int before = save.GetCurrency(CurrencyType.Energy);
            if (!save.TrySpendCurrency(CurrencyType.Energy, cost))
            {
                return false;
            }

            int after = save.GetCurrency(CurrencyType.Energy);
            if (before >= EnergyCap && after < EnergyCap)
            {
                save.Data.energyPatrol.lastEnergyRegenUtc = nowUtc;
                save.MarkDirty();
            }

            return true;
        }

        public void AddEnergy(int amount, bool allowOverflow = true)
        {
            if (amount <= 0)
            {
                return;
            }

            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded)
            {
                return;
            }

            int current = save.GetCurrency(CurrencyType.Energy);
            int delta = allowOverflow ? amount : Mathf.Max(0, EnergyCap - current);
            if (delta <= 0)
            {
                return;
            }

            save.AddCurrency(CurrencyType.Energy, delta);
            if (save.GetCurrency(CurrencyType.Energy) >= EnergyCap)
            {
                save.Data.energyPatrol.lastEnergyRegenUtc = CurrentUtcSeconds;
                save.MarkDirty();
            }
        }

        public void Tick()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded)
            {
                return;
            }

            long nowUtc = CurrentUtcSeconds;
            ClampFutureTimestamps(save, nowUtc);
            RegenerateEnergy(save, nowUtc);
            CheckDailyReset();
            CheckPatrolRedDotCrossing();
            if (!_offlineWelcomeTriggeredThisSession)
            {
                TryTriggerOfflinePatrolWelcome();
            }
        }

        private void ClampFutureTimestamps(ISaveService save, long nowUtc)
        {
            SaveData data = save.Data;
            if (data == null)
            {
                return;
            }

            bool clamped = false;
            long utcDay = nowUtc / SecondsPerDay;
            long utcWeek = (nowUtc + MondayEpochOffsetSeconds) / SecondsPerWeek;

            if (data.energyPatrol != null)
            {
                if (data.energyPatrol.patrolStartUtc > nowUtc)
                {
                    data.energyPatrol.patrolStartUtc = nowUtc;
                    clamped = true;
                }

                if (data.energyPatrol.lastDailyResetUtcDay > utcDay)
                {
                    data.energyPatrol.lastDailyResetUtcDay = utcDay;
                    clamped = true;
                }
            }

            if (data.missions != null && data.missions.lastWeeklyResetUtcWeek > utcWeek)
            {
                data.missions.lastWeeklyResetUtcWeek = utcWeek;
                clamped = true;
            }

            if (data.mailAndLogin != null && data.mailAndLogin.lastLoginClaimUtcDay > utcDay)
            {
                data.mailAndLogin.lastLoginClaimUtcDay = utcDay;
                clamped = true;
            }

            if (clamped)
            {
                save.MarkDirty();
            }
        }

        private void CheckPatrolRedDotCrossing()
        {
            bool patrolReadyNow = PatrolElapsedSeconds >= PatrolRedDotThresholdSeconds;
            if (patrolReadyNow && !_patrolWasReady)
            {
                _patrolWasReady = true;
                if (MetaServices.RedDots != null)
                {
                    MetaServices.RedDots.RefreshAll();
                }
                else
                {
                    MetaEvents.RaiseRedDotsUpdated();
                }
            }
            else if (!patrolReadyNow)
            {
                _patrolWasReady = false;
            }
        }

        private void TryTriggerOfflinePatrolWelcome()
        {
            if (_offlineWelcomeTriggeredThisSession)
            {
                return;
            }

            if (!MetaEvents.HasOfflinePatrolWelcomeListeners || MetaServices.Patrol == null)
            {
                return;
            }

            _offlineWelcomeTriggeredThisSession = true;
            long elapsed = PatrolElapsedSeconds;
            if (elapsed >= PatrolRedDotThresholdSeconds)
            {
                RewardBundle preview = MetaServices.Patrol.PreviewIdlePatrolRewards();
                if (preview != null && !preview.IsEmpty)
                {
                    MetaEvents.RaiseOfflinePatrolWelcomeRequested(preview, elapsed);
                }
            }
        }

        public void CheckDailyReset()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded)
            {
                return;
            }

            SaveData data = save.Data;
            long utcDay = CurrentUtcDay;
            long utcWeek = CurrentUtcWeek;
            bool changed = false;

            if (data.energyPatrol.lastDailyResetUtcDay < utcDay)
            {
                data.energyPatrol.lastDailyResetUtcDay = utcDay;
                data.energyPatrol.quickPatrolEnergyUsedToday = 0;
                data.energyPatrol.quickPatrolAdUsedToday = 0;

                data.shop.freeArmyAdUsedToday = false;
                data.shop.freePetAdUsedToday = false;
                data.shop.dailyShopRefreshedByAdToday = false;
                data.shop.adWatchCountsToday.Clear();
                data.shop.dailyOffers.Clear();

                data.missions.dailyActivityPoints = 0;
                data.missions.claimedDailyChests.Clear();
                RemoveMissionEntriesByScope(data.missions.missions, removeWeekly: false);

                if (MetaServices.DailyShop != null)
                {
                    MetaServices.DailyShop.EnsureOffersGenerated();
                }

                changed = true;
            }

            if (data.missions.lastWeeklyResetUtcWeek < utcWeek)
            {
                data.missions.lastWeeklyResetUtcWeek = utcWeek;
                data.missions.weeklyActivityPoints = 0;
                data.missions.claimedWeeklyChests.Clear();
                RemoveMissionEntriesByScope(data.missions.missions, removeWeekly: true);

                changed = true;
            }

            if (changed)
            {
                save.MarkDirty(true);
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

        private void RegenerateEnergy(ISaveService save, long nowUtc)
        {
            EnergyPatrolSave energyState = save.Data.energyPatrol;
            int current = save.GetCurrency(CurrencyType.Energy);

            if (energyState.lastEnergyRegenUtc <= 0L || energyState.lastEnergyRegenUtc > nowUtc)
            {
                energyState.lastEnergyRegenUtc = nowUtc;
                save.MarkDirty();
                return;
            }

            if (current >= EnergyCap)
            {
                // Keep timestamp synced in memory while at or above cap without triggering unnecessary disk writes.
                energyState.lastEnergyRegenUtc = nowUtc;
                return;
            }

            long elapsed = nowUtc - energyState.lastEnergyRegenUtc;
            int stepSeconds = SecondsPerEnergy;
            if (elapsed < stepSeconds)
            {
                return;
            }

            long regeneratedTicks = elapsed / stepSeconds;
            int missing = EnergyCap - current;
            int energyGain = (int)Math.Min(regeneratedTicks, (long)missing);

            if (energyGain > 0)
            {
                save.AddCurrency(CurrencyType.Energy, energyGain);
            }

            if (current + energyGain >= EnergyCap)
            {
                energyState.lastEnergyRegenUtc = nowUtc;
            }
            else
            {
                energyState.lastEnergyRegenUtc += regeneratedTicks * stepSeconds;
            }

            save.MarkDirty();
        }

        private static void RemoveMissionEntriesByScope(List<MissionStateEntry> entries, bool removeWeekly)
        {
            if (entries == null || entries.Count == 0)
            {
                return;
            }

            MetaGameDatabaseSO db = MetaServices.Database;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                string missionId = entries[i].missionId;
                bool isWeeklyEntry;

                MissionConfigSO cfg = db != null ? db.FindMission(missionId) : null;
                if (cfg != null)
                {
                    isWeeklyEntry = cfg.isWeekly;
                }
                else
                {
                    isWeeklyEntry = !string.IsNullOrEmpty(missionId)
                        && missionId.IndexOf("weekly", StringComparison.OrdinalIgnoreCase) >= 0;
                }

                if (isWeeklyEntry == removeWeekly)
                {
                    entries.RemoveAt(i);
                }
            }
        }
    }
}
