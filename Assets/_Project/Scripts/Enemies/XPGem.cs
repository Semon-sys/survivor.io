using SurvivorIO.Core;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    [RequireComponent(typeof(CircleCollider2D))]
    public class XPGem : MonoBehaviour, IPoolable, IMagnetizable
    {
        [Header("Component References")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private CircleCollider2D circleCollider;

        [Header("Magnet Pull Tuning")]
        [SerializeField] private float popDuration = 0.12f;
        [SerializeField] private float popSpeed = 4.5f;
        [SerializeField] private float initialPullSpeed = 6.0f;
        [SerializeField] private float pullAcceleration = 34.0f;
        [SerializeField] private float maxPullSpeed = 24.0f;
        [SerializeField] private float arrivalRadius = 0.35f;

        private Transform cachedTransform;
        private PoolManager poolManager;
        private Transform magnetTarget;

        private int xpValue = 5;
        private XPGemTier tier;
        private bool isActive;
        private bool isMagnetized;
        private float popTimer;
        private float currentPullSpeed;
        private Vector2 popDirection;

        public int PoolKey { get; set; }
        internal int ActiveListIndex { get; set; } = -1;

        public bool IsMagnetized => isMagnetized;
        public int XpValue => xpValue;
        public XPGemTier Tier => tier;
        public Vector2 WorldPosition => cachedTransform != null ? (Vector2)cachedTransform.position : (Vector2)transform.position;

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

            if (circleCollider != null)
            {
                circleCollider.isTrigger = true;
            }

            // Keep Update() disabled until magnetized for zero idle per-frame overhead.
            enabled = false;
        }

        public void SetupReferences(SpriteRenderer sr, CircleCollider2D col)
        {
            spriteRenderer = sr;
            circleCollider = col;

            if (circleCollider != null)
            {
                circleCollider.isTrigger = true;
            }
        }

        public void Configure(int value, XPGemTier gemTier, PoolManager pool)
        {
            xpValue = Mathf.Max(1, value);
            tier = gemTier;
            poolManager = pool;
            isActive = true;
            isMagnetized = false;
            magnetTarget = null;
            popTimer = 0f;
            currentPullSpeed = initialPullSpeed;

            gameObject.layer = GameLayers.Pickup;

            if (circleCollider != null)
            {
                circleCollider.enabled = true;
            }

            enabled = false;

            if (poolManager != null)
            {
                poolManager.RegisterGem(this);
            }
        }

        public void OnSpawnFromPool()
        {
            isActive = true;
            isMagnetized = false;
            magnetTarget = null;
            popTimer = 0f;
            currentPullSpeed = initialPullSpeed;
            enabled = false;

            if (circleCollider != null)
            {
                circleCollider.enabled = true;
            }
        }

        public void OnReturnToPool()
        {
            isActive = false;
            isMagnetized = false;
            magnetTarget = null;
            popTimer = 0f;
            enabled = false;

            if (poolManager != null)
            {
                poolManager.UnregisterGem(this);
            }
        }

        public void BeginMagnetPull(Transform target)
        {
            if (!isActive || target == null)
            {
                return;
            }

            if (isMagnetized)
            {
                magnetTarget = target;
                enabled = true;
                return;
            }

            isMagnetized = true;
            magnetTarget = target;
            popTimer = popDuration;
            currentPullSpeed = initialPullSpeed;

            if (circleCollider != null)
            {
                circleCollider.enabled = false;
            }

            Vector2 away = (Vector2)cachedTransform.position - (Vector2)target.position;
            popDirection = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
            enabled = true;
        }

        private void Update()
        {
            if (!isActive || !isMagnetized)
            {
                return;
            }

            if (magnetTarget == null)
            {
                IPlayerContext fallbackPlayer = GameServices.Player;
                if (fallbackPlayer != null && fallbackPlayer.IsAlive && fallbackPlayer.PlayerTransform != null)
                {
                    magnetTarget = fallbackPlayer.PlayerTransform;
                }
                else
                {
                    isMagnetized = false;
                    enabled = false;
                    return;
                }
            }

            float dt = Time.deltaTime;
            Vector3 pos = cachedTransform.position;

            if (popTimer > 0f)
            {
                float ratio = popDuration > 0f ? (popTimer / popDuration) : 0f;
                float step = popSpeed * ratio * dt;
                pos.x += popDirection.x * step;
                pos.y += popDirection.y * step;
                cachedTransform.position = pos;

                popTimer -= dt;
                return;
            }

            currentPullSpeed = Mathf.Min(maxPullSpeed, currentPullSpeed + pullAcceleration * dt);

            Vector3 targetPos = magnetTarget.position;
            float dx = targetPos.x - pos.x;
            float dy = targetPos.y - pos.y;
            float sqrDist = dx * dx + dy * dy;

            float moveStep = currentPullSpeed * dt;
            float collectDist = arrivalRadius + moveStep;

            if (sqrDist <= collectDist * collectDist)
            {
                Collect();
                return;
            }

            float invDist = 1f / Mathf.Sqrt(sqrDist);
            pos.x += dx * invDist * moveStep;
            pos.y += dy * invDist * moveStep;
            cachedTransform.position = pos;
        }

        private void Collect()
        {
            if (!isActive)
            {
                return;
            }

            isActive = false;
            GameServices.Player?.AddExperience(xpValue);
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.XpPickup);

            if (poolManager != null)
            {
                poolManager.ReleasePooled(gameObject);
            }
            else if (GameServices.CombatWorld != null)
            {
                GameServices.CombatWorld.ReleasePooled(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }
    }
}
