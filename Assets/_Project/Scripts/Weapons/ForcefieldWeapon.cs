using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class ForcefieldWeapon : IWeaponController
    {
        private const float BaseAuraRadius = 2.0f;
        private const float DefaultNormalCooldown = 0.5f;
        private const float DefaultEvoCooldown = 0.3f;
        private const float DefaultSpriteDiameter = 2.56f;

        private readonly Collider2D[] hitBuffer = new Collider2D[128];
        private ContactFilter2D enemyFilter;

        private IPlayerContext player;
        private ICombatWorld world;
        private WeaponLevelStats currentStats;

        private GameObject auraObject;
        private Transform auraTransform;
        private SpriteRenderer auraRenderer;
        private float cachedSpriteWorldDiameter = DefaultSpriteDiameter;

        private float tickTimer;
        private float pulsePhase;
        private float hitPulseBoost;
        private float sfxCooldownTimer;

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

            CreateAuraVisual();
            SetLevel(1, false);
            tickTimer = 0.1f;
        }

        public void SetLevel(int level, bool isEvolved)
        {
            CurrentLevel = level;
            IsEvolved = isEvolved;
            currentStats = Data != null ? Data.GetStats(level, isEvolved) : default;
            RefreshAuraSprite();
        }

        public void TickWeapon(float dt)
        {
            if (Data == null || player == null || world == null)
            {
                return;
            }

            PlayerStatModifiers mods = player.StatModifiers;
            float areaScale = currentStats.areaScale > 0f ? currentStats.areaScale : 1f;
            float techRadiusMult = 1f + Mathf.Max(0f, mods.techBonuses.forcefieldRadiusBonus);
            float radius = BaseAuraRadius * areaScale * mods.areaMultiplier * techRadiusMult;

            if (sfxCooldownTimer > 0f)
            {
                sfxCooldownTimer -= dt;
            }

            UpdateAuraVisual(dt, radius);

            tickTimer -= dt;
            if (tickTimer <= 0f)
            {
                ApplyAuraPulse(radius, in mods);
                hitPulseBoost = IsEvolved ? 0.09f : 0.06f;

                float baseCd = currentStats.cooldown > 0f
                    ? currentStats.cooldown
                    : (IsEvolved ? DefaultEvoCooldown : DefaultNormalCooldown);
                tickTimer = Mathf.Max(0.1f, baseCd * mods.cooldownMultiplier);
            }
        }

        public void Cleanup()
        {
            if (auraObject != null)
            {
                Object.Destroy(auraObject);
                auraObject = null;
                auraTransform = null;
                auraRenderer = null;
            }
        }

        private void CreateAuraVisual()
        {
            if (auraObject != null || player == null || player.PlayerTransform == null)
            {
                return;
            }

            auraObject = new GameObject("ForcefieldAura");
            auraTransform = auraObject.transform;
            auraTransform.SetParent(player.PlayerTransform, false);
            auraTransform.localPosition = Vector3.zero;

            auraRenderer = auraObject.AddComponent<SpriteRenderer>();
            auraRenderer.sortingOrder = -2;
        }

        private void RefreshAuraSprite()
        {
            if (auraRenderer == null || Data == null)
            {
                return;
            }

            Sprite spr = IsEvolved && Data.evoProjectileSprite != null
                ? Data.evoProjectileSprite
                : Data.projectileSprite;

            if (spr != null)
            {
                auraRenderer.sprite = spr;
                float width = spr.bounds.size.x;
                cachedSpriteWorldDiameter = width > 0.01f ? width : DefaultSpriteDiameter;
            }
            else
            {
                cachedSpriteWorldDiameter = DefaultSpriteDiameter;
            }

            auraRenderer.color = IsEvolved
                ? new Color(1f, 1f, 1f, 0.72f)
                : new Color(1f, 1f, 1f, 0.54f);
        }

        private void UpdateAuraVisual(float dt, float radius)
        {
            if (auraTransform == null)
            {
                return;
            }

            pulsePhase += dt * (IsEvolved ? 5.2f : 3.0f);
            if (hitPulseBoost > 0f)
            {
                hitPulseBoost = Mathf.Max(0f, hitPulseBoost - dt * 0.45f);
            }

            float pulse = 1f + Mathf.Sin(pulsePhase) * (IsEvolved ? 0.045f : 0.03f) + hitPulseBoost;
            float targetScale = ((radius * 2f) / cachedSpriteWorldDiameter) * pulse;
            auraTransform.localScale = new Vector3(targetScale, targetScale, 1f);
            auraTransform.Rotate(0f, 0f, (IsEvolved ? 36f : 18f) * dt);
        }

        private void ApplyAuraPulse(float radius, in PlayerStatModifiers mods)
        {
            Vector2 center = player.Position;
            int count = Physics2D.OverlapCircle(center, radius, enemyFilter, hitBuffer);
            if (count <= 0)
            {
                return;
            }

            float dmg = currentStats.damage * mods.damageMultiplier;
            float baseSlowMult = currentStats.slowMultiplier > 0f
                ? currentStats.slowMultiplier
                : (IsEvolved ? 0.45f : 0.7f);
            float slowMult = Mathf.Clamp(
                baseSlowMult - Mathf.Max(0f, mods.techBonuses.forcefieldExtraSlow),
                0.2f,
                1f);
            float slowDur = (currentStats.slowDuration > 0f
                ? currentStats.slowDuration
                : (IsEvolved ? 1.5f : 1.0f)) * mods.durationMultiplier;
            float kb = currentStats.knockbackForce;
            bool hitAny = false;

            using (DamageAttribution.Push("Forcefield"))
            {
                for (int i = 0; i < count; i++)
                {
                    Collider2D col = hitBuffer[i];
                    hitBuffer[i] = null;

                    if (col == null || !col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                    {
                        continue;
                    }

                    Vector2 kbVec = Vector2.zero;
                    if (kb > 0f)
                    {
                        Vector2 delta = target.WorldPosition - center;
                        if (delta.sqrMagnitude > 0.0001f)
                        {
                            kbVec = delta.normalized * kb;
                        }
                    }

                    target.TakeDamage(dmg, kbVec, false);
                    target.ApplySlow(slowMult, slowDur);
                    hitAny = true;
                }
            }

            if (hitAny && sfxCooldownTimer <= 0f)
            {
                sfxCooldownTimer = 0.55f;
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
