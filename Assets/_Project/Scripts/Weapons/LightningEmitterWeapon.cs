using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class LightningEmitterWeapon : IWeaponController
    {
        private const float StrikeSearchRadius = 15.5f;
        private const float BaseSplashRadius = 1.45f;
        private const float MaxSplashRadius = 3.2f;
        private const float MaxAreaScale = 1.90f;
        private const float DefaultNormalCooldown = 2.6f;
        private const float DefaultEvoCooldown = 1.25f;
        private const float MinCooldown = 0.45f;
        private const float RetryNoTargetDelay = 0.25f;
        private const int MaxStrikes = 7;

        private static readonly Color NormalBoltSparkColor = new Color(0.55f, 0.92f, 1f, 1f);
        private static readonly Color EvoBoltSparkColor = new Color(1f, 0.90f, 0.35f, 1f);

        private readonly IDamageable[] targetBuffer = new IDamageable[16];
        private readonly Collider2D[] splashBuffer = new Collider2D[24];
        private ContactFilter2D enemyFilter;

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

            enemyFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = GameLayers.EnemyMask,
                useTriggers = true
            };

            SetLevel(1, false);
            cooldownTimer = 0.4f;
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
            if (Data == null || player == null || world == null)
            {
                return;
            }

            cooldownTimer -= dt;
            if (cooldownTimer > 0f)
            {
                return;
            }

            PlayerStatModifiers mods = player.StatModifiers;
            int totalBolts = Mathf.Max(1, currentStats.projectileCount) + Mathf.Clamp(mods.techBonuses.extraLightningBolts, 0, 2);
            int boltCount = Mathf.Clamp(totalBolts, 1, Mathf.Min(MaxStrikes, targetBuffer.Length));
            int found = world.FindRandomEnemiesInRadius(player.Position, StrikeSearchRadius, targetBuffer, boltCount);

            if (found <= 0)
            {
                // Fallback to FindNearestEnemy so SupplyCrates or edge-of-screen targets are still struck
                IDamageable fallbackTarget = world.FindNearestEnemy(player.Position, StrikeSearchRadius);
                if (fallbackTarget != null && fallbackTarget.IsAlive)
                {
                    targetBuffer[0] = fallbackTarget;
                    found = 1;
                }
            }

            if (found <= 0)
            {
                cooldownTimer = RetryNoTargetDelay;
                return;
            }

            float directDamage = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier));
            float splashDamage = directDamage * (IsEvolved ? 0.75f : 0.55f);
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float techAreaMult = 1f + Mathf.Clamp(mods.techBonuses.lightningAreaBonus, 0f, 0.45f);
            float areaScale = Mathf.Clamp((currentStats.areaScale > 0f ? currentStats.areaScale : (IsEvolved ? 1.35f : 1.0f)) * areaMult * techAreaMult, 0.6f, MaxAreaScale);
            float splashRadius = Mathf.Clamp(BaseSplashRadius * areaScale, 0.8f, MaxSplashRadius);
            float knockback = currentStats.knockbackForce;
            Sprite boltSprite = IsEvolved && Data.evoProjectileSprite != null
                ? Data.evoProjectileSprite
                : Data.projectileSprite;
            Color sparkColor = IsEvolved ? EvoBoltSparkColor : NormalBoltSparkColor;

            bool struckAny = false;
            using (DamageAttribution.Push("Lightning Emitter"))
            {
                for (int i = 0; i < found; i++)
                {
                    IDamageable primary = targetBuffer[i];
                    targetBuffer[i] = null;

                    if (primary == null || !primary.IsAlive)
                    {
                        continue;
                    }

                    Vector2 strikePos = primary.WorldPosition;
                    primary.TakeDamage(directDamage, Vector2.zero, false);

                    ApplySplashDamage(strikePos, splashRadius, splashDamage, knockback, primary);
                    SpawnStrikeVfx(strikePos, areaScale, boltSprite);
                    GameEvents.RaiseBurstVfxRequested(strikePos, sparkColor, IsEvolved ? 6 : 4, IsEvolved ? 0.95f : 0.75f);
                    struckAny = true;
                }
            }

            if (struckAny)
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

            float baseCd = currentStats.cooldown > 0f
                ? currentStats.cooldown
                : (IsEvolved ? DefaultEvoCooldown : DefaultNormalCooldown);
            float cdMult = Mathf.Max(WeaponManager.MinCooldownMultiplier, mods.cooldownMultiplier);
            cooldownTimer = Mathf.Max(MinCooldown, baseCd * cdMult);
        }

        public void Cleanup()
        {
            for (int i = 0; i < targetBuffer.Length; i++)
            {
                targetBuffer[i] = null;
            }
        }

        private void ApplySplashDamage(Vector2 center, float radius, float splashDamage, float knockback, IDamageable primaryTarget)
        {
            int count = Physics2D.OverlapCircle(center, radius, enemyFilter, splashBuffer);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = splashBuffer[i];
                splashBuffer[i] = null;

                if (col == null || !col.TryGetComponent<IDamageable>(out IDamageable other) || !other.IsAlive)
                {
                    continue;
                }

                if (ReferenceEquals(other, primaryTarget))
                {
                    continue;
                }

                Vector2 kbVec = Vector2.zero;
                if (knockback > 0f)
                {
                    Vector2 delta = other.WorldPosition - center;
                    if (delta.sqrMagnitude > 0.0001f)
                    {
                        kbVec = delta.normalized * knockback;
                    }
                }

                other.TakeDamage(splashDamage, kbVec, false);
            }
        }

        private void SpawnStrikeVfx(Vector2 strikePos, float areaScale, Sprite boltSprite)
        {
            if (Data.projectilePrefab == null)
            {
                return;
            }

            GameObject go = world.SpawnPooled(
                Data.projectilePrefab,
                new Vector3(strikePos.x, strikePos.y, 0f),
                Quaternion.identity);

            if (go != null)
            {
                if (go.TryGetComponent<LightningStrikeVFX>(out LightningStrikeVFX vfx))
                {
                    vfx.Play(world, strikePos, areaScale, boltSprite, IsEvolved);
                }
                else
                {
                    world.ReleasePooled(go);
                }
            }
        }
    }
}
