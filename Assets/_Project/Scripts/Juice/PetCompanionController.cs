using SurvivorIO.Core;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Juice
{
    /// <summary>
    /// Autonomous battle pet companion that follows the player with cute hop bobbing
    /// and attacks nearby enemies using archetype-specific pooled PetProjectiles.
    /// Zero GC allocations in Update().
    /// </summary>
    public sealed class PetCompanionController : MonoBehaviour
    {
        private const float AttackSearchRange = 11f;
        private const float DefaultAttackCooldown = 2.2f;

        [Header("References")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private GameObject projectilePrefab;
        [SerializeField] private PetDefinitionSO defaultPetDefinition;

        [Header("Follow & Visual Feel")]
        [SerializeField] private Vector2 followOffset = new Vector2(-1.2f, 0.85f);
        [SerializeField] private float followSmoothSpeed = 7.5f;
        [SerializeField] private float hopSpeed = 8.5f;
        [SerializeField] private float hopAmplitude = 0.14f;
        [SerializeField] private float attackRecoilScale = 1.24f;

        private Transform _cachedTransform;
        private GameObject _runtimeFallbackProjPrefab;

        private PetDefinitionSO _definition;
        private ItemRarity _rarity = ItemRarity.Common;
        private int _level = 1;
        private int _stars;
        private float _scaledBaseDamage = 28f;
        private float _attackCooldown = DefaultAttackCooldown;
        private float _attackTimer = 0.85f;

        private Vector2 _logicalPos;
        private bool _hasPositionInitialized;
        private float _hopPhase;
        private float _recoilTimer;
        private Vector3 _baseScale = Vector3.one;
        private bool _isConfigured;
        private string _damageSourceName = "Battle Pet";

        public PetDefinitionSO Definition => _definition;
        public bool IsConfigured => _isConfigured;

        public void SetupReferences(SpriteRenderer sr, GameObject defaultProjectilePrefab)
        {
            spriteRenderer = sr;
            projectilePrefab = defaultProjectilePrefab;
        }

        /// <summary>
        /// Configures this companion from GameplayMetaBridge using the active equipped pet.
        /// Safe to call with null def (disables companion cleanly when no pet is equipped).
        /// </summary>
        public void Configure(
            PetDefinitionSO def,
            ItemRarity rarity,
            int level,
            int stars,
            GameObject petProjectilePrefab)
        {
            EnsureCachedComponents();

            if (petProjectilePrefab != null)
            {
                projectilePrefab = petProjectilePrefab;
            }

            _definition = def;
            _rarity = rarity;
            _level = Mathf.Max(1, level);
            _stars = Mathf.Max(0, stars);

            if (_definition == null)
            {
                _isConfigured = false;
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            _isConfigured = true;
            _damageSourceName = !string.IsNullOrEmpty(_definition.displayName)
                ? "Pet: " + _definition.displayName
                : "Battle Pet";

            float rarityMult = MetaSlotUtility.GetRarityStatMultiplier(_rarity);
            float starMult = 1f + _stars * 0.1f;
            float petAtk = (_definition.baseAtk + (_level - 1) * _definition.atkPerLevel) * rarityMult * starMult;
            _scaledBaseDamage = Mathf.Max(6f, petAtk * Mathf.Max(0.4f, _definition.skillDamageMultiplier));
            _attackCooldown = Mathf.Max(0.45f, _definition.attackCooldown > 0f ? _definition.attackCooldown : DefaultAttackCooldown);
            _attackTimer = Mathf.Min(0.8f, _attackCooldown * 0.45f);

            if (spriteRenderer != null)
            {
                Sprite chosen = _definition.worldSprite != null ? _definition.worldSprite : _definition.icon;
                if (chosen != null)
                {
                    spriteRenderer.sprite = chosen;
                }
                spriteRenderer.sortingOrder = 18;
            }

            SnapToPlayerIfAvailable();
        }

        private void Awake()
        {
            EnsureCachedComponents();
            _baseScale = _cachedTransform.localScale;
            if (_baseScale.sqrMagnitude < 0.0001f)
            {
                _baseScale = Vector3.one;
            }
        }

        private void Start()
        {
            if (!_isConfigured && defaultPetDefinition != null)
            {
                Configure(defaultPetDefinition, ItemRarity.Common, 1, 0, projectilePrefab);
            }
            else if (_isConfigured)
            {
                SnapToPlayerIfAvailable();
            }
            else
            {
                // Pre-placed in standalone MainGame with no pet assigned -> remain dormant cleanly.
                gameObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (_runtimeFallbackProjPrefab != null)
            {
                Destroy(_runtimeFallbackProjPrefab);
                _runtimeFallbackProjPrefab = null;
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
                return;
            }

            float dt = Time.deltaTime;
            UpdateFollowMovement(player, dt);
            UpdateAttackCooldown(player, dt);
            UpdateRecoilVisual(dt);
        }

        private void EnsureCachedComponents()
        {
            if (_cachedTransform == null)
            {
                _cachedTransform = transform;
            }

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
                if (spriteRenderer == null)
                {
                    spriteRenderer = GetComponentInChildren<SpriteRenderer>();
                }
            }
        }

        private void SnapToPlayerIfAvailable()
        {
            IPlayerContext player = GameServices.Player;
            if (player == null)
            {
                return;
            }

            _logicalPos = player.Position + followOffset;
            _cachedTransform.position = new Vector3(_logicalPos.x, _logicalPos.y, 0f);
            _hasPositionInitialized = true;
        }

        private void UpdateFollowMovement(IPlayerContext player, float dt)
        {
            Vector2 desiredPos = player.Position + followOffset;
            if (!_hasPositionInitialized)
            {
                _logicalPos = desiredPos;
                _hasPositionInitialized = true;
            }

            Vector2 prevPos = _logicalPos;
            float lerpFactor = 1f - Mathf.Exp(-followSmoothSpeed * dt);
            _logicalPos = Vector2.Lerp(_logicalPos, desiredPos, lerpFactor);

            // Teleport-clamp if ever separated far (e.g. instant warp)
            Vector2 deltaToDesired = desiredPos - _logicalPos;
            if (deltaToDesired.sqrMagnitude > 144f)
            {
                _logicalPos = desiredPos;
            }

            Vector2 moveDelta = _logicalPos - prevPos;
            float moveSpeed = dt > 0.0001f ? moveDelta.magnitude / dt : 0f;
            float hopRate = moveSpeed > 0.35f ? hopSpeed * 1.45f : hopSpeed * 0.75f;
            _hopPhase += dt * hopRate;
            if (_hopPhase > Mathf.PI * 200f)
            {
                _hopPhase -= Mathf.PI * 200f;
            }

            float hopY = Mathf.Abs(Mathf.Sin(_hopPhase)) * (moveSpeed > 0.35f ? hopAmplitude : hopAmplitude * 0.55f);
            _cachedTransform.position = new Vector3(_logicalPos.x, _logicalPos.y + hopY, 0f);

            if (spriteRenderer != null && Mathf.Abs(moveDelta.x) > 0.002f)
            {
                spriteRenderer.flipX = moveDelta.x < 0f;
            }
        }

        private void UpdateAttackCooldown(IPlayerContext player, float dt)
        {
            _attackTimer -= dt;
            if (_attackTimer > 0f)
            {
                return;
            }

            ICombatWorld world = GameServices.CombatWorld;
            if (world == null)
            {
                _attackTimer = 0.25f;
                return;
            }

            IDamageable target = world.FindNearestEnemy(_logicalPos, AttackSearchRange);
            if (target == null || !target.IsAlive)
            {
                // Poll lightly when no target is in range
                _attackTimer = 0.2f;
                return;
            }

            ExecuteArchetypeAttack(world, player, target);
            _attackTimer = _attackCooldown;
        }

        private void ExecuteArchetypeAttack(ICombatWorld world, IPlayerContext player, IDamageable target)
        {
            Vector2 targetPos = target.WorldPosition;
            Vector2 toTarget = targetPos - _logicalPos;
            Vector2 aimDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector2.right;

            if (spriteRenderer != null && Mathf.Abs(aimDir.x) > 0.02f)
            {
                spriteRenderer.flipX = aimDir.x < 0f;
            }

            _recoilTimer = 0.14f;

            // Uniform per-hit crit rolling is handled by EnemyController.TakeDamage (always pass isCrit: false)
            float finalDamage = _scaledBaseDamage;
            Sprite projSprite = _definition.projectileSprite;

            GameObject prefab = GetOrCreateProjectilePrefab();

            switch (_definition.archetype)
            {
                case PetArchetype.Croaky:
                {
                    Color toxicTint = new Color(0.45f, 1f, 0.36f, 0.92f);
                    PetProjectile proj = SpawnPetProjectile(world, prefab, targetPos);
                    if (proj != null)
                    {
                        proj.SetDamageSourceName(_damageSourceName);
                        proj.LaunchAcidPool(
                            world,
                            targetPos,
                            tickDamage: finalDamage * 0.45f,
                            radius: 1.75f,
                            duration: 2.8f,
                            tickInterval: 0.4f,
                            slowMultiplier: 0.65f,
                            slowDuration: 0.65f,
                            sprite: projSprite,
                            tint: toxicTint,
                            isCrit: false);
                    }
                    GameEvents.RaiseBurstVfxRequested(targetPos, new Color(0.42f, 0.98f, 0.32f, 1f), 6, 0.9f);
                    break;
                }

                case PetArchetype.Murica:
                {
                    Color goldTint = new Color(1f, 0.90f, 0.40f, 1f);
                    int featherCount = _rarity >= ItemRarity.Excellent ? 3 : 2;
                    float spreadRad = 11f * Mathf.Deg2Rad;
                    float baseAngle = Mathf.Atan2(aimDir.y, aimDir.x);

                    for (int i = 0; i < featherCount; i++)
                    {
                        float offset = (i - (featherCount - 1) * 0.5f) * spreadRad;
                        float angle = baseAngle + offset;
                        Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

                        PetProjectile proj = SpawnPetProjectile(world, prefab, _logicalPos);
                        if (proj != null)
                        {
                            proj.SetDamageSourceName(_damageSourceName);
                            proj.LaunchLinear(
                                world,
                                _logicalPos,
                                dir,
                                speed: 16.5f,
                                damage: finalDamage * 1.12f,
                                knockbackForce: 3.2f,
                                pierceCount: 3,
                                hitRadius: 0.42f,
                                visualScale: 0.92f,
                                lifetime: 1.4f,
                                sprite: projSprite,
                                tint: goldTint,
                                isCrit: false);
                        }
                    }
                    GameEvents.RaiseBurstVfxRequested(_logicalPos, goldTint, 4, 0.7f);
                    break;
                }

                case PetArchetype.Rex:
                {
                    Color sonicTint = new Color(0.38f, 0.92f, 1f, 0.95f);
                    PetProjectile proj = SpawnPetProjectile(world, prefab, _logicalPos);
                    if (proj != null)
                    {
                        proj.SetDamageSourceName(_damageSourceName);
                        float dist = toTarget.magnitude;
                        float lungeSpeed = dist > 2.8f ? Mathf.Min(11f, dist / 0.34f) : 2.5f;
                        proj.LaunchExpandingWave(
                            world,
                            _logicalPos,
                            aimDir,
                            moveSpeed: lungeSpeed,
                            damage: finalDamage * 0.95f,
                            knockbackForce: 9.5f,
                            startRadius: 0.65f,
                            endRadius: 3.1f,
                            duration: 0.38f,
                            healPlayerOnHit: 0f,
                            sprite: projSprite,
                            tint: sonicTint,
                            isCrit: false);
                    }
                    GameEvents.RaiseBurstVfxRequested(_logicalPos, sonicTint, 5, 0.85f);
                    break;
                }

                case PetArchetype.Cheshire:
                {
                    Color clawTint = new Color(0.82f, 0.36f, 1f, 0.96f);
                    PetProjectile proj = SpawnPetProjectile(world, prefab, _logicalPos);
                    if (proj != null)
                    {
                        proj.SetDamageSourceName(_damageSourceName);
                        proj.LaunchExpandingWave(
                            world,
                            _logicalPos,
                            aimDir,
                            moveSpeed: 10.5f,
                            damage: finalDamage * 1.05f,
                            knockbackForce: 3.8f,
                            startRadius: 0.55f,
                            endRadius: 1.85f,
                            duration: 0.42f,
                            healPlayerOnHit: 2f,
                            sprite: projSprite,
                            tint: clawTint,
                            isCrit: false);
                    }
                    GameEvents.RaiseBurstVfxRequested(_logicalPos, clawTint, 5, 0.8f);
                    break;
                }
            }

            GameEvents.RaiseCombatSfxRequested(CombatSfxId.WeaponFire);
        }

        private void UpdateRecoilVisual(float dt)
        {
            if (_recoilTimer <= 0f)
            {
                return;
            }

            _recoilTimer -= dt;
            if (_recoilTimer <= 0f)
            {
                _recoilTimer = 0f;
                _cachedTransform.localScale = _baseScale;
            }
            else
            {
                float t = _recoilTimer / 0.14f;
                float mult = Mathf.Lerp(1f, attackRecoilScale, t);
                _cachedTransform.localScale = _baseScale * mult;
            }
        }

        private GameObject GetOrCreateProjectilePrefab()
        {
            if (projectilePrefab != null)
            {
                return projectilePrefab;
            }

            if (_runtimeFallbackProjPrefab == null)
            {
                _runtimeFallbackProjPrefab = new GameObject("RuntimePetProjectileTemplate");
                _runtimeFallbackProjPrefab.SetActive(false);
                SpriteRenderer sr = _runtimeFallbackProjPrefab.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 16;
                if (spriteRenderer != null && spriteRenderer.sharedMaterial != null)
                {
                    sr.sharedMaterial = spriteRenderer.sharedMaterial;
                }
                PetProjectile proj = _runtimeFallbackProjPrefab.AddComponent<PetProjectile>();
                proj.SetupReferences(sr);
            }

            return _runtimeFallbackProjPrefab;
        }

        private static PetProjectile SpawnPetProjectile(ICombatWorld world, GameObject prefab, Vector2 spawnPos)
        {
            if (world == null || prefab == null)
            {
                return null;
            }

            GameObject go = world.SpawnPooled(prefab, new Vector3(spawnPos.x, spawnPos.y, 0f), Quaternion.identity);
            return go != null ? go.GetComponent<PetProjectile>() : null;
        }
    }
}
