using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Zero-GC springy press micro-animation for modern mobile UI buttons.
    /// Runs on Time.unscaledDeltaTime (works while Time.timeScale == 0f) and uses a shared
    /// Canvas.willRenderCanvases callback only while animating so idle buttons cost ZERO CPU.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModernButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private enum AnimPhase : byte
        {
            Idle = 0,
            Pressing = 1,
            Releasing = 2,
            Canceling = 3
        }

        private const float DefaultPressedScale = 0.94f;
        private const float DefaultOvershootScale = 1.02f;
        private const float DefaultPressDuration = 0.06f;
        private const float DefaultReleaseDuration = 0.12f;
        private const float DefaultCancelDuration = 0.10f;
        private const float OvershootSplit = 0.45f;

        private static readonly List<ModernButtonFeedback> s_active = new List<ModernButtonFeedback>(16);
        private static bool s_hooked;

        [SerializeField] private float pressedScale = DefaultPressedScale;
        [SerializeField] private float releaseOvershootScale = DefaultOvershootScale;
        [SerializeField] private float pressDuration = DefaultPressDuration;
        [SerializeField] private float releaseDuration = DefaultReleaseDuration;

        private Transform _cachedTransform;
        private Button _button;
        private Graphic _raycastGraphic;
        private Vector4 _originalRaycastPadding;
        private bool _hasExpandedPadding;
        private Vector3 _baseScale = Vector3.one;
        private bool _hasBaseScale;
        private bool _isRegistered;
        private bool _isPointerDown;

        private AnimPhase _phase = AnimPhase.Idle;
        private float _elapsed;
        private float _startScale = 1f;
        private float _currentScale = 1f;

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
            _cachedTransform = transform;
            TryGetComponent(out _button);
            ResolveRaycastGraphic();
            CaptureBaseScale();
        }

        private void OnDisable()
        {
            UnregisterActive();
            RestoreRaycastPadding();
            _isPointerDown = false;
            _phase = AnimPhase.Idle;
            _elapsed = 0f;
            _currentScale = 1f;

            if (_hasBaseScale && _cachedTransform != null)
            {
                _cachedTransform.localScale = _baseScale;
            }
        }

        private void OnDestroy()
        {
            RestoreRaycastPadding();
            UnregisterActive();
        }

        /// <summary>
        /// Optional runtime/editor configuration for custom press &amp; overshoot scale factors.
        /// </summary>
        public void SetupFeedback(float pressScaleFactor = DefaultPressedScale, float overshootScaleFactor = DefaultOvershootScale)
        {
            pressedScale = Mathf.Clamp(pressScaleFactor, 0.80f, 1f);
            releaseOvershootScale = Mathf.Clamp(overshootScaleFactor, 1f, 1.12f);
        }

        /// <summary>
        /// Captures the current localScale as the resting base scale (useful if resized dynamically).
        /// </summary>
        public void CaptureBaseScale()
        {
            if (_cachedTransform == null)
            {
                _cachedTransform = transform;
            }

            Vector3 current = _cachedTransform.localScale;
            _baseScale = current.sqrMagnitude > 0.0001f ? current : Vector3.one;
            _hasBaseScale = true;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!Application.isPlaying || !IsButtonInteractable())
            {
                return;
            }

            if (!_hasBaseScale)
            {
                CaptureBaseScale();
            }

            _isPointerDown = true;
            ExpandRaycastPaddingForPress();
            _startScale = _currentScale;
            _elapsed = 0f;
            _phase = AnimPhase.Pressing;
            RegisterActive();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_isPointerDown)
            {
                return;
            }

            _isPointerDown = false;
            RestoreRaycastPadding();
            _startScale = _currentScale;
            _elapsed = 0f;
            _phase = AnimPhase.Releasing;
            RegisterActive();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!_isPointerDown)
            {
                return;
            }

            _isPointerDown = false;
            RestoreRaycastPadding();
            _startScale = _currentScale;
            _elapsed = 0f;
            _phase = AnimPhase.Canceling;
            RegisterActive();
        }

        private void ResolveRaycastGraphic()
        {
            if (_button != null && _button.targetGraphic != null)
            {
                _raycastGraphic = _button.targetGraphic;
                return;
            }

            if (_raycastGraphic == null)
            {
                TryGetComponent(out _raycastGraphic);
            }
        }

        /// <summary>
        /// Temporarily expands raycastPadding while the button is scaled down on press so
        /// edge-pivoted buttons (e.g. Shop bundle ActionButtons with pivot x=1) never shrink
        /// away from the pointer and swallow OnPointerClick.
        /// </summary>
        private void ExpandRaycastPaddingForPress()
        {
            ResolveRaycastGraphic();
            if (_raycastGraphic == null || _hasExpandedPadding)
            {
                return;
            }

            _originalRaycastPadding = _raycastGraphic.raycastPadding;
            _raycastGraphic.raycastPadding = new Vector4(
                _originalRaycastPadding.x - 20f,
                _originalRaycastPadding.y - 12f,
                _originalRaycastPadding.z - 20f,
                _originalRaycastPadding.w - 12f);
            _hasExpandedPadding = true;
        }

        private void RestoreRaycastPadding()
        {
            if (!_hasExpandedPadding)
            {
                return;
            }

            _hasExpandedPadding = false;
            if (_raycastGraphic != null)
            {
                _raycastGraphic.raycastPadding = _originalRaycastPadding;
            }
        }

        private bool IsButtonInteractable()
        {
            if (_button == null)
            {
                TryGetComponent(out _button);
            }

            return _button == null || _button.interactable;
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

            // Clamp large frame hitches so spring never teleports awkwardly
            if (dt > 0.05f)
            {
                dt = 0.05f;
            }

            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                ModernButtonFeedback item = s_active[i];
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

        /// <summary>
        /// Advances the active micro-animation. Returns true while still animating, false when at rest.
        /// </summary>
        private bool StepAnimation(float dt)
        {
            if (_cachedTransform == null)
            {
                return false;
            }

            _elapsed += dt;

            switch (_phase)
            {
                case AnimPhase.Pressing:
                {
                    float duration = pressDuration > 0.005f ? pressDuration : DefaultPressDuration;
                    float t = Mathf.Clamp01(_elapsed / duration);
                    float inv = 1f - t;
                    float eased = 1f - (inv * inv);
                    _currentScale = Mathf.LerpUnclamped(_startScale, pressedScale, eased);
                    ApplyCurrentScale();

                    if (t >= 1f)
                    {
                        _currentScale = pressedScale;
                        ApplyCurrentScale();
                        _phase = AnimPhase.Idle;
                        return false;
                    }

                    return true;
                }

                case AnimPhase.Releasing:
                {
                    float duration = releaseDuration > 0.005f ? releaseDuration : DefaultReleaseDuration;
                    float t = Mathf.Clamp01(_elapsed / duration);

                    if (t < OvershootSplit)
                    {
                        float subT = t / OvershootSplit;
                        float inv = 1f - subT;
                        float eased = 1f - (inv * inv);
                        _currentScale = Mathf.LerpUnclamped(_startScale, releaseOvershootScale, eased);
                    }
                    else
                    {
                        float subT = (t - OvershootSplit) / (1f - OvershootSplit);
                        float inv = 1f - subT;
                        float eased = 1f - (inv * inv * inv);
                        _currentScale = Mathf.LerpUnclamped(releaseOvershootScale, 1f, eased);
                    }

                    ApplyCurrentScale();

                    if (t >= 1f)
                    {
                        _currentScale = 1f;
                        ApplyCurrentScale();
                        _phase = AnimPhase.Idle;
                        return false;
                    }

                    return true;
                }

                case AnimPhase.Canceling:
                {
                    float t = Mathf.Clamp01(_elapsed / DefaultCancelDuration);
                    float inv = 1f - t;
                    float eased = 1f - (inv * inv);
                    _currentScale = Mathf.LerpUnclamped(_startScale, 1f, eased);
                    ApplyCurrentScale();

                    if (t >= 1f)
                    {
                        _currentScale = 1f;
                        ApplyCurrentScale();
                        _phase = AnimPhase.Idle;
                        return false;
                    }

                    return true;
                }

                default:
                    return false;
            }
        }

        private void ApplyCurrentScale()
        {
            _cachedTransform.localScale = new Vector3(
                _baseScale.x * _currentScale,
                _baseScale.y * _currentScale,
                _baseScale.z);
        }
    }
}
