using System.Collections.Generic;
using UnityEngine;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Zero-GC smooth pop-in animation for modals and popups on OnEnable() / PlayShowAnimation().
    /// Runs on Time.unscaledDeltaTime (works while Time.timeScale == 0f) and unregisters once settled
    /// at 1.0f so idle open modals cost ZERO CPU.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModernModalAnimator : MonoBehaviour
    {
        private const float DefaultDuration = 0.18f;
        private const float DefaultStartScale = 0.92f;
        private const float BackOvershoot = 1.15f;

        private static readonly List<ModernModalAnimator> s_active = new List<ModernModalAnimator>(8);
        private static bool s_hooked;

        [SerializeField] private RectTransform targetPanel;
        [SerializeField] private CanvasGroup targetCanvasGroup;
        [SerializeField] private float duration = DefaultDuration;
        [SerializeField] private float startScale = DefaultStartScale;

        private Transform _resolvedScaleTransform;
        private Vector3 _baseScale = Vector3.one;
        private bool _hasBaseScale;
        private bool _isRegistered;
        private float _elapsed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            if (s_hooked)
            {
                Canvas.willRenderCanvases -= TickAllActive;
                s_hooked = false;
            }

            s_active.Clear();
        }

        private void Awake()
        {
            ResolveTargets();
        }

        private void OnEnable()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            PlayShowAnimation();
        }

        private void OnDisable()
        {
            UnregisterActive();
            ApplySettledState();
        }

        private void OnDestroy()
        {
            UnregisterActive();
        }

        /// <summary>
        /// Optionally assigns explicit panel RectTransform and CanvasGroup targets.
        /// Null parameters default to this GameObject's own RectTransform / CanvasGroup.
        /// </summary>
        public void SetupTarget(RectTransform panelToScale, CanvasGroup groupToFade)
        {
            targetPanel = panelToScale;
            targetCanvasGroup = groupToFade;
            _hasBaseScale = false;
            ResolveTargets();
        }

        /// <summary>
        /// Triggers (or restarts) the zero-GC unscaled pop-in animation immediately.
        /// Safe to call even if the modal is already active (e.g. queued level-ups).
        /// </summary>
        public void PlayShowAnimation()
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
            {
                return;
            }

            ResolveTargets();
            _elapsed = 0f;

            if (targetCanvasGroup != null)
            {
                targetCanvasGroup.alpha = 0f;
                targetCanvasGroup.interactable = true;
                targetCanvasGroup.blocksRaycasts = true;
            }

            if (_resolvedScaleTransform != null)
            {
                float initial = Mathf.Clamp(startScale, 0.5f, 1f);
                _resolvedScaleTransform.localScale = new Vector3(
                    _baseScale.x * initial,
                    _baseScale.y * initial,
                    _baseScale.z);
            }

            RegisterActive();
        }

        private void ResolveTargets()
        {
            if (targetPanel != null)
            {
                _resolvedScaleTransform = targetPanel;
            }
            else if (_resolvedScaleTransform == null)
            {
                _resolvedScaleTransform = transform;
            }

            if (targetCanvasGroup == null)
            {
                TryGetComponent(out targetCanvasGroup);
            }

            if (!_hasBaseScale && _resolvedScaleTransform != null)
            {
                Vector3 current = _resolvedScaleTransform.localScale;
                _baseScale = current.sqrMagnitude > 0.0001f ? current : Vector3.one;
                _hasBaseScale = true;
            }
        }

        private void ApplySettledState()
        {
            if (targetCanvasGroup != null)
            {
                targetCanvasGroup.alpha = 1f;
                targetCanvasGroup.interactable = true;
                targetCanvasGroup.blocksRaycasts = true;
            }

            if (_hasBaseScale && _resolvedScaleTransform != null)
            {
                _resolvedScaleTransform.localScale = _baseScale;
            }
        }

        private void RegisterActive()
        {
            if (_isRegistered)
            {
                return;
            }

            _isRegistered = true;
            s_active.Add(this);

            if (!s_hooked)
            {
                Canvas.willRenderCanvases += TickAllActive;
                s_hooked = true;
            }
        }

        private void UnregisterActive()
        {
            if (!_isRegistered)
            {
                return;
            }

            _isRegistered = false;
            int idx = s_active.IndexOf(this);
            if (idx >= 0)
            {
                int last = s_active.Count - 1;
                s_active[idx] = s_active[last];
                s_active.RemoveAt(last);
            }

            if (s_active.Count == 0 && s_hooked)
            {
                Canvas.willRenderCanvases -= TickAllActive;
                s_hooked = false;
            }
        }

        private static void TickAllActive()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (dt > 0.05f)
            {
                dt = 0.05f;
            }

            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                ModernModalAnimator item = s_active[i];
                if (item == null || !item.isActiveAndEnabled)
                {
                    if (item != null)
                    {
                        item._isRegistered = false;
                    }

                    int last = s_active.Count - 1;
                    s_active[i] = s_active[last];
                    s_active.RemoveAt(last);
                    continue;
                }

                if (!item.StepAnimation(dt))
                {
                    item._isRegistered = false;
                    int last = s_active.Count - 1;
                    s_active[i] = s_active[last];
                    s_active.RemoveAt(last);
                }
            }

            if (s_active.Count == 0 && s_hooked)
            {
                Canvas.willRenderCanvases -= TickAllActive;
                s_hooked = false;
            }
        }

        private bool StepAnimation(float dt)
        {
            _elapsed += dt;
            float animDuration = duration > 0.01f ? duration : DefaultDuration;
            float t = Mathf.Clamp01(_elapsed / animDuration);

            // Smooth ease-out cubic for alpha
            float inv = 1f - t;
            float alpha = 1f - (inv * inv * inv);

            if (targetCanvasGroup != null)
            {
                targetCanvasGroup.alpha = alpha;
            }

            // Smooth ease-out back curve for subtle, crisp modal pop
            if (_resolvedScaleTransform != null)
            {
                float p = t - 1f;
                float c3 = BackOvershoot + 1f;
                float scaleEase = 1f + (c3 * p * p * p) + (BackOvershoot * p * p);
                float initial = Mathf.Clamp(startScale, 0.5f, 1f);
                float scaleFactor = Mathf.LerpUnclamped(initial, 1f, scaleEase);

                _resolvedScaleTransform.localScale = new Vector3(
                    _baseScale.x * scaleFactor,
                    _baseScale.y * scaleFactor,
                    _baseScale.z);
            }

            if (t >= 1f)
            {
                ApplySettledState();
                return false;
            }

            return true;
        }
    }
}
