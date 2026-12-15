using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using SurvivorIO.Core;

namespace SurvivorIO.Player
{
    /// <summary>
    /// Floating touch/mouse joystick attached to a transparent full lower-screen UI Image.
    /// Appears where the player presses down and supports WASD/Arrow keyboard fallback in Editor/PC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FloatingJoystick : MonoBehaviour, IInputProvider, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private const int NoPointerId = int.MinValue;

        [Header("UI References")]
        [SerializeField] private RectTransform joystickArea;
        [SerializeField] private RectTransform background;
        [SerializeField] private RectTransform handle;
        [SerializeField] private CanvasGroup visualsGroup;

        [Header("Tuning")]
        [SerializeField] private float maxRadius = 110f;
        [SerializeField, Range(0f, 0.5f)] private float deadZone = 0.08f;

        private Canvas cachedCanvas;
        private Camera uiCamera;
        private RectTransform positionSpace;

        private Vector2 moveInput;
        private Vector2 originLocalPos;
        private bool isPointerActive;
        private int activePointerId = NoPointerId;
        private bool visualsEnabled = true;

        public Vector2 MoveInput => moveInput;
        public bool IsPointerActive => isPointerActive;

        private void Awake()
        {
            GameServices.InputProvider = this;
            CacheCanvasReferences();
            ResetJoystick();
        }

        private void OnDisable()
        {
            ResetJoystick();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                ResetJoystick();
            }
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(GameServices.InputProvider, this))
            {
                GameServices.InputProvider = null;
            }
        }

        private void Update()
        {
            if (Time.timeScale <= 0f)
            {
                if (isPointerActive || moveInput.sqrMagnitude > 0f)
                {
                    ResetJoystick();
                }
                return;
            }

            if (isPointerActive)
            {
                return;
            }

            // Editor / PC keyboard fallback using Unity 6 New Input System (zero GC).
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                moveInput = Vector2.zero;
                return;
            }

            float x = 0f;
            float y = 0f;

            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) x += 1f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) x -= 1f;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) y += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) y -= 1f;

            if (x != 0f || y != 0f)
            {
                Vector2 kb = new Vector2(x, y);
                if (kb.sqrMagnitude > 1f)
                {
                    kb.Normalize();
                }
                moveInput = kb;
            }
            else
            {
                moveInput = Vector2.zero;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData == null || Time.timeScale <= 0f)
            {
                return;
            }

            if (isPointerActive && eventData.pointerId != activePointerId)
            {
                return;
            }

            if (positionSpace == null)
            {
                CacheCanvasReferences();
            }

            if (positionSpace == null)
            {
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    positionSpace,
                    eventData.position,
                    uiCamera,
                    out Vector2 localPoint))
            {
                return;
            }

            isPointerActive = true;
            activePointerId = eventData.pointerId;
            originLocalPos = localPoint;
            moveInput = Vector2.zero;

            if (background != null)
            {
                Vector3 bgLocal = background.localPosition;
                background.localPosition = new Vector3(localPoint.x, localPoint.y, bgLocal.z);
            }

            if (handle != null)
            {
                handle.anchoredPosition = Vector2.zero;
            }

            SetVisualsVisible(true);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null || !isPointerActive || eventData.pointerId != activePointerId)
            {
                return;
            }

            if (Time.timeScale <= 0f)
            {
                ResetJoystick();
                return;
            }

            if (positionSpace == null)
            {
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    positionSpace,
                    eventData.position,
                    uiCamera,
                    out Vector2 currentLocalPos))
            {
                return;
            }

            Vector2 delta = currentLocalPos - originLocalPos;
            float radius = Mathf.Max(1f, maxRadius);
            float magSq = delta.sqrMagnitude;
            float mag = magSq > 0.000001f ? Mathf.Sqrt(magSq) : 0f;

            Vector2 clamped = mag > radius ? delta * (radius / mag) : delta;
            if (handle != null)
            {
                handle.anchoredPosition = clamped;
            }

            float clampedMag = mag > radius ? radius : mag;
            float normalizedMag = clampedMag / radius;

            if (normalizedMag <= deadZone)
            {
                moveInput = Vector2.zero;
            }
            else
            {
                float invSpan = 1f / Mathf.Max(0.0001f, 1f - deadZone);
                float remapped = Mathf.Clamp01((normalizedMag - deadZone) * invSpan);
                Vector2 dir = clampedMag > 0.0001f ? clamped / clampedMag : Vector2.zero;
                moveInput = dir * remapped;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData == null || !isPointerActive || eventData.pointerId != activePointerId)
            {
                return;
            }

            ResetJoystick();
        }

        /// <summary>
        /// Programmatic wiring helper for scene assembly tools.
        /// </summary>
        public void SetupReferences(
            RectTransform area,
            RectTransform backgroundRect,
            RectTransform handleRect,
            CanvasGroup group,
            float radius = 110f,
            float deadzone = 0.08f)
        {
            joystickArea = area;
            background = backgroundRect;
            handle = handleRect;
            visualsGroup = group;
            maxRadius = Mathf.Max(1f, radius);
            deadZone = Mathf.Clamp(deadzone, 0f, 0.5f);

            CacheCanvasReferences();
            ResetJoystick();
        }

        private void CacheCanvasReferences()
        {
            if (joystickArea == null)
            {
                joystickArea = transform as RectTransform;
            }

            if (background != null && background.parent is RectTransform bgParent)
            {
                positionSpace = bgParent;
            }
            else
            {
                positionSpace = joystickArea;
            }

            cachedCanvas = GetComponentInParent<Canvas>();
            if (cachedCanvas != null)
            {
                Canvas root = cachedCanvas.rootCanvas;
                uiCamera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            }
            else
            {
                uiCamera = null;
            }
        }

        private void ResetJoystick()
        {
            isPointerActive = false;
            activePointerId = NoPointerId;
            moveInput = Vector2.zero;

            if (handle != null)
            {
                handle.anchoredPosition = Vector2.zero;
            }

            SetVisualsVisible(false);
        }

        /// <summary>
        /// Allows Settings to toggle on-screen virtual joystick visuals while keeping touch drag active.
        /// </summary>
        public void SetVisualsEnabled(bool enabled)
        {
            visualsEnabled = enabled;
            if (!visualsEnabled)
            {
                SetVisualsVisible(false);
            }
            else if (isPointerActive)
            {
                SetVisualsVisible(true);
            }
        }

        private void SetVisualsVisible(bool visible)
        {
            if (!visualsEnabled)
            {
                visible = false;
            }
            if (visualsGroup != null)
            {
                if (visible && !visualsGroup.gameObject.activeSelf)
                {
                    visualsGroup.gameObject.SetActive(true);
                }

                visualsGroup.alpha = visible ? 1f : 0f;
                if (visualsGroup.gameObject != gameObject)
                {
                    visualsGroup.blocksRaycasts = false;
                    visualsGroup.interactable = false;
                }
                return;
            }

            if (background != null && background.gameObject.activeSelf != visible)
            {
                background.gameObject.SetActive(visible);
            }
        }
    }
}
