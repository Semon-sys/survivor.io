using System.Collections.Generic;
using SurvivorIO.Core;
using SurvivorIO.Pooling;
using SurvivorIO.World;
using UnityEngine;

namespace SurvivorIO.Enemies
{
    public class WaveDirector : MonoBehaviour
    {
        private const string BossApproachingText = "BOSS APPROACHING!";
        private const string FinalBossApproachingText = "FINAL BOSS APPROACHING!";
        private const int ChapterLevelScalingCap = 30;
        private const float OffscreenRecycleInterval = 0.5f;
        private const float MinChapterDurationSeconds = 120f;
        private const float MaxChapterDurationSeconds = 300f;
        private const int MinActiveBeforeRangedAllowed = 8;
        private const float RangedWeightReductionFactor = 0.40f;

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

        [Header("Chapter Duration, Difficulty & Formation Pacing")]
        [SerializeField] private float defaultChapterDurationSeconds = 300f;
        [SerializeField, Range(0.05f, 0.35f)] private float maxRangedEnemyRatio = 0.15f;
        [SerializeField] private float baselineHpStartMultiplier = 1.65f;
        [SerializeField] private float baselineHpEndMultiplier = 4.20f;
        [SerializeField] private float baselineDamageMultiplier = 1.45f;

        private readonly List<EnemyDataSO> cachedTanks = new List<EnemyDataSO>(8);
        private readonly List<EnemyDataSO> cachedFastPushers = new List<EnemyDataSO>(12);
        private readonly List<EnemyDataSO> cachedMeleePool = new List<EnemyDataSO>(16);
        private readonly bool[] minuteEventTriggered = new bool[6];

        private bool[] surgeTriggered;
        private bool[] bossTriggered;

