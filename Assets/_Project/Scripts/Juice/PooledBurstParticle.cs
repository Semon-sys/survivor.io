using UnityEngine;

namespace SurvivorIO.Juice
{
    /// <summary>
    /// Lightweight pooled SpriteRenderer burst spark. Launches with velocity,
    /// decelerates smoothly, shrinks, and fades out over its lifetime before returning to CombatJuiceManager.
    /// Zero GC allocations in Update().
    /// </summary>
    public sealed class PooledBurstParticle : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float drag = 6.5f;
        [SerializeField] private float defaultDuration = 0.28f;

        private static Sprite s_fallbackSparkSprite;

        private Transform _cachedTransform;
        private CombatJuiceManager _owner;
        private Vector2 _velocity;
        private Color _baseColor;
        private float _startScale;
        private float _duration;
        private float _elapsed;
        private float _spinSpeed;
        private bool _isActive;

        public void SetupReferences(SpriteRenderer sr)
        {
            spriteRenderer = sr;
        }

        private void Awake()
        {
            _cachedTransform = transform;
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
                if (spriteRenderer == null)
                {
                    spriteRenderer = GetComponentInChildren<SpriteRenderer>();
                }
            }

            EnsureFallbackSpriteIfMissing();
        }

        public void Launch(
            CombatJuiceManager owner,
            Vector2 startPos,
            Vector2 initialVelocity,
            Color color,
            float startScale,
            float duration = 0.28f)
        {
            if (_cachedTransform == null)
            {
                _cachedTransform = transform;
            }

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
            }

            EnsureFallbackSpriteIfMissing();

            _owner = owner;
            _velocity = initialVelocity;
            _baseColor = color;
            _startScale = Mathf.Max(0.08f, startScale);
            _duration = duration > 0.02f ? duration : defaultDuration;
            _elapsed = 0f;
            _spinSpeed = (initialVelocity.x >= 0f ? -1f : 1f) * 320f;

            _cachedTransform.position = new Vector3(startPos.x, startPos.y, 0f);
            float angle = initialVelocity.sqrMagnitude > 0.001f
                ? Mathf.Atan2(initialVelocity.y, initialVelocity.x) * Mathf.Rad2Deg
                : 0f;
            _cachedTransform.rotation = Quaternion.Euler(0f, 0f, angle);
            _cachedTransform.localScale = new Vector3(_startScale, _startScale, 1f);

            if (spriteRenderer != null)
            {
                spriteRenderer.color = _baseColor;
            }

            _isActive = true;
        }

        public void OnReleased()
        {
            _isActive = false;
            _owner = null;
            _elapsed = 0f;
            _velocity = Vector2.zero;
        }

        private void Update()
        {
            if (!_isActive || Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            _elapsed += dt;

            if (_elapsed >= _duration)
            {
                _isActive = false;
                if (_owner != null)
                {
                    _owner.ReleaseParticle(this);
                }
                else
                {
                    gameObject.SetActive(false);
                }
                return;
            }

            // Smooth velocity drag & position integration
            float damping = Mathf.Max(0f, 1f - drag * dt);
            _velocity.x *= damping;
            _velocity.y *= damping;

            Vector3 pos = _cachedTransform.position;
            pos.x += _velocity.x * dt;
            pos.y += _velocity.y * dt;
            _cachedTransform.position = pos;
            _cachedTransform.Rotate(0f, 0f, _spinSpeed * dt);

            float t = _elapsed / _duration;
            float scale = _startScale * (1f - t * t * 0.85f);
            _cachedTransform.localScale = new Vector3(scale, scale, 1f);

            if (spriteRenderer != null)
            {
                Color c = _baseColor;
                c.a = _baseColor.a * (1f - t);
                spriteRenderer.color = c;
            }
        }

        private void EnsureFallbackSpriteIfMissing()
        {
            if (spriteRenderer == null || spriteRenderer.sprite != null)
            {
                return;
            }

            if (s_fallbackSparkSprite == null)
            {
                const int size = 32;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "ProceduralSparkTex",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };

                Color32[] pixels = new Color32[size * size];
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float star = Mathf.Clamp01(1f - r);
                        float core = Mathf.Pow(star, 1.8f);
                        byte a = (byte)Mathf.RoundToInt(core * 255f);
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }

                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                s_fallbackSparkSprite = Sprite.Create(
                    tex,
                    new Rect(0f, 0f, size, size),
                    new Vector2(0.5f, 0.5f),
                    64f);
                s_fallbackSparkSprite.name = "ProceduralSparkSprite";
            }

            spriteRenderer.sprite = s_fallbackSparkSprite;
        }
    }
}
