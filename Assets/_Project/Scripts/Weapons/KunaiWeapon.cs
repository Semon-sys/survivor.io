using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class KunaiWeapon : IWeaponController
    {
        private const float AutoTargetRange = 16f;
        private const float BurstStaggerInterval = 0.06f;
        private const float DefaultNormalCooldown = 0.9f;
        private const float DefaultEvoCooldown = 0.14f;
        private const float DefaultNormalSpeed = 14f;
        private const float DefaultEvoSpeed = 20f;
        private const float EvoMultiSpreadDegrees = 7f;

        private IPlayerContext player;
        private ICombatWorld world;
        private WeaponLevelStats currentStats;

        private float cooldownTimer;
        private int burstRemaining;
        private float burstTimer;
        private float sfxCooldownTimer;
        private Vector2 lastAimDirection = Vector2.right;

        public WeaponDataSO Data { get; private set; }
        public int CurrentLevel { get; private set; }
        public bool IsEvolved { get; private set; }

        public void Initialize(WeaponDataSO data, IPlayerContext playerContext, ICombatWorld combatWorld)
        {
            Data = data;
            player = playerContext;
            world = combatWorld;
            SetLevel(1, false);
            cooldownTimer = 0.12f;
            burstRemaining = 0;
            burstTimer = 0f;
        }

        public void SetLevel(int level, bool isEvolved)
        {
            CurrentLevel = level;
            IsEvolved = isEvolved;
            currentStats = Data != null ? Data.GetStats(level, isEvolved) : default;

            if (isEvolved)
            {
                burstRemaining = 0;
                burstTimer = 0f;
                float evoCd = currentStats.cooldown > 0f ? currentStats.cooldown : DefaultEvoCooldown;
                if (cooldownTimer > evoCd)
                {
                    cooldownTimer = evoCd;
                }
            }
        }

        public void TickWeapon(float dt)
        {
            if (Data == null || Data.projectilePrefab == null || player == null || world == null)
            {
                return;
            }

            PlayerStatModifiers mods = player.StatModifiers;
            if (sfxCooldownTimer > 0f)
            {
                sfxCooldownTimer -= dt;
            }

            if (IsEvolved)
            {
                // Spirit Shuriken: rapid continuous stream of fast piercing shurikens
                cooldownTimer -= dt;
                if (cooldownTimer <= 0f)
                {
                    int volleyCount = Mathf.Max(1, currentStats.projectileCount);
                    if (volleyCount == 1)
                    {
                        FireSingleProjectile(0f, in mods);
                    }
                    else
                    {
                        float halfSpan = (volleyCount - 1) * 0.5f * EvoMultiSpreadDegrees;
                        for (int i = 0; i < volleyCount; i++)
                        {
                            float offset = -halfSpan + i * EvoMultiSpreadDegrees;
                            FireSingleProjectile(offset, in mods);
                        }
                    }

                    float baseCd = currentStats.cooldown > 0f ? currentStats.cooldown : DefaultEvoCooldown;
                    cooldownTimer = Mathf.Max(0.05f, baseCd * mods.cooldownMultiplier);
                }
                return;
            }

            // Standard Kunai: staggered burst state machine (zero coroutines)
            if (burstRemaining > 0)
            {
                burstTimer -= dt;
                if (burstTimer <= 0f)
                {
                    FireSingleProjectile(0f, in mods);
                    burstRemaining--;
                    burstTimer = BurstStaggerInterval;
                }
                return;
            }

            cooldownTimer -= dt;
            if (cooldownTimer <= 0f)
            {
                int burstCount = Mathf.Max(1, currentStats.projectileCount);
                FireSingleProjectile(0f, in mods);

                burstRemaining = burstCount - 1;
                burstTimer = BurstStaggerInterval;

                float baseCd = currentStats.cooldown > 0f ? currentStats.cooldown : DefaultNormalCooldown;
                cooldownTimer = Mathf.Max(0.08f, baseCd * mods.cooldownMultiplier);
            }
        }

        public void Cleanup()
        {
            burstRemaining = 0;
            burstTimer = 0f;
            cooldownTimer = 0f;
        }

        private void FireSingleProjectile(float angleOffsetDeg, in PlayerStatModifiers mods)
        {
            Vector2 origin = player.Position;
            Vector2 aimDir = ResolveAimDirection(origin);

            if (Mathf.Abs(angleOffsetDeg) > 0.01f)
            {
                float rad = angleOffsetDeg * Mathf.Deg2Rad;
                float cos = Mathf.Cos(rad);
                float sin = Mathf.Sin(rad);
                aimDir = new Vector2(aimDir.x * cos - aimDir.y * sin, aimDir.x * sin + aimDir.y * cos);
            }

            GameObject go = world.SpawnPooled(
                Data.projectilePrefab,
                new Vector3(origin.x, origin.y, 0f),
                Quaternion.identity);

            if (go == null)
            {
                return;
            }

            if (go.TryGetComponent<KunaiProjectile>(out KunaiProjectile proj))
            {
                float dmg = currentStats.damage * mods.damageMultiplier;
                float baseSpeed = currentStats.projectileSpeed > 0f
                    ? currentStats.projectileSpeed
                    : (IsEvolved ? DefaultEvoSpeed : DefaultNormalSpeed);
                float speedMult = (mods.projectileSpeedMultiplier > 0f ? mods.projectileSpeedMultiplier : 1f)
                    * (1f + Mathf.Max(0f, mods.techBonuses.kunaiSpeedBonus));
                float speed = baseSpeed * speedMult;
                float area = (currentStats.areaScale > 0f ? currentStats.areaScale : 1f) * mods.areaMultiplier;
                float lifetime = currentStats.duration > 0f
                    ? currentStats.duration * mods.durationMultiplier
                    : 2.2f;
                int totalPierce = currentStats.pierceCount + Mathf.Max(0, mods.techBonuses.extraKunaiPierce);
                Sprite spr = IsEvolved && Data.evoProjectileSprite != null
                    ? Data.evoProjectileSprite
                    : Data.projectileSprite;

                proj.Launch(
                    world,
                    origin,
                    aimDir,
                    speed,
                    dmg,
                    currentStats.knockbackForce,
                    totalPierce,
                    area,
                    lifetime,
                    spr,
                    IsEvolved,
                    false);

                if (sfxCooldownTimer <= 0f)
                {
                    sfxCooldownTimer = IsEvolved ? 0.14f : 0.08f;
                    if (SurvivorIO.Juice.ProceduralAudioManager.Instance != null)
                    {
                        SurvivorIO.Juice.ProceduralAudioManager.Instance.PlayWeaponSfx(Data.id);
                    }
                    else
                    {
                        GameEvents.RaiseCombatSfxRequested(CombatSfxId.WeaponFire);
                    }
                }
            }
        }

        private Vector2 ResolveAimDirection(Vector2 origin)
        {
            IDamageable nearest = world.FindNearestEnemy(origin, AutoTargetRange);
            if (nearest != null && nearest.IsAlive)
            {
                Vector2 delta = nearest.WorldPosition - origin;
                if (delta.sqrMagnitude > 0.0001f)
                {
                    lastAimDirection = delta.normalized;
                    return lastAimDirection;
                }
            }

            Vector2 facing = player.FacingDirection;
            if (facing.sqrMagnitude > 0.0001f)
            {
                lastAimDirection = facing.normalized;
            }

            return lastAimDirection;
        }
    }
}
