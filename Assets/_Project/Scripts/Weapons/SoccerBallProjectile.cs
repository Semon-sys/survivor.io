using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class SoccerBallProjectile : MonoBehaviour, IPoolable
    {
        private const int HitHistoryCapacity = 64;
        private const int MaxActiveBallsNormal = 6;
        private const int MaxActiveBallsEvo = 8;
        private const int MaxActiveSplitBalls = 3;
        private const int MaxBouncesNormal = 10;
        private const int MaxBouncesSplit = 5;
        private const float MaxBallSpeed = 14.0f;
        private const float MinBallSpeed = 4.0f;
        private const float MinBallScale = 0.45f;
        private const float MaxBallScale = 1.65f;
        private const float MaxBouncePulseScale = 1.72f;
        private const float MaxBallLifetime = 5.5f;
        private const float BouncePulseDuration = 0.14f;
        private const float EvoTrailSparkInterval = 0.14f;

        private static readonly Color EvoSparkColor = new Color(0.28f, 0.92f, 1f, 1f);
        private static readonly SoccerBallProjectile[] ActiveBalls = new SoccerBallProjectile[MaxActiveBallsEvo];
        private static int activeBallCount;
        private static int activeSplitCount;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float baseHitRadius = 0.42f;
        [SerializeField] private float defaultLifetime = 4.2f;
        [SerializeField] private float hitCooldownPerTarget = 0.22f;
        [SerializeField] private float viewportPadding = 0.45f;
        [SerializeField] private float spinSpeedFactor = 70f;

        private readonly Collider2D[] hitBuffer = new Collider2D[16];
        private readonly int[] recentIds = new int[HitHistoryCapacity];
        private readonly float[] recentTimestamps = new float[HitHistoryCapacity];
        private int ringCursor;
        private ContactFilter2D enemyFilter;

        private ICombatWorld world;
        private Camera cachedCamera;
        private GameObject sourcePrefab;
        private Sprite activeSprite;

        private Vector2 velocity;
        private float moveSpeed;
        private float damage;
        private float knockbackForce;
        private float baseScale = 1f;
        private float hitRadius;
        private float lifetimeRemaining;
        private int remainingBounces;
        private float bouncePulseTimer;
        private float evoSparkTimer;

        private bool isEvo;
        private bool isSplitChild;
        private bool hasSplit;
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
            ClearHitHistory();
            isActive = false;
            isEvo = false;
            hasSplit = false;
            isSplitChild = false;
            velocity = Vector2.zero;
            moveSpeed = 0f;
            damage = 0f;
            knockbackForce = 0f;
            baseScale = 1f;
            hitRadius = baseHitRadius;
            remainingBounces = 0;
            bouncePulseTimer = 0f;
            evoSparkTimer = 0f;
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
            UnregisterActiveBall(this);
            if (isSplitChild)
            {
                activeSplitCount = Mathf.Max(0, activeSplitCount - 1);
                isSplitChild = false;
            }

            ClearHitHistory();
            isActive = false;
            isEvo = false;
            hasSplit = false;
            velocity = Vector2.zero;
            moveSpeed = 0f;
            damage = 0f;
            knockbackForce = 0f;
            baseScale = 1f;
            hitRadius = baseHitRadius;
            remainingBounces = 0;
            bouncePulseTimer = 0f;
            evoSparkTimer = 0f;
            lifetimeRemaining = 0f;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
            world = null;
            cachedCamera = null;
            sourcePrefab = null;
            activeSprite = null;
        }

        private void OnDisable()
        {
            UnregisterActiveBall(this);
            if (isSplitChild)
            {
                activeSplitCount = Mathf.Max(0, activeSplitCount - 1);
                isSplitChild = false;
            }
        }

        private void OnDestroy()
        {
            UnregisterActiveBall(this);
            if (isSplitChild)
            {
                activeSplitCount = Mathf.Max(0, activeSplitCount - 1);
                isSplitChild = false;
            }
        }

        public void Launch(
            ICombatWorld combatWorld,
            GameObject prefabForSplit,
            Vector2 startPos,
            Vector2 aimDirection,
            float speed,
            float dmg,
            float knockback,
            float areaScale,
            float lifetime,
            Sprite ballSprite,
            bool evolved,
            bool splitChild = false)
        {
            world = combatWorld;
            cachedCamera = world != null && world.GameplayCamera != null ? world.GameplayCamera : Camera.main;
            sourcePrefab = prefabForSplit;
            activeSprite = ballSprite;

            Vector2 dir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : Vector2.right;
            moveSpeed = Mathf.Clamp(speed, MinBallSpeed, MaxBallSpeed);
            velocity = dir * moveSpeed;
            damage = Mathf.Max(1f, dmg);
            knockbackForce = Mathf.Max(0f, knockback);
            isEvo = evolved;
            hasSplit = splitChild;
            remainingBounces = splitChild ? MaxBouncesSplit : MaxBouncesNormal;

            if (splitChild && !isSplitChild)
            {
                isSplitChild = true;
                activeSplitCount++;
            }

            ClearHitHistory();

            baseScale = Mathf.Clamp(areaScale, MinBallScale, MaxBallScale);
            hitRadius = baseHitRadius * baseScale;
            float requestedLifetime = lifetime > 0f ? lifetime : defaultLifetime;
            lifetimeRemaining = Mathf.Clamp(requestedLifetime, 0.8f, splitChild ? 2.6f : MaxBallLifetime);
            bouncePulseTimer = BouncePulseDuration * 0.6f;
            evoSparkTimer = EvoTrailSparkInterval;

            transform.position = new Vector3(startPos.x, startPos.y, 0f);
            transform.rotation = Quaternion.identity;
            transform.localScale = new Vector3(baseScale, baseScale, 1f);

            if (spriteRenderer != null)
            {
                if (ballSprite != null)
                {
                    spriteRenderer.sprite = ballSprite;
                }
                spriteRenderer.color = isEvo && isSplitChild
                    ? new Color(0.75f, 0.96f, 1f, 0.92f)
                    : Color.white;
            }

            isActive = true;
            RegisterActiveBall(this, isEvo ? MaxActiveBallsEvo : MaxActiveBallsNormal);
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

            Vector3 pos = transform.position;
            pos.x += velocity.x * dt;
            pos.y += velocity.y * dt;

            bool bouncedWall = BounceOffViewport(ref pos);
            transform.position = pos;

            // Rapid visual spin
            transform.Rotate(0f, 0f, -moveSpeed * spinSpeedFactor * dt);

            if (bouncedWall)
            {
                TriggerBouncePulse(new Vector2(pos.x, pos.y), false);
                remainingBounces--;
                if (remainingBounces <= 0)
                {
                    ReturnToPool();
                    return;
                }
            }

            // Update squash-pop pulse (strictly bounded within MaxBouncePulseScale <= 1.72f)
            if (bouncePulseTimer > 0f)
            {
                bouncePulseTimer = Mathf.Max(0f, bouncePulseTimer - dt);
                float p = bouncePulseTimer / BouncePulseDuration;
                float sx = Mathf.Min(MaxBouncePulseScale, baseScale * (1f + p * 0.22f));
                float sy = Mathf.Max(MinBallScale * 0.8f, baseScale * (1f - p * 0.14f));
                transform.localScale = new Vector3(sx, sy, 1f);
            }
            else
            {
                transform.localScale = new Vector3(baseScale, baseScale, 1f);
            }

            // EVO neon trail sparks
            if (isEvo)
            {
                evoSparkTimer -= dt;
                if (evoSparkTimer <= 0f)
                {
                    evoSparkTimer = EvoTrailSparkInterval;
                    GameEvents.RaiseBurstVfxRequested(new Vector2(pos.x, pos.y), EvoSparkColor, 2, 0.55f);
                }
            }

            CheckEnemyCollisions(new Vector2(pos.x, pos.y));

            lifetimeRemaining -= dt;
            if (lifetimeRemaining <= 0f)
            {
                ReturnToPool();
            }
        }

        private bool BounceOffViewport(ref Vector3 pos)
        {
            if (cachedCamera == null)
            {
                cachedCamera = world != null && world.GameplayCamera != null ? world.GameplayCamera : Camera.main;
            }

            if (cachedCamera == null || !cachedCamera.orthographic)
            {
                return false;
            }

            Vector3 camPos = cachedCamera.transform.position;
            float halfH = cachedCamera.orthographicSize;
            float halfW = halfH * cachedCamera.aspect;
            float pad = Mathf.Max(viewportPadding, hitRadius);

            float minX = camPos.x - halfW + pad;
            float maxX = camPos.x + halfW - pad;
            float minY = camPos.y - halfH + pad;
            float maxY = camPos.y + halfH - pad;

            bool bounced = false;

            if (pos.x <= minX)
            {
                pos.x = minX;
                if (velocity.x < 0f)
                {
                    velocity.x = -velocity.x;
                    bounced = true;
                }
                else if (Mathf.Abs(velocity.x) < 0.01f)
                {
                    velocity.x = moveSpeed * 0.5f;
                    bounced = true;
                }
            }
            else if (pos.x >= maxX)
            {
                pos.x = maxX;
                if (velocity.x > 0f)
                {
                    velocity.x = -velocity.x;
                    bounced = true;
                }
                else if (Mathf.Abs(velocity.x) < 0.01f)
                {
                    velocity.x = -moveSpeed * 0.5f;
                    bounced = true;
                }
            }

            if (pos.y <= minY)
            {
                pos.y = minY;
                if (velocity.y < 0f)
                {
                    velocity.y = -velocity.y;
                    bounced = true;
                }
                else if (Mathf.Abs(velocity.y) < 0.01f)
                {
                    velocity.y = moveSpeed * 0.5f;
                    bounced = true;
                }
            }
            else if (pos.y >= maxY)
            {
                pos.y = maxY;
                if (velocity.y > 0f)
                {
                    velocity.y = -velocity.y;
                    bounced = true;
                }
                else if (Mathf.Abs(velocity.y) < 0.01f)
                {
                    velocity.y = -moveSpeed * 0.5f;
                    bounced = true;
                }
            }

            if (bounced)
            {
                float sqrMag = velocity.sqrMagnitude;
                if (sqrMag > 0.0001f)
                {
                    velocity = velocity * (moveSpeed / Mathf.Sqrt(sqrMag));
                }
            }

            return bounced;
        }

        private void CheckEnemyCollisions(Vector2 center)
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

                Vector2 velDir = velocity.sqrMagnitude > 0.0001f ? velocity.normalized : Vector2.right;
                using (DamageAttribution.Push("Soccer Ball"))
                {
                    target.TakeDamage(damage, velDir * knockbackForce, false);
                }

                // Reflect cleanly off hit enemy
                Vector2 normal = center - target.WorldPosition;
                if (normal.sqrMagnitude > 0.0001f)
                {
                    normal.Normalize();
                    if (Vector2.Dot(velDir, normal) < 0f)
                    {
                        velocity = Vector2.Reflect(velDir, normal).normalized * moveSpeed;
                    }
                    else
                    {
                        velocity = normal * moveSpeed;
                    }
                }
                else
                {
                    velocity = -velDir * moveSpeed;
                }

                TriggerBouncePulse(center, true);

                if (isEvo && !isSplitChild && !hasSplit)
                {
                    hasSplit = true;
                    TrySpawnEvoSplit(center, velocity.normalized);
                }

                // Clear remaining buffer references and reflect once per frame
                for (int j = i + 1; j < count; j++)
                {
                    hitBuffer[j] = null;
                }

                remainingBounces--;
                if (remainingBounces <= 0)
                {
                    ReturnToPool();
                }
                return;
            }
        }

        private void TriggerBouncePulse(Vector2 pos, bool enemyBounce)
        {
            bouncePulseTimer = BouncePulseDuration;
            if (isEvo)
            {
                int sparkCount = enemyBounce ? 6 : 4;
                float sparkScale = enemyBounce ? 0.85f : 0.65f;
                GameEvents.RaiseBurstVfxRequested(pos, EvoSparkColor, sparkCount, sparkScale);
            }
        }

        private void TrySpawnEvoSplit(Vector2 origin, Vector2 reflectedDir)
        {
            if (world == null || sourcePrefab == null || activeSplitCount >= MaxActiveSplitBalls)
            {
                return;
            }

            float angleRad = 35f * Mathf.Deg2Rad;
            float cos = Mathf.Cos(angleRad);
            float sin = Mathf.Sin(angleRad);
            Vector2 splitDir = new Vector2(
                reflectedDir.x * cos - reflectedDir.y * sin,
                reflectedDir.x * sin + reflectedDir.y * cos);

            GameObject go = world.SpawnPooled(
                sourcePrefab,
                new Vector3(origin.x, origin.y, 0f),
                Quaternion.identity);

            if (go == null)
            {
                return;
            }

            if (go.TryGetComponent<SoccerBallProjectile>(out SoccerBallProjectile child))
            {
                child.Launch(
                    world,
                    null,
                    origin,
                    splitDir,
                    Mathf.Min(MaxBallSpeed, moveSpeed),
                    damage * 0.6f,
                    knockbackForce * 0.7f,
                    Mathf.Clamp(baseScale * 0.72f, MinBallScale, MaxBallScale * 0.85f),
                    Mathf.Clamp(lifetimeRemaining * 0.6f, 0.9f, 2.4f),
                    activeSprite,
                    true,
                    true);
            }
            else
            {
                world.ReleasePooled(go);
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
            UnregisterActiveBall(this);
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

        private static void RegisterActiveBall(SoccerBallProjectile ball, int cap)
        {
            if (ball == null)
            {
                return;
            }

            int clampedCap = Mathf.Clamp(cap, 1, MaxActiveBallsEvo);

            // Compact any stale/destroyed/inactive entries first
            int writeIdx = 0;
            int liveSplitCount = 0;
            for (int i = 0; i < activeBallCount; i++)
            {
                SoccerBallProjectile existing = ActiveBalls[i];
                if (existing != null && existing != ball && existing.isActive && existing.gameObject.activeInHierarchy)
                {
                    ActiveBalls[writeIdx++] = existing;
                    if (existing.isSplitChild)
                    {
                        liveSplitCount++;
                    }
                }
            }
            for (int i = writeIdx; i < activeBallCount; i++)
            {
                ActiveBalls[i] = null;
            }
            activeBallCount = writeIdx;
            activeSplitCount = liveSplitCount + (ball.isSplitChild ? 1 : 0);

            // Enforce hard simultaneous cap by recycling oldest ball
            while (activeBallCount >= clampedCap)
            {
                SoccerBallProjectile oldest = ActiveBalls[0];
                for (int i = 1; i < activeBallCount; i++)
                {
                    ActiveBalls[i - 1] = ActiveBalls[i];
                }
                ActiveBalls[activeBallCount - 1] = null;
                activeBallCount--;

                if (oldest != null && oldest.isActive)
                {
                    oldest.ReturnToPool();
                }
            }

            ActiveBalls[activeBallCount++] = ball;
        }

        private static void UnregisterActiveBall(SoccerBallProjectile ball)
        {
            if (ball == null || activeBallCount <= 0)
            {
                return;
            }

            for (int i = 0; i < activeBallCount; i++)
            {
                if (ActiveBalls[i] == ball)
                {
                    for (int j = i + 1; j < activeBallCount; j++)
                    {
                        ActiveBalls[j - 1] = ActiveBalls[j];
                    }
                    ActiveBalls[activeBallCount - 1] = null;
                    activeBallCount--;
                    return;
                }
            }
        }
    }
}
