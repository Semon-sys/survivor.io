using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    [CreateAssetMenu(fileName = "MetaGameDatabase", menuName = "SurvivorIO/Meta/Meta Game Database")]
    public class MetaGameDatabaseSO : ScriptableObject
    {
        public EquipmentItemSO[] equipmentItems;
        public ChestConfigSO[] chestConfigs;
        public ChapterConfigSO[] chapterConfigs;
        public TalentConfigSO[] talentConfigs;
        public MissionConfigSO[] missionConfigs;
        public PetDefinitionSO[] petDefinitions;
        public SurvivorDefinitionSO[] survivorDefinitions;
        public TechPartDefinitionSO[] techPartDefinitions;

        public EquipmentItemSO FindEquipment(string itemId)
        {
            if (equipmentItems == null || string.IsNullOrEmpty(itemId))
            {
                return null;
            }

            for (int i = 0; i < equipmentItems.Length; i++)
            {
                if (equipmentItems[i] != null && equipmentItems[i].itemId == itemId)
                {
                    return equipmentItems[i];
                }
            }
            return null;
        }

        public ChestConfigSO FindChest(ChestType type)
        {
            if (chestConfigs == null)
            {
                return null;
            }

            for (int i = 0; i < chestConfigs.Length; i++)
            {
                if (chestConfigs[i] != null && chestConfigs[i].chestType == type)
                {
                    return chestConfigs[i];
                }
            }
            return null;
        }

        public ChapterConfigSO FindChapter(int chapterIndex)
        {
            if (chapterConfigs == null)
            {
                return null;
            }

            for (int i = 0; i < chapterConfigs.Length; i++)
            {
                if (chapterConfigs[i] != null && chapterConfigs[i].chapterIndex == chapterIndex)
                {
                    return chapterConfigs[i];
                }
            }
            return chapterConfigs.Length > 0 ? chapterConfigs[0] : null;
        }

        public TalentConfigSO FindTalent(string talentId)
        {
            if (talentConfigs == null || string.IsNullOrEmpty(talentId))
            {
                return null;
            }

            for (int i = 0; i < talentConfigs.Length; i++)
            {
                if (talentConfigs[i] != null && talentConfigs[i].talentId == talentId)
                {
                    return talentConfigs[i];
                }
            }
            return null;
        }

        public MissionConfigSO FindMission(string missionId)
        {
            if (missionConfigs == null || string.IsNullOrEmpty(missionId))
            {
                return null;
            }

            for (int i = 0; i < missionConfigs.Length; i++)
            {
                if (missionConfigs[i] != null && missionConfigs[i].missionId == missionId)
                {
                    return missionConfigs[i];
                }
            }
            return null;
        }

        public PetDefinitionSO FindPet(string petId)
        {
            if (petDefinitions == null || string.IsNullOrEmpty(petId))
            {
                return null;
            }

            for (int i = 0; i < petDefinitions.Length; i++)
            {
                if (petDefinitions[i] != null && petDefinitions[i].petId == petId)
                {
                    return petDefinitions[i];
                }
            }
            return null;
        }

        public SurvivorDefinitionSO FindSurvivor(string survivorId)
        {
            if (survivorDefinitions == null || string.IsNullOrEmpty(survivorId))
            {
                return null;
            }

            for (int i = 0; i < survivorDefinitions.Length; i++)
            {
                if (survivorDefinitions[i] != null && survivorDefinitions[i].survivorId == survivorId)
                {
                    return survivorDefinitions[i];
                }
            }
            return null;
        }

        public TechPartDefinitionSO FindTechPart(string partId)
        {
            if (techPartDefinitions == null || string.IsNullOrEmpty(partId))
            {
                return null;
            }

            for (int i = 0; i < techPartDefinitions.Length; i++)
            {
                if (techPartDefinitions[i] != null && techPartDefinitions[i].partId == partId)
                {
                    return techPartDefinitions[i];
                }
            }
            return null;
        }
    }
}
