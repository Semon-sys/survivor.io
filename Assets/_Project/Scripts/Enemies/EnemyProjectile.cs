using SurvivorIO.Core;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    /// <summary>
    /// Zero-GC pooled projectile fired by Ranged, Mage, and Boss enemies (Goblin bolts, Elf arrows,
    /// Arcane spreads, and Boss bullet rings). Checks player hit by squared distance.
    /// </summary>
    public sealed class EnemyProjectile : MonoBehaviour, IPoolable
    {
        private const float PlayerBulletHurtboxRadius = 0.26f;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float hitRadius = 0.34f;
        [SerializeField] private float knockbackForce = 3.2f;

        private Transform cachedTransform;
        private PoolManager poolManager;
        private Vector2 velocity;
        private float damage;
        private float lifetime;
        private float spinSpeedDeg;
        private float effectiveHitRadius = 0.24f;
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

        public void Launch(
            Vector2 direction,
            float speed,
            float dmg,
            float maxLifetime,
            Sprite sprite,
            Color tint,
            PoolManager pool,
            bool spin = false,
            float scale = 0.72f)
        {
            poolManager = pool;
            Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            velocity = dir * Mathf.Max(1f, speed);
            damage = Mathf.Max(1f, dmg);
            lifetime = Mathf.Max(0.25f, maxLifetime);
            spinSpeedDeg = spin ? 360f : 0f;
            isActive = true;

            float clampedScale = Mathf.Max(0.25f, scale);
            effectiveHitRadius = Mathf.Max(0.08f, hitRadius * clampedScale);
            cachedTransform.localScale = new Vector3(clampedScale, clampedScale, 1f);
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            cachedTransform.rotation = Quaternion.Euler(0f, 0f, angle);

            if (spriteRenderer != null)
            {
                if (sprite != null)
                {
                    spriteRenderer.sprite = sprite;
                }
                spriteRenderer.color = tint;
            }

            if (poolManager != null)
            {
                poolManager.RegisterEnemyProjectile(this);
            }
        }

        public void OnSpawnFromPool()
        {
            isActive = true;
        }

        public void OnReturnToPool()
        {
            isActive = false;
            velocity = Vector2.zero;
            if (poolManager != null)
            {
                poolManager.UnregisterEnemyProjectile(this);
            }
        }

        private void Update()
        {
            if (!isActive || Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            lifetime -= dt;
            if (lifetime <= 0f)
            {
                ReturnToPool();
                return;
            }

            Vector3 pos = cachedTransform.position;
            pos.x += velocity.x * dt;
            pos.y += velocity.y * dt;
            cachedTransform.position = pos;

            if (spinSpeedDeg != 0f)
            {
                cachedTransform.Rotate(0f, 0f, spinSpeedDeg * dt);
            }

            IPlayerContext player = GameServices.Player;
            if (player != null && player.IsAlive)
            {
                Vector2 delta = player.Position - new Vector2(pos.x, pos.y);
                float combinedRadius = effectiveHitRadius + PlayerBulletHurtboxRadius;
                if (delta.sqrMagnitude <= combinedRadius * combinedRadius)
                {
                    if (player is IDamageable damageable)
                    {
                        Vector2 pushDir = velocity.sqrMagnitude > 0.0001f ? velocity.normalized : Vector2.right;
                        damageable.TakeDamage(damage, pushDir * knockbackForce, false);
                    }
                    GameEvents.RaiseBurstVfxRequested(new Vector2(pos.x, pos.y), spriteRenderer != null ? spriteRenderer.color : Color.magenta, 4, 0.7f);
                    ReturnToPool();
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
