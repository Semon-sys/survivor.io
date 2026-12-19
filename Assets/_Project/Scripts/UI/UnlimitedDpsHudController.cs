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
        private readonly char[] _dpsBuffer = new char[64];
        private readonly char[] _scaleBuffer = new char[64];

        private int _bucketIndex;
        private float _bucketTimer;
        private float _uiRefreshTimer;

        private float _currentDps;
        private float _peakDps;
        private float _totalDamage;
        private bool _isUnlimitedActive;
        private bool _listenersWired;

        private long _lastDpsKey = long.MinValue;
        private long _lastPeakKey = long.MinValue;
        private long _lastTotalKey = long.MinValue;
        private int _lastScaleHundredths = int.MinValue;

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
            _lastDpsKey = long.MinValue;
            _lastPeakKey = long.MinValue;
            _lastTotalKey = long.MinValue;
            _lastScaleHundredths = int.MinValue;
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
                long dpsKey = QuantizeCompactKey(_currentDps);
                long peakKey = QuantizeCompactKey(_peakDps);
                long totalKey = QuantizeCompactKey(_totalDamage);

                if (dpsKey != _lastDpsKey || peakKey != _lastPeakKey || totalKey != _lastTotalKey)
                {
                    _lastDpsKey = dpsKey;
                    _lastPeakKey = peakKey;
                    _lastTotalKey = totalKey;

                    int pos = 0;
                    pos = WriteLiteral(_dpsBuffer, pos, "DPS ");
                    pos = WriteCompactValue(_dpsBuffer, pos, _currentDps);
                    pos = WriteLiteral(_dpsBuffer, pos, "  |  PEAK ");
                    pos = WriteCompactValue(_dpsBuffer, pos, _peakDps);
                    pos = WriteLiteral(_dpsBuffer, pos, "  |  TOTAL ");
                    pos = WriteCompactValue(_dpsBuffer, pos, _totalDamage);
                    dpsReadoutText.SetCharArray(_dpsBuffer, 0, pos);
                }
            }

            if (scaleReadoutText != null && waveDirector != null)
            {
                float scale = waveDirector.EffectivePowerHpScale;
                int hundredths = Mathf.Max(0, Mathf.RoundToInt(scale * 100f));
                if (hundredths != _lastScaleHundredths)
                {
                    _lastScaleHundredths = hundredths;

                    int pos = 0;
                    pos = WriteLiteral(_scaleBuffer, pos, "UNLIMITED SANDBOX  |  Enemy Scale x");
                    pos = WriteFixed2Decimals(_scaleBuffer, pos, hundredths);
                    scaleReadoutText.SetCharArray(_scaleBuffer, 0, pos);
                }
            }
        }

        private static long QuantizeCompactKey(float val)
        {
            if (val <= 0f)
            {
                return 0L;
            }

            if (val >= 1000000000f)
            {
                return 30000000000L + Mathf.RoundToInt(val / 100000000f);
            }

            if (val >= 1000000f)
            {
                return 20000000000L + Mathf.RoundToInt(val / 100000f);
            }

            if (val >= 1000f)
            {
                return 10000000000L + Mathf.RoundToInt(val / 100f);
            }

            return Mathf.RoundToInt(val);
        }

        private static int WriteCompactValue(char[] buffer, int startIndex, float val)
        {
            if (buffer == null || startIndex >= buffer.Length)
            {
                return startIndex;
            }

            if (val < 0f)
            {
                val = 0f;
            }

            if (val >= 1000000000f)
            {
                int tenths = Mathf.RoundToInt((val / 1000000000f) * 10f);
                return WriteTenthsWithSuffix(buffer, startIndex, tenths, 'B');
            }

            if (val >= 1000000f)
            {
                int tenths = Mathf.RoundToInt((val / 1000000f) * 10f);
                return WriteTenthsWithSuffix(buffer, startIndex, tenths, 'M');
            }

            if (val >= 1000f)
            {
                int tenths = Mathf.RoundToInt((val / 1000f) * 10f);
                return WriteTenthsWithSuffix(buffer, startIndex, tenths, 'K');
            }

            return FastCharFormatter.WriteInt(buffer, startIndex, Mathf.RoundToInt(val));
        }

        private static int WriteTenthsWithSuffix(char[] buffer, int pos, int tenths, char suffix)
        {
            int whole = tenths / 10;
            int frac = tenths - whole * 10;
            pos = FastCharFormatter.WriteInt(buffer, pos, whole);
            if (pos < buffer.Length)
            {
                buffer[pos++] = '.';
            }
            if (pos < buffer.Length)
            {
                buffer[pos++] = (char)('0' + frac);
            }
            if (pos < buffer.Length)
            {
                buffer[pos++] = suffix;
            }
            return pos;
        }

        private static int WriteFixed2Decimals(char[] buffer, int pos, int hundredths)
        {
            if (hundredths < 0)
            {
                hundredths = 0;
            }

            int whole = hundredths / 100;
            int rem = hundredths - whole * 100;
            int tens = rem / 10;
            int ones = rem - tens * 10;

            pos = FastCharFormatter.WriteInt(buffer, pos, whole);
            if (pos < buffer.Length)
            {
                buffer[pos++] = '.';
            }
            if (pos < buffer.Length)
            {
                buffer[pos++] = (char)('0' + tens);
            }
            if (pos < buffer.Length)
            {
                buffer[pos++] = (char)('0' + ones);
            }
            return pos;
        }

        private static int WriteLiteral(char[] buffer, int startIndex, string literal)
        {
            if (buffer == null || string.IsNullOrEmpty(literal))
            {
                return startIndex;
            }

            int pos = startIndex;
            int len = literal.Length;
            for (int i = 0; i < len && pos < buffer.Length; i++)
            {
                buffer[pos++] = literal[i];
            }
            return pos;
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
