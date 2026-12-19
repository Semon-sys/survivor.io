using UnityEngine;
using SurvivorIO.Core;
using SurvivorIO.Enemies;
using SurvivorIO.Pooling;

namespace SurvivorIO.Player
{
    /// <summary>
    /// Core Survivor player controller handling 2D movement, boss arena clamping,
    /// i-frame damage & knockback, passive HP regen, XP/leveling, magnet pickup sweep,
    /// and world-space mini HP bar updates. Zero GC allocations in runtime loops.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class PlayerController : MonoBehaviour, IDamageable, IPlayerContext
    {
        private const int PickupBufferSize = 64;
        private const int ShieldKnockbackBufferSize = 64;
        private const int MaxShieldCharges = 3;
        private const float LowHpThresholdRatio = 0.25f;
        private const float ReviveInvulnerabilityDuration = 3.0f;
        private static readonly Color OverdriveTintColor = new Color(1f, 0.85f, 0.3f, 1f);
        private static readonly Color HurtScreenFlashColor = new Color(0.95f, 0.12f, 0.12f, 0.28f);
        private static readonly Color ReviveFlashColor = new Color(1f, 0.92f, 0.55f, 0.38f);

        [Header("Base Stats")]
        [SerializeField] private float baseMaxHp = 100f;
        [SerializeField] private float baseMoveSpeed = 5.2f;
        [SerializeField] private float baseMagnetRadius = 2.4f;

        [Header("Combat & Feel")]
        [SerializeField] private float invulnerabilityDuration = 0.45f;
        [SerializeField] private float hitFlashDuration = 0.12f;
        [SerializeField] private Color damageFlashColor = new Color(1f, 0.25f, 0.25f, 1f);
        [SerializeField] private float knockbackDecay = 18f;
        [SerializeField] private float maxKnockbackSpeed = 12f;
        [SerializeField] private float regenEventThreshold = 1f;

        [Header("Magnet Sweep")]
        [SerializeField, Min(1)] private int magnetSweepIntervalFrames = 3;

        [Header("Visual References")]
        [SerializeField] private SpriteRenderer bodySpriteRenderer;
        [SerializeField] private bool flipSpriteOnHorizontalMove = true;
        [SerializeField] private Transform directionalIndicator;
        [SerializeField] private float indicatorTurnSpeed = 720f;
        [SerializeField] private float indicatorAngleOffset;
        [SerializeField] private Transform hpFillBar;
        [SerializeField] private GameObject shieldVisualRoot;

        [Header("Buffs & Shield Tuning")]
        [SerializeField] private float shieldBreakInvulnerabilityDuration = 0.5f;
        [SerializeField] private float shieldKnockbackRadius = 4.0f;
        [SerializeField] private float shieldKnockbackForce = 12.0f;

        private Transform cachedTransform;
        private Rigidbody2D rb;
        private CircleCollider2D bodyCollider;

        private PlayerStatModifiers statModifiers = PlayerStatModifiers.Default;
        private PlayerStatModifiers effectiveStatModifiers = PlayerStatModifiers.Default;
        private float maxHp;
        private float currentHp;
        private bool isAlive = true;
        private bool isLowHpState;
        private bool hasUsedRevive;
        private bool isAwaitingRevive;

        private float overdriveTimer;
        private float overdrivePulsePhase;
        private int lastReportedOverdriveSecond = -1;
        private int shieldCharges;

        private int currentLevel = 1;
        private int currentXp;
        private int xpToNext;
        private float xpFractionCarry;

        private Vector2 facingDirection = Vector2.right;
        private Vector2 knockbackVelocity;

        private float invulnerabilityTimer;
        private float hitFlashTimer;
        private Color baseSpriteColor = Color.white;

        private float currentSlowMultiplier = 1f;
        private float slowTimer;
        private float regenAccumulator;

        private bool bossArenaActive;
        private Vector2 bossArenaCenter;
        private Vector2 bossArenaHalfExtents;

        private int magnetFrameCounter;
        private ContactFilter2D pickupFilter;
        private ContactFilter2D enemyFilter;
        private readonly Collider2D[] pickupResultsBuffer = new Collider2D[PickupBufferSize];
        private readonly Collider2D[] shieldKnockbackBuffer = new Collider2D[ShieldKnockbackBufferSize];

        private Vector3 hpBarBaseScale = Vector3.one;
        private bool hasCachedHpBarScale;

        // IDamageable
        public bool IsAlive => isAlive;
        public bool IsBoss => false;
        public Transform TargetTransform => cachedTransform;
        public Vector2 WorldPosition => rb != null ? rb.position : (Vector2)cachedTransform.position;

        // IPlayerContext
        public Transform PlayerTransform => cachedTransform;
        public Vector2 Position => rb != null ? rb.position : (Vector2)cachedTransform.position;
        public Vector2 FacingDirection => facingDirection;
        public float CurrentHp => currentHp;
        public float MaxHp => maxHp;
        public int CurrentLevel => currentLevel;
        public float MagnetRadius => Mathf.Max(0.25f, baseMagnetRadius + effectiveStatModifiers.magnetRadiusBonus);
        public PlayerStatModifiers StatModifiers => effectiveStatModifiers;

        // Read-only helpers for HUD/tests
        public int CurrentXp => currentXp;
        public int XpToNextLevel => xpToNext;
        public bool IsBossArenaActive => bossArenaActive;
        public int ShieldCharges => shieldCharges;
        public bool IsOverdriveActive => overdriveTimer > 0f;
        public float OverdriveRemaining => overdriveTimer;
        public bool HasUsedRevive => hasUsedRevive;
        public bool IsAwaitingRevive => isAwaitingRevive;
        public bool IsLowHp => isLowHpState;

        private void Awake()
        {
            cachedTransform = transform;
            rb = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<CircleCollider2D>();

            if (rb != null)
            {
                rb.gravityScale = 0f;
                rb.constraints |= RigidbodyConstraints2D.FreezeRotation;
            }

            if (bodySpriteRenderer == null)
            {
                bodySpriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (bodySpriteRenderer != null)
            {
                baseSpriteColor = bodySpriteRenderer.color;
            }

            CacheHpBarScale();

            statModifiers = PlayerStatModifiers.Default;
            overdriveTimer = 0f;
            overdrivePulsePhase = 0f;
            lastReportedOverdriveSecond = -1;
            shieldCharges = 0;
            RebuildEffectiveStatModifiers();
            UpdateShieldVisual();

            maxHp = ComputeMaxHp();
            currentHp = maxHp;
            isAlive = true;
            isLowHpState = false;
            hasUsedRevive = false;
            isAwaitingRevive = false;

            currentLevel = 1;
            currentXp = 0;
            xpFractionCarry = 0f;
            xpToNext = ComputeXpToNext(currentLevel);

            pickupFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = GameLayers.PickupMask,
                useTriggers = true
            };

            enemyFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = GameLayers.EnemyMask,
                useTriggers = true
            };

            GameServices.Player = this;
        }

