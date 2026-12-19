using SurvivorIO.Juice;
using SurvivorIO.Meta.Battle;
using SurvivorIO.Meta.Core;
using SurvivorIO.Meta.Inventory;
using SurvivorIO.Meta.Misc;
using SurvivorIO.Meta.Services;
using SurvivorIO.Meta.Shop;
using SurvivorIO.Meta.Survivors;
using UnityEngine;

namespace SurvivorIO.Meta.Bridge
{
    /// <summary>
    /// Strict DontDestroyOnLoad singleton that owns and initializes all persistent meta services.
    /// Executes early (-100) so MetaServices is ready before any MainMenu UI view runs Awake/OnEnable.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class AppBootstrap : MonoBehaviour
    {
        public static AppBootstrap Instance { get; private set; }

        [SerializeField] private MetaGameDatabaseSO database;

        private bool _bootstrapped;

        public MetaGameDatabaseSO Database => database;
        public bool IsBootstrapped => _bootstrapped;

        public void SetupReferences(MetaGameDatabaseSO db)
        {
            database = db;
        }

        private void Awake()
        {
            // Mandatory Rule 2: Strict singleton check BEFORE touching any service or MetaServices.
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            BootstrapAllServices();
        }

        private void OnDestroy()
        {
            // Never wipe MetaEvents here; only clear our own singleton reference if we were the survivor.
            if (ReferenceEquals(Instance, this))
            {
                Instance = null;
            }
        }

        public void BootstrapAllServices()
        {
            if (_bootstrapped)
            {
                return;
            }

            // 1. Database
            if (database != null)
            {
                MetaServices.Database = database;
            }

            // 2. SaveManager (loads or seeds SaveData first)
            SaveManager saveManager = GetOrAdd<SaveManager>();
            saveManager.Initialize();

            // 3. StatAggregator & RedDotManager (ready before feature managers register providers)
            StatAggregator statAggregator = GetOrAdd<StatAggregator>();
            statAggregator.Initialize();

            RedDotManager redDotManager = GetOrAdd<RedDotManager>();
            redDotManager.Initialize();

            // 4. Time/Energy, Ads, IAP
            TimeAndEnergyService timeEnergy = GetOrAdd<TimeAndEnergyService>();
            timeEnergy.Initialize();

            MockAdService adService = GetOrAdd<MockAdService>();
            adService.Initialize();

            MockIAPService iapService = GetOrAdd<MockIAPService>();
            iapService.Initialize();

            // 5. Feature managers & future stubs
            EquipmentManager equipmentManager = GetOrAdd<EquipmentManager>();
            equipmentManager.Initialize();

            FutureSystemsStubs futureStubs = GetOrAdd<FutureSystemsStubs>();
            futureStubs.InitializeAll();

            SurvivorManager survivorManager = GetOrAdd<SurvivorManager>();
            survivorManager.Initialize();

            GetOrAdd<ProceduralAudioManager>();

            TalentSystem talentSystem = GetOrAdd<TalentSystem>();
            talentSystem.Initialize();

            PatrolSystem patrolSystem = GetOrAdd<PatrolSystem>();
            patrolSystem.Initialize();

            ChapterManager chapterManager = GetOrAdd<ChapterManager>();
            chapterManager.Initialize();

            MissionSystem missionSystem = GetOrAdd<MissionSystem>();
            missionSystem.Initialize();

            MailAndLoginSystem mailLoginSystem = GetOrAdd<MailAndLoginSystem>();
            mailLoginSystem.Initialize();

            SettingsAndCodesService settingsService = GetOrAdd<SettingsAndCodesService>();
            settingsService.Initialize();

            ChestGachaSystem chestGacha = GetOrAdd<ChestGachaSystem>();
            chestGacha.Initialize();

            DailyShopSystem dailyShop = GetOrAdd<DailyShopSystem>();
            dailyShop.Initialize();

            GemAndAdStore gemStore = GetOrAdd<GemAndAdStore>();
            gemStore.Initialize();

            // 6. Finalize generated daily offers, audio settings, aggregated stats, and red dots
            dailyShop.EnsureOffersGenerated();
            settingsService.ApplyAudioSettings();
            statAggregator.Recalculate();
            redDotManager.RefreshAll();

            _bootstrapped = true;
        }

        private T GetOrAdd<T>() where T : Component
        {
            T existing = GetComponent<T>();
            if (existing != null)
            {
                return existing;
            }

            return gameObject.AddComponent<T>();
        }
    }
}
