using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class GuardianBlade : MonoBehaviour, IPoolable
    {
        private const int HitHistoryCapacity = 64;
        private const float MaxBladeScale = 1.65f;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float baseHitRadius = 0.55f;
        [SerializeField] private float hitCooldownPerTarget = 0.35f;
        [SerializeField] private float baseSpinSpeedDeg = 540f;

        private readonly Collider2D[] hitBuffer = new Collider2D[32];
        private readonly int[] recentIds = new int[HitHistoryCapacity];
        private readonly float[] recentTimestamps = new float[HitHistoryCapacity];
        private int ringCursor;
        private ContactFilter2D enemyFilter;

        private float damage;
        private float knockbackForce;
        private float hitRadius;
        private float spinSpeed;
        private float currentScale = 1f;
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
            ClearHitHistory();
            isActive = false;
            damage = 0f;
            knockbackForce = 0f;
            currentScale = 1f;
            hitRadius = baseHitRadius;
            spinSpeed = baseSpinSpeedDeg;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
        }

        public void OnReturnToPool()
        {
            ClearHitHistory();
            isActive = false;
            damage = 0f;
            knockbackForce = 0f;
            currentScale = 1f;
            hitRadius = baseHitRadius;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
        }

        public void Configure(float dmg, float knockback, float areaScale, Sprite bladeSprite, bool isEvolved)
        {
            damage = Mathf.Max(1f, dmg);
            knockbackForce = Mathf.Max(0f, knockback);
            currentScale = Mathf.Clamp(areaScale, 0.35f, MaxBladeScale);
            hitRadius = baseHitRadius * currentScale;
            spinSpeed = isEvolved ? baseSpinSpeedDeg * 1.6f : baseSpinSpeedDeg;

            transform.localScale = new Vector3(currentScale, currentScale, 1f);
            if (spriteRenderer != null)
            {
                if (bladeSprite != null)
                {
                    spriteRenderer.sprite = bladeSprite;
                }
                spriteRenderer.color = Color.white;
            }

            isActive = true;
        }

        public void TickBlade(Vector2 worldPos, Vector2 orbitCenter, float dt, float scaleFactor)
        {
            transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            float visualScale = currentScale * scaleFactor;
            transform.localScale = new Vector3(visualScale, visualScale, 1f);
            transform.Rotate(0f, 0f, -spinSpeed * dt);

            if (!isActive || scaleFactor < 0.35f)
            {
                return;
            }

            int count = Physics2D.OverlapCircle(worldPos, hitRadius * scaleFactor, enemyFilter, hitBuffer);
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

                int instanceId = col.GetEntityId().GetHashCode();
                if (!CanHitTarget(instanceId, now))
                {
                    continue;
                }

                if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                {
                    continue;
                }

                RecordHit(instanceId, now);

                Vector2 outward = target.WorldPosition - orbitCenter;
                if (outward.sqrMagnitude < 0.0001f)
                {
                    outward = worldPos - orbitCenter;
                }

                Vector2 kbVec = outward.sqrMagnitude > 0.0001f
                    ? outward.normalized * knockbackForce
                    : Vector2.right * knockbackForce;

                using (DamageAttribution.Push("Guardian"))
                {
                    target.TakeDamage(damage, kbVec, false);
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

        private bool CanHitTarget(int instanceId, float now)
        {
            for (int i = 0; i < HitHistoryCapacity; i++)
            {
                if (recentIds[i] == instanceId && (now - recentTimestamps[i]) < hitCooldownPerTarget)
                {
                    return false;
                }
            }
            return true;
        }

        private void RecordHit(int instanceId, float now)
        {
            for (int i = 0; i < HitHistoryCapacity; i++)
            {
                if (recentIds[i] == instanceId)
                {
                    recentTimestamps[i] = now;
                    return;
                }
            }

            recentIds[ringCursor] = instanceId;
            recentTimestamps[ringCursor] = now;
            ringCursor = (ringCursor + 1) & (HitHistoryCapacity - 1);
        }
    }
}
