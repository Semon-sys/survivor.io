using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class FireZoneEffect : MonoBehaviour, IPoolable
    {
        private const int MaxSimultaneousZones = 8;
        private const float MaxZoneScale = 1.75f;
        private const float MaxZoneDuration = 6.0f;
        private const int FireZoneSortingOrder = 3;
        private const float ScaleInDuration = 0.22f;
        private const float FadeOutDuration = 0.45f;
        private const float NormalDamageTickInterval = 0.35f;
        private const float EvoDamageTickInterval = 0.45f;

        private static readonly FireZoneEffect[] ActiveZones = new FireZoneEffect[MaxSimultaneousZones];
        private static int activeZoneCount;

        private static readonly Color NormalFireTint = new Color(1f, 0.92f, 0.78f, 0.86f);
        private static readonly Color EvoNapalmTintWithSprite = new Color(0.88f, 0.96f, 1f, 0.92f);
        private static readonly Color EvoNapalmTintFallback = new Color(0.32f, 0.84f, 1f, 0.90f);

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float baseZoneRadius = 1.35f;
        [SerializeField] private float defaultDuration = 4.0f;

        private readonly Collider2D[] hitBuffer = new Collider2D[64];
        private ContactFilter2D enemyFilter;

        private ICombatWorld world;
        private float damagePerTick;
        private float zoneRadius;
        private float baseScale = 1f;
        private float slowMultiplier;
        private float slowDuration;
        private float totalDuration;
        private float elapsed;
        private float tickTimer;
        private float flickerPhase;
        private Color baseTint = NormalFireTint;
        private bool isEvo;
        private bool isActive;

        public int PoolKey { get; set; }

        public void SetupReferences(SpriteRenderer sr)
        {
            spriteRenderer = sr;
        }

        private void Awake()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = FireZoneSortingOrder;
            }

            enemyFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = GameLayers.EnemyMask,
                useTriggers = true
            };
        }

        public void OnSpawnFromPool()
        {
            elapsed = 0f;
            tickTimer = 0f;
            damagePerTick = 0f;
            baseScale = 1f;
            zoneRadius = baseZoneRadius;
            totalDuration = defaultDuration;
            isEvo = false;
            isActive = false;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = FireZoneSortingOrder;
                spriteRenderer.color = Color.white;
            }
        }

        public void OnReturnToPool()
        {
            UnregisterActiveZone(this);
            elapsed = 0f;
            tickTimer = 0f;
            damagePerTick = 0f;
            baseScale = 1f;
            zoneRadius = baseZoneRadius;
            isEvo = false;
            isActive = false;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
            world = null;
        }

        private void OnDisable()
        {
            UnregisterActiveZone(this);
        }

        private void OnDestroy()
        {
            UnregisterActiveZone(this);
        }

        public void Ignite(
            ICombatWorld combatWorld,
            Vector2 worldPos,
            float tickDamage,
            float areaScale,
            float duration,
            float evoSlowMultiplier,
            float evoSlowDuration,
            Sprite zoneSprite,
            bool evolved,
            bool hasDistinctEvoSprite)
        {
            world = combatWorld;
            damagePerTick = Mathf.Max(1f, tickDamage);
            baseScale = Mathf.Clamp(areaScale, 0.45f, MaxZoneScale);
            zoneRadius = baseZoneRadius * baseScale;
            totalDuration = Mathf.Clamp(duration > 0.5f ? duration : defaultDuration, 0.6f, MaxZoneDuration);
            slowMultiplier = evolved ? evoSlowMultiplier : 0f;
            slowDuration = evolved ? evoSlowDuration : 0f;
            isEvo = evolved;

            elapsed = 0f;
            tickTimer = 0.05f;
            flickerPhase = Random.Range(0f, Mathf.PI * 2f);

            transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            transform.localScale = new Vector3(0.05f, 0.05f, 1f);

            if (isEvo)
            {
                baseTint = hasDistinctEvoSprite ? EvoNapalmTintWithSprite : EvoNapalmTintFallback;
            }
            else
            {
                baseTint = NormalFireTint;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = FireZoneSortingOrder;
                if (zoneSprite != null)
                {
                    spriteRenderer.sprite = zoneSprite;
                }
                spriteRenderer.color = baseTint;
            }

            isActive = true;
            RegisterActiveZone(this);
        }

        private void Update()
        {
            if (!isActive || Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            elapsed += dt;
            if (elapsed >= totalDuration)
            {
                ReturnToPool();
                return;
            }

            float remaining = totalDuration - elapsed;
            float scaleIn = Mathf.Clamp01(elapsed / ScaleInDuration);
            float smoothScaleIn = scaleIn * (2f - scaleIn);
            float fadeOut = remaining < FadeOutDuration ? Mathf.Clamp01(remaining / FadeOutDuration) : 1f;

            // Subtle flame flicker without allocations
            float flickerWave = Mathf.Sin(elapsed * (isEvo ? 13.5f : 11f) + flickerPhase);
            float scalePulse = 1f + flickerWave * 0.045f;
            float visualScale = baseScale * smoothScaleIn * Mathf.Lerp(0.82f, 1f, fadeOut) * scalePulse;
            transform.localScale = new Vector3(visualScale, visualScale, 1f);
            transform.Rotate(0f, 0f, (isEvo ? 24f : 14f) * dt);

            if (spriteRenderer != null)
            {
                float alphaFlicker = 0.92f + 0.08f * flickerWave;
                Color c = baseTint;
                c.a = baseTint.a * smoothScaleIn * fadeOut * alphaFlicker;
                spriteRenderer.color = c;
            }

            tickTimer -= dt;
            if (tickTimer <= 0f)
            {
                tickTimer = isEvo ? EvoDamageTickInterval : NormalDamageTickInterval;
                ApplyFireTick();
            }
        }

        private void ApplyFireTick()
        {
            Vector3 pos = transform.position;
            Vector2 center = new Vector2(pos.x, pos.y);
            int count = Physics2D.OverlapCircle(center, zoneRadius, enemyFilter, hitBuffer);
            if (count <= 0)
            {
                return;
            }

            bool applySlow = isEvo && slowMultiplier > 0f && slowMultiplier < 1f && slowDuration > 0f;

            using (DamageAttribution.Push("Molotov"))
            {
                for (int i = 0; i < count; i++)
                {
                    Collider2D col = hitBuffer[i];
                    hitBuffer[i] = null;

                    if (col == null || !col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                    {
                        continue;
                    }

                    target.TakeDamage(damagePerTick, Vector2.zero, false);
                    if (applySlow)
                    {
                        target.ApplySlow(slowMultiplier, slowDuration);
                    }
                }
            }
        }

        private void ReturnToPool()
        {
            UnregisterActiveZone(this);
            isActive = false;
            if (world != null)
            {
                world.ReleasePooled(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private static void RegisterActiveZone(FireZoneEffect zone)
        {
            if (zone == null)
            {
                return;
            }

            // Compact any stale/destroyed/inactive entries first
            int writeIdx = 0;
            for (int i = 0; i < activeZoneCount; i++)
            {
                FireZoneEffect existing = ActiveZones[i];
                if (existing != null && existing != zone && existing.isActive && existing.gameObject.activeInHierarchy)
                {
                    ActiveZones[writeIdx++] = existing;
                }
            }
            for (int i = writeIdx; i < activeZoneCount; i++)
            {
                ActiveZones[i] = null;
            }
            activeZoneCount = writeIdx;

            // Enforce simultaneous cap by expiring the oldest active zone
            while (activeZoneCount >= MaxSimultaneousZones)
            {
                FireZoneEffect oldest = ActiveZones[0];
                for (int i = 1; i < activeZoneCount; i++)
                {
                    ActiveZones[i - 1] = ActiveZones[i];
                }
                ActiveZones[activeZoneCount - 1] = null;
                activeZoneCount--;

                if (oldest != null && oldest.isActive)
                {
                    oldest.ReturnToPool();
                }
            }

            ActiveZones[activeZoneCount++] = zone;
        }

        private static void UnregisterActiveZone(FireZoneEffect zone)
        {
            if (zone == null || activeZoneCount <= 0)
            {
                return;
            }

            for (int i = 0; i < activeZoneCount; i++)
            {
                if (ActiveZones[i] == zone)
                {
                    for (int j = i + 1; j < activeZoneCount; j++)
                    {
                        ActiveZones[j - 1] = ActiveZones[j];
                    }
                    ActiveZones[activeZoneCount - 1] = null;
                    activeZoneCount--;
                    return;
                }
            }
        }
    }
}
