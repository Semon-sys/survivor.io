using System.Collections.Generic;
using SurvivorIO.Core;
using SurvivorIO.Meta.Core;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace SurvivorIO.Juice
{
    /// <summary>
    /// Coordinates pooled burst VFX sparks, Cinemachine-safe camera shake, unscaled screen flashes,
    /// and the consecutive kill combo decay tracker. Zero GC allocations in Update().
    /// </summary>
    public sealed class CombatJuiceManager : MonoBehaviour
    {
        private const int DefaultPrewarmCount = 96;
        private const int MaxPoolSize = 192;
        private const int MaxActiveParticles = 144;
        private const int NormalMaxBurstCount = 24;
        private const int ReducedMaxBurstCount = 6;
        private const float DefaultComboDecayWindow = 2.4f;
        private const float DefaultParticleLifetime = 0.28f;

        [Header("References (Wired via SetupReferences)")]
        [SerializeField] private PooledBurstParticle burstParticlePrefab;
        [SerializeField] private Image screenFlashImage;
        [SerializeField] private Image lowHpVignetteImage;
        [SerializeField] private Camera gameplayCamera;
        [SerializeField] private CinemachineCameraOffset cinemachineCameraOffset;

        [Header("Tuning")]
        [SerializeField] private int prewarmCount = DefaultPrewarmCount;
        [SerializeField] private float comboDecayWindow = DefaultComboDecayWindow;
        [SerializeField] private float maxShakeOffset = 0.65f;
        [SerializeField] private float shakeFrequency = 28f;

        private const float HitstopTimeScale = 0.05f;
        private const float MinHitstopDuration = 0.025f;
        private const float MaxHitstopDuration = 0.065f;
        private const float HurtJuiceCooldownDuration = 0.18f;
        private const float LowHpThresholdRatio = 0.25f;

        private static readonly Color HurtFlashColor = new Color(0.95f, 0.12f, 0.14f, 0.30f);
        private static readonly Color LowHpVignetteBaseColor = new Color(0.86f, 0.06f, 0.08f, 1f);

        private ObjectPool<PooledBurstParticle> _particlePool;
        private readonly List<PooledBurstParticle> _prewarmScratch = new List<PooledBurstParticle>(DefaultPrewarmCount);
        private Transform _particleContainer;
        private GameObject _runtimeFallbackPrefab;
        private bool _poolInitialized;
        private int _activeParticleCount;

        private bool _subscribed;
        private bool _reducedVfx;
        private GamePhase _currentPhase = GamePhase.Playing;

        // Camera shake state
        private float _shakeIntensity;
        private float _shakeDuration;
        private float _shakeTimer;
        private float _shakeNoisePhase;
        private Vector3 _appliedFallbackCamOffset;

        // Screen flash state
        private Color _flashBaseColor;
        private float _flashDuration;
        private float _flashTimer;
        private bool _flashActive;

        // Micro-hitstop state
        private bool _hitstopActive;
        private float _hitstopRemainingUnscaled;

        // Low-HP pulsing vignette & player hurt flash state
        private bool _isLowHp;
        private float _lowHpPulsePhase;
        private float _lowHpCurrentAlpha;
        private float _lastObservedPlayerHp;
        private bool _hasObservedPlayerHp;
        private float _hurtJuiceCooldown;

        // Kill combo state
        private int _lastObservedTotalKills;
        private int _comboCount;
        private float _comboTimer;

        public int CurrentCombo => _comboCount;

        public void SetupReferences(PooledBurstParticle particlePrefab, Image flashOverlay, Camera cam)
        {
            burstParticlePrefab = particlePrefab;
            screenFlashImage = flashOverlay;
            gameplayCamera = cam;
        }

        public void SetupLowHpVignette(Image vignetteImage)
        {
            lowHpVignetteImage = vignetteImage;
            if (lowHpVignetteImage != null)
            {
                lowHpVignetteImage.raycastTarget = false;
                Color c = LowHpVignetteBaseColor;
                c.a = 0f;
                lowHpVignetteImage.color = c;
                lowHpVignetteImage.enabled = false;
            }
        }

        private void Awake()
        {
            GameObject containerGo = new GameObject("PooledBurstParticles");
            containerGo.transform.SetParent(transform, false);
            _particleContainer = containerGo.transform;

            if (screenFlashImage != null)
            {
                screenFlashImage.raycastTarget = false;
                Color c = screenFlashImage.color;
                c.a = 0f;
                screenFlashImage.color = c;
                screenFlashImage.enabled = false;
            }

            if (lowHpVignetteImage != null)
            {
                lowHpVignetteImage.raycastTarget = false;
                Color c = LowHpVignetteBaseColor;
                c.a = 0f;
                lowHpVignetteImage.color = c;
                lowHpVignetteImage.enabled = false;
            }

            RefreshSettings();
            InitializePool();
        }

        private void OnEnable()
        {
            SubscribeEvents();
            RefreshSettings();
        }

        private void Start()
        {
            if (gameplayCamera == null)
            {
                gameplayCamera = GameServices.CombatWorld != null && GameServices.CombatWorld.GameplayCamera != null
                    ? GameServices.CombatWorld.GameplayCamera
                    : Camera.main;
            }

            ResolveCinemachineOffset();

            if (!_poolInitialized)
            {
                InitializePool();
            }
        }

        private void OnDisable()
        {
            CancelHitstopSafely(restoreIfPlaying: true);
            UnsubscribeEvents();
            ResetCameraShakeOffset();
        }

        private void OnDestroy()
        {
            CancelHitstopSafely(restoreIfPlaying: true);
            UnsubscribeEvents();
            ResetCameraShakeOffset();

            _particlePool?.Clear();
            _particlePool = null;
            _poolInitialized = false;
            _activeParticleCount = 0;

            if (_runtimeFallbackPrefab != null)
            {
                Destroy(_runtimeFallbackPrefab);
                _runtimeFallbackPrefab = null;
            }
        }

        private void Update()
        {
            float unscaledDt = Time.unscaledDeltaTime;
            float scaledDt = Time.timeScale > 0f ? Time.deltaTime : 0f;

            if (_hurtJuiceCooldown > 0f)
            {
                _hurtJuiceCooldown = Mathf.Max(0f, _hurtJuiceCooldown - unscaledDt);
            }

            UpdateHitstop(unscaledDt);
            UpdateScreenFlash(unscaledDt);
            UpdateLowHpVignette(unscaledDt);
            UpdateCameraShake(unscaledDt);
            UpdateKillCombo(scaledDt);
        }

        internal void ReleaseParticle(PooledBurstParticle particle)
        {
            if (particle == null)
            {
                return;
            }

            if (_activeParticleCount > 0)
            {
                _activeParticleCount--;
            }

            if (_particlePool != null)
            {
                _particlePool.Release(particle);
            }
            else
            {
                particle.OnReleased();
                particle.gameObject.SetActive(false);
            }
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            GameEvents.OnBurstVfxRequested += HandleBurstVfxRequested;
            GameEvents.OnCameraShakeRequested += HandleCameraShakeRequested;
            GameEvents.OnScreenFlashRequested += HandleScreenFlashRequested;
            GameEvents.OnKillCountChanged += HandleKillCountChanged;
            GameEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            GameEvents.OnHitstopRequested += HandleHitstopRequested;
            GameEvents.OnBossDefeated += HandleBossDefeated;
            GameEvents.OnCombatSfxRequested += HandleCombatSfxRequested;
            GameEvents.OnLowHpStateChanged += HandleLowHpStateChanged;
            GameEvents.OnPlayerHPChanged += HandlePlayerHpChanged;
            GameEvents.OnPlayerDied += HandlePlayerEnded;
            GameEvents.OnVictoryAchieved += HandlePlayerEnded;
            GameEvents.OnPlayerRevived += HandlePlayerRevived;
            MetaEvents.OnSettingsChanged += RefreshSettings;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            GameEvents.OnBurstVfxRequested -= HandleBurstVfxRequested;
            GameEvents.OnCameraShakeRequested -= HandleCameraShakeRequested;
            GameEvents.OnScreenFlashRequested -= HandleScreenFlashRequested;
            GameEvents.OnKillCountChanged -= HandleKillCountChanged;
            GameEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            GameEvents.OnHitstopRequested -= HandleHitstopRequested;
            GameEvents.OnBossDefeated -= HandleBossDefeated;
            GameEvents.OnCombatSfxRequested -= HandleCombatSfxRequested;
            GameEvents.OnLowHpStateChanged -= HandleLowHpStateChanged;
            GameEvents.OnPlayerHPChanged -= HandlePlayerHpChanged;
            GameEvents.OnPlayerDied -= HandlePlayerEnded;
            GameEvents.OnVictoryAchieved -= HandlePlayerEnded;
            GameEvents.OnPlayerRevived -= HandlePlayerRevived;
            MetaEvents.OnSettingsChanged -= RefreshSettings;
            _subscribed = false;
        }

        private void RefreshSettings()
        {
            SettingsSave settings = MetaServices.Settings != null ? MetaServices.Settings.Settings : null;
            _reducedVfx = settings != null && settings.reducedVfx;
        }

        private void HandleBurstVfxRequested(Vector2 worldPos, Color color, int count, float scale)
        {
            if (!_poolInitialized)
            {
                InitializePool();
            }

            if (_particlePool == null || count <= 0)
            {
                return;
            }

            int desiredCount = _reducedVfx
                ? Mathf.Clamp(Mathf.CeilToInt(count * 0.5f), 1, ReducedMaxBurstCount)
                : Mathf.Clamp(count, 1, NormalMaxBurstCount);

            int remainingBudget = MaxActiveParticles - _activeParticleCount;
            if (remainingBudget <= 0)
            {
                return;
            }

            int spawnCount = Mathf.Min(desiredCount, remainingBudget);
            float baseScale = Mathf.Clamp(scale, 0.25f, 3.0f) * 0.36f;
            float baseAngleOffset = Random.Range(0f, Mathf.PI * 2f);
            float stepAngle = (Mathf.PI * 2f) / spawnCount;

            for (int i = 0; i < spawnCount; i++)
            {
                PooledBurstParticle particle = _particlePool.Get();
                if (particle == null)
                {
                    break;
                }

                _activeParticleCount++;

                float angle = baseAngleOffset + stepAngle * i + Random.Range(-0.35f, 0.35f);
                float speed = Random.Range(2.4f, 6.2f) * Mathf.Clamp(scale, 0.5f, 1.8f);
                Vector2 velocity = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed);
                float particleScale = baseScale * Random.Range(0.75f, 1.28f);

                particle.Launch(this, worldPos, velocity, color, particleScale, DefaultParticleLifetime);
            }
        }

        private void HandleCameraShakeRequested(float intensity, float duration)
        {
            if (intensity <= 0.001f || duration <= 0.001f)
            {
                return;
            }

            float scaledIntensity = _reducedVfx ? intensity * 0.4f : intensity;
            float clampedIntensity = Mathf.Clamp(scaledIntensity, 0.02f, maxShakeOffset);

            // Keep strongest active trauma / extend duration smoothly
            if (clampedIntensity >= _shakeIntensity * (_shakeDuration > 0f ? (_shakeTimer / _shakeDuration) : 0f))
            {
                _shakeIntensity = clampedIntensity;
                _shakeDuration = Mathf.Max(duration, 0.05f);
                _shakeTimer = _shakeDuration;
            }
            else if (duration > _shakeTimer)
            {
                _shakeTimer = duration;
                if (_shakeDuration < duration)
                {
                    _shakeDuration = duration;
                }
            }
        }

        private void HandleScreenFlashRequested(Color color, float duration)
        {
            if (screenFlashImage == null || duration <= 0.001f)
            {
                return;
            }

            Color flashColor = color;
            if (_reducedVfx)
            {
                flashColor.a *= 0.35f;
            }

            if (flashColor.a <= 0.005f)
            {
                return;
            }

            _flashBaseColor = flashColor;
            _flashDuration = Mathf.Max(duration, 0.05f);
            _flashTimer = _flashDuration;
            _flashActive = true;

            screenFlashImage.enabled = true;
            screenFlashImage.color = _flashBaseColor;
        }

        private void HandleKillCountChanged(int totalKills)
        {
            if (totalKills <= 0)
            {
                _lastObservedTotalKills = 0;
                if (_comboCount != 0)
                {
                    _comboCount = 0;
                    _comboTimer = 0f;
                    GameEvents.RaiseComboUpdated(0);
                }
                return;
            }

            int delta = totalKills > _lastObservedTotalKills
                ? totalKills - _lastObservedTotalKills
                : 1;
            _lastObservedTotalKills = totalKills;

            _comboCount += delta;
            _comboTimer = comboDecayWindow;
            GameEvents.RaiseComboUpdated(_comboCount);
        }

        private void HandleGamePhaseChanged(GamePhase phase)
        {
            _currentPhase = phase;
            if (phase != GamePhase.Playing && _hitstopActive)
            {
                // Never overwrite modal/pause timeScale = 0f when leaving Playing phase
                _hitstopActive = false;
                _hitstopRemainingUnscaled = 0f;
            }
        }

        private void HandleHitstopRequested(float durationSeconds)
        {
            TriggerMicroHitstop(durationSeconds);
        }

        private void HandleBossDefeated(string bossName)
        {
            TriggerMicroHitstop(0.050f);
        }

        private void HandleCombatSfxRequested(CombatSfxId sfxId)
        {
            if (sfxId == CombatSfxId.EvoUnlock)
            {
                TriggerMicroHitstop(0.045f);
            }
            else if (sfxId == CombatSfxId.BombExplosion)
            {
                TriggerMicroHitstop(0.040f);
            }
        }

        private void HandleLowHpStateChanged(bool isLowHp)
        {
            _isLowHp = isLowHp;
        }

        private void HandlePlayerHpChanged(float currentHp, float maxHp)
        {
            if (maxHp > 0.01f)
            {
                _isLowHp = currentHp > 0f && (currentHp / maxHp) < LowHpThresholdRatio;
            }

            if (_hasObservedPlayerHp && currentHp < _lastObservedPlayerHp - 0.01f && _hurtJuiceCooldown <= 0f)
            {
                _hurtJuiceCooldown = HurtJuiceCooldownDuration;
                HandleScreenFlashRequested(HurtFlashColor, 0.18f);
                HandleCameraShakeRequested(0.18f, 0.14f);
            }

            _lastObservedPlayerHp = currentHp;
            _hasObservedPlayerHp = true;
        }

        private void HandlePlayerEnded()
        {
            _isLowHp = false;
            CancelHitstopSafely(restoreIfPlaying: false);
        }

        private void HandlePlayerRevived()
        {
            _isLowHp = false;
            _hasObservedPlayerHp = false;
        }

        private void TriggerMicroHitstop(float durationSeconds)
        {
            if (_currentPhase != GamePhase.Playing || Time.timeScale <= 0.01f)
            {
                return;
            }

            float clamped = Mathf.Clamp(durationSeconds, MinHitstopDuration, MaxHitstopDuration);
            if (_reducedVfx)
            {
                clamped *= 0.65f;
            }

            if (!_hitstopActive)
            {
                _hitstopActive = true;
                _hitstopRemainingUnscaled = clamped;
                Time.timeScale = HitstopTimeScale;
            }
            else if (clamped > _hitstopRemainingUnscaled)
            {
                _hitstopRemainingUnscaled = clamped;
            }
        }

        private void UpdateHitstop(float unscaledDt)
        {
            if (!_hitstopActive)
            {
                return;
            }

            // If another system paused the game or entered a modal, drop hitstop cleanly without touching timeScale
            if (_currentPhase != GamePhase.Playing || Time.timeScale <= 0.001f)
            {
                _hitstopActive = false;
                _hitstopRemainingUnscaled = 0f;
                return;
            }

            _hitstopRemainingUnscaled -= unscaledDt;
            if (_hitstopRemainingUnscaled <= 0f)
            {
                _hitstopActive = false;
                _hitstopRemainingUnscaled = 0f;
                if (_currentPhase == GamePhase.Playing)
                {
                    Time.timeScale = 1f;
                }
            }
        }

        private void CancelHitstopSafely(bool restoreIfPlaying)
        {
            if (!_hitstopActive)
            {
                return;
            }

            _hitstopActive = false;
            _hitstopRemainingUnscaled = 0f;

            if (restoreIfPlaying && _currentPhase == GamePhase.Playing && Time.timeScale > 0.001f && Time.timeScale < 0.99f)
            {
                Time.timeScale = 1f;
            }
        }

        private void UpdateLowHpVignette(float unscaledDt)
        {
            if (lowHpVignetteImage == null)
            {
                return;
            }

            bool shouldShow = _isLowHp && _currentPhase == GamePhase.Playing;
            if (shouldShow)
            {
                _lowHpPulsePhase += unscaledDt * 4.4f;
                if (_lowHpPulsePhase > Mathf.PI * 200f)
                {
                    _lowHpPulsePhase -= Mathf.PI * 200f;
                }

                float wave = 0.5f + 0.5f * Mathf.Sin(_lowHpPulsePhase);
                float maxAlpha = _reducedVfx ? 0.20f : 0.42f;
                float minAlpha = _reducedVfx ? 0.06f : 0.14f;
                float targetAlpha = Mathf.Lerp(minAlpha, maxAlpha, wave);
                _lowHpCurrentAlpha = Mathf.MoveTowards(_lowHpCurrentAlpha, targetAlpha, unscaledDt * 2.2f);

                if (!lowHpVignetteImage.enabled)
                {
                    lowHpVignetteImage.enabled = true;
                }

                Color c = LowHpVignetteBaseColor;
                c.a = _lowHpCurrentAlpha;
                lowHpVignetteImage.color = c;
            }
            else if (_lowHpCurrentAlpha > 0.001f)
            {
                _lowHpCurrentAlpha = Mathf.MoveTowards(_lowHpCurrentAlpha, 0f, unscaledDt * 2.6f);
                Color c = LowHpVignetteBaseColor;
                c.a = _lowHpCurrentAlpha;
                lowHpVignetteImage.color = c;
                if (_lowHpCurrentAlpha <= 0.001f)
                {
                    _lowHpCurrentAlpha = 0f;
                    lowHpVignetteImage.enabled = false;
                }
            }
            else if (lowHpVignetteImage.enabled)
            {
                lowHpVignetteImage.enabled = false;
            }
        }

        private void UpdateScreenFlash(float unscaledDt)
        {
            if (!_flashActive || screenFlashImage == null)
            {
                return;
            }

            _flashTimer -= unscaledDt;
            if (_flashTimer <= 0f)
            {
                _flashActive = false;
                _flashTimer = 0f;
                Color c = _flashBaseColor;
                c.a = 0f;
                screenFlashImage.color = c;
                screenFlashImage.enabled = false;
                return;
            }

            float ratio = _flashDuration > 0f ? (_flashTimer / _flashDuration) : 0f;
            Color current = _flashBaseColor;
            current.a = _flashBaseColor.a * (ratio * ratio);
            screenFlashImage.color = current;
        }

        private void UpdateCameraShake(float unscaledDt)
        {
            if (_shakeTimer <= 0f)
            {
                return;
            }

            _shakeTimer -= unscaledDt;
            if (_shakeTimer <= 0f)
            {
                _shakeTimer = 0f;
                _shakeIntensity = 0f;
                ResetCameraShakeOffset();
                return;
            }

            float normalized = _shakeDuration > 0f ? Mathf.Clamp01(_shakeTimer / _shakeDuration) : 0f;
            float amplitude = _shakeIntensity * (normalized * normalized);
            _shakeNoisePhase += unscaledDt * shakeFrequency;

            float offsetX = (Mathf.PerlinNoise(_shakeNoisePhase, 0.37f) * 2f - 1f) * amplitude;
            float offsetY = (Mathf.PerlinNoise(0.73f, _shakeNoisePhase) * 2f - 1f) * amplitude;
            Vector3 desiredOffset = new Vector3(offsetX, offsetY, 0f);

            if (cinemachineCameraOffset != null)
            {
                cinemachineCameraOffset.Offset = desiredOffset;
            }
            else if (gameplayCamera != null)
            {
                Transform camTf = gameplayCamera.transform;
                camTf.localPosition = camTf.localPosition - _appliedFallbackCamOffset + desiredOffset;
                _appliedFallbackCamOffset = desiredOffset;
            }
        }

        private void UpdateKillCombo(float scaledDt)
        {
            if (_comboCount <= 0 || scaledDt <= 0f)
            {
                return;
            }

            _comboTimer -= scaledDt;
            if (_comboTimer <= 0f)
            {
                _comboTimer = 0f;
                _comboCount = 0;
                GameEvents.RaiseComboUpdated(0);
            }
        }

        private void ResolveCinemachineOffset()
        {
            if (cinemachineCameraOffset != null)
            {
                return;
            }

            cinemachineCameraOffset = FindFirstObjectByType<CinemachineCameraOffset>();
            if (cinemachineCameraOffset != null)
            {
                return;
            }

            CinemachineCamera cmCam = FindFirstObjectByType<CinemachineCamera>();
            if (cmCam != null)
            {
                cinemachineCameraOffset = cmCam.gameObject.AddComponent<CinemachineCameraOffset>();
                cinemachineCameraOffset.ApplyAfter = CinemachineCore.Stage.Body;
                cinemachineCameraOffset.Offset = Vector3.zero;
            }
        }

        private void ResetCameraShakeOffset()
        {
            if (cinemachineCameraOffset != null)
            {
                cinemachineCameraOffset.Offset = Vector3.zero;
            }

            if (gameplayCamera != null && _appliedFallbackCamOffset.sqrMagnitude > 0f)
            {
                gameplayCamera.transform.localPosition -= _appliedFallbackCamOffset;
                _appliedFallbackCamOffset = Vector3.zero;
            }
        }

        private void InitializePool()
        {
            if (_poolInitialized)
            {
                return;
            }

            if (burstParticlePrefab == null)
            {
                CreateRuntimeFallbackPrefab();
            }

            int capacity = Mathf.Clamp(prewarmCount, 16, MaxPoolSize);
            _particlePool = new ObjectPool<PooledBurstParticle>(
                CreatePoolItem,
                OnGetPoolItem,
                OnReleasePoolItem,
                OnDestroyPoolItem,
                collectionCheck: false,
                defaultCapacity: capacity,
                maxSize: MaxPoolSize);

            _poolInitialized = true;

            _prewarmScratch.Clear();
            for (int i = 0; i < capacity; i++)
            {
                _prewarmScratch.Add(_particlePool.Get());
            }

            for (int i = 0; i < _prewarmScratch.Count; i++)
            {
                _particlePool.Release(_prewarmScratch[i]);
            }

            _prewarmScratch.Clear();
        }

        private void CreateRuntimeFallbackPrefab()
        {
            _runtimeFallbackPrefab = new GameObject("RuntimeBurstSparkTemplate");
            _runtimeFallbackPrefab.SetActive(false);
            _runtimeFallbackPrefab.transform.SetParent(_particleContainer, false);

            SpriteRenderer sr = _runtimeFallbackPrefab.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 28;

            PooledBurstParticle particle = _runtimeFallbackPrefab.AddComponent<PooledBurstParticle>();
            particle.SetupReferences(sr);
            burstParticlePrefab = particle;
        }

        private PooledBurstParticle CreatePoolItem()
        {
            PooledBurstParticle item = Instantiate(burstParticlePrefab, _particleContainer);
            item.gameObject.SetActive(false);
            return item;
        }

        private static void OnGetPoolItem(PooledBurstParticle item)
        {
            item.gameObject.SetActive(true);
        }

        private static void OnReleasePoolItem(PooledBurstParticle item)
        {
            item.OnReleased();
            item.gameObject.SetActive(false);
        }

        private static void OnDestroyPoolItem(PooledBurstParticle item)
        {
            if (item != null)
            {
                Destroy(item.gameObject);
            }
        }
    }
}
