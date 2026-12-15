using TMPro;
using UnityEngine;
using SurvivorIO.Core;

namespace SurvivorIO.Weapons
{
    public sealed class FloatingDamageNumber : MonoBehaviour
    {
        [SerializeField] private TextMeshPro textMesh;
        [SerializeField] private float lifetime = 0.65f;
        [SerializeField] private float floatUpSpeed = 1.65f;
        [SerializeField] private float horizontalJitter = 0.35f;
        [SerializeField] private Color normalColor = Color.white;
        [SerializeField] private Color critColor = new Color(1f, 0.82f, 0.18f, 1f);
        [SerializeField] private Color healColor = new Color(0.28f, 1f, 0.42f, 1f);
        [SerializeField] private Color playerDamageColor = new Color(1f, 0.24f, 0.24f, 1f);

        private readonly char[] charBuffer = new char[16];

        private DamageNumberManager owner;
        private float elapsed;
        private float baseScale = 1f;
        private Vector3 velocity;
        private Color startColor = Color.white;
        private bool isActive;

        public void SetupReferences(TextMeshPro tmp)
        {
            textMesh = tmp;
        }

        private void Awake()
        {
            if (textMesh == null)
            {
                textMesh = GetComponentInChildren<TextMeshPro>();
            }
        }

        public void Play(DamageNumberManager manager, Vector2 worldPos, int amount, bool isCrit, bool isHeal)
        {
            owner = manager;
            elapsed = 0f;
            isActive = true;

            float jx = Random.Range(-horizontalJitter, horizontalJitter);
            float jy = Random.Range(0.15f, 0.4f);
            transform.position = new Vector3(worldPos.x + jx, worldPos.y + jy, 0f);
            velocity = new Vector3(jx * 0.6f, floatUpSpeed * (isCrit ? 1.2f : 1f), 0f);

            int length = isHeal
                ? FastCharFormatter.WritePrefixInt(charBuffer, "+", Mathf.Abs(amount))
                : FastCharFormatter.WriteInt(charBuffer, 0, amount);

            if (textMesh != null)
            {
                textMesh.SetCharArray(charBuffer, 0, length);
                startColor = isHeal
                    ? healColor
                    : (amount < 0 ? playerDamageColor : (isCrit ? critColor : normalColor));
                textMesh.color = startColor;
            }

            baseScale = isCrit ? 1.32f : (isHeal ? 1.1f : 1.0f);
            transform.localScale = new Vector3(baseScale * 0.65f, baseScale * 0.65f, 1f);
        }

        public void OnReleased()
        {
            isActive = false;
            owner = null;
        }

        private void Update()
        {
            if (!isActive || Time.timeScale <= 0f)
            {
                return;
            }

            float dt = Time.deltaTime;
            elapsed += dt;
            float duration = lifetime > 0.05f ? lifetime : 0.65f;
            float t = Mathf.Clamp01(elapsed / duration);

            float speedDecay = 1f - t * 0.65f;
            Vector3 pos = transform.position;
            pos.x += velocity.x * speedDecay * dt;
            pos.y += velocity.y * speedDecay * dt;
            transform.position = pos;

            float scaleMul;
            if (t < 0.18f)
            {
                scaleMul = Mathf.Lerp(0.65f, 1.18f, t / 0.18f);
            }
            else if (t < 0.35f)
            {
                scaleMul = Mathf.Lerp(1.18f, 1.0f, (t - 0.18f) / 0.17f);
            }
            else
            {
                scaleMul = 1.0f;
            }

            float finalScale = baseScale * scaleMul;
            transform.localScale = new Vector3(finalScale, finalScale, 1f);

            if (textMesh != null && t > 0.6f)
            {
                Color c = startColor;
                c.a = Mathf.Lerp(1f, 0f, (t - 0.6f) / 0.4f);
                textMesh.color = c;
            }

            if (elapsed >= duration)
            {
                isActive = false;
                if (owner != null)
                {
                    owner.Release(this);
                }
                else
                {
                    gameObject.SetActive(false);
                }
            }
        }
    }
}
