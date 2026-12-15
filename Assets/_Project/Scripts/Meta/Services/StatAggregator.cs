using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Services
{
    /// <summary>
    /// Aggregates PlayerMetaStats from all registered IStatProvider modules
    /// (Equipment, Talents, plus future Pets, Tech Parts, and Collectibles stubs)
    /// and publishes updates via MetaEvents.RaiseStatsRecalculated.
    /// </summary>
    public class StatAggregator : MonoBehaviour, IStatAggregator
    {
        private readonly List<IStatProvider> providers = new List<IStatProvider>(8);
        private PlayerMetaStats currentStats = PlayerMetaStats.CreateDefault();

        public PlayerMetaStats CurrentStats => currentStats;
        public IReadOnlyList<IStatProvider> RegisteredProviders => providers;

        private void Awake()
        {
            if (MetaServices.Stats == null)
            {
                MetaServices.Stats = this;
            }
        }

        /// <summary>
        /// Deterministic entry point called by AppBootstrap before stat providers register.
        /// </summary>
        public void Initialize()
        {
            MetaServices.Stats = this;
            currentStats = PlayerMetaStats.CreateDefault();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.Stats, this))
            {
                MetaServices.Stats = null;
            }
        }

        public void RegisterProvider(IStatProvider provider)
        {
            if (provider == null)
            {
                return;
            }

            for (int i = 0; i < providers.Count; i++)
            {
                IStatProvider existing = providers[i];
                if (ReferenceEquals(existing, provider))
                {
                    return;
                }

                if (!string.IsNullOrEmpty(provider.ProviderId)
                    && existing != null
                    && string.Equals(existing.ProviderId, provider.ProviderId, StringComparison.Ordinal))
                {
                    providers[i] = provider;
                    return;
                }
            }

            providers.Add(provider);
        }

        public void UnregisterProvider(IStatProvider provider)
        {
            if (provider == null)
            {
                return;
            }

            providers.Remove(provider);
        }

        public void Recalculate()
        {
            PlayerMetaStats stats = PlayerMetaStats.CreateDefault();

            for (int i = providers.Count - 1; i >= 0; i--)
            {
                IStatProvider provider = providers[i];
                if (provider == null || (provider is UnityEngine.Object unityObj && unityObj == null))
                {
                    providers.RemoveAt(i);
                }
            }

            for (int i = 0; i < providers.Count; i++)
            {
                providers[i].ContributeStats(ref stats);
                if (stats.skillModifiers == null)
                {
                    stats.skillModifiers = new List<MetaSkillModifier>(8);
                }
            }

            stats.critChance = Mathf.Clamp01(stats.critChance);
            stats.moveSpeedPct = Mathf.Max(0f, stats.moveSpeedPct);
            stats.healOnLevelUp = Mathf.Max(0f, stats.healOnLevelUp);
            stats.patrolYieldBonusPct = Mathf.Max(0f, stats.patrolYieldBonusPct);

            currentStats = stats;
            MetaEvents.RaiseStatsRecalculated(currentStats);
        }
    }
}