        private float effectiveChapterDuration = 300f;
        private bool hasExplicitChapterDuration;
        private bool finalBossTriggered;
        private int spawnedBossCounter;
        private int formationCycleCounter;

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
        public float TotalDuration
        {
            get
            {
                if (isEndersEchoMode)
                {
                    return endersEchoDuration;
                }

                if (hasExplicitChapterDuration)
                {
                    return effectiveChapterDuration;
                }

                float cfgDuration = waveConfig != null && waveConfig.totalDurationSeconds > 0f
                    ? waveConfig.totalDurationSeconds
                    : defaultChapterDurationSeconds;
                return Mathf.Clamp(cfgDuration, MinChapterDurationSeconds, MaxChapterDurationSeconds);
            }
        }
        public bool IsBossActive => activeBossCount > 0;
        public bool IsUnlimitedMode => isUnlimitedMode;
        public bool IsEndersEchoMode => isEndersEchoMode;
        public int ActiveTrialMutatorId => activeTrialMutatorId;
        public float EffectivePowerHpScale => ComputeDifficultyHpMultiplier(TotalDuration) * chapterHpMultiplier * metaPowerHpMultiplier * trialHpMultiplier * ComputeLiveLevelHpMultiplier();
        public float EffectivePowerDamageScale => baselineDamageMultiplier * metaPowerDamageMultiplier * trialDamageMultiplier * ComputeLiveLevelDamageMultiplier();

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
        /// Sets the active chapter duration (clamped 120s..300s = 2 min to 5 min max).
        /// Guarantees minute-mark Swarm/Boss pacing and a Final Boss climax at the end of the stage.
        /// </summary>
        public void SetChapterDuration(float durationSeconds)
        {
            float resolved = durationSeconds > 0f ? durationSeconds : defaultChapterDurationSeconds;
            effectiveChapterDuration = Mathf.Clamp(resolved, MinChapterDurationSeconds, MaxChapterDurationSeconds);
            hasExplicitChapterDuration = true;

            if (isInitialized && !isEndersEchoMode && !isUnlimitedMode)
            {
                GameEvents.RaiseWaveTimeUpdated(elapsedTime, TotalDuration);
            }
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
            finalBossTriggered = false;
            spawnedBossCounter = 0;
            formationCycleCounter = 0;
            victoryTriggered = false;

            for (int i = 0; i < minuteEventTriggered.Length; i++)
            {
                minuteEventTriggered[i] = false;
            }

            BuildFormationRosters();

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

            // Compute current stage (mapped proportionally across chapter duration so 2m..5m runs see all enemy tiers)
            int stageIndex = FindActiveStageIndex(elapsedTime, totalDuration);
            float stageHpMult = 1f;
            float stageSpeedMult = 1f;
            float runDifficultyHp = ComputeDifficultyHpMultiplier(totalDuration);

            if (stageIndex >= 0)
            {
                WaveStageEntry stage = waveConfig.stages[stageIndex];
                stageHpMult = stage.hpMultiplier > 0f ? stage.hpMultiplier : 1f;
                stageSpeedMult = stage.speedMultiplier > 0f ? stage.speedMultiplier : 1f;

                float effectiveStageHp = Mathf.Max(runDifficultyHp, stageHpMult * 1.25f);
                float effectiveStageSpeed = Mathf.Max(1.04f, stageSpeedMult * 1.04f);
                TickStageSpawning(in stage, effectiveStageHp, effectiveStageSpeed, dt, currentPlayerPos);
            }

            float eventHpMult = Mathf.Max(runDifficultyHp, stageHpMult * 1.25f);
            float eventSpeedMult = Mathf.Max(1.04f, stageSpeedMult * 1.04f);

            // Process timed horde surges (skipping any past effectiveDuration)
            TickSurgeEvents(totalDuration, eventHpMult, eventSpeedMult, currentPlayerPos);

            // Process timed boss events (skipping any past effectiveDuration)
            TickBossEvents(totalDuration, eventHpMult, eventSpeedMult, player);

            // Guarantee a major Swarm Formation or Boss event every 60s and Final Boss at effectiveDuration
            TickMinuteEvents(totalDuration, eventHpMult, eventSpeedMult, player);

            // Process periodic world supply crates
            TickSupplyCrateSpawning(dt, currentPlayerPos);

            // Check time-based victory only if Final Boss already resolved or could not be spawned
            if (elapsedTime >= totalDuration && finalBossTriggered && activeBossCount <= 0 && !victoryTriggered && !hasAnyFinalBossConfigured)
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
                        int activeTotal = poolManager.ActiveEnemyCount;
                        int activeRanged = CountActiveRangedEnemies();
                        for (int i = 0; i < batch; i++)
                        {
                            EnemyDataSO chosen = pool[UnityEngine.Random.Range(0, unlockedCount)];
                            chosen = ResolveWithRangedCap(chosen, pool, ref activeTotal, ref activeRanged);
                            if (chosen == null)
                            {
                                continue;
                            }
                            Vector2 pos = GetOffscreenRingPosition(center, halfW, halfH, padding);
                            if (SpawnEnemy(chosen, pos, ramp, speedRamp) != null)
                            {
                                activeTotal++;
                                if (IsRangedOrMage(chosen))
                                {
                                    activeRanged++;
                                }
                            }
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

        private float ComputeDifficultyHpMultiplier(float totalDuration)
        {
            if (isUnlimitedMode)
            {
                return 1f;
            }

            float safeDuration = Mathf.Max(MinChapterDurationSeconds, totalDuration);
            float timeProgress = Mathf.Clamp01(elapsedTime / safeDuration);
            float steepProgress = Mathf.Pow(timeProgress, 1.25f);
            return Mathf.Lerp(baselineHpStartMultiplier, baselineHpEndMultiplier, steepProgress);
        }

        private float ComputeDifficultyDamageMultiplier()
        {
            if (isUnlimitedMode)
            {
                return 1f;
            }

            float safeDuration = Mathf.Max(MinChapterDurationSeconds, TotalDuration);
            float timeProgress = Mathf.Clamp01(elapsedTime / safeDuration);
            return baselineDamageMultiplier * (1f + 0.15f * timeProgress);
        }

        private void BuildFormationRosters()
        {
            cachedTanks.Clear();
            cachedFastPushers.Clear();
            cachedMeleePool.Clear();

            if (waveConfig != null)
            {
                if (waveConfig.stages != null)
                {
                    for (int s = 0; s < waveConfig.stages.Length; s++)
                    {
                        EnemyDataSO[] pool = waveConfig.stages[s].spawnPool;
                        if (pool == null)
                        {
                            continue;
                        }

                        for (int i = 0; i < pool.Length; i++)
                        {
                            RegisterEnemyIntoFormationRosters(pool[i]);
                        }
                    }
                }

                if (waveConfig.surges != null)
                {
                    for (int i = 0; i < waveConfig.surges.Length; i++)
                    {
                        RegisterEnemyIntoFormationRosters(waveConfig.surges[i].enemyData);
                    }
                }
            }

            if (unlimitedRoster != null)
            {
                for (int i = 0; i < unlimitedRoster.Length; i++)
                {
                    RegisterEnemyIntoFormationRosters(unlimitedRoster[i]);
                }
            }
        }

        private void RegisterEnemyIntoFormationRosters(EnemyDataSO enemy)
        {
            if (enemy == null || enemy.prefab == null || enemy.isBoss || enemy.enemyClass == EnemyClass.Boss)
            {
                return;
            }

            if (!IsRangedOrMage(enemy) && !cachedMeleePool.Contains(enemy))
            {
                cachedMeleePool.Add(enemy);
            }

            if (enemy.enemyClass == EnemyClass.Tank)
            {
                if (!cachedTanks.Contains(enemy))
                {
                    cachedTanks.Add(enemy);
                }
                return;
            }

            if ((enemy.enemyClass == EnemyClass.Swarm || enemy.enemyClass == EnemyClass.Warrior)
                && enemy.moveSpeed >= 2.2f
                && !cachedFastPushers.Contains(enemy))
            {
                cachedFastPushers.Add(enemy);
            }
        }

        private static bool IsRangedOrMage(EnemyDataSO enemy)
        {
            if (enemy == null || enemy.isBoss || enemy.enemyClass == EnemyClass.Boss)
            {
                return false;
            }

            return enemy.enemyClass == EnemyClass.Ranged
                || enemy.enemyClass == EnemyClass.Mage
                || enemy.attackKind == EnemyAttackKind.RangedShot
                || enemy.attackKind == EnemyAttackKind.ArcaneSpread
                || enemy.attackKind == EnemyAttackKind.PoisonSpore;
        }

        private int CountActiveRangedEnemies()
        {
            if (poolManager == null)
            {
                return 0;
            }

            int rangedCount = 0;
            IReadOnlyList<EnemyController> enemies = poolManager.ActiveEnemies;
            int count = enemies.Count;
            for (int i = 0; i < count; i++)
            {
                EnemyController ec = enemies[i];
                if (ec != null && ec.IsAlive && !ec.IsBoss && IsRangedOrMage(ec.Data))
                {
                    rangedCount++;
                }
            }

            return rangedCount;
        }

        private bool IsRangedCapExceeded(int activeTotal, int activeRanged)
        {
            if (activeTotal < MinActiveBeforeRangedAllowed)
            {
                return true;
            }

            int maxAllowed = Mathf.Max(1, Mathf.FloorToInt(activeTotal * maxRangedEnemyRatio));
            return activeRanged >= maxAllowed;
        }

        private EnemyDataSO ResolveWithRangedCap(EnemyDataSO candidate, EnemyDataSO[] stagePool, ref int activeTotal, ref int activeRanged)
        {
            if (candidate == null)
            {
                return null;
            }

            if (!IsRangedOrMage(candidate))
            {
                return candidate;
            }

            if (!IsRangedCapExceeded(activeTotal, activeRanged))
            {
                return candidate;
            }

            // Substitute a melee Warrior/Swarm/Tank from current stage pool first, then cached melee pool
            if (stagePool != null && stagePool.Length > 0)
            {
                int start = UnityEngine.Random.Range(0, stagePool.Length);
                for (int i = 0; i < stagePool.Length; i++)
                {
                    EnemyDataSO alt = stagePool[(start + i) % stagePool.Length];
                    if (alt != null && !IsRangedOrMage(alt))
                    {
                        return alt;
                    }
                }
            }

            if (cachedMeleePool.Count > 0)
            {
                return cachedMeleePool[UnityEngine.Random.Range(0, cachedMeleePool.Count)];
            }

            return candidate;
        }

        /// <summary>
        /// Spawns a tactical Tank Vanguard Phalanx Wedge: slow Tanks form the front line facing the player
        /// while fast Runners / Swarm Flies / Goblins spawn directly behind them to shove the Tank wall forward!
        /// </summary>
        public int SpawnTankVanguardFormation(
            Vector2 playerPos,
            float approachAngleRad,
            int tankCount,
            int pushersPerTank,
            float hpMult,
            float speedMult)
        {
            if (poolManager == null || cachedTanks.Count == 0 || cachedFastPushers.Count == 0)
            {
                return 0;
            }

            int safeTanks = Mathf.Clamp(tankCount, 1, 6);
            int safePushersPerTank = Mathf.Clamp(pushersPerTank, 1, 4);

            GetViewportBounds(playerPos, out Vector2 center, out float halfW, out float halfH);
            float padding = waveConfig != null && waveConfig.spawnRingPadding > 0f ? waveConfig.spawnRingPadding : 2.0f;

            Vector2 outwardDir = new Vector2(Mathf.Cos(approachAngleRad), Mathf.Sin(approachAngleRad));
            Vector2 inwardDir = -outwardDir; // Points directly toward the player
            Vector2 lateralDir = new Vector2(-inwardDir.y, inwardDir.x);

            // Place formation anchor cleanly just outside the viewport edge along outwardDir
            float absX = Mathf.Abs(outwardDir.x);
            float absY = Mathf.Abs(outwardDir.y);
            float edgeDistX = absX > 0.001f ? (halfW + padding) / absX : 999f;
            float edgeDistY = absY > 0.001f ? (halfH + padding) / absY : 999f;
            float anchorDist = Mathf.Min(edgeDistX, edgeDistY) + 0.6f;
            Vector2 frontAnchor = center + outwardDir * anchorDist;

            int spawned = 0;
            const float tankLateralSpacing = 1.12f;
            float halfSpan = (safeTanks - 1) * 0.5f;

            for (int t = 0; t < safeTanks; t++)
            {
                float lateralOffset = (t - halfSpan) * tankLateralSpacing;
                // Wedge spearhead: center Tanks slightly forward toward the player
                float wedgeLead = (1f - Mathf.Abs(t - halfSpan) / Mathf.Max(1f, halfSpan + 0.5f)) * 0.42f;
                Vector2 tankPos = frontAnchor + lateralDir * lateralOffset + inwardDir * wedgeLead;

                EnemyDataSO tankData = cachedTanks[UnityEngine.Random.Range(0, cachedTanks.Count)];
                if (SpawnEnemy(tankData, tankPos, hpMult, speedMult) != null)
                {
                    spawned++;
                }

                // Spawn Fast Pushers directly behind each Tank along -inwardDir (outwardDir) so they immediately shove it!
                for (int p = 0; p < safePushersPerTank; p++)
                {
                    float rearDist = 0.92f + (p / 2) * 0.48f + UnityEngine.Random.Range(0f, 0.14f);
                    float pusherLateral = safePushersPerTank == 1
                        ? 0f
                        : (((p & 1) == 0 ? -1f : 1f) * (0.28f + (p / 2) * 0.12f));
                    Vector2 pusherPos = tankPos + outwardDir * rearDist + lateralDir * pusherLateral;

                    EnemyDataSO pusherData = PickFastPusherForFormation();
                    if (pusherData != null && SpawnEnemy(pusherData, pusherPos, hpMult, speedMult) != null)
                    {
                        spawned++;
                    }
                }
            }

            return spawned;
        }

        private EnemyDataSO PickFastPusherForFormation()
        {
            int count = cachedFastPushers.Count;
            if (count == 0)
            {
                return null;
            }

            // Favor faster pushers (FastRunner, SwarmFly, GoblinRaider) with 2-sample max-speed bias (zero GC)
            EnemyDataSO a = cachedFastPushers[UnityEngine.Random.Range(0, count)];
            EnemyDataSO b = cachedFastPushers[UnityEngine.Random.Range(0, count)];
            if (a == null)
            {
                return b;
            }
            if (b == null)
            {
                return a;
            }

            return b.moveSpeed > a.moveSpeed ? b : a;
        }

        private int FindActiveStageIndex(float timeSec, float totalDuration)
        {
            WaveStageEntry[] stages = waveConfig.stages;
            if (stages == null || stages.Length == 0)
            {
                return -1;
            }

            float configSpan = stages[stages.Length - 1].endTimeSeconds;
            if (configSpan <= 0f)
            {
                configSpan = waveConfig.totalDurationSeconds > 0f ? waveConfig.totalDurationSeconds : totalDuration;
            }

            float mappedTime = totalDuration > 0f
                ? Mathf.Clamp01(timeSec / totalDuration) * configSpan
                : timeSec;

            for (int i = 0; i < stages.Length; i++)
            {
                if (mappedTime >= stages[i].startTimeSeconds && mappedTime < stages[i].endTimeSeconds)
                {
                    return i;
                }
            }

            return stages.Length - 1;
        }

        private void TickStageSpawning(in WaveStageEntry stage, float effectiveHpMult, float effectiveSpeedMult, float dt, Vector2 playerPos)
        {
            spawnTimer -= dt;
            if (spawnTimer > 0f)
            {
                return;
            }

            spawnTimer = Mathf.Max(0.18f, stage.spawnInterval * 0.80f);

            if (stage.spawnPool == null || stage.spawnPool.Length == 0)
            {
                return;
            }

            int cap = Mathf.Max(stage.maxAliveCap > 0 ? stage.maxAliveCap : 300, 120);
            int availableSlots = cap - poolManager.ActiveEnemyCount;
            if (availableSlots <= 0)
            {
                return;
            }

            int boostedBatch = Mathf.Max(2, Mathf.CeilToInt(stage.spawnBatchCount * 1.40f)) + (elapsedTime >= 60f ? 1 : 0);
            int toSpawn = Mathf.Min(boostedBatch, availableSlots);
            formationCycleCounter++;

            // Frequently deploy Tank Vanguard Phalanx formations so slow Tanks get shoved forward by fast pushers!
            bool shouldSpawnFormation = elapsedTime >= 6f
                && (formationCycleCounter % 2 == 0)
                && availableSlots >= 4
                && cachedTanks.Count > 0
                && cachedFastPushers.Count > 0;

            if (shouldSpawnFormation)
            {
                int desiredTanks = elapsedTime >= 180f ? 4 : (elapsedTime >= 60f ? 3 : 2);
                int pushersPerTank = elapsedTime >= 90f ? 3 : 2;
                int maxUnitsForFormation = Mathf.Max(4, Mathf.Min(availableSlots, desiredTanks * (1 + pushersPerTank)));
                int actualTanks = Mathf.Clamp(maxUnitsForFormation / (1 + pushersPerTank), 1, desiredTanks);

                // Bias approach ahead of player movement heading 60% of the time for engaging dodge pressure
                float angle;
                if (UnityEngine.Random.value < 0.60f && smoothedMoveDir.sqrMagnitude > 0.01f)
                {
                    float baseAng = Mathf.Atan2(smoothedMoveDir.y, smoothedMoveDir.x);
                    angle = baseAng + UnityEngine.Random.Range(-0.95f, 0.95f);
                }
                else
                {
                    angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                }

                int formed = SpawnTankVanguardFormation(playerPos, angle, actualTanks, pushersPerTank, effectiveHpMult, effectiveSpeedMult);
                toSpawn = Mathf.Max(0, toSpawn - formed);
                if (toSpawn <= 0)
                {
                    return;
                }
            }

            GetViewportBounds(playerPos, out Vector2 center, out float halfW, out float halfH);
            float padding = waveConfig.spawnRingPadding > 0f ? waveConfig.spawnRingPadding : 2.0f;

            int activeTotal = poolManager.ActiveEnemyCount;
            int activeRanged = CountActiveRangedEnemies();

            for (int i = 0; i < toSpawn; i++)
            {
                EnemyDataSO chosen = PickWeightedEnemy(stage.spawnPool, stage.spawnWeights);
                chosen = ResolveWithRangedCap(chosen, stage.spawnPool, ref activeTotal, ref activeRanged);
                if (chosen == null)
                {
                    continue;
                }

                Vector2 spawnPos = GetOffscreenRingPosition(center, halfW, halfH, padding);
                if (SpawnEnemy(chosen, spawnPos, effectiveHpMult, effectiveSpeedMult) != null)
                {
                    activeTotal++;
                    if (IsRangedOrMage(chosen))
                    {
                        activeRanged++;
                    }
                }
            }
        }

        private void TickSurgeEvents(float totalDuration, float hpMult, float speedMult, Vector2 playerPos)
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
                // Skip surges past effectiveDuration (and keep final 5s clear for the Final Boss climax)
                if (surge.triggerTimeSeconds > totalDuration - 5f)
                {
                    surgeTriggered[i] = true;
                    continue;
                }

                if (elapsedTime < surge.triggerTimeSeconds)
                {
                    continue;
                }

                surgeTriggered[i] = true;

                // Mark matching 60s minute slot so minute director does not double-fire on top of this surge
                int nearestMin = Mathf.RoundToInt(surge.triggerTimeSeconds / 60f);
                if (nearestMin >= 1 && nearestMin < minuteEventTriggered.Length
                    && Mathf.Abs(surge.triggerTimeSeconds - nearestMin * 60f) <= 5f)
                {
                    minuteEventTriggered[nearestMin] = true;
                }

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

                int activeTotal = poolManager.ActiveEnemyCount;
                int activeRanged = CountActiveRangedEnemies();

                if (surge.isCircleFormation)
                {
                    float ringRadius = Mathf.Sqrt(halfW * halfW + halfH * halfH) + padding;
                    float angleStep = (Mathf.PI * 2f) / surge.count;
                    float baseAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

                    for (int k = 0; k < surge.count; k++)
                    {
                        EnemyDataSO unit = ResolveWithRangedCap(surge.enemyData, null, ref activeTotal, ref activeRanged);
                        if (unit == null)
                        {
                            continue;
                        }

                        float angle = baseAngle + k * angleStep;
                        Vector2 pos = new Vector2(
                            center.x + Mathf.Cos(angle) * ringRadius,
                            center.y + Mathf.Sin(angle) * ringRadius);
                        if (SpawnEnemy(unit, pos, hpMult, speedMult) != null)
                        {
                            activeTotal++;
                            if (IsRangedOrMage(unit))
                            {
                                activeRanged++;
                            }
                        }
                    }
                }
                else
                {
                    for (int k = 0; k < surge.count; k++)
                    {
                        EnemyDataSO unit = ResolveWithRangedCap(surge.enemyData, null, ref activeTotal, ref activeRanged);
                        if (unit == null)
                        {
                            continue;
                        }

                        Vector2 pos = GetOffscreenRingPosition(center, halfW, halfH, padding);
                        if (SpawnEnemy(unit, pos, hpMult, speedMult) != null)
                        {
                            activeTotal++;
                            if (IsRangedOrMage(unit))
                            {
                                activeRanged++;
                            }
                        }
                    }
                }

                // Reinforce timed surges with 2 converging Tank Vanguard Phalanxes for tactical formation pressure
                if (cachedTanks.Count > 0 && cachedFastPushers.Count > 0)
                {
                    float baseAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                    SpawnTankVanguardFormation(playerPos, baseAngle, 3, 2, hpMult, speedMult);
                    SpawnTankVanguardFormation(playerPos, baseAngle + Mathf.PI, 3, 2, hpMult, speedMult);
                }
            }
        }

