using System;
using System.Collections.Generic;
using SurvivorIO.Core;
using SurvivorIO.Enemies;
using UnityEngine;
using UnityEngine.Pool;

namespace SurvivorIO.Pooling
{
    [Serializable]
    public struct PoolPrewarmEntry
    {
        public GameObject prefab;
        public int initialSize;
        public int maxSize;
    }

    public class PoolManager : MonoBehaviour, ICombatWorld
    {
        private struct PoolInstanceRecord
        {
            public EntityId prefabKey;
            public IPoolable poolable;
            public bool isInPool;
        }

        [Header("Scene References")]
        [SerializeField] private Camera gameplayCamera;

        [Header("XP Gem Prefabs")]
        [SerializeField] private GameObject xpGemSmallPrefab;
        [SerializeField] private GameObject xpGemMediumPrefab;
        [SerializeField] private GameObject xpGemLargePrefab;

        [Header("Pickup Prefabs")]
        [SerializeField] private GameObject pickupMeatPrefab;
        [SerializeField] private GameObject pickupMagnetPrefab;
        [SerializeField] private GameObject pickupBombPrefab;
        [SerializeField] private GameObject pickupLuckyChestPrefab;
        [SerializeField] private GameObject pickupOverdrivePrefab;
        [SerializeField] private GameObject pickupShieldPrefab;
        [SerializeField] private GameObject pickupGoldPouchPrefab;

        [Header("World Prop Prefabs")]
        [SerializeField] private GameObject supplyCratePrefab;

        [Header("Pre-warming Configuration")]
        [SerializeField] private PoolPrewarmEntry[] prewarmEntries;

        [Header("Enemy Attack Prefabs")]
        [SerializeField] private GameObject enemyProjectilePrefab;
        [SerializeField] private GameObject enemyHazardZonePrefab;

        private readonly Dictionary<EntityId, ObjectPool<GameObject>> pools = new Dictionary<EntityId, ObjectPool<GameObject>>(32);
        private readonly Dictionary<EntityId, PoolInstanceRecord> instanceRecords = new Dictionary<EntityId, PoolInstanceRecord>(1024);

        private readonly List<EnemyController> activeEnemies = new List<EnemyController>(512);
        private readonly List<XPGem> activeGems = new List<XPGem>(512);
        private readonly List<SupplyCrate> activeSupplyCrates = new List<SupplyCrate>(16);
        private readonly int[] randomIndexScratch = new int[512];
        private readonly List<GameObject> prewarmScratch = new List<GameObject>(512);

        private Transform poolContainer;
        private int killCount;
        private int runBonusGold;
        private bool hasPrewarmed;

        public Camera GameplayCamera => gameplayCamera;
        public IPlayerContext Player => GameServices.Player;
        public int ActiveEnemyCount => activeEnemies.Count;
        public int ActiveGemCount => activeGems.Count;
        public int ActiveSupplyCrateCount => activeSupplyCrates.Count;
        public int KillCount => killCount;
        public int RunBonusGold => runBonusGold;

        public void AddRunBonusGold(int amount)
        {
            if (amount <= 0)
            {
                return;
            }
            runBonusGold += amount;
            GameEvents.RaiseRunGoldChanged(runBonusGold);
        }

        private void Awake()
        {
            GameServices.CombatWorld = this;

            if (gameplayCamera == null)
            {
                gameplayCamera = Camera.main;
            }

            GameObject containerGo = new GameObject("PooledInstances");
            containerGo.transform.SetParent(transform, false);
            poolContainer = containerGo.transform;
            killCount = 0;
        }

        private void Start()
        {
            if (gameplayCamera == null)
            {
                gameplayCamera = Camera.main;
            }

            PrewarmAll();
        }

        private void OnDestroy()
        {
            if (GameServices.CombatWorld == (ICombatWorld)this)
            {
                GameServices.CombatWorld = null;
            }

            activeEnemies.Clear();
            activeGems.Clear();
            activeSupplyCrates.Clear();
            instanceRecords.Clear();
            pools.Clear();
        }

        public void SetupReferences(
            Camera cam,
            GameObject gemSmall,
            GameObject gemMedium,
            GameObject gemLarge,
            GameObject meatPrefab,
            GameObject magnetPrefab,
            GameObject bombPrefab,
            PoolPrewarmEntry[] prewarm)
        {
            gameplayCamera = cam;
            xpGemSmallPrefab = gemSmall;
            xpGemMediumPrefab = gemMedium;
            xpGemLargePrefab = gemLarge;
            pickupMeatPrefab = meatPrefab;
            pickupMagnetPrefab = magnetPrefab;
            pickupBombPrefab = bombPrefab;
            prewarmEntries = prewarm;
        }

