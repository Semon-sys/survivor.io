using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class BoomerangWeapon : IWeaponController
    {
        private const float AutoTargetRange = 15f;
        private const float DefaultNormalCooldown = 2.2f;
        private const float DefaultEvoCooldown = 2.0f;
        private const float MinCooldown = 0.55f;
        private const float DefaultNormalSpeed = 12.5f;
        private const float MaxBoomerangSpeed = 18.0f;
        private const float MaxAreaScale = 1.65f;
        private const float MaxSpiralRadiusCap = 4.8f;
        private const float DefaultNormalDuration = 2.25f;
        private const float DefaultEvoDuration = 3.2f;
        private const float MaxDuration = 4.5f;
        private const float BaseSpiralRadius = 4.3f;
        private const float DefaultEvoAngularSpeed = 5.4f;
        private const float MaxEvoAngularSpeed = 7.5f;
        private const float MultiThrowSpreadDeg = 28f;
        private const int MaxNormalCount = 4;
        private const int MaxEvoCount = 6;

        private readonly IDamageable[] targetBuffer = new IDamageable[8];

        private IPlayerContext player;
        private ICombatWorld world;
        private WeaponLevelStats currentStats;
        private float cooldownTimer;
        private float evoPhaseOffsetRad;

        public WeaponDataSO Data { get; private set; }
        public int CurrentLevel { get; private set; }
        public bool IsEvolved { get; private set; }

        public void Initialize(WeaponDataSO data, IPlayerContext playerContext, ICombatWorld combatWorld)
        {
            Data = data;
            player = playerContext;
            world = combatWorld;
            evoPhaseOffsetRad = 0f;
            SetLevel(1, false);
            cooldownTimer = 0.35f;
        }

        public void SetLevel(int level, bool isEvolved)
        {
            if (IsEvolved)
            {
                return;
            }

            IsEvolved = isEvolved;
            CurrentLevel = isEvolved ? WeaponManager.EvoLevel : Mathf.Clamp(level, 1, WeaponManager.MaxNormalLevel);
            currentStats = Data != null ? Data.GetStats(CurrentLevel, IsEvolved) : default;

            if (IsEvolved)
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
            if (IsEvolved)
            {
                FireEvoMagneticDarts(in mods);
            }
            else
            {
                FireNormalBoomerangs(in mods);
            }

            float baseCd = currentStats.cooldown > 0f
                ? currentStats.cooldown
                : (IsEvolved ? DefaultEvoCooldown : DefaultNormalCooldown);
            float cdMult = Mathf.Max(WeaponManager.MinCooldownMultiplier, mods.cooldownMultiplier);
            cooldownTimer = Mathf.Max(MinCooldown, baseCd * cdMult);
        }

        public void Cleanup()
        {
            cooldownTimer = 0f;
            for (int i = 0; i < targetBuffer.Length; i++)
            {
                targetBuffer[i] = null;
            }
        }

        private void FireNormalBoomerangs(in PlayerStatModifiers mods)
        {
            Vector2 origin = player.Position;
            int count = Mathf.Clamp(Mathf.Max(1, currentStats.projectileCount), 1, MaxNormalCount);

            float speedMult = Mathf.Clamp(mods.projectileSpeedMultiplier > 0f ? mods.projectileSpeedMultiplier : 1f, 0.25f, WeaponManager.MaxProjectileSpeedMultiplier);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float durMult = Mathf.Clamp(mods.durationMultiplier > 0f ? mods.durationMultiplier : 1f, 0.25f, WeaponManager.MaxDurationMultiplier);

            float dmg = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier));
            float speed = Mathf.Clamp((currentStats.projectileSpeed > 0f ? currentStats.projectileSpeed : DefaultNormalSpeed) * speedMult, 6f, MaxBoomerangSpeed);
            float area = Mathf.Clamp((currentStats.areaScale > 0f ? currentStats.areaScale : 1.0f) * areaMult, 0.4f, MaxAreaScale);
            float duration = Mathf.Clamp((currentStats.duration > 0f ? currentStats.duration : DefaultNormalDuration) * durMult, 1.2f, MaxDuration);
            float knockback = currentStats.knockbackForce > 0f ? currentStats.knockbackForce : 3.0f;
            Sprite spr = Data.projectileSprite;

            int queryCount = Mathf.Min(count, targetBuffer.Length);
            int foundTargets = world.FindRandomEnemiesInRadius(origin, AutoTargetRange, targetBuffer, queryCount);

            Vector2 fallbackDir = ResolveFallbackDirection(origin);
            float fallbackAngleDeg = Mathf.Atan2(fallbackDir.y, fallbackDir.x) * Mathf.Rad2Deg;
            float halfSpan = (count - 1) * 0.5f * MultiThrowSpreadDeg;
            bool firedAny = false;

            for (int i = 0; i < count; i++)
            {
                Vector2 aimDir;
                if (i < foundTargets && targetBuffer[i] != null && targetBuffer[i].IsAlive)
                {
                    Vector2 delta = targetBuffer[i].WorldPosition - origin;
                    aimDir = delta.sqrMagnitude > 0.0001f ? delta.normalized : fallbackDir;
                }
                else
                {
                    float angleDeg = fallbackAngleDeg - halfSpan + i * MultiThrowSpreadDeg;
                    float rad = angleDeg * Mathf.Deg2Rad;
                    aimDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                }

                GameObject go = world.SpawnPooled(
                    Data.projectilePrefab,
                    new Vector3(origin.x, origin.y, 0f),
                    Quaternion.identity);

                if (go == null)
                {
                    continue;
                }

                if (go.TryGetComponent<BoomerangProjectile>(out BoomerangProjectile proj))
                {
                    float curveSign = (i & 1) == 0 ? 1f : -1f;
                    proj.LaunchBoomerang(
                        world,
                        player,
                        origin,
                        aimDir,
                        speed,
                        dmg,
                        knockback,
                        area,
                        duration,
                        curveSign,
                        spr);
                    firedAny = true;
                }
                else
                {
                    world.ReleasePooled(go);
                }
            }

            for (int i = 0; i < foundTargets; i++)
            {
                targetBuffer[i] = null;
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

        private void FireEvoMagneticDarts(in PlayerStatModifiers mods)
        {
            Vector2 origin = player.Position;
            int totalDarts = Mathf.Clamp(Mathf.Max(2, currentStats.projectileCount), 2, MaxEvoCount);
            if ((totalDarts & 1) != 0)
            {
                totalDarts = Mathf.Min(MaxEvoCount, totalDarts + 1);
            }

            float speedMult = Mathf.Clamp(mods.projectileSpeedMultiplier > 0f ? mods.projectileSpeedMultiplier : 1f, 0.25f, WeaponManager.MaxProjectileSpeedMultiplier);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float durMult = Mathf.Clamp(mods.durationMultiplier > 0f ? mods.durationMultiplier : 1f, 0.25f, WeaponManager.MaxDurationMultiplier);

            float dmg = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier));
            float area = Mathf.Clamp((currentStats.areaScale > 0f ? currentStats.areaScale : 1.25f) * areaMult, 0.45f, MaxAreaScale);
            float duration = Mathf.Clamp((currentStats.duration > 0f ? currentStats.duration : DefaultEvoDuration) * durMult, 1.5f, MaxDuration);
            float knockback = currentStats.knockbackForce > 0f ? currentStats.knockbackForce : 4.2f;
            float maxRadius = Mathf.Clamp(BaseSpiralRadius * Mathf.Lerp(1f, area, 0.45f), 2.0f, MaxSpiralRadiusCap);
            float angularSpeed = Mathf.Clamp(
                (currentStats.projectileSpeed > 0f
                    ? Mathf.Clamp(currentStats.projectileSpeed * 0.45f, 3.8f, 7.2f)
                    : DefaultEvoAngularSpeed) * Mathf.Lerp(1f, speedMult, 0.5f),
                3.0f,
                MaxEvoAngularSpeed);
            Sprite spr = Data.evoProjectileSprite != null ? Data.evoProjectileSprite : Data.projectileSprite;

            int pairCount = totalDarts / 2;
            float pairStep = (Mathf.PI * 2f) / pairCount;
            bool firedAny = false;

            for (int p = 0; p < pairCount; p++)
            {
                float baseAngle = evoPhaseOffsetRad + p * pairStep;
                for (int side = 0; side < 2; side++)
                {
                    float dirSign = side == 0 ? 1f : -1f;
                    float startAngle = baseAngle + side * Mathf.PI;

                    GameObject go = world.SpawnPooled(
                        Data.projectilePrefab,
                        new Vector3(origin.x, origin.y, 0f),
                        Quaternion.identity);

                    if (go == null)
                    {
                        continue;
                    }

                    if (go.TryGetComponent<BoomerangProjectile>(out BoomerangProjectile proj))
                    {
                        proj.LaunchMagneticSpiral(
                            world,
                            player,
                            origin,
                            startAngle,
                            dirSign,
                            angularSpeed,
                            maxRadius,
                            dmg,
                            knockback,
                            area,
                            duration,
                            spr);
                        firedAny = true;
                    }
                    else
                    {
                        world.ReleasePooled(go);
                    }
                }
            }

            evoPhaseOffsetRad += 0.7853982f; // 45 deg rotation between waves
            if (evoPhaseOffsetRad > Mathf.PI * 2f)
            {
                evoPhaseOffsetRad -= Mathf.PI * 2f;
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

        private Vector2 ResolveFallbackDirection(Vector2 origin)
        {
            IDamageable nearest = world.FindNearestEnemy(origin, AutoTargetRange);
            if (nearest != null && nearest.IsAlive)
            {
                Vector2 delta = nearest.WorldPosition - origin;
                if (delta.sqrMagnitude > 0.0001f)
                {
                    return delta.normalized;
                }
            }

            Vector2 facing = player.FacingDirection;
            return facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        }
    }
}
