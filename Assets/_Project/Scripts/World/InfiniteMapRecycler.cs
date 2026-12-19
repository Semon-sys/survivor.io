using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.World
{
    /// <summary>
    /// Recycles a 3x3 grid of 9 ground chunk Transforms around the main gameplay Camera
    /// so the world appears infinite with zero runtime allocations and zero void edges
    /// across camera damping, shake, and wide aspect ratios.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InfiniteMapRecycler : MonoBehaviour
    {
        private const int GridCount = 9;
        private const float SeamlessMarginUnits = 2.8f;
        private const float ViewportCoverageMultiplier = 1.4f;

        [SerializeField] private Transform[] groundChunks = new Transform[GridCount];
        [SerializeField] private Transform target;
        [SerializeField] private float chunkSize = 10.24f;
        [SerializeField] private bool trackGameplayCamera = true;

        private Camera gameplayCamera;
        private Transform trackedTransform;
        private readonly Vector3[] baseChunkScales = new Vector3[GridCount];
        private readonly SpriteRenderer[] cachedChunkRenderers = new SpriteRenderer[GridCount];
        private bool hasCachedChunkData;
        private float effectiveChunkSize = 10.24f;
        private float lastCamOrthoSize = -1f;
        private float lastCamAspect = -1f;

        private int lastChunkX;
        private int lastChunkY;
        private bool isInitialized;

        private void Awake()
        {
            CacheChunkData();
        }

        private void Start()
        {
            CacheChunkData();
            ResolveTargetIfNeeded();
            UpdateEffectiveChunkSize(forceRescale: true);
            TryUpdateGrid(force: true);
        }

        private void LateUpdate()
        {
            if (trackedTransform == null)
            {
                ResolveTargetIfNeeded();
                if (trackedTransform == null)
                {
                    return;
                }
            }

            bool resized = UpdateEffectiveChunkSize(forceRescale: false);
            TryUpdateGrid(force: resized);
        }

        /// <summary>
        /// Programmatic wiring helper for scene assembly tools.
        /// </summary>
        public void SetupChunks(Transform[] chunks, Transform targetTransform, float size = 10.24f)
        {
            groundChunks = chunks;
            target = targetTransform;
            chunkSize = Mathf.Max(0.1f, size);
            hasCachedChunkData = false;
            isInitialized = false;
            trackedTransform = null;

            CacheChunkData();
            ResolveTargetIfNeeded();
            UpdateEffectiveChunkSize(forceRescale: true);
            TryUpdateGrid(force: true);
        }

        /// <summary>
        /// Applies a biome color tint across all 9 ground chunk SpriteRenderers (zero GC).
        /// </summary>
        public void ApplyBiomeTint(Color tint)
        {
            CacheChunkData();
            for (int i = 0; i < GridCount; i++)
            {
                SpriteRenderer sr = cachedChunkRenderers[i];
                if (sr != null)
                {
                    sr.color = tint;
                }
            }
        }

        private void CacheChunkData()
        {
            if (hasCachedChunkData || groundChunks == null)
            {
                return;
            }

            int count = Mathf.Min(GridCount, groundChunks.Length);
            for (int i = 0; i < count; i++)
            {
                Transform chunk = groundChunks[i];
                if (chunk != null)
                {
                    Vector3 scale = chunk.localScale;
                    baseChunkScales[i] = scale.sqrMagnitude > 0.0001f ? scale : Vector3.one;
                    cachedChunkRenderers[i] = chunk.GetComponent<SpriteRenderer>();
                    if (cachedChunkRenderers[i] == null)
                    {
                        cachedChunkRenderers[i] = chunk.GetComponentInChildren<SpriteRenderer>();
                    }
                }
                else
                {
                    baseChunkScales[i] = Vector3.one;
                    cachedChunkRenderers[i] = null;
                }
            }

            hasCachedChunkData = true;
        }

        private void ResolveTargetIfNeeded()
        {
            if (trackGameplayCamera)
            {
                if (gameplayCamera == null)
                {
                    ICombatWorld world = GameServices.CombatWorld;
                    gameplayCamera = world != null && world.GameplayCamera != null
                        ? world.GameplayCamera
                        : Camera.main;
                }

                if (gameplayCamera != null)
                {
                    trackedTransform = gameplayCamera.transform;
                    return;
                }
            }

            if (target != null)
            {
                trackedTransform = target;
                return;
            }

            IPlayerContext player = GameServices.Player;
            if (player != null)
            {
                target = player.PlayerTransform;
                trackedTransform = target;
            }
        }

        private bool UpdateEffectiveChunkSize(bool forceRescale)
        {
            float baseSize = Mathf.Max(0.1f, chunkSize);

            if (gameplayCamera == null && trackGameplayCamera)
            {
                ICombatWorld world = GameServices.CombatWorld;
                gameplayCamera = world != null && world.GameplayCamera != null
                    ? world.GameplayCamera
                    : Camera.main;
            }

            float desiredSize = baseSize;
            if (gameplayCamera != null && gameplayCamera.orthographic)
            {
                float ortho = gameplayCamera.orthographicSize;
                float aspect = Mathf.Max(0.25f, gameplayCamera.aspect);

                if (!forceRescale
                    && Mathf.Approximately(ortho, lastCamOrthoSize)
                    && Mathf.Approximately(aspect, lastCamAspect))
                {
                    return false;
                }

                lastCamOrthoSize = ortho;
                lastCamAspect = aspect;

                float halfH = ortho;
                float halfW = halfH * aspect;
                float dominantHalf = Mathf.Max(halfW, halfH);
                // In a 3x3 grid snapped via RoundToInt, guaranteed edge distance is 1.0 * chunkSize.
                // Scaling to cover dominantHalf * 1.4 + 2.8u prevents void edges under camera lag, shake, or wide aspect ratios.
                desiredSize = Mathf.Max(baseSize, dominantHalf * ViewportCoverageMultiplier + SeamlessMarginUnits);
            }
            else if (!forceRescale)
            {
                return false;
            }

            if (!forceRescale && Mathf.Approximately(desiredSize, effectiveChunkSize))
            {
                return false;
            }

            effectiveChunkSize = desiredSize;
            float scaleRatio = effectiveChunkSize / baseSize;

            if (groundChunks != null)
            {
                CacheChunkData();
                int count = Mathf.Min(GridCount, groundChunks.Length);
                for (int i = 0; i < count; i++)
                {
                    Transform chunk = groundChunks[i];
                    if (chunk != null)
                    {
                        Vector3 baseScale = baseChunkScales[i];
                        chunk.localScale = new Vector3(baseScale.x * scaleRatio, baseScale.y * scaleRatio, baseScale.z);
                    }
                }
            }

            return true;
        }

        private void TryUpdateGrid(bool force)
        {
            if (trackedTransform == null || groundChunks == null || groundChunks.Length < GridCount)
            {
                return;
            }

            float safeChunkSize = Mathf.Max(0.1f, effectiveChunkSize);
            Vector3 targetPos = trackedTransform.position;
            int cx = Mathf.RoundToInt(targetPos.x / safeChunkSize);
            int cy = Mathf.RoundToInt(targetPos.y / safeChunkSize);

            if (!force && isInitialized && cx == lastChunkX && cy == lastChunkY)
            {
                return;
            }

            isInitialized = true;
            lastChunkX = cx;
            lastChunkY = cy;

            int index = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                float worldY = (cy + dy) * safeChunkSize;
                for (int dx = -1; dx <= 1; dx++)
                {
                    Transform chunk = groundChunks[index++];
                    if (chunk != null)
                    {
                        Vector3 pos = chunk.position;
                        chunk.position = new Vector3((cx + dx) * safeChunkSize, worldY, pos.z);
                    }
                }
            }
        }
    }
}
