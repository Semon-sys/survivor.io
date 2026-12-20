using System;
using SurvivorIO.Core;
using SurvivorIO.Meta.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SurvivorIO.Juice
{
    public enum ExtraSfxId
    {
        PlayerHurt = 0,
        UiTabSwitch = 1,
        UiUpgrade = 2,
        WeaponBlade = 3,
        WeaponZap = 4,
        WeaponImpact = 5
    }

    /// <summary>
    /// Strict singleton procedural synthesizer for soothing lo-fi / kalimba / marimba SFX and
    /// dual-mood ambient BGM (Menu &amp; Gameplay) with smooth scene crossfading.
    /// Generates compact ASMR-style SFX AudioClips in Awake() and synthesizes both 22050 Hz BGM
    /// loops incrementally across frames in Update() so Awake() never hitches.
    /// Zero GC allocations in Update() and PlaySfx().
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public sealed class ProceduralAudioManager : MonoBehaviour
    {
        public static ProceduralAudioManager Instance { get; private set; }

        private const int SampleRate = 32000;
        private const int BgmSampleRate = 22050;
        private const float BgmLoopDuration = 12.0f; // 4 bars @ 80 BPM (3.0s per chord)
        private const int BgmSamplesPerFrame = 33075; // 1.5s per frame -> 8 frames per loop, zero Awake hitch
        private const int BgmSeamSamples = 2048; // ~93ms cosine tail-to-head seamless loop blend
        private const float BgmCrossfadeDuration = 0.9f;

        private const int SfxCount = 15;
        private const int ExtraSfxCount = 6;
        private const int SfxPoolSize = 6;
        private const int XpStreakSteps = 8; // C5, D5, E5, G5, A5, C6, D6, E6
        private const float XpStreakWindowSeconds = 0.65f;
        private const float HapticThrottleSeconds = 0.08f;
        private const float DefaultStandaloneBgmVolume = 0.55f;
        private const float DefaultStandaloneSfxVolume = 0.80f;
        private const float BgmComfortScale = 0.44f;
        private const float PitchJitterMin = 0.96f;
        private const float PitchJitterMax = 1.04f;
        private const float TwoPi = Mathf.PI * 2f;

        // C-major pentatonic kalimba chimes for ascending XP gem cascade
        private static readonly float[] XpPentatonicNotes =
        {
            523.25f,  // C5
            587.33f,  // D5
            659.25f,  // E5
            783.99f,  // G5
            880.00f,  // A5
            1046.50f, // C6
            1174.66f, // D6
            1318.51f  // E6
        };

        private static readonly float[] SfxGainTable =
        {
            0.36f, // 0: WeaponFire
            0.40f, // 1: EnemyHit
            0.60f, // 2: CritHit
            0.44f, // 3: EnemyDeath
            0.46f, // 4: XpPickup
            0.68f, // 5: PowerupPickup
            0.76f, // 6: LuckyChest
            0.80f, // 7: LevelUp
            0.84f, // 8: EvoUnlock
            0.68f, // 9: ShieldBreak
            0.56f, // 10: CrateBreak
            0.82f, // 11: BombExplosion
            0.80f, // 12: BossAlert
            0.48f, // 13: UiClick
            0.78f  // 14: GachaReveal
        };

        private static readonly float[] SfxThrottleTable =
        {
            0.065f, // 0: WeaponFire
            0.060f, // 1: EnemyHit
            0.055f, // 2: CritHit
            0.055f, // 3: EnemyDeath
            0.055f, // 4: XpPickup
            0.050f, // 5: PowerupPickup
            0.060f, // 6: LuckyChest
            0.120f, // 7: LevelUp
            0.150f, // 8: EvoUnlock
            0.080f, // 9: ShieldBreak
            0.060f, // 10: CrateBreak
            0.100f, // 11: BombExplosion
            0.250f, // 12: BossAlert
            0.030f, // 13: UiClick
            0.100f  // 14: GachaReveal
        };

        private static readonly float[] ExtraSfxGainTable =
        {
            0.66f, // 0: PlayerHurt
            0.44f, // 1: UiTabSwitch
            0.62f, // 2: UiUpgrade
            0.38f, // 3: WeaponBlade
            0.42f, // 4: WeaponZap
            0.44f  // 5: WeaponImpact
        };

        private static readonly float[] ExtraSfxThrottleTable =
        {
            0.090f, // 0: PlayerHurt
            0.035f, // 1: UiTabSwitch
            0.050f, // 2: UiUpgrade
            0.060f, // 3: WeaponBlade
            0.065f, // 4: WeaponZap
            0.060f  // 5: WeaponImpact
        };

        // Warm Rhodes chord progression: Cmaj9 -> Am9 -> Fmaj9 -> G6 (4 bars x 3.0s = 12.0s)
        private static readonly float[,] BgmChords =
        {
            { 130.81f, 196.00f, 246.94f, 293.66f, 329.63f }, // Cmaj9: C3, G3, B3, D4, E4
            { 110.00f, 164.81f, 196.00f, 246.94f, 261.63f }, // Am9:   A2, E3, G3, B3, C4
            { 174.61f, 220.00f, 261.63f, 329.63f, 392.00f }, // Fmaj9: F3, A3, C4, E4, G4
            { 146.83f, 196.00f, 246.94f, 329.63f, 440.00f }  // G6/9:  D3, G3, B3, E4, A4
        };

        private static readonly float[] BgmSubBassRoots =
        {
            65.41f, // C2
            55.00f, // A1
            87.31f, // F2
            98.00f  // G2
        };

        // Gentle pentatonic kalimba motif for Gameplay BGM (16 eighth-note slots per 2 bars)
        private static readonly float[] BgmGameMotif =
        {
            523.25f, 0f, 659.25f, 783.99f, 0f, 659.25f, 587.33f, 0f,
            659.25f, 0f, 880.00f, 783.99f, 0f, 659.25f, 523.25f, 0f
        };

        // Sparse ambient celesta/kalimba shimmer notes for Menu BGM (8 quarter-note slots per 2 bars)
        private static readonly float[] BgmMenuShimmer =
        {
            0f, 783.99f, 0f, 1046.50f, 0f, 659.25f, 880.00f, 0f
        };

        [Header("Audio Sources (Optional, Auto-Created If Null)")]
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource sfxSource;

        private AudioSource _bgmSecondarySource;
        private readonly AudioSource[] _sfxPool = new AudioSource[SfxPoolSize];
        private int _sfxPoolCursor;

        private readonly AudioClip[] _sfxClips = new AudioClip[SfxCount];
        private readonly AudioClip[] _extraSfxClips = new AudioClip[ExtraSfxCount];
        private readonly AudioClip[] _xpStreakClips = new AudioClip[XpStreakSteps];
        private readonly float[] _lastSfxTimes = new float[SfxCount];
        private readonly float[] _lastExtraSfxTimes = new float[ExtraSfxCount];
        private AudioClip _victoryClip;
        private AudioClip _bgmMenuClip;
        private AudioClip _bgmGameClip;

        // Dual-BGM smooth crossfade state (0 = Menu, 1 = Gameplay)
        private bool _targetBgmIsGameplay;
        private float _bgmCrossfadeT;

        // Incremental zero-hitch BGM synthesis state
        private float[] _bgmBuildBuffer;
        private int _bgmBuildCursor;
        private int _bgmTotalSamples;
        private int _bgmBuildStage; // 0 = idle/done, 1 = building active scene's BGM, 2 = building other BGM
        private bool _bgmBuildingGameplay;
        private uint _bgmRng;
        private float _bgmLp1;
        private float _bgmLp2;
        private float _bgmShakerLp;
        private float _bgmShakerHpPrev;

        private float _bgmVolume = DefaultStandaloneBgmVolume;
        private float _sfxVolume = DefaultStandaloneSfxVolume;
        private bool _hapticsEnabled = true;
        private bool _bgmEnabled = true;

        // Ascending pentatonic XP chime cascade + burst attenuation
        private int _xpStreakIndex;
        private int _xpRapidChainCount;
        private float _lastXpTime = -10f;
        private float _lastAnySfxTime = -10f;
        private int _recentBurstCount;
        private float _lastHapticTime = -10f;
        private float _lastObservedPlayerHp;
        private bool _hasObservedPlayerHp;

        private bool _isSingletonOwner;
        private bool _metaSubscribed;
        private bool _gameSubscribed;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _androidVibrator;
        private AndroidJavaClass _vibrationEffectClass;
        private int _androidSdkInt;
        private bool _androidHapticsInitialized;
#endif

        public float BgmVolume => _bgmVolume;
        public float SfxVolume => _sfxVolume;

        public void SetupReferences(AudioSource bgm, AudioSource sfx)
        {
            bgmSource = bgm;
            sfxSource = sfx;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (GetComponents<MonoBehaviour>().Length <= 1)
                {
                    Destroy(gameObject);
                }
                else
                {
                    Destroy(this);
                }
                return;
            }

            Instance = this;
            _isSingletonOwner = true;

            if (transform.parent == null)
            {
                DontDestroyOnLoad(gameObject);
            }

            for (int i = 0; i < SfxCount; i++)
            {
                _lastSfxTimes[i] = -10f;
            }
            for (int i = 0; i < ExtraSfxCount; i++)
            {
                _lastExtraSfxTimes[i] = -10f;
            }

            _targetBgmIsGameplay = IsGameplaySceneName(SceneManager.GetActiveScene().name);
            _bgmCrossfadeT = _targetBgmIsGameplay ? 1f : 0f;

            EnsureAudioSources();
            SynthesizeSfxClips();
            BeginIncrementalBgmSynthesis(_targetBgmIsGameplay);
            SyncSettings();

            SubscribeMetaEvents();
            SubscribeGameEvents();
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void Start()
        {
            if (!_isSingletonOwner)
            {
                return;
            }

            SyncSettings();
            RefreshBgmPlayback();
        }

        private void Update()
        {
            if (!_isSingletonOwner)
            {
                return;
            }

            if (_bgmBuildStage > 0)
            {
                StepIncrementalBgmSynthesis();
            }

            UpdateBgmCrossfade();
        }

        private void OnEnable()
        {
            if (!_isSingletonOwner)
            {
                return;
            }

            SubscribeMetaEvents();
            SubscribeGameEvents();
        }

        private void OnDisable()
        {
            if (!_isSingletonOwner)
            {
                return;
            }

            UnsubscribeMetaEvents();
            UnsubscribeGameEvents();
        }

        private void OnDestroy()
        {
            if (!_isSingletonOwner)
            {
                return;
            }

            SceneManager.sceneLoaded -= HandleSceneLoaded;
            UnsubscribeMetaEvents();
            UnsubscribeGameEvents();

            if (ReferenceEquals(Instance, this))
            {
                Instance = null;
            }

            ReleaseSynthesizedClips();
            DisposeAndroidHaptics();
            _isSingletonOwner = false;
        }

        public void PlaySfx(CombatSfxId id)
        {
            PlaySfx(id, 1f);
        }

        public void PlaySfx(CombatSfxId id, float volumeScale)
        {
            if (!_isSingletonOwner || _sfxVolume <= 0.001f)
            {
                return;
            }

            int idx = (int)id;
            if ((uint)idx >= SfxCount)
            {
                return;
            }

            float now = Time.unscaledTime;
            float throttle = SfxThrottleTable[idx];
            if (now - _lastSfxTimes[idx] < throttle)
            {
                return;
            }
            _lastSfxTimes[idx] = now;

            AudioClip clip;
            bool allowPitchJitter = ShouldJitterCombatSfx(id);
            float chainAttenuation = 1f;

            if (id == CombatSfxId.XpPickup)
            {
                if (now - _lastXpTime <= XpStreakWindowSeconds)
                {
                    _xpStreakIndex = (_xpStreakIndex + 1) % XpStreakSteps;
                    if (_xpRapidChainCount < 24)
                    {
                        _xpRapidChainCount++;
                    }
                }
                else
                {
                    _xpStreakIndex = 0;
                    _xpRapidChainCount = 0;
                }

                _lastXpTime = now;
                clip = _xpStreakClips[_xpStreakIndex];
                // Subtle attenuation on rapid XP chains so scooping 50 gems cascades like a zen wind-chime
                chainAttenuation = Mathf.Lerp(1.0f, 0.62f, Mathf.Clamp01(_xpRapidChainCount * 0.0625f));
            }
            else
            {
                clip = _sfxClips[idx];
            }

            if (clip == null)
            {
                return;
            }

            float burstScale = ComputeBurstAttenuation(now, id == CombatSfxId.UiClick || id == CombatSfxId.LevelUp || id == CombatSfxId.EvoUnlock);
            float gain = SfxGainTable[idx] * Mathf.Clamp(volumeScale, 0.05f, 1.5f) * chainAttenuation * burstScale;
            PlayOnPool(clip, gain, allowPitchJitter);
        }

        public void PlayExtraSfx(ExtraSfxId id, float volumeScale = 1f)
        {
            if (!_isSingletonOwner || _sfxVolume <= 0.001f)
            {
                return;
            }

            int idx = (int)id;
            if ((uint)idx >= ExtraSfxCount)
            {
                return;
            }

            float now = Time.unscaledTime;
            float throttle = ExtraSfxThrottleTable[idx];
            if (now - _lastExtraSfxTimes[idx] < throttle)
            {
                return;
            }
            _lastExtraSfxTimes[idx] = now;

            AudioClip clip = _extraSfxClips[idx];
            if (clip == null)
            {
                return;
            }

            bool jitter = id != ExtraSfxId.UiUpgrade && id != ExtraSfxId.UiTabSwitch;
            float burstScale = ComputeBurstAttenuation(now, id == ExtraSfxId.UiUpgrade || id == ExtraSfxId.UiTabSwitch || id == ExtraSfxId.PlayerHurt);
            float gain = ExtraSfxGainTable[idx] * Mathf.Clamp(volumeScale, 0.05f, 1.5f) * burstScale;
            PlayOnPool(clip, gain, jitter);
        }

        public void PlayWeaponSfx(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.Kunai:
                case WeaponId.Guardian:
                case WeaponId.Boomerang:
                    PlayExtraSfx(ExtraSfxId.WeaponBlade);
                    break;
                case WeaponId.LightningEmitter:
                case WeaponId.Forcefield:
                    PlayExtraSfx(ExtraSfxId.WeaponZap);
                    break;
                case WeaponId.Brick:
                case WeaponId.SoccerBall:
                case WeaponId.Molotov:
                    PlayExtraSfx(ExtraSfxId.WeaponImpact);
                    break;
                default:
                    PlaySfx(CombatSfxId.WeaponFire);
                    break;
            }
        }

        public void PlayPlayerHurt() => PlayExtraSfx(ExtraSfxId.PlayerHurt);
        public void PlayUiTabSwitch() => PlayExtraSfx(ExtraSfxId.UiTabSwitch);
        public void PlayUiUpgrade() => PlayExtraSfx(ExtraSfxId.UiUpgrade);

        public void TriggerHaptic()
        {
            TriggerHaptic(20L);
        }

        public void TriggerHaptic(long durationMs)
        {
            if (!_isSingletonOwner || !_hapticsEnabled)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastHapticTime < HapticThrottleSeconds)
            {
                return;
            }
            _lastHapticTime = now;

#if UNITY_ANDROID && !UNITY_EDITOR
            TriggerAndroidOneShotHaptic(durationMs);
#else
            _ = durationMs;
#endif
        }

        public void SetBgmEnabled(bool enabled)
        {
            _bgmEnabled = enabled;
            if (!_bgmEnabled)
            {
                if (bgmSource != null) bgmSource.Pause();
                if (_bgmSecondarySource != null) _bgmSecondarySource.Pause();
                return;
            }

            RefreshBgmPlayback();
        }

        public void SyncSettings()
        {
            SettingsSave settings = MetaServices.Settings != null ? MetaServices.Settings.Settings : null;
            if (settings != null)
            {
                _bgmVolume = Mathf.Clamp01(settings.bgmVolume);
                _sfxVolume = Mathf.Clamp01(settings.sfxVolume);
                _hapticsEnabled = settings.hapticsEnabled;
            }
            else
            {
                _bgmVolume = DefaultStandaloneBgmVolume;
                _sfxVolume = DefaultStandaloneSfxVolume;
                _hapticsEnabled = true;
            }

            ApplyBgmCrossfadeVolumes();

            if (sfxSource != null)
            {
                sfxSource.volume = _sfxVolume;
            }

            for (int i = 0; i < SfxPoolSize; i++)
            {
                if (_sfxPool[i] != null)
                {
                    _sfxPool[i].volume = _sfxVolume;
                }
            }
        }

        private float ComputeBurstAttenuation(float now, bool exemptFromDucking)
        {
            if (now - _lastAnySfxTime < 0.08f)
            {
                if (_recentBurstCount < 10)
                {
                    _recentBurstCount++;
                }
            }
            else
            {
                _recentBurstCount = 0;
            }
            _lastAnySfxTime = now;

            if (exemptFromDucking || _recentBurstCount <= 2)
            {
                return 1f;
            }

            return Mathf.Lerp(0.92f, 0.72f, (_recentBurstCount - 2) * 0.125f);
        }

        private static bool IsGameplaySceneName(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                return false;
            }

            return string.Equals(sceneName, "MainGame", StringComparison.OrdinalIgnoreCase)
                || sceneName.IndexOf("Game", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // GameplayMetaBridge.ReturnToMainMenu() clears GameEvents; re-attach cleanly on scene load.
            _hasObservedPlayerHp = false;
            _xpStreakIndex = 0;
            _xpRapidChainCount = 0;

            _targetBgmIsGameplay = IsGameplaySceneName(scene.name);

            UnsubscribeGameEvents();
            SubscribeGameEvents();
            SyncSettings();
            RefreshBgmPlayback();
        }

        private void HandleCombatSfxRequested(CombatSfxId sfxId)
        {
            PlaySfx(sfxId);
            if (sfxId == CombatSfxId.EvoUnlock
                || sfxId == CombatSfxId.BombExplosion
                || sfxId == CombatSfxId.BossAlert
                || sfxId == CombatSfxId.ShieldBreak)
            {
                TriggerHaptic(sfxId == CombatSfxId.BombExplosion ? 30L : 20L);
            }
        }

        private void HandlePlayerLevelUp(int newLevel)
        {
            PlaySfx(CombatSfxId.LevelUp);
            TriggerHaptic(20L);
        }

        private void HandleVictoryAchieved()
        {
            if (!_isSingletonOwner || _sfxVolume <= 0.001f || _victoryClip == null)
            {
                return;
            }

            PlayOnPool(_victoryClip, 0.84f, false);
            TriggerHaptic(25L);
        }

        private void HandlePlayerHpChanged(float currentHp, float maxHp)
        {
            if (_hasObservedPlayerHp && currentHp < _lastObservedPlayerHp - 0.01f)
            {
                PlayExtraSfx(ExtraSfxId.PlayerHurt);
                TriggerHaptic(22L);
            }

            _lastObservedPlayerHp = currentHp;
            _hasObservedPlayerHp = true;
        }

        private void HandlePlayerRevived()
        {
            _hasObservedPlayerHp = false;
        }

        private void HandleUpgradeChosen(UpgradeOption option)
        {
            if (!option.isEvo && option.kind != UpgradeKind.WeaponEvo)
            {
                PlayExtraSfx(ExtraSfxId.UiUpgrade);
            }
        }

        private void HandleRewardPopupRequested(RewardBundle bundle)
        {
            PlaySfx(CombatSfxId.GachaReveal);
            TriggerHaptic();
        }

        private void SubscribeMetaEvents()
        {
            if (_metaSubscribed)
            {
                return;
            }

            MetaEvents.OnSettingsChanged += SyncSettings;
            MetaEvents.OnRewardPopupRequested += HandleRewardPopupRequested;
            _metaSubscribed = true;
        }

        private void UnsubscribeMetaEvents()
        {
            if (!_metaSubscribed)
            {
                return;
            }

            MetaEvents.OnSettingsChanged -= SyncSettings;
            MetaEvents.OnRewardPopupRequested -= HandleRewardPopupRequested;
            _metaSubscribed = false;
        }

        private void SubscribeGameEvents()
        {
            if (_gameSubscribed)
            {
                return;
            }

            GameEvents.OnCombatSfxRequested += HandleCombatSfxRequested;
            GameEvents.OnPlayerLevelUp += HandlePlayerLevelUp;
            GameEvents.OnVictoryAchieved += HandleVictoryAchieved;
            GameEvents.OnPlayerHPChanged += HandlePlayerHpChanged;
            GameEvents.OnPlayerRevived += HandlePlayerRevived;
            GameEvents.OnUpgradeChosen += HandleUpgradeChosen;
            _gameSubscribed = true;
        }

        private void UnsubscribeGameEvents()
        {
            if (!_gameSubscribed)
            {
                return;
            }

            GameEvents.OnCombatSfxRequested -= HandleCombatSfxRequested;
            GameEvents.OnPlayerLevelUp -= HandlePlayerLevelUp;
            GameEvents.OnVictoryAchieved -= HandleVictoryAchieved;
            GameEvents.OnPlayerHPChanged -= HandlePlayerHpChanged;
            GameEvents.OnPlayerRevived -= HandlePlayerRevived;
            GameEvents.OnUpgradeChosen -= HandleUpgradeChosen;
            _gameSubscribed = false;
        }

        private void EnsureAudioSources()
        {
            AudioSource[] existing = GetComponents<AudioSource>();
            if (bgmSource == null && existing.Length >= 1)
            {
                bgmSource = existing[0];
            }
            if (sfxSource == null && existing.Length >= 2 && existing[1] != bgmSource)
            {
                sfxSource = existing[1];
            }

            if (bgmSource == null)
            {
                bgmSource = gameObject.AddComponent<AudioSource>();
            }
            if (sfxSource == null || sfxSource == bgmSource)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
            }

            for (int i = 0; i < existing.Length; i++)
            {
                AudioSource candidate = existing[i];
                if (candidate != null && candidate != bgmSource && candidate != sfxSource)
                {
                    _bgmSecondarySource = candidate;
                    break;
                }
            }
            if (_bgmSecondarySource == null)
            {
                _bgmSecondarySource = gameObject.AddComponent<AudioSource>();
            }

            ConfigureBgmSource(bgmSource);
            ConfigureBgmSource(_bgmSecondarySource);

            _sfxPool[0] = sfxSource;
            int reusedIndex = 1;
            for (int i = 0; i < existing.Length && reusedIndex < SfxPoolSize; i++)
            {
                AudioSource candidate = existing[i];
                if (candidate != null && candidate != bgmSource && candidate != _bgmSecondarySource && candidate != sfxSource)
                {
                    _sfxPool[reusedIndex++] = candidate;
                }
            }
            while (reusedIndex < SfxPoolSize)
            {
                _sfxPool[reusedIndex++] = gameObject.AddComponent<AudioSource>();
            }

            for (int i = 0; i < SfxPoolSize; i++)
            {
                AudioSource src = _sfxPool[i];
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.pitch = 1f;
                src.priority = 128;
            }
        }

        private static void ConfigureBgmSource(AudioSource src)
        {
            if (src == null) return;
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.pitch = 1f;
            src.priority = 64;
        }

        private void PlayOnPool(AudioClip clip, float gain, bool allowPitchJitter)
        {
            AudioSource source = _sfxPool[_sfxPoolCursor];
            _sfxPoolCursor = (_sfxPoolCursor + 1) % SfxPoolSize;
            if (source == null)
            {
                source = sfxSource;
            }
            if (source == null)
            {
                return;
            }

            source.pitch = allowPitchJitter
                ? UnityEngine.Random.Range(PitchJitterMin, PitchJitterMax)
                : 1f;
            source.volume = _sfxVolume;
            source.PlayOneShot(clip, gain);
        }

        private static bool ShouldJitterCombatSfx(CombatSfxId id)
        {
            return id == CombatSfxId.WeaponFire
                || id == CombatSfxId.EnemyHit
                || id == CombatSfxId.CritHit
                || id == CombatSfxId.EnemyDeath
                || id == CombatSfxId.CrateBreak
                || id == CombatSfxId.ShieldBreak
                || id == CombatSfxId.BombExplosion;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void TriggerAndroidOneShotHaptic(long durationMs)
        {
            try
            {
                if (!_androidHapticsInitialized)
                {
                    _androidHapticsInitialized = true;
                    using (AndroidJavaClass versionClass = new AndroidJavaClass("android.os.Build$VERSION"))
                    {
                        _androidSdkInt = versionClass.GetStatic<int>("SDK_INT");
                    }

                    using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        if (activity != null)
                        {
                            _androidVibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                        }
                    }

                    if (_androidSdkInt >= 26)
                    {
                        _vibrationEffectClass = new AndroidJavaClass("android.os.VibrationEffect");
                    }
                }

                if (_androidVibrator == null)
                {
                    return;
                }

                long clampedMs = durationMs < 10L ? 10L : (durationMs > 50L ? 50L : durationMs);
                if (_androidSdkInt >= 26 && _vibrationEffectClass != null)
                {
                    const int defaultAmplitude = -1; // VibrationEffect.DEFAULT_AMPLITUDE
                    using (AndroidJavaObject effect = _vibrationEffectClass.CallStatic<AndroidJavaObject>(
                        "createOneShot",
                        clampedMs,
                        defaultAmplitude))
                    {
                        if (effect != null)
                        {
                            _androidVibrator.Call("vibrate", effect);
                        }
                    }
                }
                else
                {
                    _androidVibrator.Call("vibrate", clampedMs);
                }
            }
            catch
            {
                // Safely ignore on devices/emulators lacking vibrator permission or hardware
            }
        }