        public void SetupExpansionPickups(
            GameObject luckyChest,
            GameObject overdrive,
            GameObject shield,
            GameObject goldPouch,
            GameObject supplyCrate)
        {
            pickupLuckyChestPrefab = luckyChest;
            pickupOverdrivePrefab = overdrive;
            pickupShieldPrefab = shield;
            pickupGoldPouchPrefab = goldPouch;
            supplyCratePrefab = supplyCrate;
        }

        public void SetupEnemyAttackPrefabs(GameObject projPrefab, GameObject hazardPrefab)
        {
            enemyProjectilePrefab = projPrefab;
            enemyHazardZonePrefab = hazardPrefab;
        }

        public void PrewarmAll()
        {
            if (hasPrewarmed)
            {
                return;
            }

            hasPrewarmed = true;

            if (prewarmEntries != null)
            {
                for (int i = 0; i < prewarmEntries.Length; i++)
                {
                    PoolPrewarmEntry entry = prewarmEntries[i];
                    if (entry.prefab == null)
                    {
                        continue;
                    }

                    int initial = Mathf.Max(0, entry.initialSize);
                    int max = Mathf.Max(initial > 0 ? initial : 32, entry.maxSize);
                    PrewarmPool(entry.prefab, initial, max);
                }
            }

            // Ensure default pools exist for gems & pickups if not already included in prewarmEntries
            EnsurePrewarmedIfMissing(xpGemSmallPrefab, 200, 512);
            EnsurePrewarmedIfMissing(xpGemMediumPrefab, 80, 256);
            EnsurePrewarmedIfMissing(xpGemLargePrefab, 40, 128);
            EnsurePrewarmedIfMissing(pickupMeatPrefab, 12, 32);
            EnsurePrewarmedIfMissing(pickupMagnetPrefab, 10, 32);
            EnsurePrewarmedIfMissing(pickupBombPrefab, 10, 32);
            EnsurePrewarmedIfMissing(pickupLuckyChestPrefab, 4, 16);
            EnsurePrewarmedIfMissing(pickupOverdrivePrefab, 6, 24);
            EnsurePrewarmedIfMissing(pickupShieldPrefab, 6, 24);
            EnsurePrewarmedIfMissing(pickupGoldPouchPrefab, 10, 32);
            EnsurePrewarmedIfMissing(supplyCratePrefab, 6, 16);
            EnsurePrewarmedIfMissing(enemyProjectilePrefab, 64, 160);
            EnsurePrewarmedIfMissing(enemyHazardZonePrefab, 16, 48);
        }

        private void EnsurePrewarmedIfMissing(GameObject prefab, int initialSize, int maxSize)
        {
            if (prefab == null)
            {
                return;
            }

            EntityId key = prefab.GetEntityId();
            if (!pools.ContainsKey(key))
            {
                PrewarmPool(prefab, initialSize, maxSize);
            }
        }

        public void PrewarmPool(GameObject prefab, int initialSize, int maxSize)
        {
            if (prefab == null)
            {
                return;
            }

            ObjectPool<GameObject> pool = GetOrCreatePool(prefab, initialSize, maxSize);
            if (initialSize <= 0)
            {
                return;
            }

            prewarmScratch.Clear();
            for (int i = 0; i < initialSize; i++)
            {
                GameObject instance = pool.Get();
                if (instance != null)
                {
                    prewarmScratch.Add(instance);
                }
            }

            for (int i = 0; i < prewarmScratch.Count; i++)
            {
                pool.Release(prewarmScratch[i]);
            }

            prewarmScratch.Clear();
        }

        private ObjectPool<GameObject> GetOrCreatePool(GameObject prefab, int defaultCapacity = 32, int maxSize = 512)
        {
            EntityId prefabKey = prefab.GetEntityId();
            if (pools.TryGetValue(prefabKey, out ObjectPool<GameObject> existingPool))
            {
                return existingPool;
            }

            GameObject capturedPrefab = prefab;
            EntityId capturedKey = prefabKey;
            int safeCapacity = Mathf.Max(8, defaultCapacity);
            int safeMax = Mathf.Max(safeCapacity, maxSize);

            ObjectPool<GameObject> newPool = new ObjectPool<GameObject>(
                createFunc: () => CreatePooledInstance(capturedPrefab, capturedKey),
                actionOnGet: null,
                actionOnRelease: OnPoolReleaseInstance,
                actionOnDestroy: OnPoolDestroyInstance,
                collectionCheck: false,
                defaultCapacity: safeCapacity,
                maxSize: safeMax);

            pools.Add(prefabKey, newPool);
            return newPool;
        }

