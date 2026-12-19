using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class BrickProjectile : MonoBehaviour, IPoolable
    {
        private const int HitHistoryCapacity = 64;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float baseHitRadius = 0.46f;
        [SerializeField] private float defaultLifetime = 2.4f;
        [SerializeField] private float defaultGravity = 25f;
        [SerializeField] private float normalSpinSpeedDeg = 420f;
        [SerializeField] private float evoSpinSpeedDeg = 280f;

        private readonly Collider2D[] hitBuffer = new Collider2D[32];
        private readonly int[] hitEntityIds = new int[HitHistoryCapacity];
        private int hitIdCount;
        private int hitRingCursor;
        private ContactFilter2D enemyFilter;

        private ICombatWorld world;
        private Vector2 velocity;
        private float gravity;
        private float damage;
        private float knockbackForce;
        private float hitRadius;
        private int remainingHits;
        private float lifetimeRemaining;
        private float spinDirection = 1f;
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
            hitIdCount = 0;
            hitRingCursor = 0;
            isActive = false;
            lifetimeRemaining = 0f;
        }

        public void OnReturnToPool()
        {
            isActive = false;
            hitIdCount = 0;
            hitRingCursor = 0;
            world = null;
        }

        public void Launch(
            ICombatWorld combatWorld,
            Vector2 startPos,
            Vector2 initialVelocity,
            float gravityAccel,
            float dmg,
            float knockback,
            int pierceCount,
            float areaScale,
            float lifetime,
            Sprite brickSprite,
            bool evolved)
        {
            world = combatWorld;
            velocity = initialVelocity;
            gravity = evolved ? 0f : (gravityAccel > 0f ? gravityAccel : defaultGravity);
            damage = dmg;
            knockbackForce = knockback;
            remainingHits = evolved
                ? Mathf.Max(999, pierceCount)
                : Mathf.Max(1, 1 + Mathf.Max(0, pierceCount));
            isEvo = evolved;
            spinDirection = initialVelocity.x >= 0f ? -1f : 1f;
            hitIdCount = 0;
            hitRingCursor = 0;

            float clampedScale = Mathf.Max(0.35f, areaScale);
            hitRadius = baseHitRadius * clampedScale;
            lifetimeRemaining = lifetime > 0f ? lifetime : defaultLifetime;

            transform.position = new Vector3(startPos.x, startPos.y, 0f);
            float startAngle = evolved && initialVelocity.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(initialVelocity.y, initialVelocity.x) * Mathf.Rad2Deg
                : 0f;
            transform.rotation = Quaternion.Euler(0f, 0f, startAngle);
            transform.localScale = new Vector3(clampedScale, clampedScale, 1f);

            if (spriteRenderer != null)
            {
                if (brickSprite != null)
                {
                    spriteRenderer.sprite = brickSprite;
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
            if (dt <= 0f)
            {
                return;
            }

            if (!isEvo && gravity > 0f)
            {
                velocity.y -= gravity * dt;
            }

            Vector3 pos = transform.position;
            pos.x += velocity.x * dt;
            pos.y += velocity.y * dt;
            transform.position = pos;

            float spin = isEvo ? evoSpinSpeedDeg : normalSpinSpeedDeg;
            transform.Rotate(0f, 0f, spinDirection * spin * dt);

            Vector2 center = new Vector2(pos.x, pos.y);
            int count = Physics2D.OverlapCircle(center, hitRadius, enemyFilter, hitBuffer);
            if (count > 0)
            {
                Vector2 kbDir = velocity.sqrMagnitude > 0.0001f ? velocity.normalized : Vector2.down;
                for (int i = 0; i < count; i++)
                {
                    Collider2D col = hitBuffer[i];
                    hitBuffer[i] = null;

                    if (col == null)
                    {
                        continue;
                    }

                    int entityId = col.GetEntityId().GetHashCode();
                    if (HasHitEntity(entityId))
                    {
                        continue;
                    }

                    if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                    {
                        continue;
                    }

                    RecordHitEntity(entityId);
                    using (DamageAttribution.Push("Brick"))
                    {
                        target.TakeDamage(damage, kbDir * knockbackForce, false);
                    }

                    remainingHits--;
                    if (remainingHits <= 0)
                    {
                        for (int j = i + 1; j < count; j++)
                        {
                            hitBuffer[j] = null;
                        }
                        ReturnToPool();
                        return;
                    }
                }
            }

            lifetimeRemaining -= dt;
            if (lifetimeRemaining <= 0f)
            {
                ReturnToPool();
            }
        }

        private bool HasHitEntity(int entityId)
        {
            for (int i = 0; i < hitIdCount; i++)
            {
                if (hitEntityIds[i] == entityId)
                {
                    return true;
                }
            }
            return false;
        }

        private void RecordHitEntity(int entityId)
        {
            if (hitIdCount < hitEntityIds.Length)
            {
                hitEntityIds[hitIdCount++] = entityId;
            }
            else
            {
                hitEntityIds[hitRingCursor] = entityId;
                hitRingCursor = (hitRingCursor + 1) % hitEntityIds.Length;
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
