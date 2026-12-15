using UnityEngine;

namespace SurvivorIO.Core
{
    [CreateAssetMenu(fileName = "WeaponData", menuName = "SurvivorIO/Weapon Data")]
    public class WeaponDataSO : ScriptableObject
    {
        public WeaponId id;
        public string displayName;
        public string evoDisplayName;
        [TextArea] public string description;
        [TextArea] public string evoDescription;
        public Sprite icon;
        public Sprite evoIcon;
        public Sprite projectileSprite;
        public Sprite evoProjectileSprite;
        public GameObject projectilePrefab;
        public PassiveId pairedPassive;
        public WeaponLevelStats[] levelStats = new WeaponLevelStats[5];
        public WeaponLevelStats evoStats;

        public WeaponLevelStats GetStats(int level, bool isEvolved)
        {
            if (isEvolved)
            {
                return evoStats;
            }

            if (levelStats == null || levelStats.Length == 0)
            {
                return default;
            }

            int idx = Mathf.Clamp(level - 1, 0, levelStats.Length - 1);
            return levelStats[idx];
        }
    }
}
