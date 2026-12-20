using System.Collections.Generic;
using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class GuardianWeapon : IWeaponController
    {
        private const float BaseOrbitRadius = 2.35f;
        private const float MaxOrbitRadius = 4.2f;
        private const float MaxBladeScale = 1.65f;
        private const float MaxAngularSpeedRad = 7.5f;
        private const float DefaultNormalAngularSpeed = 3.4f;
        private const float DefaultEvoAngularSpeed = 5.4f;
        private const float DefaultActiveDuration = 4.0f;
        private const float MaxActiveDuration = 7.5f;
        private const float DefaultCooldownDuration = 3.0f;
        private const float MinCooldownDuration = 0.5f;
        private const float FadeTransitionDuration = 0.22f;
        private const int MaxBladeCount = 6;
        private const int EvoMinimumBladeCount = 6;

        private readonly List<GuardianBlade> activeBlades = new List<GuardianBlade>(8);

        private IPlayerContext player;
        private ICombatWorld world;
        private WeaponLevelStats currentStats;

        private bool bladesActive;
        private float stateTimer;
        private float activeElapsed;
        private float orbitAngleRad;
        private float lastConfiguredDamage;
        private float lastConfiguredArea;
        private float lastConfiguredKnockback;

        public WeaponDataSO Data { get; private set; }
        public int CurrentLevel { get; private set; }
        public bool IsEvolved { get; private set; }

        public void Initialize(WeaponDataSO data, IPlayerContext playerContext, ICombatWorld combatWorld)
        {
            Data = data;
            player = playerContext;
            world = combatWorld;
            orbitAngleRad = 0f;

            SetLevel(1, false);
            ActivateBlades();
        }

        public void SetLevel(int level, bool isEvolved)
        {
            if (IsEvolved)
            {
                return;
            }

            int prevLevel = CurrentLevel;
            IsEvolved = isEvolved;
            CurrentLevel = isEvolved ? WeaponManager.EvoLevel : Mathf.Clamp(level, 1, WeaponManager.MaxNormalLevel);
            currentStats = Data != null ? Data.GetStats(CurrentLevel, IsEvolved) : default;

            if (IsEvolved)
            {
                // Defender EVO: permanent active orbit with zero downtime
                if (!bladesActive)
                {
                    ActivateBlades();
                }
                else
                {
                    SyncBladeCountAndStats();
                }
            }
            else if (bladesActive)
            {
                SyncBladeCountAndStats();
            }
            else if (CurrentLevel > prevLevel && player != null && world != null)
            {
                // Wake blades immediately when upgraded so the player feels the level-up right away
                ActivateBlades();
            }
        }

        public void TickWeapon(float dt)
        {
            if (Data == null || Data.projectilePrefab == null || player == null || world == null)
            {
                return;
            }

            PlayerStatModifiers mods = player.StatModifiers;

            if (IsEvolved)
            {
                if (!bladesActive || activeBlades.Count == 0)
                {
                    ActivateBlades();
                }

                RefreshDynamicModifiersIfChanged(in mods);
                activeElapsed += dt;
                float scaleFactor = Mathf.Clamp01(activeElapsed / FadeTransitionDuration);
                UpdateBladePositions(dt, scaleFactor, in mods);
                return;
            }

            if (bladesActive)
            {
                RefreshDynamicModifiersIfChanged(in mods);
                stateTimer -= dt;
                activeElapsed += dt;

                float fadeIn = Mathf.Clamp01(activeElapsed / FadeTransitionDuration);
                float fadeOut = Mathf.Clamp01(stateTimer / FadeTransitionDuration);
                float scaleFactor = Mathf.Min(fadeIn, fadeOut);

                UpdateBladePositions(dt, scaleFactor, in mods);

                if (stateTimer <= 0f)
                {
                    DeactivateBlades();
                    float baseCd = currentStats.cooldown > 0f ? currentStats.cooldown : DefaultCooldownDuration;
                    float cdMult = Mathf.Max(WeaponManager.MinCooldownMultiplier, mods.cooldownMultiplier);
                    stateTimer = Mathf.Max(MinCooldownDuration, baseCd * cdMult);
                }
            }
            else
            {
                stateTimer -= dt;
                if (stateTimer <= 0f)
                {
                    ActivateBlades();
                }
            }
        }

        public void Cleanup()
        {
            DeactivateBlades();
        }

        private void ActivateBlades()
        {
            if (Data == null || Data.projectilePrefab == null || player == null || world == null)
            {
                return;
            }

            bladesActive = true;
            activeElapsed = 0f;

            PlayerStatModifiers mods = player.StatModifiers;
            float baseDuration = currentStats.duration > 0f ? currentStats.duration : DefaultActiveDuration;
            float durMult = Mathf.Clamp(mods.durationMultiplier > 0f ? mods.durationMultiplier : 1f, 0.25f, WeaponManager.MaxDurationMultiplier);
            stateTimer = Mathf.Clamp(baseDuration * durMult, 1.0f, MaxActiveDuration);

            SyncBladeCountAndStats();
            if (SurvivorIO.Juice.ProceduralAudioManager.Instance != null)
            {
                SurvivorIO.Juice.ProceduralAudioManager.Instance.PlayWeaponSfx(Data.id);
            }
            else
            {
                GameEvents.RaiseCombatSfxRequested(CombatSfxId.WeaponFire);
            }
        }

        private void DeactivateBlades()
        {
            for (int i = 0; i < activeBlades.Count; i++)
            {
                GuardianBlade blade = activeBlades[i];
                if (blade != null)
                {
                    if (world != null)
                    {
                        world.ReleasePooled(blade.gameObject);
                    }
                    else
                    {
                        blade.gameObject.SetActive(false);
                    }
                }
            }

            activeBlades.Clear();
            bladesActive = false;
        }

        private void SyncBladeCountAndStats()
        {
            if (Data == null || Data.projectilePrefab == null || player == null || world == null)
            {
                return;
            }

            // Prune any externally deactivated or destroyed blade references before syncing
            for (int i = activeBlades.Count - 1; i >= 0; i--)
            {
                if (activeBlades[i] == null || !activeBlades[i].gameObject.activeInHierarchy)
                {
                    activeBlades.RemoveAt(i);
                }
            }

            int rawDesired = IsEvolved
                ? Mathf.Max(EvoMinimumBladeCount, currentStats.projectileCount)
                : Mathf.Max(1, currentStats.projectileCount);
            int desiredCount = Mathf.Clamp(rawDesired, 1, MaxBladeCount);

            Vector2 center = player.Position;

            while (activeBlades.Count < desiredCount)
            {
                GameObject go = world.SpawnPooled(
                    Data.projectilePrefab,
                    new Vector3(center.x, center.y, 0f),
                    Quaternion.identity);

                if (go == null)
                {
                    break;
                }

                if (go.TryGetComponent<GuardianBlade>(out GuardianBlade blade))
                {
                    activeBlades.Add(blade);
                }
                else
                {
                    world.ReleasePooled(go);
                    break;
                }
            }

            while (activeBlades.Count > desiredCount)
            {
                int lastIdx = activeBlades.Count - 1;
                GuardianBlade blade = activeBlades[lastIdx];
                activeBlades.RemoveAt(lastIdx);
                if (blade != null)
                {
                    world.ReleasePooled(blade.gameObject);
                }
            }

            PlayerStatModifiers mods = player.StatModifiers;
            ApplyStatsToAllBlades(in mods);
        }

        private void RefreshDynamicModifiersIfChanged(in PlayerStatModifiers mods)
        {
            float dmg = currentStats.damage * mods.damageMultiplier;
            float area = GetEffectiveBladeScale(in mods);
            float kb = GetEffectiveKnockback(in mods);
            if (!Mathf.Approximately(dmg, lastConfiguredDamage)
                || !Mathf.Approximately(area, lastConfiguredArea)
                || !Mathf.Approximately(kb, lastConfiguredKnockback))
            {
                ApplyStatsToAllBlades(in mods);
            }
        }

        private void ApplyStatsToAllBlades(in PlayerStatModifiers mods)
        {
            float dmg = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier));
            float area = GetEffectiveBladeScale(in mods);
            float knockback = GetEffectiveKnockback(in mods);
            Sprite bladeSprite = IsEvolved && Data.evoProjectileSprite != null
                ? Data.evoProjectileSprite
                : Data.projectileSprite;

            lastConfiguredDamage = dmg;
            lastConfiguredArea = area;
            lastConfiguredKnockback = knockback;

            for (int i = 0; i < activeBlades.Count; i++)
            {
                if (activeBlades[i] != null)
                {
                    activeBlades[i].Configure(dmg, knockback, area, bladeSprite, IsEvolved);
                }
            }
        }

        private float GetEffectiveBladeScale(in PlayerStatModifiers mods)
        {
            float baseScale = currentStats.areaScale > 0f ? currentStats.areaScale : (IsEvolved ? 1.3f : 1.0f);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            return Mathf.Clamp(baseScale * areaMult, 0.45f, MaxBladeScale);
        }

        private float GetEffectiveKnockback(in PlayerStatModifiers mods)
        {
            float baseKnockback = currentStats.knockbackForce > 0f
                ? currentStats.knockbackForce
                : (IsEvolved ? 7.5f : 5.5f);
            return baseKnockback * (1f + Mathf.Clamp(mods.techBonuses.guardianKnockbackBonus, 0f, 0.60f));
        }

        private float GetAngularSpeedRad(in PlayerStatModifiers mods)
        {
            float speed = currentStats.projectileSpeed;
            float baseAngular;
            if (speed > 25f)
            {
                baseAngular = speed * Mathf.Deg2Rad;
            }
            else if (speed > 0f)
            {
                baseAngular = speed;
            }
            else
            {
                baseAngular = IsEvolved ? DefaultEvoAngularSpeed : DefaultNormalAngularSpeed;
            }

            return Mathf.Clamp(baseAngular * (1f + Mathf.Clamp(mods.techBonuses.guardianSpinBonus, 0f, 0.50f)), 1.5f, MaxAngularSpeedRad);
        }

        private void UpdateBladePositions(float dt, float scaleFactor, in PlayerStatModifiers mods)
        {
            // Verify blade integrity; resync if any blade was externally disabled/destroyed
            for (int i = activeBlades.Count - 1; i >= 0; i--)
            {
                if (activeBlades[i] == null || !activeBlades[i].gameObject.activeInHierarchy)
                {
                    activeBlades.RemoveAt(i);
                }
            }

            if (activeBlades.Count == 0 && bladesActive)
            {
                SyncBladeCountAndStats();
            }

            int count = activeBlades.Count;
            if (count <= 0)
            {
                return;
            }

            orbitAngleRad += GetAngularSpeedRad(in mods) * dt;
            if (orbitAngleRad > Mathf.PI * 2f)
            {
                orbitAngleRad -= Mathf.PI * 2f;
            }

            float areaScale = currentStats.areaScale > 0f ? currentStats.areaScale : (IsEvolved ? 1.2f : 1.0f);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float orbitRadius = Mathf.Clamp(BaseOrbitRadius * Mathf.Lerp(1f, areaScale, 0.45f) * Mathf.Lerp(1f, areaMult, 0.65f), 1.6f, MaxOrbitRadius);
            Vector2 center = player.Position;
            float step = (Mathf.PI * 2f) / count;

            for (int i = 0; i < count; i++)
            {
                float angle = orbitAngleRad + step * i;
                Vector2 bladePos = new Vector2(
                    center.x + Mathf.Cos(angle) * orbitRadius,
                    center.y + Mathf.Sin(angle) * orbitRadius);

                activeBlades[i].TickBlade(bladePos, center, dt, scaleFactor);
            }
        }
    }
}
