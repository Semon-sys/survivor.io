using SurvivorIO.Core;
using SurvivorIO.Player;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    public class PickupItem : MonoBehaviour, IPoolable
    {
        private const int LuckyChestBonusGold = 100;
        private const int GoldPouchBonusGold = 200;
        private const float OverdriveDurationSeconds = 8f;
        private const int EnergyShieldChargesGranted = 2;
        private static readonly Color LuckyChestFlashColor = new Color(1f, 0.85f, 0.2f, 0.3f);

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
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
                    break;

                case PickupKind.ScreenMagnet:
                    world?.TriggerScreenWideMagnet();
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
                    break;

                case PickupKind.ScreenBomb:
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.BombExplosion);
                    if (world != null)
                    {
                        world.TriggerScreenClearBomb(screenBombDamage);
                    }
                    else
                    {
                        GameEvents.RaiseScreenFlashRequested(Color.white, 0.25f);
                        GameEvents.RaiseCameraShakeRequested(0.45f, 0.3f);
                    }
                    break;

                case PickupKind.LuckyChest:
                    UpgradeOption opt = default;
                    bool granted = GameServices.UpgradeProvider != null
                        && GameServices.UpgradeProvider.GrantInstantRandomUpgrade(out opt);
                    world?.AddRunBonusGold(LuckyChestBonusGold);
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.LuckyChest);
                    GameEvents.RaiseScreenFlashRequested(LuckyChestFlashColor, 0.22f);
                    GameEvents.RaiseWaveAnnouncement(
                        granted && !string.IsNullOrEmpty(opt.title)
                            ? "LUCKY CHEST: " + opt.title + " +100g!"
                            : "LUCKY CHEST: +100 GOLD!");
                    break;

                case PickupKind.OverdrivePill:
                    if (player is PlayerController overdrivePlayer)
                    {
                        overdrivePlayer.ActivateOverdrive(OverdriveDurationSeconds);
                    }
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
                    GameEvents.RaiseWaveAnnouncement("FRENZY OVERDRIVE!");
                    break;

                case PickupKind.EnergyShield:
                    if (player is PlayerController shieldPlayer)
                    {
                        shieldPlayer.AddShieldCharges(EnergyShieldChargesGranted);
                    }
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
                    GameEvents.RaiseWaveAnnouncement("AEGIS SHIELD ACTIVATED!");
                    break;

                case PickupKind.GoldPouch:
                    world?.AddRunBonusGold(GoldPouchBonusGold);
                    world?.SpawnDamageNumber(
                        new Vector2(player.Position.x, player.Position.y + 0.55f),
                        GoldPouchBonusGold,
                        true,
                        false);
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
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
