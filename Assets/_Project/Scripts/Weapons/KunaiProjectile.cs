using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class KunaiProjectile : MonoBehaviour, IPoolable
    {
        private const float MaxKunaiScale = 1.60f;
        private const float MaxKunaiSpeed = 26.0f;
        private const float MaxKunaiLifetime = 3.0f;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float baseHitRadius = 0.28f;
        [SerializeField] private float defaultLifetime = 2.2f;
        [SerializeField] private float evoSpinSpeed = 900f;

        private readonly Collider2D[] hitBuffer = new Collider2D[8];
        private readonly int[] hitInstanceIds = new int[8];
        private int hitIdCount;
        private int hitRingCursor;
        private ContactFilter2D enemyFilter;

        private ICombatWorld world;
        private Vector2 direction;
        private Vector2 velocity;
        private float damage;
        private float knockbackForce;
        private float hitRadius;
        private int remainingHits;
        private float lifetimeRemaining;
        private bool isEvo;
        private bool isCrit;
        private bool isActive;

        public int PoolKey { get; set; }

        public void SetupReferences(SpriteRenderer renderer)
        {
            spriteRenderer = renderer;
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
            hitIdCount = 0;
            hitRingCursor = 0;
            isActive = false;
            isEvo = false;
            isCrit = false;
            velocity = Vector2.zero;
            damage = 0f;
            knockbackForce = 0f;
            hitRadius = baseHitRadius;
            remainingHits = 0;
            lifetimeRemaining = 0f;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
        }

        public void OnReturnToPool()
        {
            isActive = false;
            isEvo = false;
            isCrit = false;
            hitIdCount = 0;
            hitRingCursor = 0;
            velocity = Vector2.zero;
            damage = 0f;
            knockbackForce = 0f;
            hitRadius = baseHitRadius;
            remainingHits = 0;
            lifetimeRemaining = 0f;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            world = null;
        }

        public void Launch(
            ICombatWorld combatWorld,
            Vector2 startPos,
            Vector2 aimDirection,
            float speed,
            float dmg,
            float knockback,
            int pierceCount,
            float areaScale,
            float lifetime,
            Sprite projectileSprite,
            bool evolved,
            bool crit)
        {
            world = combatWorld;
            direction = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : Vector2.right;
            float clampedSpeed = Mathf.Clamp(speed, 6f, MaxKunaiSpeed);
            velocity = direction * clampedSpeed;
            damage = Mathf.Max(1f, dmg);
            knockbackForce = Mathf.Max(0f, knockback);
            remainingHits = Mathf.Clamp(1 + Mathf.Max(0, pierceCount), 1, 7);
            isEvo = evolved;
            isCrit = crit;
            hitIdCount = 0;
            hitRingCursor = 0;

            float clampedScale = Mathf.Clamp(areaScale, 0.35f, MaxKunaiScale);
            hitRadius = baseHitRadius * clampedScale;
            lifetimeRemaining = Mathf.Clamp(lifetime > 0f ? lifetime : defaultLifetime, 0.5f, MaxKunaiLifetime);

            transform.position = new Vector3(startPos.x, startPos.y, 0f);
            float angleDeg = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            transform.localScale = new Vector3(clampedScale, clampedScale, 1f);

            if (spriteRenderer != null)
            {
                if (projectileSprite != null)
                {
                    spriteRenderer.sprite = projectileSprite;
                }
                spriteRenderer.color = Color.white;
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
            Vector3 pos = transform.position;
            pos.x += velocity.x * dt;
            pos.y += velocity.y * dt;
            transform.position = pos;

            if (isEvo)
            {
                transform.Rotate(0f, 0f, -evoSpinSpeed * dt);
            }

            Vector2 center = new Vector2(pos.x, pos.y);
            int count = Physics2D.OverlapCircle(center, hitRadius, enemyFilter, hitBuffer);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = hitBuffer[i];
                hitBuffer[i] = null;

                if (col == null)
                {
                    continue;
                }

                int instanceId = col.GetEntityId().GetHashCode();
                if (HasHitInstance(instanceId))
                {
                    continue;
                }

                if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                {
                    continue;
                }

                RecordHitInstance(instanceId);
                using (DamageAttribution.Push("Kunai"))
                {
                    target.TakeDamage(damage, direction * knockbackForce, isCrit);
                }

                remainingHits--;
                if (remainingHits <= 0)
                {
                    // Clear any remaining buffer entries before releasing
                    for (int j = i + 1; j < count; j++)
                    {
                        hitBuffer[j] = null;
                    }
                    ReturnToPool();
                    return;
                }
            }

            lifetimeRemaining -= dt;
            if (lifetimeRemaining <= 0f)
            {
                ReturnToPool();
            }
        }

        private bool HasHitInstance(int instanceId)
        {
            for (int i = 0; i < hitIdCount; i++)
            {
                if (hitInstanceIds[i] == instanceId)
                {
                    return true;
                }
            }
            return false;
        }

        private void RecordHitInstance(int instanceId)
        {
            if (hitIdCount < hitInstanceIds.Length)
            {
                hitInstanceIds[hitIdCount++] = instanceId;
            }
            else
            {
                hitInstanceIds[hitRingCursor] = instanceId;
                hitRingCursor = (hitRingCursor + 1) % hitInstanceIds.Length;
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
