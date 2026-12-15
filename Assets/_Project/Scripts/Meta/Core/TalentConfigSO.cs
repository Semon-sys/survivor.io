using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    [CreateAssetMenu(fileName = "TalentConfig", menuName = "SurvivorIO/Meta/Talent Config")]
    public class TalentConfigSO : ScriptableObject
    {
        public string talentId;
        public string displayName;
        [TextArea] public string description;
        public TalentStatType statType;
        public int requiredAccountLevel = 1;
        public int maxLevel = 20;
        public int baseGoldCost = 200;
        public int goldCostPerLevel = 150;
        public float valuePerLevel = 10f;
    }
}