        private GameObject CreatePooledInstance(GameObject prefab, EntityId prefabKey)
        {
            GameObject instance = Instantiate(prefab, poolContainer);
            instance.SetActive(false);

            IPoolable poolable = instance.GetComponent<IPoolable>();
            if (poolable != null)
            {
                poolable.PoolKey = prefabKey.GetHashCode();
            }

            instanceRecords[instance.GetEntityId()] = new PoolInstanceRecord
            {
                prefabKey = prefabKey,
                poolable = poolable,
                isInPool = true
            };

            return instance;
        }

        private static void OnPoolReleaseInstance(GameObject instance)
        {
            if (instance != null)
            {
                instance.SetActive(false);
            }
        }

        private void OnPoolDestroyInstance(GameObject instance)
        {
            if (instance != null)
            {
                instanceRecords.Remove(instance.GetEntityId());
                Destroy(instance);
            }
        }

        public void RegisterEnemy(EnemyController enemy)
        {
            if (enemy == null || enemy.ActiveListIndex >= 0)
            {
                return;
            }

            enemy.ActiveListIndex = activeEnemies.Count;
            activeEnemies.Add(enemy);
        }

        public void UnregisterEnemy(EnemyController enemy)
        {
            if (enemy == null)
            {
                return;
            }

            int idx = enemy.ActiveListIndex;
            int count = activeEnemies.Count;
            if (idx < 0 || idx >= count || activeEnemies[idx] != enemy)
            {
                return;
            }

            int lastIdx = count - 1;
            if (idx != lastIdx)
            {
                EnemyController last = activeEnemies[lastIdx];
                activeEnemies[idx] = last;
                last.ActiveListIndex = idx;
            }

            activeEnemies.RemoveAt(lastIdx);
            enemy.ActiveListIndex = -1;
        }

        public void RegisterGem(XPGem gem)
        {
            if (gem == null || gem.ActiveListIndex >= 0)
            {
                return;
            }

            gem.ActiveListIndex = activeGems.Count;
            activeGems.Add(gem);
        }

        public void UnregisterGem(XPGem gem)
        {
            if (gem == null)
            {
                return;
            }

            int idx = gem.ActiveListIndex;
            int count = activeGems.Count;
            if (idx < 0 || idx >= count || activeGems[idx] != gem)
            {
                return;
            }

            int lastIdx = count - 1;
            if (idx != lastIdx)
            {
                XPGem last = activeGems[lastIdx];
                activeGems[idx] = last;
                last.ActiveListIndex = idx;
            }

            activeGems.RemoveAt(lastIdx);
            gem.ActiveListIndex = -1;
        }

        public void RegisterSupplyCrate(SupplyCrate crate)
        {
            if (crate == null || crate.ActiveListIndex >= 0)
            {
                return;
            }

            crate.ActiveListIndex = activeSupplyCrates.Count;
            activeSupplyCrates.Add(crate);
        }

        public void UnregisterSupplyCrate(SupplyCrate crate)
        {
            if (crate == null)
            {
                return;
            }

            int idx = crate.ActiveListIndex;
            int count = activeSupplyCrates.Count;
            if (idx < 0 || idx >= count || activeSupplyCrates[idx] != crate)
            {
                return;
            }

            int lastIdx = count - 1;
            if (idx != lastIdx)
            {
                SupplyCrate last = activeSupplyCrates[lastIdx];
                activeSupplyCrates[idx] = last;
                last.ActiveListIndex = idx;
            }

            activeSupplyCrates.RemoveAt(lastIdx);
            crate.ActiveListIndex = -1;
        }

        public IDamageable FindNearestEnemy(Vector2 origin, float maxRange)
        {
            float bestSqrDist = maxRange > 0f ? maxRange * maxRange : float.MaxValue;
            EnemyController nearest = null;
            int count = activeEnemies.Count;

            for (int i = 0; i < count; i++)
            {
                EnemyController enemy = activeEnemies[i];
                if (enemy == null || !enemy.IsAlive)
                {
                    continue;
                }

                Vector2 delta = enemy.WorldPosition - origin;
                float sqrDist = delta.sqrMagnitude;
                if (sqrDist < bestSqrDist)
                {
                    bestSqrDist = sqrDist;
                    nearest = enemy;
                }
            }

            return nearest;
        }

