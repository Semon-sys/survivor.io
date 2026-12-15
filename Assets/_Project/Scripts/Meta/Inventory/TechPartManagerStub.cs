using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Future-proof Tech Parts stat provider stub (3 Attack + 3 Defense slots).
    /// Reads SaveData.techPartModule and contributes ATK/HP + weapon resonance MetaSkillModifier hooks
    /// when unlocked. Registers itself on MetaServices.Stats at startup.
    /// </summary>
    public class TechPartManagerStub : MonoBehaviour, IStatProvider
    {
        public const int AttackSlotCount = 3;
        public const int DefenseSlotCount = 3;

        private const float BaseAttackPartAtk = 18f;
        private const float AttackPartAtkPerLevel = 4f;
        private const float BaseDefensePartHp = 55f;
        private const float DefensePartHpPerLevel = 12f;
        private const float StarScalePct = 0.10f;
        private const float AttackResonanceBase = 0.08f;
        private const float DefenseResonanceBase = 0.06f;

        private IStatAggregator _registeredStats;

        public string ProviderId => "TechPartManagerStub";
        public ItemCategory Category => ItemCategory.TechPart;

        public bool IsUnlocked => GetModule()?.unlocked ?? false;
        public int OwnedPartCount => GetModule()?.ownedParts?.Count ?? 0;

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
        }

        /// <summary>
        /// Idempotently registers this stat provider with MetaServices.Stats.
        /// </summary>
        public void Initialize()
        {
            IStatAggregator stats = MetaServices.Stats;
            if (!ReferenceEquals(_registeredStats, stats))
            {
                _registeredStats?.UnregisterProvider(this);
                _registeredStats = stats;
                _registeredStats?.RegisterProvider(this);
            }
        }

        public void ContributeStats(ref PlayerMetaStats accumulator)
        {
            TechPartModuleSave module = GetModule();
            if (module == null || !module.unlocked || module.ownedParts == null || module.ownedParts.Count == 0)
            {
                return;
            }

            if (module.attackSlotIds != null)
            {
                int attackCount = Mathf.Min(AttackSlotCount, module.attackSlotIds.Length);
                for (int i = 0; i < attackCount; i++)
                {
                    FutureModuleItemSave part = FindPartById(module.ownedParts, module.attackSlotIds[i]);
                    if (part == null)
                    {
                        continue;
                    }

                    float totalMult = ComputePartMultiplier(part);
                    int level = Mathf.Max(1, part.level);

                    accumulator.flatAtk += (BaseAttackPartAtk + (level - 1) * AttackPartAtkPerLevel) * totalMult;
                    AddResonanceModifier(ref accumulator, part, "tech_attack_resonance", AttackResonanceBase * totalMult);
                }
            }

            if (module.defenseSlotIds != null)
            {
                int defenseCount = Mathf.Min(DefenseSlotCount, module.defenseSlotIds.Length);
                for (int i = 0; i < defenseCount; i++)
                {
                    FutureModuleItemSave part = FindPartById(module.ownedParts, module.defenseSlotIds[i]);
                    if (part == null)
                    {
                        continue;
                    }

                    float totalMult = ComputePartMultiplier(part);
                    int level = Mathf.Max(1, part.level);

                    accumulator.flatHp += (BaseDefensePartHp + (level - 1) * DefensePartHpPerLevel) * totalMult;
                    AddResonanceModifier(ref accumulator, part, "tech_defense_resonance", DefenseResonanceBase * totalMult);
                }
            }
        }

        private static float ComputePartMultiplier(FutureModuleItemSave part)
        {
            int stars = Mathf.Max(0, part.stars);
            return MetaSlotUtility.GetRarityStatMultiplier(part.rarity) * (1f + stars * StarScalePct);
        }

        private static void AddResonanceModifier(
            ref PlayerMetaStats accumulator,
            FutureModuleItemSave part,
            string modifierKey,
            float magnitude)
        {
            if (accumulator.skillModifiers == null)
            {
                accumulator.skillModifiers = new List<MetaSkillModifier>(4);
            }

            accumulator.skillModifiers.Add(new MetaSkillModifier
            {
                sourceId = !string.IsNullOrEmpty(part.itemId) ? part.itemId : part.instanceId,
                modifierKey = modifierKey,
                magnitude = magnitude,
                sourceCategory = ItemCategory.TechPart
            });
        }

        private static FutureModuleItemSave FindPartById(List<FutureModuleItemSave> parts, string instanceId)
        {
            if (parts == null || string.IsNullOrEmpty(instanceId))
            {
                return null;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                FutureModuleItemSave part = parts[i];
                if (part != null && string.Equals(part.instanceId, instanceId, StringComparison.Ordinal))
                {
                    return part;
                }
            }

            return null;
        }

        private static TechPartModuleSave GetModule()
        {
            return MetaServices.Save != null && MetaServices.Save.Data != null
                ? MetaServices.Save.Data.techPartModule
                : null;
        }
    }
}
