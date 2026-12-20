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
        [Tooltip("Chapter duration in seconds (120s = 2 min, 180s = 3 min, 300s = 5 min max).")]
        public float durationSeconds = 300f;
        public float difficultyHpMult = 1.0f;
        public float difficultySpeedMult = 1.0f;
        public float rewardMultiplier = 1.0f;
        public int baseGoldReward = 450;
        public int baseXpReward = 80;
        public int patrolGoldPerHour = 180;
        public int patrolXpPerHour = 25;
        public float[] milestoneMinutes = new float[] { 1.67f, 3.33f, 5f };
        public int[] milestoneGemRewards = new int[] { 50, 100, 200 };
        public int[] milestoneGoldRewards = new int[] { 300, 600, 1200 };

        public float GetEffectiveDurationSeconds()
        {
            float raw = durationSeconds > 0f ? durationSeconds : 300f;
            return Mathf.Clamp(raw, 120f, 300f);
        }

        public float GetMilestoneThresholdSeconds(int milestoneIndex)
        {
            int count = milestoneMinutes != null && milestoneMinutes.Length > 0 ? milestoneMinutes.Length : 3;
            int clampedIdx = Mathf.Clamp(milestoneIndex, 0, count - 1);
            float duration = GetEffectiveDurationSeconds();
            // Proportional 33% / 66% / 100% milestones (e.g., 40s/80s/120s for 2m, 100s/200s/300s for 5m)
            return Mathf.Round(duration * ((clampedIdx + 1f) / count));
        }
    }
}
