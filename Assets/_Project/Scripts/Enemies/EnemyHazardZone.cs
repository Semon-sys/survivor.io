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
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float tickInterval = 0.55f;
        [SerializeField] private float slowMultiplier = 0.78f;
        [SerializeField] private float slowDuration = 0.75f;

        private Transform cachedTransform;
        private PoolManager poolManager;
        private float damagePerTick;
        private float radius;
        private float duration;
        private float elapsed;
        private float tickTimer;
        private Color baseColor = new Color(0.55f, 1f, 0.45f, 0.85f);
        private bool isActive;

        public int PoolKey { get; set; }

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
            duration = Mathf.Max(0.8f, zoneDuration);
            elapsed = 0f;
            tickTimer = 0.35f; // brief warning grace before first damage tick
            baseColor = tint;
            isActive = true;

            if (spriteRenderer != null)
            {
                if (sprite != null)
                {
                    spriteRenderer.sprite = sprite;
                }
                spriteRenderer.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.25f);
            }

            float targetScale = (radius * 2f) / 2.56f; // 256px sprite @ PPU 100 = 2.56 world units
            cachedTransform.localScale = new Vector3(targetScale * 0.25f, targetScale * 0.25f, 1f);
        }

        public void OnSpawnFromPool()
        {
            elapsed = 0f;
            isActive = true;
        }

        public void OnReturnToPool()
        {
            isActive = false;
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

            float targetScale = (radius * 2f) / 2.56f;
            float growT = Mathf.Clamp01(elapsed / 0.28f);
            float pulse = 1f + Mathf.Sin(elapsed * 7f) * 0.045f;
            float scale = Mathf.Lerp(targetScale * 0.25f, targetScale, growT) * pulse;
            cachedTransform.localScale = new Vector3(scale, scale, 1f);

            if (spriteRenderer != null)
            {
                float fadeOutT = duration - elapsed < 0.6f ? Mathf.Clamp01((duration - elapsed) / 0.6f) : 1f;
                float alpha = baseColor.a * growT * fadeOutT;
                spriteRenderer.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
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
                            damageable.TakeDamage(damagePerTick, Vector2.zero, false);
                            damageable.ApplySlow(slowMultiplier, slowDuration);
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
