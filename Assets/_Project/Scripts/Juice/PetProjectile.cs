using SurvivorIO.Core;
using UnityEngine;

namespace SurvivorIO.Juice
{
    public enum PetProjectileBehavior
    {
        LinearPierce = 0,
        AcidPool = 1,
        ExpandingWave = 2
    }

    /// <summary>
    /// Pooled projectile used by Pet companions (Murica feathers, Croaky toxic acid puddles,
    /// Rex sonic knockback waves, Cheshire lifesteal claw slashes) and Tsukuyomi's Moonshade Slash.
    /// Zero GC allocations in Update(); uses Unity 6 Physics2D.OverlapCircle & GetEntityId().
    /// </summary>
    public sealed class PetProjectile : MonoBehaviour, IPoolable
    {
        private const int HitColliderBufferSize = 32;
        private const int HitIdCapacity = 64;

        [SerializeField] private SpriteRenderer spriteRenderer;

        private static Sprite s_fallbackDiscSprite;

        private readonly Collider2D[] _hitBuffer = new Collider2D[HitColliderBufferSize];
        private readonly int[] _hitEntityIds = new int[HitIdCapacity];
        private int _hitIdCount;
        private int _hitRingCursor;
        private ContactFilter2D _enemyFilter;

        private Transform _cachedTransform;
        private ICombatWorld _world;
        private PetProjectileBehavior _behavior;

        private Vector2 _direction;
        private Vector2 _velocity;
        private float _damage;
        private float _knockbackForce;
        private float _hitRadius;
        private float _startRadius;
        private float _endRadius;
        private float _baseVisualScale;
        private float _endVisualScale;
        private int _remainingHits;
        private float _duration;
        private float _elapsed;

        // AcidPool DoT & slow parameters
        private float _tickInterval;
        private float _tickTimer;
        private float _slowMultiplier;
        private float _slowDuration;

        // ExpandingWave / Cheshire heal-on-hit parameters
        private float _healPlayerOnHit;
        private bool _hasHealedThisCast;

        private Color _baseColor = Color.white;
        private Color _burstColor = Color.white;
        private string _damageSourceName = "Battle Pet";
        private bool _isActive;
        private int _defaultSortingOrder = 16;

        public int PoolKey { get; set; }

        public void SetDamageSourceName(string sourceName)
        {
            _damageSourceName = string.IsNullOrEmpty(sourceName) ? "Battle Pet" : sourceName;
        }

        public void SetupReferences(SpriteRenderer sr)
        {
            spriteRenderer = sr;
            if (spriteRenderer != null)
            {
                _defaultSortingOrder = spriteRenderer.sortingOrder;
            }
        }

        private void Awake()
        {
            _cachedTransform = transform;
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
                if (spriteRenderer == null)
                {
                    spriteRenderer = GetComponentInChildren<SpriteRenderer>();
                }
            }

            if (spriteRenderer != null)
            {
                _defaultSortingOrder = spriteRenderer.sortingOrder;
            }

