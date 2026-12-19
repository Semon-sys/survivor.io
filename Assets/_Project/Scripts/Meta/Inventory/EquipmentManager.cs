using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Manages the player's 6 equipped gear slots, unlimited bag storage,
    /// leveling, 100% free level-down refunds, safe 3-into-1 merging,
    /// deterministic stat contribution, and red-dot notifications.
    /// </summary>
    public class EquipmentManager : MonoBehaviour, IEquipmentService
    {
        private static readonly EquipmentInstanceData[] EmptyItems = Array.Empty<EquipmentInstanceData>();

        private const int BaseUpgradeGoldCost = 100;
        private const int GoldCostPerLevel = 80;
        private const int BaseUpgradeDesignCost = 1;
        private const int LevelsPerExtraDesign = 3;
        private const float SGradeStatMultiplier = 1.25f;
        private const float FallbackBaseStat = 20f;
        private const float FallbackStatPerLevel = 4f;
        private const int MaxBatchMergeIterations = 10000;

        private readonly Dictionary<MergeGroupKey, int> _mergeCountScratch = new Dictionary<MergeGroupKey, int>(32);
        private readonly Dictionary<MergeGroupKey, List<EquipmentInstanceData>> _mergeGroupsScratch =
            new Dictionary<MergeGroupKey, List<EquipmentInstanceData>>(32);
        private readonly Stack<List<EquipmentInstanceData>> _listPool = new Stack<List<EquipmentInstanceData>>(16);

        private IStatAggregator _registeredStats;
        private IRedDotRegistry _registeredRedDots;
        private int _batchDepth;
        private bool _batchDirty;
        private bool _batchStatsDirty;
        private bool _batchSaveImmediate;

        public string ProviderId => "EquipmentManager";
        ItemCategory IStatProvider.Category => ItemCategory.Equipment;
        RedDotCategory IRedDotProvider.Category => RedDotCategory.Equipment;

        public IReadOnlyList<EquipmentInstanceData> OwnedItems
        {
            get
            {
                EquipmentInventorySave inv = GetInventorySave();
                return inv != null ? inv.ownedItems : EmptyItems;
            }
        }

        private void Awake()
        {
            if (MetaServices.Equipment == null)
            {
                MetaServices.Equipment = this;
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

            if (ReferenceEquals(MetaServices.Equipment, this))
            {
                MetaServices.Equipment = null;
            }
        }

        /// <summary>
        /// Idempotently registers this manager on MetaServices, StatAggregator, and RedDotRegistry,
        /// and repairs any stale inventory container state. Safe to invoke from AppBootstrap.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Equipment is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.Equipment = this;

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

            EnsureInventoryIntegrity();
        }

        public EquipmentInstanceData GetEquippedItem(EquipmentSlot slot)
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return null;
            }

            int idx = (int)slot;
            if (idx < 0 || idx >= inv.equippedInstanceIds.Length)
            {
                return null;
            }

            string equippedId = inv.equippedInstanceIds[idx];
            if (string.IsNullOrEmpty(equippedId))
            {
                return null;
            }

            return FindItemInList(inv.ownedItems, equippedId);
        }

        public EquipmentInstanceData GetItemByInstanceId(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId))
            {
                return null;
            }

            EquipmentInventorySave inv = GetInventorySave();
            return inv != null ? FindItemInList(inv.ownedItems, instanceId) : null;
        }

        public EquipmentItemSO GetDefinition(string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || MetaServices.Database == null)
            {
                return null;
            }

            return MetaServices.Database.FindEquipment(itemId);
        }

        public EquipmentInstanceData AddEquipment(string itemId, ItemRarity rarity, bool autoEquipIfEmpty = false)
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null || string.IsNullOrEmpty(itemId))
            {
                return null;
            }

            EquipmentItemSO def = GetDefinition(itemId);
            if (def == null)
            {
                Debug.LogWarning($"[EquipmentManager] Cannot add unknown equipment itemId '{itemId}'.");
                return null;
            }

            var instance = new EquipmentInstanceData
            {
                instanceId = Guid.NewGuid().ToString("N"),
                itemId = def.itemId,
                slot = def.slot,
                rarity = rarity,
                grade = def.grade,
                level = 1,
                investedGold = 0,
                investedDesigns = 0
            };

            inv.ownedItems.Add(instance);

            bool equippedNow = false;
            if (autoEquipIfEmpty)
            {
                int slotIdx = (int)instance.slot;
                if (slotIdx >= 0 && slotIdx < inv.equippedInstanceIds.Length &&
                    string.IsNullOrEmpty(inv.equippedInstanceIds[slotIdx]))
                {
                    inv.equippedInstanceIds[slotIdx] = instance.instanceId;
                    equippedNow = true;
                }
            }

            NotifyInventoryChanged(recalculateStats: equippedNow, saveImmediately: true);
            return instance;
        }

        public bool Equip(string instanceId)
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null || string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            EquipmentInstanceData item = FindItemInList(inv.ownedItems, instanceId);
            if (item == null)
            {
                return false;
            }

            int slotIdx = (int)item.slot;
            if (slotIdx < 0 || slotIdx >= inv.equippedInstanceIds.Length)
            {
                return false;
            }

            if (string.Equals(inv.equippedInstanceIds[slotIdx], item.instanceId, StringComparison.Ordinal))
            {
                return true;
            }

            inv.equippedInstanceIds[slotIdx] = item.instanceId;
            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool Unequip(EquipmentSlot slot)
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return false;
            }

            int slotIdx = (int)slot;
            if (slotIdx < 0 || slotIdx >= inv.equippedInstanceIds.Length)
            {
                return false;
            }

            if (string.IsNullOrEmpty(inv.equippedInstanceIds[slotIdx]))
            {
                return false;
            }

            inv.equippedInstanceIds[slotIdx] = string.Empty;
            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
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
            if (_batchDepth == 0 && _batchDirty)
            {
                bool recalc = _batchStatsDirty;
                bool saveImmediate = _batchSaveImmediate;
                _batchDirty = false;
                _batchStatsDirty = false;
                _batchSaveImmediate = false;
                NotifyInventoryChanged(recalculateStats: recalc, saveImmediately: saveImmediate);
            }
        }

        public int EquipBestAll()
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null || inv.ownedItems == null || inv.ownedItems.Count == 0)
            {
                return 0;
            }

            int changedCount = 0;
            for (int slotIdx = 0; slotIdx < MetaSlotUtility.EquipmentSlotCount; slotIdx++)
            {
                EquipmentSlot slot = (EquipmentSlot)slotIdx;
                EquipmentInstanceData best = null;

                for (int i = 0; i < inv.ownedItems.Count; i++)
                {
                    EquipmentInstanceData candidate = inv.ownedItems[i];
                    if (candidate == null || candidate.slot != slot)
                    {
                        continue;
                    }

                    if (best == null || IsBetterEquipmentCandidate(candidate, best))
                    {
                        best = candidate;
                    }
                }

                if (best != null && !string.Equals(inv.equippedInstanceIds[slotIdx], best.instanceId, StringComparison.Ordinal))
                {
                    inv.equippedInstanceIds[slotIdx] = best.instanceId;
                    changedCount++;
                }
            }

            if (changedCount > 0)
            {
                NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            }

            return changedCount;
        }

        private bool IsBetterEquipmentCandidate(EquipmentInstanceData candidate, EquipmentInstanceData currentBest)
        {
            int rarityCmp = ((int)candidate.rarity).CompareTo((int)currentBest.rarity);
            if (rarityCmp != 0)
            {
                return rarityCmp > 0;
            }

            int gradeCmp = ((int)candidate.grade).CompareTo((int)currentBest.grade);
            if (gradeCmp != 0)
            {
                return gradeCmp > 0;
            }

            int levelCmp = candidate.level.CompareTo(currentBest.level);
            if (levelCmp != 0)
            {
                return levelCmp > 0;
            }

            float statCmp = ComputeItemStatValue(candidate) - ComputeItemStatValue(currentBest);
            if (!Mathf.Approximately(statCmp, 0f))
            {
                return statCmp > 0f;
            }

            return IsEquipped(candidate.instanceId) && !IsEquipped(currentBest.instanceId);
        }

        public bool IsEquipped(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return false;
            }

            string[] equipped = inv.equippedInstanceIds;
            for (int i = 0; i < equipped.Length; i++)
            {
                if (string.Equals(equipped[i], instanceId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public int GetUpgradeGoldCost(EquipmentInstanceData item)
        {
            if (item == null)
            {
                return 0;
            }

            int level = Mathf.Max(1, item.level);
            return BaseUpgradeGoldCost + (level - 1) * GoldCostPerLevel;
        }

        public int GetUpgradeDesignCost(EquipmentInstanceData item)
        {
            if (item == null)
            {
                return 0;
            }

            int level = Mathf.Max(1, item.level);
            return BaseUpgradeDesignCost + (level - 1) / LevelsPerExtraDesign;
        }

        public bool CanUpgrade(string instanceId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null)
            {
                return false;
            }

            EquipmentInstanceData item = GetItemByInstanceId(instanceId);
            if (item == null)
            {
                return false;
            }

            int maxLevel = MetaSlotUtility.GetRarityMaxLevel(item.rarity);
            if (item.level >= maxLevel)
            {
                return false;
            }

            int goldCost = GetUpgradeGoldCost(item);
            int designCost = GetUpgradeDesignCost(item);
            CurrencyType designCurrency = MetaSlotUtility.GetDesignCurrency(item.slot);

            return save.GetCurrency(CurrencyType.Gold) >= goldCost
                && save.GetCurrency(designCurrency) >= designCost;
        }

        public bool TryUpgrade(string instanceId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null)
            {
                return false;
            }

            EquipmentInstanceData item = GetItemByInstanceId(instanceId);
            if (item == null)
            {
                return false;
            }

            int maxLevel = MetaSlotUtility.GetRarityMaxLevel(item.rarity);
            if (item.level >= maxLevel)
            {
                return false;
            }

            int goldCost = GetUpgradeGoldCost(item);
            int designCost = GetUpgradeDesignCost(item);
            CurrencyType designCurrency = MetaSlotUtility.GetDesignCurrency(item.slot);

            if (save.GetCurrency(CurrencyType.Gold) < goldCost || save.GetCurrency(designCurrency) < designCost)
            {
                return false;
            }

            if (!save.TrySpendCurrency(CurrencyType.Gold, goldCost))
            {
                return false;
            }

            if (!save.TrySpendCurrency(designCurrency, designCost))
            {
                // Roll back gold if spending designs failed unexpectedly.
                save.AddCurrency(CurrencyType.Gold, goldCost);
                return false;
            }

            item.level = Mathf.Max(1, item.level) + 1;
            item.investedGold += goldCost;
            item.investedDesigns += designCost;

            MetaServices.Missions?.ReportProgress(MissionType.UpgradeGear, 1);
            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool CanLevelDown(string instanceId)
        {
            EquipmentInstanceData item = GetItemByInstanceId(instanceId);
            if (item == null)
            {
                return false;
            }

            return item.level > 1 || item.investedGold > 0 || item.investedDesigns > 0;
        }

        public bool TryLevelDown(string instanceId, out int refundedGold, out int refundedDesigns)
        {
            refundedGold = 0;
            refundedDesigns = 0;

            ISaveService save = MetaServices.Save;
            if (save == null)
            {
                return false;
            }

            EquipmentInstanceData item = GetItemByInstanceId(instanceId);
            if (item == null || (item.level <= 1 && item.investedGold <= 0 && item.investedDesigns <= 0))
            {
                return false;
            }

            refundedGold = Mathf.Max(0, item.investedGold);
            refundedDesigns = Mathf.Max(0, item.investedDesigns);

            item.level = 1;
            item.investedGold = 0;
            item.investedDesigns = 0;

            if (refundedGold > 0)
            {
                save.AddCurrency(CurrencyType.Gold, refundedGold);
            }

            if (refundedDesigns > 0)
            {
                CurrencyType designCurrency = MetaSlotUtility.GetDesignCurrency(item.slot);
                save.AddCurrency(designCurrency, refundedDesigns);
            }

            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool CanMerge(string primaryInstanceId, string fodderAId, string fodderBId)
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return false;
            }

            return TryResolveMergeCandidates(
                inv,
                primaryInstanceId,
                fodderAId,
                fodderBId,
                out _,
                out _,
                out _);
        }

        public bool TryMerge(
            string primaryInstanceId,
            string fodderAId,
            string fodderBId,
            out int refundedGold,
            out int refundedDesigns)
        {
            return TryMergeInternal(
                primaryInstanceId,
                fodderAId,
                fodderBId,
                out refundedGold,
                out refundedDesigns,
                notify: true);
        }

        public int MergeAllLowTiers(out int totalRefundedGold, out int totalRefundedDesigns)
        {
            totalRefundedGold = 0;
            totalRefundedDesigns = 0;

            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null || inv.ownedItems.Count < 3)
            {
                return 0;
            }

            int totalMerges = 0;
            int safetyGuard = 0;

            while (safetyGuard++ < MaxBatchMergeIterations)
            {
                bool mergedInPass = false;
                BuildMergeGroups(inv.ownedItems, lowTiersOnly: true);

                try
                {
                    foreach (KeyValuePair<MergeGroupKey, List<EquipmentInstanceData>> kvp in _mergeGroupsScratch)
                    {
                        List<EquipmentInstanceData> group = kvp.Value;
                        if (group.Count < 3)
                        {
                            continue;
                        }

                        // Prefer equipped item first, then highest level, then highest investment as primary.
                        group.Sort(CompareMergePrimaryPriority);

                        EquipmentInstanceData primary = group[0];
                        // Consume lowest-priority (unequipped / lowest level) copies as fodder first.
                        EquipmentInstanceData fodderA = group[group.Count - 1];
                        EquipmentInstanceData fodderB = group[group.Count - 2];

                        if (TryMergeInternal(
                            primary.instanceId,
                            fodderA.instanceId,
                            fodderB.instanceId,
                            out int stepGold,
                            out int stepDesigns,
                            notify: false))
                        {
                            totalRefundedGold += stepGold;
                            totalRefundedDesigns += stepDesigns;
                            totalMerges++;
                            mergedInPass = true;
                            // Re-bucket on next pass so promoted items can cascade (e.g. 3 Good -> 1 Better).
                            break;
                        }
                    }
                }
                finally
                {
                    ReleaseMergeGroups();
                }

                if (!mergedInPass)
                {
                    break;
                }
            }

            if (totalMerges > 0)
            {
                NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            }

            return totalMerges;
        }

        public float ComputeItemStatValue(EquipmentInstanceData item)
        {
            if (item == null)
            {
                return 0f;
            }

            EquipmentItemSO def = GetDefinition(item.itemId);
            float baseStat = def != null ? def.baseStatValue : FallbackBaseStat;
            float perLevel = def != null ? def.statPerLevel : FallbackStatPerLevel;
            int level = Mathf.Max(1, item.level);

            float rarityMultiplier = MetaSlotUtility.GetRarityStatMultiplier(item.rarity);
            float gradeMultiplier = item.grade == ItemGrade.SGrade ? SGradeStatMultiplier : 1.0f;

            return (baseStat + (level - 1) * perLevel) * rarityMultiplier * gradeMultiplier;
        }

        public static float GetRarityBonusPct(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Better: return 0.05f;
                case ItemRarity.Excellent: return 0.10f; // +5% over Better
                case ItemRarity.Epic: return 0.20f;      // +10% over Excellent
                case ItemRarity.Legend: return 0.35f;    // +15% over Epic
                default: return 0f;
            }
        }

        public void ContributeStats(ref PlayerMetaStats accumulator)
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return;
            }

            for (int i = 0; i < MetaSlotUtility.EquipmentSlotCount; i++)
            {
                EquipmentInstanceData item = GetEquippedItem((EquipmentSlot)i);
                if (item == null)
                {
                    continue;
                }

                EquipmentItemSO def = GetDefinition(item.itemId);
                float statValue = ComputeItemStatValue(item);
                bool isAttackSlot = MetaSlotUtility.IsAttackSlot(item.slot);

                if (isAttackSlot)
                {
                    accumulator.flatAtk += statValue;
                }
                else
                {
                    accumulator.flatHp += statValue;
                }

                if (item.slot == EquipmentSlot.Weapon && def != null)
                {
                    accumulator.startingWeaponId = def.gameplayWeaponId;
                }

                float rarityPct = GetRarityBonusPct(item.rarity);
                if (rarityPct > 0f)
                {
                    if (isAttackSlot)
                    {
                        accumulator.pctAtk += rarityPct;
                    }
                    else
                    {
                        accumulator.pctHp += rarityPct;
                    }
                }

                if (item.rarity >= ItemRarity.Excellent && def != null)
                {
                    accumulator.critChance += def.bonusCritChance;
                    accumulator.moveSpeedPct += def.bonusMoveSpeedPct;
                }
            }
        }

        public void GetSortedInventory(List<EquipmentInstanceData> output, EquipmentSortMode sortMode)
        {
            if (output == null)
            {
                return;
            }

            output.Clear();

            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null || inv.ownedItems.Count == 0)
            {
                return;
            }

            for (int i = 0; i < inv.ownedItems.Count; i++)
            {
                if (inv.ownedItems[i] != null)
                {
                    output.Add(inv.ownedItems[i]);
                }
            }

            switch (sortMode)
            {
                case EquipmentSortMode.BySlot:
                    output.Sort(CompareBySlot);
                    break;
                case EquipmentSortMode.ByLevel:
                    output.Sort(CompareByLevel);
                    break;
                case EquipmentSortMode.ByRarity:
                default:
                    output.Sort(CompareByRarity);
                    break;
            }
        }

        public bool HasRedDot()
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return false;
            }

            // 1. Any equipped item can be upgraded right now.
            for (int i = 0; i < MetaSlotUtility.EquipmentSlotCount; i++)
            {
                EquipmentInstanceData equipped = GetEquippedItem((EquipmentSlot)i);
                if (equipped != null && CanUpgrade(equipped.instanceId))
                {
                    return true;
                }
            }

            // 2. Any group of 3+ identical items below Legend can be merged.
            return HasAnyMergeableGroup(lowTiersOnly: false);
        }

        /// <summary>
        /// Helper for UI / tests: checks whether at least one valid 3-item merge group exists.
        /// </summary>
        public bool HasAnyMergeableGroup(bool lowTiersOnly = false)
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null || inv.ownedItems.Count < 3)
            {
                return false;
            }

            _mergeCountScratch.Clear();
            ItemRarity maxMergeable = lowTiersOnly ? ItemRarity.Better : ItemRarity.Epic;

            for (int i = 0; i < inv.ownedItems.Count; i++)
            {
                EquipmentInstanceData item = inv.ownedItems[i];
                if (item == null || item.rarity > maxMergeable || item.rarity >= ItemRarity.Legend)
                {
                    continue;
                }

                var key = new MergeGroupKey(item.itemId, item.slot, item.rarity, item.grade);
                int count = _mergeCountScratch.TryGetValue(key, out int existing) ? existing + 1 : 1;
                if (count >= 3)
                {
                    _mergeCountScratch.Clear();
                    return true;
                }

                _mergeCountScratch[key] = count;
            }

            _mergeCountScratch.Clear();
            return false;
        }

        /// <summary>
        /// Helper for UI / tests: locates two valid unequipped/lowest-level fodder items matching primaryInstanceId.
        /// </summary>
        public bool TryFindMergeFodder(string primaryInstanceId, out string fodderAId, out string fodderBId)
        {
            fodderAId = null;
            fodderBId = null;

            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null || string.IsNullOrEmpty(primaryInstanceId))
            {
                return false;
            }

            EquipmentInstanceData primary = FindItemInList(inv.ownedItems, primaryInstanceId);
            if (primary == null || primary.rarity >= ItemRarity.Legend)
            {
                return false;
            }

            List<EquipmentInstanceData> candidates = RentList();
            try
            {
                for (int i = 0; i < inv.ownedItems.Count; i++)
                {
                    EquipmentInstanceData item = inv.ownedItems[i];
                    if (item == null || ReferenceEquals(item, primary))
                    {
                        continue;
                    }

                    if (string.Equals(item.instanceId, primary.instanceId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (AreMergeCompatible(primary, item))
                    {
                        candidates.Add(item);
                    }
                }

                if (candidates.Count < 2)
                {
                    return false;
                }

                // Prefer consuming unequipped, lowest-level copies first.
                candidates.Sort(CompareMergePrimaryPriority);
                fodderAId = candidates[candidates.Count - 1].instanceId;
                fodderBId = candidates[candidates.Count - 2].instanceId;
                return true;
            }
            finally
            {
                ReturnList(candidates);
            }
        }

        private bool TryMergeInternal(
            string primaryInstanceId,
            string fodderAId,
            string fodderBId,
            out int refundedGold,
            out int refundedDesigns,
            bool notify)
        {
            refundedGold = 0;
            refundedDesigns = 0;

            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return false;
            }

            if (!TryResolveMergeCandidates(
                inv,
                primaryInstanceId,
                fodderAId,
                fodderBId,
                out EquipmentInstanceData primary,
                out EquipmentInstanceData fodderA,
                out EquipmentInstanceData fodderB))
            {
                return false;
            }

            // Edge-case protection: if either fodder item was equipped, swap the slot cleanly to primary
            // so the player never loses their equipped gear or retains a dangling equipped instanceId.
            int slotIdx = (int)primary.slot;
            string[] equipped = inv.equippedInstanceIds;
            for (int i = 0; i < equipped.Length; i++)
            {
                if (string.Equals(equipped[i], fodderA.instanceId, StringComparison.Ordinal) ||
                    string.Equals(equipped[i], fodderB.instanceId, StringComparison.Ordinal))
                {
                    equipped[i] = i == slotIdx ? primary.instanceId : string.Empty;
                }
            }

            // Refund 100% of invested Gold and Slot Designs from consumed fodder items.
            refundedGold = Mathf.Max(0, fodderA.investedGold) + Mathf.Max(0, fodderB.investedGold);
            refundedDesigns = Mathf.Max(0, fodderA.investedDesigns) + Mathf.Max(0, fodderB.investedDesigns);

            ISaveService save = MetaServices.Save;
            if (save != null)
            {
                if (refundedGold > 0)
                {
                    save.AddCurrency(CurrencyType.Gold, refundedGold);
                }

                if (refundedDesigns > 0)
                {
                    CurrencyType designCurrency = MetaSlotUtility.GetDesignCurrency(primary.slot);
                    save.AddCurrency(designCurrency, refundedDesigns);
                }
            }

            // Promote primary rarity in-place: preserves primary.instanceId, level, investedGold, investedDesigns,
            // and its equipped slot reference in equippedInstanceIds[(int)slot].
            primary.rarity = (ItemRarity)((int)primary.rarity + 1);

            // Remove consumed fodder instances.
            inv.ownedItems.Remove(fodderA);
            inv.ownedItems.Remove(fodderB);

            if (notify)
            {
                NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            }

            return true;
        }

        private static bool TryResolveMergeCandidates(
            EquipmentInventorySave inv,
            string primaryInstanceId,
            string fodderAId,
            string fodderBId,
            out EquipmentInstanceData primary,
            out EquipmentInstanceData fodderA,
            out EquipmentInstanceData fodderB)
        {
            primary = null;
            fodderA = null;
            fodderB = null;

            if (string.IsNullOrEmpty(primaryInstanceId) ||
                string.IsNullOrEmpty(fodderAId) ||
                string.IsNullOrEmpty(fodderBId))
            {
                return false;
            }

            // Never allow merging an item with itself or duplicating fodder IDs.
            if (string.Equals(primaryInstanceId, fodderAId, StringComparison.Ordinal) ||
                string.Equals(primaryInstanceId, fodderBId, StringComparison.Ordinal) ||
                string.Equals(fodderAId, fodderBId, StringComparison.Ordinal))
            {
                return false;
            }

            primary = FindItemInList(inv.ownedItems, primaryInstanceId);
            fodderA = FindItemInList(inv.ownedItems, fodderAId);
            fodderB = FindItemInList(inv.ownedItems, fodderBId);

            if (primary == null || fodderA == null || fodderB == null)
            {
                return false;
            }

            if (ReferenceEquals(primary, fodderA) ||
                ReferenceEquals(primary, fodderB) ||
                ReferenceEquals(fodderA, fodderB))
            {
                return false;
            }

            if (primary.rarity >= ItemRarity.Legend)
            {
                return false;
            }

            return AreMergeCompatible(primary, fodderA) && AreMergeCompatible(primary, fodderB);
        }

        private static bool AreMergeCompatible(EquipmentInstanceData a, EquipmentInstanceData b)
        {
            return a != null
                && b != null
                && a.slot == b.slot
                && a.rarity == b.rarity
                && a.grade == b.grade
                && string.Equals(a.itemId, b.itemId, StringComparison.Ordinal);
        }

        private void BuildMergeGroups(List<EquipmentInstanceData> items, bool lowTiersOnly)
        {
            ReleaseMergeGroups();

            ItemRarity maxMergeable = lowTiersOnly ? ItemRarity.Better : ItemRarity.Epic;
            for (int i = 0; i < items.Count; i++)
            {
                EquipmentInstanceData item = items[i];
                if (item == null || item.rarity > maxMergeable || item.rarity >= ItemRarity.Legend)
                {
                    continue;
                }

                var key = new MergeGroupKey(item.itemId, item.slot, item.rarity, item.grade);
                if (!_mergeGroupsScratch.TryGetValue(key, out List<EquipmentInstanceData> group))
                {
                    group = RentList();
                    _mergeGroupsScratch[key] = group;
                }

                group.Add(item);
            }
        }

        private void ReleaseMergeGroups()
        {
            foreach (KeyValuePair<MergeGroupKey, List<EquipmentInstanceData>> kvp in _mergeGroupsScratch)
            {
                ReturnList(kvp.Value);
            }

            _mergeGroupsScratch.Clear();
        }

        private List<EquipmentInstanceData> RentList()
        {
            if (_listPool.Count > 0)
            {
                List<EquipmentInstanceData> list = _listPool.Pop();
                list.Clear();
                return list;
            }

            return new List<EquipmentInstanceData>(8);
        }

        private void ReturnList(List<EquipmentInstanceData> list)
        {
            if (list == null)
            {
                return;
            }

            list.Clear();
            _listPool.Push(list);
        }

        private int CompareMergePrimaryPriority(EquipmentInstanceData a, EquipmentInstanceData b)
        {
            bool aEquipped = IsEquipped(a.instanceId);
            bool bEquipped = IsEquipped(b.instanceId);
            if (aEquipped != bEquipped)
            {
                return aEquipped ? -1 : 1;
            }

            int levelCmp = b.level.CompareTo(a.level);
            if (levelCmp != 0)
            {
                return levelCmp;
            }

            int aInvested = a.investedGold + a.investedDesigns;
            int bInvested = b.investedGold + b.investedDesigns;
            int investedCmp = bInvested.CompareTo(aInvested);
            if (investedCmp != 0)
            {
                return investedCmp;
            }

            return string.CompareOrdinal(a.instanceId, b.instanceId);
        }

        private int CompareByRarity(EquipmentInstanceData a, EquipmentInstanceData b)
        {
            bool aEquipped = IsEquipped(a.instanceId);
            bool bEquipped = IsEquipped(b.instanceId);
            if (aEquipped != bEquipped)
            {
                return aEquipped ? -1 : 1;
            }

            int rarityCmp = ((int)b.rarity).CompareTo((int)a.rarity);
            if (rarityCmp != 0)
            {
                return rarityCmp;
            }

            int gradeCmp = ((int)b.grade).CompareTo((int)a.grade);
            if (gradeCmp != 0)
            {
                return gradeCmp;
            }

            int levelCmp = b.level.CompareTo(a.level);
            if (levelCmp != 0)
            {
                return levelCmp;
            }

            int slotCmp = ((int)a.slot).CompareTo((int)b.slot);
            if (slotCmp != 0)
            {
                return slotCmp;
            }

            int idCmp = string.CompareOrdinal(a.itemId, b.itemId);
            return idCmp != 0 ? idCmp : string.CompareOrdinal(a.instanceId, b.instanceId);
        }

        private int CompareBySlot(EquipmentInstanceData a, EquipmentInstanceData b)
        {
            int slotCmp = ((int)a.slot).CompareTo((int)b.slot);
            if (slotCmp != 0)
            {
                return slotCmp;
            }

            int rarityCmp = ((int)b.rarity).CompareTo((int)a.rarity);
            if (rarityCmp != 0)
            {
                return rarityCmp;
            }

            bool aEquipped = IsEquipped(a.instanceId);
            bool bEquipped = IsEquipped(b.instanceId);
            if (aEquipped != bEquipped)
            {
                return aEquipped ? -1 : 1;
            }

            int gradeCmp = ((int)b.grade).CompareTo((int)a.grade);
            if (gradeCmp != 0)
            {
                return gradeCmp;
            }

            int levelCmp = b.level.CompareTo(a.level);
            if (levelCmp != 0)
            {
                return levelCmp;
            }

            return string.CompareOrdinal(a.instanceId, b.instanceId);
        }

        private int CompareByLevel(EquipmentInstanceData a, EquipmentInstanceData b)
        {
            int levelCmp = b.level.CompareTo(a.level);
            if (levelCmp != 0)
            {
                return levelCmp;
            }

            int rarityCmp = ((int)b.rarity).CompareTo((int)a.rarity);
            if (rarityCmp != 0)
            {
                return rarityCmp;
            }

            bool aEquipped = IsEquipped(a.instanceId);
            bool bEquipped = IsEquipped(b.instanceId);
            if (aEquipped != bEquipped)
            {
                return aEquipped ? -1 : 1;
            }

            int gradeCmp = ((int)b.grade).CompareTo((int)a.grade);
            if (gradeCmp != 0)
            {
                return gradeCmp;
            }

            int slotCmp = ((int)a.slot).CompareTo((int)b.slot);
            if (slotCmp != 0)
            {
                return slotCmp;
            }

            return string.CompareOrdinal(a.instanceId, b.instanceId);
        }

        private EquipmentInventorySave GetInventorySave()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || save.Data == null)
            {
                return null;
            }

            if (save.Data.inventory == null)
            {
                save.Data.inventory = new EquipmentInventorySave();
            }

            EquipmentInventorySave inv = save.Data.inventory;
            if (inv.ownedItems == null)
            {
                inv.ownedItems = new List<EquipmentInstanceData>();
            }

            if (inv.equippedInstanceIds == null || inv.equippedInstanceIds.Length != MetaSlotUtility.EquipmentSlotCount)
            {
                string[] resized = new string[MetaSlotUtility.EquipmentSlotCount];
                if (inv.equippedInstanceIds != null)
                {
                    int copyLen = Mathf.Min(inv.equippedInstanceIds.Length, resized.Length);
                    Array.Copy(inv.equippedInstanceIds, resized, copyLen);
                }

                inv.equippedInstanceIds = resized;
            }

            return inv;
        }

        private void EnsureInventoryIntegrity()
        {
            EquipmentInventorySave inv = GetInventorySave();
            if (inv == null)
            {
                return;
            }

            for (int i = inv.ownedItems.Count - 1; i >= 0; i--)
            {
                EquipmentInstanceData item = inv.ownedItems[i];
                if (item == null)
                {
                    inv.ownedItems.RemoveAt(i);
                    continue;
                }

                if (string.IsNullOrEmpty(item.instanceId))
                {
                    item.instanceId = Guid.NewGuid().ToString("N");
                }

                if (item.level < 1)
                {
                    item.level = 1;
                }

                if (item.investedGold < 0)
                {
                    item.investedGold = 0;
                }

                if (item.investedDesigns < 0)
                {
                    item.investedDesigns = 0;
                }
            }

            for (int slotIdx = 0; slotIdx < inv.equippedInstanceIds.Length; slotIdx++)
            {
                string equippedId = inv.equippedInstanceIds[slotIdx];
                if (string.IsNullOrEmpty(equippedId))
                {
                    continue;
                }

                EquipmentInstanceData item = FindItemInList(inv.ownedItems, equippedId);
                if (item == null || (int)item.slot != slotIdx)
                {
                    inv.equippedInstanceIds[slotIdx] = string.Empty;
                }
            }
        }

        private static EquipmentInstanceData FindItemInList(List<EquipmentInstanceData> list, string instanceId)
        {
            if (list == null || string.IsNullOrEmpty(instanceId))
            {
                return null;
            }

            for (int i = 0; i < list.Count; i++)
            {
                EquipmentInstanceData item = list[i];
                if (item != null && string.Equals(item.instanceId, instanceId, StringComparison.Ordinal))
                {
                    return item;
                }
            }

            return null;
        }

        private void NotifyInventoryChanged(bool recalculateStats, bool saveImmediately)
        {
            if (_batchDepth > 0)
            {
                _batchDirty = true;
                if (recalculateStats)
                {
                    _batchStatsDirty = true;
                }

                if (saveImmediately)
                {
                    _batchSaveImmediate = true;
                }

                return;
            }

            if (recalculateStats)
            {
                MetaServices.Stats?.Recalculate();
            }

            MetaEvents.RaiseInventoryChanged();

            if (MetaServices.Save != null)
            {
                MetaServices.Save.MarkDirty(saveImmediately);
            }

            MetaServices.RedDots?.RefreshAll();
        }

        private readonly struct MergeGroupKey : IEquatable<MergeGroupKey>
        {
            public readonly string ItemId;
            public readonly EquipmentSlot Slot;
            public readonly ItemRarity Rarity;
            public readonly ItemGrade Grade;

            public MergeGroupKey(string itemId, EquipmentSlot slot, ItemRarity rarity, ItemGrade grade)
            {
                ItemId = itemId ?? string.Empty;
                Slot = slot;
                Rarity = rarity;
                Grade = grade;
            }

            public bool Equals(MergeGroupKey other)
            {
                return Slot == other.Slot
                    && Rarity == other.Rarity
                    && Grade == other.Grade
                    && string.Equals(ItemId, other.ItemId, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is MergeGroupKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.Ordinal.GetHashCode(ItemId);
                    hash = (hash * 397) ^ (int)Slot;
                    hash = (hash * 397) ^ (int)Rarity;
                    hash = (hash * 397) ^ (int)Grade;
                    return hash;
                }
            }
        }
    }
}
