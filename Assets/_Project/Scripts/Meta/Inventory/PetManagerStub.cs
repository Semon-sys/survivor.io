using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Future-proof Companion Pet stat provider stub.
    /// Reads SaveData.petModule and contributes companion ATK/HP + a MetaSkillModifier hook
    /// when unlocked with at least one owned pet. Registers itself on MetaServices.Stats at startup.
    /// </summary>
    public class PetManagerStub : MonoBehaviour, IStatProvider
    {
        private const float BasePetAtk = 15f;
        private const float PetAtkPerLevel = 3f;
        private const float BasePetHp = 40f;
        private const float PetHpPerLevel = 8f;
        private const float StarScalePct = 0.10f;
        private const float BaseAssistMagnitude = 0.05f;

        private IStatAggregator _registeredStats;

        public string ProviderId => "PetManagerStub";
        public ItemCategory Category => ItemCategory.Pet;

        public bool IsUnlocked => GetModule()?.unlocked ?? false;
        public int OwnedPetCount => GetModule()?.ownedPets?.Count ?? 0;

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

        public FutureModuleItemSave GetEquippedPet()
        {
            PetModuleSave module = GetModule();
            if (module == null || !module.unlocked || module.ownedPets == null || module.ownedPets.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(module.equippedPetInstanceId))
            {
                for (int i = 0; i < module.ownedPets.Count; i++)
                {
                    FutureModuleItemSave candidate = module.ownedPets[i];
                    if (candidate != null &&
                        string.Equals(candidate.instanceId, module.equippedPetInstanceId, StringComparison.Ordinal))
                    {
                        return candidate;
                    }
                }
            }

            for (int i = 0; i < module.ownedPets.Count; i++)
            {
                if (module.ownedPets[i] != null)
                {
                    return module.ownedPets[i];
                }
            }

            return null;
        }

        public void ContributeStats(ref PlayerMetaStats accumulator)
        {
            PetModuleSave module = GetModule();
            if (module == null || !module.unlocked || module.ownedPets == null || module.ownedPets.Count == 0)
            {
                return;
            }

            FutureModuleItemSave activePet = GetEquippedPet();
            if (activePet == null)
            {
                return;
            }

            int level = Mathf.Max(1, activePet.level);
            int stars = Mathf.Max(0, activePet.stars);
            float rarityMult = MetaSlotUtility.GetRarityStatMultiplier(activePet.rarity);
            float totalMult = rarityMult * (1f + stars * StarScalePct);

            accumulator.flatAtk += (BasePetAtk + (level - 1) * PetAtkPerLevel) * totalMult;
            accumulator.flatHp += (BasePetHp + (level - 1) * PetHpPerLevel) * totalMult;

            if (accumulator.skillModifiers == null)
            {
                accumulator.skillModifiers = new List<MetaSkillModifier>(4);
            }

            accumulator.skillModifiers.Add(new MetaSkillModifier
            {
                sourceId = string.IsNullOrEmpty(activePet.itemId) ? "pet_companion" : activePet.itemId,
                modifierKey = "pet_companion_assist",
                magnitude = BaseAssistMagnitude * totalMult,
                sourceCategory = ItemCategory.Pet
            });
        }

        private static PetModuleSave GetModule()
        {
            return MetaServices.Save != null && MetaServices.Save.Data != null
                ? MetaServices.Save.Data.petModule
                : null;
        }
    }
}
