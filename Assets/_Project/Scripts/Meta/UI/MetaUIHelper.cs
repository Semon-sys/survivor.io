using System.Text;
using SurvivorIO.Core;
using SurvivorIO.Juice;
using SurvivorIO.Meta.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Shared formatting, icon lookup, button color styling, and audio feedback utilities for MainMenu Meta UI views.
    /// Avoids duplicating string formatting, currency names, and reward summaries across controllers.
    /// </summary>
    public static class MetaUIHelper
    {
        // Semantic button-state colors — Midnight-Glass & Warm-Gold modern palette
        public static readonly Color ColorBtnGreen = new Color(0.133f, 0.773f, 0.369f, 1f);    // #22C55E Emerald ready/claim
        public static readonly Color ColorBtnGold = new Color(0.961f, 0.620f, 0.043f, 1f);     // #F59E0B Warm Gold primary CTA
        public static readonly Color ColorBtnGoldBright = new Color(0.984f, 0.749f, 0.141f, 1f); // #FBBF24 Warm Gold highlight
        public static readonly Color ColorBtnBlue = new Color(0.231f, 0.510f, 0.965f, 1f);     // #3B82F6 Indigo-Sky action
        public static readonly Color ColorBtnSky = new Color(0.220f, 0.741f, 0.973f, 1f);      // #38BDF8 Sky accent
        public static readonly Color ColorBtnRed = new Color(0.937f, 0.267f, 0.267f, 1f);      // #EF4444 Soft Rose destructive
        public static readonly Color ColorBtnDisabled = new Color(0.200f, 0.255f, 0.333f, 1f); // #334155 Muted Slate disabled

        // Clean active/inactive tab tints when swapping tab sprites
        public static readonly Color ColorTabSpriteActive = Color.white;
        public static readonly Color ColorTabSpriteInactive = new Color(0.74f, 0.80f, 0.90f, 0.92f);

        public static void ApplyButtonColor(Button button, Color color)
        {
            if (button == null)
            {
                return;
            }

            if (button.targetGraphic != null)
            {
                button.targetGraphic.color = color;
                return;
            }

            Image img = button.GetComponent<Image>();
            if (img != null)
            {
                img.color = color;
            }
        }

        public static void PlayUiClick()
        {
            ProceduralAudioManager audio = ProceduralAudioManager.Instance;
            if (audio != null)
            {
                audio.PlaySfx(CombatSfxId.UiClick);
            }
        }

        public static void PlayTabSwitchSfx()
        {
            ProceduralAudioManager audio = ProceduralAudioManager.Instance;
            if (audio != null)
            {
                audio.PlayUiTabSwitch();
            }
        }

        public static void PlayUpgradeSfx()
        {
            ProceduralAudioManager audio = ProceduralAudioManager.Instance;
            if (audio != null)
            {
                audio.PlayUiUpgrade();
            }
        }

        public static void PlayClaimSfx()
        {
            ProceduralAudioManager audio = ProceduralAudioManager.Instance;
            if (audio != null)
            {
                audio.PlaySfx(CombatSfxId.PowerupPickup);
            }
        }

        public static void PlayGachaRevealSfx()
        {
            ProceduralAudioManager audio = ProceduralAudioManager.Instance;
            if (audio != null)
            {
                audio.PlaySfx(CombatSfxId.GachaReveal);
            }
        }

        public static Sprite GetCurrencyIcon(CurrencyType currency)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            return db != null ? db.GetCurrencyIcon(currency) : null;
        }

        public static Sprite GetSlotSilhouette(EquipmentSlot slot)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            return db != null ? db.GetSlotSilhouette(slot) : null;
        }

        public static Sprite GetRarityFrame(ItemRarity rarity)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            return db != null ? db.GetRarityFrame(rarity) : null;
        }

        public static Sprite GetChestIcon(ChestType chestType)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            return db != null ? db.GetChestIcon(chestType) : null;
        }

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