        public int FindRandomEnemiesInRadius(Vector2 origin, float radius, IDamageable[] resultsBuffer, int maxCount)
        {
            if (resultsBuffer == null || maxCount <= 0)
            {
                return 0;
            }

            int limit = Mathf.Min(maxCount, resultsBuffer.Length);
            float radiusSqr = radius * radius;
            int candidateCount = 0;
            int enemyCount = activeEnemies.Count;
            int scratchCapacity = randomIndexScratch.Length;

            for (int i = 0; i < enemyCount; i++)
            {
                EnemyController enemy = activeEnemies[i];
                if (enemy == null || !enemy.IsAlive)
                {
                    continue;
                }

                Vector2 delta = enemy.WorldPosition - origin;
                if (delta.sqrMagnitude <= radiusSqr)
                {
                    randomIndexScratch[candidateCount++] = i;
                    if (candidateCount >= scratchCapacity)
                    {
                        break;
                    }
                }
            }

            if (candidateCount == 0)
            {
                return 0;
            }

            int pickCount = Mathf.Min(limit, candidateCount);
            for (int k = 0; k < pickCount; k++)
            {
                int swapIdx = UnityEngine.Random.Range(k, candidateCount);
                int chosenEnemyIndex = randomIndexScratch[swapIdx];
                randomIndexScratch[swapIdx] = randomIndexScratch[k];
                resultsBuffer[k] = activeEnemies[chosenEnemyIndex];
            }

            return pickCount;
        }

        public GameObject SpawnPooled(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null)
            {
                return null;
            }

            ObjectPool<GameObject> pool = GetOrCreatePool(prefab);
            GameObject instance = pool.Get();
            if (instance == null)
            {
                return null;
            }

            EntityId instanceId = instance.GetEntityId();
            if (instanceRecords.TryGetValue(instanceId, out PoolInstanceRecord record))
            {
                record.isInPool = false;
                instanceRecords[instanceId] = record;

                instance.transform.SetPositionAndRotation(position, rotation);
                instance.SetActive(true);
                record.poolable?.OnSpawnFromPool();
            }
            else
            {
                instance.transform.SetPositionAndRotation(position, rotation);
                instance.SetActive(true);
            }

            return instance;
        }

        public void ReleasePooled(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            EntityId instanceId = instance.GetEntityId();
            if (!instanceRecords.TryGetValue(instanceId, out PoolInstanceRecord record))
            {
                Destroy(instance);
                return;
            }

            if (record.isInPool)
            {
                return;
            }

            record.isInPool = true;
            instanceRecords[instanceId] = record;

            record.poolable?.OnReturnToPool();

            if (pools.TryGetValue(record.prefabKey, out ObjectPool<GameObject> pool))
            {
                pool.Release(instance);
            }
            else
            {
                instance.SetActive(false);
            }
        }

        public void SpawnDamageNumber(Vector2 worldPos, int amount, bool isCrit = false, bool isHeal = false)
        {
            GameServices.DamageNumbers?.SpawnDamageNumber(worldPos, amount, isCrit, isHeal);
        }

        public void TriggerScreenWideMagnet()
        {
            IPlayerContext player = GameServices.Player;
            if (player == null || player.PlayerTransform == null || !player.IsAlive)
            {
                return;
            }

            Transform target = player.PlayerTransform;
            for (int i = activeGems.Count - 1; i >= 0; i--)
            {
                if (i >= activeGems.Count)
                {
                    continue;
                }

                XPGem gem = activeGems[i];
                if (gem != null)
                {
                    gem.BeginMagnetPull(target);
                }
            }
        }

        public void TriggerScreenClearBomb(float damage)
        {
            GameEvents.RaiseScreenFlashRequested(Color.white, 0.25f);
            GameEvents.RaiseCameraShakeRequested(0.45f, 0.3f);

            for (int i = activeEnemies.Count - 1; i >= 0; i--)
            {
                if (i >= activeEnemies.Count)
                {
                    continue;
                }

                EnemyController enemy = activeEnemies[i];
                if (enemy != null && enemy.IsAlive && !enemy.IsBoss)
                {
                    enemy.TakeDamage(damage, Vector2.zero, false);
                }
            }
        }

