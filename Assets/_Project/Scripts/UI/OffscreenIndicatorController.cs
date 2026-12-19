using SurvivorIO.Core;
using SurvivorIO.Enemies;
using SurvivorIO.Pooling;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Zero-GC pooled edge-of-screen directional arrow indicators (up to 8 active)
    /// pointing toward off-screen Bosses (red), LuckyChests (gold), ScreenMagnets (cyan),
    /// HealMeats (green), and SupplyCrates (orange).
    /// </summary>
    public sealed class OffscreenIndicatorController : MonoBehaviour
    {
        public const int MaxActiveIndicators = 8;
        private const int MaxCandidates = 24;

        private const int PriorityBoss = 0;
        private const int PriorityLuckyChest = 1;
        private const int PriorityMagnet = 2;
        private const int PriorityHealMeat = 3;
        private const int PrioritySupplyCrate = 4;

        private struct IndicatorCandidate
        {
            public Vector2 worldPos;
            public int priority;
            public float sqrDist;
            public Color color;
        }

        [Header("UI & Camera References")]
        [SerializeField] private RectTransform indicatorContainer;
        [SerializeField] private Image[] arrowPool;
        [SerializeField] private Camera gameplayCamera;
        [SerializeField] private PoolManager poolManager;

        [Header("Screen Edge Padding (Canvas Units)")]
        [SerializeField] private float sideEdgePadding = 46f;
        [SerializeField] private float topEdgePadding = 188f;
        [SerializeField] private float bottomEdgePadding = 112f;
        [SerializeField] private float viewportOnScreenMargin = 0.03f;

        [Header("Arrow Orientation & Colors")]
        [Tooltip("Angle offset in degrees applied to Atan2(y,x): -90 if arrow sprite points UP, 0 if arrow sprite points RIGHT.")]
        [SerializeField] private float arrowSpriteAngleOffset = -90f;
        [SerializeField] private Color bossColor = new Color(1.00f, 0.22f, 0.22f, 1f);
        [SerializeField] private Color luckyChestColor = new Color(1.00f, 0.84f, 0.18f, 1f);
        [SerializeField] private Color screenMagnetColor = new Color(0.20f, 0.90f, 1.00f, 1f);
        [SerializeField] private Color healMeatColor = new Color(0.24f, 0.92f, 0.44f, 1f);
        [SerializeField] private Color supplyCrateColor = new Color(1.00f, 0.56f, 0.16f, 1f);

        private readonly IndicatorCandidate[] _candidates = new IndicatorCandidate[MaxCandidates];
        private RectTransform[] _arrowRects;
        private int _activeIndicatorCount;

        public int ActiveIndicatorCount => _activeIndicatorCount;

        private void Awake()
        {
            CacheArrowRects();
            HideAllArrows();
        }

        private void OnDisable()
        {
            HideAllArrows();
        }

        public void SetupReferences(RectTransform container, Image[] pool, Camera cam)
        {
            indicatorContainer = container;
            arrowPool = pool;
            gameplayCamera = cam;

            CacheArrowRects();
            HideAllArrows();
        }

        public void SetupPoolManager(PoolManager pool)
        {
            poolManager = pool;
        }

        public void SetArrowSpriteAngleOffset(float angleOffsetDegrees)
        {
            arrowSpriteAngleOffset = angleOffsetDegrees;
        }

        private void LateUpdate()
        {
            if (indicatorContainer == null || arrowPool == null || arrowPool.Length == 0)
            {
                return;
            }

            IPlayerContext player = GameServices.Player;
            if (player == null || !player.IsAlive)
            {
                if (_activeIndicatorCount > 0)
                {
                    HideAllArrows();
                }
                return;
            }

            if (Time.timeScale <= 0f)
            {
                return;
            }

            Camera cam = ResolveCamera();
            PoolManager pool = ResolvePoolManager();
            if (cam == null || pool == null)
            {
                if (_activeIndicatorCount > 0)
                {
                    HideAllArrows();
                }
                return;
            }

            Vector2 playerPos = player.Position;
            int candidateCount = 0;

            // 1. Scan active bosses (highest priority)
            int enemyCount = pool.ActiveEnemyCount;
            for (int i = 0; i < enemyCount; i++)
            {
                EnemyController enemy = pool.GetActiveEnemy(i);
                if (enemy == null || !enemy.IsAlive || !enemy.IsBoss)
                {
                    continue;
                }

                TryAddOffscreenCandidate(cam, enemy.WorldPosition, playerPos, PriorityBoss, bossColor, ref candidateCount);
            }

            // 2. Scan active key pickups (LuckyChest, ScreenMagnet, HealMeat)
            int pickupCount = pool.ActivePickupCount;
            for (int i = 0; i < pickupCount; i++)
            {
                PickupItem pickup = pool.GetActivePickup(i);
                if (pickup == null || !pickup.isActiveAndEnabled)
                {
                    continue;
                }

                int priority;
                Color color;
                switch (pickup.Kind)
                {
                    case PickupKind.LuckyChest:
                        priority = PriorityLuckyChest;
                        color = luckyChestColor;
                        break;
                    case PickupKind.ScreenMagnet:
                        priority = PriorityMagnet;
                        color = screenMagnetColor;
                        break;
                    case PickupKind.HealMeat:
                        priority = PriorityHealMeat;
                        color = healMeatColor;
                        break;
                    default:
                        continue;
                }

                TryAddOffscreenCandidate(cam, pickup.WorldPosition, playerPos, priority, color, ref candidateCount);
            }

            // 3. Scan active supply crates
            int crateCount = pool.ActiveSupplyCrateCount;
            for (int i = 0; i < crateCount; i++)
            {
                SupplyCrate crate = pool.GetActiveSupplyCrate(i);
                if (crate == null || !crate.IsAlive)
                {
                    continue;
                }

                TryAddOffscreenCandidate(cam, crate.WorldPosition, playerPos, PrioritySupplyCrate, supplyCrateColor, ref candidateCount);
            }

            if (candidateCount == 0)
            {
                if (_activeIndicatorCount > 0)
                {
                    HideAllArrows();
                }
                return;
            }

            SortCandidates(candidateCount);

            int maxToShow = Mathf.Min(MaxActiveIndicators, arrowPool.Length);
            int showCount = Mathf.Min(maxToShow, candidateCount);
            _activeIndicatorCount = showCount;

            Rect containerRect = indicatorContainer.rect;
            float minX = containerRect.xMin + sideEdgePadding;
            float maxX = containerRect.xMax - sideEdgePadding;
            float minY = containerRect.yMin + bottomEdgePadding;
            float maxY = containerRect.yMax - topEdgePadding;

            float centerX = (minX + maxX) * 0.5f;
            float centerY = (minY + maxY) * 0.5f;
            float extX = Mathf.Max(16f, (maxX - minX) * 0.5f);
            float extY = Mathf.Max(16f, (maxY - minY) * 0.5f);

            Vector3 camWorldPos = cam.transform.position;
            Vector2 camPos2D = new Vector2(camWorldPos.x, camWorldPos.y);
            float bossPulse = 1.05f + 0.14f * Mathf.Sin(Time.unscaledTime * 7.5f);

            if (_arrowRects == null || _arrowRects.Length != arrowPool.Length)
            {
                CacheArrowRects();
            }

            for (int i = 0; i < arrowPool.Length; i++)
            {
                Image arrow = arrowPool[i];
                if (arrow == null)
                {
                    continue;
                }

                if (i >= showCount)
                {
                    if (arrow.gameObject.activeSelf)
                    {
                        arrow.gameObject.SetActive(false);
                    }
                    continue;
                }

                IndicatorCandidate cand = _candidates[i];
                Vector2 delta = cand.worldPos - camPos2D;
                float magSq = delta.sqrMagnitude;
                Vector2 dir = magSq > 0.0001f ? delta / Mathf.Sqrt(magSq) : Vector2.up;

                float absX = Mathf.Abs(dir.x);
                float absY = Mathf.Abs(dir.y);
                float scaleX = absX > 0.0001f ? extX / absX : float.MaxValue;
                float scaleY = absY > 0.0001f ? extY / absY : float.MaxValue;
                float edgeScale = Mathf.Min(scaleX, scaleY);

                Vector2 anchoredPos = new Vector2(centerX + dir.x * edgeScale, centerY + dir.y * edgeScale);
                float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + arrowSpriteAngleOffset;

                if (!arrow.gameObject.activeSelf)
                {
                    arrow.gameObject.SetActive(true);
                }

                arrow.color = cand.color;

                RectTransform rt = _arrowRects[i];
                if (rt != null)
                {
                    rt.anchoredPosition = anchoredPos;
                    rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                    float scale = cand.priority == PriorityBoss ? bossPulse : 1f;
                    rt.localScale = new Vector3(scale, scale, 1f);
                }
            }
        }

        private void TryAddOffscreenCandidate(
            Camera cam,
            Vector2 worldPos,
            Vector2 playerPos,
            int priority,
            Color color,
            ref int candidateCount)
        {
            Vector3 vp = cam.WorldToViewportPoint(new Vector3(worldPos.x, worldPos.y, 0f));
            float margin = viewportOnScreenMargin;
            if (vp.z > 0f
                && vp.x >= margin && vp.x <= 1f - margin
                && vp.y >= margin && vp.y <= 1f - margin)
            {
                return;
            }

            Vector2 diff = worldPos - playerPos;
            float sqrDist = diff.sqrMagnitude;

            if (candidateCount < MaxCandidates)
            {
                _candidates[candidateCount++] = new IndicatorCandidate
                {
                    worldPos = worldPos,
                    priority = priority,
                    sqrDist = sqrDist,
                    color = color
                };
                return;
            }

            // Replace worst existing candidate if this one has strictly higher priority or is closer at same priority.
            int worstIdx = -1;
            int worstPriority = priority;
            float worstDist = sqrDist;
            for (int i = 0; i < MaxCandidates; i++)
            {
                IndicatorCandidate existing = _candidates[i];
                if (existing.priority > worstPriority || (existing.priority == worstPriority && existing.sqrDist > worstDist))
                {
                    worstIdx = i;
                    worstPriority = existing.priority;
                    worstDist = existing.sqrDist;
                }
            }

            if (worstIdx >= 0)
            {
                _candidates[worstIdx] = new IndicatorCandidate
                {
                    worldPos = worldPos,
                    priority = priority,
                    sqrDist = sqrDist,
                    color = color
                };
            }
        }

        private void SortCandidates(int count)
        {
            for (int i = 1; i < count; i++)
            {
                IndicatorCandidate key = _candidates[i];
                int j = i - 1;
                while (j >= 0 && IsWorseThan(_candidates[j], key))
                {
                    _candidates[j + 1] = _candidates[j];
                    j--;
                }
                _candidates[j + 1] = key;
            }
        }

        private static bool IsWorseThan(in IndicatorCandidate a, in IndicatorCandidate b)
        {
            if (a.priority != b.priority)
            {
                return a.priority > b.priority;
            }
            return a.sqrDist > b.sqrDist;
        }

        private void CacheArrowRects()
        {
            if (arrowPool == null)
            {
                _arrowRects = null;
                return;
            }

            _arrowRects = new RectTransform[arrowPool.Length];
            for (int i = 0; i < arrowPool.Length; i++)
            {
                _arrowRects[i] = arrowPool[i] != null ? arrowPool[i].rectTransform : null;
            }
        }

        private void HideAllArrows()
        {
            _activeIndicatorCount = 0;
            if (arrowPool == null)
            {
                return;
            }

            for (int i = 0; i < arrowPool.Length; i++)
            {
                if (arrowPool[i] != null && arrowPool[i].gameObject.activeSelf)
                {
                    arrowPool[i].gameObject.SetActive(false);
                }
            }
        }

        private Camera ResolveCamera()
        {
            if (gameplayCamera != null)
            {
                return gameplayCamera;
            }

            if (GameServices.CombatWorld != null && GameServices.CombatWorld.GameplayCamera != null)
            {
                gameplayCamera = GameServices.CombatWorld.GameplayCamera;
                return gameplayCamera;
            }

            gameplayCamera = Camera.main;
            return gameplayCamera;
        }

        private PoolManager ResolvePoolManager()
        {
            if (poolManager != null)
            {
                return poolManager;
            }

            if (GameServices.CombatWorld is PoolManager pm)
            {
                poolManager = pm;
                return poolManager;
            }

            return null;
        }
    }
}
