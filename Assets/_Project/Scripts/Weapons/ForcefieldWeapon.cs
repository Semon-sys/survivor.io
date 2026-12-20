using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class ForcefieldWeapon : IWeaponController
    {
        private const float BaseAuraRadius = 2.0f;
        private const float MinAuraRadius = 1.0f;
        private const float MaxAuraRadius = 5.0f;
        private const float DefaultNormalCooldown = 0.5f;
        private const float DefaultEvoCooldown = 0.3f;
        private const float MinCooldown = 0.20f;
        private const float DefaultSpriteDiameter = 2.56f;
        private const int AuraSortingOrder = 2;

        private static Sprite s_fallbackAuraSprite;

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
            if (IsEvolved)
            {
                return;
            }

            IsEvolved = isEvolved;
            CurrentLevel = isEvolved ? WeaponManager.EvoLevel : Mathf.Clamp(level, 1, WeaponManager.MaxNormalLevel);
            currentStats = Data != null ? Data.GetStats(CurrentLevel, IsEvolved) : default;

            if (auraObject == null)
            {
                CreateAuraVisual();
            }

            RefreshAuraSprite();

            if (IsEvolved)
            {
                float evoCd = currentStats.cooldown > 0f ? currentStats.cooldown : DefaultEvoCooldown;
                if (tickTimer > evoCd)
                {
                    tickTimer = evoCd;
                }
            }
        }

        public void TickWeapon(float dt)
        {
            if (Data == null || player == null || world == null)
            {
                return;
            }

            if (auraObject == null && player.PlayerTransform != null)
            {
                CreateAuraVisual();
                RefreshAuraSprite();
            }

            PlayerStatModifiers mods = player.StatModifiers;
            float areaScale = currentStats.areaScale > 0f ? currentStats.areaScale : 1f;
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.25f, WeaponManager.MaxAreaMultiplier);
            float techRadiusMult = 1f + Mathf.Clamp(mods.techBonuses.forcefieldRadiusBonus, 0f, 0.40f);
            float radius = Mathf.Clamp(BaseAuraRadius * areaScale * areaMult * techRadiusMult, MinAuraRadius, MaxAuraRadius);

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
                float cdMult = Mathf.Max(WeaponManager.MinCooldownMultiplier, mods.cooldownMultiplier);
                tickTimer = Mathf.Max(MinCooldown, baseCd * cdMult);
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
            auraRenderer.sortingOrder = AuraSortingOrder;

            // Inherit the URP 2D sprite material from the player renderer so runtime-created
            // SpriteRenderers never lose lighting/shader compatibility in WebGL or Android builds.
            SpriteRenderer playerSr = player.PlayerTransform.GetComponentInChildren<SpriteRenderer>();
            if (playerSr != null && playerSr.sharedMaterial != null)
            {
                auraRenderer.sharedMaterial = playerSr.sharedMaterial;
            }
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

            if (spr == null)
            {
                spr = GetFallbackAuraSprite();
            }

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

            auraRenderer.sortingOrder = AuraSortingOrder;
            auraRenderer.color = IsEvolved
                ? new Color(1f, 1f, 1f, 0.82f)
                : new Color(1f, 1f, 1f, 0.68f);
        }

        private static Sprite GetFallbackAuraSprite()
        {
            if (s_fallbackAuraSprite != null)
            {
                return s_fallbackAuraSprite;
            }

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProceduralForcefieldAuraTex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 1f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                    }
                    else
                    {
                        float rim = Mathf.SmoothStep(0.74f, 0.96f, r);
                        float alpha = Mathf.Lerp(0.18f, 0.92f, rim) * Mathf.Clamp01((1f - r) * 14f);
                        pixels[y * size + x] = new Color32(110, 235, 165, (byte)Mathf.RoundToInt(alpha * 255f));
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            s_fallbackAuraSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 25f);
            s_fallbackAuraSprite.name = "ProceduralForcefieldAuraSprite";
            return s_fallbackAuraSprite;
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

            float dmg = Mathf.Max(1f, currentStats.damage * Mathf.Max(0.1f, mods.damageMultiplier));
            float baseSlowMult = currentStats.slowMultiplier > 0f
                ? currentStats.slowMultiplier
                : (IsEvolved ? 0.45f : 0.7f);
            float slowMult = Mathf.Clamp(
                baseSlowMult - Mathf.Clamp(mods.techBonuses.forcefieldExtraSlow, 0f, 0.25f),
                0.25f,
                1f);
            float durMult = Mathf.Clamp(mods.durationMultiplier > 0f ? mods.durationMultiplier : 1f, 0.25f, WeaponManager.MaxDurationMultiplier);
            float slowDur = Mathf.Clamp(
                (currentStats.slowDuration > 0f
                    ? currentStats.slowDuration
                    : (IsEvolved ? 1.5f : 1.0f)) * durMult,
                0.25f,
                2.5f);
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
