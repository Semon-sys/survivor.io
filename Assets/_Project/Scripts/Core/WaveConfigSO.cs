using UnityEngine;

namespace SurvivorIO.Core
{
    [CreateAssetMenu(fileName = "WaveConfig", menuName = "SurvivorIO/Wave Config")]
    public class WaveConfigSO : ScriptableObject
    {
        public float totalDurationSeconds = 900f;
        public float spawnRingPadding = 2.0f;
        public WaveStageEntry[] stages;
        public SurgeEventEntry[] surges;
        public BossEventEntry[] bosses;
    }
}