#endif

        private void DisposeAndroidHaptics()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                _androidVibrator?.Dispose();
                _androidVibrator = null;
                _vibrationEffectClass?.Dispose();
                _vibrationEffectClass = null;
                _androidHapticsInitialized = false;
            }
            catch
            {
                _androidVibrator = null;
                _vibrationEffectClass = null;
            }
#endif
        }

        private void RefreshBgmPlayback()
        {
            if (bgmSource != null && _bgmMenuClip != null)
            {
                if (bgmSource.clip != _bgmMenuClip)
                {
                    bgmSource.clip = _bgmMenuClip;
                }
                bgmSource.loop = true;
                if (_bgmEnabled && !bgmSource.isPlaying && _bgmCrossfadeT < 0.999f)
                {
                    bgmSource.Play();
                }
            }

            if (_bgmSecondarySource != null && _bgmGameClip != null)
            {
                if (_bgmSecondarySource.clip != _bgmGameClip)
                {
                    _bgmSecondarySource.clip = _bgmGameClip;
                }
                _bgmSecondarySource.loop = true;
                if (_bgmEnabled && !_bgmSecondarySource.isPlaying && _bgmCrossfadeT > 0.001f)
                {
                    _bgmSecondarySource.Play();
                }
            }

            ApplyBgmCrossfadeVolumes();
        }

        private void UpdateBgmCrossfade()
        {
            float target = _targetBgmIsGameplay ? 1f : 0f;
            if (Mathf.Approximately(_bgmCrossfadeT, target))
            {
                return;
            }

            // Only advance toward a clip once it has finished incremental synthesis
            if (_targetBgmIsGameplay && _bgmGameClip == null)
            {
                return;
            }
            if (!_targetBgmIsGameplay && _bgmMenuClip == null)
            {
                return;
            }

            float step = Time.unscaledDeltaTime / BgmCrossfadeDuration;
            _bgmCrossfadeT = Mathf.MoveTowards(_bgmCrossfadeT, target, step);

            if (_bgmEnabled)
            {
                if (bgmSource != null && _bgmMenuClip != null && !bgmSource.isPlaying && _bgmCrossfadeT < 0.999f)
                {
                    bgmSource.clip = _bgmMenuClip;
                    bgmSource.Play();
                }
                if (_bgmSecondarySource != null && _bgmGameClip != null && !_bgmSecondarySource.isPlaying && _bgmCrossfadeT > 0.001f)
                {
                    _bgmSecondarySource.clip = _bgmGameClip;
                    _bgmSecondarySource.Play();
                }
            }

            ApplyBgmCrossfadeVolumes();

            // Pause silent deck cleanly once crossfade completes
            if (_bgmCrossfadeT >= 0.999f && bgmSource != null && bgmSource.isPlaying)
            {
                bgmSource.Pause();
            }
            else if (_bgmCrossfadeT <= 0.001f && _bgmSecondarySource != null && _bgmSecondarySource.isPlaying)
            {
                _bgmSecondarySource.Pause();
            }
        }

        private void ApplyBgmCrossfadeVolumes()
        {
            float baseVol = _bgmEnabled ? (_bgmVolume * BgmComfortScale) : 0f;
            float angle = _bgmCrossfadeT * (Mathf.PI * 0.5f);
            float menuWeight = Mathf.Cos(angle);
            float gameWeight = Mathf.Sin(angle);

            if (bgmSource != null)
            {
                bgmSource.volume = baseVol * menuWeight;
            }
            if (_bgmSecondarySource != null)
            {
                _bgmSecondarySource.volume = baseVol * gameWeight;
            }
        }

        private void SynthesizeSfxClips()
        {
            _sfxClips[(int)CombatSfxId.WeaponFire] = BuildWeaponFire();
            _sfxClips[(int)CombatSfxId.EnemyHit] = BuildEnemyHit();
            _sfxClips[(int)CombatSfxId.CritHit] = BuildCritHit();
            _sfxClips[(int)CombatSfxId.EnemyDeath] = BuildEnemyDeath();
            _sfxClips[(int)CombatSfxId.XpPickup] = BuildXpKalimbaChime(XpPentatonicNotes[0]);
            _sfxClips[(int)CombatSfxId.PowerupPickup] = BuildPowerupArpeggio();
            _sfxClips[(int)CombatSfxId.LuckyChest] = BuildLuckyChestTriad();
            _sfxClips[(int)CombatSfxId.LevelUp] = BuildLevelUpFanfare();
            _sfxClips[(int)CombatSfxId.EvoUnlock] = BuildEvoUnlockChord();
            _sfxClips[(int)CombatSfxId.ShieldBreak] = BuildShieldBreak();
            _sfxClips[(int)CombatSfxId.CrateBreak] = BuildCrateBreak();
            _sfxClips[(int)CombatSfxId.BombExplosion] = BuildBombExplosion();
            _sfxClips[(int)CombatSfxId.BossAlert] = BuildBossAlert();
            _sfxClips[(int)CombatSfxId.UiClick] = BuildUiClick();
            _sfxClips[(int)CombatSfxId.GachaReveal] = BuildGachaReveal();

            _extraSfxClips[(int)ExtraSfxId.PlayerHurt] = BuildPlayerHurt();
            _extraSfxClips[(int)ExtraSfxId.UiTabSwitch] = BuildUiTabSwitch();
            _extraSfxClips[(int)ExtraSfxId.UiUpgrade] = BuildUiUpgrade();
            _extraSfxClips[(int)ExtraSfxId.WeaponBlade] = BuildWeaponBlade();
            _extraSfxClips[(int)ExtraSfxId.WeaponZap] = BuildWeaponZap();
            _extraSfxClips[(int)ExtraSfxId.WeaponImpact] = BuildWeaponImpact();

            _victoryClip = BuildVictoryFanfare();

            _xpStreakClips[0] = _sfxClips[(int)CombatSfxId.XpPickup];
            for (int i = 1; i < XpStreakSteps; i++)
            {
                _xpStreakClips[i] = BuildXpKalimbaChime(XpPentatonicNotes[i]);
            }
        }

        private void BeginIncrementalBgmSynthesis(bool buildGameplayFirst)
        {
            _bgmTotalSamples = Mathf.RoundToInt(BgmSampleRate * BgmLoopDuration);
            _bgmBuildStage = 1;
            StartBgmTrackBuild(buildGameplayFirst);
        }

        private void StartBgmTrackBuild(bool isGameplay)
        {
            _bgmBuildingGameplay = isGameplay;
            _bgmBuildBuffer = new float[_bgmTotalSamples];
            _bgmBuildCursor = 0;
            _bgmRng = isGameplay ? 0x5A3E7711u : 0x2C91B407u;
            _bgmLp1 = 0f;
            _bgmLp2 = 0f;
            _bgmShakerLp = 0f;
            _bgmShakerHpPrev = 0f;
        }

        private void StepIncrementalBgmSynthesis()
        {
            if (_bgmBuildBuffer == null)
            {
                _bgmBuildStage = 0;
                return;
            }

            float invSampleRate = 1f / BgmSampleRate;
            int end = Mathf.Min(_bgmTotalSamples, _bgmBuildCursor + BgmSamplesPerFrame);

            if (_bgmBuildingGameplay)
            {
                for (int i = _bgmBuildCursor; i < end; i++)
                {
                    _bgmBuildBuffer[i] = EvaluateGameplayBgmSample(i * invSampleRate);
                }
            }
            else
            {
                for (int i = _bgmBuildCursor; i < end; i++)
                {
                    _bgmBuildBuffer[i] = EvaluateMenuBgmSample(i * invSampleRate);
                }
            }

            _bgmBuildCursor = end;
            if (_bgmBuildCursor < _bgmTotalSamples)
            {
                return;
            }

            // Render seamless continuation tail and cosine-crossfade into loop head for click-free looping
            for (int i = 0; i < BgmSeamSamples; i++)
            {
                float tailTime = (_bgmTotalSamples + i) * invSampleRate;
                float tailSample = _bgmBuildingGameplay
                    ? EvaluateGameplayBgmSample(tailTime)
                    : EvaluateMenuBgmSample(tailTime);
                float alpha = 0.5f * (1f - Mathf.Cos(Mathf.PI * i / BgmSeamSamples));
                _bgmBuildBuffer[i] = tailSample * (1f - alpha) + _bgmBuildBuffer[i] * alpha;
            }

            // Remove any residual DC offset and normalize peak cleanly <= 0.80f
            RemoveDcAndNormalize(_bgmBuildBuffer, 0.80f);

            if (_bgmBuildingGameplay)
            {
                _bgmGameClip = AudioClip.Create("BGM_LoFiWarmGroove", _bgmTotalSamples, 1, BgmSampleRate, false);
                _bgmGameClip.SetData(_bgmBuildBuffer, 0);
            }
            else
            {
                _bgmMenuClip = AudioClip.Create("BGM_LoFiCozyRhodes", _bgmTotalSamples, 1, BgmSampleRate, false);
                _bgmMenuClip.SetData(_bgmBuildBuffer, 0);
            }

            _bgmBuildBuffer = null;
            RefreshBgmPlayback();

            if (_bgmBuildStage == 1)
            {
                _bgmBuildStage = 2;
                StartBgmTrackBuild(!_bgmBuildingGameplay);
            }
            else
            {
                _bgmBuildStage = 0;
            }
        }

        private float EvaluateMenuBgmSample(float t)
        {
            float wrappedT = t % BgmLoopDuration;
            const float barDur = 3.0f; // 80 BPM, 4 beats per bar
            int bar = (int)(wrappedT / barDur);
            if (bar > 3) bar = 3;
            float barTime = wrappedT - bar * barDur;

            // 1. Warm cozy Rhodes / electric-piano pad (Cmaj9 -> Am9 -> Fmaj9 -> G6)
            // Soft swell-in and gentle release so chord changes melt effortlessly
            float chordEnv = Mathf.Min(1f, barTime / 0.14f) * Mathf.Exp(-barTime * 0.34f);
            float breathLfo = 0.86f + 0.14f * Mathf.Sin(TwoPi * 0.25f * t);
            float tineDecay = Mathf.Exp(-barTime * 2.4f);

            float rhodes = 0f;
            for (int v = 0; v < 5; v++)
            {
                float f = BgmChords[bar, v];
                float voiceWeight = v == 0 ? 0.28f : (v == 4 ? 0.14f : 0.20f);
                // Pure sine + warm 2nd harmonic + gentle Rhodes tine 3rd harmonic
                float s = Mathf.Sin(TwoPi * f * t)
                    + Mathf.Sin(TwoPi * f * 2f * t) * (0.14f * tineDecay + 0.04f)
                    + Mathf.Sin(TwoPi * f * 3f * t) * (0.045f * tineDecay);
                rhodes += s * voiceWeight;
            }
            rhodes *= chordEnv * breathLfo * 0.44f;

            // 2. Ultra-warm sub-pad cushion
            float root = BgmSubBassRoots[bar];
            float subPad = Mathf.Sin(TwoPi * root * t) * (0.55f + 0.45f * Mathf.Sin(TwoPi * (1f / 6f) * t)) * 0.16f;

            // 3. Soft ambient kalimba/celesta shimmer droplets
            const float shimmerStepDur = 0.75f; // quarter note @ 80 BPM
            int shimmerIdx = ((int)(wrappedT / shimmerStepDur)) % BgmMenuShimmer.Length;
            float shimmerTime = wrappedT % shimmerStepDur;
            float shimmerFreq = BgmMenuShimmer[shimmerIdx];
            float shimmer = 0f;
            if (shimmerFreq > 0f)
            {
                float sEnv = Mathf.Min(1f, shimmerTime / 0.012f) * Mathf.Exp(-shimmerTime * 3.8f);
                shimmer = (Mathf.Sin(TwoPi * shimmerFreq * t) * 0.75f
                    + Mathf.Sin(TwoPi * shimmerFreq * 2f * t) * 0.16f * Mathf.Exp(-shimmerTime * 8f)) * sEnv * 0.11f;
            }

            // Gentle breathing 2-pole low-pass filter to keep tone velvety and warm
            float lpCutoff = 0.18f + 0.06f * Mathf.Sin(TwoPi * (1f / 12f) * t);
            float raw = rhodes + subPad + shimmer;
            _bgmLp1 += (raw - _bgmLp1) * lpCutoff;
            _bgmLp2 += (_bgmLp1 - _bgmLp2) * (lpCutoff * 1.15f);

            return SoftClip(_bgmLp2 * 1.25f) * 0.78f;
        }

        private float EvaluateGameplayBgmSample(float t)
        {
            float wrappedT = t % BgmLoopDuration;
            const float barDur = 3.0f;
            const float beatDur = 0.75f;     // 80 BPM
            const float eighthDur = 0.375f;  // 8th note

            int bar = (int)(wrappedT / barDur);
            if (bar > 3) bar = 3;
            float barTime = wrappedT - bar * barDur;

            // 1. Warm Rhodes harmonic bed (slightly lighter for combat clarity)
            float chordEnv = Mathf.Min(1f, barTime / 0.08f) * Mathf.Exp(-barTime * 0.42f);
            float tineDecay = Mathf.Exp(-barTime * 2.8f);
            float rhodes = 0f;
            for (int v = 0; v < 5; v++)
            {
                float f = BgmChords[bar, v];
                float voiceWeight = v == 0 ? 0.24f : (v == 4 ? 0.12f : 0.18f);
                float s = Mathf.Sin(TwoPi * f * t)
                    + Mathf.Sin(TwoPi * f * 2f * t) * (0.12f * tineDecay + 0.03f);
                rhodes += s * voiceWeight;
            }
            rhodes *= chordEnv * 0.34f;

            // 2. Warm sub-bass chillhop pulse (beats 1 and 2.5 of each bar)
            float root = BgmSubBassRoots[bar];
            float bassEnv = 0f;
            if (barTime < 1.125f)
            {
                bassEnv = Mathf.Min(1f, barTime / 0.015f) * Mathf.Exp(-barTime * 2.8f);
            }
            else if (barTime < 2.25f)
            {
                float bt = barTime - 1.125f;
                bassEnv = Mathf.Min(1f, bt / 0.015f) * Mathf.Exp(-bt * 3.2f) * 0.85f;
            }
            else
            {
                float bt = barTime - 2.25f;
                bassEnv = Mathf.Min(1f, bt / 0.015f) * Mathf.Exp(-bt * 3.6f) * 0.72f;
            }
            float subBass = (Mathf.Sin(TwoPi * root * t) * 0.85f + Mathf.Sin(TwoPi * root * 2f * t) * 0.15f) * bassEnv * 0.28f;

            // 3. Soft cushioned lo-fi kick on beats 1 and 3
            float halfBarTime = barTime % (beatDur * 2f);
            float kickFreq = Mathf.Lerp(92f, 44f, Mathf.Min(1f, halfBarTime * 9f));
            float kickEnv = Mathf.Min(1f, halfBarTime / 0.006f) * Mathf.Exp(-halfBarTime * 11.5f);
            float kick = Mathf.Sin(TwoPi * kickFreq * halfBarTime) * kickEnv * 0.20f;

            // 4. Gentle brushed/muffled shaker rhythm on 8th notes (very soft, never fatiguing)
            int eighthIdx = (int)(wrappedT / eighthDur);
            float eighthTime = wrappedT - eighthIdx * eighthDur;
            float n = NextNoise(ref _bgmRng);
            // Band-limit noise: gentle high-pass then warm low-pass for brushed wool/shaker texture
            float hp = n - _bgmShakerHpPrev * 0.65f;
            _bgmShakerHpPrev = n;
            _bgmShakerLp += (hp - _bgmShakerLp) * 0.22f;
            float shakerAccent = (eighthIdx % 2 == 1) ? 1.0f : 0.45f;
            float shakerEnv = Mathf.Min(1f, eighthTime / 0.012f) * Mathf.Exp(-eighthTime * 22f);
            float shaker = _bgmShakerLp * shakerEnv * shakerAccent * 0.065f;

            // 5. Gentle wooden kalimba pentatonic motif
            int motifIdx = eighthIdx % BgmGameMotif.Length;
            float motifFreq = BgmGameMotif[motifIdx];
            float motif = 0f;
            if (motifFreq > 0f)
            {
                float mEnv = Mathf.Min(1f, eighthTime / 0.005f) * Mathf.Exp(-eighthTime * 6.5f);
                motif = (Mathf.Sin(TwoPi * motifFreq * t) * 0.72f
                    + Mathf.Sin(TwoPi * motifFreq * 2f * t) * 0.15f * Mathf.Exp(-eighthTime * 14f)) * mEnv * 0.12f;
            }

            // Warm master low-pass tilt
            float tonal = rhodes + subBass + motif;
            _bgmLp1 += (tonal - _bgmLp1) * 0.28f;
            float mix = _bgmLp1 + kick + shaker;

            return SoftClip(mix * 1.22f) * 0.78f;
        }

        private void ReleaseSynthesizedClips()
        {
            _bgmBuildStage = 0;
            _bgmBuildBuffer = null;

            for (int i = 0; i < _sfxClips.Length; i++)
            {
                if (_sfxClips[i] != null)
                {
                    Destroy(_sfxClips[i]);
                    _sfxClips[i] = null;
                }
            }

            for (int i = 0; i < _extraSfxClips.Length; i++)
            {
                if (_extraSfxClips[i] != null)
                {
                    Destroy(_extraSfxClips[i]);
                    _extraSfxClips[i] = null;
                }
            }

            for (int i = 1; i < _xpStreakClips.Length; i++)
            {
                if (_xpStreakClips[i] != null)
                {
                    Destroy(_xpStreakClips[i]);
                    _xpStreakClips[i] = null;
                }
            }
            _xpStreakClips[0] = null;

            if (_victoryClip != null)
            {
                Destroy(_victoryClip);
                _victoryClip = null;
            }

            if (_bgmMenuClip != null)
            {
                Destroy(_bgmMenuClip);
                _bgmMenuClip = null;
            }

            if (_bgmGameClip != null)
            {
                Destroy(_bgmGameClip);
                _bgmGameClip = null;
            }
        }

        private static float NextNoise(ref uint rng)
        {
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return ((rng & 0x00FFFFFFu) / 8388607.5f) - 1f;
        }

        private static float SoftClip(float x)
        {
            return (float)Math.Tanh(x);
        }

        private static float TriangleWave(float phase)
        {
            float p = (phase / TwoPi) % 1f;
            if (p < 0f) p += 1f;
            return 4f * Mathf.Abs(p - 0.5f) - 1f;
        }

        private static void RemoveDcAndNormalize(float[] data, float targetPeak)
        {
            int len = data.Length;
            if (len == 0) return;

            double sum = 0.0;
            for (int i = 0; i < len; i++)
            {
                sum += data[i];
            }
            float mean = (float)(sum / len);

            float peak = 0f;
            for (int i = 0; i < len; i++)
            {
                float v = data[i] - mean;
                data[i] = v;
                float a = Mathf.Abs(v);
                if (a > peak) peak = a;
            }

            if (peak > 0.0001f)
            {
                float scale = Mathf.Min(targetPeak / peak, 1.5f);
                if (peak > targetPeak)
                {
                    scale = targetPeak / peak;
                }
                for (int i = 0; i < len; i++)
                {
                    data[i] *= scale;
                }
            }
        }

        private static void ApplyWarmMultiTapEcho(float[] data, int sampleRate, float wetMix)
        {
            int len = data.Length;
            int d1 = Mathf.RoundToInt(sampleRate * 0.053f);
            int d2 = Mathf.RoundToInt(sampleRate * 0.109f);
            int d3 = Mathf.RoundToInt(sampleRate * 0.173f);

            float[] echo = new float[len];
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float tap = 0f;
                if (i >= d1) tap += data[i - d1] * 0.44f;
                if (i >= d2) tap += data[i - d2] * 0.26f;
                if (i >= d3) tap += data[i - d3] * 0.14f;
                lp += (tap - lp) * 0.26f;
                echo[i] = lp;
            }

            for (int i = 0; i < len; i++)
            {
                data[i] = SoftClip(data[i] + echo[i] * wetMix);
            }
        }

        private static AudioClip FinalizeSfxClip(string clipName, float[] data, float targetPeak = 0.82f, float fadeInMs = 3.0f, float fadeOutMs = 12.0f)
        {
            int len = data.Length;
            if (len > 0)
            {
                // 1. Soft-clip & remove DC offset
                double sum = 0.0;
                for (int i = 0; i < len; i++)
                {
                    float s = SoftClip(data[i]);
                    data[i] = s;
                    sum += s;
                }
                float mean = (float)(sum / len);
                for (int i = 0; i < len; i++)
                {
                    data[i] -= mean;
                }

                // 2. Smooth raised-cosine fade-in (2-5ms) and fade-out (>=10ms) for zero clicks/pops
                int fadeInSamples = Mathf.Clamp(Mathf.RoundToInt(SampleRate * fadeInMs * 0.001f), 16, len / 4);
                int fadeOutSamples = Mathf.Clamp(Mathf.RoundToInt(SampleRate * fadeOutMs * 0.001f), 64, len / 2);

                for (int i = 0; i < fadeInSamples; i++)
                {
                    float w = 0.5f * (1f - Mathf.Cos(Mathf.PI * i / fadeInSamples));
                    data[i] *= w;
                }
                for (int i = 0; i < fadeOutSamples; i++)
                {
                    float w = 0.5f * (1f - Mathf.Cos(Mathf.PI * i / fadeOutSamples));
                    data[len - 1 - i] *= w;
                }

                // 3. Clean peak normalization <= 0.85f
                float clampedTarget = Mathf.Min(targetPeak, 0.84f);
                float peak = 0f;
                for (int i = 0; i < len; i++)
                {
                    float a = Mathf.Abs(data[i]);
                    if (a > peak) peak = a;
                }
                if (peak > 0.0001f)
                {
                    float scale = clampedTarget / peak;
                    for (int i = 0; i < len; i++)
                    {
                        data[i] *= scale;
                    }
                }
            }

            AudioClip clip = AudioClip.Create(clipName, len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // --- Soothing Kalimba / Marimba / ASMR SFX Synthesizers ---

        private static AudioClip BuildXpKalimbaChime(float freq)
        {
            int count = Mathf.RoundToInt(SampleRate * 0.165f);
            float[] data = new float[count];
            uint rng = 0x55AA1234u ^ (uint)Mathf.RoundToInt(freq * 10f);
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                // Silky exponential marimba/kalimba envelope
                float env = Mathf.Min(1f, t / 0.0028f) * Mathf.Exp(-u * 4.8f);
                // Warm wooden bar harmonics: fundamental + soft 2nd + quick resonant 4th wood overtone
                float tone = Mathf.Sin(TwoPi * freq * t) * 0.70f
                    + Mathf.Sin(TwoPi * freq * 2.0f * t) * 0.18f * Mathf.Exp(-u * 6.5f)
                    + Mathf.Sin(TwoPi * freq * 3.98f * t) * 0.07f * Mathf.Exp(-u * 18.0f);

                // Tiny soft felt mallet transient
                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.12f;
                float mallet = lp * Mathf.Exp(-t * 280f) * 0.16f;

                data[i] = (tone * env + mallet) * 1.10f;
            }

            return FinalizeSfxClip("SFX_XpKalimba", data, 0.80f, 2.5f, 16f);
        }

        private static AudioClip BuildWeaponFire()
        {
            // Soft airy breathy whoosh + gentle plucked synth note
            int count = Mathf.RoundToInt(SampleRate * 0.095f);
            float[] data = new float[count];
            uint rng = 0x13579BDFu;
            float phase = 0f;
            float lp = 0f;
            float hpPrev = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(540f, 290f, Mathf.Pow(u, 0.6f));
                phase += TwoPi * freq / SampleRate;

                // Soft band-limited breathy air
                float n = NextNoise(ref rng);
                float hp = n - hpPrev * 0.55f;
                hpPrev = n;
                lp += (hp - lp) * 0.18f;

                float pluckEnv = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-u * 6.2f);
                float airEnv = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.75f)) * 0.45f;

                float pluck = (Mathf.Sin(phase) * 0.68f + TriangleWave(phase * 2f) * 0.12f) * pluckEnv;
                data[i] = (pluck + lp * airEnv * 0.42f) * 1.10f;
            }

            return FinalizeSfxClip("SFX_WeaponFire", data, 0.78f, 2.5f, 14f);
        }

        private static AudioClip BuildEnemyHit()
        {
            // Warm, soft low-mid percussive pop / muted marimba tap (no harsh noise)
            int count = Mathf.RoundToInt(SampleRate * 0.068f);
            float[] data = new float[count];
            uint rng = 0x2468ACE1u;
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(265f, 118f, Mathf.Pow(u, 0.48f));
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.09f;

                float env = Mathf.Min(1f, t / 0.0025f) * Mathf.Exp(-u * 6.8f);
                float woodPop = Mathf.Sin(phase) * 0.80f
                    + Mathf.Sin(phase * 2f) * 0.14f * Mathf.Exp(-u * 12f)
                    + lp * 0.18f;
                data[i] = woodPop * env * 1.15f;
            }

            return FinalizeSfxClip("SFX_EnemyHit", data, 0.80f, 2.0f, 12f);
        }

        private static AudioClip BuildCritHit()
        {
            // Warm double-harmonic crystalline bell sparkle + soft cushioned thump
            int count = Mathf.RoundToInt(SampleRate * 0.175f);
            float[] data = new float[count];
            float pThump = 0f;
            float pBell1 = 0f;
            float pBell2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                float thumpFreq = Mathf.Lerp(230f, 88f, Mathf.Pow(u, 0.42f));
                pThump += TwoPi * thumpFreq / SampleRate;
                pBell1 += TwoPi * 1318.51f / SampleRate; // E6
                pBell2 += TwoPi * 1975.53f / SampleRate; // B6 (pure fifth sparkle)

                float thumpEnv = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-u * 8.5f);
                float bellEnv = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 4.4f);

                float sparkle = (Mathf.Sin(pBell1) * 0.46f + Mathf.Sin(pBell2) * 0.28f * Mathf.Exp(-u * 3.0f)) * bellEnv;
                float thump = Mathf.Sin(pThump) * thumpEnv * 0.62f;
                data[i] = (thump + sparkle) * 1.15f;
            }

            return FinalizeSfxClip("SFX_CritHit", data, 0.82f, 2.5f, 18f);
        }

        private static AudioClip BuildEnemyDeath()
        {
            // Soft cushioned bubble / hollow wood pop
            int count = Mathf.RoundToInt(SampleRate * 0.110f);
            float[] data = new float[count];
            uint rng = 0xCAFEBABEu;
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = u < 0.30f
                    ? Mathf.Lerp(210f, 460f, u / 0.30f)
                    : Mathf.Lerp(460f, 155f, (u - 0.30f) / 0.70f);
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.10f;

                float env = Mathf.Min(1f, t / 0.0035f) * Mathf.Exp(-u * 5.6f);
                float pop = Mathf.Sin(phase) * 0.82f + Mathf.Sin(phase * 1.5f) * 0.12f * Mathf.Exp(-u * 9f) + lp * 0.16f;
                data[i] = pop * env * 1.12f;
            }

            return FinalizeSfxClip("SFX_EnemyDeath", data, 0.80f, 2.5f, 15f);
        }

        private static AudioClip BuildPowerupArpeggio()
        {
            // Warm ascending C-major kalimba arpeggio with gentle echo
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5 E5 G5 C6
            float totalDur = 0.42f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.068f;
                float f = notes[n];
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;
                    float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 8.5f);
                    float tone = Mathf.Sin(TwoPi * f * t) * 0.72f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.18f * Mathf.Exp(-t * 14f);
                    data[i] += tone * env * 0.48f;
                }
            }

            ApplyWarmMultiTapEcho(data, SampleRate, 0.35f);
            return FinalizeSfxClip("SFX_PowerupPickup", data, 0.82f, 3.0f, 24f);
        }

        private static AudioClip BuildLuckyChestTriad()
        {
            // Lush warm harp/kalimba major-7th shimmer
            float[] notes = { 523.25f, 659.25f, 783.99f, 987.77f, 1174.66f, 1318.51f }; // Cmaj9 + E6
            float totalDur = 0.56f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.050f;
                float f = notes[n];
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;
                    float env = Mathf.Min(1f, t / 0.005f) * Mathf.Exp(-t * 6.2f);
                    float bell = Mathf.Sin(TwoPi * f * t) * 0.68f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.20f * Mathf.Exp(-t * 9f);
                    data[i] += bell * env * 0.40f;
                }
            }

            ApplyWarmMultiTapEcho(data, SampleRate, 0.42f);
            return FinalizeSfxClip("SFX_LuckyChest", data, 0.82f, 3.0f, 28f);
        }

        private static AudioClip BuildLevelUpFanfare()
        {
            // Lush ascending Cmaj9 harp/kalimba arpeggio with warm bass & multi-tap echo
            float[] notes = { 523.25f, 659.25f, 783.99f, 987.77f, 1174.66f, 1567.98f }; // C5 E5 G5 B5 D6 G6
            float totalDur = 0.78f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.062f;
                float f = notes[n];
                float decay = n == notes.Length - 1 ? 3.8f : 5.8f;

                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;

                    float env = Mathf.Min(1f, t / 0.006f) * Mathf.Exp(-t * decay);
                    float harp = Mathf.Sin(TwoPi * f * t) * 0.68f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.18f * Mathf.Exp(-t * 8f)
                        + TriangleWave(TwoPi * f * t) * 0.10f;
                    data[i] += harp * env * 0.38f;
                }
            }

            // Warm C4 + G4 Rhodes bloom foundation
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float padEnv = Mathf.Min(1f, t / 0.045f) * Mathf.Exp(-t * 3.2f);
                data[i] += (Mathf.Sin(TwoPi * 261.63f * t) * 0.24f + Mathf.Sin(TwoPi * 392.00f * t) * 0.14f) * padEnv;
            }

            ApplyWarmMultiTapEcho(data, SampleRate, 0.48f);
            return FinalizeSfxClip("SFX_LevelUp", data, 0.82f, 4.0f, 36f);
        }

        private static AudioClip BuildEvoUnlockChord()
        {
            // Majestic, lush ascending Cmaj9 grand harp cascade + warm Rhodes bloom + multi-tap echo
            float[] notes = { 261.63f, 392.00f, 493.88f, 587.33f, 659.25f, 783.99f, 987.77f, 1174.66f };
            float totalDur = 0.88f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.046f;
                float f = notes[n];
                float decay = n >= notes.Length - 2 ? 3.2f : 5.0f;

                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;

                    float env = Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-t * decay);
                    float harp = Mathf.Sin(TwoPi * f * t) * 0.66f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.20f * Mathf.Exp(-t * 7f)
                        + Mathf.Sin(TwoPi * f * 3f * t) * 0.06f * Mathf.Exp(-t * 12f);
                    data[i] += harp * env * 0.34f;
                }
            }

            // Warm sub-bass C3 swell
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float subEnv = Mathf.Min(1f, t / 0.06f) * Mathf.Exp(-t * 2.6f);
                data[i] += Mathf.Sin(TwoPi * 130.81f * t) * subEnv * 0.28f;
            }

            ApplyWarmMultiTapEcho(data, SampleRate, 0.52f);
            return FinalizeSfxClip("SFX_EvoUnlock", data, 0.84f, 4.0f, 42f);
        }

        private static AudioClip BuildShieldBreak()
        {
            // Soft descending crystalline wind-chime scatter + cushioned sub-drop
            float[] chimes = { 1567.98f, 1318.51f, 1174.66f, 987.77f, 783.99f }; // G6 E6 D6 B5 G5
            float totalDur = 0.34f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            float subPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                float chimeSum = 0f;
                for (int s = 0; s < chimes.Length; s++)
                {
                    float dt = t - s * 0.026f;
                    if (dt < 0f) continue;
                    float f = chimes[s] * (1f - dt * 0.12f);
                    float cEnv = Mathf.Min(1f, dt / 0.003f) * Mathf.Exp(-dt * 12.5f);
                    chimeSum += Mathf.Sin(TwoPi * f * dt) * cEnv * 0.28f;
                }

                float subFreq = Mathf.Lerp(260f, 82f, u);
                subPhase += TwoPi * subFreq / SampleRate;
                float subDrop = Mathf.Sin(subPhase) * Mathf.Min(1f, t / 0.005f) * Mathf.Exp(-u * 7.2f) * 0.38f;
                data[i] = (chimeSum + subDrop) * 1.12f;
            }

            return FinalizeSfxClip("SFX_ShieldBreak", data, 0.80f, 3.0f, 20f);
        }

        private static AudioClip BuildCrateBreak()
        {
            // Warm hollow wooden marimba double-knock
            float totalDur = 0.17f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x88442211u;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.14f;

                float env1 = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * 24f);
                float t2 = t - 0.044f;
                float env2 = t2 > 0f ? Mathf.Min(1f, t2 / 0.003f) * Mathf.Exp(-t2 * 22f) : 0f;

                float wood = (Mathf.Sin(TwoPi * 210f * t) * 0.58f + Mathf.Sin(TwoPi * 355f * t) * 0.30f) * (env1 + env2 * 0.70f);
                float softTap = lp * (env1 * 0.32f + env2 * 0.38f);
                data[i] = (wood + softTap) * 1.15f;
            }

            return FinalizeSfxClip("SFX_CrateBreak", data, 0.80f, 2.5f, 16f);
        }

        private static AudioClip BuildBombExplosion()
        {
            // Deep, warm cushioned cinematic sub-bloom (velvety low-pass rumble, zero harshness)
            float totalDur = 0.60f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0xDEADBEEFu;
            float subPhase = 0f;
            float lp1 = 0f;
            float lp2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                float subFreq = Mathf.Lerp(118f, 34f, Mathf.Pow(u, 0.40f));
                subPhase += TwoPi * subFreq / SampleRate;

                float n = NextNoise(ref rng);
                float alpha = Mathf.Lerp(0.16f, 0.035f, u);
                lp1 += (n - lp1) * alpha;
                lp2 += (lp1 - lp2) * alpha;

                float attack = Mathf.Min(1f, t / 0.008f);
                float subEnv = attack * Mathf.Exp(-u * 3.6f);
                float rumbleEnv = attack * Mathf.Exp(-u * 3.1f);

                data[i] = (Mathf.Sin(subPhase) * subEnv * 0.82f + lp2 * rumbleEnv * 0.85f) * 1.25f;
            }

            return FinalizeSfxClip("SFX_BombExplosion", data, 0.84f, 4.0f, 36f);
        }

        private static AudioClip BuildBossAlert()
        {
            // Deep resonant Tibetan-gong / warm sub-brass swell (dramatic yet pleasing, zero siren)
            float totalDur = 0.92f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            float lp = 0f;

            const float f0 = 98.0f;    // G2
            const float f5 = 146.83f;  // D3 (warm fifth)
            const float fg1 = 198.2f;  // subtle gong partial
            const float fg2 = 271.5f;  // warm metallic bowl partial

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                // Slow majestic swell-in + long resonant breathing decay
                float swellEnv = Mathf.Min(1f, t / 0.14f) * Mathf.Exp(-u * 2.4f);
                float shimmer = 0.90f + 0.10f * Mathf.Sin(TwoPi * 4.5f * t);

                float gong = Mathf.Sin(TwoPi * f0 * t) * 0.56f
                    + Mathf.Sin(TwoPi * f5 * t) * 0.30f
                    + Mathf.Sin(TwoPi * fg1 * t) * 0.16f * Mathf.Exp(-u * 2.8f)
                    + Mathf.Sin(TwoPi * fg2 * t) * 0.09f * Mathf.Exp(-u * 4.5f);

                float raw = gong * swellEnv * shimmer;
                lp += (raw - lp) * 0.25f;
                data[i] = lp * 1.28f;
            }

            return FinalizeSfxClip("SFX_BossAlert", data, 0.82f, 5.0f, 48f);
        }

        private static AudioClip BuildUiClick()
        {
            // Crisp, delicate wooden pebble / water-droplet tap (~36ms)
            float totalDur = 0.036f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                // Gentle water-droplet resonant upward-kiss sweep
                float freq = Mathf.Lerp(560f, 840f, Mathf.Pow(u, 0.65f));
                phase += TwoPi * freq / SampleRate;
                float env = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-u * 7.8f);
                data[i] = (Mathf.Sin(phase) * 0.82f + Mathf.Sin(phase * 2f) * 0.10f * Mathf.Exp(-u * 14f)) * env;
            }

            return FinalizeSfxClip("SFX_UiClick", data, 0.76f, 2.0f, 10f);
        }

        private static AudioClip BuildGachaReveal()
        {
            // Lush ascending Gmaj9 harp/kalimba arpeggio with multi-tap warm echo
            float[] notes = { 392.00f, 587.33f, 783.99f, 880.00f, 987.77f, 1174.66f, 1567.98f }; // G4 D5 G5 A5 B5 D6 G6
            float totalDur = 0.78f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.054f;
                float f = notes[n];
                float decay = n == notes.Length - 1 ? 3.6f : 6.4f;

                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;

                    float env = Mathf.Min(1f, t / 0.005f) * Mathf.Exp(-t * decay);
                    float chime = Mathf.Sin(TwoPi * f * t) * 0.68f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.20f * Mathf.Exp(-t * 8f);
                    data[i] += chime * env * 0.38f;
                }
            }

            ApplyWarmMultiTapEcho(data, SampleRate, 0.48f);
            return FinalizeSfxClip("SFX_GachaReveal", data, 0.82f, 3.5f, 36f);
        }

        private static AudioClip BuildVictoryFanfare()
        {
            // Celebratory lush Cmaj9 harp/kalimba fanfare with warm Rhodes bloom & multi-tap echo
            float[] notes = { 523.25f, 659.25f, 783.99f, 987.77f, 1174.66f, 1318.51f, 1567.98f }; // C5 E5 G5 B5 D6 E6 G6
            float totalDur = 1.05f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.072f;
                float f = notes[n];
                float decay = n >= notes.Length - 2 ? 2.8f : 5.2f;

                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;

                    float env = Mathf.Min(1f, t / 0.007f) * Mathf.Exp(-t * decay);
                    float harp = Mathf.Sin(TwoPi * f * t) * 0.68f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.20f * Mathf.Exp(-t * 7f);
                    data[i] += harp * env * 0.36f;
                }
            }

            // Warm C3 + G3 + E4 Rhodes chord bloom
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float bloomEnv = Mathf.Min(1f, t / 0.09f) * Mathf.Exp(-t * 2.1f);
                data[i] += (Mathf.Sin(TwoPi * 130.81f * t) * 0.22f
                    + Mathf.Sin(TwoPi * 196.00f * t) * 0.16f
                    + Mathf.Sin(TwoPi * 329.63f * t) * 0.14f) * bloomEnv;
            }

            ApplyWarmMultiTapEcho(data, SampleRate, 0.54f);
            return FinalizeSfxClip("SFX_Victory", data, 0.84f, 4.0f, 52f);
        }

        private static AudioClip BuildPlayerHurt()
        {
            // Gentle warm low-pass thud (clear feedback without grating screech)
            float totalDur = 0.165f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0xBADC0FFEu;
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(165f, 56f, Mathf.Pow(u, 0.52f));
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.08f;

                float env = Mathf.Min(1f, t / 0.005f) * Mathf.Exp(-u * 5.0f);
                float thud = (Mathf.Sin(phase) * 0.78f + TriangleWave(phase * 0.5f) * 0.18f + lp * 0.28f) * env;
                data[i] = thud * 1.25f;
            }

            return FinalizeSfxClip("SFX_PlayerHurt", data, 0.82f, 3.0f, 18f);
        }

        private static AudioClip BuildUiTabSwitch()
        {
            // Soft airy velvet whoosh + delicate low marimba tick
            float totalDur = 0.075f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x4488CC22u;
            float lp = 0f;
            float hpPrev = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                // Soft velvet air whoosh
                float n = NextNoise(ref rng);
                float hp = n - hpPrev * 0.50f;
                hpPrev = n;
                lp += (hp - lp) * 0.16f;
                float whooshEnv = Mathf.Sin(Mathf.PI * u);

                // Delicate low marimba tick at G4 (392 Hz)
                float tickEnv = Mathf.Min(1f, t / 0.0025f) * Mathf.Exp(-u * 9.5f);
                float tick = Mathf.Sin(TwoPi * 392.00f * t) * tickEnv * 0.58f;

                data[i] = (tick + lp * whooshEnv * 0.36f) * 1.15f;
            }

            return FinalizeSfxClip("SFX_UiTabSwitch", data, 0.76f, 2.5f, 14f);
        }

        private static AudioClip BuildUiUpgrade()
        {
            // Satisfying 2-note warm ascending fifth chime (G5 -> D6)
            float[] notes = { 783.99f, 1174.66f }; // G5 -> D6
            float totalDur = 0.28f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.068f;
                float f = notes[n];
                float decay = n == 0 ? 10.5f : 7.2f;
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;
                    float env = Mathf.Min(1f, t / 0.0035f) * Mathf.Exp(-t * decay);
                    float chime = Mathf.Sin(TwoPi * f * t) * 0.72f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.18f * Mathf.Exp(-t * 14f);
                    data[i] += chime * env * 0.52f;
                }
            }

            ApplyWarmMultiTapEcho(data, SampleRate, 0.25f);
            return FinalizeSfxClip("SFX_UiUpgrade", data, 0.80f, 2.5f, 20f);
        }

        private static AudioClip BuildWeaponBlade()
        {
            // Soft airy silk/bamboo whoosh
            float totalDur = 0.098f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x31415926u;
            float phase = 0f;
            float lp = 0f;
            float hpPrev = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(920f, 420f, Mathf.Pow(u, 0.55f));
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                float hp = n - hpPrev * 0.62f;
                hpPrev = n;
                lp += (hp - lp) * 0.20f;

                float whooshEnv = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.7f));
                float toneEnv = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 6.5f);
                data[i] = (Mathf.Sin(phase) * toneEnv * 0.34f + lp * whooshEnv * 0.52f) * 1.12f;
            }

            return FinalizeSfxClip("SFX_WeaponBlade", data, 0.78f, 2.5f, 15f);
        }

        private static AudioClip BuildWeaponZap()
        {
            // Warm filtered electric shimmer (no piercing sawtooth!)
            float totalDur = 0.120f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x77AA55CCu;
            float phase1 = 0f;
            float phase2 = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float vibrato = 1f + 0.045f * Mathf.Sin(TwoPi * 38f * t);
                float f1 = Mathf.Lerp(740f, 440f, u) * vibrato;
                float f2 = f1 * 1.5f; // warm fifth harmonic shimmer
                phase1 += TwoPi * f1 / SampleRate;
                phase2 += TwoPi * f2 / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.15f;

                float env = Mathf.Min(1f, t / 0.0035f) * Mathf.Exp(-u * 5.6f);
                float shimmer = (Mathf.Sin(phase1) * 0.56f + Mathf.Sin(phase2) * 0.28f + lp * 0.24f) * env;
                data[i] = shimmer * 1.15f;
            }

            return FinalizeSfxClip("SFX_WeaponZap", data, 0.78f, 2.5f, 16f);
        }

        private static AudioClip BuildWeaponImpact()
        {
            // Cushioned warm bass thud
            float totalDur = 0.115f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0xA5A5F0F0u;
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(235f, 74f, Mathf.Pow(u, 0.45f));
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.12f;

                float env = Mathf.Min(1f, t / 0.0035f) * Mathf.Exp(-u * 6.0f);
                float punch = (Mathf.Sin(phase) * 0.78f + TriangleWave(phase * 0.5f) * 0.18f + lp * 0.22f) * env;
                data[i] = punch * 1.20f;
            }

            return FinalizeSfxClip("SFX_WeaponImpact", data, 0.80f, 3.0f, 16f);
        }
    }
}
