using SurvivorIO.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    [CreateAssetMenu(fileName = "EquipmentItem", menuName = "SurvivorIO/Meta/Equipment Item")]
    public class EquipmentItemSO : ScriptableObject
    {
        public string itemId;
        public string displayName;
        public EquipmentSlot slot;
        public ItemGrade grade = ItemGrade.Normal;
        public WeaponId gameplayWeaponId = WeaponId.Kunai;
        public Sprite icon;
        public float baseStatValue = 20f;
        public float statPerLevel = 4f;
        public float bonusCritChance = 0f;
        public float bonusMoveSpeedPct = 0f;
        [TextArea] public string description;
        public string[] rarityPerkDescriptions = new string[6];

        public string GetRarityPerk(ItemRarity rarity)
        {
            if (rarityPerkDescriptions == null || rarityPerkDescriptions.Length == 0)
            {
                return string.Empty;
            }

            int idx = Mathf.Clamp((int)rarity, 0, rarityPerkDescriptions.Length - 1);
            return rarityPerkDescriptions[idx];
        }
    }
}
