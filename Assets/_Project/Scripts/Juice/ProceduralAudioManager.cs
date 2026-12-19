using System;
using SurvivorIO.Core;
using SurvivorIO.Meta.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SurvivorIO.Juice
{
    /// <summary>
    /// Strict singleton procedural synthesizer for all combat/meta SFX and looping dark-synthwave BGM.
    /// Generates all PCM AudioClips in Awake() via AudioClip.Create with zero external audio assets.
    /// Works both when attached to DontDestroyOnLoad AppBootstrap and standalone inside MainGame.unity.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public sealed class ProceduralAudioManager : MonoBehaviour
    {
        public static ProceduralAudioManager Instance { get; private set; }

        private const int SampleRate = 32000;
        private const int SfxCount = 15;
        private const int XpStreakSteps = 14;
        private const float XpStreakWindowSeconds = 0.48f;
        private const float SfxThrottleSeconds = 0.045f;
        private const float HapticThrottleSeconds = 0.08f;
        private const float DefaultStandaloneBgmVolume = 0.55f;
        private const float DefaultStandaloneSfxVolume = 0.80f;
        private const float BgmComfortScale = 0.42f;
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

        [Header("Audio Sources (Optional, Auto-Created If Null)")]
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource sfxSource;

        private readonly AudioClip[] _sfxClips = new AudioClip[SfxCount];
        private readonly AudioClip[] _xpStreakClips = new AudioClip[XpStreakSteps];
        private readonly float[] _lastSfxTimes = new float[SfxCount];
        private AudioClip _bgmClip;

        private float _bgmVolume = DefaultStandaloneBgmVolume;
        private float _sfxVolume = DefaultStandaloneSfxVolume;
        private bool _hapticsEnabled = true;
        private bool _bgmEnabled = true;

        private int _xpStreakIndex;
        private float _lastXpTime = -10f;
        private float _lastHapticTime = -10f;

        private bool _isSingletonOwner;
        private bool _metaSubscribed;
        private bool _gameSubscribed;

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

            EnsureAudioSources();
            SynthesizeAllAudioClips();
            SyncSettings();
            StartBgmIfReady();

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
            _isSingletonOwner = false;
        }

        public void PlaySfx(CombatSfxId id)
        {
            PlaySfx(id, 1f);
        }

        public void PlaySfx(CombatSfxId id, float volumeScale)
        {
            if (!_isSingletonOwner || sfxSource == null || _sfxVolume <= 0.001f)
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
            sfxSource.PlayOneShot(clip, gain);
        }

        public void TriggerHaptic()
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
            Handheld.Vibrate();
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
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // GameplayMetaBridge.ReturnToMainMenu() clears GameEvents; re-attach cleanly on scene load.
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
                TriggerHaptic();
            }
        }

        private void HandlePlayerLevelUp(int newLevel)
        {
            PlaySfx(CombatSfxId.LevelUp);
            TriggerHaptic();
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
            _gameSubscribed = false;
        }

        private void EnsureAudioSources()
        {
            if (bgmSource == null || sfxSource == null)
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

            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.pitch = 1f;
            sfxSource.priority = 128;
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

        private void SynthesizeAllAudioClips()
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

            for (int i = 0; i < XpStreakSteps; i++)
            {
                float t = XpStreakSteps > 1 ? (float)i / (XpStreakSteps - 1) : 0f;
                float pitchMult = Mathf.Lerp(1.0f, 1.65f, t);
                _xpStreakClips[i] = i == 0
                    ? _sfxClips[(int)CombatSfxId.XpPickup]
                    : BuildXpChime(pitchMult);
            }

            _bgmClip = BuildDarkSynthwaveBgm();
        }

        private void ReleaseSynthesizedClips()
        {
            for (int i = 0; i < _sfxClips.Length; i++)
            {
                if (_sfxClips[i] != null)
                {
                    Destroy(_sfxClips[i]);
                    _sfxClips[i] = null;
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

        private static AudioClip BuildDarkSynthwaveBgm()
        {
            // Seamless 8.0s loop at 120 BPM (4 bars, 16 quarter beats, 64 sixteenth steps)
            const float loopDuration = 8.0f;
            int count = Mathf.RoundToInt(SampleRate * loopDuration);
            float[] data = new float[count];

            // Bar progression: Am (A1) -> F (F1) -> C (C2) -> G (G1)
            float[] bassRoots = { 55.0f, 43.65f, 65.41f, 49.0f };
            float[] arpScale = { 220.0f, 261.63f, 329.63f, 392.0f, 440.0f, 329.63f, 261.63f, 329.63f };

            uint rng = 0x42474D01u;
            float bassLp = 0f;
            float hatPrev = 0f;

            const float beatDur = 0.5f;     // 120 BPM
            const float step16Dur = 0.125f; // 16th note

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                int bar = Mathf.Min(3, (int)(t * 0.5f)); // 2.0s per bar
                float root = bassRoots[bar];

                // 1. Driving dark-synthwave 16th-note rolling bass
                float stepTime = t % step16Dur;
                int stepIdx = (int)(t / step16Dur);
                float bassEnv = Mathf.Min(1f, stepTime / 0.008f) * Mathf.Exp(-stepTime * 12f);
                float octaveLift = (stepIdx % 4 == 2) ? 2.0f : 1.0f;
                float bassRaw = SawWave(TwoPi * root * octaveLift * t) * 0.55f
                    + Mathf.Sin(TwoPi * root * t) * 0.65f;
                bassLp += (bassRaw - bassLp) * 0.16f;
                float bass = bassLp * bassEnv * 0.34f;

                // 2. Subtle warm dark pad drone (locked to integer-like smooth frequencies)
                float padPulse = 0.72f + 0.28f * Mathf.Sin(TwoPi * 0.25f * t);
                float pad = (Mathf.Sin(TwoPi * 110.0f * t) * 0.40f
                    + Mathf.Sin(TwoPi * 165.0f * t) * 0.28f
                    + Mathf.Sin(TwoPi * 261.5f * t) * 0.16f) * padPulse * 0.14f;

                // 3. Soft muted quarter-note kick pulse
                float beatTime = t % beatDur;
                float kickFreq = Mathf.Lerp(95f, 38f, Mathf.Min(1f, beatTime * 11f));
                float kickEnv = Mathf.Min(1f, beatTime / 0.003f) * Mathf.Exp(-beatTime * 14f);
                float kick = Mathf.Sin(TwoPi * kickFreq * beatTime) * kickEnv * 0.26f;

                // 4. Crisp subtle off-beat synth hat
                float offBeatTime = (t + beatDur * 0.5f) % beatDur;
                float n = NextNoise(ref rng);
                float hp = n - hatPrev * 0.85f;
                hatPrev = n;
                float hat = hp * Mathf.Exp(-offBeatTime * 55f) * 0.045f;

                // 5. Gentle atmospheric 8th-note arpeggio
                int arpIdx = ((int)(t / 0.25f)) % arpScale.Length;
                float arpTime = t % 0.25f;
                float arpFreq = arpScale[arpIdx] * (bar == 1 ? 0.8909f : (bar == 3 ? 0.9438f : 1f));
                float arpEnv = Mathf.Min(1f, arpTime / 0.01f) * Mathf.Exp(-arpTime * 9.5f);
                float arp = (Mathf.Sin(TwoPi * arpFreq * t) * 0.65f + TriangleWave(TwoPi * arpFreq * t) * 0.25f) * arpEnv * 0.11f;

                data[i] = SoftClip((bass + pad + kick + hat + arp) * 1.15f) * 0.58f;
            }

            // Tiny crossfade at seam (last 256 samples blended into start) to guarantee zero click on loop wrap.
            const int seamSamples = 256;
            for (int i = 0; i < seamSamples; i++)
            {
                float alpha = (float)i / seamSamples;
                int tailIdx = count - seamSamples + i;
                data[tailIdx] = Mathf.Lerp(data[tailIdx], data[i], alpha);
            }

            return CreateClip("BGM_DarkSynthwavePulse", data);
        }
    }
}
