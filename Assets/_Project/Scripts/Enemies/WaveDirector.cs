using SurvivorIO.Core;
using SurvivorIO.Pooling;
using SurvivorIO.World;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    public class WaveDirector : MonoBehaviour
    {
        private const string BossApproachingText = "BOSS APPROACHING!";
        private const int ChapterLevelScalingCap = 30;
        private const float OffscreenRecycleInterval = 0.5f;

        private static readonly Color[] BiomeTints =
        {
            new Color(1.00f, 1.00f, 1.00f, 1f), // 0: Urban Asphalt
            new Color(0.76f, 0.96f, 0.84f, 1f), // 1: Neon Sewer
            new Color(1.00f, 0.90f, 0.72f, 1f), // 2: Wasteland Sand
            new Color(0.78f, 0.90f, 1.00f, 1f), // 3: Bio-Lab Grid
            new Color(0.84f, 0.95f, 1.00f, 1f), // 4: Frozen Highway
            new Color(0.95f, 0.80f, 0.86f, 1f)  // 5: Citadel Floor
        };

        [Header("Configuration & References")]
        [SerializeField] private WaveConfigSO waveConfig;
        [SerializeField] private PoolManager poolManager;
        [SerializeField] private Camera gameplayCamera;
        [SerializeField] private GameObject bossArenaVisualRoot;
        [SerializeField] private InfiniteMapRecycler mapRecycler;

        [Header("Optional Arena Wall Segments (Top, Bottom, Left, Right)")]
        [SerializeField] private Transform arenaWallTop;
        [SerializeField] private Transform arenaWallBottom;
        [SerializeField] private Transform arenaWallLeft;
        [SerializeField] private Transform arenaWallRight;
        [SerializeField] private float arenaWallThickness = 0.5f;

        [Header("Supply Crate Spawning")]
        [SerializeField] private float supplyCrateSpawnInterval = 18f;
        [SerializeField] private int maxActiveSupplyCrates = 5;

        [Header("Unlimited / Sandbox Mode Roster")]
        [SerializeField] private EnemyDataSO[] unlimitedRoster;
        [SerializeField] private EnemyDataSO[] unlimitedMiniBosses;
        [SerializeField] private EnemyDataSO[] unlimitedBosses;

        [Header("Distinct Chapter Boss Rotation (Optional)")]
        [SerializeField] private EnemyDataSO[] bossRotation;

        private bool[] surgeTriggered;
        private bool[] bossTriggered;

        private float elapsedTime;
        private float spawnTimer;
        private float supplyCrateTimer;
        private float offscreenRecycleTimer;
        private Vector2 lastTrackedPlayerPos;
        private Vector2 smoothedMoveDir = Vector2.up;
        private bool hasTrackedPlayerPos;
        private int lastReportedSecond = -1;
        private int activeBossCount;
        private bool activeBossIsFinal;
        private bool hasAnyFinalBossConfigured;
        private bool victoryTriggered;
        private bool isInitialized;
        private bool hasStarted;
        private bool pendingUnlimitedAnnouncement;
        private float chapterHpMultiplier = 1f;
        private float chapterSpeedMultiplier = 1f;
        private float metaPowerHpMultiplier = 1f;
        private float metaPowerDamageMultiplier = 1f;
        private float trialHpMultiplier = 1f;
        private float trialSpeedMultiplier = 1f;
        private float trialDamageMultiplier = 1f;
        private int activeTrialMutatorId;
        private bool doubleBossMutator;
        private bool isEndersEchoMode;
        private float endersEchoDuration = 180f;
        private float endersEchoBossRespawnTimer;
        private int endersEchoBossIndex;
        private bool isUnlimitedMode;
        private float unlimitedMiniBossTimer = 45f;
        private float unlimitedBossTimer = 90f;

        public float ElapsedTime => elapsedTime;
        public float TotalDuration => isEndersEchoMode
            ? endersEchoDuration
            : (waveConfig != null && waveConfig.totalDurationSeconds > 0f ? waveConfig.totalDurationSeconds : 900f);
        public bool IsBossActive => activeBossCount > 0;
        public bool IsUnlimitedMode => isUnlimitedMode;
        public bool IsEndersEchoMode => isEndersEchoMode;
        public int ActiveTrialMutatorId => activeTrialMutatorId;
        public float EffectivePowerHpScale => chapterHpMultiplier * metaPowerHpMultiplier * trialHpMultiplier * ComputeLiveLevelHpMultiplier();
        public float EffectivePowerDamageScale => metaPowerDamageMultiplier * trialDamageMultiplier * ComputeLiveLevelDamageMultiplier();

        private void Awake()
        {
            if (gameplayCamera == null)
            {
                gameplayCamera = Camera.main;
            }

            if (bossArenaVisualRoot != null)
            {
                bossArenaVisualRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            GameEvents.OnBossDefeated += HandleBossDefeated;
        }

        private void OnDisable()
        {
            GameEvents.OnBossDefeated -= HandleBossDefeated;
        }

        private void Start()
        {
            hasStarted = true;
            EnsureInitialized();

            if (pendingUnlimitedAnnouncement)
            {
                pendingUnlimitedAnnouncement = false;
                GameEvents.RaiseUnlimitedModeActivated();
                GameEvents.RaiseWaveAnnouncement("UNLIMITED BUILD & DPS SANDBOX!");
            }
        }

        public void SetupReferences(
            WaveConfigSO config,
            PoolManager pool,
            Camera cam,
            GameObject arenaVisualRoot)
        {
            waveConfig = config;
            poolManager = pool;
            gameplayCamera = cam;
            bossArenaVisualRoot = arenaVisualRoot;

            if (bossArenaVisualRoot != null)
            {
                bossArenaVisualRoot.SetActive(false);
            }
        }

        public void SetupArenaWalls(Transform top, Transform bottom, Transform left, Transform right)
        {
            arenaWallTop = top;
            arenaWallBottom = bottom;
            arenaWallLeft = left;
            arenaWallRight = right;
        }

        /// <summary>
        /// Non-invasive Meta chapter difficulty scaling (defaults to 1f when launched standalone).
        /// </summary>
        public void ApplyChapterScaling(float hpMultiplier, float speedMultiplier)
        {
            chapterHpMultiplier = Mathf.Max(0.25f, hpMultiplier);
            chapterSpeedMultiplier = Mathf.Max(0.25f, speedMultiplier);
        }

        public void SetupUnlimitedRoster(EnemyDataSO[] roster, EnemyDataSO[] miniBosses, EnemyDataSO[] bosses)
        {
            unlimitedRoster = roster;
            unlimitedMiniBosses = miniBosses;
            unlimitedBosses = bosses;
        }

        public void SetupBossRotation(EnemyDataSO[] bosses)
        {
            bossRotation = bosses;
        }

        public void ApplyBiomeTint(Color tint)
        {
            if (mapRecycler == null)
            {
                mapRecycler = FindFirstObjectByType<InfiniteMapRecycler>();
            }

            if (mapRecycler != null)
            {
                mapRecycler.ApplyBiomeTint(tint);
            }
        }

        public void ApplyBiomeIndex(int biomeIndex)
        {
            int clamped = Mathf.Abs(biomeIndex) % BiomeTints.Length;
            ApplyBiomeTint(BiomeTints[clamped]);
        }

        /// <summary>
        /// Configures Daily Mega Challenge / Trial mutators:
        /// 1 = Turbo Horde (1.5x enemy speed),
        /// 2 = Glass Cannon (1.5x enemy damage, 0.85x enemy HP),
        /// 3 = Double Boss Rush (spawns 2 bosses per boss event),
        /// 4 = Ender's Echo (3-minute Boss DPS Rush).
        /// </summary>
        public void ApplyTrialMutator(int mutatorId)
        {
            activeTrialMutatorId = mutatorId;
            trialHpMultiplier = 1f;
            trialSpeedMultiplier = 1f;
            trialDamageMultiplier = 1f;
            doubleBossMutator = false;

            switch (mutatorId)
            {
                case 1:
                    trialSpeedMultiplier = 1.5f;
                    break;
                case 2:
                    trialDamageMultiplier = 1.5f;
                    trialHpMultiplier = 0.85f;
                    break;
                case 3:
                    doubleBossMutator = true;
                    break;
                case 4:
                    EnableEndersEchoMode(180f);
                    break;
            }
        }

        public void EnableEndersEchoMode(float durationSeconds = 180f)
        {
            isEndersEchoMode = true;
            endersEchoDuration = Mathf.Max(30f, durationSeconds);
            endersEchoBossRespawnTimer = 2.0f;
            endersEchoBossIndex = 0;
        }

        /// <summary>
        /// Dynamically scales enemy HP and Damage from Player Meta Power Score (TotalAtk + TotalHp * 0.35f).
        /// Uses a sublinear curve so upgrades always feel stronger while keeping late-game builds challenged.
        /// </summary>
        public void ApplyPowerScaling(float playerPowerScore)
        {
            float excess = Mathf.Max(0f, playerPowerScore - 135f);
            metaPowerHpMultiplier = 1f + Mathf.Pow(excess / 140f, 0.78f) * 0.45f;
            metaPowerDamageMultiplier = 1f + Mathf.Pow(excess / 180f, 0.72f) * 0.28f;
        }

        public void EnableUnlimitedMode()
        {
            isUnlimitedMode = true;
            unlimitedMiniBossTimer = 35f;
            unlimitedBossTimer = 85f;

            if (hasStarted)
            {
                pendingUnlimitedAnnouncement = false;
                GameEvents.RaiseUnlimitedModeActivated();
                GameEvents.RaiseWaveAnnouncement("UNLIMITED BUILD & DPS SANDBOX!");
            }
            else
            {
                // Defer until Start() so HUDController.OnEnable() has subscribed first
                pendingUnlimitedAnnouncement = true;
            }
        }

        public void SpawnSandboxMiniBoss()
        {
            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive || poolManager == null)
            {
                return;
            }

            EnemyDataSO chosen = null;
            if (unlimitedMiniBosses != null && unlimitedMiniBosses.Length > 0)
            {
                chosen = unlimitedMiniBosses[UnityEngine.Random.Range(0, unlimitedMiniBosses.Length)];
            }
            else if (unlimitedBosses != null && unlimitedBosses.Length > 0)
            {
                chosen = unlimitedBosses[0];
            }

            if (chosen == null)
            {
                return;
            }

            GetViewportBounds(player.Position, out Vector2 center, out float halfW, out float halfH);
            Vector2 pos = GetOffscreenRingPosition(center, halfW, halfH, 1.4f);
            float timeScale = 1f + elapsedTime / 90f;
            SpawnEnemy(chosen, pos, timeScale, 1.05f);
            GameEvents.RaiseWaveAnnouncement("SANDBOX MINI-BOSS: " + GetSafeUpperDisplayName(chosen, "MINI-BOSS") + "!");
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.BossAlert);
        }

        public void SpawnSandboxMixedSurge()
        {
            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive || poolManager == null)
            {
                return;
            }

            EnemyDataSO[] pool = unlimitedRoster;
            if ((pool == null || pool.Length == 0) && waveConfig != null && waveConfig.stages != null && waveConfig.stages.Length > 0)
            {
                pool = waveConfig.stages[0].spawnPool;
            }
            if (pool == null || pool.Length == 0)
            {
                return;
            }

            GetViewportBounds(player.Position, out Vector2 center, out float halfW, out float halfH);
            const int surgeCount = 24;
            float ringRadius = Mathf.Sqrt(halfW * halfW + halfH * halfH) + 1.5f;
            float angleStep = (Mathf.PI * 2f) / surgeCount;
            float timeScale = 1f + elapsedTime / 90f;

            for (int k = 0; k < surgeCount; k++)
            {
                EnemyDataSO enemy = pool[k % pool.Length];
                if (enemy == null)
                {
                    continue;
                }
                float ang = k * angleStep;
                Vector2 pos = new Vector2(center.x + Mathf.Cos(ang) * ringRadius, center.y + Mathf.Sin(ang) * ringRadius);
                SpawnEnemy(enemy, pos, timeScale, 1.05f);
            }

            GameEvents.RaiseWaveAnnouncement("MIXED HORDE SURGE (24 ENEMIES)!");
        }

        private float ComputeLiveLevelHpMultiplier()
        {
            IPlayerContext player = GameServices.Player;
            int lv = player != null ? Mathf.Max(1, player.CurrentLevel) : 1;
            if (!isUnlimitedMode && lv > ChapterLevelScalingCap)
            {
                lv = ChapterLevelScalingCap;
            }
            return 1f + (lv - 1) * 0.06f;
        }

        private float ComputeLiveLevelDamageMultiplier()
        {
            IPlayerContext player = GameServices.Player;
            int lv = player != null ? Mathf.Max(1, player.CurrentLevel) : 1;
            if (!isUnlimitedMode && lv > ChapterLevelScalingCap)
            {
                lv = ChapterLevelScalingCap;
            }
            return 1f + (lv - 1) * 0.025f;
        }

        private void EnsureInitialized()
        {
            if (isInitialized)
            {
                return;
            }

            isInitialized = true;

            if (poolManager == null && GameServices.CombatWorld is PoolManager pm)
            {
                poolManager = pm;
            }

            if (gameplayCamera == null)
            {
                gameplayCamera = poolManager != null && poolManager.GameplayCamera != null
                    ? poolManager.GameplayCamera
                    : Camera.main;
            }

            if (waveConfig != null)
            {
                int surgeCount = waveConfig.surges != null ? waveConfig.surges.Length : 0;
                surgeTriggered = surgeCount > 0 ? new bool[surgeCount] : null;

                int bossCount = waveConfig.bosses != null ? waveConfig.bosses.Length : 0;
                bossTriggered = bossCount > 0 ? new bool[bossCount] : null;

                hasAnyFinalBossConfigured = false;
                for (int i = 0; i < bossCount; i++)
                {
                    if (waveConfig.bosses[i].isFinalBoss)
                    {
                        hasAnyFinalBossConfigured = true;
                        break;
                    }
                }
            }

            elapsedTime = 0f;
            spawnTimer = 0.25f;
            supplyCrateTimer = Mathf.Max(1f, supplyCrateSpawnInterval);
            offscreenRecycleTimer = OffscreenRecycleInterval;
            hasTrackedPlayerPos = false;
            lastReportedSecond = 0;
            activeBossCount = 0;
            activeBossIsFinal = false;
            victoryTriggered = false;

            GameEvents.RaiseWaveTimeUpdated(0f, TotalDuration);
        }

        private void Update()
        {
            if (Time.timeScale <= 0f || victoryTriggered || (!isUnlimitedMode && !isEndersEchoMode && waveConfig == null))
            {
                return;
            }

            if (!isInitialized)
            {
                EnsureInitialized();
            }

            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive || poolManager == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            elapsedTime += dt;

            // Track player movement heading for ahead-of-player enemy relocation
            Vector2 currentPlayerPos = player.Position;
            if (hasTrackedPlayerPos)
            {
                Vector2 moveDelta = currentPlayerPos - lastTrackedPlayerPos;
                if (moveDelta.sqrMagnitude > 0.0004f)
                {
                    smoothedMoveDir = Vector2.Lerp(smoothedMoveDir, moveDelta.normalized, Mathf.Clamp01(dt * 4f));
                }
            }
            else
            {
                hasTrackedPlayerPos = true;
                smoothedMoveDir = player.FacingDirection.sqrMagnitude > 0.01f ? player.FacingDirection.normalized : Vector2.up;
            }
            lastTrackedPlayerPos = currentPlayerPos;

            float totalDuration = TotalDuration;
            int currentSecond = Mathf.FloorToInt(elapsedTime);
            if (currentSecond != lastReportedSecond)
            {
                lastReportedSecond = currentSecond;
                GameEvents.RaiseWaveTimeUpdated(currentSecond, totalDuration);
            }

            TickOffscreenRecycling(dt, currentPlayerPos);

            if (isUnlimitedMode)
            {
                TickUnlimitedSpawning(dt, player);
                TickSupplyCrateSpawning(dt, currentPlayerPos);
                return;
            }

            if (isEndersEchoMode)
            {
                TickEndersEchoSpawning(dt, player);
                TickSupplyCrateSpawning(dt, currentPlayerPos);
                if (elapsedTime >= endersEchoDuration)
                {
                    victoryTriggered = true;
                    GameEvents.RaiseVictoryAchieved();
                }
                return;
            }

            // Compute current stage
            int stageIndex = FindActiveStageIndex(elapsedTime);
            float stageHpMult = 1f;
            float stageSpeedMult = 1f;

            if (stageIndex >= 0)
            {
                WaveStageEntry stage = waveConfig.stages[stageIndex];
                stageHpMult = stage.hpMultiplier > 0f ? stage.hpMultiplier : 1f;
                stageSpeedMult = stage.speedMultiplier > 0f ? stage.speedMultiplier : 1f;

                TickStageSpawning(in stage, dt, currentPlayerPos);
            }

            // Process timed horde surges
            TickSurgeEvents(stageHpMult, stageSpeedMult, currentPlayerPos);

            // Process timed boss events
            TickBossEvents(stageHpMult, stageSpeedMult, player);

            // Process periodic world supply crates
            TickSupplyCrateSpawning(dt, currentPlayerPos);

            // Check time-based victory when no final boss is alive/pending
            if (elapsedTime >= totalDuration && activeBossCount <= 0 && !hasAnyFinalBossConfigured)
            {
                victoryTriggered = true;
                GameEvents.RaiseVictoryAchieved();
            }
        }

        private void TickOffscreenRecycling(float dt, Vector2 playerPos)
        {
            offscreenRecycleTimer -= dt;
            if (offscreenRecycleTimer > 0f)
            {
                return;
            }

            offscreenRecycleTimer = OffscreenRecycleInterval;
            GetViewportBounds(playerPos, out Vector2 camCenter, out float halfW, out float halfH);
            float viewportRadius = Mathf.Sqrt(halfW * halfW + halfH * halfH);
            float viewportDiagonal = viewportRadius * 2f;
            float padding = waveConfig != null && waveConfig.spawnRingPadding > 0f ? waveConfig.spawnRingPadding : 2.0f;

            poolManager.RecycleDistantSupplyCrates(camCenter, viewportRadius * 2.5f);
            poolManager.RelocateDistantEnemies(camCenter, smoothedMoveDir, viewportDiagonal * 2.2f, halfW, halfH, padding, 24);
        }

        private void TickEndersEchoSpawning(float dt, IPlayerContext player)
        {
            // Light add spawns so player can still level up while fighting the Ender's Echo boss
            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                spawnTimer = 1.6f;
                EnemyDataSO[] pool = unlimitedRoster;
                if ((pool == null || pool.Length == 0) && waveConfig != null && waveConfig.stages != null && waveConfig.stages.Length > 0)
                {
                    pool = waveConfig.stages[0].spawnPool;
                }
                if (pool != null && pool.Length > 0 && poolManager.ActiveEnemyCount < 45)
                {
                    GetViewportBounds(player.Position, out Vector2 center, out float halfW, out float halfH);
                    for (int i = 0; i < 3; i++)
                    {
                        EnemyDataSO add = pool[UnityEngine.Random.Range(0, pool.Length)];
                        if (add != null)
                        {
                            Vector2 pos = GetOffscreenRingPosition(center, halfW, halfH, 1.8f);
                            SpawnEnemy(add, pos, 1f + elapsedTime / 90f, 1.05f);
                        }
                    }
                }
            }

            if (activeBossCount > 0)
            {
                return;
            }

            endersEchoBossRespawnTimer -= dt;
            if (endersEchoBossRespawnTimer > 0f)
            {
                return;
            }

            endersEchoBossRespawnTimer = 4.0f;
            EnemyDataSO bossData = ResolveBossData(null, endersEchoBossIndex);
            if (bossData == null && waveConfig != null && waveConfig.bosses != null && waveConfig.bosses.Length > 0)
            {
                bossData = waveConfig.bosses[endersEchoBossIndex % waveConfig.bosses.Length].bossData;
            }

            if (bossData == null)
            {
                return;
            }

            GetViewportBounds(player.Position, out Vector2 camCenter, out float halfWidth, out float halfHeight);
            Vector2 bossPos = new Vector2(camCenter.x, camCenter.y + Mathf.Min(halfHeight - 1.5f, 6.5f));
            float bossHpMult = 2.5f + endersEchoBossIndex * 1.25f;
            EnemyController boss = SpawnEnemy(bossData, bossPos, bossHpMult, 1.1f, forceBossEvent: true);
            if (boss != null)
            {
                endersEchoBossIndex++;
                activeBossCount++;
                string safeName = GetSafeDisplayName(bossData, "ENDER'S ECHO BOSS");
                GameEvents.RaiseCombatSfxRequested(CombatSfxId.BossAlert);
                GameEvents.RaiseCameraShakeRequested(0.35f, 0.35f);
                GameEvents.RaiseWaveAnnouncement("ENDER'S ECHO: " + safeName.ToUpperInvariant() + "!");
                GameEvents.RaiseBossSpawned(safeName, boss.MaxHp, boss.MaxHp);
            }
        }

        private void TickUnlimitedSpawning(float dt, IPlayerContext player)
        {
            float ramp = 1f + (elapsedTime / 30f) * 0.25f + Mathf.Pow(elapsedTime / 120f, 1.35f) * 0.4f;
            float speedRamp = Mathf.Min(1.65f, 1f + (elapsedTime / 180f) * 0.15f);

            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                spawnTimer = Mathf.Max(0.22f, 0.60f - elapsedTime * 0.0008f);

                EnemyDataSO[] pool = unlimitedRoster;
                if ((pool == null || pool.Length == 0) && waveConfig != null && waveConfig.stages != null && waveConfig.stages.Length > 0)
                {
                    pool = waveConfig.stages[0].spawnPool;
                }

                if (pool != null && pool.Length > 0)
                {
                    int cap = 320;
                    int available = cap - poolManager.ActiveEnemyCount;
                    int batch = Mathf.Min(Mathf.Clamp(3 + Mathf.FloorToInt(elapsedTime / 45f), 3, 10), available);
                    if (batch > 0)
                    {
                        GetViewportBounds(player.Position, out Vector2 center, out float halfW, out float halfH);
                        float padding = waveConfig != null && waveConfig.spawnRingPadding > 0f ? waveConfig.spawnRingPadding : 2.0f;

                        // Gradually unlock deeper roster indices over time, or expose all quickly (every 10s +2 types)
                        int unlockedCount = Mathf.Clamp(4 + Mathf.FloorToInt(elapsedTime / 8f), 1, pool.Length);
                        for (int i = 0; i < batch; i++)
                        {
                            EnemyDataSO chosen = pool[UnityEngine.Random.Range(0, unlockedCount)];
                            if (chosen == null)
                            {
                                continue;
                            }
                            Vector2 pos = GetOffscreenRingPosition(center, halfW, halfH, padding);
                            SpawnEnemy(chosen, pos, ramp, speedRamp);
                        }
                    }
                }
            }

            unlimitedMiniBossTimer -= dt;
            if (unlimitedMiniBossTimer <= 0f)
            {
                unlimitedMiniBossTimer = 45f;
                SpawnSandboxMiniBoss();
            }

            unlimitedBossTimer -= dt;
            if (unlimitedBossTimer <= 0f)
            {
                unlimitedBossTimer = 90f;
                if (unlimitedBosses != null && unlimitedBosses.Length > 0)
                {
                    EnemyDataSO bossData = unlimitedBosses[UnityEngine.Random.Range(0, unlimitedBosses.Length)];
                    if (bossData != null)
                    {
                        GetViewportBounds(player.Position, out Vector2 center, out float halfW, out float halfH);
                        Vector2 pos = GetOffscreenRingPosition(center, halfW, halfH, 1.5f);
                        EnemyController boss = SpawnEnemy(bossData, pos, ramp * 1.15f, speedRamp, forceBossEvent: true);
                        if (boss != null)
                        {
                            string safeName = GetSafeDisplayName(bossData, "Boss");
                            GameEvents.RaiseBossSpawned(safeName, boss.MaxHp, boss.MaxHp);
                            GameEvents.RaiseWaveAnnouncement("ENDLESS BOSS: " + safeName.ToUpperInvariant() + "!");
                            GameEvents.RaiseCombatSfxRequested(CombatSfxId.BossAlert);
                        }
                    }
                }
            }
        }

        private int FindActiveStageIndex(float timeSec)
        {
            WaveStageEntry[] stages = waveConfig.stages;
            if (stages == null || stages.Length == 0)
            {
                return -1;
            }

            for (int i = 0; i < stages.Length; i++)
            {
                if (timeSec >= stages[i].startTimeSeconds && timeSec < stages[i].endTimeSeconds)
                {
                    return i;
                }
            }

            return stages.Length - 1;
        }

        private void TickStageSpawning(in WaveStageEntry stage, float dt, Vector2 playerPos)
        {
            spawnTimer -= dt;
            if (spawnTimer > 0f)
            {
                return;
            }

            spawnTimer = Mathf.Max(0.05f, stage.spawnInterval);

            if (stage.spawnPool == null || stage.spawnPool.Length == 0)
            {
                return;
            }

            int cap = stage.maxAliveCap > 0 ? stage.maxAliveCap : 300;
            int availableSlots = cap - poolManager.ActiveEnemyCount;
            if (availableSlots <= 0)
            {
                return;
            }

            int toSpawn = Mathf.Min(Mathf.Max(1, stage.spawnBatchCount), availableSlots);
            GetViewportBounds(playerPos, out Vector2 center, out float halfW, out float halfH);
            float padding = waveConfig.spawnRingPadding > 0f ? waveConfig.spawnRingPadding : 2.0f;

            for (int i = 0; i < toSpawn; i++)
            {
                EnemyDataSO chosen = PickWeightedEnemy(stage.spawnPool, stage.spawnWeights);
                if (chosen == null)
                {
                    continue;
                }

                Vector2 spawnPos = GetOffscreenRingPosition(center, halfW, halfH, padding);
                SpawnEnemy(chosen, spawnPos, stage.hpMultiplier, stage.speedMultiplier);
            }
        }

        private void TickSurgeEvents(float hpMult, float speedMult, Vector2 playerPos)
        {
            SurgeEventEntry[] surges = waveConfig.surges;
            if (surges == null || surgeTriggered == null)
            {
                return;
            }

            for (int i = 0; i < surges.Length; i++)
            {
                if (surgeTriggered[i])
                {
                    continue;
                }

                SurgeEventEntry surge = surges[i];
                if (elapsedTime < surge.triggerTimeSeconds)
                {
                    continue;
                }

                surgeTriggered[i] = true;

                if (!string.IsNullOrEmpty(surge.announcement))
                {
                    GameEvents.RaiseWaveAnnouncement(surge.announcement);
                }

                if (surge.enemyData == null || surge.count <= 0)
                {
                    continue;
                }

                GetViewportBounds(playerPos, out Vector2 center, out float halfW, out float halfH);
                float padding = waveConfig.spawnRingPadding > 0f ? waveConfig.spawnRingPadding : 2.0f;

                if (surge.isCircleFormation)
                {
                    float ringRadius = Mathf.Sqrt(halfW * halfW + halfH * halfH) + padding;
                    float angleStep = (Mathf.PI * 2f) / surge.count;
                    float baseAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

                    for (int k = 0; k < surge.count; k++)
                    {
                        float angle = baseAngle + k * angleStep;
                        Vector2 pos = new Vector2(
                            center.x + Mathf.Cos(angle) * ringRadius,
                            center.y + Mathf.Sin(angle) * ringRadius);
                        SpawnEnemy(surge.enemyData, pos, hpMult, speedMult);
                    }
                }
                else
                {
                    for (int k = 0; k < surge.count; k++)
                    {
                        Vector2 pos = GetOffscreenRingPosition(center, halfW, halfH, padding);
                        SpawnEnemy(surge.enemyData, pos, hpMult, speedMult);
                    }
                }
            }
        }

        private void TickBossEvents(float hpMult, float speedMult, IPlayerContext player)
        {
            BossEventEntry[] bosses = waveConfig.bosses;
            if (bosses == null || bossTriggered == null)
            {
                return;
            }

            for (int i = 0; i < bosses.Length; i++)
            {
                if (bossTriggered[i])
                {
                    continue;
                }

                BossEventEntry bossEvent = bosses[i];
                if (elapsedTime < bossEvent.triggerTimeSeconds)
                {
                    continue;
                }

                bossTriggered[i] = true;
                SpawnBossEvent(in bossEvent, i, hpMult, speedMult, player);
            }
        }

        private void SpawnBossEvent(in BossEventEntry bossEvent, int bossIndex, float hpMult, float speedMult, IPlayerContext player)
        {
            EnemyDataSO chosenBossData = ResolveBossData(bossEvent.bossData, bossIndex);
            if (chosenBossData == null)
            {
                return;
            }

            Vector2 arenaCenter = player.Position;
            float halfW = bossEvent.arenaHalfWidth > 0f ? bossEvent.arenaHalfWidth : 6.5f;
            float halfH = bossEvent.arenaHalfHeight > 0f ? bossEvent.arenaHalfHeight : 10.5f;
            Vector2 arenaHalfExtents = new Vector2(halfW, halfH);

            float spawnOffsetY = Mathf.Clamp(halfH - 1.5f, 1.5f, Mathf.Max(1.5f, halfH - 0.5f));
            Vector2 bossSpawnPos = new Vector2(arenaCenter.x, arenaCenter.y + spawnOffsetY);

            // P0-3: Spawn boss BEFORE locking arena or incrementing activeBossCount; abort safely if spawn returns null
            float bossHpMult = bossEvent.isFinalBoss ? hpMult * 1.85f : hpMult;
            EnemyController boss = SpawnEnemy(chosenBossData, bossSpawnPos, bossHpMult, speedMult, forceBossEvent: true);
            if (boss == null)
            {
                return;
            }

            player.SetBossArenaBounds(true, arenaCenter, arenaHalfExtents);
            ActivateArenaVisuals(arenaCenter, arenaHalfExtents);

            activeBossCount++;
            if (bossEvent.isFinalBoss)
            {
                activeBossIsFinal = true;
            }

            string safeBossName = GetSafeDisplayName(chosenBossData, "Boss");
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.BossAlert);
            GameEvents.RaiseCameraShakeRequested(0.35f, 0.35f);
            GameEvents.RaiseWaveAnnouncement(doubleBossMutator ? "DOUBLE BOSS APPROACHING!" : BossApproachingText);
            GameEvents.RaiseBossSpawned(safeBossName, boss.MaxHp, boss.MaxHp);

            // Double Boss trial mutator spawns a second distinct/companion boss inside the same arena
            if (doubleBossMutator)
            {
                EnemyDataSO secondData = ResolveBossData(chosenBossData, bossIndex + 1);
                Vector2 secondPos = new Vector2(arenaCenter.x + Mathf.Min(2.4f, halfW * 0.45f), bossSpawnPos.y);
                EnemyController secondBoss = SpawnEnemy(secondData, secondPos, bossHpMult * 0.8f, speedMult, forceBossEvent: true);
                if (secondBoss != null)
                {
                    activeBossCount++;
                    string secondBossName = GetSafeDisplayName(secondData, "Boss");
                    GameEvents.RaiseBossSpawned(secondBossName, secondBoss.MaxHp, secondBoss.MaxHp);
                }
            }
        }

        private EnemyDataSO ResolveBossData(EnemyDataSO fallback, int bossIndex)
        {
            if (bossRotation != null && bossRotation.Length > 0)
            {
                EnemyDataSO candidate = bossRotation[Mathf.Abs(bossIndex) % bossRotation.Length];
                if (candidate != null)
                {
                    return candidate;
                }
            }

            if (unlimitedBosses != null && unlimitedBosses.Length > 1)
            {
                EnemyDataSO candidate = unlimitedBosses[Mathf.Abs(bossIndex) % unlimitedBosses.Length];
                if (candidate != null)
                {
                    return candidate;
                }
            }

            return fallback;
        }

        private static string GetSafeDisplayName(EnemyDataSO enemyData, string fallback)
        {
            return enemyData != null && !string.IsNullOrEmpty(enemyData.displayName)
                ? enemyData.displayName
                : fallback;
        }

        private static string GetSafeUpperDisplayName(EnemyDataSO enemyData, string fallback)
        {
            return GetSafeDisplayName(enemyData, fallback).ToUpperInvariant();
        }

        private void TickSupplyCrateSpawning(float dt, Vector2 playerPos)
        {
            if (supplyCrateSpawnInterval <= 0f || maxActiveSupplyCrates <= 0)
            {
                return;
            }

            supplyCrateTimer -= dt;
            if (supplyCrateTimer > 0f)
            {
                return;
            }

            supplyCrateTimer = supplyCrateSpawnInterval;

            if (poolManager.ActiveSupplyCrateCount >= maxActiveSupplyCrates)
            {
                return;
            }

            GetViewportBounds(playerPos, out Vector2 center, out float halfW, out float halfH);
            float padding = waveConfig != null && waveConfig.spawnRingPadding > 0f ? waveConfig.spawnRingPadding : 2.0f;
            Vector2 spawnPos = GetOffscreenRingPosition(center, halfW, halfH, padding);
            poolManager.SpawnSupplyCrate(spawnPos);
        }

        private void HandleBossDefeated(string bossName)
        {
            if (activeBossCount > 0)
            {
                activeBossCount--;
            }

            if (activeBossCount <= 0)
            {
                activeBossCount = 0;
                GameServices.Player?.SetBossArenaBounds(false, Vector2.zero, Vector2.zero);

                if (bossArenaVisualRoot != null)
                {
                    bossArenaVisualRoot.SetActive(false);
                }

                if (activeBossIsFinal && !victoryTriggered)
                {
                    victoryTriggered = true;
                    GameEvents.RaiseVictoryAchieved();
                }
            }
        }

        private void ActivateArenaVisuals(Vector2 center, Vector2 halfExtents)
        {
            if (bossArenaVisualRoot == null)
            {
                return;
            }

            bossArenaVisualRoot.transform.position = new Vector3(center.x, center.y, 0f);
            bossArenaVisualRoot.SetActive(true);

            float fullWidth = halfExtents.x * 2f + arenaWallThickness;
            float fullHeight = halfExtents.y * 2f + arenaWallThickness;

            if (arenaWallTop != null)
            {
                arenaWallTop.localPosition = new Vector3(0f, halfExtents.y, 0f);
                arenaWallTop.localScale = new Vector3(fullWidth, arenaWallThickness, 1f);
            }

            if (arenaWallBottom != null)
            {
                arenaWallBottom.localPosition = new Vector3(0f, -halfExtents.y, 0f);
                arenaWallBottom.localScale = new Vector3(fullWidth, arenaWallThickness, 1f);
            }

            if (arenaWallLeft != null)
            {
                arenaWallLeft.localPosition = new Vector3(-halfExtents.x, 0f, 0f);
                arenaWallLeft.localScale = new Vector3(arenaWallThickness, fullHeight, 1f);
            }

            if (arenaWallRight != null)
            {
                arenaWallRight.localPosition = new Vector3(halfExtents.x, 0f, 0f);
                arenaWallRight.localScale = new Vector3(arenaWallThickness, fullHeight, 1f);
            }
        }

        private EnemyController SpawnEnemy(EnemyDataSO enemyData, Vector2 position, float hpMult, float speedMult, bool forceBossEvent = false)
        {
            if (enemyData == null || enemyData.prefab == null || poolManager == null)
            {
                return null;
            }

            GameObject go = poolManager.SpawnPooled(
                enemyData.prefab,
                new Vector3(position.x, position.y, 0f),
                Quaternion.identity);

            if (go != null && go.TryGetComponent(out EnemyController controller))
            {
                float finalHpMult = (hpMult > 0f ? hpMult : 1f) * chapterHpMultiplier * metaPowerHpMultiplier * trialHpMultiplier * ComputeLiveLevelHpMultiplier();
                float finalSpeedMult = (speedMult > 0f ? speedMult : 1f) * chapterSpeedMultiplier * trialSpeedMultiplier;
                float finalDmgMult = metaPowerDamageMultiplier * trialDamageMultiplier * ComputeLiveLevelDamageMultiplier();
                controller.Configure(enemyData, finalHpMult, finalSpeedMult, poolManager, finalDmgMult, forceBossEvent);
                return controller;
            }

            return null;
        }

        private void GetViewportBounds(Vector2 fallbackCenter, out Vector2 center, out float halfWidth, out float halfHeight)
        {
            if (gameplayCamera != null)
            {
                Vector3 camPos = gameplayCamera.transform.position;
                center = new Vector2(camPos.x, camPos.y);
                halfHeight = gameplayCamera.orthographicSize;
                halfWidth = halfHeight * gameplayCamera.aspect;
            }
            else
            {
                center = fallbackCenter;
                halfHeight = 10f;
                halfWidth = 6f;
            }
        }

        private static Vector2 GetOffscreenRingPosition(Vector2 center, float halfW, float halfH, float padding)
        {
            float extra = UnityEngine.Random.Range(0f, 1.25f);
            float outerW = halfW + padding + extra;
            float outerH = halfH + padding + extra;

            int side = UnityEngine.Random.Range(0, 4);
            switch (side)
            {
                case 0: // Top
                    return new Vector2(center.x + UnityEngine.Random.Range(-outerW, outerW), center.y + outerH);
                case 1: // Bottom
                    return new Vector2(center.x + UnityEngine.Random.Range(-outerW, outerW), center.y - outerH);
                case 2: // Left
                    return new Vector2(center.x - outerW, center.y + UnityEngine.Random.Range(-outerH, outerH));
                default: // Right
                    return new Vector2(center.x + outerW, center.y + UnityEngine.Random.Range(-outerH, outerH));
            }
        }

        private static EnemyDataSO PickWeightedEnemy(EnemyDataSO[] pool, float[] weights)
        {
            int count = pool.Length;
            if (count == 1)
            {
                return pool[0];
            }

            if (weights == null || weights.Length == 0)
            {
                return pool[UnityEngine.Random.Range(0, count)];
            }

            int weightCount = Mathf.Min(count, weights.Length);
            float totalWeight = 0f;
            for (int i = 0; i < weightCount; i++)
            {
                if (pool[i] != null && weights[i] > 0f)
                {
                    totalWeight += weights[i];
                }
            }

            if (totalWeight <= 0f)
            {
                return pool[UnityEngine.Random.Range(0, count)];
            }

            float roll = UnityEngine.Random.Range(0f, totalWeight);
            float cumulative = 0f;
            for (int i = 0; i < weightCount; i++)
            {
                if (pool[i] == null || weights[i] <= 0f)
                {
                    continue;
                }

                cumulative += weights[i];
                if (roll <= cumulative)
                {
                    return pool[i];
                }
            }

            return pool[weightCount - 1];
        }
    }
}