        public void SpawnXPGem(Vector2 worldPos, XPGemTier tier, int xpValue)
        {
            GameObject prefab = GetGemPrefab(tier);
            if (prefab == null)
            {
                return;
            }

            GameObject go = SpawnPooled(prefab, new Vector3(worldPos.x, worldPos.y, 0f), Quaternion.identity);
            if (go != null && go.TryGetComponent(out XPGem gem))
            {
                gem.Configure(xpValue, tier, this);
            }
        }

        public void SpawnPickup(Vector2 worldPos, PickupKind kind)
        {
            GameObject prefab = GetPickupPrefab(kind);
            if (prefab == null)
            {
                return;
            }

            GameObject go = SpawnPooled(prefab, new Vector3(worldPos.x, worldPos.y, 0f), Quaternion.identity);
            if (go != null && go.TryGetComponent(out PickupItem pickup))
            {
                pickup.Configure(kind, this);
            }
        }

        public SupplyCrate SpawnSupplyCrate(Vector2 worldPos)
        {
            if (supplyCratePrefab == null)
            {
                return null;
            }

            GameObject go = SpawnPooled(supplyCratePrefab, new Vector3(worldPos.x, worldPos.y, 0f), Quaternion.identity);
            if (go != null && go.TryGetComponent(out SupplyCrate crate))
            {
                crate.Configure(this);
                return crate;
            }

            return null;
        }

        public EnemyProjectile SpawnEnemyProjectile(
            Vector2 worldPos,
            Vector2 direction,
            float speed,
            float damage,
            float maxLifetime,
            Sprite sprite,
            Color tint,
            bool spin = false,
            float scale = 0.72f)
        {
            if (enemyProjectilePrefab == null)
            {
                return null;
            }

            GameObject go = SpawnPooled(enemyProjectilePrefab, new Vector3(worldPos.x, worldPos.y, 0f), Quaternion.identity);
            if (go != null && go.TryGetComponent(out EnemyProjectile proj))
            {
                proj.Launch(direction, speed, damage, maxLifetime, sprite, tint, this, spin, scale);
                return proj;
            }
            return null;
        }

        public EnemyHazardZone SpawnEnemyHazardZone(
            Vector2 worldPos,
            float damagePerTick,
            float radius,
            float duration,
            Sprite sprite,
            Color tint)
        {
            if (enemyHazardZonePrefab == null)
            {
                return null;
            }

            GameObject go = SpawnPooled(enemyHazardZonePrefab, new Vector3(worldPos.x, worldPos.y, 0f), Quaternion.identity);
            if (go != null && go.TryGetComponent(out EnemyHazardZone zone))
            {
                zone.Activate(damagePerTick, radius, duration, sprite, tint, this);
                return zone;
            }
            return null;
        }

        public void RegisterKill(bool isBoss, string bossName)
        {
            killCount++;
            GameEvents.RaiseKillCountChanged(killCount);

            if (isBoss)
            {
                GameEvents.RaiseBossDefeated(bossName);
            }
        }

        private GameObject GetGemPrefab(XPGemTier tier)
        {
            switch (tier)
            {
                case XPGemTier.Large:
                    return xpGemLargePrefab != null ? xpGemLargePrefab : (xpGemMediumPrefab != null ? xpGemMediumPrefab : xpGemSmallPrefab);
                case XPGemTier.Medium:
                    return xpGemMediumPrefab != null ? xpGemMediumPrefab : xpGemSmallPrefab;
                default:
                    return xpGemSmallPrefab;
            }
        }

        private GameObject GetPickupPrefab(PickupKind kind)
        {
            switch (kind)
            {
                case PickupKind.HealMeat:
                    return pickupMeatPrefab;
                case PickupKind.ScreenMagnet:
                    return pickupMagnetPrefab;
                case PickupKind.ScreenBomb:
                    return pickupBombPrefab;
                case PickupKind.LuckyChest:
                    return pickupLuckyChestPrefab != null ? pickupLuckyChestPrefab : pickupMeatPrefab;
                case PickupKind.OverdrivePill:
                    return pickupOverdrivePrefab != null ? pickupOverdrivePrefab : pickupMeatPrefab;
                case PickupKind.EnergyShield:
                    return pickupShieldPrefab != null ? pickupShieldPrefab : pickupMeatPrefab;
                case PickupKind.GoldPouch:
                    return pickupGoldPouchPrefab != null ? pickupGoldPouchPrefab : pickupMeatPrefab;
                default:
                    return pickupMeatPrefab;
            }
        }
    }
}
