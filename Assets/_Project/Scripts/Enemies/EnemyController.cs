using SurvivorIO.Core;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public class EnemyController : MonoBehaviour, IDamageable, IPoolable
    {
        private static readonly Collider2D[] separationBuffer = new Collider2D[10];
        private static ContactFilter2D enemyContactFilter;
        private static bool contactFilterInitialized;
        private static int nextSeparationPhase;

        private static readonly Color HitFlashColor = Color.white;
        private static readonly Color SlowTintColor = new Color(0.55f, 0.85f, 1f, 1f);

        [Header("Component References")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private CircleCollider2D circleCollider;
        [SerializeField] private Rigidbody2D body;

        [Header("Combat & Movement Tuning")]
        [SerializeField] private float hitFlashDuration = 0.08f;
        [SerializeField] private float contactDamageInterval = 0.35f;
        [SerializeField] private float playerContactRadius = 0.45f;
        [SerializeField] private float contactKnockbackForce = 4.5f;
        [SerializeField] private float separationStrength = 2.0f;
        [SerializeField] private float knockbackDecayRate = 28f;
        [SerializeField] private float maxKnockbackSpeed = 14f;

        private Transform cachedTransform;
        private EnemyDataSO data;
        private PoolManager poolManager;

        private float maxHp;
        private float currentHp;
        private float baseMoveSpeed;
        private Color baseTint = Color.white;

        private bool isAlive;
        private float hitFlashTimer;
        private float slowMultiplier = 1f;
        private float slowTimer;
        private float contactDamageCooldown;
        private Vector2 knockbackVelocity;
        private Vector2 cachedSeparation;

        private int separationPhase;
        private int fixedStepCounter;
        private bool isShowingSlowTint;

        public int PoolKey { get; set; }
        internal int ActiveListIndex { get; set; } = -1;

        public bool IsAlive => isAlive;
        public bool IsBoss => data != null && data.isBoss;
        public float CurrentHp => currentHp;
        public float MaxHp => maxHp;
        public EnemyDataSO Data => data;
        public Transform TargetTransform => cachedTransform;
        public Vector2 WorldPosition => body != null ? body.position : (Vector2)cachedTransform.position;

        private void Awake()
        {
            cachedTransform = transform;

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (circleCollider == null)
            {
                circleCollider = GetComponent<CircleCollider2D>();
            }

            if (body == null)
            {
                body = GetComponent<Rigidbody2D>();
            }

            if (body != null)
            {
                body.gravityScale = 0f;
                body.freezeRotation = true;
            }

            EnsureContactFilter();
        }

        private static void EnsureContactFilter()
        {
            if (contactFilterInitialized)
            {
                return;
            }

            enemyContactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = GameLayers.EnemyMask,
                useTriggers = true
            };
            contactFilterInitialized = true;
        }

        public void SetupReferences(SpriteRenderer sr, CircleCollider2D col, Rigidbody2D rb)
        {
            spriteRenderer = sr;
            circleCollider = col;
            body = rb;

            if (body != null)
            {
                body.gravityScale = 0f;
                body.freezeRotation = true;
            }
        }

        public void Configure(EnemyDataSO enemyData, float hpMultiplier, float speedMultiplier, PoolManager pool)
        {
            data = enemyData;
            poolManager = pool;

            if (data == null)
            {
                isAlive = false;
                return;
            }

            float safeHpMult = hpMultiplier > 0f ? hpMultiplier : 1f;
            float safeSpeedMult = speedMultiplier > 0f ? speedMultiplier : 1f;

            maxHp = Mathf.Max(1f, data.maxHp * safeHpMult);
            currentHp = maxHp;
            baseMoveSpeed = data.moveSpeed * safeSpeedMult;
            baseTint = data.tint;
            isAlive = true;

            gameObject.layer = GameLayers.Enemy;

            float scale = data.visualScale > 0f ? data.visualScale : 1f;
            cachedTransform.localScale = new Vector3(scale, scale, 1f);

            if (spriteRenderer != null)
            {
                if (data.sprite != null)
                {
                    spriteRenderer.sprite = data.sprite;
                }
                spriteRenderer.color = baseTint;
                spriteRenderer.flipX = false;
            }

            if (circleCollider != null)
            {
                circleCollider.enabled = true;
                if (data.colliderRadius > 0f)
                {
                    circleCollider.radius = data.colliderRadius;
                }
            }

            if (body != null)
            {
                body.position = (Vector2)cachedTransform.position;
                if (body.bodyType != RigidbodyType2D.Static)
                {
                    body.linearVelocity = Vector2.zero;
                }
            }

            hitFlashTimer = 0f;
            slowTimer = 0f;
            slowMultiplier = 1f;
            isShowingSlowTint = false;
            contactDamageCooldown = 0f;
            knockbackVelocity = Vector2.zero;
            cachedSeparation = Vector2.zero;

            separationPhase = (nextSeparationPhase++) & 3;
            fixedStepCounter = separationPhase;

            if (poolManager != null)
            {
                poolManager.RegisterEnemy(this);
            }
        }

        public void OnSpawnFromPool()
        {
            if (body != null)
            {
                body.position = (Vector2)cachedTransform.position;
                if (body.bodyType != RigidbodyType2D.Static)
                {
                    body.linearVelocity = Vector2.zero;
                }
            }

            if (circleCollider != null)
            {
                circleCollider.enabled = true;
            }

            hitFlashTimer = 0f;
            slowTimer = 0f;
            slowMultiplier = 1f;
            isShowingSlowTint = false;
            contactDamageCooldown = 0f;
            knockbackVelocity = Vector2.zero;
            cachedSeparation = Vector2.zero;
        }

        public void OnReturnToPool()
        {
            isAlive = false;

            if (poolManager != null)
            {
                poolManager.UnregisterEnemy(this);
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = baseTint;
            }

            if (body != null && body.bodyType != RigidbodyType2D.Static)
            {
                body.linearVelocity = Vector2.zero;
            }

            hitFlashTimer = 0f;
            slowTimer = 0f;
            slowMultiplier = 1f;
            isShowingSlowTint = false;
            knockbackVelocity = Vector2.zero;
            cachedSeparation = Vector2.zero;
        }

        private void Update()
        {
            if (!isAlive || hitFlashTimer <= 0f)
            {
                return;
            }

            hitFlashTimer -= Time.deltaTime;
            if (hitFlashTimer <= 0f)
            {
                hitFlashTimer = 0f;
                RestoreVisualColor();
            }
        }

        private void FixedUpdate()
        {
            if (!isAlive || data == null)
            {
                return;
            }

            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive)
            {
                if (body != null && body.bodyType == RigidbodyType2D.Dynamic)
                {
                    body.linearVelocity = Vector2.zero;
                }
                return;
            }

            float dt = Time.fixedDeltaTime;
            Vector2 pos = WorldPosition;
            Vector2 toPlayer = player.Position - pos;
            float sqrDistToPlayer = toPlayer.sqrMagnitude;
            Vector2 chaseDir = sqrDistToPlayer > 0.0001f
                ? toPlayer / Mathf.Sqrt(sqrDistToPlayer)
                : Vector2.zero;

            // Amortized soft neighbor separation: 1 in 4 physics frames per enemy
            fixedStepCounter++;
            if ((fixedStepCounter & 3) == 0)
            {
                ComputeNeighborSeparation(pos);
            }

            // Update slow debuff
            if (slowTimer > 0f)
            {
                slowTimer -= dt;
                if (slowTimer <= 0f)
                {
                    slowTimer = 0f;
                    slowMultiplier = 1f;
                    if (isShowingSlowTint && hitFlashTimer <= 0f)
                    {
                        isShowingSlowTint = false;
                        RestoreVisualColor();
                    }
                }
            }

            // Decay knockback impulse smoothly
            if (knockbackVelocity.sqrMagnitude > 0.001f)
            {
                knockbackVelocity = Vector2.MoveTowards(knockbackVelocity, Vector2.zero, knockbackDecayRate * dt);
            }
            else
            {
                knockbackVelocity = Vector2.zero;
            }

            float effectiveSpeed = baseMoveSpeed * slowMultiplier;
            float sepScale = data.isBoss ? 0.3f : separationStrength;
            Vector2 moveVelocity = chaseDir * effectiveSpeed + cachedSeparation * sepScale + knockbackVelocity;

            if (body != null)
            {
                if (body.bodyType == RigidbodyType2D.Dynamic)
                {
                    body.linearVelocity = moveVelocity;
                }
                else
                {
                    body.MovePosition(pos + moveVelocity * dt);
                }
            }
            else
            {
                Vector3 currentPos = cachedTransform.position;
                currentPos.x += moveVelocity.x * dt;
                currentPos.y += moveVelocity.y * dt;
                cachedTransform.position = currentPos;
            }

            // Face player horizontally
            if (spriteRenderer != null && Mathf.Abs(toPlayer.x) > 0.05f)
            {
                spriteRenderer.flipX = toPlayer.x < 0f;
            }

            // Contact damage check with per-enemy cooldown
            if (contactDamageCooldown > 0f)
            {
                contactDamageCooldown -= dt;
            }

            float enemyRadius = (data.colliderRadius > 0f ? data.colliderRadius : 0.42f) * (data.visualScale > 0f ? data.visualScale : 1f);
            float contactDist = enemyRadius + playerContactRadius;
            if (contactDamageCooldown <= 0f && sqrDistToPlayer <= contactDist * contactDist)
            {
                if (player is IDamageable playerDamageable && playerDamageable.IsAlive)
                {
                    Vector2 pushDir = sqrDistToPlayer > 0.0001f ? chaseDir : Vector2.right;
                    playerDamageable.TakeDamage(data.contactDamage, pushDir * contactKnockbackForce, false);
                    contactDamageCooldown = contactDamageInterval;
                }
            }
        }

        private void ComputeNeighborSeparation(Vector2 pos)
        {
            float visualScale = data.visualScale > 0f ? data.visualScale : 1f;
            float radius = Mathf.Max(0.48f, (data.colliderRadius > 0f ? data.colliderRadius : 0.42f) * visualScale * 1.45f);
            float radiusSqr = radius * radius;

            int hitCount = Physics2D.OverlapCircle(pos, radius, enemyContactFilter, separationBuffer);
            Vector2 push = Vector2.zero;
            int neighborCount = 0;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D other = separationBuffer[i];
                separationBuffer[i] = null;

                if (other == null || other == circleCollider)
                {
                    continue;
                }

                Vector2 diff = pos - (Vector2)other.transform.position;
                float sqrMag = diff.sqrMagnitude;
                if (sqrMag > 0.0001f && sqrMag < radiusSqr)
                {
                    float dist = Mathf.Sqrt(sqrMag);
                    float weight = (radius - dist) / radius;
                    push += (diff / dist) * weight;
                    neighborCount++;
                }
                else if (sqrMag <= 0.0001f)
                {
                    float nx = (separationPhase & 1) == 0 ? 0.5f : -0.5f;
                    float ny = (separationPhase & 2) == 0 ? 0.5f : -0.5f;
                    push.x += nx;
                    push.y += ny;
                    neighborCount++;
                }
            }

            if (neighborCount > 0)
            {
                push /= neighborCount;
                const float maxPush = 1.5f;
                if (push.sqrMagnitude > maxPush * maxPush)
                {
                    push = push.normalized * maxPush;
                }
            }

            cachedSeparation = push;
        }

        public void TakeDamage(float amount, Vector2 knockbackImpulse, bool isCrit = false)
        {
            if (!isAlive || amount <= 0f)
            {
                return;
            }

            if (!isCrit)
            {
                IPlayerContext playerCtx = GameServices.Player;
                if (playerCtx != null)
                {
                    float critChance = playerCtx.StatModifiers.critChance;
                    if (critChance > 0f && UnityEngine.Random.value < critChance)
                    {
                        isCrit = true;
                        float critMult = playerCtx.StatModifiers.critDamageMultiplier > 1f
                            ? playerCtx.StatModifiers.critDamageMultiplier
                            : 2f;
                        amount *= critMult;
                    }
                }
            }

            currentHp -= amount;

            GameEvents.RaiseCombatSfxRequested(isCrit ? CombatSfxId.CritHit : CombatSfxId.EnemyHit);

            int displayDamage = Mathf.Max(1, Mathf.RoundToInt(amount));
            Vector2 worldPos = WorldPosition;
            Vector2 damagePos = new Vector2(
                worldPos.x + UnityEngine.Random.Range(-0.22f, 0.22f),
                worldPos.y + 0.35f);

            ICombatWorld world = poolManager != null ? (ICombatWorld)poolManager : GameServices.CombatWorld;
            world?.SpawnDamageNumber(damagePos, displayDamage, isCrit, false);

            // Brief white hit flash without material allocations
            hitFlashTimer = hitFlashDuration;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = HitFlashColor;
            }

            // Scaled knockback impulse
            float kbResistance = data != null ? Mathf.Clamp01(data.knockbackResistance) : 0f;
            float kbScale = 1f - kbResistance;
            if (kbScale > 0f && knockbackImpulse.sqrMagnitude > 0.0001f)
            {
                knockbackVelocity += knockbackImpulse * kbScale;
                if (knockbackVelocity.sqrMagnitude > maxKnockbackSpeed * maxKnockbackSpeed)
                {
                    knockbackVelocity = knockbackVelocity.normalized * maxKnockbackSpeed;
                }
            }

            if (data != null && data.isBoss)
            {
                GameEvents.RaiseBossHPChanged(Mathf.Max(0f, currentHp), maxHp);
            }

            if (currentHp <= 0f)
            {
                Die();
            }
        }

        public void ApplyKnockback(Vector2 knockbackImpulse)
        {
            if (!isAlive || knockbackImpulse.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            float kbResistance = data != null ? Mathf.Clamp01(data.knockbackResistance) : 0f;
            float kbScale = 1f - kbResistance;
            if (kbScale <= 0f)
            {
                return;
            }

            knockbackVelocity += knockbackImpulse * kbScale;
            if (knockbackVelocity.sqrMagnitude > maxKnockbackSpeed * maxKnockbackSpeed)
            {
                knockbackVelocity = knockbackVelocity.normalized * maxKnockbackSpeed;
            }
        }

        public void ApplySlow(float slowMult, float duration)
        {
            if (!isAlive || duration <= 0f)
            {
                return;
            }

            float clampedMult = Mathf.Clamp(slowMult, 0.2f, 1f);
            if (slowTimer <= 0f || clampedMult < slowMultiplier)
            {
                slowMultiplier = clampedMult;
            }

            if (duration > slowTimer)
            {
                slowTimer = duration;
            }

            isShowingSlowTint = true;
            if (hitFlashTimer <= 0f && spriteRenderer != null)
            {
                spriteRenderer.color = Color.Lerp(baseTint, SlowTintColor, 0.35f);
            }
        }

        private void RestoreVisualColor()
        {
            if (spriteRenderer == null)
            {
                return;
            }

            spriteRenderer.color = (slowTimer > 0f)
                ? Color.Lerp(baseTint, SlowTintColor, 0.35f)
                : baseTint;
        }

        private void Die()
        {
            if (!isAlive)
            {
                return;
            }

            isAlive = false;

            Vector2 deathPos = WorldPosition;
            bool isBoss = data != null && data.isBoss;
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.EnemyDeath);
            GameEvents.RaiseBurstVfxRequested(deathPos, baseTint, isBoss ? 14 : 5, isBoss ? 1.8f : 0.9f);

            ICombatWorld world = poolManager != null ? (ICombatWorld)poolManager : GameServices.CombatWorld;

            if (world != null && data != null)
            {
                world.SpawnXPGem(deathPos, data.xpTier, data.xpValue);

                bool isEliteOrBoss = data.isBoss
                    || data.isElite
                    || data.archetype == EnemyArchetype.MiniElite
                    || data.archetype == EnemyArchetype.Boss;

                if (isEliteOrBoss)
                {
                    world.SpawnPickup(new Vector2(deathPos.x + 0.45f, deathPos.y + 0.2f), PickupKind.LuckyChest);
                }
                else if (data.pickupDropChance > 0f && UnityEngine.Random.value <= data.pickupDropChance)
                {
                    PickupKind kind = RollPickupKind(false);
                    world.SpawnPickup(new Vector2(deathPos.x + 0.45f, deathPos.y + 0.2f), kind);
                }

                world.RegisterKill(data.isBoss, data.displayName);
            }

            if (poolManager != null)
            {
                poolManager.ReleasePooled(gameObject);
            }
            else if (world != null)
            {
                world.ReleasePooled(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private static PickupKind RollPickupKind(bool isBoss)
        {
            float roll = UnityEngine.Random.value;
            if (isBoss)
            {
                return roll < 0.5f ? PickupKind.HealMeat : PickupKind.ScreenMagnet;
            }

            if (roll < 0.55f)
            {
                return PickupKind.HealMeat;
            }

            if (roll < 0.85f)
            {
                return PickupKind.ScreenMagnet;
            }

            return PickupKind.ScreenBomb;
        }
    }
}
