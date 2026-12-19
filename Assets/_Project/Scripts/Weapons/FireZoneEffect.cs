using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class FireZoneEffect : MonoBehaviour, IPoolable
    {
        private const float ScaleInDuration = 0.22f;
        private const float FadeOutDuration = 0.45f;
        private const float DamageTickInterval = 0.35f;

        private static readonly Color NormalFireTint = new Color(1f, 0.92f, 0.78f, 0.86f);
        private static readonly Color EvoNapalmTintWithSprite = new Color(0.88f, 0.96f, 1f, 0.92f);
        private static readonly Color EvoNapalmTintFallback = new Color(0.32f, 0.84f, 1f, 0.90f);

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float baseZoneRadius = 1.35f;
        [SerializeField] private float defaultDuration = 4.0f;

        private readonly Collider2D[] hitBuffer = new Collider2D[32];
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
            isActive = false;
        }

        public void OnReturnToPool()
        {
            elapsed = 0f;
            tickTimer = 0f;
            isActive = false;
            world = null;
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
            damagePerTick = tickDamage;
            baseScale = Mathf.Max(0.45f, areaScale);
            zoneRadius = baseZoneRadius * baseScale;
            totalDuration = duration > 0.5f ? duration : defaultDuration;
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
                if (zoneSprite != null)
                {
                    spriteRenderer.sprite = zoneSprite;
                }
                spriteRenderer.color = baseTint;
            }

            isActive = true;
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
                tickTimer = DamageTickInterval;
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

        private void ReturnToPool()
        {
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
    }
}