        private void TickBossEvents(float totalDuration, float hpMult, float speedMult, IPlayerContext player)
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
                // Skip any configured boss events past effectiveDuration
                if (bossEvent.triggerTimeSeconds > totalDuration + 0.5f)
                {
                    bossTriggered[i] = true;
                    continue;
                }

                if (elapsedTime < bossEvent.triggerTimeSeconds)
                {
                    continue;
                }

                bossTriggered[i] = true;

                int nearestMin = Mathf.RoundToInt(bossEvent.triggerTimeSeconds / 60f);
                if (nearestMin >= 1 && nearestMin < minuteEventTriggered.Length
                    && Mathf.Abs(bossEvent.triggerTimeSeconds - nearestMin * 60f) <= 5f)
                {
                    minuteEventTriggered[nearestMin] = true;
                }

                bool isStageEndBoss = bossEvent.isFinalBoss
                    || Mathf.Abs(bossEvent.triggerTimeSeconds - totalDuration) <= 2f;
                if (isStageEndBoss)
                {
                    if (finalBossTriggered)
                    {
                        continue;
                    }
                    finalBossTriggered = true;
                    if (!bossEvent.isFinalBoss)
                    {
                        bossEvent = BuildFinalBossEntry();
                    }
                }

                SpawnBossEvent(in bossEvent, spawnedBossCounter, hpMult, speedMult, player, isFinalOverride: isStageEndBoss);
            }
        }

        private void TickMinuteEvents(float totalDuration, float hpMult, float speedMult, IPlayerContext player)
        {
            // 1. Trigger Final Boss cleanly right at effectiveDuration (2:00 / 3:00 / 5:00)
            if (!finalBossTriggered && elapsedTime >= totalDuration)
            {
                finalBossTriggered = true;
                int finalMinute = Mathf.Clamp(Mathf.RoundToInt(totalDuration / 60f), 1, minuteEventTriggered.Length - 1);
                minuteEventTriggered[finalMinute] = true;

                BossEventEntry finalBossEntry = BuildFinalBossEntry();
                bool spawned = SpawnBossEvent(in finalBossEntry, spawnedBossCounter, hpMult, speedMult, player, isFinalOverride: true);
                if (!spawned && activeBossCount <= 0 && !victoryTriggered)
                {
                    victoryTriggered = true;
                    GameEvents.RaiseVictoryAchieved();
                }
                return;
            }

            // 2. Guarantee a major Swarm Formation (odd min: 1:00, 3:00) OR Mid-Boss (even min: 2:00, 4:00) at every 60s mark
            for (int minute = 1; minute < minuteEventTriggered.Length; minute++)
            {
                float markTime = minute * 60f;
                if (markTime >= totalDuration - 5f)
                {
                    break;
                }

                if (minuteEventTriggered[minute] || elapsedTime < markTime)
                {
                    continue;
                }

                minuteEventTriggered[minute] = true;

                bool spawnMidBoss = (minute % 2 == 0) && activeBossCount <= 0;
                if (spawnMidBoss)
                {
                    BossEventEntry midBossEntry = new BossEventEntry
                    {
                        triggerTimeSeconds = markTime,
                        bossData = ResolveBossData(null, spawnedBossCounter),
                        arenaHalfWidth = 10f,
                        arenaHalfHeight = 14f,
                        isFinalBoss = false
                    };

                    if (SpawnBossEvent(in midBossEntry, spawnedBossCounter, hpMult, speedMult, player, isFinalOverride: false))
                    {
                        continue;
                    }
                }

                SpawnMinuteSwarmFormationEvent(minute, hpMult, speedMult, player.Position);
            }
        }

        private void SpawnMinuteSwarmFormationEvent(int minute, float hpMult, float speedMult, Vector2 playerPos)
        {
            int wedgeCount = minute >= 3 ? 3 : 2;
            int tanksPerWedge = minute >= 3 ? 4 : 3;
            int pushersPerTank = minute >= 3 ? 3 : 2;
            float baseAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float angleStep = (Mathf.PI * 2f) / wedgeCount;

            int spawned = 0;
            for (int w = 0; w < wedgeCount; w++)
            {
                spawned += SpawnTankVanguardFormation(
                    playerPos,
                    baseAngle + w * angleStep,
                    tanksPerWedge,
                    pushersPerTank,
                    hpMult,
                    speedMult);
            }

            // Fallback ring if no Tank/Pusher assets were found
            if (spawned == 0 && cachedMeleePool.Count > 0)
            {
                GetViewportBounds(playerPos, out Vector2 center, out float halfW, out float halfH);
                float ringRadius = Mathf.Sqrt(halfW * halfW + halfH * halfH) + 2.0f;
                const int ringCount = 24;
                float step = (Mathf.PI * 2f) / ringCount;
                for (int k = 0; k < ringCount; k++)
                {
                    EnemyDataSO melee = cachedMeleePool[k % cachedMeleePool.Count];
                    Vector2 pos = new Vector2(center.x + Mathf.Cos(k * step) * ringRadius, center.y + Mathf.Sin(k * step) * ringRadius);
                    SpawnEnemy(melee, pos, hpMult, speedMult);
                }
            }

            string announcement = minute >= 3
                ? $"MINUTE {minute}: IRONCLAD PHALANX SURGE!"
                : $"MINUTE {minute}: TANK VANGUARD SWARM!";
            GameEvents.RaiseWaveAnnouncement(announcement);
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.BossAlert);
        }

        private BossEventEntry BuildFinalBossEntry()
        {
            EnemyDataSO finalBossData = null;
            float halfW = 11f;
            float halfH = 15f;

            if (waveConfig != null && waveConfig.bosses != null && waveConfig.bosses.Length > 0)
            {
                for (int i = waveConfig.bosses.Length - 1; i >= 0; i--)
                {
                    if (waveConfig.bosses[i].isFinalBoss && waveConfig.bosses[i].bossData != null)
                    {
                        finalBossData = waveConfig.bosses[i].bossData;
                        if (waveConfig.bosses[i].arenaHalfWidth > 0f) halfW = waveConfig.bosses[i].arenaHalfWidth;
                        if (waveConfig.bosses[i].arenaHalfHeight > 0f) halfH = waveConfig.bosses[i].arenaHalfHeight;
                        break;
                    }
                }

                if (finalBossData == null)
                {
                    finalBossData = waveConfig.bosses[waveConfig.bosses.Length - 1].bossData;
                }
            }

            if (finalBossData == null)
            {
                finalBossData = ResolveBossData(null, spawnedBossCounter);
            }

            return new BossEventEntry
            {
                triggerTimeSeconds = TotalDuration,
                bossData = finalBossData,
                arenaHalfWidth = halfW,
                arenaHalfHeight = halfH,
                isFinalBoss = true
            };
        }

        private bool SpawnBossEvent(in BossEventEntry bossEvent, int bossIndex, float hpMult, float speedMult, IPlayerContext player, bool isFinalOverride = false)
        {
            bool isFinal = isFinalOverride || bossEvent.isFinalBoss;
            EnemyDataSO chosenBossData = isFinal && bossEvent.bossData != null
                ? bossEvent.bossData
                : ResolveBossData(bossEvent.bossData, bossIndex);
            if (chosenBossData == null)
            {
                return false;
            }

            Vector2 arenaCenter = player.Position;
            float halfW = bossEvent.arenaHalfWidth > 0f ? bossEvent.arenaHalfWidth : 6.5f;
            float halfH = bossEvent.arenaHalfHeight > 0f ? bossEvent.arenaHalfHeight : 10.5f;
            Vector2 arenaHalfExtents = new Vector2(halfW, halfH);

            float spawnOffsetY = Mathf.Clamp(halfH - 1.5f, 1.5f, Mathf.Max(1.5f, halfH - 0.5f));
            Vector2 bossSpawnPos = new Vector2(arenaCenter.x, arenaCenter.y + spawnOffsetY);

            // P0-3: Spawn boss BEFORE locking arena or incrementing activeBossCount; abort safely if spawn returns null
            float bossHpMult = isFinal ? hpMult * 1.85f : hpMult;
            EnemyController boss = SpawnEnemy(chosenBossData, bossSpawnPos, bossHpMult, speedMult, forceBossEvent: true);
            if (boss == null)
            {
                return false;
            }

            spawnedBossCounter++;
            player.SetBossArenaBounds(true, arenaCenter, arenaHalfExtents);
            ActivateArenaVisuals(arenaCenter, arenaHalfExtents);

            activeBossCount++;
            if (isFinal)
            {
                activeBossIsFinal = true;
            }

            string safeBossName = GetSafeDisplayName(chosenBossData, "Boss");
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.BossAlert);
            GameEvents.RaiseCameraShakeRequested(0.35f, 0.35f);
            string banner = doubleBossMutator
                ? (isFinal ? "DOUBLE FINAL BOSS APPROACHING!" : "DOUBLE BOSS APPROACHING!")
                : (isFinal ? FinalBossApproachingText : BossApproachingText);
            GameEvents.RaiseWaveAnnouncement(banner);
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

            return true;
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
                float finalDmgMult = ComputeDifficultyDamageMultiplier() * metaPowerDamageMultiplier * trialDamageMultiplier * ComputeLiveLevelDamageMultiplier();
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
                    float w = IsRangedOrMage(pool[i]) ? weights[i] * RangedWeightReductionFactor : weights[i];
                    totalWeight += w;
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

                float w = IsRangedOrMage(pool[i]) ? weights[i] * RangedWeightReductionFactor : weights[i];
                cumulative += w;
                if (roll <= cumulative)
                {
                    return pool[i];
                }
            }

            return pool[weightCount - 1];
        }
    }
}
