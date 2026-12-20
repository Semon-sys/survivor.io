using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class BoomerangProjectile : MonoBehaviour, IPoolable
    {
        private const int HitHistoryCapacity = 64;
        private const int MaxSimultaneousBoomerangs = 6;
        private const float MaxBoomerangScale = 1.65f;
        private const float MaxBoomerangSpeed = 18.0f;
        private const float MaxBoomerangDuration = 4.5f;
        private const float MaxSpiralRadiusCap = 4.8f;
        private const float DefaultApexDuration = 0.62f;

        private static readonly Color EvoMagneticSparkColor = new Color(0.42f, 0.88f, 1f, 1f);
        private static readonly BoomerangProjectile[] ActiveBoomerangs = new BoomerangProjectile[MaxSimultaneousBoomerangs];
        private static int activeBoomerangCount;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float baseHitRadius = 0.48f;
        [SerializeField] private float hitCooldownPerTarget = 0.25f;
        [SerializeField] private float normalSpinSpeedDeg = 760f;
        [SerializeField] private float evoSpinSpeedDeg = 1080f;

        private readonly Collider2D[] hitBuffer = new Collider2D[32];
        private readonly int[] recentIds = new int[HitHistoryCapacity];
        private readonly float[] recentTimestamps = new float[HitHistoryCapacity];
        private int ringCursor;
        private ContactFilter2D enemyFilter;

        private ICombatWorld world;
        private IPlayerContext player;

        // Shared combat state
        private float damage;
        private float knockbackForce;
        private float hitRadius;
        private float baseScale = 1f;
        private float elapsed;
        private float totalDuration;
        private bool isEvoSpiral;
        private bool isActive;
        private Vector2 lastMoveDir = Vector2.right;

        // Normal returning boomerang state
        private Vector2 launchDir;
        private Vector2 perpDir;
        private Vector2 returnDir;
        private float initialSpeed;
        private float currentSpeed;
        private float decelRate;
        private float curveAmplitude;
        private float apexTime;
        private bool isReturning;
        private bool passedPlayer;

        // EVO counter-rotating parametric spiral state
        private Vector2 fallbackAnchor;
        private float spiralAngleRad;
        private float spiralAngularDir;
        private float spiralAngularSpeedRad;
        private float spiralMaxRadius;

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
            ClearHitHistory();
            elapsed = 0f;
            totalDuration = 0f;
            damage = 0f;
            knockbackForce = 0f;
            baseScale = 1f;
            hitRadius = baseHitRadius;
            isActive = false;
            isReturning = false;
            passedPlayer = false;
            isEvoSpiral = false;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
        }

        public void OnReturnToPool()
        {
            UnregisterActiveBoomerang(this);
            ClearHitHistory();
            elapsed = 0f;
            totalDuration = 0f;
            damage = 0f;
            knockbackForce = 0f;
            baseScale = 1f;
            hitRadius = baseHitRadius;
            isActive = false;
            isReturning = false;
            passedPlayer = false;
            isEvoSpiral = false;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            world = null;
            player = null;
        }

        private void OnDisable()
        {
            UnregisterActiveBoomerang(this);
        }

        private void OnDestroy()
        {
            UnregisterActiveBoomerang(this);
        }

        public void LaunchBoomerang(
            ICombatWorld combatWorld,
            IPlayerContext playerContext,
            Vector2 startPos,
            Vector2 aimDirection,
            float speed,
            float dmg,
            float knockback,
            float areaScale,
            float duration,
            float curveSign,
            Sprite boomerangSprite)
        {
            world = combatWorld;
            player = playerContext;
            isEvoSpiral = false;
            isReturning = false;
            passedPlayer = false;

            launchDir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : Vector2.right;
            perpDir = new Vector2(-launchDir.y, launchDir.x) * (curveSign >= 0f ? 1f : -1f);
            returnDir = -launchDir;
            lastMoveDir = launchDir;

            initialSpeed = Mathf.Clamp(speed, 4f, MaxBoomerangSpeed);
            currentSpeed = initialSpeed;
            totalDuration = Mathf.Clamp(duration > 0.6f ? duration : 2.2f, 0.9f, MaxBoomerangDuration);
            apexTime = Mathf.Clamp(totalDuration * 0.3f, 0.42f, DefaultApexDuration);
            decelRate = initialSpeed / apexTime;
            curveAmplitude = initialSpeed * 0.24f;

            damage = Mathf.Max(1f, dmg);
            knockbackForce = Mathf.Max(0f, knockback);
            baseScale = Mathf.Clamp(areaScale, 0.35f, MaxBoomerangScale);
            hitRadius = baseHitRadius * baseScale;
            elapsed = 0f;
            ClearHitHistory();

            transform.position = new Vector3(startPos.x, startPos.y, 0f);
            transform.rotation = Quaternion.identity;
            transform.localScale = new Vector3(baseScale, baseScale, 1f);

            if (spriteRenderer != null)
            {
                if (boomerangSprite != null)
                {
                    spriteRenderer.sprite = boomerangSprite;
                }
                spriteRenderer.color = Color.white;
            }

            isActive = true;
            RegisterActiveBoomerang(this);
        }

        public void LaunchMagneticSpiral(
            ICombatWorld combatWorld,
            IPlayerContext playerContext,
            Vector2 startPos,
            float startAngleRad,
            float angularDirection,
            float angularSpeedRad,
            float maxRadius,
            float dmg,
            float knockback,
            float areaScale,
            float duration,
            Sprite dartSprite)
        {
            world = combatWorld;
            player = playerContext;
            isEvoSpiral = true;
            fallbackAnchor = startPos;

            spiralAngleRad = startAngleRad;
            spiralAngularDir = angularDirection >= 0f ? 1f : -1f;
            spiralAngularSpeedRad = Mathf.Clamp(angularSpeedRad, 2.5f, 7.5f);
            spiralMaxRadius = Mathf.Clamp(maxRadius, 1.8f, MaxSpiralRadiusCap);
            lastMoveDir = new Vector2(Mathf.Cos(startAngleRad), Mathf.Sin(startAngleRad));

            damage = Mathf.Max(1f, dmg);
            knockbackForce = Mathf.Max(0f, knockback);
            baseScale = Mathf.Clamp(areaScale, 0.4f, MaxBoomerangScale);
            hitRadius = baseHitRadius * baseScale * 1.08f;
            totalDuration = Mathf.Clamp(duration > 0.6f ? duration : 3.2f, 1.0f, MaxBoomerangDuration);
            elapsed = 0f;
            ClearHitHistory();

            transform.position = new Vector3(startPos.x, startPos.y, 0f);
            transform.rotation = Quaternion.identity;
            transform.localScale = new Vector3(baseScale, baseScale, 1f);

            if (spriteRenderer != null)
            {
                if (dartSprite != null)
                {
                    spriteRenderer.sprite = dartSprite;
                }
                spriteRenderer.color = Color.white;
            }

            isActive = true;
            RegisterActiveBoomerang(this);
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

            Vector2 center;
            if (isEvoSpiral)
            {
                center = TickEvoSpiralMovement(dt);
            }
            else
            {
                center = TickNormalBoomerangMovement(dt);
            }

            float spinSpeed = isEvoSpiral ? evoSpinSpeedDeg : normalSpinSpeedDeg;
            float spinSign = isEvoSpiral ? -spiralAngularDir : -1f;
            transform.Rotate(0f, 0f, spinSign * spinSpeed * dt);

            CheckEnemyHits(center);
        }

        private Vector2 TickNormalBoomerangMovement(float dt)
        {
            Vector3 pos = transform.position;
            Vector2 currentPos = new Vector2(pos.x, pos.y);
            Vector2 frameVel;

            if (!isReturning)
            {
                currentSpeed -= decelRate * dt;
                float outT = Mathf.Clamp01(elapsed / apexTime);
                float curveFactor = Mathf.Sin(outT * Mathf.PI);

                if (currentSpeed <= 0f)
                {
                    isReturning = true;
                    currentSpeed = 0f;
                    if (player != null && player.IsAlive)
                    {
                        Vector2 toPlayer = player.Position - currentPos;
                        returnDir = toPlayer.sqrMagnitude > 0.0001f ? toPlayer.normalized : -launchDir;
                    }
                    else
                    {
                        returnDir = -launchDir;
                    }
                    frameVel = returnDir * 0.5f;
                }
                else
                {
                    frameVel = launchDir * currentSpeed + perpDir * (curveAmplitude * curveFactor);
                }
            }
            else
            {
                float maxReturnSpeed = initialSpeed * 1.35f;
                currentSpeed = Mathf.Min(maxReturnSpeed, currentSpeed + decelRate * 1.25f * dt);

                if (!passedPlayer && player != null && player.IsAlive)
                {
                    Vector2 toPlayer = player.Position - currentPos;
                    float distSqr = toPlayer.sqrMagnitude;
                    if (distSqr <= 1.21f || Vector2.Dot(returnDir, toPlayer) < 0f)
                    {
                        passedPlayer = true;
                    }
                    else
                    {
                        Vector2 desiredDir = toPlayer / Mathf.Sqrt(distSqr);
                        Vector2 blended = Vector2.Lerp(returnDir, desiredDir, Mathf.Clamp01(dt * 4.5f));
                        returnDir = blended.sqrMagnitude > 0.0001f ? blended.normalized : desiredDir;
                    }
                }

                frameVel = returnDir * currentSpeed;
            }

            if (frameVel.sqrMagnitude > 0.0001f)
            {
                lastMoveDir = frameVel.normalized;
            }

            pos.x += frameVel.x * dt;
            pos.y += frameVel.y * dt;
            transform.position = pos;
            return new Vector2(pos.x, pos.y);
        }

        private Vector2 TickEvoSpiralMovement(float dt)
        {
            Vector2 anchor = (player != null && player.IsAlive) ? player.Position : fallbackAnchor;
            fallbackAnchor = anchor;

            float t = Mathf.Clamp01(elapsed / totalDuration);
            float envelope = Mathf.Sin(t * Mathf.PI);
            // Expanding/contracting magnetic wave with smooth return at end
            float pulseWave = 0.84f + 0.16f * Mathf.Sin(t * Mathf.PI * 4f);
            float radius = spiralMaxRadius * Mathf.Pow(Mathf.Max(0f, envelope), 0.68f) * pulseWave;

            spiralAngleRad += spiralAngularDir * spiralAngularSpeedRad * dt;

            Vector2 prevPos = new Vector2(transform.position.x, transform.position.y);
            Vector2 nextPos = new Vector2(
                anchor.x + Mathf.Cos(spiralAngleRad) * radius,
                anchor.y + Mathf.Sin(spiralAngleRad) * radius);

            Vector2 delta = nextPos - prevPos;
            if (delta.sqrMagnitude > 0.00001f)
            {
                lastMoveDir = delta.normalized;
            }

            transform.position = new Vector3(nextPos.x, nextPos.y, 0f);

            float scaleFade = Mathf.Clamp01(envelope * 3.5f);
            float visualScale = baseScale * Mathf.Lerp(0.45f, 1.08f, scaleFade);
            transform.localScale = new Vector3(visualScale, visualScale, 1f);

            return nextPos;
        }

        private void CheckEnemyHits(Vector2 center)
        {
            int count = Physics2D.OverlapCircle(center, hitRadius, enemyFilter, hitBuffer);
            if (count <= 0)
            {
                return;
            }

            float now = Time.time;
            for (int i = 0; i < count; i++)
            {
                Collider2D col = hitBuffer[i];
                hitBuffer[i] = null;

                if (col == null)
                {
                    continue;
                }

                int entityId = col.GetEntityId().GetHashCode();
                if (!CanHitTarget(entityId, now))
                {
                    continue;
                }

                if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                {
                    continue;
                }

                RecordHit(entityId, now);
                using (DamageAttribution.Push("Boomerang"))
                {
                    target.TakeDamage(damage, lastMoveDir * knockbackForce, false);
                }

                if (isEvoSpiral)
                {
                    GameEvents.RaiseBurstVfxRequested(target.WorldPosition, EvoMagneticSparkColor, 3, 0.6f);
                }
            }
        }

        private void ClearHitHistory()
        {
            for (int i = 0; i < HitHistoryCapacity; i++)
            {
                recentIds[i] = 0;
                recentTimestamps[i] = -10f;
            }
            ringCursor = 0;
        }

        private bool CanHitTarget(int entityId, float now)
        {
            for (int i = 0; i < HitHistoryCapacity; i++)
            {
                if (recentIds[i] == entityId && (now - recentTimestamps[i]) < hitCooldownPerTarget)
                {
                    return false;
                }
            }
            return true;
        }

        private void RecordHit(int entityId, float now)
        {
            for (int i = 0; i < HitHistoryCapacity; i++)
            {
                if (recentIds[i] == entityId)
                {
                    recentTimestamps[i] = now;
                    return;
                }
            }

            recentIds[ringCursor] = entityId;
            recentTimestamps[ringCursor] = now;
            ringCursor = (ringCursor + 1) % HitHistoryCapacity;
        }

        private void ReturnToPool()
        {
            UnregisterActiveBoomerang(this);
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

        private static void RegisterActiveBoomerang(BoomerangProjectile proj)
        {
            if (proj == null)
            {
                return;
            }

            int writeIdx = 0;
            for (int i = 0; i < activeBoomerangCount; i++)
            {
                BoomerangProjectile existing = ActiveBoomerangs[i];
                if (existing != null && existing != proj && existing.isActive && existing.gameObject.activeInHierarchy)
                {
                    ActiveBoomerangs[writeIdx++] = existing;
                }
            }
            for (int i = writeIdx; i < activeBoomerangCount; i++)
            {
                ActiveBoomerangs[i] = null;
            }
            activeBoomerangCount = writeIdx;

            while (activeBoomerangCount >= MaxSimultaneousBoomerangs)
            {
                BoomerangProjectile oldest = ActiveBoomerangs[0];
                for (int i = 1; i < activeBoomerangCount; i++)
                {
                    ActiveBoomerangs[i - 1] = ActiveBoomerangs[i];
                }
                ActiveBoomerangs[activeBoomerangCount - 1] = null;
                activeBoomerangCount--;

                if (oldest != null && oldest.isActive)
                {
                    oldest.ReturnToPool();
                }
            }

            ActiveBoomerangs[activeBoomerangCount++] = proj;
        }

        private static void UnregisterActiveBoomerang(BoomerangProjectile proj)
        {
            if (proj == null || activeBoomerangCount <= 0)
            {
                return;
            }

            for (int i = 0; i < activeBoomerangCount; i++)
            {
                if (ActiveBoomerangs[i] == proj)
                {
                    for (int j = i + 1; j < activeBoomerangCount; j++)
                    {
                        ActiveBoomerangs[j - 1] = ActiveBoomerangs[j];
                    }
                    ActiveBoomerangs[activeBoomerangCount - 1] = null;
                    activeBoomerangCount--;
                    return;
                }
            }
        }
    }
}
