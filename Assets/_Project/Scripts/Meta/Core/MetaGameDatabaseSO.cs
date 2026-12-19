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

        [Header("Visual Catalog — Currency Icons")]
        public Sprite iconGold;
        public Sprite iconGem;
        public Sprite iconEnergy;
        public Sprite iconKeyArmy;
        public Sprite iconKeyEdf;
        public Sprite iconKeySGrade;
        public Sprite iconDesign;
        public Sprite iconKeyPet;
        public Sprite iconKeyTech;
        public Sprite iconTicketSurvivor;
        public Sprite iconPetCookie;
        public Sprite iconEnergyEssence;

        [Header("Visual Catalog — Equipment Slot Silhouettes")]
        public Sprite slotWeapon;
        public Sprite slotNecklace;
        public Sprite slotGloves;
        public Sprite slotSuit;
        public Sprite slotBelt;
        public Sprite slotBoots;

        [Header("Visual Catalog — Rarity Frames")]
        public Sprite frameCommon;
        public Sprite frameGood;
        public Sprite frameBetter;
        public Sprite frameExcellent;
        public Sprite frameEpic;
        public Sprite frameLegend;

        [Header("Visual Catalog — Utility & Chest Icons")]
        public Sprite iconMail;
        public Sprite iconMission;
        public Sprite iconCalendar;
        public Sprite iconPatrol;
        public Sprite iconAdPlay;
        public Sprite iconLock;
        public Sprite iconSBadge;
        public Sprite iconRecycle;
        public Sprite iconUnlimited;
        public Sprite chestArmy;
        public Sprite chestEdf;
        public Sprite chestSGrade;
        public Sprite chestPet;
        public Sprite chestTech;
        public Sprite chestSurvivor;

        public void SetupVisualCatalog(
            Sprite gold,
            Sprite gem,
            Sprite energy,
            Sprite keyArmy,
            Sprite keyEdf,
            Sprite keySGrade,
            Sprite design,
            Sprite keyPet,
            Sprite keyTech,
            Sprite ticketSurvivor,
            Sprite petCookie,
            Sprite energyEssence,
            Sprite weaponSlot,
            Sprite necklaceSlot,
            Sprite glovesSlot,
            Sprite suitSlot,
            Sprite beltSlot,
            Sprite bootsSlot,
            Sprite commonFrame,
            Sprite goodFrame,
            Sprite betterFrame,
            Sprite excellentFrame,
            Sprite epicFrame,
            Sprite legendFrame,
            Sprite mail = null,
            Sprite mission = null,
            Sprite calendar = null,
            Sprite patrol = null,
            Sprite adPlay = null,
            Sprite lockIcon = null,
            Sprite sBadge = null,
            Sprite recycle = null,
            Sprite unlimited = null,
            Sprite armyChest = null,
            Sprite edfChest = null,
            Sprite sGradeChest = null,
            Sprite petChest = null,
            Sprite techChest = null,
            Sprite survivorChest = null)
        {
            iconGold = gold;
            iconGem = gem;
            iconEnergy = energy;
            iconKeyArmy = keyArmy;
            iconKeyEdf = keyEdf;
            iconKeySGrade = keySGrade;
            iconDesign = design;
            iconKeyPet = keyPet;
            iconKeyTech = keyTech;
            iconTicketSurvivor = ticketSurvivor;
            iconPetCookie = petCookie;
            iconEnergyEssence = energyEssence;

            slotWeapon = weaponSlot;
            slotNecklace = necklaceSlot;
            slotGloves = glovesSlot;
            slotSuit = suitSlot;
            slotBelt = beltSlot;
            slotBoots = bootsSlot;

            frameCommon = commonFrame;
            frameGood = goodFrame;
            frameBetter = betterFrame;
            frameExcellent = excellentFrame;
            frameEpic = epicFrame;
            frameLegend = legendFrame;

            if (mail != null) iconMail = mail;
            if (mission != null) iconMission = mission;
            if (calendar != null) iconCalendar = calendar;
            if (patrol != null) iconPatrol = patrol;
            if (adPlay != null) iconAdPlay = adPlay;
            if (lockIcon != null) iconLock = lockIcon;
            if (sBadge != null) iconSBadge = sBadge;
            if (recycle != null) iconRecycle = recycle;
            if (unlimited != null) iconUnlimited = unlimited;
            if (armyChest != null) chestArmy = armyChest;
            if (edfChest != null) chestEdf = edfChest;
            if (sGradeChest != null) chestSGrade = sGradeChest;
            if (petChest != null) chestPet = petChest;
            if (techChest != null) chestTech = techChest;
            if (survivorChest != null) chestSurvivor = survivorChest;
        }

        public Sprite GetCurrencyIcon(CurrencyType currency)
        {
            switch (currency)
            {
                case CurrencyType.Gold: return iconGold;
                case CurrencyType.Gems: return iconGem;
                case CurrencyType.Energy: return iconEnergy;
                case CurrencyType.ArmyKey: return iconKeyArmy;
                case CurrencyType.EDFKey: return iconKeyEdf;
                case CurrencyType.SGradeKey: return iconKeySGrade;
                case CurrencyType.DesignWeapon:
                case CurrencyType.DesignNecklace:
                case CurrencyType.DesignGloves:
                case CurrencyType.DesignSuit:
                case CurrencyType.DesignBelt:
                case CurrencyType.DesignBoots:
                    return iconDesign;
                case CurrencyType.PetKey: return iconKeyPet;
                case CurrencyType.TechKey: return iconKeyTech;
                case CurrencyType.SurvivorTicket: return iconTicketSurvivor;
                case CurrencyType.PetCookie: return iconPetCookie;
                case CurrencyType.EnergyEssence: return iconEnergyEssence;
                default: return iconGold;
            }
        }

        public Sprite GetSlotSilhouette(EquipmentSlot slot)
        {
            switch (slot)
            {
                case EquipmentSlot.Weapon: return slotWeapon;
                case EquipmentSlot.Necklace: return slotNecklace;
                case EquipmentSlot.Gloves: return slotGloves;
                case EquipmentSlot.Suit: return slotSuit;
                case EquipmentSlot.Belt: return slotBelt;
                case EquipmentSlot.Boots: return slotBoots;
                default: return slotWeapon;
            }
        }

        public Sprite GetRarityFrame(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return frameCommon;
                case ItemRarity.Good: return frameGood;
                case ItemRarity.Better: return frameBetter;
                case ItemRarity.Excellent: return frameExcellent;
                case ItemRarity.Epic: return frameEpic;
                case ItemRarity.Legend: return frameLegend;
                default: return frameCommon;
            }
        }

        public Sprite GetChestIcon(ChestType chestType)
        {
            Sprite direct = null;
            switch (chestType)
            {
                case ChestType.ArmyCrate: direct = chestArmy; break;
                case ChestType.EDFSupplies: direct = chestEdf; break;
                case ChestType.SGradeSupplies: direct = chestSGrade; break;
                case ChestType.PetSupplies: direct = chestPet; break;
                case ChestType.TechPartCrate: direct = chestTech; break;
                case ChestType.SurvivorCapsule: direct = chestSurvivor; break;
            }

            if (direct != null)
            {
                return direct;
            }

            ChestConfigSO cfg = FindChest(chestType);
            return cfg != null ? cfg.icon : null;
        }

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
