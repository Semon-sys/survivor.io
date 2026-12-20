using SurvivorIO.Core;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Juice
{
    /// <summary>
    /// Executes the active Survivor hero's innate combat ability during MainGame runs:
    /// - TacticalBoost (Common): subtle periodic inspiration pulse
    /// - MoonshadeSlash (Tsukuyomi): periodic 2.2x wide piercing violet crescent wave
    /// - SurvivorInstinct (King): periodic golden crit-instinct spark aura
    /// - TaiChiHarmony (Master Yang S-Grade): 2 orbiting Yin-Yang Ki Orbs dealing contact damage + +3 HP heal every 5s
    /// Zero GC allocations in Update(); uses Unity 6 Physics2D.OverlapCircle & GetEntityId().
    /// </summary>
    public sealed class SurvivorInnateSkillController : MonoBehaviour
    {
        private const int OrbColliderBufferSize = 32;
        private const int OrbCooldownTableSize = 64;
        private const float TaiChiBaseOrbVisualScale = 0.72f;

        private const float TacticalPulseInterval = 6.5f;
        private const float MoonshadeCooldown = 4.5f;
        private const float MoonshadeRange = 13.5f;
        private const float MoonshadeBaseDamage = 26f;
        private const float MoonshadeDamageMultiplier = 2.2f;
        private const float InstinctSparkInterval = 3.2f;
        private const float TaiChiOrbitRadius = 2.15f;
        private const float TaiChiAngularSpeedDeg = 210f;
        private const float TaiChiOrbHitRadius = 0.62f;
        private const float TaiChiOrbHitCooldown = 0.45f;
        private const float TaiChiOrbBaseDamage = 22f;
        private const float TaiChiHealInterval = 5.0f;
        private const float TaiChiHealAmount = 3.0f;

        [Header("References")]
        [SerializeField] private SurvivorDefinitionSO defaultSurvivorDefinition;
        [SerializeField] private GameObject waveProjectilePrefab;

        private static Sprite s_fallbackOrbSprite;

        private readonly Collider2D[] _orbHitBuffer = new Collider2D[OrbColliderBufferSize];
        private readonly int[] _orbHitEntityIds = new int[OrbCooldownTableSize];
        private readonly float[] _orbHitNextAllowedTimes = new float[OrbCooldownTableSize];
        private int _orbCooldownCount;
        private int _orbCooldownCursor;
        private ContactFilter2D _enemyFilter;

        private SurvivorDefinitionSO _definition;
        private SurvivorInnateKind _innateKind = SurvivorInnateKind.TacticalBoost;
        private string _damageSourceName = "Hero Skill";
        private bool _isConfigured;
        private bool _orbsVisible = true;

        private float _skillTimer;
        private float _healTimer;
        private float _orbitAngleDeg;

        // Master Yang Yin-Yang Ki Orb children
        private Transform _orbYangTransform;
        private Transform _orbYinTransform;
        private SpriteRenderer _orbYangRenderer;
        private SpriteRenderer _orbYinRenderer;
        private GameObject _runtimeFallbackWavePrefab;

        public SurvivorDefinitionSO Definition => _definition;
        public SurvivorInnateKind InnateKind => _innateKind;

        public void SetupReferences(GameObject defaultWavePrefab)
        {
            waveProjectilePrefab = defaultWavePrefab;
        }

        /// <summary>
        /// Configures the innate skill from GameplayMetaBridge using the selected SurvivorDefinitionSO.
        /// </summary>
        public void Configure(SurvivorDefinitionSO def, GameObject waveProjectilePrefab)
        {
            if (waveProjectilePrefab != null)
            {
                this.waveProjectilePrefab = waveProjectilePrefab;
            }

            CleanupTaiChiOrbs();
            _orbCooldownCount = 0;
            _orbCooldownCursor = 0;

            _definition = def;
            _innateKind = _definition != null ? _definition.innateKind : SurvivorInnateKind.TacticalBoost;
            _damageSourceName = _innateKind switch
            {
                SurvivorInnateKind.MoonshadeSlash => "Hero: Moonshade Slash",
                SurvivorInnateKind.TaiChiHarmony => "Hero: Tai Chi Orbs",
                _ => (_definition != null && !string.IsNullOrEmpty(_definition.displayName)
                    ? "Hero: " + _definition.displayName
                    : "Hero Skill")
            };
            _isConfigured = true;

            switch (_innateKind)
            {
                case SurvivorInnateKind.TacticalBoost:
                    _skillTimer = TacticalPulseInterval * 0.5f;
                    break;
                case SurvivorInnateKind.MoonshadeSlash:
                    _skillTimer = 1.6f;
                    break;
                case SurvivorInnateKind.SurvivorInstinct:
                    _skillTimer = 1.8f;
                    break;
                case SurvivorInnateKind.TaiChiHarmony:
                    _orbitAngleDeg = 0f;
                    _healTimer = TaiChiHealInterval;
                    CreateTaiChiOrbs();
                    break;
            }
        }

        private void Awake()
        {
            _enemyFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = GameLayers.EnemyMask,
                useTriggers = true
            };
        }

        private void Start()
        {
            if (!_isConfigured)
            {
                Configure(defaultSurvivorDefinition, waveProjectilePrefab);
            }
        }

        private void OnDestroy()
        {
            CleanupTaiChiOrbs();

            if (_runtimeFallbackWavePrefab != null)
            {
                Destroy(_runtimeFallbackWavePrefab);
                _runtimeFallbackWavePrefab = null;
            }
        }

        private void Update()
        {
            if (!_isConfigured || Time.timeScale <= 0f)
            {
                return;
            }

            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive)
            {
                if (_innateKind == SurvivorInnateKind.TaiChiHarmony)
                {
                    SetTaiChiOrbsVisible(false);
                }
                return;
            }

            float dt = Time.deltaTime;
            switch (_innateKind)
            {
                case SurvivorInnateKind.TacticalBoost:
                    TickTacticalBoost(player, dt);
                    break;
                case SurvivorInnateKind.MoonshadeSlash:
                    TickMoonshadeSlash(player, dt);
                    break;
                case SurvivorInnateKind.SurvivorInstinct:
                    TickSurvivorInstinct(player, dt);
                    break;
                case SurvivorInnateKind.TaiChiHarmony:
                    TickTaiChiHarmony(player, dt);
                    break;
            }
        }

        private void TickTacticalBoost(IPlayerContext player, float dt)
        {
            _skillTimer -= dt;
            if (_skillTimer > 0f)
            {
                return;
            }

            _skillTimer = TacticalPulseInterval;
            GameEvents.RaiseBurstVfxRequested(
                player.Position,
                new Color(0.55f, 0.88f, 1f, 0.85f),
                count: 4,
                scale: 0.75f);
        }

        private void TickMoonshadeSlash(IPlayerContext player, float dt)
        {
            _skillTimer -= dt;
            if (_skillTimer > 0f)
            {
                return;
            }

            ICombatWorld world = GameServices.CombatWorld;
            if (world == null)
            {
                _skillTimer = 0.25f;
                return;
            }

            Vector2 origin = player.Position;
            IDamageable nearest = world.FindNearestEnemy(origin, MoonshadeRange);
            if (nearest == null || !nearest.IsAlive)
            {
                _skillTimer = 0.2f;
                return;
            }

            Vector2 aimDir = nearest.WorldPosition - origin;
            aimDir = aimDir.sqrMagnitude > 0.0001f ? aimDir.normalized : player.FacingDirection;
            if (aimDir.sqrMagnitude < 0.0001f)
            {
                aimDir = Vector2.right;
            }

            PlayerStatModifiers mods = player.StatModifiers;
            float dmg = MoonshadeBaseDamage
                * MoonshadeDamageMultiplier
                * Mathf.Max(0.25f, mods.damageMultiplier);

            float areaScale = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.75f, 1.85f);
            float projSpeedMult = Mathf.Clamp(mods.projectileSpeedMultiplier > 0f ? mods.projectileSpeedMultiplier : 1f, 0.75f, 1.75f);
            GameObject prefab = GetOrCreateWavePrefab();
            GameObject go = world.SpawnPooled(prefab, new Vector3(origin.x, origin.y, 0f), Quaternion.identity);
            if (go != null && go.TryGetComponent<PetProjectile>(out PetProjectile proj))
            {
                Color violetTint = new Color(0.76f, 0.34f, 1f, 0.96f);
                Sprite slashSprite = _definition != null ? _definition.innateVfxSprite : null;
                proj.SetDamageSourceName(_damageSourceName);
                proj.LaunchLinear(
                    world,
                    origin + aimDir * 0.45f,
                    aimDir,
                    speed: Mathf.Clamp(14.5f * projSpeedMult, 8f, 22f),
                    damage: dmg,
                    knockbackForce: 5.5f,
                    pierceCount: 12,
                    hitRadius: Mathf.Clamp(1.45f * areaScale, 0.9f, 2.6f),
                    visualScale: Mathf.Clamp(1.55f * areaScale, 1.0f, 2.8f),
                    lifetime: 1.55f,
                    sprite: slashSprite,
                    tint: violetTint,
                    isCrit: false);
            }

            GameEvents.RaiseBurstVfxRequested(origin + aimDir * 0.4f, new Color(0.78f, 0.35f, 1f, 1f), 6, 1.05f);
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.WeaponFire);
            _skillTimer = MoonshadeCooldown;
        }

        private void TickSurvivorInstinct(IPlayerContext player, float dt)
        {
            _skillTimer -= dt;
            if (_skillTimer > 0f)
            {
                return;
            }

            _skillTimer = InstinctSparkInterval;
            GameEvents.RaiseBurstVfxRequested(
                player.Position,
                new Color(1f, 0.84f, 0.22f, 0.95f),
                count: 6,
                scale: 0.92f);
        }

        private void TickTaiChiHarmony(IPlayerContext player, float dt)
        {
            if (_orbYangTransform == null || _orbYinTransform == null)
            {
                CreateTaiChiOrbs();
            }

            SetTaiChiOrbsVisible(true);

            _orbitAngleDeg += TaiChiAngularSpeedDeg * dt;
            if (_orbitAngleDeg >= 360f)
            {
                _orbitAngleDeg -= 360f;
            }

            PlayerStatModifiers mods = player.StatModifiers;
            float areaMult = Mathf.Clamp(mods.areaMultiplier > 0f ? mods.areaMultiplier : 1f, 0.75f, 1.85f);
            float radius = Mathf.Clamp(TaiChiOrbitRadius * areaMult, 1.5f, 3.8f);
            float orbVisualScale = Mathf.Clamp(TaiChiBaseOrbVisualScale * areaMult, 0.5f, 1.35f);
            Vector2 center = player.Position;

            float radYang = _orbitAngleDeg * Mathf.Deg2Rad;
            float radYin = radYang + Mathf.PI;

            Vector2 posYang = new Vector2(center.x + Mathf.Cos(radYang) * radius, center.y + Mathf.Sin(radYang) * radius);
            Vector2 posYin = new Vector2(center.x + Mathf.Cos(radYin) * radius, center.y + Mathf.Sin(radYin) * radius);

            Vector3 orbScaleVec = new Vector3(orbVisualScale, orbVisualScale, 1f);
            _orbYangTransform.position = new Vector3(posYang.x, posYang.y, 0f);
            _orbYinTransform.position = new Vector3(posYin.x, posYin.y, 0f);
            _orbYangTransform.localScale = orbScaleVec;
            _orbYinTransform.localScale = orbScaleVec;
            _orbYangTransform.Rotate(0f, 0f, -360f * dt);
            _orbYinTransform.Rotate(0f, 0f, 360f * dt);

            float now = Time.time;
            float hitRadius = TaiChiOrbHitRadius * areaMult;
            float baseDmg = TaiChiOrbBaseDamage * Mathf.Max(0.25f, mods.damageMultiplier);

            DamageEnemiesAtOrb(posYang, center, hitRadius, baseDmg, now, new Color(1f, 0.72f, 0.22f, 1f));
            DamageEnemiesAtOrb(posYin, center, hitRadius, baseDmg, now, new Color(0.45f, 0.90f, 1f, 1f));

            // Periodic +3 HP harmony heal every 5 seconds
            _healTimer -= dt;
            if (_healTimer <= 0f)
            {
                _healTimer = TaiChiHealInterval;
                bool missingHp = player.CurrentHp < player.MaxHp;
                player.Heal(TaiChiHealAmount);
                if (missingHp)
                {
                    ICombatWorld world = GameServices.CombatWorld;
                    world?.SpawnDamageNumber(
                        center + new Vector2(0f, 0.75f),
                        Mathf.RoundToInt(TaiChiHealAmount),
                        isCrit: false,
                        isHeal: true);
                    GameEvents.RaiseBurstVfxRequested(center, new Color(0.40f, 1f, 0.68f, 1f), 5, 0.85f);
                }
            }
        }

        private void DamageEnemiesAtOrb(
            Vector2 orbPos,
            Vector2 playerCenter,
            float hitRadius,
            float baseDamage,
            float now,
            Color sparkColor)
        {
            int count = Physics2D.OverlapCircle(orbPos, hitRadius, _enemyFilter, _orbHitBuffer);
            if (count <= 0)
            {
                return;
            }

            using (DamageAttribution.Push(_damageSourceName))
            {
                for (int i = 0; i < count; i++)
                {
                    Collider2D col = _orbHitBuffer[i];
                    _orbHitBuffer[i] = null;
                    if (col == null)
                    {
                        continue;
                    }

                    int entityHash = col.GetEntityId().GetHashCode();
                    if (!CanHitOrbTarget(entityHash, now))
                    {
                        continue;
                    }

                    if (!col.TryGetComponent<IDamageable>(out IDamageable target) || !target.IsAlive)
                    {
                        continue;
                    }

                    RecordOrbTargetHit(entityHash, now + TaiChiOrbHitCooldown);

                    Vector2 push = target.WorldPosition - playerCenter;
                    Vector2 pushDir = push.sqrMagnitude > 0.0001f ? push.normalized : Vector2.right;

                    target.TakeDamage(baseDamage, pushDir * 3.5f, false);
                    GameEvents.RaiseBurstVfxRequested(target.WorldPosition, sparkColor, 3, 0.65f);
                }
            }
        }

        private bool CanHitOrbTarget(int entityHash, float now)
        {
            for (int i = 0; i < _orbCooldownCount; i++)
            {
                if (_orbHitEntityIds[i] == entityHash)
                {
                    return now >= _orbHitNextAllowedTimes[i];
                }
            }
            return true;
        }

        private void RecordOrbTargetHit(int entityHash, float nextAllowedTime)
        {
            for (int i = 0; i < _orbCooldownCount; i++)
            {
                if (_orbHitEntityIds[i] == entityHash)
                {
                    _orbHitNextAllowedTimes[i] = nextAllowedTime;
                    return;
                }
            }

            if (_orbCooldownCount < OrbCooldownTableSize)
            {
                _orbHitEntityIds[_orbCooldownCount] = entityHash;
                _orbHitNextAllowedTimes[_orbCooldownCount] = nextAllowedTime;
                _orbCooldownCount++;
            }
            else
            {
                _orbHitEntityIds[_orbCooldownCursor] = entityHash;
                _orbHitNextAllowedTimes[_orbCooldownCursor] = nextAllowedTime;
                _orbCooldownCursor = (_orbCooldownCursor + 1) % OrbCooldownTableSize;
            }
        }

        private void CreateTaiChiOrbs()
        {
            Sprite orbSprite = _definition != null && _definition.innateVfxSprite != null
                ? _definition.innateVfxSprite
                : GetFallbackOrbSprite();

            _orbYangTransform = CreateSingleOrb("TaiChiOrb_Yang", orbSprite, new Color(1f, 0.80f, 0.30f, 0.96f), out _orbYangRenderer);
            _orbYinTransform = CreateSingleOrb("TaiChiOrb_Yin", orbSprite, new Color(0.55f, 0.92f, 1f, 0.96f), out _orbYinRenderer);
            _orbsVisible = true;
        }

        private void SetTaiChiOrbsVisible(bool visible)
        {
            if (_orbsVisible == visible)
            {
                return;
            }

            _orbsVisible = visible;
            if (_orbYangTransform != null)
            {
                _orbYangTransform.gameObject.SetActive(visible);
            }
            if (_orbYinTransform != null)
            {
                _orbYinTransform.gameObject.SetActive(visible);
            }
        }

        private Transform CreateSingleOrb(string orbName, Sprite sprite, Color tint, out SpriteRenderer sr)
        {
            GameObject orbGo = new GameObject(orbName);
            orbGo.transform.SetParent(transform, false);
            orbGo.transform.localScale = new Vector3(0.72f, 0.72f, 1f);

            sr = orbGo.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingOrder = 17;
            SpriteRenderer hostSr = GetComponentInChildren<SpriteRenderer>();
            if (hostSr != null && hostSr.sharedMaterial != null)
            {
                sr.sharedMaterial = hostSr.sharedMaterial;
            }
            return orbGo.transform;
        }

        private void CleanupTaiChiOrbs()
        {
            if (_orbYangTransform != null)
            {
                Destroy(_orbYangTransform.gameObject);
                _orbYangTransform = null;
                _orbYangRenderer = null;
            }

            if (_orbYinTransform != null)
            {
                Destroy(_orbYinTransform.gameObject);
                _orbYinTransform = null;
                _orbYinRenderer = null;
            }
        }

        private GameObject GetOrCreateWavePrefab()
        {
            if (waveProjectilePrefab != null)
            {
                return waveProjectilePrefab;
            }

            if (_runtimeFallbackWavePrefab == null)
            {
                _runtimeFallbackWavePrefab = new GameObject("RuntimeMoonshadeWaveTemplate");
                _runtimeFallbackWavePrefab.SetActive(false);
                SpriteRenderer sr = _runtimeFallbackWavePrefab.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 17;
                PetProjectile proj = _runtimeFallbackWavePrefab.AddComponent<PetProjectile>();
                proj.SetupReferences(sr);
            }

            return _runtimeFallbackWavePrefab;
        }

        private static Sprite GetFallbackOrbSprite()
        {
            if (s_fallbackOrbSprite != null)
            {
                return s_fallbackOrbSprite;
            }

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProceduralTaiChiOrbTex",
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
                    float a = Mathf.Clamp01((1f - r) * 4f);
                    float brightness = Mathf.Lerp(1f, 0.7f, Mathf.Clamp01(r));
                    byte c = (byte)Mathf.RoundToInt(brightness * 255f);
                    pixels[y * size + x] = new Color32(c, c, c, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            s_fallbackOrbSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 32f);
            s_fallbackOrbSprite.name = "ProceduralTaiChiOrbSprite";
            return s_fallbackOrbSprite;
        }
    }
}
