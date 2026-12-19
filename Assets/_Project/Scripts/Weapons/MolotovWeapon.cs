using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class MolotovWeapon : IWeaponController
    {
        private const float DefaultNormalCooldown = 3.4f;
        private const float DefaultEvoCooldown = 2.8f;
        private const float DefaultNormalDuration = 4.0f;
        private const float DefaultEvoDuration = 5.2f;
        private const float MinRingRadius = 2.4f;
        private const float MaxRingRadius = 4.2f;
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
            SpawnFireRing(in mods);

            float baseCd = currentStats.cooldown > 0f
                ? currentStats.cooldown
                : (IsEvolved ? DefaultEvoCooldown : DefaultNormalCooldown);
            cooldownTimer = Mathf.Max(0.35f, baseCd * mods.cooldownMultiplier);
        }

        public void Cleanup()
        {
            cooldownTimer = 0f;
        }

        private void SpawnFireRing(in PlayerStatModifiers mods)
        {
            Vector2 center = player.Position;
            int count = IsEvolved
                ? Mathf.Max(EvoMinimumPuddleCount, currentStats.projectileCount)
                : Mathf.Max(1, currentStats.projectileCount);

            float techDmgMult = 1f + Mathf.Max(0f, mods.techBonuses.fireAndBrickDamageBonus);
            float techAreaMult = 1f + Mathf.Max(0f, mods.techBonuses.fireAndBrickAreaBonus);

            float dmg = currentStats.damage * mods.damageMultiplier * techDmgMult;
            float baseArea = currentStats.areaScale > 0f ? currentStats.areaScale : (IsEvolved ? 1.45f : 1.0f);
            float area = baseArea * mods.areaMultiplier * techAreaMult;
            float baseDur = currentStats.duration > 0f
                ? currentStats.duration
                : (IsEvolved ? DefaultEvoDuration : DefaultNormalDuration);
            float duration = baseDur * mods.durationMultiplier;

            float slowMult = IsEvolved
                ? (currentStats.slowMultiplier > 0f ? currentStats.slowMultiplier : 0.78f)
                : 0f;
            float slowDur = IsEvolved
                ? ((currentStats.slowDuration > 0f ? currentStats.slowDuration : 0.85f) * mods.durationMultiplier)
                : 0f;

            bool hasDistinctEvoSprite = IsEvolved && Data.evoProjectileSprite != null;
            Sprite zoneSprite = hasDistinctEvoSprite ? Data.evoProjectileSprite : Data.projectileSprite;

            float stepRad = (Mathf.PI * 2f) / count;
            float baseRingRadius = IsEvolved ? 3.25f : Mathf.Lerp(MinRingRadius, MaxRingRadius, 0.45f);
            Color igniteColor = IsEvolved ? EvoIgniteSparkColor : NormalIgniteSparkColor;
            bool spawnedAny = false;

            for (int i = 0; i < count; i++)
            {
                float angle = ringAngleOffsetRad + i * stepRad;
                if (!IsEvolved)
                {
                    angle += Random.Range(-0.22f, 0.22f);
                }

                float radius = IsEvolved
                    ? Mathf.Clamp(baseRingRadius * Mathf.Lerp(1f, mods.areaMultiplier, 0.25f), MinRingRadius, MaxRingRadius)
                    : Random.Range(MinRingRadius, MaxRingRadius);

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
