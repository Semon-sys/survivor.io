using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class DamageNumberManager : MonoBehaviour, IDamageNumberSpawner
    {
        [SerializeField] private FloatingDamageNumber damageNumberPrefab;
        [SerializeField] private int prewarmCount = 80;
        [SerializeField] private int maxPoolSize = 160;

        private ObjectPool<FloatingDamageNumber> pool;
        private readonly List<FloatingDamageNumber> prewarmScratch = new List<FloatingDamageNumber>(80);
        private bool poolInitialized;

        public void SetupReferences(FloatingDamageNumber prefab)
        {
            damageNumberPrefab = prefab;
        }

        private void Awake()
        {
            GameServices.DamageNumbers = this;
            if (damageNumberPrefab != null)
            {
                InitializePool();
            }
        }

        private void Start()
        {
            if (!poolInitialized && damageNumberPrefab != null)
            {
                InitializePool();
            }
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(GameServices.DamageNumbers, this))
            {
                GameServices.DamageNumbers = null;
            }

            pool?.Clear();
            pool = null;
            poolInitialized = false;
        }

        public void SpawnDamageNumber(Vector2 worldPos, int amount, bool isCrit = false, bool isHeal = false)
        {
            if (!poolInitialized)
            {
                if (damageNumberPrefab == null)
                {
                    return;
                }
                InitializePool();
            }

            FloatingDamageNumber instance = pool.Get();
            if (instance != null)
            {
                instance.Play(this, worldPos, amount, isCrit, isHeal);
            }
        }

        internal void Release(FloatingDamageNumber item)
        {
            if (item == null)
            {
                return;
            }

            if (pool != null)
            {
                pool.Release(item);
            }
            else
            {
                item.OnReleased();
                item.gameObject.SetActive(false);
            }
        }

        private void InitializePool()
        {
            if (poolInitialized || damageNumberPrefab == null)
            {
                return;
            }

            int capacity = Mathf.Max(16, prewarmCount);
            int maxCapacity = Mathf.Max(capacity, maxPoolSize);

            pool = new ObjectPool<FloatingDamageNumber>(
                CreatePoolItem,
                OnGetPoolItem,
                OnReleasePoolItem,
                OnDestroyPoolItem,
                collectionCheck: false,
                defaultCapacity: capacity,
                maxSize: maxCapacity);

            poolInitialized = true;

            prewarmScratch.Clear();
            for (int i = 0; i < capacity; i++)
            {
                prewarmScratch.Add(pool.Get());
            }

            for (int i = 0; i < prewarmScratch.Count; i++)
            {
                pool.Release(prewarmScratch[i]);
            }

            prewarmScratch.Clear();
        }

        private FloatingDamageNumber CreatePoolItem()
        {
            FloatingDamageNumber item = Instantiate(damageNumberPrefab, transform);
            item.gameObject.SetActive(false);
            return item;
        }

        private static void OnGetPoolItem(FloatingDamageNumber item)
        {
            item.gameObject.SetActive(true);
        }

        private static void OnReleasePoolItem(FloatingDamageNumber item)
        {
            item.OnReleased();
            item.gameObject.SetActive(false);
        }

        private static void OnDestroyPoolItem(FloatingDamageNumber item)
        {
            if (item != null)
            {
                Destroy(item.gameObject);
            }
        }
    }
}
