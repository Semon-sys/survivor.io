using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurvivorIO.Core
{
    public static class GameLayers
    {
        public const int Player = 6;
        public const int Enemy = 7;
        public const int PlayerProjectile = 8;
        public const int Pickup = 9;
        public const int ArenaBoundary = 10;

        public const int PlayerMask = 1 << Player;
        public const int EnemyMask = 1 << Enemy;
        public const int PlayerProjectileMask = 1 << PlayerProjectile;
        public const int PickupMask = 1 << Pickup;
        public const int ArenaBoundaryMask = 1 << ArenaBoundary;
    }

    public enum WeaponId
    {
        Kunai = 0,
        Forcefield = 1,
        Guardian = 2,
        LightningEmitter = 3,
        SoccerBall = 4,
        Brick = 5,
        Boomerang = 6,
        Molotov = 7
    }

    public enum PassiveId
    {
        Scroll = 0,
        EnergyDrink = 1,
        ExoBracer = 2,
        EnergyCube = 3,
        SportsShoes = 4,
        FitnessGuide = 5,
        HiPowerMagnet = 6,
        HEFuel = 7
    }

    public enum EnemyArchetype
    {
        SwarmZombie = 0,
        FastRunner = 1,
        TankBrute = 2,
        MiniElite = 3,
        Boss = 4,
        SwarmFly = 5,
        GoblinRaider = 6,
        GoblinSlinger = 7,
        OrcWarrior = 8,
        OrcTank = 9,
        OrcWarlord = 10,
        ElfArcher = 11,
        ElfMage = 12,
        PoisonFlower = 13
    }

    public enum EnemyClass
    {
        Swarm = 0,
        Warrior = 1,
        Tank = 2,
        Ranged = 3,
        Mage = 4,
        MiniBoss = 5,
        Boss = 6
    }

    public enum EnemyAttackKind
    {
        MeleeContact = 0,
        RangedShot = 1,
        ArcaneSpread = 2,
        PoisonSpore = 3,
        ChargeDash = 4,
        BossBulletRing = 5
    }

    public enum PickupKind
    {
        HealMeat = 0,
        ScreenMagnet = 1,
        ScreenBomb = 2,
        LuckyChest = 3,
        OverdrivePill = 4,
        EnergyShield = 5,
        GoldPouch = 6
    }

    public enum CombatSfxId
    {
        WeaponFire = 0,
        EnemyHit = 1,
        CritHit = 2,
        EnemyDeath = 3,
        XpPickup = 4,
        PowerupPickup = 5,
        LuckyChest = 6,
        LevelUp = 7,
        EvoUnlock = 8,
        ShieldBreak = 9,
        CrateBreak = 10,
        BombExplosion = 11,
        BossAlert = 12,
        UiClick = 13,
        GachaReveal = 14
    }

    public enum XPGemTier
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    public enum UpgradeKind
    {
        NewWeapon = 0,
        WeaponLevelUp = 1,
        WeaponEvo = 2,
        NewPassive = 3,
        PassiveLevelUp = 4
    }

    public enum GamePhase
    {
        Playing = 0,
        Paused = 1,
        LevelUpDraft = 2,
        Victory = 3,
        GameOver = 4
    }

    [Serializable]
    public struct WeaponTechBonuses
    {
        public int extraKunaiPierce;
        public float kunaiSpeedBonus;
        public int extraLightningBolts;
        public float lightningAreaBonus;
        public float soccerDamageBonus;
        public float soccerDurationBonus;
        public float guardianSpinBonus;
        public float guardianKnockbackBonus;
        public float forcefieldRadiusBonus;
        public float forcefieldExtraSlow;
        public float fireAndBrickDamageBonus;
        public float fireAndBrickAreaBonus;
    }

    [Serializable]
    public struct PlayerStatModifiers
    {
        public float moveSpeedMultiplier;
        public float damageMultiplier;
        public float cooldownMultiplier;
        public float areaMultiplier;
        public float durationMultiplier;
        public float xpGainMultiplier;
        public float maxHpBonus;
        public float hpRegenPerSecond;
        public float magnetRadiusBonus;
        public float critChance;
        public float critDamageMultiplier;
        public float projectileSpeedMultiplier;
        public float maxHpPercentBonus;
        public WeaponTechBonuses techBonuses;

        public static PlayerStatModifiers Default => new PlayerStatModifiers
        {
            moveSpeedMultiplier = 1f,
            damageMultiplier = 1f,
            cooldownMultiplier = 1f,
            areaMultiplier = 1f,
            durationMultiplier = 1f,
            xpGainMultiplier = 1f,
            maxHpBonus = 0f,
            hpRegenPerSecond = 0f,
            magnetRadiusBonus = 0f,
            critChance = 0f,
            critDamageMultiplier = 2.0f,
            projectileSpeedMultiplier = 1.0f,
            maxHpPercentBonus = 0f,
            techBonuses = default
        };
    }

    [Serializable]
    public struct WeaponLevelStats
    {
        public float damage;
        public float cooldown;
        public float areaScale;
        public float duration;
        public float projectileSpeed;
        public int projectileCount;
        public int pierceCount;
        public float knockbackForce;
        public float slowMultiplier;
        public float slowDuration;
        public string upgradeSummary;
    }

    [Serializable]
    public struct PassiveLevelStats
    {
        public float primaryValue;
        public float secondaryValue;
        public string upgradeSummary;
    }

    public struct UpgradeOption
    {
        public UpgradeKind kind;
        public WeaponId weaponId;
        public PassiveId passiveId;
        public int targetLevel;
        public bool isEvo;
        public string title;
        public string description;
        public Sprite icon;
        public Sprite synergyIcon;
        public WeaponDataSO weaponData;
        public PassiveDataSO passiveData;
    }

    public struct OwnedSlotView
    {
        public bool isWeapon;
        public bool isEvolved;
        public int level;
        public Sprite icon;
        public WeaponId weaponId;
        public PassiveId passiveId;
    }

    [Serializable]
    public struct WaveStageEntry
    {
        public float startTimeSeconds;
        public float endTimeSeconds;
        public float spawnInterval;
        public int spawnBatchCount;
        public int maxAliveCap;
        public float hpMultiplier;
        public float speedMultiplier;
        public EnemyDataSO[] spawnPool;
        public float[] spawnWeights;
    }

    [Serializable]
    public struct SurgeEventEntry
    {
        public float triggerTimeSeconds;
        public EnemyDataSO enemyData;
        public int count;
        public bool isCircleFormation;
        public string announcement;
    }

    [Serializable]
    public struct BossEventEntry
    {
        public float triggerTimeSeconds;
        public EnemyDataSO bossData;
        public float arenaHalfWidth;
        public float arenaHalfHeight;
        public bool isFinalBoss;
    }

    public interface IDamageable
    {
        bool IsAlive { get; }
        bool IsBoss { get; }
        Transform TargetTransform { get; }
        Vector2 WorldPosition { get; }
        void TakeDamage(float amount, Vector2 knockbackImpulse, bool isCrit = false);
        void ApplySlow(float slowMultiplier, float duration);
    }

    public interface IPoolable
    {
        int PoolKey { get; set; }
        void OnSpawnFromPool();
        void OnReturnToPool();
    }

    public interface IMagnetizable
    {
        bool IsMagnetized { get; }
        void BeginMagnetPull(Transform target);
    }

    public interface IInputProvider
    {
        Vector2 MoveInput { get; }
        bool IsPointerActive { get; }
    }

    public interface IPlayerContext
    {
        Transform PlayerTransform { get; }
        Vector2 Position { get; }
        Vector2 FacingDirection { get; }
        bool IsAlive { get; }
        float CurrentHp { get; }
        float MaxHp { get; }
        int CurrentLevel { get; }
        float MagnetRadius { get; }
        PlayerStatModifiers StatModifiers { get; }
        void Heal(float amount);
        void AddExperience(int rawAmount);
        void ApplyStatModifiers(in PlayerStatModifiers modifiers);
        void SetBossArenaBounds(bool active, Vector2 center, Vector2 halfExtents);
    }

    public interface ICombatWorld
    {
        Camera GameplayCamera { get; }
        IPlayerContext Player { get; }
        int ActiveEnemyCount { get; }
        IDamageable FindNearestEnemy(Vector2 origin, float maxRange);
        int FindRandomEnemiesInRadius(Vector2 origin, float radius, IDamageable[] resultsBuffer, int maxCount);
        GameObject SpawnPooled(GameObject prefab, Vector3 position, Quaternion rotation);
        void ReleasePooled(GameObject instance);
        void SpawnDamageNumber(Vector2 worldPos, int amount, bool isCrit = false, bool isHeal = false);
        void TriggerScreenWideMagnet();
        void TriggerScreenClearBomb(float damage);
        void SpawnXPGem(Vector2 worldPos, XPGemTier tier, int xpValue);
        void SpawnPickup(Vector2 worldPos, PickupKind kind);
        void RegisterKill(bool isBoss, string bossName);
        int RunBonusGold { get; }
        void AddRunBonusGold(int amount);
    }

    public interface IWeaponController
    {
        WeaponDataSO Data { get; }
        int CurrentLevel { get; }
        bool IsEvolved { get; }
        void Initialize(WeaponDataSO data, IPlayerContext player, ICombatWorld world);
        void SetLevel(int level, bool isEvolved);
        void TickWeapon(float dt);
        void Cleanup();
    }

    public interface IUpgradeProvider
    {
        int MaxActiveSlots { get; }
        int MaxPassiveSlots { get; }
        int RollUpgradeOptions(List<UpgradeOption> results, int maxCount);
        void ApplyUpgrade(in UpgradeOption option);
        void GetOwnedLoadout(List<OwnedSlotView> activeOut, List<OwnedSlotView> passiveOut);
        bool GrantInstantRandomUpgrade(out UpgradeOption grantedOption);
    }

    public interface IDamageNumberSpawner
    {
        void SpawnDamageNumber(Vector2 worldPos, int amount, bool isCrit = false, bool isHeal = false);
    }

    // Note: WeaponDataSO, PassiveDataSO, EnemyDataSO, and WaveConfigSO are defined in
    // their own matching .cs files under Assets/_Project/Scripts/Core/ (namespace SurvivorIO.Core)
    // so Unity serializes valid m_Script GUIDs on all ScriptableObject .asset files.

    public static class GameServices
    {
        public static IPlayerContext Player { get; set; }
        public static ICombatWorld CombatWorld { get; set; }
        public static IUpgradeProvider UpgradeProvider { get; set; }
        public static IInputProvider InputProvider { get; set; }
        public static IDamageNumberSpawner DamageNumbers { get; set; }

        public static void Reset()
        {
            Player = null;
            CombatWorld = null;
            UpgradeProvider = null;
            InputProvider = null;
            DamageNumbers = null;
        }
    }

    public static class GameEvents
    {
        public static event Action<float, float> OnPlayerHPChanged;
        public static event Action<int, int, int> OnPlayerXPChanged;
        public static event Action<int> OnPlayerLevelUp;
        public static event Action<int> OnKillCountChanged;
        public static event Action<float, float> OnWaveTimeUpdated;
        public static event Action<string, float, float> OnBossSpawned;
        public static event Action<float, float> OnBossHPChanged;
        public static event Action<string> OnBossDefeated;
        public static event Action OnLoadoutChanged;
        public static event Action<GamePhase> OnGamePhaseChanged;
        public static event Action OnPlayerDied;
        public static event Action OnVictoryAchieved;
        public static event Action<UpgradeOption> OnUpgradeChosen;
        public static event Action OnRestartRequested;
        public static event Action<string> OnWaveAnnouncement;
        public static event Action<int> OnRunGoldChanged;
        public static event Action<int> OnComboUpdated;
        public static event Action<bool, float, int> OnBuffStateChanged;
        public static event Action<float, float> OnCameraShakeRequested;
        public static event Action<Color, float> OnScreenFlashRequested;
        public static event Action<CombatSfxId> OnCombatSfxRequested;
        public static event Action<Vector2, Color, int, float> OnBurstVfxRequested;
        public static event Action<float, bool> OnDamageDealtToEnemy;
        public static event Action<string, float, bool> OnDamageSourceDealt;
        public static event Action<float, float, float> OnDpsUpdated;
        public static event Action OnUnlimitedModeActivated;
        public static event Action<int> OnLuckyChestSpinRequested;
        public static event Action OnRevivePromptRequested;
        public static event Action OnPlayerRevived;
        public static event Action<bool> OnLowHpStateChanged;
        public static event Action<float> OnHitstopRequested;

        public static bool HasLuckyChestSpinListeners => OnLuckyChestSpinRequested != null;
        public static bool HasRevivePromptListeners => OnRevivePromptRequested != null;

        public static void RaisePlayerHPChanged(float current, float max) => OnPlayerHPChanged?.Invoke(current, max);
        public static void RaisePlayerXPChanged(int currentXp, int xpToNext, int level) => OnPlayerXPChanged?.Invoke(currentXp, xpToNext, level);
        public static void RaisePlayerLevelUp(int newLevel) => OnPlayerLevelUp?.Invoke(newLevel);
        public static void RaiseKillCountChanged(int totalKills) => OnKillCountChanged?.Invoke(totalKills);
        public static void RaiseWaveTimeUpdated(float elapsedSeconds, float totalSeconds) => OnWaveTimeUpdated?.Invoke(elapsedSeconds, totalSeconds);
        public static void RaiseBossSpawned(string bossName, float currentHp, float maxHp) => OnBossSpawned?.Invoke(bossName, currentHp, maxHp);
        public static void RaiseBossHPChanged(float currentHp, float maxHp) => OnBossHPChanged?.Invoke(currentHp, maxHp);
        public static void RaiseBossDefeated(string bossName) => OnBossDefeated?.Invoke(bossName);
        public static void RaiseLoadoutChanged() => OnLoadoutChanged?.Invoke();
        public static void RaiseGamePhaseChanged(GamePhase phase) => OnGamePhaseChanged?.Invoke(phase);
        public static void RaisePlayerDied() => OnPlayerDied?.Invoke();
        public static void RaiseVictoryAchieved() => OnVictoryAchieved?.Invoke();
        public static void RaiseUpgradeChosen(UpgradeOption option) => OnUpgradeChosen?.Invoke(option);
        public static void RaiseRestartRequested() => OnRestartRequested?.Invoke();
        public static void RaiseWaveAnnouncement(string message) => OnWaveAnnouncement?.Invoke(message);
        public static void RaiseRunGoldChanged(int totalRunGold) => OnRunGoldChanged?.Invoke(totalRunGold);
        public static void RaiseComboUpdated(int comboCount) => OnComboUpdated?.Invoke(comboCount);
        public static void RaiseBuffStateChanged(bool overdriveActive, float overdriveRemaining, int shieldCharges)
            => OnBuffStateChanged?.Invoke(overdriveActive, overdriveRemaining, shieldCharges);
        public static void RaiseCameraShakeRequested(float intensity, float duration) => OnCameraShakeRequested?.Invoke(intensity, duration);
        public static void RaiseScreenFlashRequested(Color color, float duration) => OnScreenFlashRequested?.Invoke(color, duration);
        public static void RaiseCombatSfxRequested(CombatSfxId sfxId) => OnCombatSfxRequested?.Invoke(sfxId);
        public static void RaiseBurstVfxRequested(Vector2 worldPos, Color color, int count = 6, float scale = 1f)
            => OnBurstVfxRequested?.Invoke(worldPos, color, count, scale);
        public static void RaiseDamageDealtToEnemy(float damage, bool isCrit) => OnDamageDealtToEnemy?.Invoke(damage, isCrit);
        public static void RaiseDamageSourceDealt(string sourceName, float damage, bool isCrit)
        {
            DamageSourceTracker.Record(sourceName, damage, isCrit);
            OnDamageSourceDealt?.Invoke(sourceName, damage, isCrit);
        }
        public static void RaiseDpsUpdated(float currentDps, float peakDps, float totalDamage) => OnDpsUpdated?.Invoke(currentDps, peakDps, totalDamage);
        public static void RaiseUnlimitedModeActivated() => OnUnlimitedModeActivated?.Invoke();
        public static void RaiseLuckyChestSpinRequested(int rollCount) => OnLuckyChestSpinRequested?.Invoke(rollCount);
        public static void RaiseRevivePromptRequested() => OnRevivePromptRequested?.Invoke();
        public static void RaisePlayerRevived() => OnPlayerRevived?.Invoke();
        public static void RaiseLowHpStateChanged(bool isLowHp) => OnLowHpStateChanged?.Invoke(isLowHp);
        public static void RaiseHitstopRequested(float durationSeconds) => OnHitstopRequested?.Invoke(durationSeconds);

        public static void ClearAllListeners()
        {
            OnPlayerHPChanged = null;
            OnPlayerXPChanged = null;
            OnPlayerLevelUp = null;
            OnKillCountChanged = null;
            OnWaveTimeUpdated = null;
            OnBossSpawned = null;
            OnBossHPChanged = null;
            OnBossDefeated = null;
            OnLoadoutChanged = null;
            OnGamePhaseChanged = null;
            OnPlayerDied = null;
            OnVictoryAchieved = null;
            OnUpgradeChosen = null;
            OnRestartRequested = null;
            OnWaveAnnouncement = null;
            OnRunGoldChanged = null;
            OnComboUpdated = null;
            OnBuffStateChanged = null;
            OnCameraShakeRequested = null;
            OnScreenFlashRequested = null;
            OnCombatSfxRequested = null;
            OnBurstVfxRequested = null;
            OnDamageDealtToEnemy = null;
            OnDamageSourceDealt = null;
            OnDpsUpdated = null;
            OnUnlimitedModeActivated = null;
            OnLuckyChestSpinRequested = null;
            OnRevivePromptRequested = null;
            OnPlayerRevived = null;
            OnLowHpStateChanged = null;
            OnHitstopRequested = null;
            DamageAttribution.Reset();
            DamageSourceTracker.Reset();
        }
    }

    /// <summary>
    /// Zero-GC ambient damage source attribution stack so weapons, pets, and hero skills can
    /// tag IDamageable.TakeDamage calls without changing the IDamageable interface signature.
    /// </summary>
    public static class DamageAttribution
    {
        private const int MaxStackDepth = 16;
        private static readonly string[] SourceStack = new string[MaxStackDepth];
        private static int stackDepth;

        public static string CurrentSource => stackDepth > 0 ? SourceStack[stackDepth - 1] : null;
        public static string CurrentSourceOrDefault =>
            stackDepth > 0 && !string.IsNullOrEmpty(SourceStack[stackDepth - 1])
                ? SourceStack[stackDepth - 1]
                : "Other";

        public static void BeginSource(string sourceName)
        {
            if (stackDepth < MaxStackDepth)
            {
                SourceStack[stackDepth] = sourceName;
            }
            stackDepth++;
        }

        public static void EndSource()
        {
            if (stackDepth <= 0)
            {
                return;
            }

            stackDepth--;
            if (stackDepth < MaxStackDepth)
            {
                SourceStack[stackDepth] = null;
            }
        }

        public static Scope Push(string sourceName)
        {
            BeginSource(sourceName);
            return new Scope(true);
        }

        public static void Reset()
        {
            int clearCount = stackDepth < MaxStackDepth ? stackDepth : MaxStackDepth;
            for (int i = 0; i < clearCount; i++)
            {
                SourceStack[i] = null;
            }
            stackDepth = 0;
        }

        public readonly struct Scope : IDisposable
        {
            private readonly bool active;

            internal Scope(bool isActive)
            {
                active = isActive;
            }

            public void Dispose()
            {
                if (active)
                {
                    EndSource();
                }
            }
        }
    }

    /// <summary>
    /// Zero-allocation character buffer formatters for TMP_Text.SetCharArray.
    /// </summary>
    public static class FastCharFormatter
    {
        public static int WriteInt(char[] buffer, int startIndex, int value)
        {
            if (buffer == null || startIndex >= buffer.Length)
            {
                return startIndex;
            }

            int pos = startIndex;
            if (value < 0)
            {
                buffer[pos++] = '-';
                if (value == int.MinValue)
                {
                    value = int.MaxValue;
                }
                else
                {
                    value = -value;
                }
            }

            if (value == 0)
            {
                if (pos < buffer.Length)
                {
                    buffer[pos++] = '0';
                }
                return pos;
            }

            int digitStart = pos;
            while (value > 0 && pos < buffer.Length)
            {
                int next = value / 10;
                int digit = value - next * 10;
                buffer[pos++] = (char)('0' + digit);
                value = next;
            }

            int left = digitStart;
            int right = pos - 1;
            while (left < right)
            {
                char tmp = buffer[left];
                buffer[left] = buffer[right];
                buffer[right] = tmp;
                left++;
                right--;
            }

            return pos;
        }

        public static int WritePrefixInt(char[] buffer, string prefix, int value)
        {
            int pos = 0;
            if (prefix != null)
            {
                int len = Mathf.Min(prefix.Length, buffer.Length);
                for (int i = 0; i < len; i++)
                {
                    buffer[pos++] = prefix[i];
                }
            }

            return WriteInt(buffer, pos, value);
        }

        public static int WriteTimeMMSS(char[] buffer, float totalSeconds)
        {
            if (buffer == null || buffer.Length < 5)
            {
                return 0;
            }

            int clamped = Mathf.Max(0, Mathf.FloorToInt(totalSeconds));
            int minutes = clamped / 60;
            int seconds = clamped - minutes * 60;
            if (minutes > 99) minutes = 99;

            buffer[0] = (char)('0' + (minutes / 10));
            buffer[1] = (char)('0' + (minutes % 10));
            buffer[2] = ':';
            buffer[3] = (char)('0' + (seconds / 10));
            buffer[4] = (char)('0' + (seconds % 10));
            return 5;
        }
    }
}
