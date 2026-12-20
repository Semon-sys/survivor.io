using SurvivorIO.Core;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public class EnemyController : MonoBehaviour, IDamageable, IPoolable
    {
        private static readonly Collider2D[] separationBuffer = new Collider2D[16];
        private static ContactFilter2D enemyContactFilter;
        private static bool contactFilterInitialized;
        private static int nextSeparationPhase;

        private const float TankBaseSpeedScale = 0.78f;
        private const float TankMinKnockbackResistance = 0.72f;
        private const float RearPushDetectRadius = 1.6f;
        private const float RearPushDetectRadiusSqr = RearPushDetectRadius * RearPushDetectRadius;
        private const float RearPushMinDot = 0.35f;
        private const float TankMaxPushSpeedMultiplier = 3.2f;
        private const float TankMaxPushSpeedFloor = 4.2f;
        private const float RearPushHoldDuration = 0.24f;
        private const float RearPushDecayRate = 10.5f;
        private const float RearPushPressureDecayRate = 6.0f;

        private static readonly Color HitFlashColor = Color.white;
        private static readonly Color SlowTintColor = new Color(0.55f, 0.85f, 1f, 1f);
        private static readonly Color TelegraphTintColor = new Color(1f, 0.45f, 0.35f, 1f);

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
        private float effectiveKnockbackResistance;
        private float damageScale = 1f;
        private Color baseTint = Color.white;

        private bool isAlive;
        private bool isForcedBoss;
        private float hitFlashTimer;
        private float slowMultiplier = 1f;
        private float slowTimer;
        private float contactDamageCooldown;
        private Vector2 knockbackVelocity;
        private Vector2 cachedSeparation;
        private Vector2 rearPushVelocity;
        private float rearPushTimer;
        private float rearPushPressure;

        // Class-specific AI state (zero GC)
        private float attackCooldownTimer;
        private float telegraphTimer;
        private bool isTelegraphing;
        private float dashTimer;
        private Vector2 dashDirection;
        private float flutterTime;
        private float strafeSign = 1f;

        private int separationPhase;
        private int fixedStepCounter;
        private bool isShowingSlowTint;

        public int PoolKey { get; set; }
        internal int ActiveListIndex { get; set; } = -1;

        public bool IsAlive => isAlive;
        public bool IsBoss => isForcedBoss || (data != null && data.isBoss);
        public bool IsTankClass => data != null && data.enemyClass == EnemyClass.Tank && !IsBoss;
        public float BaseMoveSpeed => baseMoveSpeed;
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

        public void Configure(EnemyDataSO enemyData, float hpMultiplier, float speedMultiplier, PoolManager pool, float damageMultiplier = 1f, bool forceBossEvent = false)
        {
            data = enemyData;
            poolManager = pool;
            isForcedBoss = forceBossEvent;

            if (data == null)
            {
                isAlive = false;
                isForcedBoss = false;
                return;
            }

            float safeHpMult = hpMultiplier > 0f ? hpMultiplier : 1f;
            float safeSpeedMult = speedMultiplier > 0f ? speedMultiplier : 1f;
            damageScale = damageMultiplier > 0f ? damageMultiplier : 1f;

            maxHp = Mathf.Max(1f, data.maxHp * safeHpMult);
            currentHp = maxHp;
            bool isHeavyTank = data.enemyClass == EnemyClass.Tank && !IsBoss;
            baseMoveSpeed = data.moveSpeed * safeSpeedMult * (isHeavyTank ? TankBaseSpeedScale : 1f);
            effectiveKnockbackResistance = isHeavyTank
                ? Mathf.Max(Mathf.Clamp01(data.knockbackResistance), TankMinKnockbackResistance)
                : Mathf.Clamp01(data.knockbackResistance);
            baseTint = data.tint;
            isAlive = true;

            attackCooldownTimer = UnityEngine.Random.Range(0.9f, Mathf.Max(1.1f, data.attackCooldown));
            telegraphTimer = 0f;
            isTelegraphing = false;
            dashTimer = 0f;
            dashDirection = Vector2.zero;
            flutterTime = UnityEngine.Random.Range(0f, 6.28f);
            strafeSign = (UnityEngine.Random.value < 0.5f) ? 1f : -1f;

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
            rearPushVelocity = Vector2.zero;
            rearPushTimer = 0f;
            rearPushPressure = 0f;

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
            rearPushVelocity = Vector2.zero;
            rearPushTimer = 0f;
            rearPushPressure = 0f;
        }

        public void RelocateTo(Vector2 newWorldPos)
        {
            Vector3 pos3 = new Vector3(newWorldPos.x, newWorldPos.y, cachedTransform.position.z);
            cachedTransform.position = pos3;
            if (body != null)
            {
                body.position = newWorldPos;
                if (body.bodyType != RigidbodyType2D.Static)
                {
                    body.linearVelocity = Vector2.zero;
                }
            }
            knockbackVelocity = Vector2.zero;
            cachedSeparation = Vector2.zero;
            rearPushVelocity = Vector2.zero;
            rearPushTimer = 0f;
            rearPushPressure = 0f;
        }

        public void OnReturnToPool()
        {
            isAlive = false;
            isForcedBoss = false;
            isTelegraphing = false;
            telegraphTimer = 0f;
            dashTimer = 0f;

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
            rearPushVelocity = Vector2.zero;
            rearPushTimer = 0f;
            rearPushPressure = 0f;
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

            // Amortized soft neighbor separation & Tank rear-push steering: 1 in 4 physics frames per enemy
            fixedStepCounter++;
            if ((fixedStepCounter & 3) == 0)
            {
                ComputeNeighborSeparation(pos, chaseDir);
            }

            // Decay accumulated rear-push pressure & velocity when fast pushers are no longer behind this Tank
            if (rearPushPressure > 0f)
            {
                rearPushPressure = Mathf.Max(0f, rearPushPressure - dt * RearPushPressureDecayRate);
            }

            if (rearPushTimer > 0f)
            {
                rearPushTimer -= dt;
            }
            else if (rearPushVelocity.sqrMagnitude > 0.001f)
            {
                rearPushVelocity = Vector2.MoveTowards(rearPushVelocity, Vector2.zero, RearPushDecayRate * dt);
            }
            else
            {
                rearPushVelocity = Vector2.zero;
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
            float sepScale = IsBoss ? 0.3f : separationStrength;
            Vector2 desiredVelocity = ComputeClassMovementVelocity(pos, chaseDir, sqrDistToPlayer, effectiveSpeed, dt);
            Vector2 steeringVelocity = desiredVelocity + rearPushVelocity + cachedSeparation * sepScale;
            if (IsTankClass && rearPushVelocity.sqrMagnitude > 0.001f)
            {
                float maxPushedSpeed = Mathf.Max(baseMoveSpeed * TankMaxPushSpeedMultiplier, TankMaxPushSpeedFloor);
                if (steeringVelocity.sqrMagnitude > maxPushedSpeed * maxPushedSpeed)
                {
                    steeringVelocity = steeringVelocity.normalized * maxPushedSpeed;
                }
            }
            Vector2 moveVelocity = steeringVelocity + knockbackVelocity;

            TickClassSpecialAttack(pos, player.Position, chaseDir, sqrDistToPlayer, dt);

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
                    playerDamageable.TakeDamage(data.contactDamage * damageScale, pushDir * contactKnockbackForce, false);
                    contactDamageCooldown = contactDamageInterval;
                }
            }
        }

        private Vector2 ComputeClassMovementVelocity(Vector2 pos, Vector2 chaseDir, float sqrDistToPlayer, float effectiveSpeed, float dt)
        {
            if (dashTimer > 0f)
            {
                dashTimer -= dt;
                return dashDirection * (effectiveSpeed * 3.1f);
            }

            if (isTelegraphing)
            {
                return chaseDir * (effectiveSpeed * 0.18f);
            }

            // Swarm Flyers (Giant Flies): erratic sinusoidal flutter weave
            if (data.flutterAmplitude > 0.01f)
            {
                flutterTime += dt * 7.5f;
                Vector2 perp = new Vector2(-chaseDir.y, chaseDir.x);
                float weave = Mathf.Sin(flutterTime) * data.flutterAmplitude;
                return (chaseDir + perp * weave).normalized * effectiveSpeed;
            }

            // Ranged & Mage classes kite/strafe around preferredRange
            if ((data.enemyClass == EnemyClass.Ranged || data.enemyClass == EnemyClass.Mage) && data.preferredRange > 0.5f)
            {
                float prefSqr = data.preferredRange * data.preferredRange;
                float retreatSqr = (data.preferredRange * 0.58f) * (data.preferredRange * 0.58f);
                Vector2 perp = new Vector2(-chaseDir.y, chaseDir.x) * strafeSign;

                if (sqrDistToPlayer < retreatSqr)
                {
                    return (-chaseDir * 0.65f + perp * 0.55f) * effectiveSpeed;
                }
                if (sqrDistToPlayer <= prefSqr)
                {
                    return perp * (effectiveSpeed * 0.55f);
                }
            }

            return chaseDir * effectiveSpeed;
        }

        private void TickClassSpecialAttack(Vector2 pos, Vector2 playerPos, Vector2 chaseDir, float sqrDistToPlayer, float dt)
        {
            if (data.attackKind == EnemyAttackKind.MeleeContact || dashTimer > 0f)
            {
                return;
            }

            if (isTelegraphing)
            {
                telegraphTimer -= dt;
                if (spriteRenderer != null && hitFlashTimer <= 0f)
                {
                    spriteRenderer.color = TelegraphTintColor;
                }

                if (telegraphTimer <= 0f)
                {
                    isTelegraphing = false;
                    if (hitFlashTimer <= 0f)
                    {
                        RestoreVisualColor();
                    }
                    ExecuteSpecialAttack(pos, playerPos, chaseDir);
                    attackCooldownTimer = Mathf.Max(0.8f, data.attackCooldown);
                }
                return;
            }

            attackCooldownTimer -= dt;
            if (attackCooldownTimer > 0f)
            {
                return;
            }

            float triggerRange = data.preferredRange > 0.5f ? data.preferredRange + 2.5f : 9.5f;
            if (sqrDistToPlayer > triggerRange * triggerRange)
            {
                return;
            }

            isTelegraphing = true;
            telegraphTimer = Mathf.Max(0.2f, data.telegraphDuration);
            dashDirection = chaseDir.sqrMagnitude > 0.0001f ? chaseDir : Vector2.right;

            if (data.attackKind == EnemyAttackKind.ChargeDash)
            {
                // Visual ground-line cue along locked telegraph direction so player can sidestep cleanly
                GameEvents.RaiseBurstVfxRequested(pos + dashDirection * 1.4f, TelegraphTintColor, 4, 0.75f);
            }
        }

        private void ExecuteSpecialAttack(Vector2 pos, Vector2 playerPos, Vector2 chaseDir)
        {
            if (poolManager == null && GameServices.CombatWorld is PoolManager pm)
            {
                poolManager = pm;
            }

            float scaledProjDmg = Mathf.Max(1f, (data.projectileDamage > 0f ? data.projectileDamage : data.contactDamage) * damageScale);
            float projSpeed = data.projectileSpeed > 0.5f ? data.projectileSpeed : 6.5f;

            switch (data.attackKind)
            {
                case EnemyAttackKind.RangedShot:
                    poolManager?.SpawnEnemyProjectile(
                        pos,
                        chaseDir,
                        projSpeed,
                        scaledProjDmg,
                        3.5f,
                        data.projectileSprite,
                        data.projectileTint,
                        spin: data.archetype == EnemyArchetype.GoblinSlinger,
                        scale: 0.68f);
                    break;

                case EnemyAttackKind.ArcaneSpread:
                {
                    float baseAngle = Mathf.Atan2(chaseDir.y, chaseDir.x);
                    const float spreadRad = 18f * Mathf.Deg2Rad;
                    for (int k = -1; k <= 1; k++)
                    {
                        float ang = baseAngle + k * spreadRad;
                        Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        poolManager?.SpawnEnemyProjectile(
                            pos,
                            dir,
                            projSpeed,
                            scaledProjDmg,
                            3.6f,
                            data.projectileSprite,
                            data.projectileTint,
                            spin: true,
                            scale: 0.65f);
                    }
                    break;
                }

                case EnemyAttackKind.PoisonSpore:
                {
                    Vector2 targetPos = playerPos + new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(-0.5f, 0.5f));
                    poolManager?.SpawnEnemyHazardZone(
                        targetPos,
                        scaledProjDmg * 0.75f,
                        data.hazardRadius > 0.4f ? data.hazardRadius : 1.65f,
                        data.hazardDuration > 0.8f ? data.hazardDuration : 4.0f,
                        data.projectileSprite,
                        data.projectileTint);
                    GameEvents.RaiseBurstVfxRequested(targetPos, new Color(0.45f, 1f, 0.35f, 1f), 6, 0.9f);
                    break;
                }

                case EnemyAttackKind.ChargeDash:
                    if (dashDirection.sqrMagnitude <= 0.0001f)
                    {
                        dashDirection = chaseDir.sqrMagnitude > 0.0001f ? chaseDir : Vector2.right;
                    }
                    dashTimer = 0.48f;
                    GameEvents.RaiseBurstVfxRequested(pos, new Color(1f, 0.45f, 0.2f, 1f), 8, 1.1f);
                    break;

                case EnemyAttackKind.BossBulletRing:
                {
                    const int ringCount = 8;
                    float step = (Mathf.PI * 2f) / ringCount;
                    float offset = UnityEngine.Random.Range(0f, step);
                    for (int i = 0; i < ringCount; i++)
                    {
                        float ang = offset + i * step;
                        Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        poolManager?.SpawnEnemyProjectile(
                            pos,
                            dir,
                            projSpeed,
                            scaledProjDmg,
                            4.2f,
                            data.projectileSprite,
                            data.projectileTint,
                            spin: true,
                            scale: 0.78f);
                    }
                    GameEvents.RaiseCameraShakeRequested(0.22f, 0.18f);
                    break;
                }
            }
        }

        /// <summary>
        /// Called by faster Swarm/Warrior enemies positioned behind a slow Tank to physically shove
        /// the Tank rapidly toward the player (up to ~3.2x Tank base speed / ~4.2 u/s). Zero-GC.
        /// </summary>
        public void ApplyRearPushBoost(Vector2 pushDir, float boostSpeed)
        {
            if (!isAlive || !IsTankClass || boostSpeed <= 0f || pushDir.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            Vector2 normDir = pushDir.normalized;
            rearPushPressure = Mathf.Min(rearPushPressure + 1f, 3.5f);
            float crowdBonus = 1f + Mathf.Clamp01((rearPushPressure - 1f) / 2.5f) * 0.35f;

            float maxPushedSpeed = Mathf.Max(baseMoveSpeed * TankMaxPushSpeedMultiplier, TankMaxPushSpeedFloor);
            float targetSpeed = Mathf.Min(boostSpeed * crowdBonus, maxPushedSpeed);
            float ownSpeed = baseMoveSpeed * slowMultiplier;
            float extraSpeed = Mathf.Max(0f, targetSpeed - ownSpeed);

            Vector2 desiredExtraVel = normDir * extraSpeed;
            if (desiredExtraVel.sqrMagnitude >= rearPushVelocity.sqrMagnitude)
            {
                rearPushVelocity = Vector2.Lerp(rearPushVelocity, desiredExtraVel, 0.65f);
            }
            else
            {
                rearPushVelocity = Vector2.Lerp(rearPushVelocity, normDir * rearPushVelocity.magnitude, 0.25f);
            }

            rearPushTimer = Mathf.Max(rearPushTimer, RearPushHoldDuration);
        }

        private void ComputeNeighborSeparation(Vector2 pos, Vector2 chaseDir)
        {
            float visualScale = data.visualScale > 0f ? data.visualScale : 1f;
            float separationRadius = Mathf.Max(0.48f, (data.colliderRadius > 0f ? data.colliderRadius : 0.42f) * visualScale * 1.45f);
            float separationRadiusSqr = separationRadius * separationRadius;

            bool isFastPusher = !IsBoss && (data.enemyClass == EnemyClass.Swarm || data.enemyClass == EnemyClass.Warrior);
            float queryRadius = isFastPusher ? Mathf.Max(separationRadius, RearPushDetectRadius) : separationRadius;

            int hitCount = Physics2D.OverlapCircle(pos, queryRadius, enemyContactFilter, separationBuffer);
            Vector2 push = Vector2.zero;
            int neighborCount = 0;

            bool hasChaseDir = chaseDir.sqrMagnitude > 0.0001f;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D other = separationBuffer[i];
                separationBuffer[i] = null;

                if (other == null || other == circleCollider)
                {
                    continue;
                }

                Vector2 toNeighbor = (Vector2)other.transform.position - pos;
                float sqrMag = toNeighbor.sqrMagnitude;
                bool pushingThisTank = false;

                if (isFastPusher && hasChaseDir && sqrMag > 0.0001f && sqrMag <= RearPushDetectRadiusSqr)
                {
                    if (other.TryGetComponent(out EnemyController neighbor)
                        && neighbor.isAlive
                        && neighbor.IsTankClass
                        && baseMoveSpeed > neighbor.baseMoveSpeed + 0.15f)
                    {
                        float distToTank = Mathf.Sqrt(sqrMag);
                        Vector2 toTankDir = toNeighbor / distToTank;
                        float alignment = Vector2.Dot(toTankDir, chaseDir);
                        if (alignment > RearPushMinDot)
                        {
                            Vector2 pushDir = (chaseDir * 0.7f + toTankDir * 0.3f).normalized;
                            float proximity = 1f - Mathf.Clamp01((distToTank - 0.85f) / (RearPushDetectRadius - 0.85f));
                            float pusherSpeed = baseMoveSpeed * slowMultiplier;
                            float boostSpeed = Mathf.Max(pusherSpeed * 0.95f, neighbor.baseMoveSpeed * 2.35f) * (0.78f + 0.22f * proximity);
                            neighbor.ApplyRearPushBoost(pushDir, boostSpeed);
                            pushingThisTank = true;
                        }
                    }
                }

                if (sqrMag > 0.0001f && sqrMag < separationRadiusSqr)
                {
                    float dist = Mathf.Sqrt(sqrMag);
                    float weight = (separationRadius - dist) / separationRadius;
                    if (pushingThisTank)
                    {
                        // Keep fast pushers tucked closely behind the Tank rather than bouncing backward
                        if (dist < separationRadius * 0.55f)
                        {
                            push += (-toNeighbor / dist) * (weight * 0.35f);
                            neighborCount++;
                        }
                    }
                    else
                    {
                        push += (-toNeighbor / dist) * weight;
                        neighborCount++;
                    }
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

            GameEvents.RaiseDamageDealtToEnemy(amount, isCrit);
            GameEvents.RaiseDamageSourceDealt(DamageAttribution.CurrentSourceOrDefault, amount, isCrit);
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
            float kbScale = 1f - effectiveKnockbackResistance;
            if (kbScale > 0f && knockbackImpulse.sqrMagnitude > 0.0001f)
            {
                knockbackVelocity += knockbackImpulse * kbScale;
                if (knockbackVelocity.sqrMagnitude > maxKnockbackSpeed * maxKnockbackSpeed)
                {
                    knockbackVelocity = knockbackVelocity.normalized * maxKnockbackSpeed;
                }
            }

            if (IsBoss)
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

            float kbScale = 1f - effectiveKnockbackResistance;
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
            if (hitFlashTimer <= 0f && !isTelegraphing && spriteRenderer != null)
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

            if (isTelegraphing)
            {
                spriteRenderer.color = TelegraphTintColor;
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
            bool isBoss = IsBoss;
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.EnemyDeath);
            GameEvents.RaiseBurstVfxRequested(deathPos, baseTint, isBoss ? 14 : 5, isBoss ? 1.8f : 0.9f);
            if (isBoss)
            {
                GameEvents.RaiseHitstopRequested(0.045f);
            }

            ICombatWorld world = poolManager != null ? (ICombatWorld)poolManager : GameServices.CombatWorld;

            if (world != null && data != null)
            {
                world.SpawnXPGem(deathPos, data.xpTier, data.xpValue);

                bool isEliteOrBoss = isBoss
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

                string safeBossName = string.IsNullOrEmpty(data.displayName) ? "Boss" : data.displayName;
                world.RegisterKill(isBoss, safeBossName);
            }
            else if (world != null && isBoss)
            {
                world.RegisterKill(true, "Boss");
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
