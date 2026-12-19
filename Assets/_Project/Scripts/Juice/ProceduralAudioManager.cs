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
    /// Strict singleton procedural synthesizer for all combat/meta SFX and looping dark-synthwave BGM.
    /// Generates compact SFX AudioClips in Awake() and synthesizes the 22050 Hz BGM incrementally across
    /// a few frames so Awake() never stalls low-end Android CPUs.
    /// Uses a 4-AudioSource SFX pool with subtle pitch jitter and short Android VibrationEffect haptics.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public sealed class ProceduralAudioManager : MonoBehaviour
    {
        public static ProceduralAudioManager Instance { get; private set; }

        private const int SampleRate = 32000;
        private const int BgmSampleRate = 22050;
        private const float BgmLoopDuration = 8.0f;
        private const int BgmSamplesPerFrame = 44100; // 2s of BGM per frame -> 4 frames total, zero Awake hitch
        private const int SfxCount = 15;
        private const int ExtraSfxCount = 6;
        private const int SfxPoolSize = 4;
        private const int XpStreakSteps = 14;
        private const float XpStreakWindowSeconds = 0.48f;
        private const float SfxThrottleSeconds = 0.045f;
        private const float HapticThrottleSeconds = 0.08f;
        private const float DefaultStandaloneBgmVolume = 0.55f;
        private const float DefaultStandaloneSfxVolume = 0.80f;
        private const float BgmComfortScale = 0.42f;
        private const float PitchJitterMin = 0.93f;
        private const float PitchJitterMax = 1.07f;
        private const float TwoPi = Mathf.PI * 2f;

        private static readonly float[] SfxGainTable =
        {
            0.40f, // 0: WeaponFire
            0.44f, // 1: EnemyHit
            0.66f, // 2: CritHit
            0.48f, // 3: EnemyDeath
            0.46f, // 4: XpPickup
            0.72f, // 5: PowerupPickup
            0.80f, // 6: LuckyChest
            0.86f, // 7: LevelUp
            0.92f, // 8: EvoUnlock
            0.76f, // 9: ShieldBreak
            0.62f, // 10: CrateBreak
            0.94f, // 11: BombExplosion
            0.84f, // 12: BossAlert
            0.52f, // 13: UiClick
            0.82f  // 14: GachaReveal
        };

        private static readonly float[] ExtraSfxGainTable =
        {
            0.72f, // 0: PlayerHurt
            0.46f, // 1: UiTabSwitch
            0.64f, // 2: UiUpgrade
            0.42f, // 3: WeaponBlade
            0.46f, // 4: WeaponZap
            0.48f  // 5: WeaponImpact
        };

        private static readonly float[] BgmBassRoots = { 55.0f, 43.65f, 65.41f, 49.0f };
        private static readonly float[] BgmArpScale = { 220.0f, 261.63f, 329.63f, 392.0f, 440.0f, 329.63f, 261.63f, 329.63f };

        [Header("Audio Sources (Optional, Auto-Created If Null)")]
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource sfxSource;

        private readonly AudioSource[] _sfxPool = new AudioSource[SfxPoolSize];
        private int _sfxPoolCursor;

        private readonly AudioClip[] _sfxClips = new AudioClip[SfxCount];
        private readonly AudioClip[] _extraSfxClips = new AudioClip[ExtraSfxCount];
        private readonly AudioClip[] _xpStreakClips = new AudioClip[XpStreakSteps];
        private readonly float[] _lastSfxTimes = new float[SfxCount];
        private readonly float[] _lastExtraSfxTimes = new float[ExtraSfxCount];
        private AudioClip _bgmClip;

        // Incremental zero-hitch BGM synthesis state
        private float[] _bgmBuildBuffer;
        private int _bgmBuildCursor;
        private int _bgmTotalSamples;
        private uint _bgmRng;
        private float _bgmBassLp;
        private float _bgmHatPrev;
        private bool _bgmBuildInProgress;

        private float _bgmVolume = DefaultStandaloneBgmVolume;
        private float _sfxVolume = DefaultStandaloneSfxVolume;
        private bool _hapticsEnabled = true;
        private bool _bgmEnabled = true;

        private int _xpStreakIndex;
        private float _lastXpTime = -10f;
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
                // Destroy cleanly: if this component is the only MonoBehaviour on its GameObject, remove the GO.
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

            EnsureAudioSources();
            SynthesizeSfxClips();
            BeginIncrementalBgmSynthesis();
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

            // Re-sync in Start() in case MetaServices.Settings initialized after our Awake().
            SyncSettings();
            StartBgmIfReady();
        }

        private void Update()
        {
            if (!_isSingletonOwner || !_bgmBuildInProgress)
            {
                return;
            }

            StepIncrementalBgmSynthesis();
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
            if (now - _lastSfxTimes[idx] < SfxThrottleSeconds)
            {
                return;
            }
            _lastSfxTimes[idx] = now;

            AudioClip clip;
            bool allowPitchJitter = ShouldJitterCombatSfx(id);
            if (id == CombatSfxId.XpPickup)
            {
                if (now - _lastXpTime <= XpStreakWindowSeconds)
                {
                    if (_xpStreakIndex < XpStreakSteps - 1)
                    {
                        _xpStreakIndex++;
                    }
                }
                else
                {
                    _xpStreakIndex = 0;
                }

                _lastXpTime = now;
                clip = _xpStreakClips[_xpStreakIndex];
            }
            else
            {
                clip = _sfxClips[idx];
            }

            if (clip == null)
            {
                return;
            }

            float gain = SfxGainTable[idx] * Mathf.Clamp(volumeScale, 0.05f, 1.5f);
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
            if (now - _lastExtraSfxTimes[idx] < SfxThrottleSeconds)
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
            float gain = ExtraSfxGainTable[idx] * Mathf.Clamp(volumeScale, 0.05f, 1.5f);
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
            if (bgmSource == null)
            {
                return;
            }

            if (!_bgmEnabled)
            {
                bgmSource.Pause();
            }
            else if (!bgmSource.isPlaying && _bgmClip != null)
            {
                bgmSource.Play();
            }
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

            if (bgmSource != null)
            {
                bgmSource.volume = _bgmVolume * BgmComfortScale;
            }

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

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // GameplayMetaBridge.ReturnToMainMenu() clears GameEvents; re-attach cleanly on scene load.
            _hasObservedPlayerHp = false;
            UnsubscribeGameEvents();
            SubscribeGameEvents();
            SyncSettings();
            StartBgmIfReady();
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

            bgmSource.playOnAwake = false;
            bgmSource.loop = true;
            bgmSource.spatialBlend = 0f;
            bgmSource.priority = 64;

            _sfxPool[0] = sfxSource;
            int reusedIndex = 1;
            for (int i = 0; i < existing.Length && reusedIndex < SfxPoolSize; i++)
            {
                AudioSource candidate = existing[i];
                if (candidate != null && candidate != bgmSource && candidate != sfxSource)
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

        private void StartBgmIfReady()
        {
            if (bgmSource == null || _bgmClip == null)
            {
                return;
            }

            if (bgmSource.clip != _bgmClip)
            {
                bgmSource.clip = _bgmClip;
            }

            bgmSource.loop = true;
            if (_bgmEnabled && !bgmSource.isPlaying)
            {
                bgmSource.Play();
            }
        }

        private void SynthesizeSfxClips()
        {
            _sfxClips[(int)CombatSfxId.WeaponFire] = BuildWeaponFire();
            _sfxClips[(int)CombatSfxId.EnemyHit] = BuildEnemyHit();
            _sfxClips[(int)CombatSfxId.CritHit] = BuildCritHit();
            _sfxClips[(int)CombatSfxId.EnemyDeath] = BuildEnemyDeath();
            _sfxClips[(int)CombatSfxId.XpPickup] = BuildXpChime(1.0f);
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

            for (int i = 0; i < XpStreakSteps; i++)
            {
                float t = XpStreakSteps > 1 ? (float)i / (XpStreakSteps - 1) : 0f;
                float pitchMult = Mathf.Lerp(1.0f, 1.65f, t);
                _xpStreakClips[i] = i == 0
                    ? _sfxClips[(int)CombatSfxId.XpPickup]
                    : BuildXpChime(pitchMult);
            }
        }

        private void BeginIncrementalBgmSynthesis()
        {
            _bgmTotalSamples = Mathf.RoundToInt(BgmSampleRate * BgmLoopDuration);
            _bgmBuildBuffer = new float[_bgmTotalSamples];
            _bgmBuildCursor = 0;
            _bgmRng = 0x42474D01u;
            _bgmBassLp = 0f;
            _bgmHatPrev = 0f;
            _bgmBuildInProgress = true;
        }

        private void StepIncrementalBgmSynthesis()
        {
            if (_bgmBuildBuffer == null)
            {
                _bgmBuildInProgress = false;
                return;
            }

            const float beatDur = 0.5f;     // 120 BPM
            const float step16Dur = 0.125f; // 16th note
            float invSampleRate = 1f / BgmSampleRate;

            int end = Mathf.Min(_bgmTotalSamples, _bgmBuildCursor + BgmSamplesPerFrame);
            for (int i = _bgmBuildCursor; i < end; i++)
            {
                float t = i * invSampleRate;
                int bar = (int)(t * 0.5f);
                if (bar > 3) bar = 3;
                float root = BgmBassRoots[bar];

                // 1. Driving dark-synthwave 16th-note rolling bass
                float stepTime = t % step16Dur;
                int stepIdx = (int)(t / step16Dur);
                float bassEnv = Mathf.Min(1f, stepTime * 125f) * Mathf.Exp(-stepTime * 12f);
                float octaveLift = (stepIdx % 4 == 2) ? 2.0f : 1.0f;
                float bassRaw = SawWave(TwoPi * root * octaveLift * t) * 0.55f
                    + Mathf.Sin(TwoPi * root * t) * 0.65f;
                _bgmBassLp += (bassRaw - _bgmBassLp) * 0.22f;
                float bass = _bgmBassLp * bassEnv * 0.34f;

                // 2. Subtle warm dark pad drone
                float padPulse = 0.72f + 0.28f * Mathf.Sin(TwoPi * 0.25f * t);
                float pad = (Mathf.Sin(TwoPi * 110.0f * t) * 0.40f
                    + Mathf.Sin(TwoPi * 165.0f * t) * 0.28f
                    + Mathf.Sin(TwoPi * 261.5f * t) * 0.16f) * padPulse * 0.14f;

                // 3. Soft muted quarter-note kick pulse
                float beatTime = t % beatDur;
                float kickFreq = Mathf.Lerp(95f, 38f, Mathf.Min(1f, beatTime * 11f));
                float kickEnv = Mathf.Min(1f, beatTime * 333.3f) * Mathf.Exp(-beatTime * 14f);
                float kick = Mathf.Sin(TwoPi * kickFreq * beatTime) * kickEnv * 0.26f;

                // 4. Crisp subtle off-beat synth hat
                float offBeatTime = (t + beatDur * 0.5f) % beatDur;
                float n = NextNoise(ref _bgmRng);
                float hp = n - _bgmHatPrev * 0.85f;
                _bgmHatPrev = n;
                float hat = hp * Mathf.Exp(-offBeatTime * 55f) * 0.045f;

                // 5. Gentle atmospheric 8th-note arpeggio
                int arpIdx = ((int)(t * 4f)) % BgmArpScale.Length;
                float arpTime = t % 0.25f;
                float arpFreq = BgmArpScale[arpIdx] * (bar == 1 ? 0.8909f : (bar == 3 ? 0.9438f : 1f));
                float arpEnv = Mathf.Min(1f, arpTime * 100f) * Mathf.Exp(-arpTime * 9.5f);
                float arp = (Mathf.Sin(TwoPi * arpFreq * t) * 0.65f + TriangleWave(TwoPi * arpFreq * t) * 0.25f) * arpEnv * 0.11f;

                _bgmBuildBuffer[i] = FastSoftClip((bass + pad + kick + hat + arp) * 1.15f) * 0.62f;
            }

            _bgmBuildCursor = end;
            if (_bgmBuildCursor >= _bgmTotalSamples)
            {
                const int seamSamples = 192;
                for (int i = 0; i < seamSamples; i++)
                {
                    float alpha = (float)i / seamSamples;
                    int tailIdx = _bgmTotalSamples - seamSamples + i;
                    _bgmBuildBuffer[tailIdx] = Mathf.Lerp(_bgmBuildBuffer[tailIdx], _bgmBuildBuffer[i], alpha);
                }

                _bgmClip = AudioClip.Create("BGM_DarkSynthwavePulse", _bgmTotalSamples, 1, BgmSampleRate, false);
                _bgmClip.SetData(_bgmBuildBuffer, 0);
                _bgmBuildBuffer = null;
                _bgmBuildInProgress = false;
                StartBgmIfReady();
            }
        }

        private void ReleaseSynthesizedClips()
        {
            _bgmBuildInProgress = false;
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

            // Index 0 shares _sfxClips[XpPickup]
            for (int i = 1; i < _xpStreakClips.Length; i++)
            {
                if (_xpStreakClips[i] != null)
                {
                    Destroy(_xpStreakClips[i]);
                    _xpStreakClips[i] = null;
                }
            }
            _xpStreakClips[0] = null;

            if (_bgmClip != null)
            {
                Destroy(_bgmClip);
                _bgmClip = null;
            }
        }

        private static float FastSoftClip(float x)
        {
            return x / (1f + Mathf.Abs(x));
        }

        private static AudioClip CreateClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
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

        private static float SawWave(float phase)
        {
            float p = (phase / TwoPi) % 1f;
            if (p < 0f) p += 1f;
            return 2f * p - 1f;
        }

        private static AudioClip BuildWeaponFire()
        {
            int count = Mathf.RoundToInt(SampleRate * 0.08f);
            float[] data = new float[count];
            uint rng = 0x13579BDFu;
            float phase = 0f;
            float prevNoise = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(1550f, 380f, Mathf.Pow(u, 0.55f));
                phase += TwoPi * freq / SampleRate;

                float rawNoise = NextNoise(ref rng);
                float hpNoise = rawNoise - prevNoise * 0.72f;
                prevNoise = rawNoise;

                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 6.5f);
                float click = Mathf.Sin(phase) * 0.62f + hpNoise * 0.38f;
                data[i] = SoftClip(click * env * 1.15f) * 0.85f;
            }

            return CreateClip("SFX_WeaponFire", data);
        }

        private static AudioClip BuildEnemyHit()
        {
            int count = Mathf.RoundToInt(SampleRate * 0.068f);
            float[] data = new float[count];
            uint rng = 0x2468ACE1u;
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(235f, 64f, Mathf.Pow(u, 0.45f));
                phase += TwoPi * freq / SampleRate;

                float noise = NextNoise(ref rng);
                lp += (noise - lp) * 0.25f;

                float env = Mathf.Min(1f, t / 0.0025f) * Mathf.Exp(-u * 7.2f);
                float sample = (Mathf.Sin(phase) * 0.82f + lp * 0.35f) * env;
                data[i] = SoftClip(sample * 1.35f) * 0.88f;
            }

            return CreateClip("SFX_EnemyHit", data);
        }

        private static AudioClip BuildCritHit()
        {
            int count = Mathf.RoundToInt(SampleRate * 0.15f);
            float[] data = new float[count];
            uint rng = 0x9E3779B9u;
            float pPunch = 0f;
            float pHi1 = 0f;
            float pHi2 = 0f;
            float pHi3 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                float punchFreq = Mathf.Lerp(420f, 110f, Mathf.Pow(u, 0.4f));
                pPunch += TwoPi * punchFreq / SampleRate;
                pHi1 += TwoPi * 1980f / SampleRate;
                pHi2 += TwoPi * 3180f / SampleRate;
                pHi3 += TwoPi * 4740f / SampleRate;

                float punchEnv = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-u * 10f);
                float ringEnv = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-u * 4.8f);
                float crack = NextNoise(ref rng) * Mathf.Exp(-u * 22f) * 0.55f;

                float metallic = (Mathf.Sin(pHi1) * 0.45f + Mathf.Sin(pHi2) * 0.32f + Mathf.Sin(pHi3) * 0.18f) * ringEnv;
                float sample = Mathf.Sin(pPunch) * punchEnv * 0.7f + metallic + crack;
                data[i] = SoftClip(sample * 1.25f) * 0.90f;
            }

            return CreateClip("SFX_CritHit", data);
        }

        private static AudioClip BuildEnemyDeath()
        {
            int count = Mathf.RoundToInt(SampleRate * 0.105f);
            float[] data = new float[count];
            uint rng = 0xCAFEBABEu;
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = u < 0.28f
                    ? Mathf.Lerp(240f, 590f, u / 0.28f)
                    : Mathf.Lerp(590f, 130f, (u - 0.28f) / 0.72f);
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.18f;

                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 5.8f);
                float pop = Mathf.Sin(phase) * 0.78f + lp * 0.28f;
                data[i] = SoftClip(pop * env * 1.15f) * 0.85f;
            }

            return CreateClip("SFX_EnemyDeath", data);
        }

        private static AudioClip BuildXpChime(float pitchMult)
        {
            int count = Mathf.RoundToInt(SampleRate * 0.125f);
            float[] data = new float[count];
            float f1 = 1046.5f * pitchMult; // C6 base
            float f2 = f1 * 2.0f;
            float f3 = f1 * 2.997f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 5.2f);
                float shimmer = Mathf.Sin(TwoPi * f1 * t) * 0.62f
                    + Mathf.Sin(TwoPi * f2 * t) * 0.26f * Mathf.Exp(-u * 2.5f)
                    + Mathf.Sin(TwoPi * f3 * t) * 0.14f * Mathf.Exp(-u * 4.5f);
                data[i] = shimmer * env * 0.82f;
            }

            return CreateClip("SFX_XpPickup", data);
        }

        private static AudioClip BuildPowerupArpeggio()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5 E5 G5 C6
            float noteDur = 0.075f;
            float totalDur = 0.36f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * noteDur;
                float f = notes[n];
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;
                    float env = Mathf.Min(1f, t / 0.005f) * Mathf.Exp(-t * 10.5f);
                    float tone = Mathf.Sin(TwoPi * f * t) * 0.65f + TriangleWave(TwoPi * f * 2f * t) * 0.22f;
                    data[i] += tone * env * 0.55f;
                }
            }

            for (int i = 0; i < count; i++)
            {
                data[i] = SoftClip(data[i]) * 0.86f;
            }

            return CreateClip("SFX_PowerupPickup", data);
        }

        private static AudioClip BuildLuckyChestTriad()
        {
            float[] notes = { 659.25f, 830.61f, 987.77f, 1244.51f, 1318.51f }; // E5 G#5 B5 D#6 E6
            float totalDur = 0.48f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.055f;
                float f = notes[n];
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;
                    float env = Mathf.Min(1f, t / 0.006f) * Mathf.Exp(-t * 6.8f);
                    float bell = Mathf.Sin(TwoPi * f * t) * 0.6f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.28f * Mathf.Exp(-t * 5f)
                        + Mathf.Sin(TwoPi * f * 3f * t) * 0.12f * Mathf.Exp(-t * 9f);
                    data[i] += bell * env * 0.45f;
                }
            }

            for (int i = 0; i < count; i++)
            {
                data[i] = SoftClip(data[i]) * 0.88f;
            }

            return CreateClip("SFX_LuckyChest", data);
        }

        private static AudioClip BuildLevelUpFanfare()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5 E5 G5 C6
            float[] starts = { 0.00f, 0.07f, 0.14f, 0.21f };
            float totalDur = 0.62f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = starts[n];
                float f = notes[n];
                float decay = n == notes.Length - 1 ? 4.2f : 6.0f;

                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;

                    float env = Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-t * decay);
                    float brass = Mathf.Sin(TwoPi * f * t) * 0.55f
                        + TriangleWave(TwoPi * f * t) * 0.25f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.18f;
                    data[i] += brass * env * 0.42f;
                }
            }

            // Warm bass foundation C4 on final chord
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate - 0.20f;
                if (t > 0f)
                {
                    float env = Mathf.Min(1f, t / 0.015f) * Mathf.Exp(-t * 4.5f);
                    data[i] += Mathf.Sin(TwoPi * 261.63f * t) * env * 0.35f;
                }

                float fadeOut = i > count - 640 ? (float)(count - i) / 640f : 1f;
                data[i] = SoftClip(data[i] * 1.15f) * 0.88f * fadeOut;
            }

            return CreateClip("SFX_LevelUp", data);
        }

        private static AudioClip BuildEvoUnlockChord()
        {
            float totalDur = 0.75f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x51515151u;
            float subPhase = 0f;
            float lp = 0f;

            // Thunderous power chord: C3 (130.81), G3 (196.00), C4 (261.63), E5 (659.25), C6 (1046.5)
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;

                float subFreq = Mathf.Lerp(110f, 44f, Mathf.Pow(u, 0.35f));
                subPhase += TwoPi * subFreq / SampleRate;

                float attack = Mathf.Min(1f, t / 0.01f);
                float bodyEnv = attack * Mathf.Exp(-u * 2.8f);
                float shimmerEnv = Mathf.Min(1f, t / 0.05f) * Mathf.Exp(-u * 3.6f);

                float powerChord = SawWave(TwoPi * 130.81f * t) * 0.32f
                    + SawWave(TwoPi * 196.00f * t) * 0.28f
                    + SawWave(TwoPi * 261.63f * t) * 0.24f;
                float distChord = SoftClip(powerChord * 1.8f) * 0.45f;

                float highShimmer = (Mathf.Sin(TwoPi * 523.25f * t) * 0.25f
                    + Mathf.Sin(TwoPi * 659.25f * t) * 0.22f
                    + Mathf.Sin(TwoPi * 1046.50f * t) * 0.20f) * shimmerEnv;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.14f;
                float thunder = lp * Mathf.Exp(-u * 6.5f) * 0.45f;

                float fadeOut = i > count - 960 ? (float)(count - i) / 960f : 1f;
                float sample = (Mathf.Sin(subPhase) * 0.52f + distChord) * bodyEnv + highShimmer + thunder;
                data[i] = SoftClip(sample * 1.25f) * 0.90f * fadeOut;
            }

            return CreateClip("SFX_EvoUnlock", data);
        }

        private static AudioClip BuildShieldBreak()
        {
            float totalDur = 0.34f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x77771234u;
            float prev = 0f;
            float[] shards = { 2950f, 2240f, 1680f, 1180f, 790f };

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float n = NextNoise(ref rng);
                float hp = n - prev * 0.85f;
                prev = n;

                float glass = 0f;
                for (int s = 0; s < shards.Length; s++)
                {
                    float dt = t - s * 0.022f;
                    if (dt < 0f) continue;
                    float f = shards[s] * (1f - dt * 0.4f);
                    glass += Mathf.Sin(TwoPi * f * dt) * Mathf.Exp(-dt * 16f) * 0.28f;
                }

                float shatterNoise = hp * Mathf.Exp(-u * 7.5f) * 0.48f;
                float subDrop = Mathf.Sin(TwoPi * Mathf.Lerp(320f, 85f, u) * t) * Mathf.Exp(-u * 8f) * 0.35f;
                data[i] = SoftClip((glass + shatterNoise + subDrop) * 1.15f) * 0.86f;
            }

            return CreateClip("SFX_ShieldBreak", data);
        }

        private static AudioClip BuildCrateBreak()
        {
            float totalDur = 0.17f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x88442211u;
            float lp = 0f;
            float hpPrev = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.28f;
                float bp = lp - hpPrev * 0.55f;
                hpPrev = lp;

                // Double crunch envelope
                float env1 = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * 28f);
                float t2 = t - 0.042f;
                float env2 = t2 > 0f ? Mathf.Min(1f, t2 / 0.003f) * Mathf.Exp(-t2 * 24f) : 0f;

                float woodKnock = (Mathf.Sin(TwoPi * 190f * t) * 0.55f + Mathf.Sin(TwoPi * 325f * t) * 0.35f) * (env1 + env2 * 0.65f);
                float splinter = bp * (env1 * 0.8f + env2 * 0.95f);
                data[i] = SoftClip((woodKnock + splinter) * 1.25f) * 0.86f;
            }

            return CreateClip("SFX_CrateBreak", data);
        }

        private static AudioClip BuildBombExplosion()
        {
            float totalDur = 0.64f;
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

                float subFreq = Mathf.Lerp(135f, 28f, Mathf.Pow(u, 0.38f));
                subPhase += TwoPi * subFreq / SampleRate;

                float n = NextNoise(ref rng);
                float alpha = Mathf.Lerp(0.32f, 0.045f, u);
                lp1 += (n - lp1) * alpha;
                lp2 += (lp1 - lp2) * alpha;

                float attack = Mathf.Min(1f, t / 0.004f);
                float subEnv = attack * Mathf.Exp(-u * 3.4f);
                float roarEnv = attack * Mathf.Exp(-u * 2.9f);
                float fadeOut = i > count - 960 ? (float)(count - i) / 960f : 1f;

                float boom = Mathf.Sin(subPhase) * subEnv * 0.88f + lp2 * roarEnv * 1.15f;
                data[i] = SoftClip(boom * 1.45f) * 0.92f * fadeOut;
            }

            return CreateClip("SFX_BombExplosion", data);
        }

        private static AudioClip BuildBossAlert()
        {
            float totalDur = 0.72f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            float phase = 0f;
            float subPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float pulseU = (t % 0.36f) / 0.36f;
                float sweep = Mathf.Sin(pulseU * Mathf.PI);
                float freq = Mathf.Lerp(320f, 540f, sweep);

                phase += TwoPi * freq / SampleRate;
                subPhase += TwoPi * (freq * 0.5f) / SampleRate;

                float pulseEnv = Mathf.Min(1f, pulseU / 0.08f) * Mathf.Min(1f, (1f - pulseU) / 0.14f);
                float horn = SawWave(phase) * 0.45f + Mathf.Sin(phase) * 0.35f + Mathf.Sin(subPhase) * 0.35f;
                float fadeOut = i > count - 640 ? (float)(count - i) / 640f : 1f;
                data[i] = SoftClip(horn * pulseEnv * 1.1f) * 0.84f * fadeOut;
            }

            return CreateClip("SFX_BossAlert", data);
        }

        private static AudioClip BuildUiClick()
        {
            float totalDur = 0.045f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(820f, 440f, u);
                phase += TwoPi * freq / SampleRate;
                float env = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-u * 8.5f);
                data[i] = Mathf.Sin(phase) * env * 0.75f;
            }

            return CreateClip("SFX_UiClick", data);
        }

        private static AudioClip BuildGachaReveal()
        {
            float[] notes = { 783.99f, 880.00f, 987.77f, 1174.66f, 1567.98f }; // G5 A5 B5 D6 G6
            float totalDur = 0.68f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.068f;
                float f = notes[n];
                float decay = n == notes.Length - 1 ? 3.8f : 7.5f;

                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;

                    float env = Mathf.Min(1f, t / 0.006f) * Mathf.Exp(-t * decay);
                    float chime = Mathf.Sin(TwoPi * f * t) * 0.56f
                        + Mathf.Sin(TwoPi * f * 2f * t) * 0.25f * Mathf.Exp(-t * 4f)
                        + Mathf.Sin(TwoPi * f * 1.5f * t) * 0.12f * Mathf.Exp(-t * 7f);
                    data[i] += chime * env * 0.42f;
                }
            }

            for (int i = 0; i < count; i++)
            {
                float fadeOut = i > count - 960 ? (float)(count - i) / 960f : 1f;
                data[i] = SoftClip(data[i] * 1.1f) * 0.86f * fadeOut;
            }

            return CreateClip("SFX_GachaReveal", data);
        }

        private static AudioClip BuildPlayerHurt()
        {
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
                float freq = Mathf.Lerp(195f, 58f, Mathf.Pow(u, 0.55f));
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.22f;

                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 4.8f);
                float thud = (Mathf.Sin(phase) * 0.72f + SawWave(phase * 0.5f) * 0.28f + lp * 0.42f) * env;
                data[i] = SoftClip(thud * 1.45f) * 0.90f;
            }

            return CreateClip("SFX_PlayerHurt", data);
        }

        private static AudioClip BuildUiTabSwitch()
        {
            float totalDur = 0.055f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(540f, 980f, u);
                phase += TwoPi * freq / SampleRate;
                float env = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-u * 7.8f);
                data[i] = (Mathf.Sin(phase) * 0.72f + TriangleWave(phase * 1.5f) * 0.20f) * env * 0.74f;
            }

            return CreateClip("SFX_UiTabSwitch", data);
        }

        private static AudioClip BuildUiUpgrade()
        {
            float[] notes = { 587.33f, 880.00f, 1174.66f }; // D5 A5 D6
            float totalDur = 0.26f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.052f;
                float f = notes[n];
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / SampleRate - start;
                    if (t < 0f) continue;
                    float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 11.5f);
                    float chime = Mathf.Sin(TwoPi * f * t) * 0.65f + Mathf.Sin(TwoPi * f * 2f * t) * 0.24f;
                    data[i] += chime * env * 0.50f;
                }
            }

            for (int i = 0; i < count; i++)
            {
                data[i] = SoftClip(data[i]) * 0.84f;
            }

            return CreateClip("SFX_UiUpgrade", data);
        }

        private static AudioClip BuildWeaponBlade()
        {
            float totalDur = 0.088f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x31415926u;
            float phase = 0f;
            float prev = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(2250f, 620f, Mathf.Pow(u, 0.45f));
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                float hp = n - prev * 0.86f;
                prev = n;

                float env = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-u * 6.8f);
                float slice = Mathf.Sin(phase) * 0.46f + hp * 0.54f;
                data[i] = SoftClip(slice * env * 1.25f) * 0.82f;
            }

            return CreateClip("SFX_WeaponBlade", data);
        }

        private static AudioClip BuildWeaponZap()
        {
            float totalDur = 0.115f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0x77AA55CCu;
            float phase = 0f;
            float prev = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float jitter = ((i / 64) % 2 == 0) ? 1.18f : 0.86f;
                float freq = Mathf.Lerp(1750f, 290f, Mathf.Pow(u, 0.5f)) * jitter;
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                float crackle = n - prev * 0.78f;
                prev = n;

                float env = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-u * 5.8f);
                float zap = (SawWave(phase) * 0.48f + crackle * 0.56f) * env;
                data[i] = SoftClip(zap * 1.35f) * 0.84f;
            }

            return CreateClip("SFX_WeaponZap", data);
        }

        private static AudioClip BuildWeaponImpact()
        {
            float totalDur = 0.105f;
            int count = Mathf.RoundToInt(SampleRate * totalDur);
            float[] data = new float[count];
            uint rng = 0xA5A5F0F0u;
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                float freq = Mathf.Lerp(340f, 92f, Mathf.Pow(u, 0.42f));
                phase += TwoPi * freq / SampleRate;

                float n = NextNoise(ref rng);
                lp += (n - lp) * 0.20f;

                float env = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-u * 6.4f);
                float punch = (Mathf.Sin(phase) * 0.78f + TriangleWave(phase * 0.5f) * 0.25f + lp * 0.35f) * env;
                data[i] = SoftClip(punch * 1.30f) * 0.86f;
            }

            return CreateClip("SFX_WeaponImpact", data);
        }
    }
}
