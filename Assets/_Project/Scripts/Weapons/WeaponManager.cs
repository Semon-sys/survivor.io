using System.Collections.Generic;
using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class WeaponManager : MonoBehaviour, IUpgradeProvider
    {
        public const int MaxActiveWeaponSlots = 6;
        public const int MaxPassiveSupplySlots = 6;
        public const int MaxNormalLevel = 5;
        public const int EvoLevel = 6;

        private const float MinCooldownMultiplier = 0.45f;

        [Header("Catalog")]
        [SerializeField] private WeaponDataSO[] allWeapons;
        [SerializeField] private PassiveDataSO[] allPassives;
        [SerializeField] private WeaponId startingWeapon = WeaponId.Kunai;

        private struct ActiveWeaponSlot
        {
            public WeaponDataSO data;
            public IWeaponController controller;
            public int level;
            public bool isEvolved;
        }

        private struct PassiveSlot
        {
            public PassiveDataSO data;
            public int level;
        }

        private readonly List<ActiveWeaponSlot> activeSlots = new List<ActiveWeaponSlot>(MaxActiveWeaponSlots);
        private readonly List<PassiveSlot> passiveSlots = new List<PassiveSlot>(MaxPassiveSupplySlots);

        // Pre-allocated scratch buffers for zero-GC upgrade rolling
        private readonly List<UpgradeOption> evoCandidates = new List<UpgradeOption>(8);
        private readonly List<UpgradeOption> normalCandidates = new List<UpgradeOption>(24);
        private readonly List<float> normalWeights = new List<float>(24);
        private readonly List<UpgradeOption> instantUpgradeScratch = new List<UpgradeOption>(3);

        public bool GrantInstantRandomUpgrade(out UpgradeOption grantedOption)
        {
            grantedOption = default;
            int rolled = RollUpgradeOptions(instantUpgradeScratch, 1);
            if (rolled <= 0)
            {
                return false;
            }
            grantedOption = instantUpgradeScratch[0];
            ApplyUpgrade(in grantedOption);
            GameEvents.RaiseUpgradeChosen(grantedOption);
            return true;
        }

        private IPlayerContext player;
        private ICombatWorld world;
        private bool isInitialized;
        private PlayerStatModifiers metaBaselineModifiers = PlayerStatModifiers.Default;

        public int MaxActiveSlots => MaxActiveWeaponSlots;
        public int MaxPassiveSlots => MaxPassiveSupplySlots;

        public void SetupReferences(WeaponDataSO[] weapons, PassiveDataSO[] passives, WeaponId initialWeapon = WeaponId.Kunai)
        {
            allWeapons = weapons;
            allPassives = passives;
            startingWeapon = initialWeapon;
        }

        /// <summary>
        /// Non-invasive Meta-to-Gameplay hook: sets the starting weapon and baseline stat modifiers
        /// so in-run passive recomputations layer cleanly on top of meta ATK/HP/Speed/Crit bonuses.
        /// Standalone MainGame launches keep defaults automatically.
        /// </summary>
        public void ApplyMetaLoadout(WeaponId weaponId, in PlayerStatModifiers metaBaseModifiers)
        {
            metaBaselineModifiers = metaBaseModifiers;
            if (!isInitialized)
            {
                startingWeapon = weaponId;
            }
            else
            {
                RecomputeAndPushModifiers();
            }
        }

        private void Awake()
        {
            GameServices.UpgradeProvider = this;
        }

        private void Start()
        {
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < activeSlots.Count; i++)
            {
                activeSlots[i].controller?.Cleanup();
            }
            activeSlots.Clear();
            passiveSlots.Clear();

            if (ReferenceEquals(GameServices.UpgradeProvider, this))
            {
                GameServices.UpgradeProvider = null;
            }
        }

        private void Update()
        {
            if (!isInitialized)
            {
                EnsureInitialized();
                if (!isInitialized)
                {
                    return;
                }
            }

            if (Time.timeScale <= 0f || player == null || !player.IsAlive)
            {
                return;
            }

            float dt = Time.deltaTime;
            int count = activeSlots.Count;
            for (int i = 0; i < count; i++)
            {
                activeSlots[i].controller?.TickWeapon(dt);
            }
        }

        private void EnsureInitialized()
        {
            if (isInitialized)
            {
                return;
            }

            player = GameServices.Player;
            world = GameServices.CombatWorld;

            if (player == null || world == null)
            {
                return;
            }

            isInitialized = true;

            WeaponDataSO startData = FindWeaponData(startingWeapon);
            if (startData == null && allWeapons != null && allWeapons.Length > 0)
            {
                startData = allWeapons[0];
            }

            if (startData != null)
            {
                EquipNewWeapon(startData);
            }

            RecomputeAndPushModifiers();
            GameEvents.RaiseLoadoutChanged();
        }

        public int RollUpgradeOptions(List<UpgradeOption> results, int maxCount)
        {
            EnsureInitialized();

            if (results == null)
            {
                return 0;
            }

            results.Clear();
            if (maxCount <= 0)
            {
                return 0;
            }

            evoCandidates.Clear();
            normalCandidates.Clear();
            normalWeights.Clear();

            CollectWeaponCandidates();
            CollectPassiveCandidates();

            // 1. Prioritize EVO options first (guaranteed slot whenever eligible)
            while (evoCandidates.Count > 0 && results.Count < maxCount)
            {
                int pickIdx = Random.Range(0, evoCandidates.Count);
                results.Add(evoCandidates[pickIdx]);

                int last = evoCandidates.Count - 1;
                evoCandidates[pickIdx] = evoCandidates[last];
                evoCandidates.RemoveAt(last);
            }

            // 2. Weighted sampling without replacement for remaining slots
            while (normalCandidates.Count > 0 && results.Count < maxCount)
            {
                int pickIdx = PickWeightedIndex(normalWeights);
                results.Add(normalCandidates[pickIdx]);

                int last = normalCandidates.Count - 1;
                normalCandidates[pickIdx] = normalCandidates[last];
                normalCandidates.RemoveAt(last);
                normalWeights[pickIdx] = normalWeights[last];
                normalWeights.RemoveAt(last);
            }

            return results.Count;
        }

        public void ApplyUpgrade(in UpgradeOption option)
        {
            EnsureInitialized();

            switch (option.kind)
            {
                case UpgradeKind.NewWeapon:
                {
                    WeaponDataSO data = option.weaponData != null ? option.weaponData : FindWeaponData(option.weaponId);
                    if (data != null)
                    {
                        int existing = FindActiveWeaponIndex(data.id);
                        if (existing >= 0)
                        {
                            UpgradeWeaponSlot(existing, Mathf.Min(activeSlots[existing].level + 1, MaxNormalLevel), false);
                        }
                        else if (activeSlots.Count < MaxActiveWeaponSlots)
                        {
                            EquipNewWeapon(data);
                        }
                    }
                    break;
                }

                case UpgradeKind.WeaponLevelUp:
                {
                    int idx = FindActiveWeaponIndex(option.weaponId);
                    if (idx >= 0)
                    {
                        int targetLvl = option.targetLevel > 0
                            ? Mathf.Clamp(option.targetLevel, 1, MaxNormalLevel)
                            : Mathf.Min(activeSlots[idx].level + 1, MaxNormalLevel);
                        UpgradeWeaponSlot(idx, targetLvl, false);
                    }
                    else
                    {
                        WeaponDataSO data = option.weaponData != null ? option.weaponData : FindWeaponData(option.weaponId);
                        if (data != null && activeSlots.Count < MaxActiveWeaponSlots)
                        {
                            EquipNewWeapon(data);
                        }
                    }
                    break;
                }

                case UpgradeKind.WeaponEvo:
                {
                    int idx = FindActiveWeaponIndex(option.weaponId);
                    if (idx >= 0)
                    {
                        UpgradeWeaponSlot(idx, EvoLevel, true);
                        GameEvents.RaiseCombatSfxRequested(CombatSfxId.EvoUnlock);
                        GameEvents.RaiseScreenFlashRequested(new Color(1f, 0.85f, 0.25f, 0.35f), 0.25f);
                    }
                    break;
                }

                case UpgradeKind.NewPassive:
                {
                    PassiveDataSO data = option.passiveData != null ? option.passiveData : FindPassiveData(option.passiveId);
                    if (data != null)
                    {
                        int existing = FindPassiveIndex(data.id);
                        if (existing >= 0)
                        {
                            PassiveSlot slot = passiveSlots[existing];
                            slot.level = Mathf.Min(slot.level + 1, MaxNormalLevel);
                            passiveSlots[existing] = slot;
                        }
                        else if (passiveSlots.Count < MaxPassiveSupplySlots)
                        {
                            passiveSlots.Add(new PassiveSlot
                            {
                                data = data,
                                level = 1
                            });
                        }
                    }
                    break;
                }

                case UpgradeKind.PassiveLevelUp:
                {
                    int idx = FindPassiveIndex(option.passiveId);
                    if (idx >= 0)
                    {
                        PassiveSlot slot = passiveSlots[idx];
                        slot.level = option.targetLevel > 0
                            ? Mathf.Clamp(option.targetLevel, 1, MaxNormalLevel)
                            : Mathf.Min(slot.level + 1, MaxNormalLevel);
                        passiveSlots[idx] = slot;
                    }
                    else
                    {
                        PassiveDataSO data = option.passiveData != null ? option.passiveData : FindPassiveData(option.passiveId);
                        if (data != null && passiveSlots.Count < MaxPassiveSupplySlots)
                        {
                            passiveSlots.Add(new PassiveSlot
                            {
                                data = data,
                                level = 1
                            });
                        }
                    }
                    break;
                }
            }

            RecomputeAndPushModifiers();
            GameEvents.RaiseLoadoutChanged();
        }

        public void GetOwnedLoadout(List<OwnedSlotView> activeOut, List<OwnedSlotView> passiveOut)
        {
            EnsureInitialized();

            if (activeOut != null)
            {
                activeOut.Clear();
                for (int i = 0; i < activeSlots.Count; i++)
                {
                    ActiveWeaponSlot slot = activeSlots[i];
                    Sprite slotIcon = slot.isEvolved && slot.data.evoIcon != null
                        ? slot.data.evoIcon
                        : slot.data.icon;

                    activeOut.Add(new OwnedSlotView
                    {
                        isWeapon = true,
                        isEvolved = slot.isEvolved,
                        level = slot.level,
                        icon = slotIcon,
                        weaponId = slot.data.id,
                        passiveId = slot.data.pairedPassive
                    });
                }
            }

            if (passiveOut != null)
            {
                passiveOut.Clear();
                for (int i = 0; i < passiveSlots.Count; i++)
                {
                    PassiveSlot slot = passiveSlots[i];
                    passiveOut.Add(new OwnedSlotView
                    {
                        isWeapon = false,
                        isEvolved = false,
                        level = slot.level,
                        icon = slot.data.icon,
                        weaponId = slot.data.pairedWeapon,
                        passiveId = slot.data.id
                    });
                }
            }
        }

        private void CollectWeaponCandidates()
        {
            if (allWeapons == null)
            {
                return;
            }

            bool hasFreeActiveSlot = activeSlots.Count < MaxActiveWeaponSlots;

            for (int i = 0; i < allWeapons.Length; i++)
            {
                WeaponDataSO data = allWeapons[i];
                if (data == null)
                {
                    continue;
                }

                int ownedIdx = FindActiveWeaponIndex(data.id);
                PassiveDataSO pairedPassive = FindPassiveData(data.pairedPassive);
                Sprite synergySprite = pairedPassive != null ? pairedPassive.icon : null;

                if (ownedIdx >= 0)
                {
                    ActiveWeaponSlot slot = activeSlots[ownedIdx];
                    if (slot.isEvolved)
                    {
                        continue;
                    }

                    if (slot.level >= MaxNormalLevel)
                    {
                        if (HasPassive(data.pairedPassive))
                        {
                            string evoTitle = !string.IsNullOrEmpty(data.evoDisplayName)
                                ? data.evoDisplayName
                                : data.displayName;
                            string evoDesc = !string.IsNullOrEmpty(data.evoStats.upgradeSummary)
                                ? data.evoStats.upgradeSummary
                                : data.evoDescription;
                            Sprite evoSprite = data.evoIcon != null ? data.evoIcon : data.icon;

                            evoCandidates.Add(new UpgradeOption
                            {
                                kind = UpgradeKind.WeaponEvo,
                                weaponId = data.id,
                                passiveId = data.pairedPassive,
                                targetLevel = EvoLevel,
                                isEvo = true,
                                title = evoTitle,
                                description = evoDesc,
                                icon = evoSprite,
                                synergyIcon = synergySprite,
                                weaponData = data,
                                passiveData = pairedPassive
                            });
                        }
                    }
                    else
                    {
                        int nextLevel = slot.level + 1;
                        WeaponLevelStats nextStats = data.GetStats(nextLevel, false);
                        string desc = !string.IsNullOrEmpty(nextStats.upgradeSummary)
                            ? nextStats.upgradeSummary
                            : data.description;

                        normalCandidates.Add(new UpgradeOption
                        {
                            kind = UpgradeKind.WeaponLevelUp,
                            weaponId = data.id,
                            passiveId = data.pairedPassive,
                            targetLevel = nextLevel,
                            isEvo = false,
                            title = data.displayName,
                            description = desc,
                            icon = data.icon,
                            synergyIcon = synergySprite,
                            weaponData = data,
                            passiveData = pairedPassive
                        });

                        float weight = HasPassive(data.pairedPassive) ? 4.0f : 3.0f;
                        normalWeights.Add(weight);
                    }
                }
                else if (hasFreeActiveSlot)
                {
                    WeaponLevelStats lvl1Stats = data.GetStats(1, false);
                    string desc = !string.IsNullOrEmpty(lvl1Stats.upgradeSummary)
                        ? lvl1Stats.upgradeSummary
                        : data.description;

                    normalCandidates.Add(new UpgradeOption
                    {
                        kind = UpgradeKind.NewWeapon,
                        weaponId = data.id,
                        passiveId = data.pairedPassive,
                        targetLevel = 1,
                        isEvo = false,
                        title = data.displayName,
                        description = desc,
                        icon = data.icon,
                        synergyIcon = synergySprite,
                        weaponData = data,
                        passiveData = pairedPassive
                    });

                    normalWeights.Add(2.6f);
                }
            }
        }

        private void CollectPassiveCandidates()
        {
            if (allPassives == null)
            {
                return;
            }

            bool hasFreePassiveSlot = passiveSlots.Count < MaxPassiveSupplySlots;

            for (int i = 0; i < allPassives.Length; i++)
            {
                PassiveDataSO data = allPassives[i];
                if (data == null)
                {
                    continue;
                }

                int ownedIdx = FindPassiveIndex(data.id);
                WeaponDataSO pairedWeapon = FindWeaponData(data.pairedWeapon);
                Sprite synergySprite = pairedWeapon != null ? pairedWeapon.icon : null;

                if (ownedIdx >= 0)
                {
                    PassiveSlot slot = passiveSlots[ownedIdx];
                    if (slot.level >= MaxNormalLevel)
                    {
                        continue;
                    }

                    int nextLevel = slot.level + 1;
                    PassiveLevelStats nextStats = data.GetStats(nextLevel);
                    string desc = !string.IsNullOrEmpty(nextStats.upgradeSummary)
                        ? nextStats.upgradeSummary
                        : data.description;

                    normalCandidates.Add(new UpgradeOption
                    {
                        kind = UpgradeKind.PassiveLevelUp,
                        weaponId = data.pairedWeapon,
                        passiveId = data.id,
                        targetLevel = nextLevel,
                        isEvo = false,
                        title = data.displayName,
                        description = desc,
                        icon = data.icon,
                        synergyIcon = synergySprite,
                        weaponData = pairedWeapon,
                        passiveData = data
                    });

                    normalWeights.Add(2.0f);
                }
                else if (hasFreePassiveSlot)
                {
                    PassiveLevelStats lvl1Stats = data.GetStats(1);
                    string desc = !string.IsNullOrEmpty(lvl1Stats.upgradeSummary)
                        ? lvl1Stats.upgradeSummary
                        : data.description;

                    normalCandidates.Add(new UpgradeOption
                    {
                        kind = UpgradeKind.NewPassive,
                        weaponId = data.pairedWeapon,
                        passiveId = data.id,
                        targetLevel = 1,
                        isEvo = false,
                        title = data.displayName,
                        description = desc,
                        icon = data.icon,
                        synergyIcon = synergySprite,
                        weaponData = pairedWeapon,
                        passiveData = data
                    });

                    bool ownsPairedWeapon = FindActiveWeaponIndex(data.pairedWeapon) >= 0;
                    normalWeights.Add(ownsPairedWeapon ? 3.5f : 2.2f);
                }
            }
        }

        private void EquipNewWeapon(WeaponDataSO data)
        {
            IWeaponController controller = CreateWeaponController(data.id);
            if (controller == null)
            {
                return;
            }

            controller.Initialize(data, player, world);
            controller.SetLevel(1, false);

            activeSlots.Add(new ActiveWeaponSlot
            {
                data = data,
                controller = controller,
                level = 1,
                isEvolved = false
            });
        }

        private void UpgradeWeaponSlot(int slotIndex, int targetLevel, bool isEvolved)
        {
            ActiveWeaponSlot slot = activeSlots[slotIndex];
            slot.level = targetLevel;
            slot.isEvolved = isEvolved;
            activeSlots[slotIndex] = slot;
            slot.controller?.SetLevel(targetLevel, isEvolved);
        }

        private void RecomputeAndPushModifiers()
        {
            PlayerStatModifiers mods = metaBaselineModifiers;
            if (mods.moveSpeedMultiplier <= 0f) mods.moveSpeedMultiplier = 1f;
            if (mods.damageMultiplier <= 0f) mods.damageMultiplier = 1f;
            if (mods.cooldownMultiplier <= 0f) mods.cooldownMultiplier = 1f;
            if (mods.areaMultiplier <= 0f) mods.areaMultiplier = 1f;
            if (mods.durationMultiplier <= 0f) mods.durationMultiplier = 1f;
            if (mods.xpGainMultiplier <= 0f) mods.xpGainMultiplier = 1f;
            if (mods.projectileSpeedMultiplier <= 0f) mods.projectileSpeedMultiplier = 1f;

            for (int i = 0; i < passiveSlots.Count; i++)
            {
                PassiveSlot slot = passiveSlots[i];
                if (slot.data == null || slot.level <= 0)
                {
                    continue;
                }

                PassiveLevelStats stats = slot.data.GetStats(slot.level);
                switch (slot.data.id)
                {
                    case PassiveId.Scroll:
                        mods.xpGainMultiplier += stats.primaryValue;
                        break;

                    case PassiveId.EnergyDrink:
                        mods.hpRegenPerSecond += stats.primaryValue;
                        mods.maxHpBonus += stats.secondaryValue;
                        break;

                    case PassiveId.ExoBracer:
                        mods.durationMultiplier += stats.primaryValue;
                        mods.areaMultiplier += stats.secondaryValue;
                        break;

                    case PassiveId.EnergyCube:
                        mods.cooldownMultiplier -= stats.primaryValue;
                        break;

                    case PassiveId.SportsShoes:
                        mods.moveSpeedMultiplier += stats.primaryValue;
                        break;

                    case PassiveId.FitnessGuide:
                        mods.maxHpPercentBonus += stats.primaryValue;
                        break;

                    case PassiveId.HiPowerMagnet:
                        mods.magnetRadiusBonus += stats.primaryValue;
                        break;

                    case PassiveId.HEFuel:
                        mods.areaMultiplier += stats.primaryValue;
                        mods.projectileSpeedMultiplier += stats.secondaryValue;
                        break;
                }
            }

            mods.cooldownMultiplier = Mathf.Max(MinCooldownMultiplier, mods.cooldownMultiplier);
            mods.xpGainMultiplier = Mathf.Max(0.1f, mods.xpGainMultiplier);
            mods.durationMultiplier = Mathf.Max(0.25f, mods.durationMultiplier);
            mods.areaMultiplier = Mathf.Max(0.25f, mods.areaMultiplier);
            mods.damageMultiplier = Mathf.Max(0.1f, mods.damageMultiplier);
            mods.moveSpeedMultiplier = Mathf.Max(0.25f, mods.moveSpeedMultiplier);
            mods.projectileSpeedMultiplier = Mathf.Max(0.25f, mods.projectileSpeedMultiplier);
            mods.maxHpPercentBonus = Mathf.Max(0f, mods.maxHpPercentBonus);
            mods.magnetRadiusBonus = Mathf.Max(0f, mods.magnetRadiusBonus);

            player?.ApplyStatModifiers(in mods);
        }

        private static IWeaponController CreateWeaponController(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Kunai:
                    return new KunaiWeapon();
                case WeaponId.Forcefield:
                    return new ForcefieldWeapon();
                case WeaponId.Guardian:
                    return new GuardianWeapon();
                case WeaponId.LightningEmitter:
                    return new LightningEmitterWeapon();
                case WeaponId.SoccerBall:
                    return new SoccerBallWeapon();
                case WeaponId.Brick:
                    return new BrickWeapon();
                case WeaponId.Boomerang:
                    return new BoomerangWeapon();
                case WeaponId.Molotov:
                    return new MolotovWeapon();
                default:
                    return null;
            }
        }

        private static int PickWeightedIndex(List<float> weights)
        {
            float total = 0f;
            int count = weights.Count;
            for (int i = 0; i < count; i++)
            {
                total += weights[i];
            }

            if (total <= 0f)
            {
                return Random.Range(0, count);
            }

            float roll = Random.Range(0f, total);
            float accum = 0f;
            for (int i = 0; i < count; i++)
            {
                accum += weights[i];
                if (roll <= accum)
                {
                    return i;
                }
            }

            return count - 1;
        }

        private int FindActiveWeaponIndex(WeaponId id)
        {
            for (int i = 0; i < activeSlots.Count; i++)
            {
                if (activeSlots[i].data != null && activeSlots[i].data.id == id)
                {
                    return i;
                }
            }
            return -1;
        }

        private int FindPassiveIndex(PassiveId id)
        {
            for (int i = 0; i < passiveSlots.Count; i++)
            {
                if (passiveSlots[i].data != null && passiveSlots[i].data.id == id)
                {
                    return i;
                }
            }
            return -1;
        }

        private bool HasPassive(PassiveId id)
        {
            return FindPassiveIndex(id) >= 0;
        }

        private WeaponDataSO FindWeaponData(WeaponId id)
        {
            if (allWeapons == null)
            {
                return null;
            }

            for (int i = 0; i < allWeapons.Length; i++)
            {
                if (allWeapons[i] != null && allWeapons[i].id == id)
                {
                    return allWeapons[i];
                }
            }
            return null;
        }

        private PassiveDataSO FindPassiveData(PassiveId id)
        {
            if (allPassives == null)
            {
                return null;
            }

            for (int i = 0; i < allPassives.Length; i++)
            {
                if (allPassives[i] != null && allPassives[i].id == id)
                {
                    return allPassives[i];
                }
            }
            return null;
        }
    }
}
