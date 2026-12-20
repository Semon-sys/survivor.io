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
        public const string FallbackHealTitle = "Heal Meat";
        public const string FallbackGoldTitle = "Gold Bag";

        private const int FallbackHealSentinelLevel = -101;
        private const int FallbackGoldSentinelLevel = -102;
        private const float FallbackHealPercent = 0.30f;
        private const int FallbackGoldAmount = 100;

        // Global in-run stat modifier caps
        public const float MaxInRunDamageMultiplier = 3.0f;
        public const float MinCooldownMultiplier = 0.45f;
        public const float MaxCooldownMultiplier = 2.0f;
        public const float MaxAreaMultiplier = 1.85f;
        public const float MaxMoveSpeedMultiplier = 1.85f;
        public const float MaxProjectileSpeedMultiplier = 1.75f;
        public const float MaxDurationMultiplier = 1.75f;
        public const float MaxXpGainMultiplier = 2.5f;
        public const float MaxHpPercentBonusCap = 1.5f;
        public const float MaxMagnetRadiusBonusCap = 6.0f;

        [Header("Catalog")]
        [SerializeField] private WeaponDataSO[] allWeapons;
        [SerializeField] private PassiveDataSO[] allPassives;
        [SerializeField] private WeaponId startingWeapon = WeaponId.Kunai;

        [Header("Fallback Consumable Icons (Optional)")]
        [SerializeField] private Sprite fallbackHealIcon;
        [SerializeField] private Sprite fallbackGoldIcon;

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
        private readonly List<UpgradeOption> rerollExcludeScratch = new List<UpgradeOption>(4);

        public bool GrantInstantRandomUpgrade(out UpgradeOption grantedOption)
        {
            grantedOption = default;
            int rolled = RollUpgradeOptions(instantUpgradeScratch, 2);
            if (rolled <= 0)
            {
                return false;
            }

            // Pick index 0 normally (prioritizing EVO), or randomize between fallback consumables when maxed
            int pickIndex = (rolled > 1 && IsFallbackConsumableOption(instantUpgradeScratch[0]))
                ? Random.Range(0, rolled)
                : 0;
            grantedOption = instantUpgradeScratch[pickIndex];
            ApplyUpgrade(in grantedOption);
            GameEvents.RaiseUpgradeChosen(grantedOption);
            return true;
        }

        /// <summary>
        /// Grants multiple random upgrades (e.g. 1x / 3x / 5x Lucky Chest Spin Wheel) and populates outNames.
        /// Returns the number of upgrades granted.
        /// </summary>
        public int GrantRandomUpgrades(int count, List<string> outNames)
        {
            EnsureInitialized();
            outNames?.Clear();

            if (count <= 0)
            {
                return 0;
            }

            int grantedCount = 0;
            for (int i = 0; i < count; i++)
            {
                if (!GrantInstantRandomUpgrade(out UpgradeOption granted))
                {
                    break;
                }

                grantedCount++;
                if (outNames != null)
                {
                    if (granted.isEvo || granted.kind == UpgradeKind.WeaponEvo)
                    {
                        outNames.Add(granted.title + " (EVO!)");
                    }
                    else if (IsFallbackHealOption(in granted))
                    {
                        outNames.Add("Heal Meat (+30% HP)");
                    }
                    else if (IsFallbackGoldOption(in granted))
                    {
                        outNames.Add("Gold Bag (+100G)");
                    }
                    else if (granted.targetLevel > 0)
                    {
                        outNames.Add(granted.title + " Lv." + granted.targetLevel);
                    }
                    else
                    {
                        outNames.Add(granted.title ?? "Upgrade");
                    }
                }
            }

            return grantedCount;
        }

        /// <summary>
        /// Rerolls the current draft options, preferring different candidates than those currently in results.
        /// </summary>
        public int RerollUpgradeOptions(List<UpgradeOption> results)
        {
            return RerollUpgradeOptions(results, 3);
        }

        public int RerollUpgradeOptions(List<UpgradeOption> results, int maxCount)
        {
            EnsureInitialized();

            if (results == null || maxCount <= 0)
            {
                return 0;
            }

            rerollExcludeScratch.Clear();
            for (int i = 0; i < results.Count; i++)
            {
                rerollExcludeScratch.Add(results[i]);
            }

            results.Clear();
            evoCandidates.Clear();
            normalCandidates.Clear();
            normalWeights.Clear();

            CollectWeaponCandidates();
            CollectPassiveCandidates();

            // 1. Prioritize EVO options first (guaranteed slot whenever eligible)
            while (evoCandidates.Count > 0 && results.Count < maxCount)
            {
                int pickIdx = PickIndexAvoidingPrevious(evoCandidates, null, rerollExcludeScratch);
                results.Add(evoCandidates[pickIdx]);

                int last = evoCandidates.Count - 1;
                evoCandidates[pickIdx] = evoCandidates[last];
                evoCandidates.RemoveAt(last);
            }

            // 2. Prefer candidates not in previous hand; fall back to remaining candidates if pool is small
            while (normalCandidates.Count > 0 && results.Count < maxCount)
            {
                int pickIdx = PickIndexAvoidingPrevious(normalCandidates, normalWeights, rerollExcludeScratch);
                results.Add(normalCandidates[pickIdx]);

                int last = normalCandidates.Count - 1;
                normalCandidates[pickIdx] = normalCandidates[last];
                normalCandidates.RemoveAt(last);
                normalWeights[pickIdx] = normalWeights[last];
                normalWeights.RemoveAt(last);
            }

            rerollExcludeScratch.Clear();

            if (results.Count == 0)
            {
                AppendFallbackConsumables(results, maxCount);
            }

            return results.Count;
        }

        public void SetupFallbackIcons(Sprite healIcon, Sprite goldIcon)
        {
            fallbackHealIcon = healIcon;
            fallbackGoldIcon = goldIcon;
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
            startingWeapon = weaponId;
            if (isInitialized)
            {
                // If initialized early before meta loadout arrived (only Lv.1 starting weapon equipped),
                // cleanly swap slot 0 to the requested meta starting weapon so non-Kunai weapons always work.
                if (activeSlots.Count == 1
                    && activeSlots[0].level == 1
                    && !activeSlots[0].isEvolved
                    && activeSlots[0].data != null
                    && activeSlots[0].data.id != weaponId)
                {
                    WeaponDataSO newStart = FindWeaponData(weaponId);
                    if (newStart != null)
                    {
                        activeSlots[0].controller?.Cleanup();
                        activeSlots.Clear();
                        EquipNewWeapon(newStart);
                        GameEvents.RaiseLoadoutChanged();
                    }
                }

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
                IWeaponController ctrl = activeSlots[i].controller;
                if (ctrl == null)
                {
                    continue;
                }

                try
                {
                    ctrl.TickWeapon(dt);
                }
                catch (System.Exception ex)
                {
                    Debug.LogException(ex, this);
                }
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

            // 3. When all 6+6 active & passive slots are maxed, provide fallback consumables
            if (results.Count == 0)
            {
                AppendFallbackConsumables(results, maxCount);
            }

            return results.Count;
        }

        public void ApplyUpgrade(in UpgradeOption option)
        {
            EnsureInitialized();

            if (IsFallbackHealOption(in option))
            {
                if (player != null && player.IsAlive)
                {
                    float healAmount = Mathf.Max(10f, player.MaxHp * FallbackHealPercent);
                    player.Heal(healAmount);
                    world?.SpawnDamageNumber(
                        player.Position + new Vector2(0f, 0.7f),
                        Mathf.RoundToInt(healAmount),
                        isCrit: false,
                        isHeal: true);
                    GameEvents.RaiseBurstVfxRequested(player.Position, new Color(0.32f, 1f, 0.52f, 1f), 8, 1.0f);
                }
                GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
                return;
            }

            if (IsFallbackGoldOption(in option))
            {
                world?.AddRunBonusGold(FallbackGoldAmount);
                if (player != null)
                {
                    GameEvents.RaiseBurstVfxRequested(player.Position, new Color(1f, 0.84f, 0.20f, 1f), 8, 1.0f);
                }
                GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
                return;
            }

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
                            ActiveWeaponSlot slot = activeSlots[existing];
                            if (!slot.isEvolved && slot.level < MaxNormalLevel)
                            {
                                UpgradeWeaponSlot(existing, Mathf.Min(slot.level + 1, MaxNormalLevel), false);
                            }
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
                        ActiveWeaponSlot slot = activeSlots[idx];
                        if (!slot.isEvolved && slot.level < MaxNormalLevel)
                        {
                            int nextLvl = option.targetLevel > slot.level
                                ? option.targetLevel
                                : slot.level + 1;
                            UpgradeWeaponSlot(idx, Mathf.Clamp(nextLvl, 1, MaxNormalLevel), false);
                        }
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
                        ActiveWeaponSlot slot = activeSlots[idx];
                        if (!slot.isEvolved && slot.level >= MaxNormalLevel)
                        {
                            UpgradeWeaponSlot(idx, EvoLevel, true);
                            GameEvents.RaiseCombatSfxRequested(CombatSfxId.EvoUnlock);
                            GameEvents.RaiseScreenFlashRequested(new Color(1f, 0.85f, 0.25f, 0.35f), 0.25f);
                            GameEvents.RaiseHitstopRequested(0.045f);
                        }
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
                            if (slot.level < MaxNormalLevel)
                            {
                                slot.level = Mathf.Clamp(slot.level + 1, 1, MaxNormalLevel);
                                passiveSlots[existing] = slot;
                            }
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
                        if (slot.level < MaxNormalLevel)
                        {
                            int nextLvl = option.targetLevel > slot.level
                                ? option.targetLevel
                                : slot.level + 1;
                            slot.level = Mathf.Clamp(nextLvl, 1, MaxNormalLevel);
                            passiveSlots[idx] = slot;
                        }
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
                    if (slot.isEvolved || slot.level >= EvoLevel)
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
            if (slotIndex < 0 || slotIndex >= activeSlots.Count)
            {
                return;
            }

            ActiveWeaponSlot slot = activeSlots[slotIndex];
            // Once Evolved, a weapon is permanently capped at Evo (Level 6) and can never level up or downgrade again.
            if (slot.isEvolved || slot.level >= EvoLevel)
            {
                return;
            }

            int clampedLevel = isEvolved ? EvoLevel : Mathf.Clamp(targetLevel, 1, MaxNormalLevel);
            slot.level = clampedLevel;
            slot.isEvolved = isEvolved;
            activeSlots[slotIndex] = slot;
            slot.controller?.SetLevel(clampedLevel, isEvolved);
        }

        private void RecomputeAndPushModifiers()
        {
            PlayerStatModifiers mods = metaBaselineModifiers;
            float metaDamageMult = mods.damageMultiplier > 0f ? mods.damageMultiplier : 1f;
            float inRunDamageMult = 1f;

            if (mods.moveSpeedMultiplier <= 0f) mods.moveSpeedMultiplier = 1f;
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

                int clampedLevel = Mathf.Clamp(slot.level, 1, MaxNormalLevel);
                PassiveLevelStats stats = slot.data.GetStats(clampedLevel);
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

            // Enforce ironclad global stat modifier caps
            inRunDamageMult = Mathf.Clamp(inRunDamageMult, 0.1f, MaxInRunDamageMultiplier);
            mods.damageMultiplier = Mathf.Max(0.1f, metaDamageMult * inRunDamageMult);
            mods.cooldownMultiplier = Mathf.Clamp(mods.cooldownMultiplier, MinCooldownMultiplier, MaxCooldownMultiplier);
            mods.areaMultiplier = Mathf.Clamp(mods.areaMultiplier, 0.25f, MaxAreaMultiplier);
            mods.moveSpeedMultiplier = Mathf.Clamp(mods.moveSpeedMultiplier, 0.25f, MaxMoveSpeedMultiplier);
            mods.projectileSpeedMultiplier = Mathf.Clamp(mods.projectileSpeedMultiplier, 0.25f, MaxProjectileSpeedMultiplier);
            mods.durationMultiplier = Mathf.Clamp(mods.durationMultiplier, 0.25f, MaxDurationMultiplier);
            mods.xpGainMultiplier = Mathf.Clamp(mods.xpGainMultiplier, 0.1f, MaxXpGainMultiplier);
            mods.maxHpPercentBonus = Mathf.Clamp(mods.maxHpPercentBonus, -0.6f, MaxHpPercentBonusCap);
            mods.magnetRadiusBonus = Mathf.Clamp(mods.magnetRadiusBonus, 0f, MaxMagnetRadiusBonusCap);

            // Cap per-weapon tech bonuses so stacked meta tech cannot break per-weapon caps
            WeaponTechBonuses tech = mods.techBonuses;
            tech.extraKunaiPierce = Mathf.Clamp(tech.extraKunaiPierce, 0, 3);
            tech.kunaiSpeedBonus = Mathf.Clamp(tech.kunaiSpeedBonus, 0f, 0.40f);
            tech.extraLightningBolts = Mathf.Clamp(tech.extraLightningBolts, 0, 2);
            tech.lightningAreaBonus = Mathf.Clamp(tech.lightningAreaBonus, 0f, 0.45f);
            tech.soccerDamageBonus = Mathf.Clamp(tech.soccerDamageBonus, 0f, 0.60f);
            tech.soccerDurationBonus = Mathf.Clamp(tech.soccerDurationBonus, 0f, 1.25f);
            tech.guardianSpinBonus = Mathf.Clamp(tech.guardianSpinBonus, 0f, 0.50f);
            tech.guardianKnockbackBonus = Mathf.Clamp(tech.guardianKnockbackBonus, 0f, 0.60f);
            tech.forcefieldRadiusBonus = Mathf.Clamp(tech.forcefieldRadiusBonus, 0f, 0.40f);
            tech.forcefieldExtraSlow = Mathf.Clamp(tech.forcefieldExtraSlow, 0f, 0.25f);
            tech.fireAndBrickDamageBonus = Mathf.Clamp(tech.fireAndBrickDamageBonus, 0f, 0.60f);
            tech.fireAndBrickAreaBonus = Mathf.Clamp(tech.fireAndBrickAreaBonus, 0f, 0.40f);
            mods.techBonuses = tech;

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

        private static bool IsFallbackHealOption(in UpgradeOption option)
        {
            return option.targetLevel == FallbackHealSentinelLevel
                || (option.weaponData == null && option.passiveData == null
                    && string.Equals(option.title, FallbackHealTitle, System.StringComparison.Ordinal));
        }

        private static bool IsFallbackGoldOption(in UpgradeOption option)
        {
            return option.targetLevel == FallbackGoldSentinelLevel
                || (option.weaponData == null && option.passiveData == null
                    && string.Equals(option.title, FallbackGoldTitle, System.StringComparison.Ordinal));
        }

        private static bool IsFallbackConsumableOption(in UpgradeOption option)
        {
            return IsFallbackHealOption(in option) || IsFallbackGoldOption(in option);
        }

        private void AppendFallbackConsumables(List<UpgradeOption> results, int maxCount)
        {
            if (results.Count < maxCount)
            {
                results.Add(new UpgradeOption
                {
                    kind = UpgradeKind.NewPassive,
                    weaponId = WeaponId.Kunai,
                    passiveId = PassiveId.EnergyDrink,
                    targetLevel = FallbackHealSentinelLevel,
                    isEvo = false,
                    title = FallbackHealTitle,
                    description = "Restore 30% Max HP immediately.",
                    icon = ResolveFallbackHealIcon(),
                    synergyIcon = null,
                    weaponData = null,
                    passiveData = null
                });
            }

            if (results.Count < maxCount)
            {
                results.Add(new UpgradeOption
                {
                    kind = UpgradeKind.NewPassive,
                    weaponId = WeaponId.Kunai,
                    passiveId = PassiveId.Scroll,
                    targetLevel = FallbackGoldSentinelLevel,
                    isEvo = false,
                    title = FallbackGoldTitle,
                    description = "Gain +100 Bonus Gold for this run.",
                    icon = ResolveFallbackGoldIcon(),
                    synergyIcon = null,
                    weaponData = null,
                    passiveData = null
                });
            }
        }

        private Sprite ResolveFallbackHealIcon()
        {
            if (fallbackHealIcon != null)
            {
                return fallbackHealIcon;
            }

            PassiveDataSO energyDrink = FindPassiveData(PassiveId.EnergyDrink);
            if (energyDrink != null && energyDrink.icon != null)
            {
                return energyDrink.icon;
            }

            PassiveDataSO fitness = FindPassiveData(PassiveId.FitnessGuide);
            return fitness != null ? fitness.icon : null;
        }

        private Sprite ResolveFallbackGoldIcon()
        {
            if (fallbackGoldIcon != null)
            {
                return fallbackGoldIcon;
            }

            PassiveDataSO scroll = FindPassiveData(PassiveId.Scroll);
            if (scroll != null && scroll.icon != null)
            {
                return scroll.icon;
            }

            PassiveDataSO magnet = FindPassiveData(PassiveId.HiPowerMagnet);
            return magnet != null ? magnet.icon : null;
        }

        private static bool MatchesOption(in UpgradeOption a, in UpgradeOption b)
        {
            if (a.kind != b.kind)
            {
                return false;
            }

            if (a.kind == UpgradeKind.NewPassive || a.kind == UpgradeKind.PassiveLevelUp)
            {
                return a.passiveId == b.passiveId;
            }

            return a.weaponId == b.weaponId;
        }

        private static int PickIndexAvoidingPrevious(
            List<UpgradeOption> candidates,
            List<float> weights,
            List<UpgradeOption> previousOptions)
        {
            int count = candidates.Count;
            if (count <= 1)
            {
                return 0;
            }

            float freshTotalWeight = 0f;
            int freshCount = 0;

            for (int i = 0; i < count; i++)
            {
                UpgradeOption candidate = candidates[i];
                bool seenBefore = false;
                for (int p = 0; p < previousOptions.Count; p++)
                {
                    UpgradeOption prev = previousOptions[p];
                    if (MatchesOption(in candidate, in prev))
                    {
                        seenBefore = true;
                        break;
                    }
                }

                if (!seenBefore)
                {
                    freshCount++;
                    freshTotalWeight += weights != null ? weights[i] : 1f;
                }
            }

            if (freshCount > 0)
            {
                float roll = Random.Range(0f, freshTotalWeight > 0f ? freshTotalWeight : freshCount);
                float accum = 0f;
                int lastFresh = -1;
                for (int i = 0; i < count; i++)
                {
                    UpgradeOption candidate = candidates[i];
                    bool seenBefore = false;
                    for (int p = 0; p < previousOptions.Count; p++)
                    {
                        UpgradeOption prev = previousOptions[p];
                        if (MatchesOption(in candidate, in prev))
                        {
                            seenBefore = true;
                            break;
                        }
                    }

                    if (!seenBefore)
                    {
                        lastFresh = i;
                        accum += weights != null && freshTotalWeight > 0f ? weights[i] : 1f;
                        if (roll <= accum)
                        {
                            return i;
                        }
                    }
                }

                if (lastFresh >= 0)
                {
                    return lastFresh;
                }
            }

            return weights != null ? PickWeightedIndex(weights) : Random.Range(0, count);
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
