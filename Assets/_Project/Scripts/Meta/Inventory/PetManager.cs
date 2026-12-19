using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Manages companion pets: ownership, active deployment, leveling with Gold + Pet Cookies,
    /// safe 3-into-1 rarity/star merging with 100% fodder resource refunds, stat & skill-modifier
    /// contribution, and red-dot notifications.
    /// </summary>
    public class PetManager : MonoBehaviour, IPetService
    {
        private static readonly FutureModuleItemSave[] EmptyPets = Array.Empty<FutureModuleItemSave>();

        private const int BaseUpgradeGoldCost = 120;
        private const int GoldCostPerLevel = 90;
        private const int BaseUpgradeCookieCost = 2;
        private const int CookieCostPerLevel = 1;

        private const float FallbackBaseAtk = 22f;
        private const float FallbackAtkPerLevel = 5f;
        private const float FallbackBaseHp = 60f;
        private const float FallbackHpPerLevel = 14f;
        private const float StarScalePct = 0.10f;
        private const float BaseAssistMagnitude = 0.05f;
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

        public static int GetBaselineStarsForRarity(ItemRarity rarity)
        {
            return Mathf.Clamp((int)rarity, 0, 5);
        }

        public string ProviderId => "PetManager";
        ItemCategory IStatProvider.Category => ItemCategory.Pet;
        RedDotCategory IRedDotProvider.Category => RedDotCategory.Pets;

        public IReadOnlyList<FutureModuleItemSave> OwnedPets
        {
            get
            {
                PetModuleSave module = GetPetModule();
                return module != null ? module.ownedPets : EmptyPets;
            }
        }

        private void Awake()
        {
            if (MetaServices.Pets == null)
            {
                MetaServices.Pets = this;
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

            if (ReferenceEquals(MetaServices.Pets, this))
            {
                MetaServices.Pets = null;
            }
        }

        /// <summary>
        /// Idempotently registers this manager on MetaServices, StatAggregator, and RedDotRegistry,
        /// unlocks Save.Data.petModule, and repairs any stale pet inventory state.
        /// Safe to call repeatedly from AppBootstrap / FutureSystemsStubs.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Pets is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.Pets = this;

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

            EnsurePetModuleIntegrity();
        }

        public FutureModuleItemSave GetEquippedPet()
        {
            PetModuleSave module = GetPetModule();
            if (module == null || string.IsNullOrEmpty(module.equippedPetInstanceId))
            {
                return null;
            }

            return FindPetInList(module.ownedPets, module.equippedPetInstanceId);
        }

        public FutureModuleItemSave GetPetByInstanceId(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId))
            {
                return null;
            }

            PetModuleSave module = GetPetModule();
            return module != null ? FindPetInList(module.ownedPets, instanceId) : null;
        }

        public PetDefinitionSO GetDefinition(string petId)
        {
            if (string.IsNullOrEmpty(petId) || MetaServices.Database == null)
            {
                return null;
            }

            return MetaServices.Database.FindPet(petId);
        }

        public FutureModuleItemSave AddPet(string petId, ItemRarity rarity, bool autoEquipIfEmpty = true)
        {
            PetModuleSave module = GetPetModule();
            if (module == null || string.IsNullOrEmpty(petId))
            {
                return null;
            }

            PetDefinitionSO def = GetDefinition(petId);
            if (def == null && HasConfiguredPetDefinitions())
            {
                Debug.LogWarning($"[PetManager] Cannot add unknown petId '{petId}'.");
                return null;
            }

            module.unlocked = true;

            var instance = new FutureModuleItemSave
            {
                instanceId = Guid.NewGuid().ToString("N"),
                itemId = def != null ? def.petId : petId,
                rarity = rarity,
                level = 1,
                stars = GetBaselineStarsForRarity(rarity),
                investedGold = 0,
                investedMaterials = 0
            };

            module.ownedPets.Add(instance);

            bool equippedNow = false;
            if (autoEquipIfEmpty && GetEquippedPet() == null)
            {
                module.equippedPetInstanceId = instance.instanceId;
                equippedNow = true;
            }

            NotifyInventoryChanged(recalculateStats: equippedNow, saveImmediately: true);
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

        public bool EquipPet(string instanceId)
        {
            PetModuleSave module = GetPetModule();
            if (module == null || string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            FutureModuleItemSave pet = FindPetInList(module.ownedPets, instanceId);
            if (pet == null)
            {
                return false;
            }

            module.unlocked = true;

            if (string.Equals(module.equippedPetInstanceId, pet.instanceId, StringComparison.Ordinal))
            {
                return true;
            }

            module.equippedPetInstanceId = pet.instanceId;
            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool IsEquipped(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            PetModuleSave module = GetPetModule();
            return module != null && string.Equals(module.equippedPetInstanceId, instanceId, StringComparison.Ordinal);
        }

        public int GetUpgradeGoldCost(FutureModuleItemSave pet)
        {
            if (pet == null)
            {
                return 0;
            }

            int level = Mathf.Max(1, pet.level);
            return BaseUpgradeGoldCost + (level - 1) * GoldCostPerLevel;
        }

        public int GetUpgradeCookieCost(FutureModuleItemSave pet)
        {
            if (pet == null)
            {
                return 0;
            }

            int level = Mathf.Max(1, pet.level);
            return BaseUpgradeCookieCost + (level - 1) * CookieCostPerLevel;
        }

        public bool CanUpgradePet(string instanceId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null)
            {
                return false;
            }

            FutureModuleItemSave pet = GetPetByInstanceId(instanceId);
            if (pet == null)
            {
                return false;
            }

            int maxLevel = MetaSlotUtility.GetRarityMaxLevel(pet.rarity);
            if (pet.level >= maxLevel)
            {
                return false;
            }

            int goldCost = GetUpgradeGoldCost(pet);
            int cookieCost = GetUpgradeCookieCost(pet);

            return save.GetCurrency(CurrencyType.Gold) >= goldCost
                && save.GetCurrency(CurrencyType.PetCookie) >= cookieCost;
        }

        public bool TryUpgradePet(string instanceId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null)
            {
                return false;
            }

            FutureModuleItemSave pet = GetPetByInstanceId(instanceId);
            if (pet == null)
            {
                return false;
            }

            int maxLevel = MetaSlotUtility.GetRarityMaxLevel(pet.rarity);
            if (pet.level >= maxLevel)
            {
                return false;
            }

            int goldCost = GetUpgradeGoldCost(pet);
            int cookieCost = GetUpgradeCookieCost(pet);

            if (save.GetCurrency(CurrencyType.Gold) < goldCost ||
                save.GetCurrency(CurrencyType.PetCookie) < cookieCost)
            {
                return false;
            }

            if (!save.TrySpendCurrency(CurrencyType.Gold, goldCost))
            {
                return false;
            }

            if (!save.TrySpendCurrency(CurrencyType.PetCookie, cookieCost))
            {
                // Roll back gold if spending cookies failed unexpectedly.
                save.AddCurrency(CurrencyType.Gold, goldCost);
                return false;
            }

            pet.level = Mathf.Max(1, pet.level) + 1;
            pet.investedGold += goldCost;
            pet.investedMaterials += cookieCost;

            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool CanLevelDownPet(string instanceId)
        {
            FutureModuleItemSave pet = GetPetByInstanceId(instanceId);
            if (pet == null)
            {
                return false;
            }

            return pet.level > 1 || pet.investedGold > 0 || pet.investedMaterials > 0;
        }

        public bool TryLevelDownPet(string instanceId, out int refundedGold, out int refundedCookies)
        {
            refundedGold = 0;
            refundedCookies = 0;

            ISaveService save = MetaServices.Save;
            if (save == null)
            {
                return false;
            }

            FutureModuleItemSave pet = GetPetByInstanceId(instanceId);
            if (pet == null || (pet.level <= 1 && pet.investedGold <= 0 && pet.investedMaterials <= 0))
            {
                return false;
            }

            refundedGold = Mathf.Max(0, pet.investedGold);
            refundedCookies = Mathf.Max(0, pet.investedMaterials);

            pet.level = 1;
            pet.investedGold = 0;
            pet.investedMaterials = 0;

            if (refundedGold > 0)
            {
                save.AddCurrency(CurrencyType.Gold, refundedGold);
            }

            if (refundedCookies > 0)
            {
                save.AddCurrency(CurrencyType.PetCookie, refundedCookies);
            }

            NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            return true;
        }

        public bool CanMergePet(string primaryId, string fodderAId, string fodderBId)
        {
            PetModuleSave module = GetPetModule();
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

        public bool TryMergePet(
            string primaryId,
            string fodderAId,
            string fodderBId,
            out int refundedGold,
            out int refundedCookies)
        {
            return TryMergePetInternal(
                primaryId,
                fodderAId,
                fodderBId,
                out refundedGold,
                out refundedCookies,
                notify: true);
        }

        public int MergeAllPets(out int totalRefundedGold, out int totalRefundedCookies)
        {
            totalRefundedGold = 0;
            totalRefundedCookies = 0;

            PetModuleSave module = GetPetModule();
            if (module == null || module.ownedPets.Count < 3)
            {
                return 0;
            }

            int totalMerges = 0;
            int safetyGuard = 0;

            while (safetyGuard++ < MaxBatchMergeIterations)
            {
                bool mergedInPass = false;
                BuildMergeGroups(module.ownedPets);

                try
                {
                    foreach (KeyValuePair<MergeGroupKey, List<FutureModuleItemSave>> kvp in _mergeGroupsScratch)
                    {
                        List<FutureModuleItemSave> group = kvp.Value;
                        if (group.Count < 3)
                        {
                            continue;
                        }

                        // Prefer equipped pet first, then highest level, stars, and investment as primary.
                        group.Sort(CompareMergePrimaryPriority);

                        FutureModuleItemSave primary = group[0];
                        // Consume lowest-priority unequipped/uninvested copies as fodder first.
                        FutureModuleItemSave fodderA = group[group.Count - 1];
                        FutureModuleItemSave fodderB = group[group.Count - 2];

                        if (TryMergePetInternal(
                            primary.instanceId,
                            fodderA.instanceId,
                            fodderB.instanceId,
                            out int stepGold,
                            out int stepCookies,
                            notify: false))
                        {
                            totalRefundedGold += stepGold;
                            totalRefundedCookies += stepCookies;
                            totalMerges++;
                            mergedInPass = true;
                            // Re-bucket on next pass so promoted pets can cascade.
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

        public float ComputePetAtk(FutureModuleItemSave pet)
        {
            if (pet == null)
            {
                return 0f;
            }

            PetDefinitionSO def = GetDefinition(pet.itemId);
            float baseAtk = def != null ? def.baseAtk : FallbackBaseAtk;
            float perLevel = def != null ? def.atkPerLevel : FallbackAtkPerLevel;
            int level = Mathf.Max(1, pet.level);
            int stars = Mathf.Max(0, pet.stars);

            float rarityMult = MetaSlotUtility.GetRarityStatMultiplier(pet.rarity);
            return (baseAtk + (level - 1) * perLevel) * rarityMult * (1f + stars * StarScalePct);
        }

        public float ComputePetHp(FutureModuleItemSave pet)
        {
            if (pet == null)
            {
                return 0f;
            }

            PetDefinitionSO def = GetDefinition(pet.itemId);
            float baseHp = def != null ? def.baseHp : FallbackBaseHp;
            float perLevel = def != null ? def.hpPerLevel : FallbackHpPerLevel;
            int level = Mathf.Max(1, pet.level);
            int stars = Mathf.Max(0, pet.stars);

            float rarityMult = MetaSlotUtility.GetRarityStatMultiplier(pet.rarity);
            return (baseHp + (level - 1) * perLevel) * rarityMult * (1f + stars * StarScalePct);
        }

        public void ContributeStats(ref PlayerMetaStats accumulator)
        {
            FutureModuleItemSave activePet = GetEquippedPet();
            if (activePet == null)
            {
                return;
            }

            accumulator.flatAtk += ComputePetAtk(activePet);
            accumulator.flatHp += ComputePetHp(activePet);
            accumulator.activePetId = activePet.itemId;

            if (accumulator.skillModifiers == null)
            {
                accumulator.skillModifiers = new List<MetaSkillModifier>(4);
            }

            int stars = Mathf.Max(0, activePet.stars);
            float totalMult = MetaSlotUtility.GetRarityStatMultiplier(activePet.rarity) * (1f + stars * StarScalePct);

            accumulator.skillModifiers.Add(new MetaSkillModifier
            {
                sourceId = string.IsNullOrEmpty(activePet.itemId) ? "pet_companion" : activePet.itemId,
                modifierKey = "pet_companion_assist",
                magnitude = BaseAssistMagnitude * totalMult,
                sourceCategory = ItemCategory.Pet
            });
        }

        public bool HasRedDot()
        {
            FutureModuleItemSave equipped = GetEquippedPet();
            if (equipped != null && CanUpgradePet(equipped.instanceId))
            {
                return true;
            }

            return HasAnyMergeableGroup();
        }

        /// <summary>
        /// Helper for UI / tests: checks whether any 3+ identical pets below Legend can be merged.
        /// </summary>
        public bool HasAnyMergeableGroup()
        {
            PetModuleSave module = GetPetModule();
            if (module == null || module.ownedPets.Count < 3)
            {
                return false;
            }

            _mergeCountScratch.Clear();

            for (int i = 0; i < module.ownedPets.Count; i++)
            {
                FutureModuleItemSave pet = module.ownedPets[i];
                if (pet == null || pet.rarity >= ItemRarity.Legend)
                {
                    continue;
                }

                var key = new MergeGroupKey(pet.itemId, pet.rarity);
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
        /// Helper for UI / tests: locates two valid lowest-priority fodder pets matching primaryId.
        /// </summary>
        public bool TryFindMergeFodder(string primaryId, out string fodderAId, out string fodderBId)
        {
            fodderAId = null;
            fodderBId = null;

            PetModuleSave module = GetPetModule();
            if (module == null || string.IsNullOrEmpty(primaryId))
            {
                return false;
            }

            FutureModuleItemSave primary = FindPetInList(module.ownedPets, primaryId);
            if (primary == null || primary.rarity >= ItemRarity.Legend)
            {
                return false;
            }

            List<FutureModuleItemSave> candidates = RentList();
            try
            {
                for (int i = 0; i < module.ownedPets.Count; i++)
                {
                    FutureModuleItemSave candidate = module.ownedPets[i];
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

        private bool TryMergePetInternal(
            string primaryId,
            string fodderAId,
            string fodderBId,
            out int refundedGold,
            out int refundedCookies,
            bool notify)
        {
            refundedGold = 0;
            refundedCookies = 0;

            PetModuleSave module = GetPetModule();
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

            // Preserve equipped status: if either fodder pet was equipped, transfer equipped slot to primary.
            if (string.Equals(module.equippedPetInstanceId, fodderA.instanceId, StringComparison.Ordinal) ||
                string.Equals(module.equippedPetInstanceId, fodderB.instanceId, StringComparison.Ordinal))
            {
                module.equippedPetInstanceId = primary.instanceId;
            }

            // Refund 100% of fodder invested Gold and Pet Cookies.
            refundedGold = Mathf.Max(0, fodderA.investedGold) + Mathf.Max(0, fodderB.investedGold);
            refundedCookies = Mathf.Max(0, fodderA.investedMaterials) + Mathf.Max(0, fodderB.investedMaterials);

            ISaveService save = MetaServices.Save;
            if (save != null)
            {
                if (refundedGold > 0)
                {
                    save.AddCurrency(CurrencyType.Gold, refundedGold);
                }

                if (refundedCookies > 0)
                {
                    save.AddCurrency(CurrencyType.PetCookie, refundedCookies);
                }
            }

            // Promote primary in-place: preserves primary.instanceId, level, invested resources, and equipped state.
            // P1-13: Align stars consistently with rarity baseline (and preserve highest stars from inputs)
            // so gacha-pulled pets and merged pets of the same rarity have identical star baselines.
            primary.rarity = (ItemRarity)((int)primary.rarity + 1);
            int baselineStars = GetBaselineStarsForRarity(primary.rarity);
            int maxInputStars = Mathf.Max(primary.stars, Mathf.Max(fodderA.stars, fodderB.stars));
            primary.stars = Mathf.Clamp(Mathf.Max(baselineStars, maxInputStars), 0, 5);

            module.ownedPets.Remove(fodderA);
            module.ownedPets.Remove(fodderB);

            if (notify)
            {
                NotifyInventoryChanged(recalculateStats: true, saveImmediately: true);
            }

            return true;
        }

        private static bool TryResolveMergeCandidates(
            PetModuleSave module,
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

            primary = FindPetInList(module.ownedPets, primaryId);
            fodderA = FindPetInList(module.ownedPets, fodderAId);
            fodderB = FindPetInList(module.ownedPets, fodderBId);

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

        private void BuildMergeGroups(List<FutureModuleItemSave> pets)
        {
            ReleaseMergeGroups();

            for (int i = 0; i < pets.Count; i++)
            {
                FutureModuleItemSave pet = pets[i];
                if (pet == null || pet.rarity >= ItemRarity.Legend)
                {
                    continue;
                }

                var key = new MergeGroupKey(pet.itemId, pet.rarity);
                if (!_mergeGroupsScratch.TryGetValue(key, out List<FutureModuleItemSave> group))
                {
                    group = RentList();
                    _mergeGroupsScratch[key] = group;
                }

                group.Add(pet);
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

        private PetModuleSave GetPetModule()
        {
            ISaveService save = MetaServices.Save;
            if (save == null || save.Data == null)
            {
                return null;
            }

            if (save.Data.petModule == null)
            {
                save.Data.petModule = new PetModuleSave();
            }

            PetModuleSave module = save.Data.petModule;
            if (module.ownedPets == null)
            {
                module.ownedPets = new List<FutureModuleItemSave>();
            }

            return module;
        }

        private void EnsurePetModuleIntegrity()
        {
            PetModuleSave module = GetPetModule();
            if (module == null)
            {
                return;
            }

            module.unlocked = true;

            for (int i = module.ownedPets.Count - 1; i >= 0; i--)
            {
                FutureModuleItemSave pet = module.ownedPets[i];
                if (pet == null)
                {
                    module.ownedPets.RemoveAt(i);
                    continue;
                }

                if (string.IsNullOrEmpty(pet.instanceId))
                {
                    pet.instanceId = Guid.NewGuid().ToString("N");
                }

                if (pet.level < 1)
                {
                    pet.level = 1;
                }

                int baselineStars = GetBaselineStarsForRarity(pet.rarity);
                if (pet.stars < baselineStars)
                {
                    pet.stars = baselineStars;
                }
                else if (pet.stars > 5)
                {
                    pet.stars = 5;
                }

                if (pet.investedGold < 0)
                {
                    pet.investedGold = 0;
                }

                if (pet.investedMaterials < 0)
                {
                    pet.investedMaterials = 0;
                }
            }

            if (!string.IsNullOrEmpty(module.equippedPetInstanceId) &&
                FindPetInList(module.ownedPets, module.equippedPetInstanceId) == null)
            {
                module.equippedPetInstanceId = string.Empty;
            }
        }

        private static bool HasConfiguredPetDefinitions()
        {
            return MetaServices.Database != null
                && MetaServices.Database.petDefinitions != null
                && MetaServices.Database.petDefinitions.Length > 0;
        }

        private static FutureModuleItemSave FindPetInList(List<FutureModuleItemSave> list, string instanceId)
        {
            if (list == null || string.IsNullOrEmpty(instanceId))
            {
                return null;
            }

            for (int i = 0; i < list.Count; i++)
            {
                FutureModuleItemSave pet = list[i];
                if (pet != null && string.Equals(pet.instanceId, instanceId, StringComparison.Ordinal))
                {
                    return pet;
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
