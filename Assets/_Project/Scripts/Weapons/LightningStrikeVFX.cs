using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class LightningStrikeVFX : MonoBehaviour, IPoolable
    {
        private const float MaxBoltScale = 1.90f;

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float totalDuration = 0.32f;
        [SerializeField] private float verticalOffset = 0.65f;

        private ICombatWorld world;
        private float elapsed;
        private float baseScale = 1f;
        private Color baseColor = Color.white;
        private bool isActive;

        public int PoolKey { get; set; }

        public void SetupReferences(SpriteRenderer renderer)
        {
            spriteRenderer = renderer;
        }

        private void Awake()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }
        }

        public void OnSpawnFromPool()
        {
            elapsed = 0f;
            baseScale = 1f;
            isActive = false;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
        }

        public void OnReturnToPool()
        {
            elapsed = 0f;
            baseScale = 1f;
            isActive = false;
            transform.localScale = Vector3.one;
            transform.rotation = Quaternion.identity;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
            world = null;
        }

        public void Play(ICombatWorld combatWorld, Vector2 strikeWorldPos, float scale, Sprite boltSprite, bool isEvolved)
        {
            world = combatWorld;
            baseScale = Mathf.Clamp(scale, 0.45f, MaxBoltScale);
            elapsed = 0f;
            isActive = true;

            transform.position = new Vector3(strikeWorldPos.x, strikeWorldPos.y + verticalOffset * baseScale, 0f);
            transform.rotation = Quaternion.identity;
            transform.localScale = new Vector3(baseScale * 1.35f, baseScale * 1.15f, 1f);

            if (spriteRenderer != null)
            {
                if (boltSprite != null)
                {
                    spriteRenderer.sprite = boltSprite;
                }

                baseColor = isEvolved
                    ? new Color(1f, 0.92f, 0.45f, 1f)
                    : new Color(0.8f, 0.96f, 1f, 1f);
                spriteRenderer.color = Color.white;
            }
        }

        private void Update()
        {
            if (!isActive || Time.timeScale <= 0f)
            {
                return;
            }

            elapsed += Time.deltaTime;
            float duration = totalDuration > 0.01f ? totalDuration : 0.28f;
            float t = Mathf.Clamp01(elapsed / duration);

            float scaleX = t < 0.25f
                ? Mathf.Lerp(1.35f, 1.0f, t / 0.25f)
                : Mathf.Lerp(1.0f, 0.42f, (t - 0.25f) / 0.75f);
            float scaleY = t < 0.25f
                ? Mathf.Lerp(1.15f, 1.05f, t / 0.25f)
                : 1.05f;
            transform.localScale = new Vector3(baseScale * scaleX, baseScale * scaleY, 1f);

            if (spriteRenderer != null)
            {
                Color c;
                if (t < 0.2f)
                {
                    c = Color.white;
                }
                else
                {
                    float fadeT = (t - 0.2f) / 0.8f;
                    c = Color.Lerp(Color.white, baseColor, Mathf.Clamp01(fadeT * 2f));
                    c.a = 1f - fadeT;
                }
                spriteRenderer.color = c;
            }

            if (elapsed >= duration)
            {
                isActive = false;
                if (world != null)
                {
                    world.ReleasePooled(gameObject);
                }
                else
                {
                    gameObject.SetActive(false);
                }
            }
        }
    }
}
