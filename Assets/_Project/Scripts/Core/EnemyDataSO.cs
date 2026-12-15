using UnityEngine;

namespace SurvivorIO.Core
{
    [CreateAssetMenu(fileName = "EnemyData", menuName = "SurvivorIO/Enemy Data")]
    public class EnemyDataSO : ScriptableObject
    {
        public EnemyArchetype archetype;
        public string displayName;
        public Sprite sprite;
        public GameObject prefab;
        public Color tint = Color.white;
        public float visualScale = 1f;
        public float maxHp = 30f;
        public float moveSpeed = 2.4f;
        public float contactDamage = 8f;
        public float knockbackResistance = 0f;
        public float colliderRadius = 0.42f;
        public int xpValue = 5;
        public XPGemTier xpTier = XPGemTier.Small;
        [Range(0f, 1f)] public float pickupDropChance = 0.02f;
        public bool isElite;
        public bool isBoss;
    }
}
