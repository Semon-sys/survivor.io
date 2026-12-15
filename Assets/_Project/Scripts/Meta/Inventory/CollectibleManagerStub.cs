using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Future-proof Collectibles stat provider stub.
    /// Reads SaveData.collectibleModule and contributes permanent flat ATK, flat HP, and Crit%
    /// bonuses when unlocked. Registers itself on MetaServices.Stats at startup.
    /// </summary>
    public class CollectibleManagerStub : MonoBehaviour, IStatProvider
    {
        private const float BaseCollectibleAtk = 8f;
        private const float AtkPerLevel = 2f;
        private const float AtkPerStar = 4f;
        private const float BaseCollectibleHp = 25f;
        private const float HpPerLevel = 6f;
        private const float HpPerStar = 10f;
        private const float BaseCritChance = 0.005f;
        private const float CritChancePerStar = 0.0025f;

        private IStatAggregator _registeredStats;

        public string ProviderId => "CollectibleManagerStub";
        public ItemCategory Category => ItemCategory.Collectible;

        public bool IsUnlocked => GetModule()?.unlocked ?? false;
        public int OwnedCollectibleCount => GetModule()?.ownedCollectibles?.Count ?? 0;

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
            CollectibleModuleSave module = GetModule();
            if (module == null || !module.unlocked || module.ownedCollectibles == null || module.ownedCollectibles.Count == 0)
            {
                return;
            }

            for (int i = 0; i < module.ownedCollectibles.Count; i++)
            {
                FutureModuleItemSave entry = module.ownedCollectibles[i];
                if (entry == null)
                {
                    continue;
                }

                int level = Mathf.Max(1, entry.level);
                int stars = Mathf.Max(0, entry.stars);
                float rarityMult = MetaSlotUtility.GetRarityStatMultiplier(entry.rarity);

                accumulator.flatAtk += (BaseCollectibleAtk + (level - 1) * AtkPerLevel + stars * AtkPerStar) * rarityMult;
                accumulator.flatHp += (BaseCollectibleHp + (level - 1) * HpPerLevel + stars * HpPerStar) * rarityMult;
                accumulator.critChance += (BaseCritChance + stars * CritChancePerStar) * rarityMult;
            }
        }

        private static CollectibleModuleSave GetModule()
        {
            return MetaServices.Save != null && MetaServices.Save.Data != null
                ? MetaServices.Save.Data.collectibleModule
                : null;
        }
    }
}
