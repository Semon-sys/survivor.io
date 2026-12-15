using System.Text;
using SurvivorIO.Core;
using SurvivorIO.Enemies;
using SurvivorIO.Meta.Core;
using SurvivorIO.Player;
using SurvivorIO.UI;
using SurvivorIO.Weapons;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SurvivorIO.Meta.Bridge
{
    /// <summary>
    /// Bridges persistent Meta progression into MainGame.unity and reports run outcomes back to MainMenu.unity.
    /// Executes at -50 so Awake() configures WeaponManager & WaveDirector before their Start() runs,
    /// and Start() applies PlayerController stat modifiers & UI return hooks after all Awake() calls complete.
    /// Completely standalone-safe: no-ops cleanly if MainGame.unity is launched directly without AppBootstrap.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class GameplayMetaBridge : MonoBehaviour
    {
        private const string MainMenuSceneName = "MainMenu";

        [Header("Scene References (Wired by Builder, Fallback in Awake)")]
        [SerializeField] private PlayerController playerController;
        [SerializeField] private WeaponManager weaponManager;
        [SerializeField] private WaveDirector waveDirector;
        [SerializeField] private FloatingJoystick floatingJoystick;
        [SerializeField] private EndScreenController endScreenController;
        [SerializeField] private GameSessionController gameSessionController;

        private bool _isMetaRun;
        private bool _subscribed;
        private bool _runRecorded;
        private float _runElapsedSeconds;
        private int _runKills;
        private PlayerMetaStats _metaStats;
        private PlayerStatModifiers _metaModifiers;
        private ActiveRunPayload _activeRun;

        public bool IsMetaRunActive => _isMetaRun;

        public void SetupReferences(
            PlayerController player,
            WeaponManager weapons,
            WaveDirector waves,
            FloatingJoystick joystick,
            EndScreenController endScreen,
            GameSessionController session)
        {
            playerController = player;
            weaponManager = weapons;
            waveDirector = waves;
            floatingJoystick = joystick;
            endScreenController = endScreen;
            gameSessionController = session;
        }

        private void Awake()
        {
            _isMetaRun = MetaServices.IsBootstrapped
                && MetaServices.ActiveRun != null
                && MetaServices.ActiveRun.launchedFromMeta;

            if (!_isMetaRun)
            {
                return;
            }

            _activeRun = MetaServices.ActiveRun;
            _metaStats = _activeRun.metaStats;

            // Mandatory Rule 4: Accurate normalized Meta Stat Scaling & Active Crit Roll.
            _metaModifiers = PlayerStatModifiers.Default;
            _metaModifiers.damageMultiplier = _metaStats.GameplayDamageMultiplier;
            _metaModifiers.maxHpBonus = _metaStats.GameplayMaxHpBonus;
            _metaModifiers.moveSpeedMultiplier = Mathf.Max(0.25f, 1f + _metaStats.moveSpeedPct);
            _metaModifiers.critChance = Mathf.Clamp01(_metaStats.critChance);

            ResolveSceneReferencesIfMissing();

            // Apply loadout & chapter scaling early so WeaponManager.Start() & WaveDirector.Start() use them.
            if (weaponManager != null)
            {
                weaponManager.ApplyMetaLoadout(_metaStats.startingWeaponId, in _metaModifiers);
            }

            if (waveDirector != null)
            {
                waveDirector.ApplyChapterScaling(_activeRun.enemyHpMultiplier, _activeRun.enemySpeedMultiplier);
            }
        }

        private void OnEnable()
        {
            if (!_isMetaRun || _subscribed)
            {
                return;
            }

            GameEvents.OnPlayerLevelUp += HandlePlayerLevelUp;
            GameEvents.OnKillCountChanged += HandleKillCountChanged;
            GameEvents.OnWaveTimeUpdated += HandleWaveTimeUpdated;
            GameEvents.OnPlayerDied += HandlePlayerDied;
            GameEvents.OnVictoryAchieved += HandleVictoryAchieved;
            _subscribed = true;
        }

        private void Start()
        {
            if (!_isMetaRun)
            {
                return;
            }

            // Runs at -50 Start(): AFTER all 0-order Awake() calls (PlayerController, GameSessionController, EndScreenController)
            // and BEFORE 0-order Start() calls (PlayerController, WeaponManager, WaveDirector).
            if (playerController != null)
            {
                playerController.ApplyStatModifiers(in _metaModifiers);
                playerController.Heal(99999f);
            }

            if (weaponManager != null)
            {
                weaponManager.ApplyMetaLoadout(_metaStats.startingWeaponId, in _metaModifiers);
            }

            ApplyMetaSettings();

            if (gameSessionController != null)
            {
                gameSessionController.SetQuitToMenuHook(HandleQuitToMenu);
            }
        }

        private void OnDisable()
        {
            UnsubscribeGameplayEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeGameplayEvents();
        }

        private void ResolveSceneReferencesIfMissing()
        {
            if (playerController == null)
            {
                playerController = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
            }

            if (weaponManager == null)
            {
                weaponManager = FindFirstObjectByType<WeaponManager>(FindObjectsInactive.Include);
            }

            if (waveDirector == null)
            {
                waveDirector = FindFirstObjectByType<WaveDirector>(FindObjectsInactive.Include);
            }

            if (floatingJoystick == null)
            {
                floatingJoystick = FindFirstObjectByType<FloatingJoystick>(FindObjectsInactive.Include);
            }

            if (endScreenController == null)
            {
                endScreenController = FindFirstObjectByType<EndScreenController>(FindObjectsInactive.Include);
            }

            if (gameSessionController == null)
            {
                gameSessionController = FindFirstObjectByType<GameSessionController>(FindObjectsInactive.Include);
            }
        }

        private void ApplyMetaSettings()
        {
            ISettingsAndCodesService settingsService = MetaServices.Settings;
            if (settingsService == null)
            {
                return;
            }

            settingsService.ApplyAudioSettings();

            if (floatingJoystick != null && settingsService.Settings != null)
            {
                floatingJoystick.SetVisualsEnabled(settingsService.Settings.showVirtualJoystick);
            }
        }

        private void HandlePlayerLevelUp(int newLevel)
        {
            if (_metaStats.healOnLevelUp > 0f && playerController != null && playerController.IsAlive)
            {
                playerController.Heal(_metaStats.healOnLevelUp);
            }
        }

        private void HandleKillCountChanged(int totalKills)
        {
            if (totalKills > _runKills)
            {
                _runKills = totalKills;
            }
        }

        private void HandleWaveTimeUpdated(float elapsedSeconds, float totalSeconds)
        {
            if (elapsedSeconds > _runElapsedSeconds)
            {
                _runElapsedSeconds = elapsedSeconds;
            }
        }

        private void HandlePlayerDied()
        {
            FinalizeRunForEndScreen(victory: false);
        }

        private void HandleVictoryAchieved()
        {
            FinalizeRunForEndScreen(victory: true);
        }

        private void FinalizeRunForEndScreen(bool victory)
        {
            if (!_isMetaRun || _runRecorded)
            {
                return;
            }

            _runRecorded = true;

            int chapterIdx = _activeRun != null ? _activeRun.chapterIndex : 1;
            RewardBundle rewards = MetaServices.Chapters != null
                ? MetaServices.Chapters.RecordRunResult(chapterIdx, _runElapsedSeconds, _runKills, victory)
                : null;

            string lootSummary = FormatConciseLootSummary(rewards);

            if (endScreenController != null)
            {
                endScreenController.SetMetaReturnHook(lootSummary, ReturnToMainMenu);
            }
        }

        private void HandleQuitToMenu()
        {
            if (_isMetaRun && !_runRecorded && (_runElapsedSeconds >= 5f || _runKills > 0))
            {
                _runRecorded = true;
                int chapterIdx = _activeRun != null ? _activeRun.chapterIndex : 1;
                MetaServices.Chapters?.RecordRunResult(chapterIdx, _runElapsedSeconds, _runKills, false);
            }

            ReturnToMainMenu();
        }

        private void ReturnToMainMenu()
        {
            // Mandatory Rule 3: Always restore Time.timeScale = 1f before loading MainMenu.
            Time.timeScale = 1f;

            if (MetaServices.ActiveRun != null)
            {
                MetaServices.ActiveRun.launchedFromMeta = false;
            }

            // Mandatory Rule 1: Clear ONLY gameplay events/services — NEVER MetaEvents!
            UnsubscribeGameplayEvents();
            GameEvents.ClearAllListeners();
            GameServices.Reset();

            SceneManager.LoadScene(MainMenuSceneName);
        }

        private void UnsubscribeGameplayEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            GameEvents.OnPlayerLevelUp -= HandlePlayerLevelUp;
            GameEvents.OnKillCountChanged -= HandleKillCountChanged;
            GameEvents.OnWaveTimeUpdated -= HandleWaveTimeUpdated;
            GameEvents.OnPlayerDied -= HandlePlayerDied;
            GameEvents.OnVictoryAchieved -= HandleVictoryAchieved;
            _subscribed = false;
        }

        private static string FormatConciseLootSummary(RewardBundle rewards)
        {
            if (rewards == null || rewards.IsEmpty)
            {
                return "Run Complete";
            }

            StringBuilder sb = new StringBuilder(128);
            int totalGold = 0;
            int totalGems = 0;
            int totalDesigns = 0;
            int totalKeys = 0;

            if (rewards.currencies != null)
            {
                for (int i = 0; i < rewards.currencies.Count; i++)
                {
                    CurrencyAmount c = rewards.currencies[i];
                    if (c.amount <= 0)
                    {
                        continue;
                    }

                    switch (c.currency)
                    {
                        case CurrencyType.Gold:
                            totalGold += c.amount;
                            break;
                        case CurrencyType.Gems:
                            totalGems += c.amount;
                            break;
                        case CurrencyType.ArmyKey:
                        case CurrencyType.EDFKey:
                        case CurrencyType.SGradeKey:
                            totalKeys += c.amount;
                            break;
                        case CurrencyType.DesignWeapon:
                        case CurrencyType.DesignNecklace:
                        case CurrencyType.DesignGloves:
                        case CurrencyType.DesignSuit:
                        case CurrencyType.DesignBelt:
                        case CurrencyType.DesignBoots:
                            totalDesigns += c.amount;
                            break;
                    }
                }
            }

            if (totalGold > 0) AppendToken(sb, "+" + totalGold.ToString("N0") + " Gold");
            if (rewards.accountXp > 0) AppendToken(sb, "+" + rewards.accountXp.ToString("N0") + " XP");
            if (totalGems > 0) AppendToken(sb, "+" + totalGems.ToString("N0") + " Gems");
            if (totalDesigns > 0) AppendToken(sb, "+" + totalDesigns + " Designs");
            if (totalKeys > 0) AppendToken(sb, "+" + totalKeys + " Keys");

            if (rewards.equipmentDrops != null && rewards.equipmentDrops.Count > 0)
            {
                AppendToken(sb, "+" + rewards.equipmentDrops.Count + " Gear");
            }

            return sb.Length > 0 ? sb.ToString() : "Run Complete";
        }

        private static void AppendToken(StringBuilder sb, string token)
        {
            if (sb.Length > 0)
            {
                sb.Append("  ");
            }
            sb.Append(token);
        }
    }
}
