using System;
using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    [Serializable]
    public struct ChestRarityWeight
    {
        public ItemRarity rarity;
        public float weight;
    }

    [CreateAssetMenu(fileName = "ChestConfig", menuName = "SurvivorIO/Meta/Chest Config")]
    public class ChestConfigSO : ScriptableObject
    {
        public ChestType chestType;
        public string displayName;
        [TextArea] public string subtitle;
        public Sprite icon;
        public CurrencyType keyCurrency;
        public int gemCostSingle = 80;
        public int gemCostTen = 720;
        public bool allowDailyFreeAd;
        public int excellentPityInterval;
        public int sGradePityInterval;
        public ChestRarityWeight[] rarityWeights;
        public string[] sGradePoolItemIds;
    }
}
