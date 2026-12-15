using UnityEngine;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Adjusts a full-screen RectTransform's anchors to match Screen.safeArea for notched mobile displays.
    /// Caches dimensions and safe area to guarantee zero mutations and zero GC allocations per frame.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        [SerializeField] private bool applyTop = true;
        [SerializeField] private bool applyBottom = true;
        [SerializeField] private bool applyLeft = true;
        [SerializeField] private bool applyRight = true;

        private RectTransform _rectTransform;
        private Rect _lastSafeArea;
        private int _lastWidth;
        private int _lastHeight;
        private bool _hasApplied;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            ApplySafeAreaIfChanged(true);
        }

        private void OnEnable()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }

            ApplySafeAreaIfChanged(true);
        }

        private void Update()
        {
            ApplySafeAreaIfChanged(false);
        }

        public void ForceRefresh()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }

            ApplySafeAreaIfChanged(true);
        }

        private void ApplySafeAreaIfChanged(bool force)
        {
            if (_rectTransform == null)
            {
                return;
            }

            int width = Screen.width;
            int height = Screen.height;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            Rect safeArea = Screen.safeArea;
            if (!force && _hasApplied &&
                safeArea == _lastSafeArea &&
                width == _lastWidth &&
                height == _lastHeight)
            {
                return;
            }

            _lastSafeArea = safeArea;
            _lastWidth = width;
            _lastHeight = height;
            _hasApplied = true;

            float invWidth = 1f / width;
            float invHeight = 1f / height;

            Vector2 anchorMin = new Vector2(
                applyLeft ? Mathf.Clamp01(safeArea.xMin * invWidth) : 0f,
                applyBottom ? Mathf.Clamp01(safeArea.yMin * invHeight) : 0f);

            Vector2 anchorMax = new Vector2(
                applyRight ? Mathf.Clamp01(safeArea.xMax * invWidth) : 1f,
                applyTop ? Mathf.Clamp01(safeArea.yMax * invHeight) : 1f);

            _rectTransform.anchorMin = anchorMin;
            _rectTransform.anchorMax = anchorMax;
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
