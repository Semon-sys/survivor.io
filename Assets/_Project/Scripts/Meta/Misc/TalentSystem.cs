using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Misc
{
    /// <summary>
    /// Gold-upgradable permanent Evolve talent tree gated by Account Level.
    /// Contributes flat/percentage bonuses into StatAggregator and exposes Talents red dots.
    /// </summary>
    public sealed class TalentSystem : MonoBehaviour, ITalentService
    {
        private bool _isStatsRegistered;
        private bool _isRedDotRegistered;

        public string ProviderId => "Talents";
        ItemCategory IStatProvider.Category => ItemCategory.Design;
        RedDotCategory IRedDotProvider.Category => RedDotCategory.Talents;

        private void Awake()
        {
            if (MetaServices.Talents == null || ReferenceEquals(MetaServices.Talents, this))
            {
                MetaServices.Talents = this;
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (_isStatsRegistered)
            {
                MetaServices.Stats?.UnregisterProvider(this);
                _isStatsRegistered = false;
            }

            if (_isRedDotRegistered)
            {
                MetaServices.RedDots?.Unregister(this);
                _isRedDotRegistered = false;
            }

            if (ReferenceEquals(MetaServices.Talents, this))
            {
                MetaServices.Talents = null;
            }
        }

        /// <summary>
        /// Idempotent startup registration invoked by AppBootstrap after core services are ready.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Talents == null || ReferenceEquals(MetaServices.Talents, this))
            {
                MetaServices.Talents = this;
            }

            if (!ReferenceEquals(MetaServices.Talents, this))
            {
                return;
            }

            if (!_isStatsRegistered && MetaServices.Stats != null)
            {
                MetaServices.Stats.RegisterProvider(this);
                _isStatsRegistered = true;
            }

            if (!_isRedDotRegistered && MetaServices.RedDots != null)
            {
                MetaServices.RedDots.Register(this);
                _isRedDotRegistered = true;
            }
        }

        public int GetTalentLevel(string talentId)
        {
            SaveData data = GetSaveData();
            if (data == null || data.talents == null || data.talents.levels == null || string.IsNullOrEmpty(talentId))
            {
                return 0;
            }

            List<TalentLevelEntry> list = data.talents.levels;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].talentId == talentId)
                {
                    return Mathf.Max(0, list[i].level);
                }
            }

            return 0;
        }

        public int GetUpgradeGoldCost(TalentConfigSO config)
        {
            if (config == null)
            {
                return 0;
            }

            int currentLevel = GetTalentLevel(config.talentId);
            return Mathf.Max(0, config.baseGoldCost + currentLevel * config.goldCostPerLevel);
        }

        public bool CanUpgradeTalent(string talentId, out string lockReason)
        {
            lockReason = string.Empty;
            SaveData data = GetSaveData();
            MetaGameDatabaseSO db = MetaServices.Database;
            if (data == null || data.profile == null || db == null)
            {
                lockReason = "Not ready";
                return false;
            }

            TalentConfigSO cfg = db.FindTalent(talentId);
            if (cfg == null)
            {
                lockReason = "Unknown talent";
                return false;
            }

            int accountLevel = Mathf.Max(1, data.profile.accountLevel);
            if (accountLevel < cfg.requiredAccountLevel)
            {
                lockReason = $"Unlock at Lv.{cfg.requiredAccountLevel}";
                return false;
            }

            int currentLevel = GetTalentLevel(talentId);
            if (currentLevel >= cfg.maxLevel)
            {
                lockReason = "MAX";
                return false;
            }

            int cost = GetUpgradeGoldCost(cfg);
            if (MetaServices.Save.GetCurrency(CurrencyType.Gold) < cost)
            {
                lockReason = $"Need {cost} Gold";
                return false;
            }

            return true;
        }

        public bool TryUpgradeTalent(string talentId)
        {
            if (!CanUpgradeTalent(talentId, out string reason))
            {
                if (!string.IsNullOrEmpty(reason))
                {
                    MetaEvents.RaiseToastRequested(reason);
                }

                return false;
            }

            TalentConfigSO cfg = MetaServices.Database.FindTalent(talentId);
            int cost = GetUpgradeGoldCost(cfg);
            if (!MetaServices.Save.TrySpendCurrency(CurrencyType.Gold, cost))
            {
                MetaEvents.RaiseToastRequested("Not enough Gold!");
                return false;
            }

            SaveData data = GetSaveData();
            if (data.talents == null)
            {
                data.talents = new TalentSave();
            }

            if (data.talents.levels == null)
            {
                data.talents.levels = new List<TalentLevelEntry>();
            }

            bool updated = false;
            for (int i = 0; i < data.talents.levels.Count; i++)
            {
                if (data.talents.levels[i].talentId == talentId)
                {
                    TalentLevelEntry entry = data.talents.levels[i];
                    entry.level++;
                    data.talents.levels[i] = entry;
                    updated = true;
                    break;
                }
            }

            if (!updated)
            {
                data.talents.levels.Add(new TalentLevelEntry
                {
                    talentId = talentId,
                    level = 1
                });
            }

            MetaServices.Stats?.Recalculate();
            MetaServices.Save.MarkDirty(true);
            MetaServices.RedDots?.RefreshAll();
            MetaEvents.RaiseProfileChanged();
            return true;
        }

        public void ContributeStats(ref PlayerMetaStats accumulator)
        {
            SaveData data = GetSaveData();
            MetaGameDatabaseSO db = MetaServices.Database;
            if (data == null || data.talents == null || db == null || db.talentConfigs == null)
            {
                return;
            }

            for (int i = 0; i < db.talentConfigs.Length; i++)
            {
                TalentConfigSO cfg = db.talentConfigs[i];
                if (cfg == null || string.IsNullOrEmpty(cfg.talentId))
                {
                    continue;
                }

                int level = GetTalentLevel(cfg.talentId);
                if (level <= 0)
                {
                    continue;
                }

                float totalValue = level * cfg.valuePerLevel;
                switch (cfg.statType)
                {
                    case TalentStatType.FlatAtk:
                        accumulator.flatAtk += totalValue;
                        break;
                    case TalentStatType.FlatHp:
                        accumulator.flatHp += totalValue;
                        break;
                    case TalentStatType.PatrolYieldPct:
                        accumulator.patrolYieldBonusPct += totalValue;
                        break;
                    case TalentStatType.HealOnLevelUp:
                        accumulator.healOnLevelUp += totalValue;
                        break;
                    case TalentStatType.MoveSpeedPct:
                        accumulator.moveSpeedPct += totalValue;
                        break;
                    case TalentStatType.CritChancePct:
                        accumulator.critChance += totalValue;
                        break;
                }
            }
        }

        public bool HasRedDot()
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.talentConfigs == null || GetSaveData() == null)
            {
                return false;
            }

            for (int i = 0; i < db.talentConfigs.Length; i++)
            {
                TalentConfigSO cfg = db.talentConfigs[i];
                if (cfg != null && CanUpgradeTalent(cfg.talentId, out _))
                {
                    return true;
                }
            }

            return false;
        }

        private static SaveData GetSaveData()
        {
            return MetaServices.Save != null && MetaServices.Save.IsLoaded ? MetaServices.Save.Data : null;
        }
    }
}
