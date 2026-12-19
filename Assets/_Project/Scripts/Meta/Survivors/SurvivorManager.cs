using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Survivors
{
    /// <summary>
    /// Manages playable Survivor heroes (unlocking via shards, active hero selection,
    /// leveling with Gold + Energy Essence, Star-Ups with shards, All-Survivor 3-Star ATK bonus,
    /// deterministic stat contribution, and Survivors red-dot notifications).
    /// </summary>
    public sealed class SurvivorManager : MonoBehaviour, ISurvivorService
    {
        public const string DefaultSurvivorId = "surv_common";
        public const int MaxSurvivorLevel = 80;
        public const int MaxSurvivorStars = 5;

        private const int BaseUpgradeGoldCost = 200;
        private const int GoldCostPerLevel = 150;
        private const int BaseUpgradeEssenceCost = 3;
        private const int EssenceCostPerLevel = 2;
        private const int ShardCostPerStar = 20;
        public const int EssencePerOverflowShard = 2;
        private const float StarStatScalePerStar = 0.18f;
        private const float StarCritScalePerStar = 0.10f;
        private const float FallbackBaseAtk = 20f;
        private const float FallbackAtkPerLevel = 6f;
        private const float FallbackBaseHp = 80f;
        private const float FallbackHpPerLevel = 20f;

        private static readonly SurvivorDefinitionSO[] EmptyDefinitions = Array.Empty<SurvivorDefinitionSO>();

        private IStatAggregator _registeredStats;
        private IRedDotRegistry _registeredRedDots;
        private int _batchDepth;
        private bool _batchDirty;
        private int _batchOverflowEssence;

        public string ProviderId => "SurvivorManager";
        ItemCategory IStatProvider.Category => ItemCategory.Collectible;
        RedDotCategory IRedDotProvider.Category => RedDotCategory.Survivors;

        public string SelectedSurvivorId
        {
            get
            {
                SurvivorModuleSave module = GetSurvivorModule(createIfMissing: true);
                if (module == null)
                {
                    return DefaultSurvivorId;
                }

                EnsureDefaultSurvivorEntry(module);

                if (!string.IsNullOrEmpty(module.selectedSurvivorId))
                {
                    SurvivorSaveEntry selected = FindEntry(module.ownedSurvivors, module.selectedSurvivorId);
                    if (selected != null && selected.unlocked)
                    {
                        return selected.survivorId;
                    }
                }

                module.selectedSurvivorId = DefaultSurvivorId;
                return DefaultSurvivorId;
            }
        }

        public IReadOnlyList<SurvivorDefinitionSO> AllDefinitions
        {
            get
            {
                MetaGameDatabaseSO db = MetaServices.Database;
                if (db == null || db.survivorDefinitions == null)
                {
                    return EmptyDefinitions;
                }

                return db.survivorDefinitions;
            }
        }

        private void Awake()
        {
            if (MetaServices.Survivors == null || ReferenceEquals(MetaServices.Survivors, this))
            {
                MetaServices.Survivors = this;
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (_registeredStats != null)
            {
                _registeredStats.UnregisterProvider(this);
                _registeredStats = null;
            }

            if (_registeredRedDots != null)
            {
                _registeredRedDots.Unregister(this);
                _registeredRedDots = null;
            }

            if (ReferenceEquals(MetaServices.Survivors, this))
            {
                MetaServices.Survivors = null;
            }
        }

        /// <summary>
        /// Idempotent startup entry point called by AppBootstrap or Start.
        /// Registers MetaServices.Survivors, StatAggregator provider, RedDot provider,
        /// and ensures starter survivor "surv_common" is unlocked and valid.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Survivors is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.Survivors = this;

            IStatAggregator stats = MetaServices.Stats;
            if (!ReferenceEquals(_registeredStats, stats))
            {
                _registeredStats?.UnregisterProvider(this);
                _registeredStats = stats;
                _registeredStats?.RegisterProvider(this);
            }

            IRedDotRegistry redDots = MetaServices.RedDots;
            if (!ReferenceEquals(_registeredRedDots, redDots))
            {
                _registeredRedDots?.Unregister(this);
                _registeredRedDots = redDots;
                _registeredRedDots?.Register(this);
            }

            SurvivorModuleSave module = GetSurvivorModule(createIfMissing: true);
            if (module != null)
            {
                EnsureDefaultSurvivorEntry(module);
            }
        }

        public SurvivorDefinitionSO GetDefinition(string survivorId)
        {
            if (string.IsNullOrEmpty(survivorId) || MetaServices.Database == null)
            {
                return null;
            }

            return MetaServices.Database.FindSurvivor(survivorId);
        }

        public SurvivorSaveEntry GetSaveEntry(string survivorId)
        {
            if (string.IsNullOrEmpty(survivorId))
            {
                return null;
            }

            SurvivorModuleSave module = GetSurvivorModule(createIfMissing: true);
            if (module == null)
            {
                return null;
            }

            EnsureDefaultSurvivorEntry(module);
            return FindEntry(module.ownedSurvivors, survivorId);
        }

        public void BeginBatch()
        {
            _batchDepth++;
        }

        public void EndBatch()
        {
            if (_batchDepth <= 0)
            {
                _batchDepth = 0;
                return;
            }

            _batchDepth--;
            if (_batchDepth == 0)
            {
                ISaveService save = MetaServices.Save;
                if (_batchOverflowEssence > 0 && save != null && save.IsLoaded)
                {
                    int essenceToGrant = _batchOverflowEssence;
                    _batchOverflowEssence = 0;
                    save.AddCurrency(CurrencyType.EnergyEssence, essenceToGrant);
                    _batchDirty = true;
                }

                if (_batchDirty)
                {
                    _batchDirty = false;
                    save?.MarkDirty(true);
                    MetaEvents.RaiseInventoryChanged();
                    RefreshRedDots();
                }
            }
        }

        public void AddSurvivorShards(string survivorId, int shards)
        {
            if (string.IsNullOrEmpty(survivorId) || shards <= 0)
            {
                return;
            }

            ISaveService save = MetaServices.Save;
            SurvivorModuleSave module = GetSurvivorModule(createIfMissing: true);
            if (save == null || !save.IsLoaded || module == null)
            {
                return;
            }

            EnsureDefaultSurvivorEntry(module);

            SurvivorSaveEntry entry = GetOrCreateEntry(module, survivorId);

            // P1-12: Convert overflow shards of 5-star maxed survivors into Energy Essence.
            if (entry.unlocked && entry.stars >= MaxSurvivorStars)
            {
                int convertedEssence = shards * EssencePerOverflowShard;
                if (_batchDepth > 0)
                {
                    _batchOverflowEssence += convertedEssence;
                    _batchDirty = true;
                }
                else
                {
                    save.AddCurrency(CurrencyType.EnergyEssence, convertedEssence);
                    MetaEvents.RaiseInventoryChanged();
                    RefreshRedDots();
                }

                return;
            }

            long combined = (long)Mathf.Max(0, entry.shards) + shards;
            entry.shards = combined > int.MaxValue ? int.MaxValue : (int)combined;

            if (_batchDepth > 0)
            {
                _batchDirty = true;
                return;
            }

            save.MarkDirty();
            MetaEvents.RaiseInventoryChanged();
            RefreshRedDots();
        }

        public bool CanUnlock(string survivorId)
        {
            if (string.IsNullOrEmpty(survivorId))
            {
                return false;
            }

            SurvivorDefinitionSO def = GetDefinition(survivorId);
            if (def == null)
            {
                return false;
            }

            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            if (entry != null && entry.unlocked)
            {
                return false;
            }

            int ownedShards = entry != null ? Mathf.Max(0, entry.shards) : 0;
            int cost = Mathf.Max(0, def.unlockShardCost);
            return ownedShards >= cost;
        }

        public bool TryUnlockSurvivor(string survivorId)
        {
            if (!CanUnlock(survivorId))
            {
                return false;
            }

            ISaveService save = MetaServices.Save;
            SurvivorModuleSave module = GetSurvivorModule(createIfMissing: true);
            SurvivorDefinitionSO def = GetDefinition(survivorId);
            if (save == null || !save.IsLoaded || module == null || def == null)
            {
                return false;
            }

            EnsureDefaultSurvivorEntry(module);
            SurvivorSaveEntry entry = GetOrCreateEntry(module, survivorId);
            if (entry.unlocked)
            {
                return false;
            }

            int cost = Mathf.Max(0, def.unlockShardCost);
            if (entry.shards < cost)
            {
                return false;
            }

            entry.shards -= cost;
            entry.unlocked = true;
            entry.level = 1;
            entry.stars = 1;

            MetaServices.Stats?.Recalculate();
            MetaEvents.RaiseProfileChanged();
            MetaEvents.RaiseInventoryChanged();
            RefreshRedDots();
            save.MarkDirty(true);
            return true;
        }

        public bool SelectSurvivor(string survivorId)
        {
            if (string.IsNullOrEmpty(survivorId))
            {
                return false;
            }

            ISaveService save = MetaServices.Save;
            SurvivorModuleSave module = GetSurvivorModule(createIfMissing: true);
            if (save == null || !save.IsLoaded || module == null)
            {
                return false;
            }

            EnsureDefaultSurvivorEntry(module);

            SurvivorSaveEntry entry = FindEntry(module.ownedSurvivors, survivorId);
            if (entry == null || !entry.unlocked)
            {
                return false;
            }

            if (string.Equals(module.selectedSurvivorId, survivorId, StringComparison.Ordinal))
            {
                return true;
            }

            module.selectedSurvivorId = survivorId;

            MetaServices.Stats?.Recalculate();
            MetaEvents.RaiseProfileChanged();
            MetaEvents.RaiseInventoryChanged();
            RefreshRedDots();
            save.MarkDirty(true);
            return true;
        }

        public int GetUpgradeGoldCost(string survivorId)
        {
            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            int level = entry != null ? Mathf.Max(1, entry.level) : 1;
            return BaseUpgradeGoldCost + (level - 1) * GoldCostPerLevel;
        }

        public int GetUpgradeEssenceCost(string survivorId)
        {
            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            int level = entry != null ? Mathf.Max(1, entry.level) : 1;
            return BaseUpgradeEssenceCost + (level - 1) * EssenceCostPerLevel;
        }

        public bool CanUpgradeLevel(string survivorId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || string.IsNullOrEmpty(survivorId))
            {
                return false;
            }

            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            if (entry == null || !entry.unlocked)
            {
                return false;
            }

            int level = Mathf.Max(1, entry.level);
            if (level >= MaxSurvivorLevel)
            {
                return false;
            }

            int goldCost = BaseUpgradeGoldCost + (level - 1) * GoldCostPerLevel;
            int essenceCost = BaseUpgradeEssenceCost + (level - 1) * EssenceCostPerLevel;

            return save.GetCurrency(CurrencyType.Gold) >= goldCost
                && save.GetCurrency(CurrencyType.EnergyEssence) >= essenceCost;
        }

        public bool TryUpgradeLevel(string survivorId)
        {
            if (!CanUpgradeLevel(survivorId))
            {
                return false;
            }

            ISaveService save = MetaServices.Save;
            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            if (save == null || !save.IsLoaded || entry == null || !entry.unlocked)
            {
                return false;
            }

            int currentLevel = Mathf.Max(1, entry.level);
            if (currentLevel >= MaxSurvivorLevel)
            {
                return false;
            }

            int goldCost = BaseUpgradeGoldCost + (currentLevel - 1) * GoldCostPerLevel;
            int essenceCost = BaseUpgradeEssenceCost + (currentLevel - 1) * EssenceCostPerLevel;

            if (!save.TrySpendCurrency(CurrencyType.Gold, goldCost))
            {
                return false;
            }

            if (!save.TrySpendCurrency(CurrencyType.EnergyEssence, essenceCost))
            {
                save.AddCurrency(CurrencyType.Gold, goldCost);
                return false;
            }

            entry.level = Mathf.Min(MaxSurvivorLevel, currentLevel + 1);

            MetaServices.Stats?.Recalculate();
            MetaEvents.RaiseProfileChanged();
            MetaEvents.RaiseInventoryChanged();
            RefreshRedDots();
            save.MarkDirty(true);
            return true;
        }

        public int GetStarUpShardCost(string survivorId)
        {
            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            int stars = entry != null ? Mathf.Max(1, entry.stars) : 1;
            if (stars >= MaxSurvivorStars)
            {
                return 0;
            }

            return stars * ShardCostPerStar;
        }

        public bool CanStarUp(string survivorId)
        {
            if (string.IsNullOrEmpty(survivorId))
            {
                return false;
            }

            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            if (entry == null || !entry.unlocked)
            {
                return false;
            }

            int stars = Mathf.Max(1, entry.stars);
            if (stars >= MaxSurvivorStars)
            {
                return false;
            }

            int shardCost = stars * ShardCostPerStar;
            return entry.shards >= shardCost;
        }

        public bool TryStarUp(string survivorId)
        {
            if (!CanStarUp(survivorId))
            {
                return false;
            }

            ISaveService save = MetaServices.Save;
            SurvivorSaveEntry entry = GetSaveEntry(survivorId);
            if (save == null || !save.IsLoaded || entry == null || !entry.unlocked)
            {
                return false;
            }

            int currentStars = Mathf.Max(1, entry.stars);
            if (currentStars >= MaxSurvivorStars)
            {
                return false;
            }

            int shardCost = currentStars * ShardCostPerStar;
            if (entry.shards < shardCost)
            {
                return false;
            }

            entry.shards -= shardCost;
            entry.stars = Mathf.Min(MaxSurvivorStars, currentStars + 1);

            MetaServices.Stats?.Recalculate();
            MetaEvents.RaiseProfileChanged();
            MetaEvents.RaiseInventoryChanged();
            RefreshRedDots();
            save.MarkDirty(true);
            return true;
        }

        public float ComputeSurvivorAtk(string survivorId)
        {
            SurvivorDefinitionSO def = GetDefinition(survivorId);
            SurvivorSaveEntry entry = GetSaveEntry(survivorId);

            float baseAtk = def != null ? def.baseAtk : FallbackBaseAtk;
            float perLevel = def != null ? def.atkPerLevel : FallbackAtkPerLevel;
            int level = entry != null ? Mathf.Max(1, entry.level) : 1;
            int stars = entry != null ? Mathf.Max(1, entry.stars) : 1;

            return (baseAtk + (level - 1) * perLevel) * (1f + (stars - 1) * StarStatScalePerStar);
        }

        public float ComputeSurvivorHp(string survivorId)
        {
            SurvivorDefinitionSO def = GetDefinition(survivorId);
            SurvivorSaveEntry entry = GetSaveEntry(survivorId);

            float baseHp = def != null ? def.baseHp : FallbackBaseHp;
            float perLevel = def != null ? def.hpPerLevel : FallbackHpPerLevel;
            int level = entry != null ? Mathf.Max(1, entry.level) : 1;
            int stars = entry != null ? Mathf.Max(1, entry.stars) : 1;

            return (baseHp + (level - 1) * perLevel) * (1f + (stars - 1) * StarStatScalePerStar);
        }

        public void ContributeStats(ref PlayerMetaStats accumulator)
        {
            SurvivorModuleSave module = GetSurvivorModule(createIfMissing: true);
            string activeId = SelectedSurvivorId;
            accumulator.activeSurvivorId = activeId;

            SurvivorDefinitionSO activeDef = GetDefinition(activeId);
            SurvivorSaveEntry activeEntry = GetSaveEntry(activeId);
            int activeStars = activeEntry != null ? Mathf.Max(1, activeEntry.stars) : 1;

            accumulator.flatAtk += ComputeSurvivorAtk(activeId);
            accumulator.flatHp += ComputeSurvivorHp(activeId);

            if (activeDef != null)
            {
                accumulator.critChance += activeDef.bonusCritChance * (1f + (activeStars - 1) * StarCritScalePerStar);
                accumulator.critDamageBonus += activeDef.bonusCritDamage;
            }

            // Authentic Survivor.io All-Survivor 3-Star Bonus:
            // Every unlocked survivor at 3+ stars grants their allSurvivorBonusAtkPct globally.
            if (module != null && module.ownedSurvivors != null)
            {
                for (int i = 0; i < module.ownedSurvivors.Count; i++)
                {
                    SurvivorSaveEntry entry = module.ownedSurvivors[i];
                    if (entry == null || !entry.unlocked || entry.stars < 3)
                    {
                        continue;
                    }

                    SurvivorDefinitionSO def = GetDefinition(entry.survivorId);
                    if (def != null && def.allSurvivorBonusAtkPct > 0f)
                    {
                        accumulator.pctAtk += def.allSurvivorBonusAtkPct;
                    }
                }
            }
        }

        public bool HasRedDot()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null)
            {
                return false;
            }

            IReadOnlyList<SurvivorDefinitionSO> defs = AllDefinitions;
            for (int i = 0; i < defs.Count; i++)
            {
                SurvivorDefinitionSO def = defs[i];
                if (def != null && !string.IsNullOrEmpty(def.survivorId) && CanUnlock(def.survivorId))
                {
                    return true;
                }
            }

            string activeId = SelectedSurvivorId;
            if (CanStarUp(activeId) || CanUpgradeLevel(activeId))
            {
                return true;
            }

            return false;
        }

        private static SurvivorModuleSave GetSurvivorModule(bool createIfMissing)
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null)
            {
                return null;
            }

            if (save.Data.survivorModule == null)
            {
                if (!createIfMissing)
                {
                    return null;
                }

                save.Data.survivorModule = new SurvivorModuleSave();
            }

            if (save.Data.survivorModule.ownedSurvivors == null)
            {
                save.Data.survivorModule.ownedSurvivors = new List<SurvivorSaveEntry>();
            }

            return save.Data.survivorModule;
        }

        private static void EnsureDefaultSurvivorEntry(SurvivorModuleSave module)
        {
            if (module == null)
            {
                return;
            }

            if (module.ownedSurvivors == null)
            {
                module.ownedSurvivors = new List<SurvivorSaveEntry>();
            }

            SurvivorSaveEntry commonEntry = FindEntry(module.ownedSurvivors, DefaultSurvivorId);
            if (commonEntry == null)
            {
                commonEntry = new SurvivorSaveEntry
                {
                    survivorId = DefaultSurvivorId,
                    unlocked = true,
                    level = 1,
                    stars = 1,
                    shards = 0
                };
                module.ownedSurvivors.Add(commonEntry);
            }
            else
            {
                commonEntry.unlocked = true;
                if (commonEntry.level < 1)
                {
                    commonEntry.level = 1;
                }

                if (commonEntry.stars < 1)
                {
                    commonEntry.stars = 1;
                }
            }

            if (string.IsNullOrEmpty(module.selectedSurvivorId))
            {
                module.selectedSurvivorId = DefaultSurvivorId;
            }
            else
            {
                SurvivorSaveEntry selected = FindEntry(module.ownedSurvivors, module.selectedSurvivorId);
                if (selected == null || !selected.unlocked)
                {
                    module.selectedSurvivorId = DefaultSurvivorId;
                }
            }
        }

        private static SurvivorSaveEntry FindEntry(List<SurvivorSaveEntry> entries, string survivorId)
        {
            if (entries == null || string.IsNullOrEmpty(survivorId))
            {
                return null;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                SurvivorSaveEntry entry = entries[i];
                if (entry != null && string.Equals(entry.survivorId, survivorId, StringComparison.Ordinal))
                {
                    return entry;
                }
            }

            return null;
        }

        private static SurvivorSaveEntry GetOrCreateEntry(SurvivorModuleSave module, string survivorId)
        {
            SurvivorSaveEntry existing = FindEntry(module.ownedSurvivors, survivorId);
            if (existing != null)
            {
                if (existing.level < 1) existing.level = 1;
                if (existing.stars < 1) existing.stars = 1;
                return existing;
            }

            bool isStarter = string.Equals(survivorId, DefaultSurvivorId, StringComparison.Ordinal);
            SurvivorSaveEntry created = new SurvivorSaveEntry
            {
                survivorId = survivorId,
                unlocked = isStarter,
                level = 1,
                stars = 1,
                shards = 0
            };
            module.ownedSurvivors.Add(created);
            return created;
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
    }
}
