using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class DamageNumberManager : MonoBehaviour, IDamageNumberSpawner
    {
        public const int MaxActiveDamageNumbers = 96;
        private const int HardCapWithPriority = 112;
        private const int MaxSpawnsPerFrame = 24;
        private const float BombAutoSuppressDuration = 0.08f;

        [SerializeField] private FloatingDamageNumber damageNumberPrefab;
        [SerializeField] private int prewarmCount = 96;
        [SerializeField] private int maxPoolSize = 112;

        private ObjectPool<FloatingDamageNumber> pool;
        private readonly List<FloatingDamageNumber> prewarmScratch = new List<FloatingDamageNumber>(112);
        private bool poolInitialized;
        private int activeCount;
        private bool suppressed;
        private float bombSuppressUntilUnscaledTime;
        private int lastSpawnFrame = -1;
        private int spawnsThisFrame;
        private bool eventsSubscribed;

        public bool IsSuppressed => suppressed || Time.unscaledTime < bombSuppressUntilUnscaledTime;
        public int ActiveCount => activeCount;

        public void SetupReferences(FloatingDamageNumber prefab)
        {
            damageNumberPrefab = prefab;
        }

        public void SuppressPopups(bool suppress)
        {
            suppressed = suppress;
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

        private void OnEnable()
        {
            SubscribeEvents();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            if (ReferenceEquals(GameServices.DamageNumbers, this))
            {
                GameServices.DamageNumbers = null;
            }

            pool?.Clear();
            pool = null;
            poolInitialized = false;
            activeCount = 0;
            suppressed = false;
        }

        public void SpawnDamageNumber(Vector2 worldPos, int amount, bool isCrit = false, bool isHeal = false)
        {
            if (!isHeal && (suppressed || Time.unscaledTime < bombSuppressUntilUnscaledTime))
            {
                return;
            }

            // Cap active damage popups to prevent frame hitches or runtime TMP Instantiate/Destroy
            if (activeCount >= MaxActiveDamageNumbers)
            {
                if (!isCrit && !isHeal)
                {
                    return;
                }

                if (activeCount >= HardCapWithPriority)
                {
                    return;
                }
            }

            int frame = Time.frameCount;
            if (frame != lastSpawnFrame)
            {
                lastSpawnFrame = frame;
                spawnsThisFrame = 0;
            }

            if (!isHeal && spawnsThisFrame >= MaxSpawnsPerFrame)
            {
                return;
            }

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
                activeCount++;
                spawnsThisFrame++;
                instance.Play(this, worldPos, amount, isCrit, isHeal);
            }
        }

        internal void Release(FloatingDamageNumber item)
        {
            if (item == null)
            {
                return;
            }

            if (activeCount > 0)
            {
                activeCount--;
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

        private void SubscribeEvents()
        {
            if (eventsSubscribed)
            {
                return;
            }

            GameEvents.OnCombatSfxRequested += HandleCombatSfxRequested;
            GameEvents.OnScreenFlashRequested += HandleScreenFlashRequested;
            eventsSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!eventsSubscribed)
            {
                return;
            }

            GameEvents.OnCombatSfxRequested -= HandleCombatSfxRequested;
            GameEvents.OnScreenFlashRequested -= HandleScreenFlashRequested;
            eventsSubscribed = false;
        }

        private void HandleCombatSfxRequested(CombatSfxId sfxId)
        {
            if (sfxId == CombatSfxId.BombExplosion)
            {
                bombSuppressUntilUnscaledTime = Time.unscaledTime + BombAutoSuppressDuration;
            }
        }

        private void HandleScreenFlashRequested(Color color, float duration)
        {
            // PoolManager.TriggerScreenClearBomb fires Color.white flash right before looping over all active enemies
            if (color.r >= 0.98f && color.g >= 0.98f && color.b >= 0.98f && duration >= 0.2f)
            {
                bombSuppressUntilUnscaledTime = Time.unscaledTime + BombAutoSuppressDuration;
            }
        }

        private void InitializePool()
        {
            if (poolInitialized || damageNumberPrefab == null)
            {
                return;
            }

            int capacity = Mathf.Clamp(Mathf.Max(prewarmCount, MaxActiveDamageNumbers), 16, HardCapWithPriority);
            int maxCapacity = Mathf.Max(capacity, Mathf.Max(maxPoolSize, HardCapWithPriority));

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
