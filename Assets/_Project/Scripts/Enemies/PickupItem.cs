using SurvivorIO.Core;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    public class PickupItem : MonoBehaviour, IPoolable
    {
        [Header("Configuration")]
        [SerializeField] private PickupKind kind = PickupKind.HealMeat;
        [SerializeField] private SpriteRenderer spriteRenderer;

        [Header("Gameplay Tuning")]
        [SerializeField] private float pickupRadius = 0.95f;
        [SerializeField] [Range(0.05f, 1f)] private float healPercentOfMaxHp = 0.30f;
        [SerializeField] private float screenBombDamage = 9999f;

        [Header("Bobbing Visual")]
        [SerializeField] private float bobAmplitude = 0.12f;
        [SerializeField] private float bobFrequency = 3.5f;

        private Transform cachedTransform;
        private PoolManager poolManager;
        private Vector2 basePosition;
        private float bobTime;
        private bool isActive;

        public int PoolKey { get; set; }
        public PickupKind Kind => kind;

        private void Awake()
        {
            cachedTransform = transform;

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }
        }

        public void SetupReferences(SpriteRenderer sr, PickupKind pickupKind)
        {
            spriteRenderer = sr;
            kind = pickupKind;
        }

        public void Configure(PickupKind pickupKind, PoolManager pool)
        {
            kind = pickupKind;
            poolManager = pool;
            basePosition = (Vector2)cachedTransform.position;
            bobTime = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            isActive = true;
            gameObject.layer = GameLayers.Pickup;
        }

        public void OnSpawnFromPool()
        {
            basePosition = (Vector2)cachedTransform.position;
            bobTime = 0f;
            isActive = true;
            gameObject.layer = GameLayers.Pickup;
        }

        public void OnReturnToPool()
        {
            isActive = false;
        }

        private void Update()
        {
            if (!isActive || Time.timeScale <= 0f)
            {
                return;
            }

            bobTime += Time.deltaTime;
            float offsetY = Mathf.Sin(bobTime * bobFrequency) * bobAmplitude;
            cachedTransform.position = new Vector3(basePosition.x, basePosition.y + offsetY, 0f);

            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive)
            {
                return;
            }

            Vector2 delta = player.Position - basePosition;
            if (delta.sqrMagnitude <= pickupRadius * pickupRadius)
            {
                Consume(player);
            }
        }

        private void Consume(IPlayerContext player)
        {
            if (!isActive)
            {
                return;
            }

            isActive = false;
            ICombatWorld world = poolManager != null ? (ICombatWorld)poolManager : GameServices.CombatWorld;

            switch (kind)
            {
                case PickupKind.HealMeat:
                    float healAmount = player.MaxHp * healPercentOfMaxHp;
                    player.Heal(healAmount);
                    int healInt = Mathf.Max(1, Mathf.RoundToInt(healAmount));
                    world?.SpawnDamageNumber(
                        new Vector2(player.Position.x, player.Position.y + 0.55f),
                        healInt,
                        false,
                        true);
                    break;

                case PickupKind.ScreenMagnet:
                    world?.TriggerScreenWideMagnet();
                    break;

                case PickupKind.ScreenBomb:
                    world?.TriggerScreenClearBomb(screenBombDamage);
                    break;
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
    }
}
