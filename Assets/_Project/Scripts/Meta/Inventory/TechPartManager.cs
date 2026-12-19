using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Manages Tech Parts across 3 Attack slots and 3 Defense slots: ownership, slotting,
    /// safe 3-into-1 rarity merging (preserving primary instanceId & slotted state),
    /// ATK/HP stat & weapon resonance MetaSkillModifier contribution, and red-dot notifications.
    /// </summary>
    public class TechPartManager : MonoBehaviour, ITechPartService
    {
        public const int AttackSlotCount = 3;
        public const int DefenseSlotCount = 3;

        private static readonly FutureModuleItemSave[] EmptyParts = Array.Empty<FutureModuleItemSave>();

        private const float FallbackBaseStat = 24f;
        private const float FallbackStatPerLevel = 5f;
        private const float FallbackBaseEffectMagnitude = 0.20f;
        private const int MaxBatchMergeIterations = 10000;

        private readonly Dictionary<MergeGroupKey, int> _mergeCountScratch = new Dictionary<MergeGroupKey, int>(16);
        private readonly Dictionary<MergeGroupKey, List<FutureModuleItemSave>> _mergeGroupsScratch =
            new Dictionary<MergeGroupKey, List<FutureModuleItemSave>>(16);
        private readonly Stack<List<FutureModuleItemSave>> _listPool = new Stack<List<FutureModuleItemSave>>(8);

        private IStatAggregator _registeredStats;
        private IRedDotRegistry _registeredRedDots;
        private int _batchDepth;
        private bool _batchDirty;
        private bool _batchStatsDirty;
        private bool _batchSaveImmediate;

        public string ProviderId => "TechPartManager";
        ItemCategory IStatProvider.Category => ItemCategory.TechPart;
        RedDotCategory IRedDotProvider.Category => RedDotCategory.TechParts;

        public IReadOnlyList<FutureModuleItemSave> OwnedParts
        {
            get
            {
                TechPartModuleSave module = GetTechModule();
                return module != null ? module.ownedParts : EmptyParts;
            }
        }

        private void Awake()
        {
            if (MetaServices.TechParts == null)
            {
                MetaServices.TechParts = this;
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

            if (ReferenceEquals(MetaServices.TechParts, this))
            {
                MetaServices.TechParts = null;
            }
        }

        /// <summary>
        /// Idempotently registers this manager on MetaServices, StatAggregator, and RedDotRegistry,
        /// unlocks Save.Data.techPartModule, ensures 3 Attack + 3 Defense slot arrays exist,
        /// and repairs any stale slot references.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.TechParts is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.TechParts = this;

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

            EnsureTechModuleIntegrity();
        }

        public FutureModuleItemSave GetSlottedPart(bool isAttackSlot, int slotIndex)
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null)
            {
                return null;
            }

            string[] slots = isAttackSlot ? module.attackSlotIds : module.defenseSlotIds;
            if (slots == null || slotIndex < 0 || slotIndex >= slots.Length)
            {
                return null;
            }

            string slottedId = slots[slotIndex];
            if (string.IsNullOrEmpty(slottedId))
            {
                return null;
            }

            return FindPartInList(module.ownedParts, slottedId);
        }

        public FutureModuleItemSave GetPartByInstanceId(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId))
            {
                return null;
            }

            TechPartModuleSave module = GetTechModule();
            return module != null ? FindPartInList(module.ownedParts, instanceId) : null;
        }

        public TechPartDefinitionSO GetDefinition(string partId)
        {
            if (string.IsNullOrEmpty(partId) || MetaServices.Database == null)
            {
                return null;
            }

            return MetaServices.Database.FindTechPart(partId);
        }

        public FutureModuleItemSave AddTechPart(string partId, ItemRarity rarity, bool autoEquipIfSlotFree = true)
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null || string.IsNullOrEmpty(partId))
            {
                return null;
            }

            TechPartDefinitionSO def = GetDefinition(partId);
            if (def == null && HasConfiguredTechDefinitions())
            {
                Debug.LogWarning($"[TechPartManager] Cannot add unknown tech partId '{partId}'.");
                return null;
            }

            module.unlocked = true;

            var instance = new FutureModuleItemSave
            {
                instanceId = Guid.NewGuid().ToString("N"),
                itemId = def != null ? def.partId : partId,
                rarity = rarity,
                level = 1,
                stars = 0,
                investedGold = 0,
                investedMaterials = 0
            };

            module.ownedParts.Add(instance);

            bool slottedNow = false;
            if (autoEquipIfSlotFree)
            {
                bool isAttack = IsAttackPart(instance);
                string[] slots = isAttack ? module.attackSlotIds : module.defenseSlotIds;

                if (!IsPartIdSlottedInArray(module, slots, instance.itemId))
                {
                    int emptySlot = FindFirstEmptySlot(module, slots);
                    if (emptySlot >= 0)
                    {
                        slots[emptySlot] = instance.instanceId;
                        slottedNow = true;
                    }
                }
            }

            NotifyInventoryChanged(recalculateStats: slottedNow, saveImmediately: true);
            return instance;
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

        public bool EquipTechPart(string instanceId)
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null || string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            FutureModuleItemSave part = FindPartInList(module.ownedParts, instanceId);
            if (part == null)
            {
                return false;
            }

            module.unlocked = true;

            if (IsSlotted(part.instanceId))
            {
                return true;
            }

            bool isAttack = IsAttackPart(part);
            string[] slots = isAttack ? module.attackSlotIds : module.defenseSlotIds;
            if (slots == null || slots.Length == 0)
            {
                return false;
            }

            // 1. Replace same partId if already slotted in this category.
            int samePartSlot = FindSlotIndexByPartId(module, slots, part.itemId);
            if (samePartSlot >= 0)
            {
                slots[samePartSlot] = part.instanceId;
            }
            else
            {
                // 2. Fill first empty slot, or replace last slot if full.
                int emptySlot = FindFirstEmptySlot(module, slots);
                int targetSlot = emptySlot >= 0 ? emptySlot : slots.Length - 1;
                slots[targetSlot] = part.instanceId;
            }

            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool UnequipTechPart(bool isAttackSlot, int slotIndex)
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null)
            {
                return false;
            }

            string[] slots = isAttackSlot ? module.attackSlotIds : module.defenseSlotIds;
            if (slots == null || slotIndex < 0 || slotIndex >= slots.Length)
            {
                return false;
            }

            if (string.IsNullOrEmpty(slots[slotIndex]))
            {
                return false;
            }

            slots[slotIndex] = string.Empty;
            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool IsSlotted(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            TechPartModuleSave module = GetTechModule();
            if (module == null)
            {
                return false;
            }

            return ContainsInstanceId(module.attackSlotIds, instanceId)
                || ContainsInstanceId(module.defenseSlotIds, instanceId);
        }

        public bool CanMergeTechPart(string primaryId, string fodderAId, string fodderBId)
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null)
            {
                return false;
            }

            return TryResolveMergeCandidates(
                module,
                primaryId,
                fodderAId,
                fodderBId,
                out _,
                out _,
                out _);
        }

        public bool TryMergeTechPart(string primaryId, string fodderAId, string fodderBId)
        {
            return TryMergeTechPartInternal(primaryId, fodderAId, fodderBId, notify: true);
        }

        public int MergeAllTechParts()
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null || module.ownedParts.Count < 3)
            {
                return 0;
            }

            int totalMerges = 0;
            int safetyGuard = 0;

            while (safetyGuard++ < MaxBatchMergeIterations)
            {
                bool mergedInPass = false;
                BuildMergeGroups(module.ownedParts);

                try
                {
                    foreach (KeyValuePair<MergeGroupKey, List<FutureModuleItemSave>> kvp in _mergeGroupsScratch)
                    {
                        List<FutureModuleItemSave> group = kvp.Value;
                        if (group.Count < 3)
                        {
                            continue;
                        }

                        // Prefer slotted part first, then highest level/stars/investment as primary.
                        group.Sort(CompareMergePrimaryPriority);

                        FutureModuleItemSave primary = group[0];
                        FutureModuleItemSave fodderA = group[group.Count - 1];
                        FutureModuleItemSave fodderB = group[group.Count - 2];

                        if (TryMergeTechPartInternal(
                            primary.instanceId,
                            fodderA.instanceId,
                            fodderB.instanceId,
                            notify: false))
                        {
                            totalMerges++;
                            mergedInPass = true;
                            // Re-bucket on next pass so promoted parts can cascade.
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

        public float ComputePartStat(FutureModuleItemSave part)
        {
            if (part == null)
            {
                return 0f;
            }

            TechPartDefinitionSO def = GetDefinition(part.itemId);
            float baseStat = def != null ? def.baseStat : FallbackBaseStat;
            float perLevel = def != null ? def.statPerLevel : FallbackStatPerLevel;
            int level = Mathf.Max(1, part.level);

            return (baseStat + (level - 1) * perLevel) * MetaSlotUtility.GetRarityStatMultiplier(part.rarity);
        }

        public float ComputePartResonanceMagnitude(FutureModuleItemSave part)
        {
            if (part == null)
            {
                return 0f;
            }

            TechPartDefinitionSO def = GetDefinition(part.itemId);
            float baseEffect = def != null ? def.baseEffectMagnitude : FallbackBaseEffectMagnitude;
            return baseEffect * MetaSlotUtility.GetRarityStatMultiplier(part.rarity);
        }

        public void ContributeStats(ref PlayerMetaStats accumulator)
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null || module.ownedParts.Count == 0)
            {
                return;
            }

            for (int i = 0; i < AttackSlotCount; i++)
            {
                FutureModuleItemSave part = GetSlottedPart(isAttackSlot: true, i);
                if (part == null)
                {
                    continue;
                }

                accumulator.flatAtk += ComputePartStat(part);
                PushResonanceModifier(ref accumulator, part, isAttackSlot: true);
            }

            for (int i = 0; i < DefenseSlotCount; i++)
            {
                FutureModuleItemSave part = GetSlottedPart(isAttackSlot: false, i);
                if (part == null)
                {
                    continue;
                }

                accumulator.flatHp += ComputePartStat(part);
                PushResonanceModifier(ref accumulator, part, isAttackSlot: false);
            }
        }

        public bool HasRedDot()
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null || module.ownedParts.Count == 0)
            {
                return false;
            }

            // 1. Any unequipped owned part that can fill a free slot in its Attack/Defense category.
            bool hasFreeAttackSlot = FindFirstEmptySlot(module, module.attackSlotIds) >= 0;
            bool hasFreeDefenseSlot = FindFirstEmptySlot(module, module.defenseSlotIds) >= 0;

            if (hasFreeAttackSlot || hasFreeDefenseSlot)
            {
                for (int i = 0; i < module.ownedParts.Count; i++)
                {
                    FutureModuleItemSave part = module.ownedParts[i];
                    if (part == null || IsSlotted(part.instanceId))
                    {
                        continue;
                    }

                    bool isAttack = IsAttackPart(part);
                    if (isAttack && hasFreeAttackSlot && !IsPartIdSlottedInArray(module, module.attackSlotIds, part.itemId))
                    {
                        return true;
                    }

                    if (!isAttack && hasFreeDefenseSlot && !IsPartIdSlottedInArray(module, module.defenseSlotIds, part.itemId))
                    {
                        return true;
                    }
                }
            }

            // 2. Any 3+ identical mergeable Tech Part group below Legend.
            return HasAnyMergeableGroup();
        }

        /// <summary>
        /// Helper for UI / tests: checks whether any 3+ identical Tech Parts below Legend can be merged.
        /// </summary>
        public bool HasAnyMergeableGroup()
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null || module.ownedParts.Count < 3)
            {
                return false;
            }

            _mergeCountScratch.Clear();

            for (int i = 0; i < module.ownedParts.Count; i++)
            {
                FutureModuleItemSave part = module.ownedParts[i];
                if (part == null || part.rarity >= ItemRarity.Legend)
                {
                    continue;
                }

                var key = new MergeGroupKey(part.itemId, part.rarity);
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
        /// Helper for UI / tests: locates two valid lowest-priority fodder parts matching primaryId.
        /// </summary>
        public bool TryFindMergeFodder(string primaryId, out string fodderAId, out string fodderBId)
        {
            fodderAId = null;
            fodderBId = null;

            TechPartModuleSave module = GetTechModule();
            if (module == null || string.IsNullOrEmpty(primaryId))
            {
                return false;
            }

            FutureModuleItemSave primary = FindPartInList(module.ownedParts, primaryId);
            if (primary == null || primary.rarity >= ItemRarity.Legend)
            {
                return false;
            }

            List<FutureModuleItemSave> candidates = RentList();
            try
            {
                for (int i = 0; i < module.ownedParts.Count; i++)
                {
                    FutureModuleItemSave candidate = module.ownedParts[i];
                    if (candidate == null ||
                        ReferenceEquals(candidate, primary) ||
                        string.Equals(candidate.instanceId, primary.instanceId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (AreMergeCompatible(primary, candidate))
                    {
                        candidates.Add(candidate);
                    }
                }

                if (candidates.Count < 2)
                {
                    return false;
                }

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

        private bool TryMergeTechPartInternal(
            string primaryId,
            string fodderAId,
            string fodderBId,
            bool notify)
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null)
            {
                return false;
            }

            if (!TryResolveMergeCandidates(
                module,
                primaryId,
                fodderAId,
                fodderBId,
                out FutureModuleItemSave primary,
                out FutureModuleItemSave fodderA,
                out FutureModuleItemSave fodderB))
            {
                return false;
            }

            // Preserve primary slotted status; if a fodder was slotted and primary was not, transfer slot to primary.
            bool primaryAlreadySlotted = IsSlotted(primary.instanceId);
            TransferOrClearFodderSlots(module.attackSlotIds, primary.instanceId, fodderA.instanceId, fodderB.instanceId, ref primaryAlreadySlotted);
            TransferOrClearFodderSlots(module.defenseSlotIds, primary.instanceId, fodderA.instanceId, fodderB.instanceId, ref primaryAlreadySlotted);

            // Defensive Safe Merging refund if fodder ever had invested gold.
            int refundedGold = Mathf.Max(0, fodderA.investedGold) + Mathf.Max(0, fodderB.investedGold);
            if (refundedGold > 0 && MetaServices.Save != null)
            {
                MetaServices.Save.AddCurrency(CurrencyType.Gold, refundedGold);
            }

            // Promote primary rarity in-place: preserves primary.instanceId and slotted state.
            primary.rarity = (ItemRarity)((int)primary.rarity + 1);

            module.ownedParts.Remove(fodderA);
            module.ownedParts.Remove(fodderB);

            if (notify)
            {
                NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            }

            return true;
        }

        private static void TransferOrClearFodderSlots(
            string[] slots,
            string primaryId,
            string fodderAId,
            string fodderBId,
            ref bool primaryAlreadySlotted)
        {
            if (slots == null)
            {
                return;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                if (string.Equals(slots[i], fodderAId, StringComparison.Ordinal) ||
                    string.Equals(slots[i], fodderBId, StringComparison.Ordinal))
                {
                    if (!primaryAlreadySlotted)
                    {
                        slots[i] = primaryId;
                        primaryAlreadySlotted = true;
                    }
                    else
                    {
                        slots[i] = string.Empty;
                    }
                }
            }
        }

        private void PushResonanceModifier(
            ref PlayerMetaStats accumulator,
            FutureModuleItemSave part,
            bool isAttackSlot)
        {
            if (accumulator.skillModifiers == null)
            {
                accumulator.skillModifiers = new List<MetaSkillModifier>(8);
            }

            TechPartDefinitionSO def = GetDefinition(part.itemId);
            string sourceId = def != null && !string.IsNullOrEmpty(def.partId)
                ? def.partId
                : (!string.IsNullOrEmpty(part.itemId) ? part.itemId : part.instanceId);

            string modifierKey = def != null && !string.IsNullOrEmpty(def.modifierKey)
                ? def.modifierKey
                : ResolveFallbackModifierKey(sourceId, isAttackSlot);

            accumulator.skillModifiers.Add(new MetaSkillModifier
            {
                sourceId = sourceId,
                modifierKey = modifierKey,
                magnitude = ComputePartResonanceMagnitude(part),
                sourceCategory = ItemCategory.TechPart
            });
        }

        private static string ResolveFallbackModifierKey(string partId, bool isAttackSlot)
        {
            if (!string.IsNullOrEmpty(partId))
            {
                if (partId.IndexOf("kunai", StringComparison.OrdinalIgnoreCase) >= 0) return "tech_kunai";
                if (partId.IndexOf("lightning", StringComparison.OrdinalIgnoreCase) >= 0) return "tech_lightning";
                if (partId.IndexOf("soccer", StringComparison.OrdinalIgnoreCase) >= 0) return "tech_soccer";
                if (partId.IndexOf("guardian", StringComparison.OrdinalIgnoreCase) >= 0) return "tech_guardian";
                if (partId.IndexOf("forcefield", StringComparison.OrdinalIgnoreCase) >= 0) return "tech_forcefield";
                if (partId.IndexOf("molotov", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    partId.IndexOf("brick", StringComparison.OrdinalIgnoreCase) >= 0) return "tech_molotov_brick";
            }

            return isAttackSlot ? "tech_attack_resonance" : "tech_defense_resonance";
        }

        private bool IsAttackPart(FutureModuleItemSave part)
        {
            if (part == null)
            {
                return true;
            }

            TechPartDefinitionSO def = GetDefinition(part.itemId);
            if (def != null)
            {
                return def.isAttackSlot;
            }

            if (!string.IsNullOrEmpty(part.itemId))
            {
                if (part.itemId.IndexOf("guardian", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    part.itemId.IndexOf("forcefield", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    part.itemId.IndexOf("molotov", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    part.itemId.IndexOf("brick", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryResolveMergeCandidates(
            TechPartModuleSave module,
            string primaryId,
            string fodderAId,
            string fodderBId,
            out FutureModuleItemSave primary,
            out FutureModuleItemSave fodderA,
            out FutureModuleItemSave fodderB)
        {
            primary = null;
            fodderA = null;
            fodderB = null;

            if (string.IsNullOrEmpty(primaryId) ||
                string.IsNullOrEmpty(fodderAId) ||
                string.IsNullOrEmpty(fodderBId))
            {
                return false;
            }

            if (string.Equals(primaryId, fodderAId, StringComparison.Ordinal) ||
                string.Equals(primaryId, fodderBId, StringComparison.Ordinal) ||
                string.Equals(fodderAId, fodderBId, StringComparison.Ordinal))
            {
                return false;
            }

            primary = FindPartInList(module.ownedParts, primaryId);
            fodderA = FindPartInList(module.ownedParts, fodderAId);
            fodderB = FindPartInList(module.ownedParts, fodderBId);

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

        private static bool AreMergeCompatible(FutureModuleItemSave a, FutureModuleItemSave b)
        {
            return a != null
                && b != null
                && a.rarity == b.rarity
                && string.Equals(a.itemId, b.itemId, StringComparison.Ordinal);
        }

        private void BuildMergeGroups(List<FutureModuleItemSave> parts)
        {
            ReleaseMergeGroups();

            for (int i = 0; i < parts.Count; i++)
            {
                FutureModuleItemSave part = parts[i];
                if (part == null || part.rarity >= ItemRarity.Legend)
                {
                    continue;
                }

                var key = new MergeGroupKey(part.itemId, part.rarity);
                if (!_mergeGroupsScratch.TryGetValue(key, out List<FutureModuleItemSave> group))
                {
                    group = RentList();
                    _mergeGroupsScratch[key] = group;
                }

                group.Add(part);
            }
        }

        private void ReleaseMergeGroups()
        {
            foreach (KeyValuePair<MergeGroupKey, List<FutureModuleItemSave>> kvp in _mergeGroupsScratch)
            {
                ReturnList(kvp.Value);
            }

            _mergeGroupsScratch.Clear();
        }

        private List<FutureModuleItemSave> RentList()
        {
            if (_listPool.Count > 0)
            {
                List<FutureModuleItemSave> list = _listPool.Pop();
                list.Clear();
                return list;
            }

            return new List<FutureModuleItemSave>(8);
        }

        private void ReturnList(List<FutureModuleItemSave> list)
        {
            if (list == null)
            {
                return;
            }

            list.Clear();
            _listPool.Push(list);
        }

        private int CompareMergePrimaryPriority(FutureModuleItemSave a, FutureModuleItemSave b)
        {
            bool aSlotted = IsSlotted(a.instanceId);
            bool bSlotted = IsSlotted(b.instanceId);
            if (aSlotted != bSlotted)
            {
                return aSlotted ? -1 : 1;
            }

            int levelCmp = b.level.CompareTo(a.level);
            if (levelCmp != 0)
            {
                return levelCmp;
            }

            int starsCmp = b.stars.CompareTo(a.stars);
            if (starsCmp != 0)
            {
                return starsCmp;
            }

            int aInvested = a.investedGold + a.investedMaterials;
            int bInvested = b.investedGold + b.investedMaterials;
            int investedCmp = bInvested.CompareTo(aInvested);
            if (investedCmp != 0)
            {
                return investedCmp;
            }

            return string.CompareOrdinal(a.instanceId, b.instanceId);
        }

        private TechPartModuleSave GetTechModule()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || save.Data == null)
            {
                return null;
            }

            if (save.Data.techPartModule == null)
            {
                save.Data.techPartModule = new TechPartModuleSave();
            }

            TechPartModuleSave module = save.Data.techPartModule;
            if (module.ownedParts == null)
            {
                module.ownedParts = new List<FutureModuleItemSave>();
            }

            module.attackSlotIds = EnsureSlotArrayLength(module.attackSlotIds, AttackSlotCount);
            module.defenseSlotIds = EnsureSlotArrayLength(module.defenseSlotIds, DefenseSlotCount);

            return module;
        }

        private static string[] EnsureSlotArrayLength(string[] current, int targetLength)
        {
            if (current != null && current.Length == targetLength)
            {
                return current;
            }

            string[] resized = new string[targetLength];
            if (current != null)
            {
                int copyLen = Mathf.Min(current.Length, targetLength);
                Array.Copy(current, resized, copyLen);
            }

            return resized;
        }

        private void EnsureTechModuleIntegrity()
        {
            TechPartModuleSave module = GetTechModule();
            if (module == null)
            {
                return;
            }

            module.unlocked = true;

            for (int i = module.ownedParts.Count - 1; i >= 0; i--)
            {
                FutureModuleItemSave part = module.ownedParts[i];
                if (part == null)
                {
                    module.ownedParts.RemoveAt(i);
                    continue;
                }

                if (string.IsNullOrEmpty(part.instanceId))
                {
                    part.instanceId = Guid.NewGuid().ToString("N");
                }

                if (part.level < 1)
                {
                    part.level = 1;
                }

                if (part.stars < 0)
                {
                    part.stars = 0;
                }

                if (part.investedGold < 0)
                {
                    part.investedGold = 0;
                }

                if (part.investedMaterials < 0)
                {
                    part.investedMaterials = 0;
                }
            }

            SanitizeSlotArray(module, module.attackSlotIds, expectedAttack: true);
            SanitizeSlotArray(module, module.defenseSlotIds, expectedAttack: false);
        }

        private void SanitizeSlotArray(TechPartModuleSave module, string[] slots, bool expectedAttack)
        {
            if (slots == null)
            {
                return;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                string id = slots[i];
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                FutureModuleItemSave part = FindPartInList(module.ownedParts, id);
                if (part == null || IsAttackPart(part) != expectedAttack)
                {
                    slots[i] = string.Empty;
                    continue;
                }

                // Deduplicate identical instanceId across earlier slots.
                for (int prev = 0; prev < i; prev++)
                {
                    if (string.Equals(slots[prev], id, StringComparison.Ordinal))
                    {
                        slots[i] = string.Empty;
                        break;
                    }
                }
            }
        }

        private static bool HasConfiguredTechDefinitions()
        {
            return MetaServices.Database != null
                && MetaServices.Database.techPartDefinitions != null
                && MetaServices.Database.techPartDefinitions.Length > 0;
        }

        private static bool ContainsInstanceId(string[] slots, string instanceId)
        {
            if (slots == null || string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                if (string.Equals(slots[i], instanceId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static int FindFirstEmptySlot(TechPartModuleSave module, string[] slots)
        {
            if (slots == null)
            {
                return -1;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                if (string.IsNullOrEmpty(slots[i]) || FindPartInList(module.ownedParts, slots[i]) == null)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int FindSlotIndexByPartId(TechPartModuleSave module, string[] slots, string partId)
        {
            if (slots == null || string.IsNullOrEmpty(partId))
            {
                return -1;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                if (string.IsNullOrEmpty(slots[i]))
                {
                    continue;
                }

                FutureModuleItemSave slotted = FindPartInList(module.ownedParts, slots[i]);
                if (slotted != null && string.Equals(slotted.itemId, partId, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool IsPartIdSlottedInArray(TechPartModuleSave module, string[] slots, string partId)
        {
            return FindSlotIndexByPartId(module, slots, partId) >= 0;
        }

        private static FutureModuleItemSave FindPartInList(List<FutureModuleItemSave> list, string instanceId)
        {
            if (list == null || string.IsNullOrEmpty(instanceId))
            {
                return null;
            }

            for (int i = 0; i < list.Count; i++)
            {
                FutureModuleItemSave part = list[i];
                if (part != null && string.Equals(part.instanceId, instanceId, StringComparison.Ordinal))
                {
                    return part;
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
            public readonly ItemRarity Rarity;

            public MergeGroupKey(string itemId, ItemRarity rarity)
            {
                ItemId = itemId ?? string.Empty;
                Rarity = rarity;
            }

            public bool Equals(MergeGroupKey other)
            {
                return Rarity == other.Rarity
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
                    hash = (hash * 397) ^ (int)Rarity;
                    return hash;
                }
            }
        }
    }
}
