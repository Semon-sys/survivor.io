using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.World
{
    /// <summary>
    /// Recycles a 3x3 grid of 9 ground chunk Transforms around the tracked target
    /// so the world appears infinite with zero runtime allocations and only 9 GameObjects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InfiniteMapRecycler : MonoBehaviour
    {
        private const int GridCount = 9;

        [SerializeField] private Transform[] groundChunks = new Transform[GridCount];
        [SerializeField] private Transform target;
        [SerializeField] private float chunkSize = 10.24f;

        private int lastChunkX;
        private int lastChunkY;
        private bool isInitialized;

        private void Start()
        {
            ResolveTargetIfNeeded();
            TryUpdateGrid(force: true);
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                ResolveTargetIfNeeded();
                if (target == null)
                {
                    return;
                }
            }

            TryUpdateGrid(force: false);
        }

        /// <summary>
        /// Programmatic wiring helper for scene assembly tools.
        /// </summary>
        public void SetupChunks(Transform[] chunks, Transform targetTransform, float size = 10.24f)
        {
            groundChunks = chunks;
            target = targetTransform;
            chunkSize = Mathf.Max(0.1f, size);
            isInitialized = false;

            ResolveTargetIfNeeded();
            TryUpdateGrid(force: true);
        }

        private void ResolveTargetIfNeeded()
        {
            if (target != null)
            {
                return;
            }

            IPlayerContext player = GameServices.Player;
            if (player != null)
            {
                target = player.PlayerTransform;
            }
        }

        private void TryUpdateGrid(bool force)
        {
            if (target == null || groundChunks == null || groundChunks.Length < GridCount)
            {
                return;
            }

            float safeChunkSize = Mathf.Max(0.1f, chunkSize);
            Vector3 targetPos = target.position;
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
