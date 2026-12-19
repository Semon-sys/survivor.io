using System.Collections.Generic;
using System.Text;
using SurvivorIO.Core;
using SurvivorIO.Enemies;
using SurvivorIO.Juice;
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

        [Header("Expansion References")]
        [SerializeField] private GameObject petProjectilePrefab;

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

        public void SetupExpansionReferences(GameObject petProjPrefab)
        {
            petProjectilePrefab = petProjPrefab;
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
            _metaModifiers.critDamageMultiplier = 2.0f + Mathf.Max(0f, _metaStats.critDamageBonus);
            _metaModifiers.techBonuses = BuildTechBonuses(_metaStats.skillModifiers);

            ResolveSceneReferencesIfMissing();

            // Apply loadout & chapter scaling early so WeaponManager.Start() & WaveDirector.Start() use them.
            if (weaponManager != null)
            {
                weaponManager.ApplyMetaLoadout(_metaStats.startingWeaponId, in _metaModifiers);
            }

            if (waveDirector != null)
            {
                waveDirector.ApplyChapterScaling(_activeRun.enemyHpMultiplier, _activeRun.enemySpeedMultiplier);
                float powerScore = _activeRun.playerPowerScore > 0f
                    ? _activeRun.playerPowerScore
                    : (_metaStats.TotalAtk + _metaStats.TotalHp * 0.35f);
                waveDirector.ApplyPowerScaling(powerScore);
                if (_activeRun.isUnlimitedMode)
                {
                    waveDirector.EnableUnlimitedMode();
                }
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
                ConfigureSurvivorAndPet();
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

            int bonusGold = GameServices.CombatWorld != null ? GameServices.CombatWorld.RunBonusGold : 0;
            if (bonusGold > 0)
            {
                MetaServices.Save?.AddCurrency(CurrencyType.Gold, bonusGold);
                if (rewards == null)
                {
                    rewards = new RewardBundle { sourceTitle = "Run Rewards" };
                }
                rewards.AddCurrency(CurrencyType.Gold, bonusGold);
            }

            string lootSummary = FormatConciseLootSummary(rewards);

            if (endScreenController != null)
            {
                endScreenController.SetMetaReturnHook(lootSummary, ReturnToMainMenu);
            }
        }

        private void HandleQuitToMenu()
        {
            int bonusGold = GameServices.CombatWorld != null ? GameServices.CombatWorld.RunBonusGold : 0;
            if (_isMetaRun && !_runRecorded && (_runElapsedSeconds >= 5f || _runKills > 0 || bonusGold > 0))
            {
                _runRecorded = true;
                int chapterIdx = _activeRun != null ? _activeRun.chapterIndex : 1;
                RewardBundle rewards = MetaServices.Chapters?.RecordRunResult(chapterIdx, _runElapsedSeconds, _runKills, false);
                if (bonusGold > 0)
                {
                    MetaServices.Save?.AddCurrency(CurrencyType.Gold, bonusGold);
                    rewards?.AddCurrency(CurrencyType.Gold, bonusGold);
                }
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

        private void ConfigureSurvivorAndPet()
        {
            if (playerController == null || _activeRun == null)
            {
                return;
            }

            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null)
            {
                return;
            }

            SurvivorDefinitionSO survivorDef = db.FindSurvivor(_activeRun.selectedSurvivorId);
            if (survivorDef != null)
            {
                if (survivorDef.worldSprite != null)
                {
                    playerController.SetHeroSprite(survivorDef.worldSprite);
                }

                SurvivorInnateSkillController innate = playerController.GetComponent<SurvivorInnateSkillController>();
                if (innate == null)
                {
                    innate = playerController.gameObject.AddComponent<SurvivorInnateSkillController>();
                }
                innate.Configure(survivorDef, petProjectilePrefab);
            }

            if (!string.IsNullOrEmpty(_activeRun.equippedPetId))
            {
                PetDefinitionSO petDef = db.FindPet(_activeRun.equippedPetId);
                if (petDef != null)
                {
                    Vector3 spawnPos = playerController.transform.position + new Vector3(-1.2f, 0.85f, 0f);
                    GameObject petGo = new GameObject("CompanionPet");
                    petGo.transform.position = spawnPos;

                    SpriteRenderer petSr = petGo.AddComponent<SpriteRenderer>();
                    petSr.sortingOrder = 19;

                    PetCompanionController petCtrl = petGo.AddComponent<PetCompanionController>();
                    petCtrl.SetupReferences(petSr, petProjectilePrefab);
                    petCtrl.Configure(
                        petDef,
                        _activeRun.equippedPetRarity,
                        _activeRun.equippedPetLevel,
                        _activeRun.equippedPetStars,
                        petProjectilePrefab);
                    petSr.sortingOrder = 19;
                }
            }
        }

        private static WeaponTechBonuses BuildTechBonuses(List<MetaSkillModifier> skillModifiers)
        {
            WeaponTechBonuses bonuses = default;
            if (skillModifiers == null || skillModifiers.Count == 0)
            {
                return bonuses;
            }

            for (int i = 0; i < skillModifiers.Count; i++)
            {
                MetaSkillModifier mod = skillModifiers[i];
                string key = !string.IsNullOrEmpty(mod.modifierKey) ? mod.modifierKey : mod.sourceId;
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }

                float mag = Mathf.Max(0f, mod.magnitude);
                switch (key)
                {
                    case "tech_kunai":
                        bonuses.extraKunaiPierce = Mathf.Max(bonuses.extraKunaiPierce, Mathf.Max(1, Mathf.RoundToInt(1f + mag)));
                        bonuses.kunaiSpeedBonus = Mathf.Max(bonuses.kunaiSpeedBonus, mag);
                        break;
                    case "tech_lightning":
                        bonuses.extraLightningBolts = Mathf.Max(bonuses.extraLightningBolts, Mathf.Max(1, Mathf.RoundToInt(1f + mag * 2f)));
                        bonuses.lightningAreaBonus = Mathf.Max(bonuses.lightningAreaBonus, mag);
                        break;
                    case "tech_soccer":
                        bonuses.soccerDamageBonus = Mathf.Max(bonuses.soccerDamageBonus, mag);
                        bonuses.soccerDurationBonus = Mathf.Max(bonuses.soccerDurationBonus, 1.5f * (1f + mag));
                        break;
                    case "tech_guardian":
                        bonuses.guardianSpinBonus = Mathf.Max(bonuses.guardianSpinBonus, mag * 1.5f);
                        bonuses.guardianKnockbackBonus = Mathf.Max(bonuses.guardianKnockbackBonus, mag * 1.5f);
                        break;
                    case "tech_forcefield":
                        bonuses.forcefieldRadiusBonus = Mathf.Max(bonuses.forcefieldRadiusBonus, mag);
                        bonuses.forcefieldExtraSlow = Mathf.Max(bonuses.forcefieldExtraSlow, Mathf.Min(0.25f, mag * 0.5f));
                        break;
                    case "tech_molotov_brick":
                        bonuses.fireAndBrickDamageBonus = Mathf.Max(bonuses.fireAndBrickDamageBonus, mag);
                        bonuses.fireAndBrickAreaBonus = Mathf.Max(bonuses.fireAndBrickAreaBonus, mag);
                        break;
                }
            }

            return bonuses;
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
                        case CurrencyType.PetKey:
                        case CurrencyType.TechKey:
                        case CurrencyType.SurvivorTicket:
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
