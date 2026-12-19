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

        private const int MaxActiveGemsBeforeMerge = 250;
        private const float SupplyCrateFallbackEnemyThresholdSqr = 36f; // 6u

        private readonly Dictionary<EntityId, ObjectPool<GameObject>> pools = new Dictionary<EntityId, ObjectPool<GameObject>>(32);
        private readonly Dictionary<EntityId, PoolInstanceRecord> instanceRecords = new Dictionary<EntityId, PoolInstanceRecord>(1024);

        private readonly List<EnemyController> activeEnemies = new List<EnemyController>(512);
        private readonly List<XPGem> activeGems = new List<XPGem>(512);
        private readonly List<SupplyCrate> activeSupplyCrates = new List<SupplyCrate>(16);
        private readonly List<PickupItem> activePickups = new List<PickupItem>(32);
        private readonly List<EnemyProjectile> activeEnemyProjectiles = new List<EnemyProjectile>(128);
        private readonly List<EnemyHazardZone> activeEnemyHazardZones = new List<EnemyHazardZone>(32);
        private readonly List<XPGem> gemMergeScratch = new List<XPGem>(24);
        private readonly int[] randomIndexScratch = new int[512];
        private readonly List<GameObject> prewarmScratch = new List<GameObject>(512);

        private Transform poolContainer;
        private int killCount;
        private int runBonusGold;
        private bool hasPrewarmed;
        private bool suppressDamageNumbers;
        private int enemyRelocateCursor;

        public Camera GameplayCamera => gameplayCamera;
        public IPlayerContext Player => GameServices.Player;
        public int ActiveEnemyCount => activeEnemies.Count;
        public int ActiveGemCount => activeGems.Count;
        public int ActiveSupplyCrateCount => activeSupplyCrates.Count;
        public int ActivePickupCount => activePickups.Count;
        public int ActiveEnemyProjectileCount => activeEnemyProjectiles.Count;
        public int ActiveEnemyHazardZoneCount => activeEnemyHazardZones.Count;
        public IReadOnlyList<EnemyController> ActiveEnemies => activeEnemies;
        public IReadOnlyList<PickupItem> ActivePickups => activePickups;
        public IReadOnlyList<SupplyCrate> ActiveSupplyCrates => activeSupplyCrates;
        public int KillCount => killCount;
        public int RunBonusGold => runBonusGold;

        public EnemyController GetActiveEnemy(int index) => (index >= 0 && index < activeEnemies.Count) ? activeEnemies[index] : null;
        public PickupItem GetActivePickup(int index) => (index >= 0 && index < activePickups.Count) ? activePickups[index] : null;
        public SupplyCrate GetActiveSupplyCrate(int index) => (index >= 0 && index < activeSupplyCrates.Count) ? activeSupplyCrates[index] : null;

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
            activePickups.Clear();
            activeEnemyProjectiles.Clear();
            activeEnemyHazardZones.Clear();
            gemMergeScratch.Clear();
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

        public void RegisterPickup(PickupItem pickup)
        {
            if (pickup == null || pickup.ActiveListIndex >= 0)
            {
                return;
            }

            pickup.ActiveListIndex = activePickups.Count;
            activePickups.Add(pickup);
        }

        public void UnregisterPickup(PickupItem pickup)
        {
            if (pickup == null)
            {
                return;
            }

            int idx = pickup.ActiveListIndex;
            int count = activePickups.Count;
            if (idx < 0 || idx >= count || activePickups[idx] != pickup)
            {
                return;
            }

            int lastIdx = count - 1;
            if (idx != lastIdx)
            {
                PickupItem last = activePickups[lastIdx];
                activePickups[idx] = last;
                last.ActiveListIndex = idx;
            }

            activePickups.RemoveAt(lastIdx);
            pickup.ActiveListIndex = -1;
        }

        public void RegisterEnemyProjectile(EnemyProjectile proj)
        {
            if (proj == null || proj.ActiveListIndex >= 0)
            {
                return;
            }

            proj.ActiveListIndex = activeEnemyProjectiles.Count;
            activeEnemyProjectiles.Add(proj);
        }

        public void UnregisterEnemyProjectile(EnemyProjectile proj)
        {
            if (proj == null)
            {
                return;
            }

            int idx = proj.ActiveListIndex;
            int count = activeEnemyProjectiles.Count;
            if (idx < 0 || idx >= count || activeEnemyProjectiles[idx] != proj)
            {
                return;
            }

            int lastIdx = count - 1;
            if (idx != lastIdx)
            {
                EnemyProjectile last = activeEnemyProjectiles[lastIdx];
                activeEnemyProjectiles[idx] = last;
                last.ActiveListIndex = idx;
            }

            activeEnemyProjectiles.RemoveAt(lastIdx);
            proj.ActiveListIndex = -1;
        }

        public void RegisterEnemyHazardZone(EnemyHazardZone zone)
        {
            if (zone == null || zone.ActiveListIndex >= 0)
            {
                return;
            }

            zone.ActiveListIndex = activeEnemyHazardZones.Count;
            activeEnemyHazardZones.Add(zone);
        }

        public void UnregisterEnemyHazardZone(EnemyHazardZone zone)
        {
            if (zone == null)
            {
                return;
            }

            int idx = zone.ActiveListIndex;
            int count = activeEnemyHazardZones.Count;
            if (idx < 0 || idx >= count || activeEnemyHazardZones[idx] != zone)
            {
                return;
            }

            int lastIdx = count - 1;
            if (idx != lastIdx)
            {
                EnemyHazardZone last = activeEnemyHazardZones[lastIdx];
                activeEnemyHazardZones[idx] = last;
                last.ActiveListIndex = idx;
            }

            activeEnemyHazardZones.RemoveAt(lastIdx);
            zone.ActiveListIndex = -1;
        }

        public IDamageable FindNearestEnemy(Vector2 origin, float maxRange)
        {
            float rangeLimitSqr = maxRange > 0f ? maxRange * maxRange : float.MaxValue;
            float bestSqrDist = rangeLimitSqr;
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

            if (nearest != null && bestSqrDist <= SupplyCrateFallbackEnemyThresholdSqr)
            {
                return nearest;
            }

            // Low-priority fallback to SupplyCrates when no enemy is within 6u
            int crateCount = activeSupplyCrates.Count;
            if (crateCount > 0)
            {
                float bestCrateSqrDist = rangeLimitSqr;
                SupplyCrate nearestCrate = null;
                for (int i = 0; i < crateCount; i++)
                {
                    SupplyCrate crate = activeSupplyCrates[i];
                    if (crate == null || !crate.IsAlive)
                    {
                        continue;
                    }

                    Vector2 delta = crate.WorldPosition - origin;
                    float sqrDist = delta.sqrMagnitude;
                    if (sqrDist < bestCrateSqrDist)
                    {
                        bestCrateSqrDist = sqrDist;
                        nearestCrate = crate;
                    }
                }

                if (nearestCrate != null)
                {
                    return nearestCrate;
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
            if (suppressDamageNumbers)
            {
                return;
            }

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

            // Also scoop up all GoldPouches on screen-wide magnet
            for (int i = activePickups.Count - 1; i >= 0; i--)
            {
                if (i >= activePickups.Count)
                {
                    continue;
                }

                PickupItem pickup = activePickups[i];
                if (pickup != null && pickup.Kind == PickupKind.GoldPouch)
                {
                    pickup.BeginMagnetPull(target);
                }
            }
        }

        public void TriggerScreenClearBomb(float damage)
        {
            GameEvents.RaiseScreenFlashRequested(Color.white, 0.25f);
            GameEvents.RaiseCameraShakeRequested(0.45f, 0.3f);
            GameEvents.RaiseHitstopRequested(0.045f);

            // Clear all active enemy projectiles and ground hazard zones
            for (int i = activeEnemyProjectiles.Count - 1; i >= 0; i--)
            {
                if (i < activeEnemyProjectiles.Count && activeEnemyProjectiles[i] != null)
                {
                    ReleasePooled(activeEnemyProjectiles[i].gameObject);
                }
            }

            for (int i = activeEnemyHazardZones.Count - 1; i >= 0; i--)
            {
                if (i < activeEnemyHazardZones.Count && activeEnemyHazardZones[i] != null)
                {
                    ReleasePooled(activeEnemyHazardZones[i].gameObject);
                }
            }

            suppressDamageNumbers = true;
            DamageAttribution.BeginSource("Bomb");
            try
            {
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
            finally
            {
                DamageAttribution.EndSource();
                suppressDamageNumbers = false;
            }
        }

        public void ClearEnemyAttacksNear(Vector2 center, float radius)
        {
            float radiusSqr = radius * radius;
            for (int i = activeEnemyProjectiles.Count - 1; i >= 0; i--)
            {
                if (i < activeEnemyProjectiles.Count && activeEnemyProjectiles[i] != null)
                {
                    Vector2 delta = activeEnemyProjectiles[i].WorldPosition - center;
                    if (delta.sqrMagnitude <= radiusSqr)
                    {
                        ReleasePooled(activeEnemyProjectiles[i].gameObject);
                    }
                }
            }

            for (int i = activeEnemyHazardZones.Count - 1; i >= 0; i--)
            {
                if (i < activeEnemyHazardZones.Count && activeEnemyHazardZones[i] != null)
                {
                    Vector2 delta = activeEnemyHazardZones[i].WorldPosition - center;
                    if (delta.sqrMagnitude <= radiusSqr)
                    {
                        ReleasePooled(activeEnemyHazardZones[i].gameObject);
                    }
                }
            }
        }

        public void RecycleDistantSupplyCrates(Vector2 center, float maxDist)
        {
            float maxDistSqr = maxDist * maxDist;
            for (int i = activeSupplyCrates.Count - 1; i >= 0; i--)
            {
                if (i >= activeSupplyCrates.Count)
                {
                    continue;
                }

                SupplyCrate crate = activeSupplyCrates[i];
                if (crate == null || !crate.IsAlive)
                {
                    continue;
                }

                Vector2 delta = crate.WorldPosition - center;
                if (delta.sqrMagnitude > maxDistSqr)
                {
                    ReleasePooled(crate.gameObject);
                }
            }
        }

        public void RelocateDistantEnemies(
            Vector2 center,
            Vector2 moveBiasDir,
            float maxDist,
            float halfW,
            float halfH,
            float padding,
            int maxChecksPerCall = 24)
        {
            int total = activeEnemies.Count;
            if (total == 0)
            {
                return;
            }

            float maxDistSqr = maxDist * maxDist;
            int checks = Mathf.Min(total, Mathf.Max(1, maxChecksPerCall));
            Vector2 forwardDir = moveBiasDir.sqrMagnitude > 0.01f ? moveBiasDir.normalized : Vector2.up;
            float baseAngle = Mathf.Atan2(forwardDir.y, forwardDir.x);
            float ringRadius = Mathf.Sqrt(halfW * halfW + halfH * halfH) + Mathf.Max(1.5f, padding);

            for (int n = 0; n < checks; n++)
            {
                if (enemyRelocateCursor >= activeEnemies.Count)
                {
                    enemyRelocateCursor = 0;
                }

                EnemyController enemy = activeEnemies[enemyRelocateCursor++];
                if (enemy == null || !enemy.IsAlive || enemy.IsBoss)
                {
                    continue;
                }

                Vector2 delta = enemy.WorldPosition - center;
                if (delta.sqrMagnitude > maxDistSqr)
                {
                    // Place enemy onto spawn ring ahead of player movement (+/- 65 deg arc)
                    float angle = baseAngle + UnityEngine.Random.Range(-1.13f, 1.13f);
                    float radiusJitter = ringRadius + UnityEngine.Random.Range(0.4f, 1.8f);
                    Vector2 newPos = new Vector2(
                        center.x + Mathf.Cos(angle) * radiusJitter,
                        center.y + Mathf.Sin(angle) * radiusJitter);
                    enemy.RelocateTo(newPos);
                }
            }
        }

        public void SpawnXPGem(Vector2 worldPos, XPGemTier tier, int xpValue)
        {
            if (activeGems.Count >= MaxActiveGemsBeforeMerge)
            {
                TryMergeOffscreenSmallGems();
            }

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

        private void TryMergeOffscreenSmallGems()
        {
            IPlayerContext player = GameServices.Player;
            Vector2 center = player != null ? player.Position : Vector2.zero;
            float offscreenRadius = 11.5f;
            if (gameplayCamera != null && gameplayCamera.orthographic)
            {
                float halfH = gameplayCamera.orthographicSize;
                float halfW = halfH * gameplayCamera.aspect;
                offscreenRadius = Mathf.Sqrt(halfW * halfW + halfH * halfH) * 1.1f;
            }

            float offscreenSqr = offscreenRadius * offscreenRadius;
            gemMergeScratch.Clear();

            const int MaxMergeBatch = 16;
            for (int i = 0; i < activeGems.Count && gemMergeScratch.Count < MaxMergeBatch; i++)
            {
                XPGem gem = activeGems[i];
                if (gem == null || gem.IsMagnetized || gem.Tier != XPGemTier.Small)
                {
                    continue;
                }

                Vector2 delta = gem.WorldPosition - center;
                if (delta.sqrMagnitude >= offscreenSqr)
                {
                    gemMergeScratch.Add(gem);
                }
            }

            // Fallback if player stayed stationary and >= 250 gems piled up inside screen
            if (gemMergeScratch.Count < 6)
            {
                gemMergeScratch.Clear();
                for (int i = 0; i < activeGems.Count && gemMergeScratch.Count < 12; i++)
                {
                    XPGem gem = activeGems[i];
                    if (gem == null || gem.IsMagnetized || gem.Tier != XPGemTier.Small)
                    {
                        continue;
                    }

                    Vector2 delta = gem.WorldPosition - center;
                    if (delta.sqrMagnitude >= 16f) // keep close gems (<4u) visually crisp
                    {
                        gemMergeScratch.Add(gem);
                    }
                }
            }

            if (gemMergeScratch.Count < 4)
            {
                gemMergeScratch.Clear();
                return;
            }

            int totalXp = 0;
            Vector2 sumPos = Vector2.zero;
            int mergeCount = gemMergeScratch.Count;
            for (int i = 0; i < mergeCount; i++)
            {
                XPGem g = gemMergeScratch[i];
                totalXp += g.XpValue;
                sumPos += g.WorldPosition;
            }

            Vector2 centroid = sumPos / mergeCount;
            for (int i = 0; i < mergeCount; i++)
            {
                ReleasePooled(gemMergeScratch[i].gameObject);
            }
            gemMergeScratch.Clear();

            GameObject largePrefab = GetGemPrefab(XPGemTier.Large);
            if (largePrefab != null && totalXp > 0)
            {
                GameObject mergedGo = SpawnPooled(largePrefab, new Vector3(centroid.x, centroid.y, 0f), Quaternion.identity);
                if (mergedGo != null && mergedGo.TryGetComponent(out XPGem mergedGem))
                {
                    mergedGem.Configure(totalXp, XPGemTier.Large, this);
                }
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
