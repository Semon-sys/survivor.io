using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    [CreateAssetMenu(fileName = "MissionConfig", menuName = "SurvivorIO/Meta/Mission Config")]
    public class MissionConfigSO : ScriptableObject
    {
        public string missionId;
        public string title;
        public bool isWeekly;
        public MissionType missionType;
        public int targetCount = 1;
        public int activityPoints = 20;
        public int goldReward = 200;
        public int gemReward = 20;
    }
}
