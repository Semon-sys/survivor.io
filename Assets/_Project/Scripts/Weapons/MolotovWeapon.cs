using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class MolotovWeapon : IWeaponController
    {
        private const float DefaultNormalCooldown = 3.4f;
        private const float DefaultEvoCooldown = 2.8f;
        private const float MinCooldown = 0.65f;
        private const float DefaultNormalDuration = 4.0f;
        private const float DefaultEvoDuration = 5.2f;
        private const float MaxDuration = 6.0f;
        private const float MaxAreaScale = 1.75f;
        private const float MinRingRadius = 2.2f;
        private const float MaxRingRadius = 4.2f;
        private const int MaxPuddleCount = 8;
        private const int EvoMinimumPuddleCount = 6;

        private static readonly Color NormalIgniteSparkColor = new Color(1f, 0.56f, 0.16f, 1f);
        private static readonly Color EvoIgniteSparkColor = new Color(0.28f, 0.85f, 1f, 1f);

        private IPlayerContext player;
        private ICombatWorld world;
        private WeaponLevelStats currentStats;
        private float cooldownTimer;
        private float ringAngleOffsetRad;

        public WeaponDataSO Data { get; private set; }
        public int CurrentLevel { get; private set; }
        public bool IsEvolved { get; private set; }

        public void Initialize(WeaponDataSO data, IPlayerContext playerContext, ICombatWorld combatWorld)
        {
            Data = data;
            player = playerContext;
            world = combatWorld;
            ringAngleOffsetRad = 0f;
            SetLevel(1, false);
            cooldownTimer = 0.45f;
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
            SpawnFireRing(in mods);

            float baseCd = currentStats.cooldown > 0f
                ? currentStats.cooldown
                : (IsEvolved ? DefaultEvoCooldown : DefaultNormalCooldown);
            float cdMult = Mathf.Max(WeaponManager.MinCooldownMultiplier, mods.cooldownMultiplier);
            cooldownTimer = Mathf.Max(MinCooldown, baseCd * cdMult);
        }

        public void Cleanup()
        {
            cooldownTimer = 0f;
        }

        private void SpawnFireRing(in PlayerStatModifiers mods)
        {
            Vector2 center = player.Position;
            int rawCount = IsEvolved
                ? Mathf.Max(EvoMinimumPuddleCount, currentStats.projectileCount)
                : Mathf.Max(1, currentStats.projectileCount);
            int count = Mathf.Clamp(rawCount, 1, MaxPuddleCount);

            float techDmgMult = 1f + Mathf.Clamp(mods.techBonuses.fireAndBrickDamageBonus, 0f, 0.60f);
            float techAreaMult = 1f + Mathf.Clamp(mods.techBonuses.fireAndBrickAreaBonus, 0f, 0.40f);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float durMult = Mathf.Clamp(mods.durationMultiplier > 0f ? mods.durationMultiplier : 1f, 0.25f, WeaponManager.MaxDurationMultiplier);

            float dmg = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier) * techDmgMult);
            float baseArea = currentStats.areaScale > 0f ? currentStats.areaScale : (IsEvolved ? 1.45f : 1.0f);
            float area = Mathf.Clamp(baseArea * areaMult * techAreaMult, 0.5f, MaxAreaScale);
            float baseDur = currentStats.duration > 0f
                ? currentStats.duration
                : (IsEvolved ? DefaultEvoDuration : DefaultNormalDuration);
            float duration = Mathf.Clamp(baseDur * durMult, 1.0f, MaxDuration);

            float slowMult = IsEvolved
                ? (currentStats.slowMultiplier > 0f ? currentStats.slowMultiplier : 0.78f)
                : 0f;
            float slowDur = IsEvolved
                ? Mathf.Clamp((currentStats.slowDuration > 0f ? currentStats.slowDuration : 0.85f) * durMult, 0.25f, 2.5f)
                : 0f;

            bool hasDistinctEvoSprite = IsEvolved && Data.evoProjectileSprite != null;
            Sprite zoneSprite = hasDistinctEvoSprite ? Data.evoProjectileSprite : Data.projectileSprite;

            float stepRad = (Mathf.PI * 2f) / count;
            float baseRingRadius = IsEvolved ? 3.25f : Mathf.Lerp(MinRingRadius, MaxRingRadius, 0.45f);
            Color igniteColor = IsEvolved ? EvoIgniteSparkColor : NormalIgniteSparkColor;
            bool spawnedAny = false;

            // Aim first puddle toward nearest enemy on early levels so Lv.1-2 Molotov reliably scorches threats
            bool hasNearestAim = false;
            float nearestAngle = ringAngleOffsetRad;
            float nearestDist = baseRingRadius;
            if (!IsEvolved && count <= 3)
            {
                IDamageable nearest = world.FindNearestEnemy(center, MaxRingRadius + 3.5f);
                if (nearest != null && nearest.IsAlive)
                {
                    Vector2 toNearest = nearest.WorldPosition - center;
                    float mag = toNearest.magnitude;
                    if (mag > 0.1f)
                    {
                        hasNearestAim = true;
                        nearestAngle = Mathf.Atan2(toNearest.y, toNearest.x);
                        nearestDist = Mathf.Clamp(mag, 1.5f, MaxRingRadius);
                    }
                }
            }

            for (int i = 0; i < count; i++)
            {
                float angle;
                float radius;
                if (i == 0 && hasNearestAim)
                {
                    angle = nearestAngle;
                    radius = nearestDist;
                }
                else
                {
                    angle = (hasNearestAim ? nearestAngle : ringAngleOffsetRad) + i * stepRad;
                    if (!IsEvolved)
                    {
                        angle += Random.Range(-0.22f, 0.22f);
                    }

                    radius = IsEvolved
                        ? Mathf.Clamp(baseRingRadius * Mathf.Lerp(1f, areaMult, 0.25f), MinRingRadius, MaxRingRadius)
                        : Random.Range(MinRingRadius, MaxRingRadius);
                }

                Vector2 spawnPos = new Vector2(
                    center.x + Mathf.Cos(angle) * radius,
                    center.y + Mathf.Sin(angle) * radius);

                GameObject go = world.SpawnPooled(
                    Data.projectilePrefab,
                    new Vector3(spawnPos.x, spawnPos.y, 0f),
                    Quaternion.identity);

                if (go == null)
                {
                    continue;
                }

                if (go.TryGetComponent<FireZoneEffect>(out FireZoneEffect zone))
                {
                    zone.Ignite(
                        world,
                        spawnPos,
                        dmg,
                        area,
                        duration,
                        slowMult,
                        slowDur,
                        zoneSprite,
                        IsEvolved,
                        hasDistinctEvoSprite);
                    GameEvents.RaiseBurstVfxRequested(spawnPos, igniteColor, IsEvolved ? 5 : 4, IsEvolved ? 0.9f : 0.75f);
                    spawnedAny = true;
                }
                else
                {
                    world.ReleasePooled(go);
                }
            }

            ringAngleOffsetRad += 0.5235988f; // 30 deg stagger between waves
            if (ringAngleOffsetRad > Mathf.PI * 2f)
            {
                ringAngleOffsetRad -= Mathf.PI * 2f;
            }

            if (spawnedAny)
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
