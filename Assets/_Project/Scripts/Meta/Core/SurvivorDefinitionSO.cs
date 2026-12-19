using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    public enum SurvivorInnateKind
    {
        TacticalBoost = 0,
        MoonshadeSlash = 1,
        SurvivorInstinct = 2,
        TaiChiHarmony = 3
    }

    [CreateAssetMenu(fileName = "SurvivorDefinition", menuName = "SurvivorIO/Meta/Survivor Definition")]
    public class SurvivorDefinitionSO : ScriptableObject
    {
        public string survivorId;
        public string displayName;
        public string title;
        public ItemGrade grade = ItemGrade.Normal;
        public SurvivorInnateKind innateKind;
        public Sprite portraitIcon;
        public Sprite worldSprite;
        public Sprite innateVfxSprite;
        public int unlockShardCost = 30;
        public float baseAtk = 20f;
        public float atkPerLevel = 6f;
        public float baseHp = 80f;
        public float hpPerLevel = 20f;
        public float bonusCritChance = 0f;
        public float bonusCritDamage = 0f;
        public float allSurvivorBonusAtkPct = 0.05f;
        [TextArea] public string innateDescription;
    }
}
