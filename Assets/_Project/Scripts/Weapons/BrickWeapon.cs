using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class BrickWeapon : IWeaponController
    {
        private const float DefaultNormalCooldown = 2.1f;
        private const float DefaultEvoCooldown = 2.3f;
        private const float MinCooldown = 0.45f;
        private const float DefaultLobUpSpeed = 12.2f;
        private const float DefaultEvoRadialSpeed = 11.5f;
        private const float MaxBrickSpeed = 16.0f;
        private const float MaxAreaScale = 1.65f;
        private const float MaxLifetime = 3.2f;
        private const float DefaultGravity = 26f;
        private const float HorizontalFanStep = 1.65f;
        private const float TargetLeadRange = 12f;
        private const int MaxNormalCount = 5;
        private const int EvoRadialCount = 8;
        private const int EvoPierceCount = 999;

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
            cooldownTimer = 0.3f;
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
                FireEvoRadialRing(in mods);
            }
            else
            {
                FireNormalLobFan(in mods);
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
        }

        private void FireNormalLobFan(in PlayerStatModifiers mods)
        {
            Vector2 origin = player.Position;
            int count = Mathf.Clamp(Mathf.Max(1, currentStats.projectileCount), 1, MaxNormalCount);

            float techDmgMult = 1f + Mathf.Clamp(mods.techBonuses.fireAndBrickDamageBonus, 0f, 0.60f);
            float techAreaMult = 1f + Mathf.Clamp(mods.techBonuses.fireAndBrickAreaBonus, 0f, 0.40f);
            float speedMult = Mathf.Clamp(mods.projectileSpeedMultiplier > 0f ? mods.projectileSpeedMultiplier : 1f, 0.25f, WeaponManager.MaxProjectileSpeedMultiplier);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float durMult = Mathf.Clamp(mods.durationMultiplier > 0f ? mods.durationMultiplier : 1f, 0.25f, WeaponManager.MaxDurationMultiplier);

            float dmg = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier) * techDmgMult);
            float area = Mathf.Clamp((currentStats.areaScale > 0f ? currentStats.areaScale : 1.0f) * areaMult * techAreaMult, 0.4f, MaxAreaScale);
            float upSpeed = Mathf.Clamp((currentStats.projectileSpeed > 0f ? currentStats.projectileSpeed : DefaultLobUpSpeed) * Mathf.Lerp(1f, speedMult, 0.5f), 8f, MaxBrickSpeed);
            float lifetime = Mathf.Clamp((currentStats.duration > 0f ? currentStats.duration : 2.4f) * durMult, 1.0f, MaxLifetime);
            float knockback = currentStats.knockbackForce > 0f ? currentStats.knockbackForce : 4.2f;
            int pierce = Mathf.Clamp(Mathf.Max(1, currentStats.pierceCount), 1, 10);
            Sprite spr = Data.projectileSprite;

            // Gentle horizontal lead toward nearest enemy so Lv.1 single bricks reliably connect on side approaches
            float targetLeadVx = 0f;
            IDamageable nearest = world.FindNearestEnemy(origin, TargetLeadRange);
            if (nearest != null && nearest.IsAlive)
            {
                float dx = nearest.WorldPosition.x - origin.x;
                targetLeadVx = Mathf.Clamp(dx * 0.48f, -3.2f, 3.2f);
            }

            float halfIndex = (count - 1) * 0.5f;
            bool firedAny = false;

            for (int i = 0; i < count; i++)
            {
                float fanOffset = i - halfIndex;
                float vx = targetLeadVx + fanOffset * HorizontalFanStep + Random.Range(-0.35f, 0.35f);
                float vy = upSpeed + Random.Range(-0.55f, 0.75f);
                Vector2 initialVel = new Vector2(vx, vy);

                GameObject go = world.SpawnPooled(
                    Data.projectilePrefab,
                    new Vector3(origin.x, origin.y + 0.2f, 0f),
                    Quaternion.identity);

                if (go == null)
                {
                    continue;
                }

                if (go.TryGetComponent<BrickProjectile>(out BrickProjectile proj))
                {
                    proj.Launch(
                        world,
                        new Vector2(origin.x, origin.y + 0.2f),
                        initialVel,
                        DefaultGravity,
                        dmg,
                        knockback,
                        pierce,
                        area,
                        lifetime,
                        spr,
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

        private void FireEvoRadialRing(in PlayerStatModifiers mods)
        {
            Vector2 origin = player.Position;
            int count = Mathf.Clamp(Mathf.Max(EvoRadialCount, currentStats.projectileCount), 4, EvoRadialCount);

            float techDmgMult = 1f + Mathf.Clamp(mods.techBonuses.fireAndBrickDamageBonus, 0f, 0.60f);
            float techAreaMult = 1f + Mathf.Clamp(mods.techBonuses.fireAndBrickAreaBonus, 0f, 0.40f);
            float speedMult = Mathf.Clamp(mods.projectileSpeedMultiplier > 0f ? mods.projectileSpeedMultiplier : 1f, 0.25f, WeaponManager.MaxProjectileSpeedMultiplier);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float durMult = Mathf.Clamp(mods.durationMultiplier > 0f ? mods.durationMultiplier : 1f, 0.25f, WeaponManager.MaxDurationMultiplier);

            float dmg = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier) * techDmgMult);
            float area = Mathf.Clamp((currentStats.areaScale > 0f ? currentStats.areaScale : 1.35f) * areaMult * techAreaMult, 0.45f, MaxAreaScale);
            float radialSpeed = Mathf.Clamp((currentStats.projectileSpeed > 0f ? currentStats.projectileSpeed : DefaultEvoRadialSpeed) * speedMult, 6f, MaxBrickSpeed);
            float lifetime = Mathf.Clamp((currentStats.duration > 0f ? currentStats.duration : 2.1f) * durMult, 1.0f, MaxLifetime);
            float knockback = currentStats.knockbackForce > 0f ? currentStats.knockbackForce : 7.0f;
            int pierce = Mathf.Max(EvoPierceCount, currentStats.pierceCount);
            Sprite spr = Data.evoProjectileSprite != null ? Data.evoProjectileSprite : Data.projectileSprite;

            float stepRad = (Mathf.PI * 2f) / count;
            bool firedAny = false;

            for (int i = 0; i < count; i++)
            {
                float angle = i * stepRad;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

                GameObject go = world.SpawnPooled(
                    Data.projectilePrefab,
                    new Vector3(origin.x, origin.y, 0f),
                    Quaternion.identity);

                if (go == null)
                {
                    continue;
                }

                if (go.TryGetComponent<BrickProjectile>(out BrickProjectile proj))
                {
                    proj.Launch(
                        world,
                        origin,
                        dir * radialSpeed,
                        0f,
                        dmg,
                        knockback,
                        pierce,
                        area,
                        lifetime,
                        spr,
                        true);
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
