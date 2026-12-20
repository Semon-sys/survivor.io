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
        // Semantic button-state colors — Modern Monochrome Frosted-Glass palette (all white labels remain razor-sharp)
        public static readonly Color ColorBtnGreen = new Color(0.30f, 0.34f, 0.40f, 0.98f);      // Crisp Silver-Steel Glass (ready / confirm / claim)
        public static readonly Color ColorBtnGold = new Color(0.38f, 0.41f, 0.47f, 0.98f);       // Bright Frosted Titanium (primary CTA)
        public static readonly Color ColorBtnGoldBright = new Color(0.45f, 0.48f, 0.54f, 0.98f); // Luminous Pearl-Slate (primary highlight CTA)
        public static readonly Color ColorBtnBlue = new Color(0.20f, 0.22f, 0.27f, 0.98f);       // Frosted Charcoal Glass (secondary action)
        public static readonly Color ColorBtnSky = new Color(0.34f, 0.38f, 0.44f, 0.98f);        // Cool Frost Silver-Slate (info / soft action)
        public static readonly Color ColorBtnRed = new Color(0.28f, 0.19f, 0.21f, 0.98f);        // Smoked Obsidian-Crimson (destructive / cancel)
        public static readonly Color ColorBtnDisabled = new Color(0.11f, 0.12f, 0.15f, 0.88f);   // Dark Matte Charcoal (disabled / locked)

        // Monochrome Frosted-Glass surface & typography tokens
        public static readonly Color ColorCardGlass = new Color(0.10f, 0.11f, 0.14f, 0.94f);
        public static readonly Color ColorCardGlassActive = new Color(0.15f, 0.17f, 0.21f, 0.96f);
        public static readonly Color ColorCardGlassHighlight = new Color(0.19f, 0.21f, 0.26f, 0.98f);
        public static readonly Color ColorCardGlassDim = new Color(0.08f, 0.09f, 0.11f, 0.86f);
        public static readonly Color ColorModalGlass = new Color(0.09f, 0.10f, 0.13f, 0.96f);
        public static readonly Color ColorScrimGlass = new Color(0.03f, 0.035f, 0.045f, 0.84f);
        public static readonly Color ColorTextPrimary = new Color(0.95f, 0.96f, 0.98f, 1f);
        public static readonly Color ColorTextSecondary = new Color(0.76f, 0.79f, 0.84f, 1f);
        public static readonly Color ColorTextMuted = new Color(0.52f, 0.55f, 0.61f, 1f);

        // Clean active/inactive tab tints when swapping tab sprites
        public static readonly Color ColorTabSpriteActive = Color.white;
        public static readonly Color ColorTabSpriteInactive = new Color(0.68f, 0.70f, 0.75f, 0.88f);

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
                case CurrencyType.Gold: return new Color(0.32f, 0.34f, 0.39f, 0.96f);
                case CurrencyType.Gems: return new Color(0.36f, 0.39f, 0.45f, 0.96f);
                case CurrencyType.Energy: return new Color(0.30f, 0.33f, 0.38f, 0.96f);
                case CurrencyType.ArmyKey: return new Color(0.24f, 0.27f, 0.32f, 0.96f);
                case CurrencyType.EDFKey: return new Color(0.28f, 0.31f, 0.37f, 0.96f);
                case CurrencyType.SGradeKey: return new Color(0.42f, 0.45f, 0.51f, 0.98f);
                case CurrencyType.PetKey: return new Color(0.26f, 0.29f, 0.35f, 0.96f);
                case CurrencyType.TechKey: return new Color(0.28f, 0.31f, 0.37f, 0.96f);
                case CurrencyType.SurvivorTicket: return new Color(0.38f, 0.41f, 0.47f, 0.96f);
                case CurrencyType.PetCookie: return new Color(0.25f, 0.27f, 0.32f, 0.96f);
                case CurrencyType.EnergyEssence: return new Color(0.30f, 0.32f, 0.38f, 0.96f);
                default: return new Color(0.24f, 0.26f, 0.31f, 0.95f);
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