        private void Start()
        {
            UpdateWorldHpBar();
            UpdateShieldVisual();
            UpdateLowHpState();
            GameEvents.RaisePlayerHPChanged(currentHp, maxHp);
            GameEvents.RaisePlayerXPChanged(currentXp, xpToNext, currentLevel);
            GameEvents.RaiseBuffStateChanged(overdriveTimer > 0f, overdriveTimer, shieldCharges);
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(GameServices.Player, this))
            {
                GameServices.Player = null;
            }
        }

        private void Update()
        {
            if (!isAlive)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (invulnerabilityTimer > 0f)
            {
                invulnerabilityTimer -= dt;
                if (invulnerabilityTimer < 0f)
                {
                    invulnerabilityTimer = 0f;
                }
            }

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer -= dt;
                if (hitFlashTimer <= 0f)
                {
                    hitFlashTimer = 0f;
                    if (bodySpriteRenderer != null && overdriveTimer <= 0f)
                    {
                        bodySpriteRenderer.color = baseSpriteColor;
                    }
                }
            }

            TickOverdrive(dt);
            UpdateDirectionalIndicator(dt);
            TickPassiveRegen(dt);
        }

        private void FixedUpdate()
        {
            if (rb == null)
            {
                return;
            }

            if (!isAlive)
            {
                rb.linearVelocity = Vector2.zero;
                return;
            }

            float fdt = Time.fixedDeltaTime;

            if (slowTimer > 0f)
            {
                slowTimer -= fdt;
                if (slowTimer <= 0f)
                {
                    slowTimer = 0f;
                    currentSlowMultiplier = 1f;
                }
            }

            IInputProvider inputProvider = GameServices.InputProvider;
            Vector2 moveInput = inputProvider != null ? inputProvider.MoveInput : Vector2.zero;

            if (moveInput.sqrMagnitude > 0.0004f)
            {
                facingDirection = moveInput.normalized;
                if (flipSpriteOnHorizontalMove && bodySpriteRenderer != null && Mathf.Abs(facingDirection.x) > 0.05f)
                {
                    bodySpriteRenderer.flipX = facingDirection.x < 0f;
                }
            }

            if (knockbackVelocity.sqrMagnitude > 0.0001f)
            {
                knockbackVelocity = Vector2.MoveTowards(knockbackVelocity, Vector2.zero, knockbackDecay * fdt);
            }
            else
            {
                knockbackVelocity = Vector2.zero;
            }

            float effectiveSpeed = baseMoveSpeed * Mathf.Max(0.1f, effectiveStatModifiers.moveSpeedMultiplier) * currentSlowMultiplier;
            Vector2 velocity = moveInput * effectiveSpeed + knockbackVelocity;

            if (bossArenaActive)
            {
                velocity = ApplyBossArenaClamp(velocity, fdt);
            }

            rb.linearVelocity = velocity;

            magnetFrameCounter++;
            if (magnetFrameCounter >= magnetSweepIntervalFrames)
            {
                magnetFrameCounter = 0;
                PerformMagnetSweep();
            }
        }

        public void TakeDamage(float amount, Vector2 knockbackImpulse, bool isCrit = false)
        {
            if (!isAlive || amount <= 0f || invulnerabilityTimer > 0f)
            {
                return;
            }

            if (shieldCharges > 0)
            {
                shieldCharges--;
                UpdateShieldVisual();
                invulnerabilityTimer = shieldBreakInvulnerabilityDuration;

                TriggerShieldKnockbackBurst();

                GameEvents.RaiseCombatSfxRequested(CombatSfxId.ShieldBreak);
                GameEvents.RaiseCameraShakeRequested(0.25f, 0.2f);
                GameEvents.RaiseBurstVfxRequested(WorldPosition, Color.cyan, 10, 1.3f);
                GameEvents.RaiseBuffStateChanged(overdriveTimer > 0f, overdriveTimer, shieldCharges);
                return;
            }

            invulnerabilityTimer = invulnerabilityDuration;

            if (knockbackImpulse.sqrMagnitude > 0.0001f)
            {
                knockbackVelocity += knockbackImpulse;
                float maxKbSq = maxKnockbackSpeed * maxKnockbackSpeed;
                if (knockbackVelocity.sqrMagnitude > maxKbSq)
                {
                    knockbackVelocity = knockbackVelocity.normalized * maxKnockbackSpeed;
                }
            }

            if (bodySpriteRenderer != null)
            {
                bodySpriteRenderer.color = damageFlashColor;
                hitFlashTimer = hitFlashDuration;
            }

            currentHp = Mathf.Max(0f, currentHp - amount);
            UpdateWorldHpBar();
            GameEvents.RaisePlayerHPChanged(currentHp, maxHp);

            // Player hurt juice (SFX, subtle camera shake, brief red screen flash, burst VFX)
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.EnemyHit);
            GameEvents.RaiseCameraShakeRequested(0.18f, 0.14f);
            GameEvents.RaiseScreenFlashRequested(HurtScreenFlashColor, 0.16f);
            GameEvents.RaiseBurstVfxRequested(WorldPosition, damageFlashColor, 5, 0.85f);

            int displayDamage = -Mathf.Max(1, Mathf.RoundToInt(amount));
            Vector2 popupPos = WorldPosition + new Vector2(0f, 0.55f);
            ICombatWorld combatWorld = GameServices.CombatWorld;
            if (combatWorld != null)
            {
                combatWorld.SpawnDamageNumber(popupPos, displayDamage, isCrit, false);
            }
            else if (GameServices.DamageNumbers != null)
            {
                GameServices.DamageNumbers.SpawnDamageNumber(popupPos, displayDamage, isCrit, false);
            }

            if (currentHp <= 0f)
            {
                if (!hasUsedRevive && GameEvents.HasRevivePromptListeners)
                {
                    TriggerRevivePrompt();
                }
                else
                {
                    HandleDeath();
                }
            }
            else
            {
                UpdateLowHpState();
            }
        }

        public void ApplySlow(float slowMultiplier, float duration)
        {
            if (!isAlive || duration <= 0f)
            {
                return;
            }

            float clamped = Mathf.Clamp(slowMultiplier, 0.15f, 1f);
            if (clamped < currentSlowMultiplier || slowTimer <= 0f)
            {
                currentSlowMultiplier = clamped;
            }

            if (duration > slowTimer)
            {
                slowTimer = duration;
            }
        }

        public void Heal(float amount)
        {
            if (!isAlive || amount <= 0f || currentHp >= maxHp)
            {
                return;
            }

            currentHp = Mathf.Min(maxHp, currentHp + amount);
            UpdateWorldHpBar();
            UpdateLowHpState();
            GameEvents.RaisePlayerHPChanged(currentHp, maxHp);
        }

        public void AddExperience(int rawAmount)
        {
            if (!isAlive || rawAmount <= 0)
            {
                return;
            }

            float scaled = rawAmount * Mathf.Max(0.1f, statModifiers.xpGainMultiplier) + xpFractionCarry;
            int gained = Mathf.FloorToInt(scaled);
            if (gained < 1)
            {
                gained = 1;
                xpFractionCarry = 0f;
            }
            else
            {
                xpFractionCarry = scaled - gained;
            }

            currentXp += gained;
            bool leveledUp = false;

            while (currentXp >= xpToNext)
            {
                currentXp -= xpToNext;
                currentLevel++;
                xpToNext = ComputeXpToNext(currentLevel);
                leveledUp = true;

                GameEvents.RaisePlayerXPChanged(currentXp, xpToNext, currentLevel);
                GameEvents.RaisePlayerLevelUp(currentLevel);
            }

            if (!leveledUp)
            {
                GameEvents.RaisePlayerXPChanged(currentXp, xpToNext, currentLevel);
            }
        }

        public void ApplyStatModifiers(in PlayerStatModifiers modifiers)
        {
            float oldMaxHp = maxHp;
            statModifiers = modifiers;
            RebuildEffectiveStatModifiers();

            maxHp = ComputeMaxHp();
            if (isAlive && maxHp > oldMaxHp)
            {
                currentHp += maxHp - oldMaxHp;
            }

            currentHp = Mathf.Clamp(currentHp, 0f, maxHp);

            if (!Mathf.Approximately(maxHp, oldMaxHp))
            {
                UpdateWorldHpBar();
                UpdateLowHpState();
                GameEvents.RaisePlayerHPChanged(currentHp, maxHp);
            }
        }

        public void ActivateOverdrive(float durationSeconds = 8f)
        {
            if (!isAlive || durationSeconds <= 0f)
            {
                return;
            }

            overdriveTimer = Mathf.Max(overdriveTimer, durationSeconds);
            RebuildEffectiveStatModifiers();
            lastReportedOverdriveSecond = Mathf.CeilToInt(overdriveTimer);
            GameEvents.RaiseBuffStateChanged(true, overdriveTimer, shieldCharges);
        }

        public void AddShieldCharges(int charges = 2)
        {
            if (!isAlive || charges <= 0)
            {
                return;
            }

            shieldCharges = Mathf.Clamp(shieldCharges + charges, 0, MaxShieldCharges);
            UpdateShieldVisual();
            GameEvents.RaiseBuffStateChanged(overdriveTimer > 0f, overdriveTimer, shieldCharges);
        }

        public void SetupShieldVisual(GameObject visual)
        {
            shieldVisualRoot = visual;
            UpdateShieldVisual();
        }

        public void SetHeroSprite(Sprite heroSprite)
        {
            if (heroSprite == null)
            {
                return;
            }

            if (bodySpriteRenderer == null)
            {
                bodySpriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (bodySpriteRenderer != null)
            {
                bodySpriteRenderer.sprite = heroSprite;
            }
        }

        public void SetBossArenaBounds(bool active, Vector2 center, Vector2 halfExtents)
        {
            bossArenaActive = active;
            bossArenaCenter = center;
            bossArenaHalfExtents = new Vector2(Mathf.Max(1f, halfExtents.x), Mathf.Max(1f, halfExtents.y));
        }

        /// <summary>
        /// Programmatic wiring helper for scene assembly tools.
        /// </summary>
        public void SetupReferences(
            SpriteRenderer spriteRenderer,
            Transform indicator = null,
            Transform worldHpFillBar = null,
            float maxHealth = 100f,
            float moveSpeed = 5.2f,
            float magnetRadius = 2.4f)
        {
            bodySpriteRenderer = spriteRenderer;
            if (bodySpriteRenderer != null)
            {
                baseSpriteColor = bodySpriteRenderer.color;
            }

            directionalIndicator = indicator;
            hpFillBar = worldHpFillBar;
            hasCachedHpBarScale = false;
            CacheHpBarScale();

            baseMaxHp = Mathf.Max(1f, maxHealth);
            baseMoveSpeed = Mathf.Max(0.5f, moveSpeed);
            baseMagnetRadius = Mathf.Max(0.25f, magnetRadius);

            maxHp = ComputeMaxHp();
            currentHp = Mathf.Clamp(currentHp <= 0f && isAlive ? maxHp : currentHp, 0f, maxHp);
            UpdateWorldHpBar();
        }

        private float ComputeMaxHp()
        {
            return Mathf.Max(1f, (baseMaxHp + statModifiers.maxHpBonus) * (1f + Mathf.Max(-0.8f, statModifiers.maxHpPercentBonus)));
        }

        private void RebuildEffectiveStatModifiers()
        {
            effectiveStatModifiers = statModifiers;
            if (overdriveTimer > 0f)
            {
                float baseCooldownMult = effectiveStatModifiers.cooldownMultiplier > 0f
                    ? effectiveStatModifiers.cooldownMultiplier
                    : 1f;
                float baseMoveMult = effectiveStatModifiers.moveSpeedMultiplier > 0f
                    ? effectiveStatModifiers.moveSpeedMultiplier
                    : 1f;

                effectiveStatModifiers.cooldownMultiplier = Mathf.Clamp(baseCooldownMult * 0.65f, 0.2f, 5f);
                effectiveStatModifiers.moveSpeedMultiplier = Mathf.Clamp(baseMoveMult * 1.35f, 0.25f, 3.5f);
            }
        }

        private void TickOverdrive(float dt)
        {
            if (overdriveTimer <= 0f)
            {
                return;
            }

            overdriveTimer -= dt;
            if (overdriveTimer <= 0f)
            {
                overdriveTimer = 0f;
                overdrivePulsePhase = 0f;
                lastReportedOverdriveSecond = -1;
                RebuildEffectiveStatModifiers();

                if (hitFlashTimer <= 0f && bodySpriteRenderer != null)
                {
                    bodySpriteRenderer.color = baseSpriteColor;
                }

                GameEvents.RaiseBuffStateChanged(false, 0f, shieldCharges);
                return;
            }

            if (hitFlashTimer <= 0f && bodySpriteRenderer != null)
            {
                overdrivePulsePhase += dt * 10f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(overdrivePulsePhase);
                bodySpriteRenderer.color = Color.Lerp(baseSpriteColor, OverdriveTintColor, 0.25f + 0.35f * pulse);
            }

            int currentCeilSecond = Mathf.CeilToInt(overdriveTimer);
            if (currentCeilSecond != lastReportedOverdriveSecond)
            {
                lastReportedOverdriveSecond = currentCeilSecond;
                GameEvents.RaiseBuffStateChanged(true, overdriveTimer, shieldCharges);
            }
        }

        private void UpdateShieldVisual()
        {
            if (shieldVisualRoot != null)
            {
                shieldVisualRoot.SetActive(isAlive && shieldCharges > 0);
            }
        }

        private void TriggerShieldKnockbackBurst(float radiusMultiplier = 1f, float forceMultiplier = 1f)
        {
            Vector2 playerPos = WorldPosition;
            float radius = shieldKnockbackRadius * Mathf.Max(0.25f, radiusMultiplier);
            float force = shieldKnockbackForce * Mathf.Max(0.25f, forceMultiplier);
            int count = Physics2D.OverlapCircle(playerPos, radius, enemyFilter, shieldKnockbackBuffer);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = shieldKnockbackBuffer[i];
                shieldKnockbackBuffer[i] = null;

                if (col == null)
                {
                    continue;
                }

                if (col.TryGetComponent<EnemyController>(out EnemyController enemy) && enemy.IsAlive)
                {
                    Vector2 delta = enemy.WorldPosition - playerPos;
                    Vector2 pushDir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.right;
                    enemy.ApplyKnockback(pushDir * force);
                }
            }
        }

        public static int ComputeXpToNext(int level)
        {
            int n = Mathf.Max(0, level - 1);
            return 10 + n * 8 + n * n * 3;
        }

        private void UpdateDirectionalIndicator(float dt)
        {
            if (directionalIndicator == null)
            {
                return;
            }

            float targetAngle = Mathf.Atan2(facingDirection.y, facingDirection.x) * Mathf.Rad2Deg + indicatorAngleOffset;
            Quaternion targetRotation = Quaternion.Euler(0f, 0f, targetAngle);
            directionalIndicator.rotation = Quaternion.RotateTowards(
                directionalIndicator.rotation,
                targetRotation,
                indicatorTurnSpeed * dt);
        }

        private void TickPassiveRegen(float dt)
        {
            float regenRate = statModifiers.hpRegenPerSecond;
            if (regenRate <= 0f || currentHp >= maxHp)
            {
                regenAccumulator = 0f;
                return;
            }

            regenAccumulator += regenRate * dt;
            float threshold = Mathf.Max(0.25f, regenEventThreshold);

            if (regenAccumulator >= threshold)
            {
                float healChunk = Mathf.Floor(regenAccumulator);
                if (healChunk < threshold)
                {
                    healChunk = regenAccumulator;
                }

                regenAccumulator -= healChunk;
                Heal(healChunk);
            }
            else if (currentHp + regenAccumulator >= maxHp)
            {
                float missing = maxHp - currentHp;
                regenAccumulator = 0f;
                Heal(missing);
            }
        }

        private Vector2 ApplyBossArenaClamp(Vector2 velocity, float fdt)
        {
            float scale = Mathf.Max(cachedTransform.lossyScale.x, cachedTransform.lossyScale.y);
            float padding = bodyCollider != null ? bodyCollider.radius * scale : 0.35f;

            float clampedHalfX = Mathf.Max(0.5f, bossArenaHalfExtents.x - padding);
            float clampedHalfY = Mathf.Max(0.5f, bossArenaHalfExtents.y - padding);

            float minX = bossArenaCenter.x - clampedHalfX;
            float maxX = bossArenaCenter.x + clampedHalfX;
            float minY = bossArenaCenter.y - clampedHalfY;
            float maxY = bossArenaCenter.y + clampedHalfY;

            Vector2 pos = rb.position;
            bool positionCorrected = false;

            if (pos.x < minX) { pos.x = minX; positionCorrected = true; }
            else if (pos.x > maxX) { pos.x = maxX; positionCorrected = true; }

            if (pos.y < minY) { pos.y = minY; positionCorrected = true; }
            else if (pos.y > maxY) { pos.y = maxY; positionCorrected = true; }

            if (positionCorrected)
            {
                rb.position = pos;
            }

            Vector2 predicted = pos + velocity * fdt;
            if ((predicted.x < minX && velocity.x < 0f) || (predicted.x > maxX && velocity.x > 0f))
            {
                velocity.x = 0f;
            }

            if ((predicted.y < minY && velocity.y < 0f) || (predicted.y > maxY && velocity.y > 0f))
            {
                velocity.y = 0f;
            }

            return velocity;
        }

        private void PerformMagnetSweep()
        {
            int count = Physics2D.OverlapCircle(rb.position, MagnetRadius, pickupFilter, pickupResultsBuffer);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = pickupResultsBuffer[i];
                pickupResultsBuffer[i] = null;

                if (col != null && col.TryGetComponent<IMagnetizable>(out IMagnetizable magnetizable) && !magnetizable.IsMagnetized)
                {
                    magnetizable.BeginMagnetPull(cachedTransform);
                }
            }
        }

        public void TriggerRevivePrompt()
        {
            if (hasUsedRevive || isAwaitingRevive)
            {
                HandleDeath();
                return;
            }

            isAlive = false;
            isAwaitingRevive = true;
            knockbackVelocity = Vector2.zero;
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
            }

            if (isLowHpState)
            {
                isLowHpState = false;
                GameEvents.RaiseLowHpStateChanged(false);
            }

            GameEvents.RaiseRevivePromptRequested();
        }

        public void DeclineRevive()
        {
            if (!isAwaitingRevive)
            {
                return;
            }

            isAwaitingRevive = false;
            HandleDeath();
        }

        public void RevivePlayer()
        {
            if (hasUsedRevive)
            {
                return;
            }

            hasUsedRevive = true;
            isAwaitingRevive = false;
            isAlive = true;
            currentHp = maxHp;
            invulnerabilityTimer = ReviveInvulnerabilityDuration;
            hitFlashTimer = 0f;
            slowTimer = 0f;
            currentSlowMultiplier = 1f;
            knockbackVelocity = Vector2.zero;

            if (bodySpriteRenderer != null)
            {
                bodySpriteRenderer.color = baseSpriteColor;
            }

            UpdateWorldHpBar();
            UpdateShieldVisual();
            UpdateLowHpState();

            // Shockwave knockback + clear nearby enemy bullets/puddles for a clean second chance
            TriggerShieldKnockbackBurst(1.65f, 1.45f);
            if (GameServices.CombatWorld is PoolManager pm)
            {
                pm.ClearEnemyAttacksNear(WorldPosition, shieldKnockbackRadius * 1.8f);
            }

            GameEvents.RaisePlayerHPChanged(currentHp, maxHp);
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.LevelUp);
            GameEvents.RaiseScreenFlashRequested(ReviveFlashColor, 0.30f);
            GameEvents.RaiseCameraShakeRequested(0.35f, 0.25f);
            GameEvents.RaiseBurstVfxRequested(WorldPosition, new Color(1f, 0.9f, 0.4f, 1f), 16, 1.8f);
            GameEvents.RaiseHitstopRequested(0.04f);
            GameEvents.RaisePlayerRevived();
        }

        private void UpdateLowHpState()
        {
            bool shouldBeLow = isAlive && maxHp > 0f && (currentHp / maxHp) < LowHpThresholdRatio;
            if (shouldBeLow != isLowHpState)
            {
                isLowHpState = shouldBeLow;
                GameEvents.RaiseLowHpStateChanged(isLowHpState);
            }
        }

        private void HandleDeath()
        {
            isAlive = false;
            isAwaitingRevive = false;
            overdriveTimer = 0f;
            lastReportedOverdriveSecond = -1;
            shieldCharges = 0;
            RebuildEffectiveStatModifiers();
            UpdateShieldVisual();
            knockbackVelocity = Vector2.zero;
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
            }

            if (bodySpriteRenderer != null)
            {
                bodySpriteRenderer.color = baseSpriteColor;
            }

            if (isLowHpState)
            {
                isLowHpState = false;
                GameEvents.RaiseLowHpStateChanged(false);
            }

            GameEvents.RaiseBuffStateChanged(false, 0f, 0);
            GameEvents.RaisePlayerDied();
        }

        private void CacheHpBarScale()
        {
            if (hpFillBar == null || hasCachedHpBarScale)
            {
                return;
            }

            Vector3 scale = hpFillBar.localScale;
            hpBarBaseScale = scale.x > 0.0001f ? scale : Vector3.one;
            hasCachedHpBarScale = true;
        }

        private void UpdateWorldHpBar()
        {
            if (hpFillBar == null)
            {
                return;
            }

            if (!hasCachedHpBarScale)
            {
                CacheHpBarScale();
            }

            float ratio = maxHp > 0f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            hpFillBar.localScale = new Vector3(hpBarBaseScale.x * ratio, hpBarBaseScale.y, hpBarBaseScale.z);
        }
    }
}
