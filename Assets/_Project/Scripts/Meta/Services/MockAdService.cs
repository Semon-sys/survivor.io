using System;
using System.Collections.Generic;
using System.Reflection;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Services
{
    /// <summary>
    /// SDK-ready mock implementation of IAdService (swappable for AdMob / LevelPlay).
    /// Tracks per-placement daily watch counts and 3-second cooldown in SaveData,
    /// triggers the 2-second UI simulated ad overlay via MetaEvents.RaiseSimulatedAdRequested,
    /// and completes immediately cleanly when no UI listener is attached (e.g. headless tests).
    /// </summary>
    public class MockAdService : MonoBehaviour, IAdService
    {
        private static readonly FieldInfo SimulatedAdEventField =
            typeof(MetaEvents).GetField("OnSimulatedAdRequested", BindingFlags.Static | BindingFlags.NonPublic);

        [Header("Simulated Ad Settings")]
        [SerializeField] private float simulatedAdDurationSeconds = 2.0f;
        [SerializeField] private int cooldownSeconds = 3;

        private bool isShowingAd;

        private void Awake()
        {
            if (MetaServices.Ads == null)
            {
                MetaServices.Ads = this;
            }
        }

        /// <summary>
        /// Deterministic entry point called by AppBootstrap.
        /// </summary>
        public void Initialize()
        {
            MetaServices.Ads = this;
            isShowingAd = false;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.Ads, this))
            {
                MetaServices.Ads = null;
            }
        }

        public bool IsAdReady(string placementId)
        {
            if (string.IsNullOrEmpty(placementId) || isShowingAd)
            {
                return false;
            }

            if (TryGetCounter(placementId, out DailyAdCounter counter))
            {
                long nowUtc = GetCurrentUtcSeconds();
                long elapsed = nowUtc - counter.lastWatchUtc;
                if (elapsed >= 0L && elapsed < cooldownSeconds)
                {
                    return false;
                }
            }

            return true;
        }

        public int GetRemainingDailyAds(string placementId, int dailyCap)
        {
            if (dailyCap <= 0 || string.IsNullOrEmpty(placementId))
            {
                return 0;
            }

            int watchedToday = TryGetCounter(placementId, out DailyAdCounter counter) ? counter.countToday : 0;
            return Mathf.Max(0, dailyCap - watchedToday);
        }

        public void ShowRewardedAd(string placementId, Action onRewarded, Action<string> onFailed = null)
        {
            string safePlacement = string.IsNullOrEmpty(placementId) ? "rewarded_default" : placementId;

            if (isShowingAd)
            {
                onFailed?.Invoke("An ad is already playing.");
                return;
            }

            if (!IsAdReady(safePlacement))
            {
                onFailed?.Invoke("Ad is cooling down. Please wait a moment.");
                return;
            }

            isShowingAd = true;
            bool resolved = false;

            Action wrappedOnRewarded = () =>
            {
                if (resolved)
                {
                    return;
                }

                resolved = true;
                isShowingAd = false;

                RecordAdWatched(safePlacement);
                MetaServices.Missions?.ReportProgress(MissionType.WatchAd, 1);
                MetaServices.Save?.MarkDirty(true);

                if (MetaServices.RedDots != null)
                {
                    MetaServices.RedDots.RefreshAll();
                }
                else
                {
                    MetaEvents.RaiseRedDotsUpdated();
                }

                onRewarded?.Invoke();
            };

            Action<string> wrappedOnFailed = reason =>
            {
                if (resolved)
                {
                    return;
                }

                resolved = true;
                isShowingAd = false;
                onFailed?.Invoke(string.IsNullOrEmpty(reason) ? "Ad was not completed." : reason);
            };

            if (HasSimulatedAdListener())
            {
                MetaEvents.RaiseSimulatedAdRequested(
                    safePlacement,
                    Mathf.Max(0.1f, simulatedAdDurationSeconds),
                    wrappedOnRewarded,
                    wrappedOnFailed);
            }
            else
            {
                Debug.Log($"[MockAd] No UI overlay listener attached for '{safePlacement}'; granting reward immediately.");
                wrappedOnRewarded();
            }
        }

        private static bool HasSimulatedAdListener()
        {
            if (SimulatedAdEventField == null)
            {
                return false;
            }

            Delegate handler = SimulatedAdEventField.GetValue(null) as Delegate;
            return handler != null && handler.GetInvocationList().Length > 0;
        }

        private static long GetCurrentUtcSeconds()
        {
            if (MetaServices.TimeEnergy != null)
            {
                return MetaServices.TimeEnergy.CurrentUtcSeconds;
            }

            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        private static bool TryGetCounter(string placementId, out DailyAdCounter counter)
        {
            counter = default;
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded)
            {
                return false;
            }

            List<DailyAdCounter> list = save.Data.shop.adWatchCountsToday;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].placementId, placementId, StringComparison.Ordinal))
                {
                    counter = list[i];
                    return true;
                }
            }

            return false;
        }

        private static void RecordAdWatched(string placementId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded)
            {
                return;
            }

            long nowUtc = GetCurrentUtcSeconds();
            List<DailyAdCounter> list = save.Data.shop.adWatchCountsToday;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].placementId, placementId, StringComparison.Ordinal))
                {
                    DailyAdCounter updated = list[i];
                    updated.countToday++;
                    updated.lastWatchUtc = nowUtc;
                    list[i] = updated;
                    return;
                }
            }

            list.Add(new DailyAdCounter
            {
                placementId = placementId,
                countToday = 1,
                lastWatchUtc = nowUtc
            });
        }
    }
}
