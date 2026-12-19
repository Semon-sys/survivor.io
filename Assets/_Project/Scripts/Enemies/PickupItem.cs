using SurvivorIO.Core;
using SurvivorIO.Player;
using SurvivorIO.Pooling;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    public class PickupItem : MonoBehaviour, IPoolable, IMagnetizable
    {
        private const int LuckyChestBonusGold = 100;
        private const int GoldPouchBonusGold = 200;
        private const float OverdriveDurationSeconds = 8f;
        private const int EnergyShieldChargesGranted = 2;
        private const float OffscreenBobCullRadiusSqr = 225f; // 15u radius around player
        private const float MagnetPopDuration = 0.10f;
        private const float MagnetPopSpeed = 4.2f;
        private const float MagnetInitialSpeed = 7.0f;
        private const float MagnetAcceleration = 34.0f;
        private const float MagnetMaxSpeed = 24.0f;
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
        private Transform magnetTarget;
        private Vector2 basePosition;
        private float bobTime;
        private bool isActive;
        private bool isMagnetized;
        private float popTimer;
        private float currentPullSpeed;
        private Vector2 popDirection;

        public int PoolKey { get; set; }
        internal int ActiveListIndex { get; set; } = -1;
        public PickupKind Kind => kind;
        public bool IsMagnetized => isMagnetized;
        public Vector2 WorldPosition => cachedTransform != null ? (Vector2)cachedTransform.position : basePosition;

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
            isMagnetized = false;
            magnetTarget = null;
            popTimer = 0f;
            currentPullSpeed = MagnetInitialSpeed;
            gameObject.layer = GameLayers.Pickup;

            if (poolManager != null)
            {
                poolManager.RegisterPickup(this);
            }
        }

        public void OnSpawnFromPool()
        {
            basePosition = (Vector2)cachedTransform.position;
            bobTime = 0f;
            isActive = true;
            isMagnetized = false;
            magnetTarget = null;
            popTimer = 0f;
            currentPullSpeed = MagnetInitialSpeed;
            gameObject.layer = GameLayers.Pickup;
        }

        public void OnReturnToPool()
        {
            isActive = false;
            isMagnetized = false;
            magnetTarget = null;
            popTimer = 0f;

            if (poolManager != null)
            {
                poolManager.UnregisterPickup(this);
            }
        }

        public void BeginMagnetPull(Transform target)
        {
            if (!isActive || kind != PickupKind.GoldPouch || target == null)
            {
                return;
            }

            if (isMagnetized)
            {
                magnetTarget = target;
                return;
            }

            isMagnetized = true;
            magnetTarget = target;
            popTimer = MagnetPopDuration;
            currentPullSpeed = MagnetInitialSpeed;

            Vector2 away = (Vector2)cachedTransform.position - (Vector2)target.position;
            popDirection = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
        }

        private void Update()
        {
            if (!isActive || Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            IPlayerContext player = GameServices.Player;

            if (isMagnetized)
            {
                if (magnetTarget == null)
                {
                    if (player != null && player.IsAlive && player.PlayerTransform != null)
                    {
                        magnetTarget = player.PlayerTransform;
                    }
                    else
                    {
                        isMagnetized = false;
                        return;
                    }
                }

                Vector3 pos = cachedTransform.position;
                if (popTimer > 0f)
                {
                    float ratio = popTimer / MagnetPopDuration;
                    float step = MagnetPopSpeed * ratio * dt;
                    pos.x += popDirection.x * step;
                    pos.y += popDirection.y * step;
                    cachedTransform.position = pos;
                    basePosition = new Vector2(pos.x, pos.y);
                    popTimer -= dt;
                    return;
                }

                currentPullSpeed = Mathf.Min(MagnetMaxSpeed, currentPullSpeed + MagnetAcceleration * dt);
                Vector3 targetPos = magnetTarget.position;
                float dx = targetPos.x - pos.x;
                float dy = targetPos.y - pos.y;
                float sqrDist = dx * dx + dy * dy;

                float moveStep = currentPullSpeed * dt;
                float collectDist = Mathf.Max(0.38f, pickupRadius * 0.65f) + moveStep;
                if (sqrDist <= collectDist * collectDist)
                {
                    if (player != null && player.IsAlive)
                    {
                        Consume(player);
                    }
                    return;
                }

                float invDist = 1f / Mathf.Sqrt(sqrDist);
                pos.x += dx * invDist * moveStep;
                pos.y += dy * invDist * moveStep;
                cachedTransform.position = pos;
                basePosition = new Vector2(pos.x, pos.y);
                return;
            }

            if (player == null || !player.IsAlive)
            {
                return;
            }

            Vector2 delta = player.Position - basePosition;
            float playerDistSqr = delta.sqrMagnitude;

            // Pull GoldPouch automatically when inside player's MagnetRadius (HiPowerMagnet parity)
            if (kind == PickupKind.GoldPouch && player.PlayerTransform != null)
            {
                float magRadius = player.MagnetRadius;
                if (playerDistSqr <= magRadius * magRadius)
                {
                    BeginMagnetPull(player.PlayerTransform);
                    return;
                }
            }

            if (playerDistSqr <= pickupRadius * pickupRadius)
            {
                Consume(player);
                return;
            }

            // Skip Mathf.Sin bobbing when off-screen to avoid wasted per-frame math
            if (playerDistSqr > OffscreenBobCullRadiusSqr)
            {
                return;
            }

            bobTime += dt;
            float offsetY = Mathf.Sin(bobTime * bobFrequency) * bobAmplitude;
            cachedTransform.position = new Vector3(basePosition.x, basePosition.y + offsetY, 0f);
        }

        private void Consume(IPlayerContext player)
        {
            if (!isActive)
            {
                return;
            }

            // Do not waste HealMeat when the player is already at full HP
            if (kind == PickupKind.HealMeat && player.CurrentHp >= player.MaxHp - 0.01f)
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
                    GameEvents.RaiseCombatSfxRequested(CombatSfxId.LuckyChest);
                    GameEvents.RaiseScreenFlashRequested(LuckyChestFlashColor, 0.22f);
                    if (GameEvents.HasLuckyChestSpinListeners)
                    {
                        float spinRoll = UnityEngine.Random.value;
                        int rollCount = spinRoll < 0.60f ? 1 : (spinRoll < 0.88f ? 3 : 5);
                        GameEvents.RaiseLuckyChestSpinRequested(rollCount);
                    }
                    else
                    {
                        UpgradeOption opt = default;
                        bool granted = GameServices.UpgradeProvider != null
                            && GameServices.UpgradeProvider.GrantInstantRandomUpgrade(out opt);
                        world?.AddRunBonusGold(LuckyChestBonusGold);
                        GameEvents.RaiseWaveAnnouncement(
                            granted && !string.IsNullOrEmpty(opt.title)
                                ? "LUCKY CHEST: " + opt.title + " +100g!"
                                : "LUCKY CHEST: +100 GOLD!");
                    }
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
