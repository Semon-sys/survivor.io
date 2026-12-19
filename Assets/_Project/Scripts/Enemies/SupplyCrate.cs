using SurvivorIO.Core;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    /// <summary>
    /// Destructible world supply crate on the Enemy layer so all player weapons
    /// automatically hit it. Shatters into a weighted field powerup on death.
    /// Zero GC allocations in Update().
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CircleCollider2D))]
    public class SupplyCrate : MonoBehaviour, IDamageable, IPoolable
    {
        private static readonly Color HitFlashColor = Color.white;

        [Header("Component References")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private CircleCollider2D circleCollider;

        [Header("Gameplay Tuning")]
        [SerializeField] private float maxHp = 25f;
        [SerializeField] private float hitFlashDuration = 0.08f;
        [SerializeField] private float hitPunchScale = 1.12f;
        [SerializeField] private Color breakVfxColor = new Color(0.88f, 0.65f, 0.28f, 1f);

        private Transform cachedTransform;
        private PoolManager poolManager;
        private Color baseColor = Color.white;
        private Vector3 baseScale = Vector3.one;

        private float currentHp;
        private float hitFlashTimer;
        private bool isAlive;

        public int PoolKey { get; set; }
        internal int ActiveListIndex { get; set; } = -1;

        public bool IsAlive => isAlive;
        public bool IsBoss => false;
        public Transform TargetTransform => cachedTransform;
        public Vector2 WorldPosition => cachedTransform != null ? (Vector2)cachedTransform.position : (Vector2)transform.position;

        private void Awake()
        {
            cachedTransform = transform;
            baseScale = cachedTransform.localScale.sqrMagnitude > 0.0001f ? cachedTransform.localScale : Vector3.one;

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (spriteRenderer != null)
            {
                baseColor = spriteRenderer.color;
            }

            if (circleCollider == null)
            {
                circleCollider = GetComponent<CircleCollider2D>();
            }

            if (circleCollider != null)
            {
                circleCollider.isTrigger = true;
            }

            gameObject.layer = GameLayers.Enemy;
        }

        public void SetupReferences(SpriteRenderer sr, CircleCollider2D col)
        {
            spriteRenderer = sr;
            circleCollider = col;

            if (spriteRenderer != null)
            {
                baseColor = spriteRenderer.color;
            }

            if (circleCollider != null)
            {
                circleCollider.isTrigger = true;
            }

            gameObject.layer = GameLayers.Enemy;
        }

        public void Configure(PoolManager pool)
        {
            poolManager = pool;
            currentHp = Mathf.Max(1f, maxHp);
            hitFlashTimer = 0f;
            isAlive = true;

            gameObject.layer = GameLayers.Enemy;

            if (cachedTransform == null)
            {
                cachedTransform = transform;
            }

            cachedTransform.localScale = baseScale;

            if (spriteRenderer != null)
            {
                spriteRenderer.color = baseColor;
            }

            if (circleCollider != null)
            {
                circleCollider.isTrigger = true;
                circleCollider.enabled = true;
            }

            if (poolManager != null)
            {
                poolManager.RegisterSupplyCrate(this);
            }
        }

        public void OnSpawnFromPool()
        {
            currentHp = Mathf.Max(1f, maxHp);
            hitFlashTimer = 0f;
            isAlive = true;

            gameObject.layer = GameLayers.Enemy;

            if (cachedTransform != null)
            {
                cachedTransform.localScale = baseScale;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = baseColor;
            }

            if (circleCollider != null)
            {
                circleCollider.isTrigger = true;
                circleCollider.enabled = true;
            }
        }

        public void OnReturnToPool()
        {
            isAlive = false;
            hitFlashTimer = 0f;

            if (poolManager != null)
            {
                poolManager.UnregisterSupplyCrate(this);
            }

            if (cachedTransform != null)
            {
                cachedTransform.localScale = baseScale;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = baseColor;
            }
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
                if (spriteRenderer != null)
                {
                    spriteRenderer.color = baseColor;
                }

                if (cachedTransform != null)
                {
                    cachedTransform.localScale = baseScale;
                }
            }
        }

        public void TakeDamage(float amount, Vector2 knockbackImpulse, bool isCrit = false)
        {
            if (!isAlive || amount <= 0f)
            {
                return;
            }

            currentHp -= amount;

            Vector2 pos = WorldPosition;
            int displayDamage = Mathf.Max(1, Mathf.RoundToInt(amount));
            ICombatWorld world = poolManager != null ? (ICombatWorld)poolManager : GameServices.CombatWorld;
            world?.SpawnDamageNumber(
                new Vector2(pos.x + UnityEngine.Random.Range(-0.18f, 0.18f), pos.y + 0.35f),
                displayDamage,
                isCrit,
                false);

            hitFlashTimer = hitFlashDuration;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = HitFlashColor;
            }

            if (cachedTransform != null)
            {
                cachedTransform.localScale = baseScale * hitPunchScale;
            }

            if (currentHp <= 0f)
            {
                Shatter(world);
            }
            else
            {
                GameEvents.RaiseCombatSfxRequested(CombatSfxId.EnemyHit);
            }
        }

        public void ApplySlow(float slowMultiplier, float duration)
        {
            // Supply crates are stationary world props.
        }

        private void Shatter(ICombatWorld world)
        {
            if (!isAlive)
            {
                return;
            }

            isAlive = false;

            if (circleCollider != null)
            {
                circleCollider.enabled = false;
            }

            Vector2 pos = WorldPosition;
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.CrateBreak);
            GameEvents.RaiseBurstVfxRequested(pos, breakVfxColor, 8, 1.15f);

            if (world != null)
            {
                PickupKind dropKind = RollWeightedDrop();
                world.SpawnPickup(pos, dropKind);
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

        private static PickupKind RollWeightedDrop()
        {
            // GoldPouch 35%, HealMeat 25%, OverdrivePill 15%, EnergyShield 15%, ScreenMagnet 6%, ScreenBomb 4%
            float roll = UnityEngine.Random.value;
            if (roll < 0.35f) return PickupKind.GoldPouch;
            if (roll < 0.60f) return PickupKind.HealMeat;
            if (roll < 0.75f) return PickupKind.OverdrivePill;
            if (roll < 0.90f) return PickupKind.EnergyShield;
            if (roll < 0.96f) return PickupKind.ScreenMagnet;
            return PickupKind.ScreenBomb;
        }
    }
}
