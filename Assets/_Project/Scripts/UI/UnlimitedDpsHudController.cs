using SurvivorIO.Core;
using SurvivorIO.Enemies;
using SurvivorIO.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Live DPS Meter & Unlimited Build-Testing Sandbox Quick-Bar for MainGame.unity.
    /// Hidden automatically during standard Chapter runs and standalone launches unless Unlimited Mode is active.
    /// Uses a fixed 6-bucket rolling window (3 seconds) for smooth real-time DPS with minimal allocations.
    /// </summary>
    public sealed class UnlimitedDpsHudController : MonoBehaviour
    {
        private const int BucketCount = 6;
        private const float BucketSeconds = 0.5f;

        [Header("UI References")]
        [SerializeField] private GameObject sandboxRoot;
        [SerializeField] private TMP_Text dpsReadoutText;
        [SerializeField] private TMP_Text scaleReadoutText;
        [SerializeField] private Button levelUpNowButton;
        [SerializeField] private Button spawnBossButton;
        [SerializeField] private Button spawnSurgeButton;

        [Header("Scene Reference")]
        [SerializeField] private WaveDirector waveDirector;

        private readonly float[] _damageBuckets = new float[BucketCount];
        private int _bucketIndex;
        private float _bucketTimer;
        private float _uiRefreshTimer;

        private float _currentDps;
        private float _peakDps;
        private float _totalDamage;
        private bool _isUnlimitedActive;
        private bool _listenersWired;

        public float CurrentDps => _currentDps;
        public float PeakDps => _peakDps;
        public float TotalDamage => _totalDamage;
        public bool IsSandboxVisible => sandboxRoot != null && sandboxRoot.activeSelf;

        private void Awake()
        {
            if (sandboxRoot != null)
            {
                sandboxRoot.SetActive(false);
            }
            WireButtons();
        }

        private void OnEnable()
        {
            GameEvents.OnDamageDealtToEnemy += HandleDamageDealt;
            GameEvents.OnUnlimitedModeActivated += HandleUnlimitedActivated;
            WireButtons();
        }

        private void OnDisable()
        {
            GameEvents.OnDamageDealtToEnemy -= HandleDamageDealt;
            GameEvents.OnUnlimitedModeActivated -= HandleUnlimitedActivated;
        }

        private void OnDestroy()
        {
            GameEvents.OnDamageDealtToEnemy -= HandleDamageDealt;
            GameEvents.OnUnlimitedModeActivated -= HandleUnlimitedActivated;
            UnwireButtons();
        }

        private void Start()
        {
            if (waveDirector == null)
            {
                waveDirector = FindFirstObjectByType<WaveDirector>();
            }

            if (waveDirector != null && waveDirector.IsUnlimitedMode)
            {
                ActivateSandboxUI();
            }
        }

        public void SetupReferences(
            GameObject root,
            TMP_Text dpsLabel,
            TMP_Text scaleLabel,
            Button lvBtn,
            Button bossBtn,
            Button surgeBtn,
            WaveDirector director = null)
        {
            UnwireButtons();
            sandboxRoot = root;
            dpsReadoutText = dpsLabel;
            scaleReadoutText = scaleLabel;
            levelUpNowButton = lvBtn;
            spawnBossButton = bossBtn;
            spawnSurgeButton = surgeBtn;
            waveDirector = director;

            if (sandboxRoot != null)
            {
                sandboxRoot.SetActive(false);
            }
            if (Application.isPlaying)
            {
                WireButtons();
            }
        }

        public void TriggerInstantLevelUp()
        {
            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive)
            {
                return;
            }

            int needed = PlayerController.ComputeXpToNext(player.CurrentLevel);
            player.AddExperience(needed);
        }

        public void TriggerSpawnBoss()
        {
            if (waveDirector == null)
            {
                waveDirector = FindFirstObjectByType<WaveDirector>();
            }
            waveDirector?.SpawnSandboxMiniBoss();
        }

        public void TriggerSpawnSurge()
        {
            if (waveDirector == null)
            {
                waveDirector = FindFirstObjectByType<WaveDirector>();
            }
            waveDirector?.SpawnSandboxMixedSurge();
        }

        private void HandleUnlimitedActivated()
        {
            ActivateSandboxUI();
        }

        private void ActivateSandboxUI()
        {
            _isUnlimitedActive = true;
            if (sandboxRoot != null)
            {
                sandboxRoot.SetActive(true);
            }
            RefreshTexts();
        }

        private void HandleDamageDealt(float damage, bool isCrit)
        {
            if (damage <= 0f)
            {
                return;
            }

            _damageBuckets[_bucketIndex] += damage;
            _totalDamage += damage;
        }

        private void Update()
        {
            if (Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            _bucketTimer += dt;
            if (_bucketTimer >= BucketSeconds)
            {
                _bucketTimer -= BucketSeconds;
                _bucketIndex = (_bucketIndex + 1) % BucketCount;
                _damageBuckets[_bucketIndex] = 0f;
            }

            _uiRefreshTimer += dt;
            if (_uiRefreshTimer >= 0.25f)
            {
                _uiRefreshTimer = 0f;
                float sum = 0f;
                for (int i = 0; i < BucketCount; i++)
                {
                    sum += _damageBuckets[i];
                }

                _currentDps = sum / (BucketCount * BucketSeconds);
                if (_currentDps > _peakDps)
                {
                    _peakDps = _currentDps;
                }

                GameEvents.RaiseDpsUpdated(_currentDps, _peakDps, _totalDamage);

                if (_isUnlimitedActive)
                {
                    RefreshTexts();
                }
            }
        }

        private void RefreshTexts()
        {
            if (dpsReadoutText != null)
            {
                dpsReadoutText.text = string.Format(
                    "DPS {0}  |  PEAK {1}  |  TOTAL {2}",
                    FormatCompact(_currentDps),
                    FormatCompact(_peakDps),
                    FormatCompact(_totalDamage));
            }

            if (scaleReadoutText != null && waveDirector != null)
            {
                scaleReadoutText.text = string.Format(
                    "UNLIMITED SANDBOX  |  Enemy Scale x{0:0.00}",
                    waveDirector.EffectivePowerHpScale);
            }
        }

        private static string FormatCompact(float val)
        {
            if (val >= 1000000f)
            {
                return (val / 1000000f).ToString("0.0") + "M";
            }
            if (val >= 1000f)
            {
                return (val / 1000f).ToString("0.0") + "K";
            }
            return Mathf.RoundToInt(val).ToString();
        }

        private void WireButtons()
        {
            if (_listenersWired)
            {
                return;
            }

            if (levelUpNowButton != null) levelUpNowButton.onClick.AddListener(TriggerInstantLevelUp);
            if (spawnBossButton != null) spawnBossButton.onClick.AddListener(TriggerSpawnBoss);
            if (spawnSurgeButton != null) spawnSurgeButton.onClick.AddListener(TriggerSpawnSurge);
            _listenersWired = true;
        }

        private void UnwireButtons()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (levelUpNowButton != null) levelUpNowButton.onClick.RemoveListener(TriggerInstantLevelUp);
            if (spawnBossButton != null) spawnBossButton.onClick.RemoveListener(TriggerSpawnBoss);
            if (spawnSurgeButton != null) spawnSurgeButton.onClick.RemoveListener(TriggerSpawnSurge);
            _listenersWired = false;
        }
    }
}
