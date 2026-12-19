using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class SoccerBallWeapon : IWeaponController
    {
        private const float AutoTargetRange = 16f;
        private const float DefaultNormalCooldown = 2.6f;
        private const float DefaultEvoCooldown = 1.9f;
        private const float DefaultNormalSpeed = 10.5f;
        private const float DefaultEvoSpeed = 15.0f;
        private const float DefaultDuration = 4.2f;
        private const float FanSpreadDegrees = 22f;

        private IPlayerContext player;
        private ICombatWorld world;
        private WeaponLevelStats currentStats;
        private float cooldownTimer;

        public WeaponDataSO Data { get; private set; }
        public int CurrentLevel { get; private set; }
        public bool IsEvolved { get; private set; }

        public void Initialize(WeaponDataSO data, IPlayerContext playerContext, ICombatWorld combatWorld)
        {
            Data = data;
            player = playerContext;
            world = combatWorld;
            SetLevel(1, false);
            cooldownTimer = 0.25f;
        }

        public void SetLevel(int level, bool isEvolved)
        {
            CurrentLevel = level;
            IsEvolved = isEvolved;
            currentStats = Data != null ? Data.GetStats(level, isEvolved) : default;

            if (isEvolved)
            {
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

            cooldownTimer -= dt;
            if (cooldownTimer > 0f)
            {
                return;
            }

            PlayerStatModifiers mods = player.StatModifiers;
            FireVolley(in mods);

            float baseCd = currentStats.cooldown > 0f
                ? currentStats.cooldown
                : (IsEvolved ? DefaultEvoCooldown : DefaultNormalCooldown);
            cooldownTimer = Mathf.Max(0.25f, baseCd * mods.cooldownMultiplier);
        }

        public void Cleanup()
        {
            cooldownTimer = 0f;
        }

        private void FireVolley(in PlayerStatModifiers mods)
        {
            Vector2 origin = player.Position;
            int count = Mathf.Max(1, currentStats.projectileCount);

            float techDmgMult = 1f + Mathf.Max(0f, mods.techBonuses.soccerDamageBonus);
            float techDurBonus = Mathf.Max(0f, mods.techBonuses.soccerDurationBonus);
            float speedMult = mods.projectileSpeedMultiplier > 0f ? mods.projectileSpeedMultiplier : 1f;

            float dmg = currentStats.damage * mods.damageMultiplier * techDmgMult;
            float baseSpeed = currentStats.projectileSpeed > 0f
                ? currentStats.projectileSpeed
                : (IsEvolved ? DefaultEvoSpeed : DefaultNormalSpeed);
            float speed = baseSpeed * speedMult;
            float area = (currentStats.areaScale > 0f ? currentStats.areaScale : (IsEvolved ? 1.15f : 1.0f)) * mods.areaMultiplier;
            float baseDur = currentStats.duration > 0f ? currentStats.duration : DefaultDuration;
            float lifetime = (baseDur + techDurBonus) * mods.durationMultiplier;
            float knockback = currentStats.knockbackForce > 0f ? currentStats.knockbackForce : (IsEvolved ? 4.5f : 3.2f);
            Sprite spr = IsEvolved && Data.evoProjectileSprite != null
                ? Data.evoProjectileSprite
                : Data.projectileSprite;

            IDamageable nearest = world.FindNearestEnemy(origin, AutoTargetRange);
            bool hasTarget = nearest != null && nearest.IsAlive;
            Vector2 baseDir;
            if (hasTarget)
            {
                Vector2 delta = nearest.WorldPosition - origin;
                baseDir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.right;
            }
            else
            {
                float randRad = Random.Range(0f, Mathf.PI * 2f);
                baseDir = new Vector2(Mathf.Cos(randRad), Mathf.Sin(randRad));
            }

            float baseAngleDeg = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;
            float halfSpan = (count - 1) * 0.5f * FanSpreadDegrees;
            bool firedAny = false;

            for (int i = 0; i < count; i++)
            {
                float angleDeg = hasTarget
                    ? baseAngleDeg - halfSpan + i * FanSpreadDegrees
                    : baseAngleDeg + (360f / count) * i;
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

                GameObject go = world.SpawnPooled(
                    Data.projectilePrefab,
                    new Vector3(origin.x, origin.y, 0f),
                    Quaternion.identity);

                if (go == null)
                {
                    continue;
                }

                if (go.TryGetComponent<SoccerBallProjectile>(out SoccerBallProjectile proj))
                {
                    proj.Launch(
                        world,
                        Data.projectilePrefab,
                        origin,
                        dir,
                        speed,
                        dmg,
                        knockback,
                        area,
                        lifetime,
                        spr,
                        IsEvolved,
                        false);
                    firedAny = true;
                }
                else
                {
                    world.ReleasePooled(go);
                }
            }

            if (firedAny)
            {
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
}