            _enemyFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = GameLayers.EnemyMask,
                useTriggers = true
            };
        }

        public void OnSpawnFromPool()
        {
            _isActive = false;
            _hitIdCount = 0;
            _hitRingCursor = 0;
            _elapsed = 0f;
            _tickTimer = 0f;
            _hasHealedThisCast = false;
        }

        public void OnReturnToPool()
        {
            _isActive = false;
            _world = null;
            _hitIdCount = 0;
            _hitRingCursor = 0;
            _hasHealedThisCast = false;
            _damageSourceName = "Battle Pet";
            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = _defaultSortingOrder;
                spriteRenderer.color = Color.white;
            }
        }

        /// <summary>
        /// Launches a piercing linear projectile (Murica feathers, Tsukuyomi Moonshade crescent wave).
        /// </summary>
        public void LaunchLinear(
            ICombatWorld combatWorld,
            Vector2 startPos,
            Vector2 aimDirection,
            float speed,
            float damage,
            float knockbackForce,
            int pierceCount,
            float hitRadius,
            float visualScale,
            float lifetime,
            Sprite sprite,
            Color tint,
            bool isCrit = false)
        {
            PrepareCommon(combatWorld, PetProjectileBehavior.LinearPierce, startPos, sprite, tint, isCrit);

            _direction = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : Vector2.right;
            _velocity = _direction * speed;
            _damage = damage;
            _knockbackForce = knockbackForce;
            _remainingHits = Mathf.Max(1, 1 + Mathf.Max(0, pierceCount));
            _hitRadius = Mathf.Max(0.2f, hitRadius);
            _baseVisualScale = Mathf.Max(0.25f, visualScale);
            _endVisualScale = _baseVisualScale;
            _duration = Mathf.Max(0.15f, lifetime);
            _healPlayerOnHit = 0f;

            float angleDeg = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
            _cachedTransform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            _cachedTransform.localScale = new Vector3(_baseVisualScale, _baseVisualScale, 1f);

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = Mathf.Max(_defaultSortingOrder, 16);
            }

            _isActive = true;
        }

        /// <summary>
        /// Spawns a lingering toxic acid puddle (Croaky) that slows enemies and ticks DoT damage.
        /// </summary>
        public void LaunchAcidPool(
            ICombatWorld combatWorld,
            Vector2 centerPos,
            float tickDamage,
            float radius,
            float duration,
            float tickInterval,
            float slowMultiplier,
            float slowDuration,
            Sprite sprite,
            Color tint,
            bool isCrit = false)
        {
            PrepareCommon(combatWorld, PetProjectileBehavior.AcidPool, centerPos, sprite, tint, isCrit);

            _direction = Vector2.zero;
            _velocity = Vector2.zero;
            _damage = tickDamage;
            _knockbackForce = 0f;
            _hitRadius = Mathf.Max(0.5f, radius);
            _baseVisualScale = Mathf.Max(0.5f, radius * 1.35f);
            _endVisualScale = _baseVisualScale;
            _duration = Mathf.Max(0.4f, duration);
            _tickInterval = Mathf.Max(0.12f, tickInterval);
            _tickTimer = 0f; // Tick immediately on impact!
            _slowMultiplier = Mathf.Clamp(slowMultiplier, 0.25f, 1f);
            _slowDuration = Mathf.Max(0.15f, slowDuration);
            _healPlayerOnHit = 0f;

            _cachedTransform.rotation = Quaternion.identity;
            _cachedTransform.localScale = new Vector3(_baseVisualScale * 0.35f, _baseVisualScale * 0.35f, 1f);

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = 6; // Render cleanly under enemies & hero
            }

            _isActive = true;
        }

        /// <summary>
        /// Launches an expanding sonic shockwave (Rex) or lunging claw slash with heal-on-hit (Cheshire).
        /// </summary>
        public void LaunchExpandingWave(
            ICombatWorld combatWorld,
            Vector2 startPos,
            Vector2 aimDirection,
            float moveSpeed,
            float damage,
            float knockbackForce,
            float startRadius,
            float endRadius,
            float duration,
            float healPlayerOnHit,
            Sprite sprite,
            Color tint,
            bool isCrit = false)
        {
            PrepareCommon(combatWorld, PetProjectileBehavior.ExpandingWave, startPos, sprite, tint, isCrit);

            _direction = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : Vector2.right;
            _velocity = _direction * Mathf.Max(0f, moveSpeed);
            _damage = damage;
            _knockbackForce = knockbackForce;
            _startRadius = Mathf.Max(0.25f, startRadius);
            _endRadius = Mathf.Max(_startRadius + 0.1f, endRadius);
            _hitRadius = _startRadius;
            _baseVisualScale = _startRadius * 1.4f;
            _endVisualScale = _endRadius * 1.45f;
            _duration = Mathf.Max(0.12f, duration);
            _healPlayerOnHit = Mathf.Max(0f, healPlayerOnHit);

            if (moveSpeed > 0.01f)
            {
                float angleDeg = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
                _cachedTransform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            }
            else
            {
                _cachedTransform.rotation = Quaternion.identity;
            }

            _cachedTransform.localScale = new Vector3(_baseVisualScale, _baseVisualScale, 1f);

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = Mathf.Max(_defaultSortingOrder, 16);
            }

            _isActive = true;
        }

        private void PrepareCommon(
            ICombatWorld combatWorld,
            PetProjectileBehavior behavior,
            Vector2 startPos,
            Sprite sprite,
            Color tint,
            bool isCrit)
        {
            if (_cachedTransform == null)
            {
                _cachedTransform = transform;
            }

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
                if (spriteRenderer == null)
                {
                    spriteRenderer = GetComponentInChildren<SpriteRenderer>();
                }
            }

            _world = combatWorld;
            _behavior = behavior;
            _elapsed = 0f;
            _hitIdCount = 0;
            _hitRingCursor = 0;
            _hasHealedThisCast = false;
            _damageSourceName = "Battle Pet";
            _baseColor = tint;
            _burstColor = tint;
            _burstColor.a = 1f;
            // Note: isCrit parameter kept for signature compatibility; EnemyController handles per-hit crit rolls uniformly.
            _ = isCrit;

            _cachedTransform.position = new Vector3(startPos.x, startPos.y, 0f);

            if (spriteRenderer != null)
            {
                if (sprite != null)
                {
                    spriteRenderer.sprite = sprite;
                }
                else if (spriteRenderer.sprite == null)
                {
                    spriteRenderer.sprite = GetFallbackDiscSprite();
                }

                spriteRenderer.color = _baseColor;
            }
        }

        private void Update()
        {
            if (!_isActive || Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            _elapsed += dt;

            switch (_behavior)
            {
                case PetProjectileBehavior.LinearPierce:
                    TickLinearPierce(dt);
                    break;
                case PetProjectileBehavior.AcidPool:
                    TickAcidPool(dt);
                    break;
                case PetProjectileBehavior.ExpandingWave:
                    TickExpandingWave(dt);
                    break;
            }
        }

        private void TickLinearPierce(float dt)
        {
            Vector3 pos = _cachedTransform.position;
            pos.x += _velocity.x * dt;
            pos.y += _velocity.y * dt;
            _cachedTransform.position = pos;

            Vector2 center = new Vector2(pos.x, pos.y);
            int count = Physics2D.OverlapCircle(center, _hitRadius, _enemyFilter, _hitBuffer);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = _hitBuffer[i];
                _hitBuffer[i] = null;
                if (col == null)
                {
                    continue;
                }

                int entityHash = col.GetEntityId().GetHashCode();
                if (HasHitEntity(entityHash))
                {
                    continue;
                }

                if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                {
                    continue;
                }

                RecordHitEntity(entityHash);
                using (DamageAttribution.Push(_damageSourceName))
                {
                    target.TakeDamage(_damage, _direction * _knockbackForce, false);
                }
                GameEvents.RaiseBurstVfxRequested(target.WorldPosition, _burstColor, 4, 0.7f);

                _remainingHits--;
                if (_remainingHits <= 0)
                {
                    ClearRemainingHitBuffer(i + 1, count);
                    ReturnToPool();
                    return;
                }
            }

            // Gentle fade on final 20% of lifetime
            float progress = _elapsed / _duration;
            if (spriteRenderer != null && progress > 0.8f)
            {
                Color c = _baseColor;
                c.a = _baseColor.a * Mathf.Clamp01((1f - progress) * 5f);
                spriteRenderer.color = c;
            }

            if (_elapsed >= _duration)
            {
                ReturnToPool();
            }
        }

        private void TickAcidPool(float dt)
        {
            float progress = Mathf.Clamp01(_elapsed / _duration);

            // Smooth pop-in + subtle toxic bubble pulse + fade-out
            float scaleRatio = progress < 0.14f
                ? Mathf.Lerp(0.35f, 1.0f, progress / 0.14f)
                : 1.0f + Mathf.Sin(_elapsed * 7.5f) * 0.055f;
            float currentScale = _baseVisualScale * scaleRatio;
            _cachedTransform.localScale = new Vector3(currentScale, currentScale, 1f);

            if (spriteRenderer != null)
            {
                float alphaMult = progress > 0.78f ? Mathf.Clamp01((1f - progress) / 0.22f) : 0.86f;
                Color c = _baseColor;
                c.a = _baseColor.a * alphaMult;
                spriteRenderer.color = c;
            }

            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = _tickInterval;
                Vector3 pos = _cachedTransform.position;
                Vector2 center = new Vector2(pos.x, pos.y);
                int count = Physics2D.OverlapCircle(center, _hitRadius, _enemyFilter, _hitBuffer);

                using (DamageAttribution.Push(_damageSourceName))
                {
                    for (int i = 0; i < count; i++)
                    {
                        Collider2D col = _hitBuffer[i];
                        _hitBuffer[i] = null;
                        if (col == null)
                        {
                            continue;
                        }

                        if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                        {
                            continue;
                        }

                        target.TakeDamage(_damage, Vector2.zero, false);
                        target.ApplySlow(_slowMultiplier, _slowDuration);
                    }
                }
            }

            if (_elapsed >= _duration)
            {
                ReturnToPool();
            }
        }

        private void TickExpandingWave(float dt)
        {
            float progress = Mathf.Clamp01(_elapsed / _duration);
            float easeOut = 1f - (1f - progress) * (1f - progress);

            Vector3 pos = _cachedTransform.position;
            pos.x += _velocity.x * dt;
            pos.y += _velocity.y * dt;
            _cachedTransform.position = pos;

            _hitRadius = Mathf.Lerp(_startRadius, _endRadius, easeOut);
            float currentScale = Mathf.Lerp(_baseVisualScale, _endVisualScale, easeOut);
            _cachedTransform.localScale = new Vector3(currentScale, currentScale, 1f);

            if (spriteRenderer != null)
            {
                Color c = _baseColor;
                c.a = _baseColor.a * Mathf.Clamp01(1f - progress * 0.85f);
                spriteRenderer.color = c;
            }

            Vector2 center = new Vector2(pos.x, pos.y);
            int count = Physics2D.OverlapCircle(center, _hitRadius, _enemyFilter, _hitBuffer);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = _hitBuffer[i];
                _hitBuffer[i] = null;
                if (col == null)
                {
                    continue;
                }

                int entityHash = col.GetEntityId().GetHashCode();
                if (HasHitEntity(entityHash))
                {
                    continue;
                }

                if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                {
                    continue;
                }

                RecordHitEntity(entityHash);

                Vector2 pushDir;
                if (_velocity.sqrMagnitude > 0.01f)
                {
                    pushDir = _direction;
                }
                else
                {
                    Vector2 delta = target.WorldPosition - center;
                    pushDir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.right;
                }

                using (DamageAttribution.Push(_damageSourceName))
                {
                    target.TakeDamage(_damage, pushDir * _knockbackForce, false);
                }
                GameEvents.RaiseBurstVfxRequested(target.WorldPosition, _burstColor, 4, 0.75f);

                if (_healPlayerOnHit > 0f && !_hasHealedThisCast)
                {
                    _hasHealedThisCast = true;
                    IPlayerContext player = GameServices.Player;
                    if (player != null && player.IsAlive)
                    {
                        bool needsHeal = player.CurrentHp < player.MaxHp;
                        player.Heal(_healPlayerOnHit);
                        if (needsHeal && _world != null)
                        {
                            _world.SpawnDamageNumber(
                                player.Position + new Vector2(0f, 0.65f),
                                Mathf.RoundToInt(_healPlayerOnHit),
                                isCrit: false,
                                isHeal: true);
                        }
                    }
                }
            }

            if (_elapsed >= _duration)
            {
                ReturnToPool();
            }
        }

        private bool HasHitEntity(int entityHash)
        {
            for (int i = 0; i < _hitIdCount; i++)
            {
                if (_hitEntityIds[i] == entityHash)
                {
                    return true;
                }
            }
            return false;
        }

        private void RecordHitEntity(int entityHash)
        {
            if (_hitIdCount < HitIdCapacity)
            {
                _hitEntityIds[_hitIdCount++] = entityHash;
            }
            else
            {
                _hitEntityIds[_hitRingCursor] = entityHash;
                _hitRingCursor = (_hitRingCursor + 1) % HitIdCapacity;
            }
        }

        private void ClearRemainingHitBuffer(int startIndex, int count)
        {
            for (int j = startIndex; j < count; j++)
            {
                _hitBuffer[j] = null;
            }
        }

        private void ReturnToPool()
        {
            _isActive = false;
            if (_world != null)
            {
                _world.ReleasePooled(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private static Sprite GetFallbackDiscSprite()
        {
            if (s_fallbackDiscSprite != null)
            {
                return s_fallbackDiscSprite;
            }

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProceduralPetProjTex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - r) * 3.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            s_fallbackDiscSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 32f);
            s_fallbackDiscSprite.name = "ProceduralPetProjSprite";
            return s_fallbackDiscSprite;
        }
    }
}
