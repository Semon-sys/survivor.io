using SurvivorIO.Core;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    /// <summary>
    /// Zero-GC pooled ground hazard zone (e.g., Venom Blossom poison puddle).
    /// Pulses visibly and deals periodic damage + mild slow when the player stands inside.
    /// </summary>
    public sealed class EnemyHazardZone : MonoBehaviour, IPoolable
    {
        private const float DefaultSpriteWorldWidth = 2.56f;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float initialWarningDelay = 0.70f;
        [SerializeField] private float tickInterval = 0.55f;
        [SerializeField] private float slowMultiplier = 0.78f;
        [SerializeField] private float slowDuration = 0.75f;

        private Transform cachedTransform;
        private PoolManager poolManager;
        private float damagePerTick;
        private float radius;
        private float targetWorldScale = 1f;
        private float duration;
        private float elapsed;
        private float tickTimer;
        private Color baseColor = new Color(0.55f, 1f, 0.45f, 0.85f);
        private bool isActive;

        public int PoolKey { get; set; }
        internal int ActiveListIndex { get; set; } = -1;
        public Vector2 WorldPosition => cachedTransform != null ? (Vector2)cachedTransform.position : (Vector2)transform.position;

        private void Awake()
        {
            cachedTransform = transform;
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }
        }

        public void SetupReferences(SpriteRenderer sr)
        {
            spriteRenderer = sr;
        }

        public void Activate(
            float dmgPerTick,
            float zoneRadius,
            float zoneDuration,
            Sprite sprite,
            Color tint,
            PoolManager pool)
        {
            poolManager = pool;
            damagePerTick = Mathf.Max(1f, dmgPerTick);
            radius = Mathf.Max(0.6f, zoneRadius);
            float warningDelay = Mathf.Max(0.70f, initialWarningDelay);
            duration = Mathf.Max(warningDelay + 0.5f, zoneDuration);
            elapsed = 0f;
            tickTimer = warningDelay; // 0.70s fair warning telegraph before first damage tick
            baseColor = tint;
            isActive = true;

            if (spriteRenderer != null)
            {
                if (sprite != null)
                {
                    spriteRenderer.sprite = sprite;
                }
                spriteRenderer.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.22f);
            }

            float spriteWidth = (spriteRenderer != null && spriteRenderer.sprite != null && spriteRenderer.sprite.bounds.size.x > 0.01f)
                ? spriteRenderer.sprite.bounds.size.x
                : DefaultSpriteWorldWidth;
            targetWorldScale = (radius * 2f) / spriteWidth;
            cachedTransform.localScale = new Vector3(targetWorldScale * 0.30f, targetWorldScale * 0.30f, 1f);

            if (poolManager != null)
            {
                poolManager.RegisterEnemyHazardZone(this);
            }
        }

        public void OnSpawnFromPool()
        {
            elapsed = 0f;
            isActive = true;
        }

        public void OnReturnToPool()
        {
            isActive = false;
            if (poolManager != null)
            {
                poolManager.UnregisterEnemyHazardZone(this);
            }
        }

        private void Update()
        {
            if (!isActive || Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            elapsed += dt;
            if (elapsed >= duration)
            {
                ReturnToPool();
                return;
            }

            float warningDelay = Mathf.Max(0.70f, initialWarningDelay);
            bool isWarningPhase = elapsed < warningDelay;

            if (isWarningPhase)
            {
                // Filling pulsing telegraph ring so player has a clear 0.70s dodge window
                float warnT = Mathf.Clamp01(elapsed / warningDelay);
                float warnPulse = 1f + Mathf.Sin(elapsed * 22f) * 0.06f;
                float warnScale = Mathf.Lerp(targetWorldScale * 0.35f, targetWorldScale, warnT) * warnPulse;
                cachedTransform.localScale = new Vector3(warnScale, warnScale, 1f);

                if (spriteRenderer != null)
                {
                    float flash = 0.20f + 0.26f * (0.5f + 0.5f * Mathf.Sin(elapsed * 24f));
                    spriteRenderer.color = new Color(
                        Mathf.Lerp(baseColor.r, 1f, 0.35f),
                        Mathf.Lerp(baseColor.g, 0.9f, 0.2f),
                        baseColor.b * 0.6f,
                        flash);
                }
            }
            else
            {
                float pulse = 1f + Mathf.Sin(elapsed * 7f) * 0.045f;
                float scale = targetWorldScale * pulse;
                cachedTransform.localScale = new Vector3(scale, scale, 1f);

                if (spriteRenderer != null)
                {
                    float fadeOutT = duration - elapsed < 0.6f ? Mathf.Clamp01((duration - elapsed) / 0.6f) : 1f;
                    float alpha = baseColor.a * fadeOutT;
                    spriteRenderer.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
                }
            }

            tickTimer -= dt;
            if (tickTimer <= 0f)
            {
                tickTimer = tickInterval;
                IPlayerContext player = GameServices.Player;
                if (player != null && player.IsAlive)
                {
                    Vector2 pos = new Vector2(cachedTransform.position.x, cachedTransform.position.y);
                    Vector2 delta = player.Position - pos;
                    if (delta.sqrMagnitude <= radius * radius)
                    {
                        if (player is IDamageable damageable)
                        {
                            float hpBefore = player.CurrentHp;
                            damageable.TakeDamage(damagePerTick, Vector2.zero, false);
                            // Apply slow ONLY when damage actually connects (not through i-frames or Aegis Shield)
                            if (player.IsAlive && player.CurrentHp < hpBefore)
                            {
                                damageable.ApplySlow(slowMultiplier, slowDuration);
                            }
                        }
                    }
                }
            }
        }

        private void ReturnToPool()
        {
            if (!isActive)
            {
                return;
            }

            isActive = false;
            if (poolManager != null)
            {
                poolManager.ReleasePooled(gameObject);
            }
            else if (GameServices.CombatWorld != null)
            {
                GameServices.CombatWorld.ReleasePooled(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }
    }
}
