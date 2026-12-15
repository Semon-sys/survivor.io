using UnityEngine;

namespace SurvivorIO.Core
{
    [CreateAssetMenu(fileName = "PassiveData", menuName = "SurvivorIO/Passive Data")]
    public class PassiveDataSO : ScriptableObject
    {
        public PassiveId id;
        public string displayName;
        [TextArea] public string description;
        public Sprite icon;
        public WeaponId pairedWeapon;
        public PassiveLevelStats[] levelStats = new PassiveLevelStats[5];

        public PassiveLevelStats GetStats(int level)
        {
            if (levelStats == null || levelStats.Length == 0)
            {
                return default;
            }

            int idx = Mathf.Clamp(level - 1, 0, levelStats.Length - 1);
            return levelStats[idx];
        }
    }
}
