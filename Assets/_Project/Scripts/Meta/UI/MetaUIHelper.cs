using System.Text;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Shared formatting and display utilities for MainMenu Meta UI views.
    /// Avoids duplicating string formatting, currency names, and reward summaries across controllers.
    /// </summary>
    public static class MetaUIHelper
    {
        public static string FormatNumber(int value)
        {
            if (value >= 1000000)
            {
                return (value / 1000000f).ToString("0.#") + "M";
            }

            if (value >= 10000)
            {
                return (value / 1000f).ToString("0.#") + "K";
            }

            return value.ToString("N0");
        }

        public static string FormatExact(int value)
        {
            return value.ToString("N0");
        }

        public static string FormatMMSS(int totalSeconds)
        {
            int clamped = Mathf.Max(0, totalSeconds);
            int minutes = clamped / 60;
            int seconds = clamped % 60;
            return string.Format("{0:00}:{1:00}", minutes, seconds);
        }

        public static string FormatHHMMSS(long totalSeconds)
        {
            long clamped = totalSeconds < 0 ? 0 : totalSeconds;
            long hours = clamped / 3600;
            long minutes = (clamped % 3600) / 60;
            long seconds = clamped % 60;
            return string.Format("{0:00}:{1:00}:{2:00}", hours, minutes, seconds);
        }

        public static string GetCurrencyDisplayName(CurrencyType type)
        {
            switch (type)
            {
                case CurrencyType.Gold: return "Gold";
                case CurrencyType.Gems: return "Gems";
                case CurrencyType.Energy: return "Energy";
                case CurrencyType.ArmyKey: return "Army Key";
                case CurrencyType.EDFKey: return "EDF Key";
                case CurrencyType.SGradeKey: return "S-Grade Key";
                case CurrencyType.DesignWeapon: return "Weapon Design";
                case CurrencyType.DesignNecklace: return "Necklace Design";
                case CurrencyType.DesignGloves: return "Gloves Design";
                case CurrencyType.DesignSuit: return "Suit Design";
                case CurrencyType.DesignBelt: return "Belt Design";
                case CurrencyType.DesignBoots: return "Boots Design";
                case CurrencyType.PetKey: return "Pet Key";
                case CurrencyType.TechKey: return "Tech Key";
                case CurrencyType.SurvivorTicket: return "Survivor Ticket";
                case CurrencyType.PetCookie: return "Pet Cookie";
                case CurrencyType.EnergyEssence: return "Energy Essence";
                default: return type.ToString();
            }
        }

        public static string GetCurrencyShortName(CurrencyType type)
        {
            switch (type)
            {
                case CurrencyType.Gold: return "Gold";
                case CurrencyType.Gems: return "Gems";
                case CurrencyType.Energy: return "Energy";
                case CurrencyType.ArmyKey: return "Army Key";
                case CurrencyType.EDFKey: return "EDF Key";
                case CurrencyType.SGradeKey: return "S Key";
                case CurrencyType.DesignWeapon: return "Wpn Design";
                case CurrencyType.DesignNecklace: return "Neck Design";
                case CurrencyType.DesignGloves: return "Glv Design";
                case CurrencyType.DesignSuit: return "Suit Design";
                case CurrencyType.DesignBelt: return "Belt Design";
                case CurrencyType.DesignBoots: return "Boot Design";
                case CurrencyType.PetKey: return "Pet Key";
                case CurrencyType.TechKey: return "Tech Key";
                case CurrencyType.SurvivorTicket: return "Hero Tkt";
                case CurrencyType.PetCookie: return "Cookie";
                case CurrencyType.EnergyEssence: return "Essence";
                default: return type.ToString();
            }
        }

        public static Color GetCurrencyBadgeColor(CurrencyType type)
        {
            switch (type)
            {
                case CurrencyType.Gold: return new Color(0.95f, 0.76f, 0.20f, 1f);
                case CurrencyType.Gems: return new Color(0.26f, 0.80f, 0.96f, 1f);
                case CurrencyType.Energy: return new Color(0.98f, 0.56f, 0.16f, 1f);
                case CurrencyType.ArmyKey: return new Color(0.32f, 0.78f, 0.42f, 1f);
                case CurrencyType.EDFKey: return new Color(0.28f, 0.62f, 0.98f, 1f);
                case CurrencyType.SGradeKey: return new Color(0.96f, 0.34f, 0.72f, 1f);
                case CurrencyType.PetKey: return new Color(0.30f, 0.86f, 0.56f, 1f);
                case CurrencyType.TechKey: return new Color(0.26f, 0.72f, 0.98f, 1f);
                case CurrencyType.SurvivorTicket: return new Color(0.98f, 0.68f, 0.22f, 1f);
                case CurrencyType.PetCookie: return new Color(0.86f, 0.60f, 0.32f, 1f);
                case CurrencyType.EnergyEssence: return new Color(0.58f, 0.44f, 0.98f, 1f);
                default: return new Color(0.70f, 0.75f, 0.85f, 1f);
            }
        }

        public static string GetSlotDisplayName(EquipmentSlot slot)
        {
            switch (slot)
            {
                case EquipmentSlot.Weapon: return "Weapon";
                case EquipmentSlot.Necklace: return "Necklace";
                case EquipmentSlot.Gloves: return "Gloves";
                case EquipmentSlot.Suit: return "Suit";
                case EquipmentSlot.Belt: return "Belt";
                case EquipmentSlot.Boots: return "Boots";
                default: return slot.ToString();
            }
        }

        public static string GetRarityDisplayName(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return "Common";
                case ItemRarity.Good: return "Good";
                case ItemRarity.Better: return "Better";
                case ItemRarity.Excellent: return "Excellent";
                case ItemRarity.Epic: return "Epic";
                case ItemRarity.Legend: return "Legend";
                default: return rarity.ToString();
            }
        }

        public static string FormatRewardSummary(RewardBundle bundle, string separator = "\n")
        {
            if (bundle == null || bundle.IsEmpty)
            {
                return "No rewards available yet.";
            }

            StringBuilder sb = new StringBuilder(128);
            bool hasLine = false;

            if (bundle.accountXp > 0)
            {
                sb.Append('+').Append(FormatExact(bundle.accountXp)).Append(" Account XP");
                hasLine = true;
            }

            if (bundle.currencies != null)
            {
                for (int i = 0; i < bundle.currencies.Count; i++)
                {
                    CurrencyAmount entry = bundle.currencies[i];
                    if (entry.amount <= 0)
                    {
                        continue;
                    }

                    if (hasLine)
                    {
                        sb.Append(separator);
                    }

                    sb.Append('+')
                      .Append(FormatExact(entry.amount))
                      .Append(' ')
                      .Append(GetCurrencyDisplayName(entry.currency));
                    hasLine = true;
                }
            }

            if (bundle.equipmentDrops != null)
            {
                for (int i = 0; i < bundle.equipmentDrops.Count; i++)
                {
                    EquipmentRewardGrant drop = bundle.equipmentDrops[i];
                    if (string.IsNullOrEmpty(drop.itemId))
                    {
                        continue;
                    }

                    if (hasLine)
                    {
                        sb.Append(separator);
                    }

                    EquipmentItemSO def = MetaServices.Equipment != null
                        ? MetaServices.Equipment.GetDefinition(drop.itemId)
                        : MetaServices.Database != null ? MetaServices.Database.FindEquipment(drop.itemId) : null;

                    string itemName = def != null && !string.IsNullOrEmpty(def.displayName)
                        ? def.displayName
                        : drop.itemId;

                    if (def != null && def.grade == ItemGrade.SGrade)
                    {
                        sb.Append("[S] ");
                    }

                    sb.Append(GetRarityDisplayName(drop.rarity))
                      .Append(' ')
                      .Append(itemName);
                    hasLine = true;
                }
            }

            if (bundle.moduleDrops != null)
            {
                MetaGameDatabaseSO db = MetaServices.Database;
                for (int i = 0; i < bundle.moduleDrops.Count; i++)
                {
                    ModuleItemRewardGrant drop = bundle.moduleDrops[i];
                    if (string.IsNullOrEmpty(drop.itemId))
                    {
                        continue;
                    }

                    if (hasLine)
                    {
                        sb.Append(separator);
                    }

                    if (drop.category == ItemCategory.Pet)
                    {
                        PetDefinitionSO pet = db != null ? db.FindPet(drop.itemId) : MetaServices.Pets?.GetDefinition(drop.itemId);
                        string petName = pet != null && !string.IsNullOrEmpty(pet.displayName) ? pet.displayName : drop.itemId;
                        sb.Append(GetRarityDisplayName(drop.rarity)).Append(" Pet: ").Append(petName);
                    }
                    else if (drop.category == ItemCategory.TechPart)
                    {
                        TechPartDefinitionSO tech = db != null ? db.FindTechPart(drop.itemId) : MetaServices.TechParts?.GetDefinition(drop.itemId);
                        string techName = tech != null && !string.IsNullOrEmpty(tech.displayName) ? tech.displayName : drop.itemId;
                        sb.Append(GetRarityDisplayName(drop.rarity)).Append(" Tech: ").Append(techName);
                    }
                    else
                    {
                        SurvivorDefinitionSO surv = db != null ? db.FindSurvivor(drop.itemId) : MetaServices.Survivors?.GetDefinition(drop.itemId);
                        if (surv != null)
                        {
                            if (surv.grade == ItemGrade.SGrade)
                            {
                                sb.Append("[S] ");
                            }

                            sb.Append(string.IsNullOrEmpty(surv.displayName) ? drop.itemId : surv.displayName)
                              .Append(" x")
                              .Append(Mathf.Max(1, drop.quantityOrShards))
                              .Append(" Shards");
                        }
                        else
                        {
                            sb.Append(GetRarityDisplayName(drop.rarity)).Append(' ').Append(drop.itemId);
                        }
                    }

                    hasLine = true;
                }
            }

            return hasLine ? sb.ToString() : "No rewards available yet.";
        }
    }
}
