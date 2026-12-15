using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    [CreateAssetMenu(fileName = "ChapterConfig", menuName = "SurvivorIO/Meta/Chapter Config")]
    public class ChapterConfigSO : ScriptableObject
    {
        public int chapterIndex = 1;
        public string chapterName = "Urban Outskirts";
        [TextArea] public string subtitle = "Survive the first outbreak wave.";
        public int energyCost = 5;
        public float difficultyHpMult = 1.0f;
        public float difficultySpeedMult = 1.0f;
        public float rewardMultiplier = 1.0f;
        public int baseGoldReward = 450;
        public int baseXpReward = 80;
        public int patrolGoldPerHour = 180;
        public int patrolXpPerHour = 25;
        public float[] milestoneMinutes = new float[] { 5f, 10f, 15f };
        public int[] milestoneGemRewards = new int[] { 50, 100, 200 };
        public int[] milestoneGoldRewards = new int[] { 300, 600, 1200 };
    }
}
