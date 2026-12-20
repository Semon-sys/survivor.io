using System;
using System.IO;
using SurvivorIO.Core;
using SurvivorIO.Enemies;
using SurvivorIO.Juice;
using SurvivorIO.Meta.Battle;
using SurvivorIO.Meta.Bridge;
using SurvivorIO.Meta.Core;
using SurvivorIO.Meta.Inventory;
using SurvivorIO.Meta.Misc;
using SurvivorIO.Meta.Services;
using SurvivorIO.Meta.Shop;
using SurvivorIO.Meta.Survivors;
using SurvivorIO.Meta.UI;
using SurvivorIO.Player;
using SurvivorIO.UI;
using SurvivorIO.Weapons;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SurvivorIO.Editor
{
    /// <summary>
    /// Programmatic Meta ScriptableObject, MainMenu.unity, MainGame.unity meta-bridge, and Build Settings builder
    /// for Survivor.io (Unity 6.7 / 2D URP). Fully idempotent and safe to re-run at any time.
    /// </summary>
    public static class MainMenuBootstrapBuilder
    {
        private const string MetaArtDir = "Assets/_Project/Art/Meta";
        private const string UIArtDir = "Assets/_Project/Art/UI";
        private const string GameplayArtDir = "Assets/_Project/Art/Gameplay";

        private const string MetaSoRoot = "Assets/_Project/ScriptableObjects/Meta";
        private const string EquipmentSoDir = MetaSoRoot + "/Equipment";
        private const string ChestsSoDir = MetaSoRoot + "/Chests";
        private const string ChaptersSoDir = MetaSoRoot + "/Chapters";
        private const string TalentsSoDir = MetaSoRoot + "/Talents";
        private const string MissionsSoDir = MetaSoRoot + "/Missions";
        private const string PetsSoDir = MetaSoRoot + "/Pets";
        private const string SurvivorsSoDir = MetaSoRoot + "/Survivors";
        private const string TechPartsSoDir = MetaSoRoot + "/TechParts";
        private const string DatabaseAssetPath = MetaSoRoot + "/MetaGameDatabase.asset";
        private const string PetProjectilePrefabPath = "Assets/_Project/Prefabs/Projectiles/PetProjectile.prefab";

        private const string ScenesDir = "Assets/_Project/Scenes";
        public const string MainMenuScenePath = ScenesDir + "/MainMenu.unity";
        public const string MainGameScenePath = ScenesDir + "/MainGame.unity";

        // Modern Monochrome Frosted-Glass Palette (Obsidian / Graphite / Silver / Pearl-White)
        private static readonly Color BgDarkNavy = new Color(0.031f, 0.035f, 0.047f, 1f);       // #08090C Pure Obsidian
        private static readonly Color PanelSlate = new Color(0.071f, 0.078f, 0.098f, 0.99f);    // rgba(18,20,25,0.99)
        private static readonly Color CardSlate = new Color(0.102f, 0.114f, 0.141f, 0.98f);     // rgba(26,29,36,0.98)
        private static readonly Color CardInset = new Color(0.055f, 0.063f, 0.082f, 0.97f);     // rgba(14,16,21,0.97)
        private static readonly Color ModalScrim = new Color(0.016f, 0.020f, 0.027f, 0.88f);    // rgba(4,5,7,0.88)

        // Monochrome Tiered Button Fills (matches MetaUIHelper — keeps white TMP labels 100% sharp)
        private static readonly Color AccentGold = new Color(0.38f, 0.41f, 0.47f, 0.98f);       // Bright Frosted Titanium (Primary CTA)
        private static readonly Color AccentGreen = new Color(0.30f, 0.34f, 0.40f, 0.98f);      // Crisp Silver-Steel Glass (Ready / Confirm)
        private static readonly Color AccentBlue = new Color(0.20f, 0.22f, 0.27f, 0.98f);       // Frosted Charcoal Glass (Secondary)
        private static readonly Color AccentRed = new Color(0.28f, 0.20f, 0.22f, 0.98f);        // Smoked Obsidian-Slate (Destructive / Cancel)

        // Crisp Monochrome Typography & Bar Fill Tokens
        private static readonly Color TextHeading = new Color(0.973f, 0.980f, 0.988f, 1f);      // #F8FAFC Pure Crisp White
        private static readonly Color TextPearl = new Color(0.898f, 0.906f, 0.922f, 1f);        // #E5E7EB Pearl Silver
        private static readonly Color TextSilver = new Color(0.820f, 0.835f, 0.859f, 1f);       // #D1D5DB Silver
        private static readonly Color TextMuted = new Color(0.565f, 0.592f, 0.643f, 1f);        // Muted Frosted Silver
        private static readonly Color BarFillFrost = new Color(0.84f, 0.87f, 0.92f, 1f);        // Luminous Frosted-Silver Bar Fill
        private static readonly Color TabInactiveTint = new Color(0.68f, 0.70f, 0.75f, 0.88f);  // Matches MetaUIHelper.ColorTabSpriteInactive

        private sealed class MetaSprites
        {
            public Sprite navShop, navEquipment, navBattle, navTalents, navTrials;
            public Sprite iconEnergy, iconGold, iconGem, iconSettings, iconMail, iconMission, iconCalendar, iconPatrol, iconAdPlay;
            public Sprite iconRedDot, iconLock, iconSBadge, iconRecycle, iconUnlimited;
            public Sprite chestArmy, chestEdf, chestSGrade, chestPet, chestTech, chestSurvivor;
            public Sprite keyArmy, keyEdf, keySGrade, keyPet, keyTech, ticketSurvivor, iconDesign, iconPetCookie, iconEssence;
            public Sprite slotWeapon, slotNecklace, slotGloves, slotSuit, slotBelt, slotBoots;
            public Sprite frameCommon, frameGood, frameBetter, frameExcellent, frameEpic, frameLegend;
            public Sprite panel, card, btnPrimary, btnGreen, btnGold, btnRed, tabActive, tabInactive;
            public Sprite uiBarFill;
            public Sprite playerHero;
        }

        public static string BuildAll()
        {
            EnsureAllDirectories();
            MetaSprites sprites = LoadAllSprites();

            MetaGameDatabaseSO database = BuildAllScriptableObjects(sprites);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            BuildMainMenuScene(database, sprites);
            UpdateMainGameSceneNonDestructively(sprites);
            RegisterBuildSettings();

            // Leave MainMenu.unity open as the active scene.
            EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
            AssetDatabase.SaveAssets();

            string summary = string.Format(
                "MainMenuBootstrapBuilder.BuildAll OK | Equipment={0} | Chests={1} | Chapters={2} | Talents={3} | Missions={4} | Pets={5} | Survivors={6} | TechParts={7} | Scenes=[0:MainMenu, 1:MainGame]",
                database.equipmentItems.Length,
                database.chestConfigs.Length,
                database.chapterConfigs.Length,
                database.talentConfigs.Length,
                database.missionConfigs.Length,
                database.petDefinitions != null ? database.petDefinitions.Length : 0,
                database.survivorDefinitions != null ? database.survivorDefinitions.Length : 0,
                database.techPartDefinitions != null ? database.techPartDefinitions.Length : 0);
            Debug.Log("[MainMenuBootstrapBuilder] " + summary);
            return summary;
        }

        private static void EnsureAllDirectories()
        {
            EnsureFolder(MetaSoRoot);
            EnsureFolder(EquipmentSoDir);
            EnsureFolder(ChestsSoDir);
            EnsureFolder(ChaptersSoDir);
            EnsureFolder(TalentsSoDir);
            EnsureFolder(MissionsSoDir);
            EnsureFolder(PetsSoDir);
            EnsureFolder(SurvivorsSoDir);
            EnsureFolder(TechPartsSoDir);
            EnsureFolder(ScenesDir);
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static Sprite LoadMetaSprite(string name)
        {
            string path = MetaArtDir + "/" + name + ".png";
            Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null)
            {
                Debug.LogWarning("[MainMenuBootstrapBuilder] Missing Meta sprite: " + path);
            }
            return s;
        }

        private static Sprite LoadGameplaySprite(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }
            string path = GameplayArtDir + "/" + name + ".png";
            Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null)
            {
                Debug.LogWarning("[MainMenuBootstrapBuilder] Missing Gameplay sprite: " + path);
            }
            return s;
        }

        private static MetaSprites LoadAllSprites()
        {
            return new MetaSprites
            {
                navShop = LoadMetaSprite("nav_shop"),
                navEquipment = LoadMetaSprite("nav_equipment"),
                navBattle = LoadMetaSprite("nav_battle"),
                navTalents = LoadMetaSprite("nav_talents"),
                navTrials = LoadMetaSprite("nav_trials"),
                iconEnergy = LoadMetaSprite("icon_energy"),
                iconGold = LoadMetaSprite("icon_gold"),
                iconGem = LoadMetaSprite("icon_gem"),
                iconSettings = LoadMetaSprite("icon_settings"),
                iconMail = LoadMetaSprite("icon_mail"),
                iconMission = LoadMetaSprite("icon_mission"),
                iconCalendar = LoadMetaSprite("icon_calendar"),
                iconPatrol = LoadMetaSprite("icon_patrol"),
                iconAdPlay = LoadMetaSprite("icon_ad_play"),
                iconRedDot = LoadMetaSprite("icon_red_dot"),
                iconLock = LoadMetaSprite("icon_lock"),
                iconSBadge = LoadMetaSprite("icon_s_badge"),
                iconRecycle = LoadMetaSprite("icon_recycle"),
                iconUnlimited = LoadMetaSprite("icon_unlimited"),
                chestArmy = LoadMetaSprite("chest_army"),
                chestEdf = LoadMetaSprite("chest_edf"),
                chestSGrade = LoadMetaSprite("chest_sgrade"),
                chestPet = LoadMetaSprite("chest_pet"),
                chestTech = LoadMetaSprite("chest_tech"),
                chestSurvivor = LoadMetaSprite("chest_survivor"),
                keyArmy = LoadMetaSprite("icon_key_army"),
                keyEdf = LoadMetaSprite("icon_key_edf"),
                keySGrade = LoadMetaSprite("icon_key_sgrade"),
                keyPet = LoadMetaSprite("icon_key_pet"),
                keyTech = LoadMetaSprite("icon_key_tech"),
                ticketSurvivor = LoadMetaSprite("icon_ticket_survivor"),
                iconDesign = LoadMetaSprite("icon_design"),
                iconPetCookie = LoadMetaSprite("icon_pet_cookie"),
                iconEssence = LoadMetaSprite("icon_essence"),
                slotWeapon = LoadMetaSprite("slot_weapon"),
                slotNecklace = LoadMetaSprite("slot_necklace"),
                slotGloves = LoadMetaSprite("slot_gloves"),
                slotSuit = LoadMetaSprite("slot_suit"),
                slotBelt = LoadMetaSprite("slot_belt"),
                slotBoots = LoadMetaSprite("slot_boots"),
                frameCommon = LoadMetaSprite("frame_common"),
                frameGood = LoadMetaSprite("frame_good"),
                frameBetter = LoadMetaSprite("frame_better"),
                frameExcellent = LoadMetaSprite("frame_excellent"),
                frameEpic = LoadMetaSprite("frame_epic"),
                frameLegend = LoadMetaSprite("frame_legend"),
                panel = LoadMetaSprite("meta_panel"),
                card = LoadMetaSprite("meta_card"),
                btnPrimary = LoadMetaSprite("meta_btn_primary"),
                btnGreen = LoadMetaSprite("meta_btn_green"),
                btnGold = LoadMetaSprite("meta_btn_gold"),
                btnRed = LoadMetaSprite("meta_btn_red"),
                tabActive = LoadMetaSprite("meta_tab_active"),
                tabInactive = LoadMetaSprite("meta_tab_inactive"),
                uiBarFill = AssetDatabase.LoadAssetAtPath<Sprite>(UIArtDir + "/ui_bar_fill.png"),
                playerHero = AssetDatabase.LoadAssetAtPath<Sprite>(GameplayArtDir + "/spr_player.png")
            };
        }

        private static T LoadOrCreateAsset<T>(string assetPath) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            if (File.Exists(assetPath))
            {
                AssetDatabase.DeleteAsset(assetPath);
            }

            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        // =====================================================================
        // 1. META SCRIPTABLEOBJECTS & DATABASE
        // =====================================================================

        private static MetaGameDatabaseSO BuildAllScriptableObjects(MetaSprites sprites)
        {
            EquipmentItemSO[] equipment = new EquipmentItemSO[]
            {
                CreateEquipment("eq_wpn_kunai", "Kunai", EquipmentSlot.Weapon, ItemGrade.Normal, WeaponId.Kunai, "eq_wpn_kunai", 25f, 6f, 0f, 0f,
                    "Auto-aiming ninja kunai that seeks the closest enemy."),
                CreateEquipment("eq_wpn_katana", "Katana", EquipmentSlot.Weapon, ItemGrade.Normal, WeaponId.Guardian, "eq_wpn_katana", 28f, 7f, 0f, 0f,
                    "Whirling blade mastery that deploys orbiting Guardian blades."),
                CreateEquipment("eq_wpn_lightchaser_s", "Lightchaser", EquipmentSlot.Weapon, ItemGrade.SGrade, WeaponId.LightningEmitter, "eq_wpn_lightchaser_s", 42f, 10f, 0.08f, 0f,
                    "S-Grade Eternal weapon calling high-voltage lightning strikes with +8% Crit."),
                CreateEquipment("eq_wpn_voidstaff", "Force Staff", EquipmentSlot.Weapon, ItemGrade.Normal, WeaponId.Forcefield, "eq_wpn_voidstaff", 26f, 6f, 0f, 0f,
                    "Projects a slowing kinetic Forcefield around the survivor."),
                CreateEquipment("eq_neck_trendy", "Trendy Charm", EquipmentSlot.Necklace, ItemGrade.Normal, WeaponId.Kunai, "eq_neck_trendy", 15f, 4f, 0.04f, 0f,
                    "Sleek survivor charm granting ATK and +4% Crit at Excellent."),
                CreateEquipment("eq_gloves_fingerless", "Fingerless Gloves", EquipmentSlot.Gloves, ItemGrade.Normal, WeaponId.Kunai, "eq_gloves_fingerless", 18f, 4f, 0.06f, 0f,
                    "Tactical grip gloves boosting ATK and +6% Crit at Excellent."),
                CreateEquipment("eq_suit_tactical", "Tactical Vest", EquipmentSlot.Suit, ItemGrade.Normal, WeaponId.Kunai, "eq_suit_tactical", 60f, 15f, 0f, 0f,
                    "Reinforced Kevlar vest providing solid Max HP."),
                CreateEquipment("eq_suit_eternal_s", "Eternal Suit", EquipmentSlot.Suit, ItemGrade.SGrade, WeaponId.Kunai, "eq_suit_eternal_s", 95f, 22f, 0f, 0f,
                    "S-Grade Eternal nano-armor granting massive Max HP."),
                CreateEquipment("eq_belt_stylish", "Stylish Belt", EquipmentSlot.Belt, ItemGrade.Normal, WeaponId.Kunai, "eq_belt_stylish", 45f, 12f, 0f, 0f,
                    "Utility belt that bolsters survivor durability."),
                CreateEquipment("eq_boots_lightrunners", "Light Runners", EquipmentSlot.Boots, ItemGrade.Normal, WeaponId.Kunai, "eq_boots_lightrunners", 40f, 10f, 0f, 0.08f,
                    "Lightweight combat boots granting HP and +8% Move Speed at Excellent.")
            };

            ChestConfigSO[] chests = new ChestConfigSO[]
            {
                CreateChest(
                    "Chest_ArmyCrate",
                    ChestType.ArmyCrate,
                    "Army Crate",
                    "Standard supply drop (Common - Better). 1x Free Daily Ad!",
                    sprites.chestArmy,
                    CurrencyType.ArmyKey,
                    80,
                    720,
                    true,
                    0,
                    0,
                    new ChestRarityWeight[]
                    {
                        new ChestRarityWeight { rarity = ItemRarity.Common, weight = 60f },
                        new ChestRarityWeight { rarity = ItemRarity.Good, weight = 30f },
                        new ChestRarityWeight { rarity = ItemRarity.Better, weight = 10f }
                    },
                    Array.Empty<string>()),
                CreateChest(
                    "Chest_EDFSupplies",
                    ChestType.EDFSupplies,
                    "EDF Supplies",
                    "Elite supply drop (Good - Excellent). Guaranteed Excellent every 10 pulls!",
                    sprites.chestEdf,
                    CurrencyType.EDFKey,
                    300,
                    2680,
                    false,
                    10,
                    0,
                    new ChestRarityWeight[]
                    {
                        new ChestRarityWeight { rarity = ItemRarity.Good, weight = 55f },
                        new ChestRarityWeight { rarity = ItemRarity.Better, weight = 35f },
                        new ChestRarityWeight { rarity = ItemRarity.Excellent, weight = 10f }
                    },
                    Array.Empty<string>()),
                CreateChest(
                    "Chest_SGradeSupplies",
                    ChestType.SGradeSupplies,
                    "S-Grade Supplies",
                    "Guaranteed Excellent in 10 pulls, S-Grade Excellent in 50 pulls!",
                    sprites.chestSGrade,
                    CurrencyType.SGradeKey,
                    300,
                    2680,
                    false,
                    10,
                    50,
                    new ChestRarityWeight[]
                    {
                        new ChestRarityWeight { rarity = ItemRarity.Good, weight = 50f },
                        new ChestRarityWeight { rarity = ItemRarity.Better, weight = 38f },
                        new ChestRarityWeight { rarity = ItemRarity.Excellent, weight = 12f }
                    },
                    new string[] { "eq_wpn_lightchaser_s", "eq_suit_eternal_s" }),
                CreateChest(
                    "Chest_PetSupplies",
                    ChestType.PetSupplies,
                    "Pet Supplies",
                    "Adopt battle companions + Pet Cookies! 1x Free Daily Ad & 10-pull Excellent pity.",
                    sprites.chestPet,
                    CurrencyType.PetKey,
                    250,
                    2280,
                    true,
                    10,
                    0,
                    new ChestRarityWeight[]
                    {
                        new ChestRarityWeight { rarity = ItemRarity.Common, weight = 50f },
                        new ChestRarityWeight { rarity = ItemRarity.Good, weight = 28f },
                        new ChestRarityWeight { rarity = ItemRarity.Better, weight = 14f },
                        new ChestRarityWeight { rarity = ItemRarity.Excellent, weight = 8f }
                    },
                    Array.Empty<string>()),
                CreateChest(
                    "Chest_TechPartCrate",
                    ChestType.TechPartCrate,
                    "Tech Part Crate",
                    "Unlock weapon resonance Tech Parts! Guaranteed Excellent every 10 pulls.",
                    sprites.chestTech,
                    CurrencyType.TechKey,
                    200,
                    1800,
                    false,
                    10,
                    0,
                    new ChestRarityWeight[]
                    {
                        new ChestRarityWeight { rarity = ItemRarity.Common, weight = 50f },
                        new ChestRarityWeight { rarity = ItemRarity.Good, weight = 28f },
                        new ChestRarityWeight { rarity = ItemRarity.Better, weight = 14f },
                        new ChestRarityWeight { rarity = ItemRarity.Excellent, weight = 8f }
                    },
                    Array.Empty<string>()),
                CreateChest(
                    "Chest_SurvivorCapsule",
                    ChestType.SurvivorCapsule,
                    "Survivor Capsule",
                    "Recruit playable heroes with Survivor Shards & Essence! 10-pull Rare/S-Grade Jackpot!",
                    sprites.chestSurvivor,
                    CurrencyType.SurvivorTicket,
                    300,
                    2680,
                    false,
                    10,
                    0,
                    new ChestRarityWeight[]
                    {
                        new ChestRarityWeight { rarity = ItemRarity.Better, weight = 55f },
                        new ChestRarityWeight { rarity = ItemRarity.Excellent, weight = 33f },
                        new ChestRarityWeight { rarity = ItemRarity.Epic, weight = 12f }
                    },
                    new string[] { "surv_yang" })
            };

            ChapterConfigSO[] chapters = new ChapterConfigSO[]
            {
                CreateChapter(1, "Urban Outskirts", "2-min blitz: survive the initial downtown outbreak.", 5, 120f, new float[] { 0.67f, 1.33f, 2f }, 1.00f, 1.00f, 1.00f, 450, 80, 180, 25,
                    new int[] { 50, 100, 200 }, new int[] { 300, 600, 1200 }),
                CreateChapter(2, "Neon Subway", "3-min run: fast pushers surge through dark platforms.", 5, 180f, new float[] { 1f, 2f, 3f }, 1.35f, 1.05f, 1.30f, 620, 110, 250, 35,
                    new int[] { 60, 120, 240 }, new int[] { 450, 900, 1800 }),
                CreateChapter(3, "Shattered Highway", "5-min siege: heavy tank phalanxes lock down the freeway.", 5, 300f, new float[] { 1.67f, 3.33f, 5f }, 1.75f, 1.10f, 1.65f, 820, 145, 330, 48,
                    new int[] { 75, 150, 300 }, new int[] { 600, 1200, 2400 }),
                CreateChapter(4, "Bio-Lab Ruins", "2-min blitz: mutated vanguards guard the quarantine core.", 5, 120f, new float[] { 0.67f, 1.33f, 2f }, 2.15f, 1.15f, 2.00f, 1050, 185, 420, 62,
                    new int[] { 90, 180, 360 }, new int[] { 800, 1600, 3200 }),
                CreateChapter(5, "Frost Overpass", "3-min run: relentless hordes converge across icy bridges.", 5, 180f, new float[] { 1f, 2f, 3f }, 2.55f, 1.20f, 2.40f, 1300, 230, 510, 78,
                    new int[] { 110, 220, 440 }, new int[] { 1050, 2100, 4200 }),
                CreateChapter(6, "Obsidian Citadel", "5-min gauntlet: the swarm epicenter — only legends survive.", 5, 300f, new float[] { 1.67f, 3.33f, 5f }, 3.00f, 1.25f, 2.80f, 1600, 280, 600, 96,
                    new int[] { 150, 300, 600 }, new int[] { 1400, 2800, 5600 })
            };

            TalentConfigSO[] talents = new TalentConfigSO[]
            {
                CreateTalent("Talent_Strength", "talent_strength", "Strength", "Permanently increases Base ATK.", TalentStatType.FlatAtk, 1, 20, 200, 150, 12f),
                CreateTalent("Talent_Vitality", "talent_vitality", "Vitality", "Permanently increases Base Max HP.", TalentStatType.FlatHp, 1, 20, 200, 150, 35f),
                CreateTalent("Talent_PatrolYield", "talent_patrol_yield", "Patrol Yield", "Increases Idle & Quick Patrol rewards.", TalentStatType.PatrolYieldPct, 2, 15, 300, 200, 0.05f),
                CreateTalent("Talent_LevelHeal", "talent_level_heal", "Level Heal", "Restores HP every time you level up in battle.", TalentStatType.HealOnLevelUp, 2, 15, 300, 200, 10f),
                CreateTalent("Talent_SwiftBoots", "talent_swift_boots", "Swift Boots", "Increases movement speed during survival runs.", TalentStatType.MoveSpeedPct, 3, 10, 400, 250, 0.02f),
                CreateTalent("Talent_Precision", "talent_precision", "Precision", "Increases Critical Hit chance for all weapons.", TalentStatType.CritChancePct, 4, 10, 500, 300, 0.02f)
            };

            MissionConfigSO[] missions = new MissionConfigSO[]
            {
                CreateMission("Mission_Daily_OpenChest", "daily_open_chest", "Open 1 Supply Chest", false, MissionType.OpenChests, 1, 20, 300, 20),
                CreateMission("Mission_Daily_QuickPatrol", "daily_quick_patrol", "Complete 1 Quick Patrol", false, MissionType.DoQuickPatrol, 1, 20, 350, 20),
                CreateMission("Mission_Daily_Kill50", "daily_kill_50", "Defeat 50 Enemies", false, MissionType.KillEnemies, 50, 20, 400, 25),
                CreateMission("Mission_Daily_UpgradeGear", "daily_upgrade_gear", "Upgrade Gear 1 Time", false, MissionType.UpgradeGear, 1, 20, 300, 20),
                CreateMission("Mission_Daily_WatchAd", "daily_watch_ad", "Watch 1 Rewarded Video", false, MissionType.WatchAd, 1, 20, 250, 30),
                CreateMission("Mission_Weekly_Open10", "weekly_open_10_chests", "Open 10 Supply Chests", true, MissionType.OpenChests, 10, 35, 1500, 100),
                CreateMission("Mission_Weekly_Kill300", "weekly_kill_300", "Defeat 300 Enemies", true, MissionType.KillEnemies, 300, 35, 2000, 120),
                CreateMission("Mission_Weekly_Play3", "weekly_play_3_battles", "Play 3 Survival Battles", true, MissionType.PlayBattle, 3, 30, 1500, 100)
            };

            PetDefinitionSO[] pets = new PetDefinitionSO[]
            {
                CreatePet("Pet_Croaky", "pet_croaky", "Croaky", PetArchetype.Croaky,
                    "icon_pet_croaky", "spr_pet_croaky", "spr_petproj_acid",
                    22f, 5f, 65f, 15f, 2.4f, 1.35f,
                    "Launches corrosive acid pools that burn and slow approaching enemies."),
                CreatePet("Pet_Murica", "pet_murica", "Murica", PetArchetype.Murica,
                    "icon_pet_murica", "spr_pet_murica", "spr_petproj_feather",
                    28f, 6f, 55f, 13f, 1.9f, 1.55f,
                    "Fires rapid piercing eagle feathers directly at the nearest foe."),
                CreatePet("Pet_Rex", "pet_rex", "Rex", PetArchetype.Rex,
                    "icon_pet_rex", "spr_pet_rex", "spr_petproj_sonic",
                    24f, 5.5f, 80f, 18f, 2.5f, 1.45f,
                    "Unleashes an expanding sonic roar wave that knocks back enemies."),
                CreatePet("Pet_Cheshire", "pet_cheshire", "Cheshire", PetArchetype.Cheshire,
                    "icon_pet_cheshire", "spr_pet_cheshire", "spr_petproj_claw",
                    26f, 6f, 62f, 14f, 2.1f, 1.40f,
                    "Sends spectral claw waves that slice foes and restore +2 HP on hit.")
            };

            SurvivorDefinitionSO[] survivors = new SurvivorDefinitionSO[]
            {
                CreateSurvivor("Survivor_Common", "surv_common", "Common", "Field Survivor",
                    ItemGrade.Normal, SurvivorInnateKind.TacticalBoost,
                    "icon_surv_common", "spr_player", null,
                    0, 20f, 6f, 80f, 20f, 0f, 0f, 0.05f,
                    "Tactical Boost: Balanced veteran emitting periodic inspiration pulses."),
                CreateSurvivor("Survivor_Tsukuyomi", "surv_tsukuyomi", "Tsukuyomi", "Moonlight Ronin",
                    ItemGrade.Normal, SurvivorInnateKind.MoonshadeSlash,
                    "icon_surv_tsukuyomi", "spr_hero_tsukuyomi", "spr_vfx_moonshade",
                    30, 32f, 8f, 95f, 22f, 0.08f, 0f, 0.05f,
                    "Moonshade Slash: Unleashes a wide piercing violet crescent wave (2.2x DMG)."),
                CreateSurvivor("Survivor_King", "surv_king", "King", "Deadeye Striker",
                    ItemGrade.Normal, SurvivorInnateKind.SurvivorInstinct,
                    "icon_surv_king", "spr_hero_king", null,
                    30, 30f, 8f, 100f, 24f, 0.25f, 0.50f, 0.05f,
                    "Survivor Instinct: +25% Crit Chance & +50% Crit Damage with golden aura pulses."),
                CreateSurvivor("Survivor_MasterYang", "surv_yang", "Master Yang", "S-Grade Grandmaster",
                    ItemGrade.SGrade, SurvivorInnateKind.TaiChiHarmony,
                    "icon_surv_yang_s", "spr_hero_yang_s", "spr_vfx_taichi_orb",
                    50, 50f, 12f, 150f, 32f, 0.12f, 0.25f, 0.08f,
                    "Tai Chi Harmony: Orbiting Yin-Yang Ki Orbs damage foes & heal +3 HP every 5s.")
            };

            TechPartDefinitionSO[] techParts = new TechPartDefinitionSO[]
            {
                CreateTechPart("Tech_Kunai", "tech_kunai", "Precision Device", true,
                    WeaponId.Kunai, "tech_kunai", "icon_tech_kunai",
                    26f, 6f, 0.22f,
                    "Kunai gains bonus pierce and higher projectile velocity."),
                CreateTechPart("Tech_Lightning", "tech_lightning", "Phase Converter", true,
                    WeaponId.LightningEmitter, "tech_lightning", "icon_tech_lightning",
                    28f, 6f, 0.22f,
                    "Lightning Emitter fires extra bolts with wider shock AoE."),
                CreateTechPart("Tech_Soccer", "tech_soccer", "Quantum Polarizer", true,
                    WeaponId.SoccerBall, "tech_soccer", "icon_tech_soccer",
                    25f, 6f, 0.25f,
                    "Soccer Ball deals bonus bounce damage and lasts longer."),
                CreateTechPart("Tech_Guardian", "tech_guardian", "Exo-Skeleton Core", false,
                    WeaponId.Guardian, "tech_guardian", "icon_tech_guardian",
                    75f, 16f, 0.22f,
                    "Guardian blades spin faster with amplified knockback force."),
                CreateTechPart("Tech_Forcefield", "tech_forcefield", "Subverter", false,
                    WeaponId.Forcefield, "tech_forcefield", "icon_tech_forcefield",
                    80f, 18f, 0.22f,
                    "Forcefield expands aura radius and deepens enemy slow."),
                CreateTechPart("Tech_Molotov", "tech_molotov_brick", "Nanobot Fuel Cell", false,
                    WeaponId.Molotov, "tech_molotov_brick", "icon_tech_molotov",
                    78f, 17f, 0.24f,
                    "Molotov & Brick deal bonus damage over a wider blast area.")
            };

            MetaGameDatabaseSO db = LoadOrCreateAsset<MetaGameDatabaseSO>(DatabaseAssetPath);
            db.equipmentItems = equipment;
            db.chestConfigs = chests;
            db.chapterConfigs = chapters;
            db.talentConfigs = talents;
            db.missionConfigs = missions;
            db.petDefinitions = pets;
            db.survivorDefinitions = survivors;
            db.techPartDefinitions = techParts;
            db.SetupVisualCatalog(
                sprites.iconGold,
                sprites.iconGem,
                sprites.iconEnergy,
                sprites.keyArmy,
                sprites.keyEdf,
                sprites.keySGrade,
                sprites.iconDesign,
                sprites.keyPet,
                sprites.keyTech,
                sprites.ticketSurvivor,
                sprites.iconPetCookie,
                sprites.iconEssence,
                sprites.slotWeapon,
                sprites.slotNecklace,
                sprites.slotGloves,
                sprites.slotSuit,
                sprites.slotBelt,
                sprites.slotBoots,
                sprites.frameCommon,
                sprites.frameGood,
                sprites.frameBetter,
                sprites.frameExcellent,
                sprites.frameEpic,
                sprites.frameLegend,
                mail: sprites.iconMail,
                mission: sprites.iconMission,
                calendar: sprites.iconCalendar,
                patrol: sprites.iconPatrol,
                adPlay: sprites.iconAdPlay,
                lockIcon: sprites.iconLock,
                sBadge: sprites.iconSBadge,
                recycle: sprites.iconRecycle,
                unlimited: sprites.iconUnlimited,
                armyChest: sprites.chestArmy,
                edfChest: sprites.chestEdf,
                sGradeChest: sprites.chestSGrade,
                petChest: sprites.chestPet,
                techChest: sprites.chestTech,
                survivorChest: sprites.chestSurvivor);
            EditorUtility.SetDirty(db);
            return db;
        }

        private static EquipmentItemSO CreateEquipment(
            string itemId,
            string displayName,
            EquipmentSlot slot,
            ItemGrade grade,
            WeaponId weaponId,
            string spriteName,
            float baseStat,
            float perLevel,
            float bonusCrit,
            float bonusSpeed,
            string description)
        {
            EquipmentItemSO so = LoadOrCreateAsset<EquipmentItemSO>(EquipmentSoDir + "/" + itemId + ".asset");
            so.itemId = itemId;
            so.displayName = displayName;
            so.slot = slot;
            so.grade = grade;
            so.gameplayWeaponId = weaponId;
            so.icon = LoadMetaSprite(spriteName);
            so.baseStatValue = baseStat;
            so.statPerLevel = perLevel;
            so.bonusCritChance = bonusCrit;
            so.bonusMoveSpeedPct = bonusSpeed;
            so.description = description;

            string statTag = MetaSlotUtility.IsAttackSlot(slot) ? "ATK" : "HP";
            string excExtra = bonusCrit > 0f
                ? " + " + Mathf.RoundToInt(bonusCrit * 100f) + "% Crit"
                : (bonusSpeed > 0f ? " + " + Mathf.RoundToInt(bonusSpeed * 100f) + "% Speed" : string.Empty);

            so.rarityPerkDescriptions = new string[]
            {
                "Common: Base " + statTag + " stats.",
                "Good: +25% base " + statTag + " scaling.",
                "Better: +5% Total " + statTag + " bonus.",
                "Excellent: +10% Total " + statTag + excExtra + ".",
                "Epic: +20% Total " + statTag + " mastery.",
                "Legend: +35% Total " + statTag + " ultimate power."
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static ChestConfigSO CreateChest(
            string fileName,
            ChestType type,
            string displayName,
            string subtitle,
            Sprite icon,
            CurrencyType keyCurrency,
            int gemSingle,
            int gemTen,
            bool allowFreeAd,
            int excellentPity,
            int sGradePity,
            ChestRarityWeight[] weights,
            string[] sGradePool)
        {
            ChestConfigSO so = LoadOrCreateAsset<ChestConfigSO>(ChestsSoDir + "/" + fileName + ".asset");
            so.chestType = type;
            so.displayName = displayName;
            so.subtitle = subtitle;
            so.icon = icon;
            so.keyCurrency = keyCurrency;
            so.gemCostSingle = gemSingle;
            so.gemCostTen = gemTen;
            so.allowDailyFreeAd = allowFreeAd;
            so.excellentPityInterval = excellentPity;
            so.sGradePityInterval = sGradePity;
            so.rarityWeights = weights;
            so.sGradePoolItemIds = sGradePool;
            EditorUtility.SetDirty(so);
            return so;
        }

        private static ChapterConfigSO CreateChapter(
            int index,
            string name,
            string subtitle,
            int energyCost,
            float durationSeconds,
            float[] milestoneMinutes,
            float hpMult,
            float spdMult,
            float rewardMult,
            int baseGold,
            int baseXp,
            int patrolGoldHr,
            int patrolXpHr,
            int[] milestoneGems,
            int[] milestoneGold)
        {
            string fileName = string.Format("Chapter_{0:00}.asset", index);
            ChapterConfigSO so = LoadOrCreateAsset<ChapterConfigSO>(ChaptersSoDir + "/" + fileName);
            so.chapterIndex = index;
            so.chapterName = name;
            so.subtitle = subtitle;
            so.energyCost = energyCost;
            so.durationSeconds = durationSeconds;
            so.difficultyHpMult = hpMult;
            so.difficultySpeedMult = spdMult;
            so.rewardMultiplier = rewardMult;
            so.baseGoldReward = baseGold;
            so.baseXpReward = baseXp;
            so.patrolGoldPerHour = patrolGoldHr;
            so.patrolXpPerHour = patrolXpHr;
            so.milestoneMinutes = milestoneMinutes;
            so.milestoneGemRewards = milestoneGems;
            so.milestoneGoldRewards = milestoneGold;
            EditorUtility.SetDirty(so);
            return so;
        }

        private static TalentConfigSO CreateTalent(
            string fileName,
            string talentId,
            string displayName,
            string description,
            TalentStatType statType,
            int reqAccountLevel,
            int maxLevel,
            int baseGold,
            int goldPerLevel,
            float valuePerLevel)
        {
            TalentConfigSO so = LoadOrCreateAsset<TalentConfigSO>(TalentsSoDir + "/" + fileName + ".asset");
            so.talentId = talentId;
            so.displayName = displayName;
            so.description = description;
            so.statType = statType;
            so.requiredAccountLevel = reqAccountLevel;
            so.maxLevel = maxLevel;
            so.baseGoldCost = baseGold;
            so.goldCostPerLevel = goldPerLevel;
            so.valuePerLevel = valuePerLevel;
            EditorUtility.SetDirty(so);
            return so;
        }

        private static MissionConfigSO CreateMission(
            string fileName,
            string missionId,
            string title,
            bool isWeekly,
            MissionType missionType,
            int targetCount,
            int activityPoints,
            int goldReward,
            int gemReward)
        {
            MissionConfigSO so = LoadOrCreateAsset<MissionConfigSO>(MissionsSoDir + "/" + fileName + ".asset");
            so.missionId = missionId;
            so.title = title;
            so.isWeekly = isWeekly;
            so.missionType = missionType;
            so.targetCount = targetCount;
            so.activityPoints = activityPoints;
            so.goldReward = goldReward;
            so.gemReward = gemReward;
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PetDefinitionSO CreatePet(
            string fileName,
            string petId,
            string displayName,
            PetArchetype archetype,
            string iconName,
            string worldSpriteName,
            string projSpriteName,
            float baseAtk,
            float atkPerLevel,
            float baseHp,
            float hpPerLevel,
            float attackCooldown,
            float skillDmgMult,
            string skillDesc)
        {
            PetDefinitionSO so = LoadOrCreateAsset<PetDefinitionSO>(PetsSoDir + "/" + fileName + ".asset");
            so.petId = petId;
            so.displayName = displayName;
            so.archetype = archetype;
            so.icon = LoadMetaSprite(iconName);
            so.worldSprite = LoadGameplaySprite(worldSpriteName);
            so.projectileSprite = LoadGameplaySprite(projSpriteName);
            so.baseAtk = baseAtk;
            so.atkPerLevel = atkPerLevel;
            so.baseHp = baseHp;
            so.hpPerLevel = hpPerLevel;
            so.attackCooldown = attackCooldown;
            so.skillDamageMultiplier = skillDmgMult;
            so.skillDescription = skillDesc;
            EditorUtility.SetDirty(so);
            return so;
        }

        private static SurvivorDefinitionSO CreateSurvivor(
            string fileName,
            string survivorId,
            string displayName,
            string title,
            ItemGrade grade,
            SurvivorInnateKind innateKind,
            string portraitIconName,
            string worldSpriteName,
            string innateVfxName,
            int unlockShardCost,
            float baseAtk,
            float atkPerLevel,
            float baseHp,
            float hpPerLevel,
            float bonusCrit,
            float bonusCritDamage,
            float allSurvAtkPct,
            string innateDesc)
        {
            SurvivorDefinitionSO so = LoadOrCreateAsset<SurvivorDefinitionSO>(SurvivorsSoDir + "/" + fileName + ".asset");
            so.survivorId = survivorId;
            so.displayName = displayName;
            so.title = title;
            so.grade = grade;
            so.innateKind = innateKind;
            so.portraitIcon = LoadMetaSprite(portraitIconName);
            so.worldSprite = LoadGameplaySprite(worldSpriteName);
            so.innateVfxSprite = LoadGameplaySprite(innateVfxName);
            so.unlockShardCost = unlockShardCost;
            so.baseAtk = baseAtk;
            so.atkPerLevel = atkPerLevel;
            so.baseHp = baseHp;
            so.hpPerLevel = hpPerLevel;
            so.bonusCritChance = bonusCrit;
            so.bonusCritDamage = bonusCritDamage;
            so.allSurvivorBonusAtkPct = allSurvAtkPct;
            so.innateDescription = innateDesc;
            EditorUtility.SetDirty(so);
            return so;
        }

        private static TechPartDefinitionSO CreateTechPart(
            string fileName,
            string partId,
            string displayName,
            bool isAttackSlot,
            WeaponId targetWeapon,
            string modifierKey,
            string iconName,
            float baseStat,
            float statPerLevel,
            float baseEffectMagnitude,
            string resonanceDesc)
        {
            TechPartDefinitionSO so = LoadOrCreateAsset<TechPartDefinitionSO>(TechPartsSoDir + "/" + fileName + ".asset");
            so.partId = partId;
            so.displayName = displayName;
            so.isAttackSlot = isAttackSlot;
            so.targetWeapon = targetWeapon;
            so.modifierKey = modifierKey;
            so.icon = LoadMetaSprite(iconName);
            so.baseStat = baseStat;
            so.statPerLevel = statPerLevel;
            so.baseEffectMagnitude = baseEffectMagnitude;
            so.resonanceDescription = resonanceDesc;
            EditorUtility.SetDirty(so);
            return so;
        }

        // =====================================================================
        // 2. MAIN MENU SCENE (MainMenu.unity)
        // =====================================================================

        private static void BuildMainMenuScene(MetaGameDatabaseSO database, MetaSprites sprites)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Main Camera
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = BgDarkNavy;
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            camGo.AddComponent<AudioListener>();

            // EventSystem (Unity 6 New Input System)
            GameObject esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            // AppBootstrap (DontDestroyOnLoad persistent service container)
            GameObject bootGo = new GameObject("AppBootstrap");
            AppBootstrap bootstrap = bootGo.AddComponent<AppBootstrap>();
            bootstrap.SetupReferences(database);
            bootGo.AddComponent<SaveManager>();
            bootGo.AddComponent<StatAggregator>();
            bootGo.AddComponent<RedDotManager>();
            bootGo.AddComponent<TimeAndEnergyService>();
            bootGo.AddComponent<MockAdService>();
            bootGo.AddComponent<MockIAPService>();
            bootGo.AddComponent<EquipmentManager>();
            bootGo.AddComponent<FutureSystemsStubs>();
            bootGo.AddComponent<PetManager>();
            bootGo.AddComponent<TechPartManager>();
            bootGo.AddComponent<SurvivorManager>();
            bootGo.AddComponent<CollectibleManagerStub>();
            bootGo.AddComponent<ProceduralAudioManager>();
            bootGo.AddComponent<TalentSystem>();
            bootGo.AddComponent<PatrolSystem>();
            bootGo.AddComponent<ChapterManager>();
            bootGo.AddComponent<MissionSystem>();
            bootGo.AddComponent<MailAndLoginSystem>();
            bootGo.AddComponent<SettingsAndCodesService>();
            bootGo.AddComponent<ChestGachaSystem>();
            bootGo.AddComponent<DailyShopSystem>();
            bootGo.AddComponent<GemAndAdStore>();

            // Root Canvas (1080x1920 Portrait)
            GameObject canvasGo = new GameObject("MetaUI_Canvas");
            canvasGo.layer = LayerMask.NameToLayer("UI");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;

            canvasGo.AddComponent<GraphicRaycaster>();
            MetaNavigationController navController = canvasGo.AddComponent<MetaNavigationController>();

            // Full-screen solid navy backdrop
            RectTransform bgRt = CreateRect("BackgroundFill", canvasGo.transform);
            StretchFull(bgRt);
            Image bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.color = BgDarkNavy;
            bgImg.raycastTarget = false;

            // Safe Area Root
            RectTransform safeRoot = CreateRect("SafeAreaRoot", canvasGo.transform);
            StretchFull(safeRoot);
            safeRoot.gameObject.AddComponent<SafeAreaFitter>();

            // Persistent Top Bar (120px)
            BuildTopBar(safeRoot, navController, sprites);

            // Middle Content Area (top -120, bottom +150)
            RectTransform contentArea = CreateRect("ContentArea", safeRoot);
            StretchFull(contentArea, 0f, 0f, 150f, 120f);

            // Modals & Overlays Layer (above content & bottom nav; controller host stays active)
            RectTransform modalsLayer = CreateRect("ModalsLayer", safeRoot);
            StretchFull(modalsLayer);

            // Build all 4 Battle-accessible Modals first so BattleTabView can receive references
            PatrolModalView patrolModal = BuildPatrolModal(modalsLayer, sprites);
            MissionsModalView missionsModal = BuildMissionsModal(modalsLayer, sprites);
            MailAndLoginModalView mailLoginModal = BuildMailAndLoginModal(modalsLayer, sprites);
            SettingsModalView settingsModal = BuildSettingsModal(modalsLayer, sprites);

            // Build all 5 Tabs
            GameObject shopTab = BuildShopTab(contentArea, modalsLayer, sprites);
            GameObject equipmentTab = BuildEquipmentTab(contentArea, modalsLayer, sprites);
            GameObject battleTab = BuildBattleTab(contentArea, sprites, patrolModal, missionsModal, mailLoginModal, settingsModal);
            GameObject talentsTab = BuildTalentsTab(contentArea, sprites);
            GameObject trialsTab = BuildTrialsTab(contentArea, sprites);

            GameObject[] tabRoots = new GameObject[] { shopTab, equipmentTab, battleTab, talentsTab, trialsTab };
            for (int i = 0; i < tabRoots.Length; i++)
            {
                if (tabRoots[i].GetComponent<CanvasGroup>() == null)
                {
                    tabRoots[i].AddComponent<CanvasGroup>();
                }
                tabRoots[i].SetActive(i == MetaNavigationController.TabBattle);
            }

            // Persistent Bottom 5-Tab Nav Bar (150px)
            BuildBottomNavBar(safeRoot, navController, tabRoots, sprites);

            // Ensure ModalsLayer renders on top of BottomNavBar
            modalsLayer.SetAsLastSibling();

            // Global Overlays (Reward Popup, Ad Overlay, IAP Popup, Toast Banner)
            BuildGlobalOverlays(modalsLayer, navController, sprites);

            // Attach springy tactile ModernButtonFeedback to every interactive Button in MainMenu
            AttachModernButtonFeedbackToAll(canvasGo);

            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
        }

        // ---------------------------------------------------------------------
        // TOP BAR & BOTTOM NAV BAR
        // ---------------------------------------------------------------------

        private static void BuildTopBar(RectTransform safeRoot, MetaNavigationController nav, MetaSprites sprites)
        {
            RectTransform topBar = CreateRect("TopBar", safeRoot);
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.anchoredPosition = Vector2.zero;
            topBar.sizeDelta = new Vector2(0f, 120f);

            Image barBg = topBar.gameObject.AddComponent<Image>();
            barBg.sprite = sprites.panel;
            barBg.type = Image.Type.Sliced;
            barBg.color = PanelSlate;

            // P1-17: Responsive stretched HorizontalLayoutGroup so 20:9 / 21:9 screens never clip
            HorizontalLayoutGroup topHlg = topBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            topHlg.padding = new RectOffset(14, 14, 16, 16);
            topHlg.spacing = 12f;
            topHlg.childAlignment = TextAnchor.MiddleCenter;
            topHlg.childControlWidth = true;
            topHlg.childControlHeight = true;
            topHlg.childForceExpandWidth = true;
            topHlg.childForceExpandHeight = true;

            // 1. Account Level & XP Bar
            RectTransform lvlBox = CreateRect("AccountLevelBox", topBar);
            LayoutElement lvlLe = lvlBox.gameObject.AddComponent<LayoutElement>();
            lvlLe.flexibleWidth = 0.88f;
            lvlLe.minWidth = 180f;

            Image lvlBg = lvlBox.gameObject.AddComponent<Image>();
            lvlBg.sprite = sprites.card;
            lvlBg.type = Image.Type.Sliced;
            lvlBg.color = CardInset;

            TMP_Text accountLvlText = CreateTMP("AccountLevelText", lvlBox, "Lv.1", 26f, FontStyles.Bold, TextHeading, TextAlignmentOptions.MidlineLeft);
            accountLvlText.rectTransform.anchorMin = new Vector2(0f, 0.44f);
            accountLvlText.rectTransform.anchorMax = new Vector2(1f, 1f);
            accountLvlText.rectTransform.offsetMin = new Vector2(14f, 0f);
            accountLvlText.rectTransform.offsetMax = new Vector2(-12f, -4f);
            accountLvlText.enableAutoSizing = true;
            accountLvlText.fontSizeMin = 16f;
            accountLvlText.fontSizeMax = 26f;

            RectTransform xpTrack = CreateRect("XpTrack", lvlBox);
            xpTrack.anchorMin = new Vector2(0f, 0f);
            xpTrack.anchorMax = new Vector2(1f, 0f);
            xpTrack.pivot = new Vector2(0.5f, 0f);
            xpTrack.anchoredPosition = new Vector2(0f, 12f);
            xpTrack.sizeDelta = new Vector2(-24f, 16f);
            Image xpTrackImg = xpTrack.gameObject.AddComponent<Image>();
            xpTrackImg.color = new Color(0.045f, 0.050f, 0.065f, 1f);

            RectTransform xpFillRt = CreateRect("XpFill", xpTrack);
            StretchFull(xpFillRt);
            Image xpFillImg = xpFillRt.gameObject.AddComponent<Image>();
            xpFillImg.sprite = sprites.uiBarFill != null ? sprites.uiBarFill : sprites.btnPrimary;
            xpFillImg.type = Image.Type.Filled;
            xpFillImg.fillMethod = Image.FillMethod.Horizontal;
            xpFillImg.fillOrigin = 0;
            xpFillImg.fillAmount = 0.25f;
            xpFillImg.color = BarFillFrost;

            // 2. Energy Pill
            RectTransform energyBox = CreateTopCurrencyPill("EnergyPill", topBar, 1.16f, sprites.card, sprites.iconEnergy);
            TMP_Text energyText = CreateTMP("EnergyText", energyBox, "30/30", 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            energyText.rectTransform.anchorMin = new Vector2(0f, 0.44f);
            energyText.rectTransform.anchorMax = new Vector2(1f, 1f);
            energyText.rectTransform.offsetMin = new Vector2(58f, 0f);
            energyText.rectTransform.offsetMax = new Vector2(-74f, -4f);
            energyText.enableAutoSizing = true;
            energyText.fontSizeMin = 14f;
            energyText.fontSizeMax = 24f;

            TMP_Text energyTimerText = CreateTMP("EnergyTimerText", energyBox, "FULL", 18f, FontStyles.Normal, TextMuted, TextAlignmentOptions.MidlineLeft);
            energyTimerText.rectTransform.anchorMin = new Vector2(0f, 0f);
            energyTimerText.rectTransform.anchorMax = new Vector2(1f, 0.46f);
            energyTimerText.rectTransform.offsetMin = new Vector2(58f, 4f);
            energyTimerText.rectTransform.offsetMax = new Vector2(-74f, 0f);
            energyTimerText.enableAutoSizing = true;
            energyTimerText.fontSizeMin = 12f;
            energyTimerText.fontSizeMax = 18f;

            Button energyPlusBtn = CreateSmallPlusButton("EnergyPlusButton", energyBox, sprites.btnGreen, AccentGreen);

            // 3. Gold Pill
            RectTransform goldBox = CreateTopCurrencyPill("GoldPill", topBar, 0.88f, sprites.card, sprites.iconGold);
            TMP_Text goldText = CreateTMP("GoldText", goldBox, "1,200", 25f, FontStyles.Bold, TextPearl, TextAlignmentOptions.MidlineLeft);
            goldText.rectTransform.anchorMin = Vector2.zero;
            goldText.rectTransform.anchorMax = Vector2.one;
            goldText.rectTransform.offsetMin = new Vector2(58f, 0f);
            goldText.rectTransform.offsetMax = new Vector2(-10f, 0f);
            goldText.enableAutoSizing = true;
            goldText.fontSizeMin = 15f;
            goldText.fontSizeMax = 25f;

            // 4. Gems Pill
            RectTransform gemsBox = CreateTopCurrencyPill("GemsPill", topBar, 1.12f, sprites.card, sprites.iconGem);
            TMP_Text gemsText = CreateTMP("GemsText", gemsBox, "200", 25f, FontStyles.Bold, TextHeading, TextAlignmentOptions.MidlineLeft);
            gemsText.rectTransform.anchorMin = Vector2.zero;
            gemsText.rectTransform.anchorMax = Vector2.one;
            gemsText.rectTransform.offsetMin = new Vector2(58f, 0f);
            gemsText.rectTransform.offsetMax = new Vector2(-74f, 0f);
            gemsText.enableAutoSizing = true;
            gemsText.fontSizeMin = 15f;
            gemsText.fontSizeMax = 25f;

            Button gemsPlusBtn = CreateSmallPlusButton("GemsPlusButton", gemsBox, sprites.btnGold, AccentGold);

            nav.SetupTopBarReferences(
                accountLvlText,
                xpFillImg,
                energyText,
                energyTimerText,
                energyPlusBtn,
                goldText,
                gemsText,
                gemsPlusBtn);
        }

        private static RectTransform CreateTopCurrencyPill(string name, RectTransform parent, float flexibleWeight, Sprite cardSprite, Sprite iconSprite)
        {
            RectTransform pill = CreateRect(name, parent);
            LayoutElement le = pill.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = flexibleWeight;
            le.minWidth = 180f;

            Image bg = pill.gameObject.AddComponent<Image>();
            bg.sprite = cardSprite;
            bg.type = Image.Type.Sliced;
            bg.color = CardInset;

            RectTransform iconRt = CreateRect("Icon", pill);
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(8f, 0f);
            iconRt.sizeDelta = new Vector2(44f, 44f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            return pill;
        }

        private static Button CreateSmallPlusButton(string name, RectTransform parent, Sprite btnSprite, Color color)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-6f, 0f);
            rt.sizeDelta = new Vector2(64f, 64f);

            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = btnSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastPadding = new Vector4(-12f, -12f, -12f, -12f); // >= 88x88 effective touch target

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            TMP_Text lbl = CreateTMP("Label", rt, "+", 36f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(lbl.rectTransform);
            AddShadow(lbl.gameObject);
            return btn;
        }

        private static void BuildBottomNavBar(
            RectTransform safeRoot,
            MetaNavigationController nav,
            GameObject[] tabRoots,
            MetaSprites sprites)
        {
            RectTransform navBar = CreateRect("BottomNavBar", safeRoot);
            navBar.anchorMin = new Vector2(0f, 0f);
            navBar.anchorMax = new Vector2(1f, 0f);
            navBar.pivot = new Vector2(0.5f, 0f);
            navBar.anchoredPosition = Vector2.zero;
            navBar.sizeDelta = new Vector2(0f, 150f);

            Image barBg = navBar.gameObject.AddComponent<Image>();
            barBg.sprite = sprites.panel;
            barBg.type = Image.Type.Sliced;
            barBg.color = PanelSlate;

            HorizontalLayoutGroup hlg = navBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.padding = new RectOffset(10, 10, 10, 10);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            string[] labels = { "Shop", "Equip", "Battle", "Evolve", "Trials" };
            Sprite[] icons = { sprites.navShop, sprites.navEquipment, sprites.navBattle, sprites.navTalents, sprites.navTrials };

            Button[] buttons = new Button[5];
            Image[] bgs = new Image[5];
            GameObject[] redDots = new GameObject[5];

            for (int i = 0; i < 5; i++)
            {
                RectTransform tabRt = CreateRect("NavTab_" + labels[i], navBar);
                Image bg = tabRt.gameObject.AddComponent<Image>();
                bg.sprite = i == MetaNavigationController.TabBattle ? sprites.tabActive : sprites.tabInactive;
                bg.type = Image.Type.Sliced;
                bg.color = i == MetaNavigationController.TabBattle ? Color.white : TabInactiveTint;

                Button btn = tabRt.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;

                RectTransform iconRt = CreateRect("Icon", tabRt);
                iconRt.anchorMin = new Vector2(0.5f, 1f);
                iconRt.anchorMax = new Vector2(0.5f, 1f);
                iconRt.pivot = new Vector2(0.5f, 1f);
                iconRt.anchoredPosition = new Vector2(0f, -14f);
                iconRt.sizeDelta = new Vector2(64f, 64f);
                Image iconImg = iconRt.gameObject.AddComponent<Image>();
                iconImg.sprite = icons[i];
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;

                TMP_Text lbl = CreateTMP("Label", tabRt, labels[i], 22f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
                lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                lbl.rectTransform.anchorMax = new Vector2(1f, 0f);
                lbl.rectTransform.pivot = new Vector2(0.5f, 0f);
                lbl.rectTransform.anchoredPosition = new Vector2(0f, 10f);
                lbl.rectTransform.sizeDelta = new Vector2(0f, 34f);
                AddShadow(lbl.gameObject);

                GameObject dot = CreateRedDot(tabRt, sprites.iconRedDot, new Vector2(-14f, -12f));

                buttons[i] = btn;
                bgs[i] = bg;
                redDots[i] = dot;
            }

            nav.SetupNavigationReferences(buttons, tabRoots, bgs, redDots);
            nav.SetupTabSprites(sprites.tabActive, sprites.tabInactive);
        }

        // ---------------------------------------------------------------------
        // TAB 2 (DEFAULT): BATTLE TAB
        // ---------------------------------------------------------------------

        private static GameObject BuildBattleTab(
            RectTransform contentArea,
            MetaSprites sprites,
            PatrolModalView patrolModal,
            MissionsModalView missionsModal,
            MailAndLoginModalView mailLoginModal,
            SettingsModalView settingsModal)
        {
            RectTransform root = CreateRect("BattleTab", contentArea);
            StretchFull(root);
            BattleTabView view = root.gameObject.AddComponent<BattleTabView>();

            // Top Shortcut Icons Bar (Settings, Mail | Missions, 7-Day Login)
            RectTransform shortcutsBar = CreateRect("SideShortcutsBar", root);
            shortcutsBar.anchorMin = new Vector2(0f, 1f);
            shortcutsBar.anchorMax = new Vector2(1f, 1f);
            shortcutsBar.pivot = new Vector2(0.5f, 1f);
            shortcutsBar.anchoredPosition = new Vector2(0f, -18f);
            shortcutsBar.sizeDelta = new Vector2(-48f, 122f);

            Button settingsBtn = CreateShortcutIconButton("SettingsButton", shortcutsBar, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), sprites.card, sprites.iconSettings, "Settings", null, out _);
            Button mailBtn = CreateShortcutIconButton("MailButton", shortcutsBar, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(134f, 0f), sprites.card, sprites.iconMail, "Mail", sprites.iconRedDot, out GameObject mailDot);
            Button missionsBtn = CreateShortcutIconButton("MissionsButton", shortcutsBar, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-134f, 0f), sprites.card, sprites.iconMission, "Missions", sprites.iconRedDot, out GameObject missionsDot);
            Button loginBtn = CreateShortcutIconButton("LoginButton", shortcutsBar, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0f), sprites.card, sprites.iconCalendar, "7-Day", sprites.iconRedDot, out GameObject loginDot);

            // Chapter Showcase Card (center-top)
            RectTransform chapterCard = CreateRect("ChapterCard", root);
            chapterCard.anchorMin = new Vector2(0.5f, 1f);
            chapterCard.anchorMax = new Vector2(0.5f, 1f);
            chapterCard.pivot = new Vector2(0.5f, 1f);
            chapterCard.anchoredPosition = new Vector2(0f, -162f);
            chapterCard.sizeDelta = new Vector2(996f, 690f);

            Image cardBg = chapterCard.gameObject.AddComponent<Image>();
            cardBg.sprite = sprites.panel;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = PanelSlate;

            TMP_Text chapterNum = CreateTMP("ChapterNumberText", chapterCard, "CHAPTER 1", 34f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
            chapterNum.rectTransform.anchorMin = new Vector2(0f, 1f);
            chapterNum.rectTransform.anchorMax = new Vector2(1f, 1f);
            chapterNum.rectTransform.pivot = new Vector2(0.5f, 1f);
            chapterNum.rectTransform.anchoredPosition = new Vector2(0f, -26f);
            chapterNum.rectTransform.sizeDelta = new Vector2(-40f, 44f);
            AddShadow(chapterNum.gameObject);

            TMP_Text chapterName = CreateTMP("ChapterNameText", chapterCard, "Urban Outskirts", 50f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            chapterName.rectTransform.anchorMin = new Vector2(0f, 1f);
            chapterName.rectTransform.anchorMax = new Vector2(1f, 1f);
            chapterName.rectTransform.pivot = new Vector2(0.5f, 1f);
            chapterName.rectTransform.anchoredPosition = new Vector2(0f, -74f);
            chapterName.rectTransform.sizeDelta = new Vector2(-40f, 62f);
            AddShadow(chapterName.gameObject);

            // Central Chapter Stage Visual Box
            RectTransform stageBox = CreateRect("StagePreviewBox", chapterCard);
            stageBox.anchorMin = new Vector2(0.5f, 0.5f);
            stageBox.anchorMax = new Vector2(0.5f, 0.5f);
            stageBox.anchoredPosition = new Vector2(0f, -26f);
            stageBox.sizeDelta = new Vector2(736f, 450f);

            Image stageBg = stageBox.gameObject.AddComponent<Image>();
            stageBg.sprite = sprites.card;
            stageBg.type = Image.Type.Sliced;
            stageBg.color = CardInset;

            // Stylish Biome Preview Banner at top of StagePreviewBox (P5-6)
            RectTransform biomeBannerRt = CreateRect("BiomePreviewBanner", stageBox);
            biomeBannerRt.anchorMin = new Vector2(0f, 1f);
            biomeBannerRt.anchorMax = new Vector2(1f, 1f);
            biomeBannerRt.pivot = new Vector2(0.5f, 1f);
            biomeBannerRt.anchoredPosition = new Vector2(0f, -10f);
            biomeBannerRt.sizeDelta = new Vector2(-24f, 40f);
            Image biomeBannerImg = biomeBannerRt.gameObject.AddComponent<Image>();
            biomeBannerImg.sprite = sprites.card;
            biomeBannerImg.type = Image.Type.Sliced;
            biomeBannerImg.color = new Color(0.14f, 0.155f, 0.19f, 0.96f);
            biomeBannerImg.raycastTarget = false;

            TMP_Text biomeTagLbl = CreateTMP("BiomeTagLabel", biomeBannerRt, "BIOME: URBAN ASPHALT", 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(biomeTagLbl.rectTransform, 12f, 12f, 2f, 2f);
            biomeTagLbl.enableAutoSizing = true;
            biomeTagLbl.fontSizeMin = 15f;
            biomeTagLbl.fontSizeMax = 20f;
            AddShadow(biomeTagLbl.gameObject);

            RectTransform heroRt = CreateRect("HeroPreview", stageBox);
            heroRt.anchorMin = new Vector2(0.5f, 1f);
            heroRt.anchorMax = new Vector2(0.5f, 1f);
            heroRt.pivot = new Vector2(0.5f, 1f);
            heroRt.anchoredPosition = new Vector2(0f, -58f);
            heroRt.sizeDelta = new Vector2(118f, 118f);
            Image heroPreviewImg = heroRt.gameObject.AddComponent<Image>();
            heroPreviewImg.sprite = sprites.playerHero;
            heroPreviewImg.preserveAspect = true;
            heroPreviewImg.raycastTarget = false;

            TMP_Text loadoutBadgeText = CreateTMP("LoadoutBadgeText", stageBox, "Hero: Common  |  Pet: Croaky", 22f, FontStyles.Bold, TextSilver, TextAlignmentOptions.Center);
            loadoutBadgeText.rectTransform.anchorMin = new Vector2(0f, 1f);
            loadoutBadgeText.rectTransform.anchorMax = new Vector2(1f, 1f);
            loadoutBadgeText.rectTransform.pivot = new Vector2(0.5f, 1f);
            loadoutBadgeText.rectTransform.anchoredPosition = new Vector2(0f, -182f);
            loadoutBadgeText.rectTransform.sizeDelta = new Vector2(-32f, 34f);
            loadoutBadgeText.enableAutoSizing = true;
            loadoutBadgeText.fontSizeMin = 16f;
            loadoutBadgeText.fontSizeMax = 22f;

            TMP_Text chapterSubtitle = CreateTMP("ChapterSubtitleText", stageBox, "Survive the first outbreak in the downtown streets.", 23f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            chapterSubtitle.textWrappingMode = TextWrappingModes.Normal;
            chapterSubtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            chapterSubtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            chapterSubtitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            chapterSubtitle.rectTransform.anchoredPosition = new Vector2(0f, -220f);
            chapterSubtitle.rectTransform.sizeDelta = new Vector2(-48f, 68f);
            chapterSubtitle.enableAutoSizing = true;
            chapterSubtitle.fontSizeMin = 17f;
            chapterSubtitle.fontSizeMax = 23f;
            chapterSubtitle.overflowMode = TextOverflowModes.Ellipsis;

            TMP_Text chapterPreview = CreateTMP("ChapterPreviewText", stageBox, "Enemy HP x1.00  |  Rewards x1.00  |  Patrol 180 Gold/hr", 22f, FontStyles.Bold, TextSilver, TextAlignmentOptions.Center);
            chapterPreview.textWrappingMode = TextWrappingModes.Normal;
            chapterPreview.rectTransform.anchorMin = new Vector2(0f, 0f);
            chapterPreview.rectTransform.anchorMax = new Vector2(1f, 0f);
            chapterPreview.rectTransform.pivot = new Vector2(0.5f, 0f);
            chapterPreview.rectTransform.anchoredPosition = new Vector2(0f, 70f);
            chapterPreview.rectTransform.sizeDelta = new Vector2(-40f, 68f);
            chapterPreview.enableAutoSizing = true;
            chapterPreview.fontSizeMin = 16f;
            chapterPreview.fontSizeMax = 22f;
            chapterPreview.overflowMode = TextOverflowModes.Ellipsis;

            TMP_Text chapterBest = CreateTMP("ChapterBestRecordText", stageBox, "Best Time: 00:00", 24f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            chapterBest.rectTransform.anchorMin = new Vector2(0f, 0f);
            chapterBest.rectTransform.anchorMax = new Vector2(1f, 0f);
            chapterBest.rectTransform.pivot = new Vector2(0.5f, 0f);
            chapterBest.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            chapterBest.rectTransform.sizeDelta = new Vector2(-40f, 42f);

            // Prev / Next Chapter Carousel Buttons
            Button prevBtn = CreateStyledButton("PrevChapterButton", chapterCard, new Vector2(-438f, -26f), new Vector2(84f, 180f), sprites.btnPrimary, CardSlate, "<", 48f, out _);
            Button nextBtn = CreateStyledButton("NextChapterButton", chapterCard, new Vector2(438f, -26f), new Vector2(84f, 180f), sprites.btnPrimary, CardSlate, ">", 48f, out _);

            // Survival Milestone Chests Row (5m, 10m, 15m)
            RectTransform milestoneRow = CreateRect("MilestonesRow", root);
            milestoneRow.anchorMin = new Vector2(0.5f, 1f);
            milestoneRow.anchorMax = new Vector2(0.5f, 1f);
            milestoneRow.pivot = new Vector2(0.5f, 1f);
            milestoneRow.anchoredPosition = new Vector2(0f, -876f);
            milestoneRow.sizeDelta = new Vector2(996f, 156f);

            HorizontalLayoutGroup mHlg = milestoneRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            mHlg.spacing = 18f;
            mHlg.childControlWidth = true;
            mHlg.childControlHeight = true;
            mHlg.childForceExpandWidth = true;
            mHlg.childForceExpandHeight = true;

            Button[] milestoneBtns = new Button[3];
            TMP_Text[] milestoneLbls = new TMP_Text[3];
            Image[] milestoneIcons = new Image[3];
            Sprite[] mSprites = { sprites.chestArmy, sprites.chestEdf, sprites.chestSGrade };
            string[] mDefaults = { "5m Chest", "10m Chest", "15m Chest" };

            for (int i = 0; i < 3; i++)
            {
                RectTransform mRt = CreateRect("Milestone_" + i, milestoneRow);
                Image mBg = mRt.gameObject.AddComponent<Image>();
                mBg.sprite = sprites.card;
                mBg.type = Image.Type.Sliced;
                mBg.color = CardSlate;

                Button mBtn = mRt.gameObject.AddComponent<Button>();
                mBtn.targetGraphic = mBg;

                RectTransform mIconRt = CreateRect("Icon", mRt);
                mIconRt.anchorMin = new Vector2(0.5f, 1f);
                mIconRt.anchorMax = new Vector2(0.5f, 1f);
                mIconRt.pivot = new Vector2(0.5f, 1f);
                mIconRt.anchoredPosition = new Vector2(0f, -10f);
                mIconRt.sizeDelta = new Vector2(64f, 64f);
                Image mIcon = mIconRt.gameObject.AddComponent<Image>();
                mIcon.sprite = mSprites[i];
                mIcon.preserveAspect = true;
                mIcon.raycastTarget = false;

                TMP_Text mLbl = CreateTMP("Label", mRt, mDefaults[i], 22f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
                mLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                mLbl.rectTransform.anchorMax = new Vector2(1f, 0f);
                mLbl.rectTransform.pivot = new Vector2(0.5f, 0f);
                mLbl.rectTransform.anchoredPosition = new Vector2(0f, 14f);
                mLbl.rectTransform.sizeDelta = new Vector2(-12f, 56f);
                mLbl.enableAutoSizing = true;
                mLbl.fontSizeMin = 18f;
                mLbl.fontSizeMax = 24f;
                mLbl.overflowMode = TextOverflowModes.Ellipsis;

                milestoneBtns[i] = mBtn;
                milestoneLbls[i] = mLbl;
                milestoneIcons[i] = mIcon;
            }

            // Patrol & Quick Patrol Row
            RectTransform patrolRow = CreateRect("PatrolButtonsRow", root);
            patrolRow.anchorMin = new Vector2(0.5f, 1f);
            patrolRow.anchorMax = new Vector2(0.5f, 1f);
            patrolRow.pivot = new Vector2(0.5f, 1f);
            patrolRow.anchoredPosition = new Vector2(0f, -1056f);
            patrolRow.sizeDelta = new Vector2(996f, 136f);

            HorizontalLayoutGroup pHlg = patrolRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            pHlg.spacing = 24f;
            pHlg.childControlWidth = true;
            pHlg.childControlHeight = true;
            pHlg.childForceExpandWidth = true;
            pHlg.childForceExpandHeight = true;

            // Patrol Button
            RectTransform patrolRt = CreateRect("PatrolButton", patrolRow);
            Image patrolBg = patrolRt.gameObject.AddComponent<Image>();
            patrolBg.sprite = sprites.btnPrimary;
            patrolBg.type = Image.Type.Sliced;
            patrolBg.color = CardSlate;
            Button patrolBtn = patrolRt.gameObject.AddComponent<Button>();
            patrolBtn.targetGraphic = patrolBg;

            RectTransform pIconRt = CreateRect("Icon", patrolRt);
            pIconRt.anchorMin = new Vector2(0f, 0.5f);
            pIconRt.anchorMax = new Vector2(0f, 0.5f);
            pIconRt.pivot = new Vector2(0f, 0.5f);
            pIconRt.anchoredPosition = new Vector2(22f, 0f);
            pIconRt.sizeDelta = new Vector2(78f, 78f);
            Image pIconImg = pIconRt.gameObject.AddComponent<Image>();
            pIconImg.sprite = sprites.iconPatrol;
            pIconImg.preserveAspect = true;
            pIconImg.raycastTarget = false;

            TMP_Text pTitle = CreateTMP("Title", patrolRt, "PATROL EARNINGS", 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            pTitle.rectTransform.anchorMin = new Vector2(0f, 0.48f);
            pTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            pTitle.rectTransform.offsetMin = new Vector2(114f, 0f);
            pTitle.rectTransform.offsetMax = new Vector2(-18f, -10f);

            TMP_Text patrolTimerLbl = CreateTMP("PatrolTimerText", patrolRt, "00:45:00", 28f, FontStyles.Bold, TextPearl, TextAlignmentOptions.MidlineLeft);
            patrolTimerLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            patrolTimerLbl.rectTransform.anchorMax = new Vector2(1f, 0.52f);
            patrolTimerLbl.rectTransform.offsetMin = new Vector2(114f, 10f);
            patrolTimerLbl.rectTransform.offsetMax = new Vector2(-18f, 0f);

            GameObject patrolDot = CreateRedDot(patrolRt, sprites.iconRedDot, new Vector2(-14f, -14f));

            // Quick Patrol Button
            RectTransform qpRt = CreateRect("QuickPatrolButton", patrolRow);
            Image qpBg = qpRt.gameObject.AddComponent<Image>();
            qpBg.sprite = sprites.btnGreen;
            qpBg.type = Image.Type.Sliced;
            qpBg.color = AccentGreen;
            Button quickPatrolBtn = qpRt.gameObject.AddComponent<Button>();
            quickPatrolBtn.targetGraphic = qpBg;

            RectTransform qpIconRt = CreateRect("Icon", qpRt);
            qpIconRt.anchorMin = new Vector2(0f, 0.5f);
            qpIconRt.anchorMax = new Vector2(0f, 0.5f);
            qpIconRt.pivot = new Vector2(0f, 0.5f);
            qpIconRt.anchoredPosition = new Vector2(22f, 0f);
            qpIconRt.sizeDelta = new Vector2(72f, 72f);
            Image qpIconImg = qpIconRt.gameObject.AddComponent<Image>();
            qpIconImg.sprite = sprites.iconEnergy;
            qpIconImg.preserveAspect = true;
            qpIconImg.raycastTarget = false;

            TMP_Text qpTitle = CreateTMP("Title", qpRt, "QUICK PATROL", 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            qpTitle.rectTransform.anchorMin = new Vector2(0f, 0.48f);
            qpTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            qpTitle.rectTransform.offsetMin = new Vector2(108f, 0f);
            qpTitle.rectTransform.offsetMax = new Vector2(-18f, -10f);

            TMP_Text qpSub = CreateTMP("Sub", qpRt, "Instant 5h Loot", 22f, FontStyles.Normal, TextSilver, TextAlignmentOptions.MidlineLeft);
            qpSub.rectTransform.anchorMin = new Vector2(0f, 0f);
            qpSub.rectTransform.anchorMax = new Vector2(1f, 0.52f);
            qpSub.rectTransform.offsetMin = new Vector2(108f, 10f);
            qpSub.rectTransform.offsetMax = new Vector2(-18f, 0f);

            // Bottom CTA Row: START (5 Energy) + UNLIMITED (0 Energy DPS Sandbox)
            RectTransform ctaRow = CreateRect("BattleCtaRow", root);
            ctaRow.anchorMin = new Vector2(0.5f, 0f);
            ctaRow.anchorMax = new Vector2(0.5f, 0f);
            ctaRow.pivot = new Vector2(0.5f, 0f);
            ctaRow.anchoredPosition = new Vector2(0f, 52f);
            ctaRow.sizeDelta = new Vector2(996f, 148f);

            // Prominent START CTA Button (left 636px)
            RectTransform startRt = CreateRect("StartBattleButton", ctaRow);
            startRt.anchorMin = new Vector2(0f, 0f);
            startRt.anchorMax = new Vector2(0f, 1f);
            startRt.pivot = new Vector2(0f, 0.5f);
            startRt.anchoredPosition = Vector2.zero;
            startRt.sizeDelta = new Vector2(636f, 0f);

            Image startBg = startRt.gameObject.AddComponent<Image>();
            startBg.sprite = sprites.btnGold;
            startBg.type = Image.Type.Sliced;
            startBg.color = AccentGold;
            Button startBtn = startRt.gameObject.AddComponent<Button>();
            startBtn.targetGraphic = startBg;

            TMP_Text startLabel = CreateTMP("StartLabel", startRt, "START  (5 Energy)", 42f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(startLabel.rectTransform, 14f, 14f, 8f, 8f);
            startLabel.enableAutoSizing = true;
            startLabel.fontSizeMin = 28f;
            startLabel.fontSizeMax = 42f;
            AddShadow(startLabel.gameObject);

            // UNLIMITED DPS SANDBOX Button (right 340px, 0 Energy)
            RectTransform unlimRt = CreateRect("UnlimitedModeButton", ctaRow);
            unlimRt.anchorMin = new Vector2(1f, 0f);
            unlimRt.anchorMax = new Vector2(1f, 1f);
            unlimRt.pivot = new Vector2(1f, 0.5f);
            unlimRt.anchoredPosition = Vector2.zero;
            unlimRt.sizeDelta = new Vector2(340f, 0f);

            Image unlimBg = unlimRt.gameObject.AddComponent<Image>();
            unlimBg.sprite = sprites.btnPrimary;
            unlimBg.type = Image.Type.Sliced;
            unlimBg.color = new Color(0.26f, 0.29f, 0.35f, 0.98f); // Sleek Frosted Platinum-Charcoal Glass
            Button unlimitedBtn = unlimRt.gameObject.AddComponent<Button>();
            unlimitedBtn.targetGraphic = unlimBg;

            RectTransform uIconRt = CreateRect("Icon", unlimRt);
            uIconRt.anchorMin = new Vector2(0f, 0.5f);
            uIconRt.anchorMax = new Vector2(0f, 0.5f);
            uIconRt.pivot = new Vector2(0f, 0.5f);
            uIconRt.anchoredPosition = new Vector2(18f, 0f);
            uIconRt.sizeDelta = new Vector2(72f, 72f);
            Image uIconImg = uIconRt.gameObject.AddComponent<Image>();
            uIconImg.sprite = sprites.iconUnlimited != null ? sprites.iconUnlimited : sprites.navTrials;
            uIconImg.preserveAspect = true;
            uIconImg.raycastTarget = false;

            TMP_Text unlimTitle = CreateTMP("Title", unlimRt, "UNLIMITED", 30f, FontStyles.Bold, TextHeading, TextAlignmentOptions.MidlineLeft);
            unlimTitle.rectTransform.anchorMin = new Vector2(0f, 0.48f);
            unlimTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            unlimTitle.rectTransform.offsetMin = new Vector2(100f, 0f);
            unlimTitle.rectTransform.offsetMax = new Vector2(-14f, -12f);
            AddShadow(unlimTitle.gameObject);

            TMP_Text unlimSub = CreateTMP("Sub", unlimRt, "FREE DPS TEST", 22f, FontStyles.Bold, TextSilver, TextAlignmentOptions.MidlineLeft);
            unlimSub.rectTransform.anchorMin = new Vector2(0f, 0f);
            unlimSub.rectTransform.anchorMax = new Vector2(1f, 0.52f);
            unlimSub.rectTransform.offsetMin = new Vector2(100f, 12f);
            unlimSub.rectTransform.offsetMax = new Vector2(-14f, 0f);

            view.SetupReferences(
                chapterNum,
                chapterName,
                chapterSubtitle,
                chapterBest,
                chapterPreview,
                prevBtn,
                nextBtn,
                milestoneBtns,
                milestoneLbls,
                milestoneIcons,
                patrolBtn,
                patrolTimerLbl,
                patrolDot,
                quickPatrolBtn,
                startBtn,
                startLabel,
                settingsBtn,
                mailBtn,
                mailDot,
                missionsBtn,
                missionsDot,
                loginBtn,
                loginDot,
                patrolModal,
                missionsModal,
                mailLoginModal,
                settingsModal);
            view.SetupHeroPreviewReferences(heroPreviewImg, loadoutBadgeText);
            view.SetupUnlimitedButton(unlimitedBtn);
            view.SetupBiomePreview(biomeBannerImg, biomeTagLbl);

            return root.gameObject;
        }

        private static Button CreateShortcutIconButton(
            string name,
            RectTransform parent,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 anchoredPos,
            Sprite bgSprite,
            Sprite iconSprite,
            string label,
            Sprite redDotSprite,
            out GameObject redDotObj)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(118f, 118f);

            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = bgSprite;
            bg.type = Image.Type.Sliced;
            bg.color = CardSlate;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;

            RectTransform iconRt = CreateRect("Icon", rt);
            iconRt.anchorMin = new Vector2(0.5f, 1f);
            iconRt.anchorMax = new Vector2(0.5f, 1f);
            iconRt.pivot = new Vector2(0.5f, 1f);
            iconRt.anchoredPosition = new Vector2(0f, -12f);
            iconRt.sizeDelta = new Vector2(60f, 60f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            TMP_Text lbl = CreateTMP("Label", rt, label, 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            lbl.rectTransform.anchorMax = new Vector2(1f, 0f);
            lbl.rectTransform.pivot = new Vector2(0.5f, 0f);
            lbl.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            lbl.rectTransform.sizeDelta = new Vector2(0f, 30f);

            redDotObj = redDotSprite != null ? CreateRedDot(rt, redDotSprite, new Vector2(-8f, -8f)) : null;
            return btn;
        }

        // ---------------------------------------------------------------------
        // TAB 0: SHOP TAB
        // ---------------------------------------------------------------------

        private static GameObject BuildShopTab(RectTransform contentArea, RectTransform modalsLayer, MetaSprites sprites)
        {
            RectTransform root = CreateRect("ShopTab", contentArea);
            StretchFull(root);
            ShopTabView view = root.gameObject.AddComponent<ShopTabView>();

            RectTransform scrollContent = CreateVerticalScrollView("ShopScroll", root, 24f, 24f);

            // SECTION 1: DAILY SHOP
            RectTransform dailyHeader = CreateSectionHeader("DailyShopHeader", scrollContent, "DAILY SHOP", sprites.btnGreen, "Refresh Ad (1/1)", out Button refreshBtn, out TMP_Text refreshLbl);
            dailyHeader.sizeDelta = new Vector2(0f, 76f);

            RectTransform dailyGridRt = CreateRect("DailyOffersGrid", scrollContent);
            LayoutElement dailyGridLe = dailyGridRt.gameObject.AddComponent<LayoutElement>();
            dailyGridLe.preferredHeight = 560f;
            GridLayoutGroup dailyGrid = dailyGridRt.gameObject.AddComponent<GridLayoutGroup>();
            dailyGrid.cellSize = new Vector2(324f, 268f);
            dailyGrid.spacing = new Vector2(18f, 18f);
            dailyGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            dailyGrid.constraintCount = 3;
            dailyGrid.childAlignment = TextAnchor.UpperCenter;

            MetaCardRowUI[] dailyCards = new MetaCardRowUI[6];
            for (int i = 0; i < 6; i++)
            {
                dailyCards[i] = CreateCompactShopCard("DailyOffer_" + i, dailyGridRt, sprites);
            }

            view.SetupDailyShopReferences(dailyCards, refreshBtn, refreshLbl);

            // SECTION 2: SUPPLY CHESTS (All 6 Gacha Banners)
            CreateSimpleSectionHeader("SupplyChestsHeader", scrollContent, "SUPPLY CHESTS");

            ShopTabView.ChestCardRefs[] chestRefs = new ShopTabView.ChestCardRefs[6];
            chestRefs[0] = CreateSupplyChestCard("ChestCard_Army", scrollContent, ChestType.ArmyCrate, "Army Crate", sprites.chestArmy, true, sprites);
            chestRefs[1] = CreateSupplyChestCard("ChestCard_EDF", scrollContent, ChestType.EDFSupplies, "EDF Supplies", sprites.chestEdf, false, sprites);
            chestRefs[2] = CreateSupplyChestCard("ChestCard_SGrade", scrollContent, ChestType.SGradeSupplies, "S-Grade Supplies", sprites.chestSGrade, false, sprites);
            chestRefs[3] = CreateSupplyChestCard("ChestCard_PetSupplies", scrollContent, ChestType.PetSupplies, "Pet Supplies", sprites.chestPet, true, sprites);
            chestRefs[4] = CreateSupplyChestCard("ChestCard_TechPartCrate", scrollContent, ChestType.TechPartCrate, "Tech Part Crate", sprites.chestTech, false, sprites);
            chestRefs[5] = CreateSupplyChestCard("ChestCard_SurvivorCapsule", scrollContent, ChestType.SurvivorCapsule, "Survivor Capsule", sprites.chestSurvivor, false, sprites);
            view.SetupSupplyChestReferences(chestRefs);

            // SECTION 3: WATCH VIDEO TO EARN
            CreateSimpleSectionHeader("VideoRewardsHeader", scrollContent, "WATCH VIDEO TO EARN");

            RectTransform videoRow = CreateRect("VideoRewardsRow", scrollContent);
            LayoutElement videoLe = videoRow.gameObject.AddComponent<LayoutElement>();
            videoLe.preferredHeight = 164f;
            HorizontalLayoutGroup videoHlg = videoRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            videoHlg.spacing = 16f;
            videoHlg.childControlWidth = true;
            videoHlg.childControlHeight = true;
            videoHlg.childForceExpandWidth = true;
            videoHlg.childForceExpandHeight = true;

            Button freeGemsBtn = CreateAdRewardCard("AdFreeGemsButton", videoRow, sprites.card, sprites.iconGem, sprites.iconAdPlay, "+50 Gems\n(3/3)", TextHeading, out TMP_Text freeGemsLbl);
            Button freeGoldBtn = CreateAdRewardCard("AdFreeGoldButton", videoRow, sprites.card, sprites.iconGold, sprites.iconAdPlay, "+1,500 Gold\n(3/3)", TextPearl, out TMP_Text freeGoldLbl);
            Button freeEnergyBtn = CreateAdRewardCard("AdFreeEnergyButton", videoRow, sprites.card, sprites.iconEnergy, sprites.iconAdPlay, "+15 Energy\n(2/2)", TextSilver, out TMP_Text freeEnergyLbl);

            // SECTION 4: GEM STORE (IAP - all 6 packs including Vault of Gems)
            CreateSimpleSectionHeader("GemStoreHeader", scrollContent, "GEM STORE & BUNDLES");

            MetaCardRowUI[] iapCards = new MetaCardRowUI[6];
            for (int i = 0; i < 6; i++)
            {
                iapCards[i] = CreateHorizontalCardRow("IapPack_" + i, scrollContent, 158f, sprites, sprites.iconGem);
            }

            view.SetupVideoAndIapReferences(freeGemsBtn, freeGemsLbl, freeGoldBtn, freeGoldLbl, freeEnergyBtn, freeEnergyLbl, iapCards);

            // CHEST REVEAL MODAL (placed on modalsLayer)
            BuildChestRevealModal(modalsLayer, view, sprites);

            return root.gameObject;
        }

        private static MetaCardRowUI CreateCompactShopCard(string name, RectTransform parent, MetaSprites sprites)
        {
            RectTransform rt = CreateRect(name, parent);
            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = sprites.card;
            bg.type = Image.Type.Sliced;
            bg.color = CardSlate;

            // Badge (top-right)
            RectTransform badgeRt = CreateRect("Badge", rt);
            badgeRt.anchorMin = new Vector2(1f, 1f);
            badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-10f, -10f);
            badgeRt.sizeDelta = new Vector2(106f, 34f);
            Image badgeBg = badgeRt.gameObject.AddComponent<Image>();
            badgeBg.sprite = sprites.btnGold;
            badgeBg.type = Image.Type.Sliced;
            badgeBg.color = AccentGold;
            badgeBg.raycastTarget = false;
            TMP_Text badgeLbl = CreateTMP("BadgeText", badgeRt, "FREE", 18f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(badgeLbl.rectTransform);

            // Icon (top-center)
            RectTransform iconRt = CreateRect("Icon", rt);
            iconRt.anchorMin = new Vector2(0.5f, 1f);
            iconRt.anchorMax = new Vector2(0.5f, 1f);
            iconRt.pivot = new Vector2(0.5f, 1f);
            iconRt.anchoredPosition = new Vector2(0f, -18f);
            iconRt.sizeDelta = new Vector2(72f, 72f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = sprites.iconDesign;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            TMP_Text title = CreateTMP("Title", rt, "Daily Offer", 22f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            title.textWrappingMode = TextWrappingModes.Normal;
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -94f);
            title.rectTransform.sizeDelta = new Vector2(-18f, 52f);
            title.enableAutoSizing = true;
            title.fontSizeMin = 15f;
            title.fontSizeMax = 22f;
            title.overflowMode = TextOverflowModes.Ellipsis;

            TMP_Text subtitle = CreateTMP("Subtitle", rt, "Reward", 20f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            subtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            subtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            subtitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            subtitle.rectTransform.anchoredPosition = new Vector2(0f, -148f);
            subtitle.rectTransform.sizeDelta = new Vector2(-18f, 34f);
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 14f;
            subtitle.fontSizeMax = 20f;
            subtitle.overflowMode = TextOverflowModes.Ellipsis;

            Button btn = CreateStyledButton("BuyButton", rt, new Vector2(0f, -92f), new Vector2(276f, 60f), sprites.btnPrimary, AccentBlue, "BUY", 22f, out TMP_Text btnLbl);
            btn.GetComponent<RectTransform>().anchorMin = new Vector2(0.5f, 0f);
            btn.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
            btn.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            btn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 14f);

            MetaCardRowUI row = rt.gameObject.AddComponent<MetaCardRowUI>();
            row.SetupReferences(bg, iconImg, title, subtitle, null, null, badgeRt.gameObject, badgeLbl, btn, btnLbl);
            return row;
        }

        private static ShopTabView.ChestCardRefs CreateSupplyChestCard(
            string name,
            RectTransform parent,
            ChestType chestType,
            string defaultTitle,
            Sprite chestIcon,
            bool hasFreeAdButton,
            MetaSprites sprites)
        {
            RectTransform rt = CreateRect(name, parent);
            LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 225f;

            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = sprites.card;
            bg.type = Image.Type.Sliced;
            switch (chestType)
            {
                case ChestType.SGradeSupplies:
                    bg.color = new Color(0.175f, 0.185f, 0.215f, 0.98f); // Tiered Frosted Platinum Glass
                    break;
                case ChestType.EDFSupplies:
                    bg.color = new Color(0.145f, 0.155f, 0.180f, 0.98f); // Tiered Brushed Steel Glass
                    break;
                case ChestType.PetSupplies:
                    bg.color = new Color(0.130f, 0.138f, 0.162f, 0.98f); // Tiered Smoke Graphite Glass
                    break;
                case ChestType.TechPartCrate:
                    bg.color = new Color(0.120f, 0.128f, 0.152f, 0.98f); // Tiered Matte Slate Glass
                    break;
                case ChestType.SurvivorCapsule:
                    bg.color = new Color(0.160f, 0.168f, 0.196f, 0.98f); // Tiered Luminous Titanium Glass
                    break;
                default:
                    bg.color = new Color(0.110f, 0.118f, 0.142f, 0.98f); // Tiered Obsidian Glass
                    break;
            }

            // Chest Icon left
            RectTransform iconRt = CreateRect("ChestIcon", rt);
            iconRt.anchorMin = new Vector2(0f, 1f);
            iconRt.anchorMax = new Vector2(0f, 1f);
            iconRt.pivot = new Vector2(0f, 1f);
            iconRt.anchoredPosition = new Vector2(20f, -16f);
            iconRt.sizeDelta = new Vector2(110f, 110f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = chestIcon;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            bool highlightTitle = chestType == ChestType.SGradeSupplies || chestType == ChestType.SurvivorCapsule;
            TMP_Text title = CreateTMP("Title", rt, defaultTitle, 30f, FontStyles.Bold, highlightTitle ? TextHeading : TextPearl, TextAlignmentOptions.MidlineLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(148f, -50f);
            title.rectTransform.offsetMax = new Vector2(-20f, -12f);

            TMP_Text keyCost = CreateTMP("KeyAndCost", rt, "Keys: 0  |  300 Gems", 22f, FontStyles.Normal, TextMuted, TextAlignmentOptions.MidlineLeft);
            keyCost.rectTransform.anchorMin = new Vector2(0f, 1f);
            keyCost.rectTransform.anchorMax = new Vector2(1f, 1f);
            keyCost.rectTransform.offsetMin = new Vector2(148f, -86f);
            keyCost.rectTransform.offsetMax = new Vector2(-20f, -52f);

            TMP_Text pity = CreateTMP("PityText", rt, "Guaranteed Excellent in 10 pulls", 20f, FontStyles.Bold, TextSilver, TextAlignmentOptions.MidlineLeft);
            pity.rectTransform.anchorMin = new Vector2(0f, 1f);
            pity.rectTransform.anchorMax = new Vector2(1f, 1f);
            pity.rectTransform.offsetMin = new Vector2(148f, -122f);
            pity.rectTransform.offsetMax = new Vector2(-20f, -88f);

            // Bottom buttons row
            RectTransform btnRow = CreateRect("ButtonsRow", rt);
            btnRow.anchorMin = new Vector2(0f, 0f);
            btnRow.anchorMax = new Vector2(1f, 0f);
            btnRow.pivot = new Vector2(0.5f, 0f);
            btnRow.anchoredPosition = new Vector2(0f, 14f);
            btnRow.sizeDelta = new Vector2(-36f, 68f);
            HorizontalLayoutGroup hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 14f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            Button open1Btn = CreateFlexButton("Open1xButton", btnRow, sprites.btnPrimary, AccentBlue, "Open 1x", 24f, out TMP_Text open1Lbl);
            Button open10Btn = CreateFlexButton("Open10xButton", btnRow, sprites.btnGold, AccentGold, "Open 10x", 24f, out TMP_Text open10Lbl);
            Button freeAdBtn = null;
            TMP_Text freeAdLbl = null;
            if (hasFreeAdButton)
            {
                freeAdBtn = CreateFlexButton("FreeAdButton", btnRow, sprites.btnGreen, AccentGreen, "Free Ad", 24f, out freeAdLbl);
            }

            return new ShopTabView.ChestCardRefs
            {
                chestType = chestType,
                titleText = title,
                keyAndCostText = keyCost,
                pityCounterText = pity,
                open1xButton = open1Btn,
                open1xButtonText = open1Lbl,
                open10xButton = open10Btn,
                open10xButtonText = open10Lbl,
                freeAdButton = freeAdBtn,
                freeAdButtonText = freeAdLbl
            };
        }

        private static Button CreateAdRewardCard(
            string name,
            RectTransform parent,
            Sprite bgSprite,
            Sprite rewardIcon,
            Sprite adIcon,
            string defaultText,
            Color accentColor,
            out TMP_Text label)
        {
            RectTransform rt = CreateRect(name, parent);
            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = bgSprite;
            bg.type = Image.Type.Sliced;
            bg.color = CardSlate;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;

            RectTransform iconRt = CreateRect("RewardIcon", rt);
            iconRt.anchorMin = new Vector2(0.5f, 1f);
            iconRt.anchorMax = new Vector2(0.5f, 1f);
            iconRt.pivot = new Vector2(0.5f, 1f);
            iconRt.anchoredPosition = new Vector2(-18f, -16f);
            iconRt.sizeDelta = new Vector2(58f, 58f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = rewardIcon;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            RectTransform adRt = CreateRect("AdIcon", rt);
            adRt.anchorMin = new Vector2(0.5f, 1f);
            adRt.anchorMax = new Vector2(0.5f, 1f);
            adRt.pivot = new Vector2(0.5f, 1f);
            adRt.anchoredPosition = new Vector2(28f, -22f);
            adRt.sizeDelta = new Vector2(44f, 44f);
            Image adImg = adRt.gameObject.AddComponent<Image>();
            adImg.sprite = adIcon;
            adImg.preserveAspect = true;
            adImg.raycastTarget = false;

            label = CreateTMP("Label", rt, defaultText, 22f, FontStyles.Bold, accentColor, TextAlignmentOptions.Center);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.rectTransform.anchorMin = new Vector2(0f, 0f);
            label.rectTransform.anchorMax = new Vector2(1f, 0f);
            label.rectTransform.pivot = new Vector2(0.5f, 0f);
            label.rectTransform.anchoredPosition = new Vector2(0f, 12f);
            label.rectTransform.sizeDelta = new Vector2(-16f, 68f);

            return btn;
        }

        private static void BuildChestRevealModal(RectTransform modalsLayer, ShopTabView shopView, MetaSprites sprites)
        {
            RectTransform modalRoot = CreateModalBackdrop("ChestRevealModalRoot", modalsLayer);
            RectTransform card = CreateModalCard("ChestRevealCard", modalRoot, new Vector2(960f, 980f), sprites.panel);

            TMP_Text title = CreateTMP("Title", card, "SUPPLY CHEST REWARDS", 40f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -44f);
            title.rectTransform.sizeDelta = new Vector2(-40f, 60f);
            AddShadow(title.gameObject);

            RectTransform gridRt = CreateRect("RevealGrid", card);
            gridRt.anchorMin = new Vector2(0.5f, 0.5f);
            gridRt.anchorMax = new Vector2(0.5f, 0.5f);
            gridRt.anchoredPosition = new Vector2(0f, 34f);
            gridRt.sizeDelta = new Vector2(880f, 640f);

            // P2-1: cellSize.y = 184px fits 3 rows (11 cards on 10x Pet/Survivor pulls = 576px < 640px) with 0 overflow!
            GridLayoutGroup glg = gridRt.gameObject.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(162f, 184f);
            glg.spacing = new Vector2(14f, 12f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 5;
            glg.childAlignment = TextAnchor.MiddleCenter;

            MetaItemSlotUI template = CreateItemSlotWidget("RevealCardTemplate", gridRt, new Vector2(162f, 184f), sprites);
            template.gameObject.SetActive(false);

            // Bottom action buttons row: Skip | Open Again | Awesome!
            RectTransform btnRow = CreateRect("RevealButtonsRow", card);
            btnRow.anchorMin = new Vector2(0.5f, 0f);
            btnRow.anchorMax = new Vector2(0.5f, 0f);
            btnRow.pivot = new Vector2(0.5f, 0f);
            btnRow.anchoredPosition = new Vector2(0f, 34f);
            btnRow.sizeDelta = new Vector2(880f, 88f);
            HorizontalLayoutGroup bHlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            bHlg.spacing = 16f;
            bHlg.childControlWidth = true;
            bHlg.childControlHeight = true;
            bHlg.childForceExpandWidth = true;
            bHlg.childForceExpandHeight = true;

            Button skipBtn = CreateFlexButton("SkipRevealButton", btnRow, sprites.btnPrimary, AccentBlue, "SKIP", 26f, out _);
            Button openAgainBtn = CreateFlexButton("OpenAgainButton", btnRow, sprites.btnGreen, AccentGreen, "OPEN AGAIN", 26f, out TMP_Text openAgainLbl);
            Button confirmBtn = CreateFlexButton("ConfirmButton", btnRow, sprites.btnGold, AccentGold, "AWESOME!", 28f, out _);
            openAgainLbl.enableAutoSizing = true;
            openAgainLbl.fontSizeMin = 17f;
            openAgainLbl.fontSizeMax = 26f;

            shopView.SetupChestRevealReferences(modalRoot.gameObject, title, gridRt, template, confirmBtn);
            shopView.SetupChestRevealExtras(skipBtn, openAgainBtn, openAgainLbl);
            modalRoot.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------------
        // TAB 1: EQUIPMENT TAB
        // ---------------------------------------------------------------------

        private static GameObject BuildEquipmentTab(RectTransform contentArea, RectTransform modalsLayer, MetaSprites sprites)
        {
            RectTransform root = CreateRect("EquipmentTab", contentArea);
            StretchFull(root);
            EquipmentTabView view = root.gameObject.AddComponent<EquipmentTabView>();

            // Live Stats Header (top 108px)
            RectTransform statsBar = CreateRect("StatsHeader", root);
            statsBar.anchorMin = new Vector2(0f, 1f);
            statsBar.anchorMax = new Vector2(1f, 1f);
            statsBar.pivot = new Vector2(0.5f, 1f);
            statsBar.anchoredPosition = new Vector2(0f, -14f);
            statsBar.sizeDelta = new Vector2(-40f, 108f);
            Image statsBg = statsBar.gameObject.AddComponent<Image>();
            statsBg.sprite = sprites.panel;
            statsBg.type = Image.Type.Sliced;
            statsBg.color = PanelSlate;

            TMP_Text atkText = CreateTMP("TotalAtkText", statsBar, "ATK: 125", 32f, FontStyles.Bold, TextHeading, TextAlignmentOptions.MidlineLeft);
            atkText.rectTransform.anchorMin = new Vector2(0f, 0.44f);
            atkText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            atkText.rectTransform.offsetMin = new Vector2(28f, 0f);
            atkText.rectTransform.offsetMax = new Vector2(-10f, -6f);

            TMP_Text hpText = CreateTMP("TotalHpText", statsBar, "HP: 160", 32f, FontStyles.Bold, TextSilver, TextAlignmentOptions.MidlineRight);
            hpText.rectTransform.anchorMin = new Vector2(0.5f, 0.44f);
            hpText.rectTransform.anchorMax = new Vector2(1f, 1f);
            hpText.rectTransform.offsetMin = new Vector2(10f, 0f);
            hpText.rectTransform.offsetMax = new Vector2(-28f, -6f);

            TMP_Text bonusStatsText = CreateTMP("BonusStatsText", statsBar, "Crit: 0%  |  Speed: +0%  |  Weapon: Kunai", 22f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            bonusStatsText.rectTransform.anchorMin = new Vector2(0f, 0f);
            bonusStatsText.rectTransform.anchorMax = new Vector2(1f, 0.44f);
            bonusStatsText.rectTransform.offsetMin = new Vector2(20f, 6f);
            bonusStatsText.rectTransform.offsetMax = new Vector2(-20f, 0f);

            // Paper-Doll Loadout Section (height 472px)
            RectTransform paperDoll = CreateRect("PaperDollSection", root);
            paperDoll.anchorMin = new Vector2(0.5f, 1f);
            paperDoll.anchorMax = new Vector2(0.5f, 1f);
            paperDoll.pivot = new Vector2(0.5f, 1f);
            paperDoll.anchoredPosition = new Vector2(0f, -134f);
            paperDoll.sizeDelta = new Vector2(1040f, 472f);

            Image pdBg = paperDoll.gameObject.AddComponent<Image>();
            pdBg.sprite = sprites.panel;
            pdBg.type = Image.Type.Sliced;
            pdBg.color = CardInset;

            // Center hero showcase
            RectTransform heroBox = CreateRect("HeroShowcase", paperDoll);
            heroBox.anchorMin = new Vector2(0.5f, 0.5f);
            heroBox.anchorMax = new Vector2(0.5f, 0.5f);
            heroBox.sizeDelta = new Vector2(380f, 412f);
            Image heroBoxBg = heroBox.gameObject.AddComponent<Image>();
            heroBoxBg.sprite = sprites.card;
            heroBoxBg.type = Image.Type.Sliced;
            heroBoxBg.color = PanelSlate;

            RectTransform heroImgRt = CreateRect("HeroSprite", heroBox);
            heroImgRt.anchorMin = new Vector2(0.5f, 0.5f);
            heroImgRt.anchorMax = new Vector2(0.5f, 0.5f);
            heroImgRt.anchoredPosition = new Vector2(0f, 18f);
            heroImgRt.sizeDelta = new Vector2(210f, 210f);
            Image paperDollHeroImg = heroImgRt.gameObject.AddComponent<Image>();
            paperDollHeroImg.sprite = sprites.playerHero;
            paperDollHeroImg.preserveAspect = true;
            paperDollHeroImg.raycastTarget = false;

            TMP_Text heroLbl = CreateTMP("HeroCaption", heroBox, "SURVIVOR LOADOUT", 22f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
            heroLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            heroLbl.rectTransform.anchorMax = new Vector2(1f, 0f);
            heroLbl.rectTransform.pivot = new Vector2(0.5f, 0f);
            heroLbl.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            heroLbl.rectTransform.sizeDelta = new Vector2(-16f, 36f);

            // 6 Equipped Slots: Left (Weapon, Necklace, Gloves), Right (Suit, Belt, Boots)
            MetaItemSlotUI[] equippedSlots = new MetaItemSlotUI[6];
            string[] slotNames = { "Weapon", "Necklace", "Gloves", "Suit", "Belt", "Boots" };
            Vector2[] slotPositions =
            {
                new Vector2(-360f, 150f),
                new Vector2(-360f, 0f),
                new Vector2(-360f, -150f),
                new Vector2(360f, 150f),
                new Vector2(360f, 0f),
                new Vector2(360f, -150f)
            };

            for (int i = 0; i < 6; i++)
            {
                MetaItemSlotUI slotUi = CreateItemSlotWidget("EquippedSlot_" + slotNames[i], paperDoll, new Vector2(228f, 138f), sprites);
                RectTransform srt = slotUi.GetComponent<RectTransform>();
                srt.anchorMin = new Vector2(0.5f, 0.5f);
                srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = slotPositions[i];
                equippedSlots[i] = slotUi;
            }

            // Sub-Tab Switcher Bar (Gear | Tech Parts | Pets | Survivors)
            RectTransform subTabRow = CreateRect("SubTabBar", root);
            subTabRow.anchorMin = new Vector2(0f, 1f);
            subTabRow.anchorMax = new Vector2(1f, 1f);
            subTabRow.pivot = new Vector2(0.5f, 1f);
            subTabRow.anchoredPosition = new Vector2(0f, -618f);
            subTabRow.sizeDelta = new Vector2(-40f, 66f);

            HorizontalLayoutGroup stHlg = subTabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            stHlg.spacing = 10f;
            stHlg.childControlWidth = true;
            stHlg.childControlHeight = true;
            stHlg.childForceExpandWidth = true;
            stHlg.childForceExpandHeight = true;

            string[] subLabels = { "Gear", "Tech Parts", "Pets", "Survivors" };
            Button[] subBtns = new Button[4];
            Image[] subBgs = new Image[4];
            GameObject[] subRedDots = new GameObject[4];
            for (int i = 0; i < 4; i++)
            {
                Button b = CreateFlexButton("SubTab_" + subLabels[i].Replace(" ", ""), subTabRow, i == 0 ? sprites.tabActive : sprites.tabInactive, i == 0 ? Color.white : TabInactiveTint, subLabels[i], 23f, out _);
                subBtns[i] = b;
                subBgs[i] = b.GetComponent<Image>();
                subRedDots[i] = CreateRedDot(b.GetComponent<RectTransform>(), sprites.iconRedDot, new Vector2(-6f, -6f));
            }

            // Lower Area (fills rest below y=-696)
            RectTransform lowerArea = CreateRect("LowerBagArea", root);
            StretchFull(lowerArea, 20f, 20f, 12f, 696f);

            // Gear Content Root
            RectTransform gearRoot = CreateRect("GearContentRoot", lowerArea);
            StretchFull(gearRoot);

            // Bag Controls Row (height 72)
            RectTransform controlsRow = CreateRect("BagControlsRow", gearRoot);
            controlsRow.anchorMin = new Vector2(0f, 1f);
            controlsRow.anchorMax = new Vector2(1f, 1f);
            controlsRow.pivot = new Vector2(0.5f, 1f);
            controlsRow.anchoredPosition = Vector2.zero;
            controlsRow.sizeDelta = new Vector2(0f, 72f);

            HorizontalLayoutGroup cHlg = controlsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            cHlg.spacing = 12f;
            cHlg.childControlWidth = true;
            cHlg.childControlHeight = true;
            cHlg.childForceExpandWidth = true;
            cHlg.childForceExpandHeight = true;

            Button sortBtn = CreateFlexButton("SortButton", controlsRow, sprites.btnPrimary, CardSlate, "Sort: Rarity", 21f, out TMP_Text sortLbl);
            Button equipBestBtn = CreateFlexButton("EquipBestButton", controlsRow, sprites.btnGreen, AccentGreen, "Equip Best", 21f, out TMP_Text equipBestLbl);
            Button mergeAllBtn = CreateFlexButton("MergeAllButton", controlsRow, sprites.btnGold, AccentGold, "Merge All", 21f, out TMP_Text mergeAllLbl);
            Button mergeModeBtn = CreateFlexButton("MergeModeButton", controlsRow, sprites.btnPrimary, AccentBlue, "Merge Mode", 21f, out TMP_Text mergeModeLbl);
            sortLbl.enableAutoSizing = true; sortLbl.fontSizeMin = 15f; sortLbl.fontSizeMax = 21f;
            equipBestLbl.enableAutoSizing = true; equipBestLbl.fontSizeMin = 15f; equipBestLbl.fontSizeMax = 21f;
            mergeAllLbl.enableAutoSizing = true; mergeAllLbl.fontSizeMin = 15f; mergeAllLbl.fontSizeMax = 21f;
            mergeModeLbl.enableAutoSizing = true; mergeModeLbl.fontSizeMin = 15f; mergeModeLbl.fontSizeMax = 21f;

            // Merge Mode Panel (hidden by default)
            RectTransform mergePanel = CreateRect("MergeModePanel", gearRoot);
            mergePanel.anchorMin = new Vector2(0f, 1f);
            mergePanel.anchorMax = new Vector2(1f, 1f);
            mergePanel.pivot = new Vector2(0.5f, 1f);
            mergePanel.anchoredPosition = new Vector2(0f, -80f);
            mergePanel.sizeDelta = new Vector2(0f, 108f);
            Image mpBg = mergePanel.gameObject.AddComponent<Image>();
            mpBg.sprite = sprites.card;
            mpBg.type = Image.Type.Sliced;
            mpBg.color = new Color(0.15f, 0.165f, 0.205f, 0.98f);

            TMP_Text mergeStatusLbl = CreateTMP("MergeStatusText", mergePanel, "Select 1 Primary + 2 matching Fodder items", 22f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            mergeStatusLbl.textWrappingMode = TextWrappingModes.Normal;
            mergeStatusLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            mergeStatusLbl.rectTransform.anchorMax = new Vector2(0.56f, 1f);
            mergeStatusLbl.rectTransform.offsetMin = new Vector2(18f, 8f);
            mergeStatusLbl.rectTransform.offsetMax = new Vector2(-8f, -8f);

            Button mergeConfirmBtn = CreateStyledButton("MergeConfirmButton", mergePanel, Vector2.zero, new Vector2(190f, 68f), sprites.btnGreen, AccentGreen, "MERGE", 24f, out _);
            RectTransform mcRt = mergeConfirmBtn.GetComponent<RectTransform>();
            mcRt.anchorMin = new Vector2(1f, 0.5f);
            mcRt.anchorMax = new Vector2(1f, 0.5f);
            mcRt.pivot = new Vector2(1f, 0.5f);
            mcRt.anchoredPosition = new Vector2(-176f, 0f);

            Button mergeCancelBtn = CreateStyledButton("MergeCancelButton", mergePanel, Vector2.zero, new Vector2(150f, 68f), sprites.btnRed, AccentRed, "CANCEL", 24f, out _);
            RectTransform mcaRt = mergeCancelBtn.GetComponent<RectTransform>();
            mcaRt.anchorMin = new Vector2(1f, 0.5f);
            mcaRt.anchorMax = new Vector2(1f, 0.5f);
            mcaRt.pivot = new Vector2(1f, 0.5f);
            mcaRt.anchoredPosition = new Vector2(-14f, 0f);

            mergePanel.gameObject.SetActive(false);

            // Bag ScrollRect
            RectTransform bagScrollRt = CreateRect("BagScrollView", gearRoot);
            StretchFull(bagScrollRt, 0f, 0f, 0f, 84f);
            Image bagScrollBg = bagScrollRt.gameObject.AddComponent<Image>();
            bagScrollBg.sprite = sprites.panel;
            bagScrollBg.type = Image.Type.Sliced;
            bagScrollBg.color = CardInset;

            ScrollRect bagScroll = bagScrollRt.gameObject.AddComponent<ScrollRect>();
            bagScroll.horizontal = false;
            bagScroll.vertical = true;
            bagScroll.scrollSensitivity = 30f;

            RectTransform bagViewport = CreateRect("Viewport", bagScrollRt);
            StretchFull(bagViewport, 12f, 12f, 12f, 12f);
            bagViewport.gameObject.AddComponent<RectMask2D>();
            bagScroll.viewport = bagViewport;

            RectTransform bagContent = CreateRect("BagGridContent", bagViewport);
            bagContent.anchorMin = new Vector2(0f, 1f);
            bagContent.anchorMax = new Vector2(1f, 1f);
            bagContent.pivot = new Vector2(0.5f, 1f);
            bagContent.anchoredPosition = Vector2.zero;
            bagContent.sizeDelta = Vector2.zero;

            GridLayoutGroup bagGrid = bagContent.gameObject.AddComponent<GridLayoutGroup>();
            bagGrid.cellSize = new Vector2(188f, 206f);
            bagGrid.spacing = new Vector2(14f, 14f);
            bagGrid.padding = new RectOffset(8, 8, 8, 16);
            bagGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            bagGrid.constraintCount = 5;
            bagGrid.childAlignment = TextAnchor.UpperLeft;

            ContentSizeFitter bagCsf = bagContent.gameObject.AddComponent<ContentSizeFitter>();
            bagCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            bagScroll.content = bagContent;

            MetaItemSlotUI bagTemplate = CreateItemSlotWidget("BagSlotTemplate", bagContent, new Vector2(188f, 206f), sprites);
            bagTemplate.gameObject.SetActive(false);

            // Live Expansion Sub-Views (Tech Parts, Pets, Survivors — start inactive; dead RoadmapDrawer removed)
            TechPartsSubView techView = BuildTechPartsSubView(lowerArea, sprites);
            PetsSubView petsView = BuildPetsSubView(lowerArea, sprites);
            SurvivorsSubView survivorsView = BuildSurvivorsSubView(lowerArea, sprites);

            view.SetupMainReferences(
                equippedSlots,
                atkText,
                hpText,
                bonusStatsText,
                subBtns,
                subBgs,
                gearRoot.gameObject,
                null,
                null,
                null,
                null,
                sortBtn,
                sortLbl,
                mergeAllBtn,
                mergeModeBtn,
                mergeModeLbl,
                bagContent,
                bagTemplate,
                mergePanel.gameObject,
                mergeStatusLbl,
                mergeConfirmBtn,
                mergeCancelBtn);
            view.SetupExpansionSubViews(techView, petsView, survivorsView, paperDollHeroImg);
            view.SetupTabSprites(sprites.tabActive, sprites.tabInactive);
            view.SetupEquipBestButton(equipBestBtn);
            view.SetupSubTabRedDots(subRedDots);

            // Item Detail Inspector Modal (on modalsLayer)
            BuildItemInspectorModal(modalsLayer, view, sprites);

            return root.gameObject;
        }

        private static TechPartsSubView BuildTechPartsSubView(RectTransform lowerArea, MetaSprites sprites)
        {
            RectTransform root = CreateRect("TechPartsSubViewRoot", lowerArea);
            StretchFull(root);
            TechPartsSubView view = root.gameObject.AddComponent<TechPartsSubView>();

            // Top Slots Row: ATK TECH (3) | DEF TECH (3)
            RectTransform slotsContainer = CreateRect("TechSlotsContainer", root);
            slotsContainer.anchorMin = new Vector2(0f, 1f);
            slotsContainer.anchorMax = new Vector2(1f, 1f);
            slotsContainer.pivot = new Vector2(0.5f, 1f);
            slotsContainer.anchoredPosition = Vector2.zero;
            slotsContainer.sizeDelta = new Vector2(0f, 186f);

            HorizontalLayoutGroup catHlg = slotsContainer.gameObject.AddComponent<HorizontalLayoutGroup>();
            catHlg.spacing = 14f;
            catHlg.childControlWidth = true;
            catHlg.childControlHeight = true;
            catHlg.childForceExpandWidth = true;
            catHlg.childForceExpandHeight = true;

            MetaItemSlotUI[] atkSlots = CreateTechSlotCategoryBox("AttackTechBox", slotsContainer, "ATTACK TECH (ATK)", TextHeading, sprites);
            MetaItemSlotUI[] defSlots = CreateTechSlotCategoryBox("DefenseTechBox", slotsContainer, "DEFENSE TECH (HP)", TextSilver, sprites);

            // Middle Resonance Summary + Merge All Bar
            RectTransform resBar = CreateRect("ResonanceBar", root);
            resBar.anchorMin = new Vector2(0f, 1f);
            resBar.anchorMax = new Vector2(1f, 1f);
            resBar.pivot = new Vector2(0.5f, 1f);
            resBar.anchoredPosition = new Vector2(0f, -196f);
            resBar.sizeDelta = new Vector2(0f, 102f);
            Image resBg = resBar.gameObject.AddComponent<Image>();
            resBg.sprite = sprites.card;
            resBg.type = Image.Type.Sliced;
            resBg.color = PanelSlate;

            TMP_Text resText = CreateTMP("ResonanceSummaryText", resBar, "Resonance: Equip Tech Parts to enhance weapons.", 20f, FontStyles.Normal, TextSilver, TextAlignmentOptions.MidlineLeft);
            resText.textWrappingMode = TextWrappingModes.Normal;
            resText.rectTransform.anchorMin = new Vector2(0f, 0f);
            resText.rectTransform.anchorMax = new Vector2(1f, 1f);
            resText.rectTransform.offsetMin = new Vector2(18f, 8f);
            resText.rectTransform.offsetMax = new Vector2(-286f, -8f);

            Button mergeAllBtn = CreateStyledButton("MergeAllTechButton", resBar, Vector2.zero, new Vector2(260f, 70f), sprites.btnGold, AccentGold, "MERGE ALL", 24f, out TMP_Text mergeAllLbl);
            RectTransform mRt = mergeAllBtn.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(1f, 0.5f);
            mRt.anchorMax = new Vector2(1f, 0.5f);
            mRt.pivot = new Vector2(1f, 0.5f);
            mRt.anchoredPosition = new Vector2(-14f, 0f);

            // Bottom Tech Bag ScrollView
            RectTransform bagScrollRt = CreateRect("TechBagScrollView", root);
            StretchFull(bagScrollRt, 0f, 0f, 0f, 308f);
            Image bagBg = bagScrollRt.gameObject.AddComponent<Image>();
            bagBg.sprite = sprites.panel;
            bagBg.type = Image.Type.Sliced;
            bagBg.color = CardInset;

            ScrollRect scroll = bagScrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 30f;

            RectTransform viewport = CreateRect("Viewport", bagScrollRt);
            StretchFull(viewport, 12f, 12f, 12f, 12f);
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            RectTransform bagContent = CreateRect("TechBagGridContent", viewport);
            bagContent.anchorMin = new Vector2(0f, 1f);
            bagContent.anchorMax = new Vector2(1f, 1f);
            bagContent.pivot = new Vector2(0.5f, 1f);
            bagContent.anchoredPosition = Vector2.zero;
            bagContent.sizeDelta = Vector2.zero;

            GridLayoutGroup grid = bagContent.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(188f, 198f);
            grid.spacing = new Vector2(14f, 14f);
            grid.padding = new RectOffset(8, 8, 8, 16);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;
            grid.childAlignment = TextAnchor.UpperLeft;

            ContentSizeFitter csf = bagContent.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = bagContent;

            MetaItemSlotUI template = CreateItemSlotWidget("TechBagSlotTemplate", bagContent, new Vector2(188f, 198f), sprites);
            template.gameObject.SetActive(false);

            view.SetupReferences(atkSlots, defSlots, resText, mergeAllBtn, bagContent, template, mergeAllLbl);
            root.gameObject.SetActive(false);
            return view;
        }

        private static MetaItemSlotUI[] CreateTechSlotCategoryBox(string name, RectTransform parent, string title, Color titleColor, MetaSprites sprites)
        {
            RectTransform box = CreateRect(name, parent);
            Image bg = box.gameObject.AddComponent<Image>();
            bg.sprite = sprites.panel;
            bg.type = Image.Type.Sliced;
            bg.color = CardInset;

            TMP_Text header = CreateTMP("Header", box, title, 20f, FontStyles.Bold, titleColor, TextAlignmentOptions.Center);
            header.rectTransform.anchorMin = new Vector2(0f, 1f);
            header.rectTransform.anchorMax = new Vector2(1f, 1f);
            header.rectTransform.pivot = new Vector2(0.5f, 1f);
            header.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            header.rectTransform.sizeDelta = new Vector2(-16f, 28f);

            RectTransform row = CreateRect("SlotsRow", box);
            StretchFull(row, 10f, 10f, 10f, 36f);
            HorizontalLayoutGroup hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            MetaItemSlotUI[] slots = new MetaItemSlotUI[TechPartsSubView.SlotsPerCategory];
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = CreateItemSlotWidget("Slot_" + i, row, new Vector2(150f, 136f), sprites);
            }
            return slots;
        }

        private static PetsSubView BuildPetsSubView(RectTransform lowerArea, MetaSprites sprites)
        {
            RectTransform root = CreateRect("PetsSubViewRoot", lowerArea);
            StretchFull(root);
            PetsSubView view = root.gameObject.AddComponent<PetsSubView>();

            // Top Equipped Companion Showcase Card
            RectTransform showcase = CreateRect("EquippedPetShowcase", root);
            showcase.anchorMin = new Vector2(0f, 1f);
            showcase.anchorMax = new Vector2(1f, 1f);
            showcase.pivot = new Vector2(0.5f, 1f);
            showcase.anchoredPosition = Vector2.zero;
            showcase.sizeDelta = new Vector2(0f, 308f);
            Image scBg = showcase.gameObject.AddComponent<Image>();
            scBg.sprite = sprites.panel;
            scBg.type = Image.Type.Sliced;
            scBg.color = PanelSlate;

            // Pet Rarity Frame + Icon (left)
            RectTransform frameRt = CreateRect("EquippedRarityFrame", showcase);
            frameRt.anchorMin = new Vector2(0f, 1f);
            frameRt.anchorMax = new Vector2(0f, 1f);
            frameRt.pivot = new Vector2(0f, 1f);
            frameRt.anchoredPosition = new Vector2(22f, -20f);
            frameRt.sizeDelta = new Vector2(176f, 176f);
            Image frameImg = frameRt.gameObject.AddComponent<Image>();
            frameImg.sprite = sprites.frameCommon;
            frameImg.type = Image.Type.Sliced;

            RectTransform iconRt = CreateRect("EquippedPetIcon", frameRt);
            StretchFull(iconRt, 18f, 18f, 18f, 18f);
            Image petIconImg = iconRt.gameObject.AddComponent<Image>();
            petIconImg.preserveAspect = true;
            petIconImg.raycastTarget = false;

            TMP_Text petNameLbl = CreateTMP("PetNameText", showcase, "Croaky", 34f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            petNameLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            petNameLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            petNameLbl.rectTransform.offsetMin = new Vector2(218f, -58f);
            petNameLbl.rectTransform.offsetMax = new Vector2(-20f, -16f);

            TMP_Text rarityLevelLbl = CreateTMP("PetRarityLevelText", showcase, "Common  |  Lv.1  |  0★", 23f, FontStyles.Bold, TextPearl, TextAlignmentOptions.MidlineLeft);
            rarityLevelLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            rarityLevelLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            rarityLevelLbl.rectTransform.offsetMin = new Vector2(218f, -92f);
            rarityLevelLbl.rectTransform.offsetMax = new Vector2(-20f, -60f);

            TMP_Text statsLbl = CreateTMP("PetStatsText", showcase, "ATK +22  |  HP +65", 24f, FontStyles.Bold, TextSilver, TextAlignmentOptions.MidlineLeft);
            statsLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            statsLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            statsLbl.rectTransform.offsetMin = new Vector2(218f, -128f);
            statsLbl.rectTransform.offsetMax = new Vector2(-20f, -94f);

            TMP_Text skillLbl = CreateTMP("PetSkillText", showcase, "Launches acid pools at nearby enemies.", 20f, FontStyles.Normal, TextMuted, TextAlignmentOptions.TopLeft);
            skillLbl.textWrappingMode = TextWrappingModes.Normal;
            skillLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            skillLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            skillLbl.rectTransform.offsetMin = new Vector2(218f, -206f);
            skillLbl.rectTransform.offsetMax = new Vector2(-20f, -132f);

            // Bottom Action Buttons Row (Feed/Level Up + Merge All Pets)
            RectTransform btnRow = CreateRect("PetActionsRow", showcase);
            btnRow.anchorMin = new Vector2(0f, 0f);
            btnRow.anchorMax = new Vector2(1f, 0f);
            btnRow.pivot = new Vector2(0.5f, 0f);
            btnRow.anchoredPosition = new Vector2(0f, 16f);
            btnRow.sizeDelta = new Vector2(-44f, 74f);
            HorizontalLayoutGroup bHlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            bHlg.spacing = 16f;
            bHlg.childControlWidth = true;
            bHlg.childControlHeight = true;
            bHlg.childForceExpandWidth = true;
            bHlg.childForceExpandHeight = true;

            Button feedBtn = CreateFlexButton("FeedLevelUpButton", btnRow, sprites.btnGreen, AccentGreen, "FEED / LEVEL UP", 21f, out TMP_Text feedBtnLbl);
            Button levelDownPetBtn = CreateFlexButton("LevelDownPetButton", btnRow, sprites.btnRed, AccentRed, "LEVEL DOWN", 21f, out TMP_Text levelDownPetLbl);
            Button mergeAllBtn = CreateFlexButton("MergeAllPetsButton", btnRow, sprites.btnGold, AccentGold, "MERGE ALL PETS", 21f, out TMP_Text mergeAllLbl);
            feedBtnLbl.enableAutoSizing = true; feedBtnLbl.fontSizeMin = 15f; feedBtnLbl.fontSizeMax = 21f;
            levelDownPetLbl.enableAutoSizing = true; levelDownPetLbl.fontSizeMin = 15f; levelDownPetLbl.fontSizeMax = 21f;
            mergeAllLbl.enableAutoSizing = true; mergeAllLbl.fontSizeMin = 15f; mergeAllLbl.fontSizeMax = 21f;

            // Owned Pets Grid ScrollView
            RectTransform gridScrollRt = CreateRect("OwnedPetsScrollView", root);
            StretchFull(gridScrollRt, 0f, 0f, 0f, 320f);
            Image gridBg = gridScrollRt.gameObject.AddComponent<Image>();
            gridBg.sprite = sprites.panel;
            gridBg.type = Image.Type.Sliced;
            gridBg.color = CardInset;

            ScrollRect scroll = gridScrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 30f;

            RectTransform viewport = CreateRect("Viewport", gridScrollRt);
            StretchFull(viewport, 12f, 12f, 12f, 12f);
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            RectTransform gridContent = CreateRect("OwnedPetsGridContent", viewport);
            gridContent.anchorMin = new Vector2(0f, 1f);
            gridContent.anchorMax = new Vector2(1f, 1f);
            gridContent.pivot = new Vector2(0.5f, 1f);
            gridContent.anchoredPosition = Vector2.zero;
            gridContent.sizeDelta = Vector2.zero;

            GridLayoutGroup glg = gridContent.gameObject.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(188f, 198f);
            glg.spacing = new Vector2(14f, 14f);
            glg.padding = new RectOffset(8, 8, 8, 16);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 5;
            glg.childAlignment = TextAnchor.UpperLeft;

            ContentSizeFitter csf = gridContent.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = gridContent;

            MetaItemSlotUI template = CreateItemSlotWidget("PetSlotTemplate", gridContent, new Vector2(188f, 198f), sprites);
            template.gameObject.SetActive(false);

            view.SetupReferences(
                frameImg,
                petIconImg,
                petNameLbl,
                rarityLevelLbl,
                statsLbl,
                skillLbl,
                feedBtn,
                feedBtnLbl,
                mergeAllBtn,
                gridContent,
                template,
                mergeAllLbl);
            view.SetupLevelDownButton(levelDownPetBtn, levelDownPetLbl);
            root.gameObject.SetActive(false);
            return view;
        }

        private static SurvivorsSubView BuildSurvivorsSubView(RectTransform lowerArea, MetaSprites sprites)
        {
            RectTransform root = CreateRect("SurvivorsSubViewRoot", lowerArea);
            StretchFull(root);
            SurvivorsSubView view = root.gameObject.AddComponent<SurvivorsSubView>();

            // Top Active Hero Upgrade Bar
            RectTransform activeBar = CreateRect("ActiveSurvivorBar", root);
            activeBar.anchorMin = new Vector2(0f, 1f);
            activeBar.anchorMax = new Vector2(1f, 1f);
            activeBar.pivot = new Vector2(0.5f, 1f);
            activeBar.anchoredPosition = Vector2.zero;
            activeBar.sizeDelta = new Vector2(0f, 236f);
            Image barBg = activeBar.gameObject.AddComponent<Image>();
            barBg.sprite = sprites.panel;
            barBg.type = Image.Type.Sliced;
            barBg.color = PanelSlate;

            RectTransform portraitFrame = CreateRect("ActivePortraitFrame", activeBar);
            portraitFrame.anchorMin = new Vector2(0f, 1f);
            portraitFrame.anchorMax = new Vector2(0f, 1f);
            portraitFrame.pivot = new Vector2(0f, 1f);
            portraitFrame.anchoredPosition = new Vector2(20f, -16f);
            portraitFrame.sizeDelta = new Vector2(124f, 124f);
            Image pfBg = portraitFrame.gameObject.AddComponent<Image>();
            pfBg.sprite = sprites.card;
            pfBg.type = Image.Type.Sliced;
            pfBg.color = CardInset;

            RectTransform portraitRt = CreateRect("ActivePortraitImage", portraitFrame);
            StretchFull(portraitRt, 10f, 10f, 10f, 10f);
            Image activePortraitImg = portraitRt.gameObject.AddComponent<Image>();
            activePortraitImg.sprite = sprites.playerHero;
            activePortraitImg.preserveAspect = true;
            activePortraitImg.raycastTarget = false;

            TMP_Text activeHeaderLbl = CreateTMP("ActiveHeroHeader", activeBar, "Common — Lv.1 (1★)", 30f, FontStyles.Bold, TextHeading, TextAlignmentOptions.MidlineLeft);
            activeHeaderLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            activeHeaderLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            activeHeaderLbl.rectTransform.offsetMin = new Vector2(162f, -60f);
            activeHeaderLbl.rectTransform.offsetMax = new Vector2(-20f, -16f);

            TMP_Text activeStatsLbl = CreateTMP("ActiveHeroStats", activeBar, "ATK +20  |  HP +80  |  Crit +0%", 22f, FontStyles.Normal, Color.white, TextAlignmentOptions.TopLeft);
            activeStatsLbl.textWrappingMode = TextWrappingModes.Normal;
            activeStatsLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            activeStatsLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            activeStatsLbl.rectTransform.offsetMin = new Vector2(162f, -138f);
            activeStatsLbl.rectTransform.offsetMax = new Vector2(-20f, -64f);

            RectTransform upgradeRow = CreateRect("ActiveHeroButtonsRow", activeBar);
            upgradeRow.anchorMin = new Vector2(0f, 0f);
            upgradeRow.anchorMax = new Vector2(1f, 0f);
            upgradeRow.pivot = new Vector2(0.5f, 0f);
            upgradeRow.anchoredPosition = new Vector2(0f, 14f);
            upgradeRow.sizeDelta = new Vector2(-40f, 72f);
            HorizontalLayoutGroup uHlg = upgradeRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            uHlg.spacing = 16f;
            uHlg.childControlWidth = true;
            uHlg.childControlHeight = true;
            uHlg.childForceExpandWidth = true;
            uHlg.childForceExpandHeight = true;

            Button levelUpBtn = CreateFlexButton("SurvivorLevelUpButton", upgradeRow, sprites.btnGreen, AccentGreen, "LEVEL UP", 22f, out TMP_Text levelUpLbl);
            Button starUpBtn = CreateFlexButton("SurvivorStarUpButton", upgradeRow, sprites.btnGold, AccentGold, "STAR UP", 22f, out TMP_Text starUpLbl);

            // Roster List ScrollView
            RectTransform rosterScrollArea = CreateRect("SurvivorRosterScrollArea", root);
            StretchFull(rosterScrollArea, 0f, 0f, 0f, 248f);
            Image rosterBg = rosterScrollArea.gameObject.AddComponent<Image>();
            rosterBg.sprite = sprites.panel;
            rosterBg.type = Image.Type.Sliced;
            rosterBg.color = CardInset;

            RectTransform rosterContent = CreateVerticalScrollView("SurvivorRosterScroll", rosterScrollArea, 12f, 12f);
            MetaCardRowUI heroCardTemplate = CreateHorizontalCardRow("SurvivorCardTemplate", rosterContent, 184f, sprites, sprites.playerHero);
            heroCardTemplate.gameObject.SetActive(false);

            view.SetupReferences(
                rosterContent,
                heroCardTemplate,
                activeHeaderLbl,
                activeStatsLbl,
                levelUpBtn,
                levelUpLbl,
                starUpBtn,
                starUpLbl,
                activePortraitImg);
            root.gameObject.SetActive(false);
            return view;
        }

        private static void BuildItemInspectorModal(RectTransform modalsLayer, EquipmentTabView equipView, MetaSprites sprites)
        {
            RectTransform modalRoot = CreateModalBackdrop("ItemInspectorModalRoot", modalsLayer);
            RectTransform card = CreateModalCard("ItemInspectorCard", modalRoot, new Vector2(900f, 960f), sprites.panel);

            Button closeBtn = CreateCloseXButton(card, sprites.btnRed);

            // Rarity frame + icon
            RectTransform frameRt = CreateRect("RarityFrame", card);
            frameRt.anchorMin = new Vector2(0.5f, 1f);
            frameRt.anchorMax = new Vector2(0.5f, 1f);
            frameRt.pivot = new Vector2(0.5f, 1f);
            frameRt.anchoredPosition = new Vector2(0f, -64f);
            frameRt.sizeDelta = new Vector2(180f, 180f);
            Image frameImg = frameRt.gameObject.AddComponent<Image>();
            frameImg.sprite = sprites.frameCommon;
            frameImg.type = Image.Type.Sliced;

            RectTransform iconRt = CreateRect("ItemIcon", frameRt);
            StretchFull(iconRt, 20f, 20f, 20f, 20f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            RectTransform sBadgeRt = CreateRect("SGradeBadge", frameRt);
            sBadgeRt.anchorMin = new Vector2(1f, 1f);
            sBadgeRt.anchorMax = new Vector2(1f, 1f);
            sBadgeRt.pivot = new Vector2(1f, 1f);
            sBadgeRt.anchoredPosition = new Vector2(-6f, -6f);
            sBadgeRt.sizeDelta = new Vector2(56f, 56f);
            Image sBadgeImg = sBadgeRt.gameObject.AddComponent<Image>();
            sBadgeImg.sprite = sprites.iconSBadge;
            sBadgeImg.preserveAspect = true;
            sBadgeImg.raycastTarget = false;
            sBadgeRt.gameObject.SetActive(false);

            TMP_Text nameLbl = CreateTMP("ItemName", card, "Kunai", 42f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            nameLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            nameLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            nameLbl.rectTransform.anchoredPosition = new Vector2(0f, -278f);
            nameLbl.rectTransform.sizeDelta = new Vector2(-48f, 56f);

            TMP_Text rarityLevelLbl = CreateTMP("RarityLevel", card, "Common Weapon  |  Lv.1 / 20", 26f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
            rarityLevelLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            rarityLevelLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            rarityLevelLbl.rectTransform.anchoredPosition = new Vector2(0f, -330f);
            rarityLevelLbl.rectTransform.sizeDelta = new Vector2(-48f, 40f);

            TMP_Text statLbl = CreateTMP("StatText", card, "ATK +25", 34f, FontStyles.Bold, TextSilver, TextAlignmentOptions.Center);
            statLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            statLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            statLbl.rectTransform.anchoredPosition = new Vector2(0f, -384f);
            statLbl.rectTransform.sizeDelta = new Vector2(-48f, 48f);

            RectTransform perksBox = CreateRect("PerksBox", card);
            perksBox.anchorMin = new Vector2(0.5f, 1f);
            perksBox.anchorMax = new Vector2(0.5f, 1f);
            perksBox.pivot = new Vector2(0.5f, 1f);
            perksBox.anchoredPosition = new Vector2(0f, -432f);
            perksBox.sizeDelta = new Vector2(812f, 224f);
            Image perksBg = perksBox.gameObject.AddComponent<Image>();
            perksBg.sprite = sprites.card;
            perksBg.type = Image.Type.Sliced;
            perksBg.color = CardInset;

            TMP_Text perksLbl = CreateTMP("PerksText", perksBox, "Rarity perks...", 22f, FontStyles.Normal, TextMuted, TextAlignmentOptions.TopLeft);
            perksLbl.textWrappingMode = TextWrappingModes.Normal;
            StretchFull(perksLbl.rectTransform, 20f, 20f, 14f, 14f);

            // 2x2 Action Buttons Grid
            Button equipBtn = CreateStyledButton("EquipButton", card, new Vector2(-210f, -246f), new Vector2(390f, 88f), sprites.btnPrimary, AccentBlue, "EQUIP", 28f, out TMP_Text equipLbl);
            Button upgradeBtn = CreateStyledButton("UpgradeButton", card, new Vector2(210f, -246f), new Vector2(390f, 88f), sprites.btnGreen, AccentGreen, "UPGRADE", 24f, out TMP_Text upgradeLbl);
            Button levelDownBtn = CreateStyledButton("LevelDownButton", card, new Vector2(-210f, -356f), new Vector2(390f, 88f), sprites.btnRed, AccentRed, "LEVEL DOWN (100%)", 22f, out TMP_Text levelDownLbl);
            Button mergeBtn = CreateStyledButton("MergeButton", card, new Vector2(210f, -356f), new Vector2(390f, 88f), sprites.btnGold, AccentGold, "MERGE +1", 26f, out TMP_Text mergeLbl);

            closeBtn.transform.SetAsLastSibling();

            equipView.SetupInspectorReferences(
                modalRoot.gameObject,
                frameImg,
                iconImg,
                sBadgeRt.gameObject,
                nameLbl,
                rarityLevelLbl,
                statLbl,
                perksLbl,
                equipBtn,
                equipLbl,
                upgradeBtn,
                upgradeLbl,
                levelDownBtn,
                levelDownLbl,
                mergeBtn,
                mergeLbl,
                closeBtn);

            modalRoot.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------------
        // TAB 3: TALENTS (EVOLVE) TAB
        // ---------------------------------------------------------------------

        private static GameObject BuildTalentsTab(RectTransform contentArea, MetaSprites sprites)
        {
            RectTransform root = CreateRect("TalentsTab", contentArea);
            StretchFull(root);
            TalentsTabView view = root.gameObject.AddComponent<TalentsTabView>();

            RectTransform headerBox = CreateRect("TalentsHeader", root);
            headerBox.anchorMin = new Vector2(0f, 1f);
            headerBox.anchorMax = new Vector2(1f, 1f);
            headerBox.pivot = new Vector2(0.5f, 1f);
            headerBox.anchoredPosition = new Vector2(0f, -18f);
            headerBox.sizeDelta = new Vector2(-48f, 96f);
            Image hBg = headerBox.gameObject.AddComponent<Image>();
            hBg.sprite = sprites.panel;
            hBg.type = Image.Type.Sliced;
            hBg.color = PanelSlate;

            TMP_Text summaryLbl = CreateTMP("SummaryText", headerBox, "EVOLVE TALENTS  |  Total Levels: 0", 30f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            StretchFull(summaryLbl.rectTransform, 16f, 16f, 8f, 8f);

            RectTransform scrollArea = CreateRect("TalentsScrollArea", root);
            StretchFull(scrollArea, 0f, 0f, 0f, 128f);
            RectTransform listContent = CreateVerticalScrollView("TalentsScroll", scrollArea, 24f, 18f);

            MetaCardRowUI template = CreateHorizontalCardRow("TalentCardTemplate", listContent, 162f, sprites, sprites.navTalents);
            template.gameObject.SetActive(false);

            view.SetupReferences(summaryLbl, listContent, template);
            return root.gameObject;
        }

        // ---------------------------------------------------------------------
        // TAB 4: TRIALS TAB
        // ---------------------------------------------------------------------

        private static GameObject BuildTrialsTab(RectTransform contentArea, MetaSprites sprites)
        {
            RectTransform root = CreateRect("TrialsTab", contentArea);
            StretchFull(root);
            TrialsTabView view = root.gameObject.AddComponent<TrialsTabView>();

            RectTransform headerBox = CreateRect("TrialsHeader", root);
            headerBox.anchorMin = new Vector2(0f, 1f);
            headerBox.anchorMax = new Vector2(1f, 1f);
            headerBox.pivot = new Vector2(0.5f, 1f);
            headerBox.anchoredPosition = new Vector2(0f, -18f);
            headerBox.sizeDelta = new Vector2(-48f, 96f);
            Image hBg = headerBox.gameObject.AddComponent<Image>();
            hBg.sprite = sprites.panel;
            hBg.type = Image.Type.Sliced;
            hBg.color = PanelSlate;

            TMP_Text headerLbl = CreateTMP("HeaderText", headerBox, "TRIALS & EVENTS", 30f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            StretchFull(headerLbl.rectTransform, 16f, 16f, 8f, 8f);

            RectTransform listRt = CreateRect("TrialsCardsList", root);
            StretchFull(listRt, 24f, 24f, 24f, 136f);
            VerticalLayoutGroup vlg = listRt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 24f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            MetaCardRowUI[] prewired = new MetaCardRowUI[3];
            for (int i = 0; i < 3; i++)
            {
                prewired[i] = CreateHorizontalCardRow("TrialCard_" + i, listRt, 236f, sprites, sprites.navTrials);
            }

            view.SetupReferences(headerLbl, prewired, listRt, null);
            return root.gameObject;
        }

        // ---------------------------------------------------------------------
        // MODALS (PATROL, MISSIONS, MAIL & LOGIN, SETTINGS)
        // ---------------------------------------------------------------------

        private static PatrolModalView BuildPatrolModal(RectTransform modalsLayer, MetaSprites sprites)
        {
            RectTransform host = CreateRect("PatrolModalHost", modalsLayer);
            StretchFull(host);
            PatrolModalView view = host.gameObject.AddComponent<PatrolModalView>();

            RectTransform modalRoot = CreateModalBackdrop("PatrolModalRoot", host);
            RectTransform card = CreateModalCard("PatrolCard", modalRoot, new Vector2(920f, 1140f), sprites.panel);
            Button closeBtn = CreateCloseXButton(card, sprites.btnRed);

            TMP_Text title = CreateTMP("Title", card, "PATROL EARNINGS", 42f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -48f);
            title.rectTransform.sizeDelta = new Vector2(-140f, 56f);

            // Idle Patrol Section
            RectTransform idleBox = CreateRect("IdleSection", card);
            idleBox.anchorMin = new Vector2(0.5f, 1f);
            idleBox.anchorMax = new Vector2(0.5f, 1f);
            idleBox.pivot = new Vector2(0.5f, 1f);
            idleBox.anchoredPosition = new Vector2(0f, -112f);
            idleBox.sizeDelta = new Vector2(840f, 540f);
            Image idleBg = idleBox.gameObject.AddComponent<Image>();
            idleBg.sprite = sprites.card;
            idleBg.type = Image.Type.Sliced;
            idleBg.color = CardInset;

            TMP_Text elapsedTimer = CreateTMP("ElapsedTimer", idleBox, "Patrol Time: 00:45:00 / 24:00:00", 28f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
            elapsedTimer.rectTransform.anchorMin = new Vector2(0f, 1f);
            elapsedTimer.rectTransform.anchorMax = new Vector2(1f, 1f);
            elapsedTimer.rectTransform.anchoredPosition = new Vector2(0f, -34f);
            elapsedTimer.rectTransform.sizeDelta = new Vector2(-32f, 40f);

            TMP_Text idleRate = CreateTMP("IdleRate", idleBox, "180 Gold/hr  |  25 XP/hr", 22f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            idleRate.rectTransform.anchorMin = new Vector2(0f, 1f);
            idleRate.rectTransform.anchorMax = new Vector2(1f, 1f);
            idleRate.rectTransform.anchoredPosition = new Vector2(0f, -74f);
            idleRate.rectTransform.sizeDelta = new Vector2(-32f, 34f);

            TMP_Text idlePreview = CreateTMP("IdlePreview", idleBox, "+135 Gold  |  +18 XP", 23f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            idlePreview.textWrappingMode = TextWrappingModes.Normal;
            idlePreview.rectTransform.anchorMin = new Vector2(0f, 1f);
            idlePreview.rectTransform.anchorMax = new Vector2(1f, 1f);
            idlePreview.rectTransform.anchoredPosition = new Vector2(0f, -124f);
            idlePreview.rectTransform.sizeDelta = new Vector2(-48f, 64f);
            idlePreview.enableAutoSizing = true;
            idlePreview.fontSizeMin = 16f;
            idlePreview.fontSizeMax = 23f;
            idlePreview.overflowMode = TextOverflowModes.Ellipsis;

            // Visual Reward Icon Grid for Patrol Loot (P5)
            RectTransform idleGridRt = CreateRect("IdleRewardGrid", idleBox);
            idleGridRt.anchorMin = new Vector2(0.5f, 1f);
            idleGridRt.anchorMax = new Vector2(0.5f, 1f);
            idleGridRt.pivot = new Vector2(0.5f, 1f);
            idleGridRt.anchoredPosition = new Vector2(0f, -166f);
            idleGridRt.sizeDelta = new Vector2(790f, 240f);
            GridLayoutGroup pGlg = idleGridRt.gameObject.AddComponent<GridLayoutGroup>();
            pGlg.cellSize = new Vector2(146f, 160f);
            pGlg.spacing = new Vector2(12f, 10f);
            pGlg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            pGlg.constraintCount = 5;
            pGlg.childAlignment = TextAnchor.MiddleCenter;

            MetaItemSlotUI patrolSlotTemplate = CreateItemSlotWidget("PatrolRewardSlotTemplate", idleGridRt, new Vector2(146f, 160f), sprites);
            patrolSlotTemplate.gameObject.SetActive(false);

            Button claimIdleBtn = CreateStyledButton("ClaimIdleButton", idleBox, Vector2.zero, new Vector2(520f, 84f), sprites.btnGold, AccentGold, "CLAIM PATROL", 30f, out TMP_Text claimIdleLbl);
            RectTransform ciRt = claimIdleBtn.GetComponent<RectTransform>();
            ciRt.anchorMin = new Vector2(0.5f, 0f);
            ciRt.anchorMax = new Vector2(0.5f, 0f);
            ciRt.pivot = new Vector2(0.5f, 0f);
            ciRt.anchoredPosition = new Vector2(0f, 20f);

            // Quick Patrol Section
            RectTransform quickBox = CreateRect("QuickSection", card);
            quickBox.anchorMin = new Vector2(0.5f, 1f);
            quickBox.anchorMax = new Vector2(0.5f, 1f);
            quickBox.pivot = new Vector2(0.5f, 1f);
            quickBox.anchoredPosition = new Vector2(0f, -674f);
            quickBox.sizeDelta = new Vector2(840f, 416f);
            Image quickBg = quickBox.gameObject.AddComponent<Image>();
            quickBg.sprite = sprites.card;
            quickBg.type = Image.Type.Sliced;
            quickBg.color = CardInset;

            TMP_Text qHeader = CreateTMP("QuickHeader", quickBox, "QUICK PATROL (INSTANT 5 HOURS)", 28f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
            qHeader.rectTransform.anchorMin = new Vector2(0f, 1f);
            qHeader.rectTransform.anchorMax = new Vector2(1f, 1f);
            qHeader.rectTransform.anchoredPosition = new Vector2(0f, -38f);
            qHeader.rectTransform.sizeDelta = new Vector2(-32f, 44f);

            TMP_Text quickPreview = CreateTMP("QuickPreview", quickBox, "+900 Gold  |  +125 XP  |  +2 Designs", 24f, FontStyles.Normal, Color.white, TextAlignmentOptions.Center);
            quickPreview.textWrappingMode = TextWrappingModes.Normal;
            quickPreview.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            quickPreview.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            quickPreview.rectTransform.anchoredPosition = new Vector2(0f, 24f);
            quickPreview.rectTransform.sizeDelta = new Vector2(-48f, 140f);
            quickPreview.enableAutoSizing = true;
            quickPreview.fontSizeMin = 17f;
            quickPreview.fontSizeMax = 24f;
            quickPreview.overflowMode = TextOverflowModes.Ellipsis;

            Button quickEnergyBtn = CreateStyledButton("QuickEnergyButton", quickBox, new Vector2(-204f, -126f), new Vector2(380f, 92f), sprites.btnPrimary, AccentBlue, "15 Energy (3/3)", 24f, out TMP_Text quickEnergyLbl);
            Button quickAdBtn = CreateStyledButton("QuickAdButton", quickBox, new Vector2(204f, -126f), new Vector2(380f, 92f), sprites.btnGreen, AccentGreen, "Free Ad (1/1)", 24f, out TMP_Text quickAdLbl);

            closeBtn.transform.SetAsLastSibling();

            view.SetupReferences(
                modalRoot.gameObject,
                closeBtn,
                elapsedTimer,
                idleRate,
                idlePreview,
                claimIdleBtn,
                claimIdleLbl,
                quickPreview,
                quickEnergyBtn,
                quickEnergyLbl,
                quickAdBtn,
                quickAdLbl);
            view.SetupRewardPreviewGrid(idleGridRt, patrolSlotTemplate);

            modalRoot.gameObject.SetActive(false);
            return view;
        }

        private static MissionsModalView BuildMissionsModal(RectTransform modalsLayer, MetaSprites sprites)
        {
            RectTransform host = CreateRect("MissionsModalHost", modalsLayer);
            StretchFull(host);
            MissionsModalView view = host.gameObject.AddComponent<MissionsModalView>();

            RectTransform modalRoot = CreateModalBackdrop("MissionsModalRoot", host);
            RectTransform card = CreateModalCard("MissionsCard", modalRoot, new Vector2(960f, 1340f), sprites.panel);
            Button closeBtn = CreateCloseXButton(card, sprites.btnRed);

            TMP_Text title = CreateTMP("Title", card, "MISSIONS", 42f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -46f);
            title.rectTransform.sizeDelta = new Vector2(-120f, 56f);

            // Daily / Weekly Mode Tabs
            RectTransform modeRow = CreateRect("ModeTabs", card);
            modeRow.anchorMin = new Vector2(0.5f, 1f);
            modeRow.anchorMax = new Vector2(0.5f, 1f);
            modeRow.pivot = new Vector2(0.5f, 1f);
            modeRow.anchoredPosition = new Vector2(0f, -106f);
            modeRow.sizeDelta = new Vector2(880f, 72f);
            HorizontalLayoutGroup mHlg = modeRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            mHlg.spacing = 16f;
            mHlg.childControlWidth = true;
            mHlg.childControlHeight = true;
            mHlg.childForceExpandWidth = true;
            mHlg.childForceExpandHeight = true;

            Button dailyBtn = CreateFlexButton("DailyTabButton", modeRow, sprites.tabActive, Color.white, "DAILY", 28f, out _);
            Button weeklyBtn = CreateFlexButton("WeeklyTabButton", modeRow, sprites.tabInactive, TabInactiveTint, "WEEKLY", 28f, out _);

            // Activity Bar & 5 Milestone Chests
            RectTransform actBox = CreateRect("ActivityBox", card);
            actBox.anchorMin = new Vector2(0.5f, 1f);
            actBox.anchorMax = new Vector2(0.5f, 1f);
            actBox.pivot = new Vector2(0.5f, 1f);
            actBox.anchoredPosition = new Vector2(0f, -196f);
            actBox.sizeDelta = new Vector2(880f, 206f);
            Image actBg = actBox.gameObject.AddComponent<Image>();
            actBg.sprite = sprites.card;
            actBg.type = Image.Type.Sliced;
            actBg.color = CardInset;

            TMP_Text actPtsLbl = CreateTMP("ActivityPts", actBox, "Activity: 0 / 100", 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            actPtsLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            actPtsLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            actPtsLbl.rectTransform.anchoredPosition = new Vector2(0f, -24f);
            actPtsLbl.rectTransform.sizeDelta = new Vector2(-32f, 36f);

            RectTransform barTrack = CreateRect("ActivityTrack", actBox);
            barTrack.anchorMin = new Vector2(0.5f, 1f);
            barTrack.anchorMax = new Vector2(0.5f, 1f);
            barTrack.pivot = new Vector2(0.5f, 1f);
            barTrack.anchoredPosition = new Vector2(0f, -54f);
            barTrack.sizeDelta = new Vector2(820f, 22f);
            Image trackImg = barTrack.gameObject.AddComponent<Image>();
            trackImg.color = new Color(0.045f, 0.050f, 0.065f, 1f);

            RectTransform barFillRt = CreateRect("Fill", barTrack);
            StretchFull(barFillRt);
            Image actFillImg = barFillRt.gameObject.AddComponent<Image>();
            actFillImg.sprite = sprites.uiBarFill != null ? sprites.uiBarFill : sprites.btnGold;
            actFillImg.type = Image.Type.Filled;
            actFillImg.fillMethod = Image.FillMethod.Horizontal;
            actFillImg.fillAmount = 0f;
            actFillImg.color = BarFillFrost;

            RectTransform chestsRow = CreateRect("MilestoneChestsRow", actBox);
            chestsRow.anchorMin = new Vector2(0.5f, 0f);
            chestsRow.anchorMax = new Vector2(0.5f, 0f);
            chestsRow.pivot = new Vector2(0.5f, 0f);
            chestsRow.anchoredPosition = new Vector2(0f, 12f);
            chestsRow.sizeDelta = new Vector2(832f, 108f);
            HorizontalLayoutGroup cHlg = chestsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            cHlg.spacing = 12f;
            cHlg.childControlWidth = true;
            cHlg.childControlHeight = true;
            cHlg.childForceExpandWidth = true;
            cHlg.childForceExpandHeight = true;

            Button[] chestBtns = new Button[5];
            TMP_Text[] chestLbls = new TMP_Text[5];
            Image[] chestImgs = new Image[5];
            int[] thresholds = { 20, 40, 60, 80, 100 };

            for (int i = 0; i < 5; i++)
            {
                RectTransform cRt = CreateRect("ActChest_" + thresholds[i], chestsRow);
                Image cBg = cRt.gameObject.AddComponent<Image>();
                cBg.sprite = sprites.card;
                cBg.type = Image.Type.Sliced;
                cBg.color = CardSlate;
                Button cBtn = cRt.gameObject.AddComponent<Button>();
                cBtn.targetGraphic = cBg;

                RectTransform iRt = CreateRect("Icon", cRt);
                iRt.anchorMin = new Vector2(0.5f, 1f);
                iRt.anchorMax = new Vector2(0.5f, 1f);
                iRt.pivot = new Vector2(0.5f, 1f);
                iRt.anchoredPosition = new Vector2(0f, -8f);
                iRt.sizeDelta = new Vector2(56f, 56f);
                Image cImg = iRt.gameObject.AddComponent<Image>();
                cImg.sprite = i >= 4 ? sprites.chestSGrade : (i >= 2 ? sprites.chestEdf : sprites.chestArmy);
                cImg.preserveAspect = true;
                cImg.raycastTarget = false;

                TMP_Text cLbl = CreateTMP("Label", cRt, thresholds[i].ToString(), 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
                cLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                cLbl.rectTransform.anchorMax = new Vector2(1f, 0f);
                cLbl.rectTransform.pivot = new Vector2(0.5f, 0f);
                cLbl.rectTransform.anchoredPosition = new Vector2(0f, 6f);
                cLbl.rectTransform.sizeDelta = new Vector2(0f, 30f);

                chestBtns[i] = cBtn;
                chestLbls[i] = cLbl;
                chestImgs[i] = cImg;
            }

            // Mission Rows Scroll
            RectTransform listArea = CreateRect("MissionListArea", card);
            StretchFull(listArea, 24f, 24f, 120f, 420f);
            RectTransform listContent = CreateVerticalScrollView("MissionScroll", listArea, 8f, 14f);

            MetaCardRowUI rowTemplate = CreateHorizontalCardRow("MissionRowTemplate", listContent, 158f, sprites, sprites.iconMission);
            rowTemplate.gameObject.SetActive(false);

            Button claimAllMissionsBtn = CreateStyledButton("ClaimAllMissionsButton", card, Vector2.zero, new Vector2(480f, 84f), sprites.btnGold, AccentGold, "CLAIM ALL", 30f, out TMP_Text claimAllMissionsLbl);
            RectTransform camRt = claimAllMissionsBtn.GetComponent<RectTransform>();
            camRt.anchorMin = new Vector2(0.5f, 0f);
            camRt.anchorMax = new Vector2(0.5f, 0f);
            camRt.pivot = new Vector2(0.5f, 0f);
            camRt.anchoredPosition = new Vector2(0f, 22f);

            view.SetupReferences(
                modalRoot.gameObject,
                closeBtn,
                dailyBtn,
                weeklyBtn,
                dailyBtn.GetComponent<Image>(),
                weeklyBtn.GetComponent<Image>(),
                actPtsLbl,
                actFillImg,
                chestBtns,
                chestLbls,
                chestImgs,
                listContent,
                rowTemplate);
            view.SetupTabSprites(sprites.tabActive, sprites.tabInactive);
            view.SetupClaimAllButton(claimAllMissionsBtn, claimAllMissionsLbl);

            closeBtn.transform.SetAsLastSibling();

            modalRoot.gameObject.SetActive(false);
            return view;
        }

        private static MailAndLoginModalView BuildMailAndLoginModal(RectTransform modalsLayer, MetaSprites sprites)
        {
            RectTransform host = CreateRect("MailAndLoginModalHost", modalsLayer);
            StretchFull(host);
            MailAndLoginModalView view = host.gameObject.AddComponent<MailAndLoginModalView>();

            RectTransform modalRoot = CreateModalBackdrop("MailAndLoginModalRoot", host);
            RectTransform card = CreateModalCard("MailAndLoginCard", modalRoot, new Vector2(960f, 1340f), sprites.panel);
            Button closeBtn = CreateCloseXButton(card, sprites.btnRed);

            TMP_Text title = CreateTMP("Title", card, "MAIL & 7-DAY LOGIN", 40f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -46f);
            title.rectTransform.sizeDelta = new Vector2(-120f, 56f);

            RectTransform modeRow = CreateRect("ModeTabs", card);
            modeRow.anchorMin = new Vector2(0.5f, 1f);
            modeRow.anchorMax = new Vector2(0.5f, 1f);
            modeRow.pivot = new Vector2(0.5f, 1f);
            modeRow.anchoredPosition = new Vector2(0f, -106f);
            modeRow.sizeDelta = new Vector2(880f, 72f);
            HorizontalLayoutGroup mHlg = modeRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            mHlg.spacing = 16f;
            mHlg.childControlWidth = true;
            mHlg.childControlHeight = true;
            mHlg.childForceExpandWidth = true;
            mHlg.childForceExpandHeight = true;

            Button mailTabBtn = CreateFlexButton("MailTabButton", modeRow, sprites.tabActive, Color.white, "INBOX MAIL", 26f, out _);
            Button loginTabBtn = CreateFlexButton("LoginTabButton", modeRow, sprites.tabInactive, TabInactiveTint, "7-DAY LOGIN", 26f, out _);

            // Mail Section Root
            RectTransform mailRoot = CreateRect("MailSectionRoot", card);
            StretchFull(mailRoot, 24f, 24f, 24f, 198f);

            RectTransform mailScrollArea = CreateRect("MailScrollArea", mailRoot);
            StretchFull(mailScrollArea, 0f, 0f, 108f, 0f);
            RectTransform mailContainer = CreateVerticalScrollView("MailScroll", mailScrollArea, 8f, 14f);

            MetaCardRowUI mailTemplate = CreateHorizontalCardRow("MailRowTemplate", mailContainer, 224f, sprites, sprites.iconMail);
            mailTemplate.gameObject.SetActive(false);

            TMP_Text emptyMailLbl = CreateTMP("EmptyMailText", mailScrollArea, "No messages in inbox.", 28f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            StretchFull(emptyMailLbl.rectTransform);
            emptyMailLbl.gameObject.SetActive(false);

            Button claimAllBtn = CreateStyledButton("ClaimAllMailButton", mailRoot, Vector2.zero, new Vector2(480f, 88f), sprites.btnGold, AccentGold, "CLAIM ALL MAIL", 30f, out _);
            RectTransform caRt = claimAllBtn.GetComponent<RectTransform>();
            caRt.anchorMin = new Vector2(0.5f, 0f);
            caRt.anchorMax = new Vector2(0.5f, 0f);
            caRt.pivot = new Vector2(0.5f, 0f);
            caRt.anchoredPosition = new Vector2(0f, 8f);

            // 7-Day Login Section Root
            RectTransform loginRoot = CreateRect("LoginSectionRoot", card);
            StretchFull(loginRoot, 24f, 24f, 24f, 198f);

            TMP_Text loginStatusLbl = CreateTMP("LoginStatusText", loginRoot, "Login Progress: 0 / 7 Days", 28f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
            loginStatusLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            loginStatusLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            loginStatusLbl.rectTransform.anchoredPosition = new Vector2(0f, -26f);
            loginStatusLbl.rectTransform.sizeDelta = new Vector2(0f, 44f);

            RectTransform loginScrollArea = CreateRect("LoginScrollArea", loginRoot);
            StretchFull(loginScrollArea, 0f, 0f, 110f, 58f);
            RectTransform loginContent = CreateVerticalScrollView("LoginScroll", loginScrollArea, 8f, 12f);

            MetaCardRowUI[] sevenDayCards = new MetaCardRowUI[7];
            for (int i = 0; i < 7; i++)
            {
                sevenDayCards[i] = CreateHorizontalCardRow("LoginDay_" + (i + 1), loginContent, 142f, sprites, sprites.iconCalendar);
            }

            Button claimTodayBtn = CreateStyledButton("ClaimTodayButton", loginRoot, Vector2.zero, new Vector2(500f, 88f), sprites.btnGreen, AccentGreen, "CLAIM TODAY'S REWARD", 28f, out TMP_Text claimTodayLbl);
            RectTransform ctRt = claimTodayBtn.GetComponent<RectTransform>();
            ctRt.anchorMin = new Vector2(0.5f, 0f);
            ctRt.anchorMax = new Vector2(0.5f, 0f);
            ctRt.pivot = new Vector2(0.5f, 0f);
            ctRt.anchoredPosition = new Vector2(0f, 8f);

            loginRoot.gameObject.SetActive(false);

            view.SetupReferences(
                modalRoot.gameObject,
                closeBtn,
                mailTabBtn,
                loginTabBtn,
                mailTabBtn.GetComponent<Image>(),
                loginTabBtn.GetComponent<Image>(),
                mailRoot.gameObject,
                loginRoot.gameObject,
                mailContainer,
                mailTemplate,
                emptyMailLbl,
                claimAllBtn,
                sevenDayCards,
                loginStatusLbl,
                claimTodayBtn,
                claimTodayLbl);
            view.SetupTabSprites(sprites.tabActive, sprites.tabInactive);
            closeBtn.transform.SetAsLastSibling();

            modalRoot.gameObject.SetActive(false);
            return view;
        }

        private static SettingsModalView BuildSettingsModal(RectTransform modalsLayer, MetaSprites sprites)
        {
            RectTransform host = CreateRect("SettingsModalHost", modalsLayer);
            StretchFull(host);
            SettingsModalView view = host.gameObject.AddComponent<SettingsModalView>();

            RectTransform modalRoot = CreateModalBackdrop("SettingsModalRoot", host);
            RectTransform card = CreateModalCard("SettingsCard", modalRoot, new Vector2(920f, 1220f), sprites.panel);
            Button closeBtn = CreateCloseXButton(card, sprites.btnRed);

            TMP_Text title = CreateTMP("Title", card, "SETTINGS", 42f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -48f);
            title.rectTransform.sizeDelta = new Vector2(-120f, 56f);

            // Audio Sliders
            Slider bgmSlider = CreateLabeledSlider("BgmSliderRow", card, -138f, "BGM Volume", sprites, out TMP_Text bgmLbl);
            Slider sfxSlider = CreateLabeledSlider("SfxSliderRow", card, -242f, "SFX Volume", sprites, out TMP_Text sfxLbl);

            // Gameplay Toggles (clear ON/OFF pill switches)
            Toggle hapticsToggle = CreateLabeledToggle("HapticsToggleRow", card, -352f, "Haptics Vibration", true, sprites, out TMP_Text hapticsStateLbl);
            Toggle joystickToggle = CreateLabeledToggle("JoystickToggleRow", card, -438f, "Show Virtual Joystick", true, sprites, out TMP_Text joystickStateLbl);
            Toggle reducedVfxToggle = CreateLabeledToggle("ReducedVfxToggleRow", card, -524f, "Reduced Combat VFX", false, sprites, out TMP_Text reducedVfxStateLbl);

            // Player ID Row
            RectTransform idBox = CreateRect("PlayerIdBox", card);
            idBox.anchorMin = new Vector2(0.5f, 1f);
            idBox.anchorMax = new Vector2(0.5f, 1f);
            idBox.pivot = new Vector2(0.5f, 1f);
            idBox.anchoredPosition = new Vector2(0f, -616f);
            idBox.sizeDelta = new Vector2(820f, 92f);
            Image idBg = idBox.gameObject.AddComponent<Image>();
            idBg.sprite = sprites.card;
            idBg.type = Image.Type.Sliced;
            idBg.color = CardInset;

            TMP_Text playerIdLbl = CreateTMP("PlayerIdText", idBox, "Player ID: SV-100001", 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            playerIdLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            playerIdLbl.rectTransform.anchorMax = new Vector2(0.68f, 1f);
            playerIdLbl.rectTransform.offsetMin = new Vector2(24f, 0f);
            playerIdLbl.rectTransform.offsetMax = Vector2.zero;

            Button copyIdBtn = CreateStyledButton("CopyIdButton", idBox, Vector2.zero, new Vector2(210f, 64f), sprites.btnPrimary, AccentBlue, "COPY ID", 24f, out _);
            RectTransform copyRt = copyIdBtn.GetComponent<RectTransform>();
            copyRt.anchorMin = new Vector2(1f, 0.5f);
            copyRt.anchorMax = new Vector2(1f, 0.5f);
            copyRt.pivot = new Vector2(1f, 0.5f);
            copyRt.anchoredPosition = new Vector2(-16f, 0f);

            // Gift Code Redemption Box
            RectTransform giftBox = CreateRect("GiftCodeBox", card);
            giftBox.anchorMin = new Vector2(0.5f, 1f);
            giftBox.anchorMax = new Vector2(0.5f, 1f);
            giftBox.pivot = new Vector2(0.5f, 1f);
            giftBox.anchoredPosition = new Vector2(0f, -730f);
            giftBox.sizeDelta = new Vector2(820f, 224f);
            Image giftBg = giftBox.gameObject.AddComponent<Image>();
            giftBg.sprite = sprites.card;
            giftBg.type = Image.Type.Sliced;
            giftBg.color = CardInset;

            TMP_Text giftHeader = CreateTMP("GiftHeader", giftBox, "GIFT CODE REDEMPTION", 24f, FontStyles.Bold, TextPearl, TextAlignmentOptions.MidlineLeft);
            giftHeader.rectTransform.anchorMin = new Vector2(0f, 1f);
            giftHeader.rectTransform.anchorMax = new Vector2(1f, 1f);
            giftHeader.rectTransform.offsetMin = new Vector2(22f, -44f);
            giftHeader.rectTransform.offsetMax = new Vector2(-22f, -10f);

            TMP_InputField giftInput = CreateTMPInputField("GiftCodeInput", giftBox, new Vector2(-118f, -10f), new Vector2(536f, 72f), "Enter code (SURVIVOR2026)", sprites.card);
            Button redeemBtn = CreateStyledButton("RedeemButton", giftBox, new Vector2(280f, -10f), new Vector2(220f, 72f), sprites.btnGreen, AccentGreen, "REDEEM", 26f, out _);

            TMP_Text giftFeedback = CreateTMP("GiftFeedbackText", giftBox, string.Empty, 22f, FontStyles.Normal, TextMuted, TextAlignmentOptions.MidlineLeft);
            giftFeedback.rectTransform.anchorMin = new Vector2(0f, 0f);
            giftFeedback.rectTransform.anchorMax = new Vector2(1f, 0f);
            giftFeedback.rectTransform.pivot = new Vector2(0.5f, 0f);
            giftFeedback.rectTransform.anchoredPosition = new Vector2(0f, 16f);
            giftFeedback.rectTransform.sizeDelta = new Vector2(-44f, 46f);

            // Reset Save Button (double-click confirm)
            Button resetBtn = CreateStyledButton("ResetSaveButton", card, new Vector2(0f, -496f), new Vector2(540f, 88f), sprites.btnRed, AccentRed, "RESET SAVE DATA", 28f, out TMP_Text resetLbl);

            view.SetupReferences(
                modalRoot.gameObject,
                closeBtn,
                bgmSlider,
                bgmLbl,
                sfxSlider,
                sfxLbl,
                hapticsToggle,
                joystickToggle,
                reducedVfxToggle,
                playerIdLbl,
                copyIdBtn,
                giftInput,
                redeemBtn,
                giftFeedback,
                resetBtn,
                resetLbl);
            view.SetupToggleStateLabels(hapticsStateLbl, joystickStateLbl, reducedVfxStateLbl);
            closeBtn.transform.SetAsLastSibling();

            modalRoot.gameObject.SetActive(false);
            return view;
        }

        // ---------------------------------------------------------------------
        // GLOBAL OVERLAYS (REWARD POPUP, AD OVERLAY, IAP POPUP, TOAST)
        // ---------------------------------------------------------------------

        private static void BuildGlobalOverlays(RectTransform modalsLayer, MetaNavigationController nav, MetaSprites sprites)
        {
            // 1. Generic Reward Summary Popup
            RectTransform rewardRoot = CreateModalBackdrop("RewardSummaryModalRoot", modalsLayer);
            RectTransform rewardCard = CreateModalCard("RewardCard", rewardRoot, new Vector2(900f, 820f), sprites.panel);

            TMP_Text rewardTitle = CreateTMP("RewardTitle", rewardCard, "REWARDS CLAIMED!", 42f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            rewardTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            rewardTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            rewardTitle.rectTransform.anchoredPosition = new Vector2(0f, -52f);
            rewardTitle.rectTransform.sizeDelta = new Vector2(-48f, 60f);

            TMP_Text rewardBody = CreateTMP("RewardBody", rewardCard, "+500 Gold", 26f, FontStyles.Normal, Color.white, TextAlignmentOptions.Center);
            rewardBody.textWrappingMode = TextWrappingModes.Normal;
            rewardBody.rectTransform.anchorMin = new Vector2(0f, 1f);
            rewardBody.rectTransform.anchorMax = new Vector2(1f, 1f);
            rewardBody.rectTransform.anchoredPosition = new Vector2(0f, -148f);
            rewardBody.rectTransform.sizeDelta = new Vector2(-72f, 130f);
            rewardBody.enableAutoSizing = true;
            rewardBody.fontSizeMin = 17f;
            rewardBody.fontSizeMax = 26f;
            rewardBody.overflowMode = TextOverflowModes.Ellipsis;

            RectTransform rewardGrid = CreateRect("RewardGrid", rewardCard);
            rewardGrid.anchorMin = new Vector2(0.5f, 0.5f);
            rewardGrid.anchorMax = new Vector2(0.5f, 0.5f);
            rewardGrid.anchoredPosition = new Vector2(0f, -44f);
            rewardGrid.sizeDelta = new Vector2(820f, 360f);
            GridLayoutGroup rGlg = rewardGrid.gameObject.AddComponent<GridLayoutGroup>();
            rGlg.cellSize = new Vector2(150f, 168f);
            rGlg.spacing = new Vector2(14f, 14f);
            rGlg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            rGlg.constraintCount = 5;
            rGlg.childAlignment = TextAnchor.MiddleCenter;

            MetaItemSlotUI rewardSlotTemplate = CreateItemSlotWidget("RewardSlotTemplate", rewardGrid, new Vector2(150f, 168f), sprites);
            rewardSlotTemplate.gameObject.SetActive(false);

            Button rewardConfirmBtn = CreateStyledButton("RewardConfirmButton", rewardCard, new Vector2(0f, -334f), new Vector2(440f, 92f), sprites.btnGold, AccentGold, "COLLECT", 34f, out _);

            // 2. Simulated Rewarded Ad Overlay
            RectTransform adRoot = CreateModalBackdrop("SimulatedAdOverlayRoot", modalsLayer);
            RectTransform adCard = CreateModalCard("SimulatedAdCard", adRoot, new Vector2(840f, 520f), sprites.panel);

            TMP_Text adTitle = CreateTMP("AdTitle", adCard, "REWARDED VIDEO AD", 38f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            adTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            adTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            adTitle.rectTransform.anchoredPosition = new Vector2(0f, -56f);
            adTitle.rectTransform.sizeDelta = new Vector2(-48f, 56f);

            TMP_Text adCountdown = CreateTMP("AdCountdown", adCard, "Reward granted in 2s...", 30f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            adCountdown.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            adCountdown.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            adCountdown.rectTransform.anchoredPosition = new Vector2(0f, 32f);
            adCountdown.rectTransform.sizeDelta = new Vector2(-48f, 52f);

            RectTransform adTrack = CreateRect("AdProgressTrack", adCard);
            adTrack.anchorMin = new Vector2(0.5f, 0.5f);
            adTrack.anchorMax = new Vector2(0.5f, 0.5f);
            adTrack.anchoredPosition = new Vector2(0f, -38f);
            adTrack.sizeDelta = new Vector2(680f, 34f);
            Image adTrackImg = adTrack.gameObject.AddComponent<Image>();
            adTrackImg.color = CardInset;

            RectTransform adFillRt = CreateRect("Fill", adTrack);
            StretchFull(adFillRt);
            Image adFillImg = adFillRt.gameObject.AddComponent<Image>();
            adFillImg.sprite = sprites.uiBarFill != null ? sprites.uiBarFill : sprites.btnGreen;
            adFillImg.type = Image.Type.Filled;
            adFillImg.fillMethod = Image.FillMethod.Horizontal;
            adFillImg.fillAmount = 0f;
            adFillImg.color = BarFillFrost;

            Button adCancelBtn = CreateStyledButton("AdCancelButton", adCard, new Vector2(0f, -168f), new Vector2(360f, 80f), sprites.btnRed, AccentRed, "CANCEL AD", 26f, out _);

            // 3. Simulated IAP Store Confirmation Popup
            RectTransform iapRoot = CreateModalBackdrop("SimulatedIapModalRoot", modalsLayer);
            RectTransform iapCard = CreateModalCard("SimulatedIapCard", iapRoot, new Vector2(860f, 580f), sprites.panel);

            TMP_Text iapTitle = CreateTMP("IapTitle", iapCard, "CONFIRM PURCHASE", 38f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            iapTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            iapTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            iapTitle.rectTransform.anchoredPosition = new Vector2(0f, -56f);
            iapTitle.rectTransform.sizeDelta = new Vector2(-48f, 56f);

            TMP_Text iapPrice = CreateTMP("IapPrice", iapCard, "$2.99", 52f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
            iapPrice.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            iapPrice.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            iapPrice.rectTransform.anchoredPosition = new Vector2(0f, 42f);
            iapPrice.rectTransform.sizeDelta = new Vector2(-48f, 68f);

            TMP_Text iapDisclaimer = CreateTMP("IapDisclaimer", iapCard, "Simulated Store Sandbox — No real money will be charged.", 24f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            iapDisclaimer.textWrappingMode = TextWrappingModes.Normal;
            iapDisclaimer.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            iapDisclaimer.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            iapDisclaimer.rectTransform.anchoredPosition = new Vector2(0f, -44f);
            iapDisclaimer.rectTransform.sizeDelta = new Vector2(-72f, 80f);

            Button iapConfirmBtn = CreateStyledButton("IapConfirmButton", iapCard, new Vector2(-190f, -196f), new Vector2(340f, 88f), sprites.btnGreen, AccentGreen, "BUY NOW", 28f, out _);
            Button iapCancelBtn = CreateStyledButton("IapCancelButton", iapCard, new Vector2(190f, -196f), new Vector2(340f, 88f), sprites.btnRed, AccentRed, "CANCEL", 28f, out _);

            // 4. Toast Banner (top-floating, non-blocking)
            RectTransform toastRt = CreateRect("ToastBanner", modalsLayer);
            toastRt.anchorMin = new Vector2(0.5f, 1f);
            toastRt.anchorMax = new Vector2(0.5f, 1f);
            toastRt.pivot = new Vector2(0.5f, 1f);
            toastRt.anchoredPosition = new Vector2(0f, -142f);
            toastRt.sizeDelta = new Vector2(880f, 84f);

            Image toastBg = toastRt.gameObject.AddComponent<Image>();
            toastBg.sprite = sprites.card;
            toastBg.type = Image.Type.Sliced;
            toastBg.color = new Color(0.08f, 0.09f, 0.115f, 0.96f);
            toastBg.raycastTarget = false;

            CanvasGroup toastGroup = toastRt.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            toastGroup.interactable = false;

            TMP_Text toastMsg = CreateTMP("ToastText", toastRt, "Toast message", 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(toastMsg.rectTransform, 20f, 20f, 8f, 8f);

            // 5. Gem-Spend Confirmation Modal (P2-12)
            RectTransform gemConfirmRoot = CreateModalBackdrop("GemConfirmModalRoot", modalsLayer);
            RectTransform gemConfirmCard = CreateModalCard("GemConfirmCard", gemConfirmRoot, new Vector2(840f, 500f), sprites.panel);

            TMP_Text gemConfirmTitle = CreateTMP("GemConfirmTitle", gemConfirmCard, "CONFIRM GEM SPEND", 38f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            gemConfirmTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            gemConfirmTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            gemConfirmTitle.rectTransform.anchoredPosition = new Vector2(0f, -54f);
            gemConfirmTitle.rectTransform.sizeDelta = new Vector2(-48f, 56f);

            TMP_Text gemConfirmBody = CreateTMP("GemConfirmBody", gemConfirmCard, "Spend 300 Gems to open this chest?", 28f, FontStyles.Normal, Color.white, TextAlignmentOptions.Center);
            gemConfirmBody.textWrappingMode = TextWrappingModes.Normal;
            gemConfirmBody.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            gemConfirmBody.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            gemConfirmBody.rectTransform.anchoredPosition = new Vector2(0f, 12f);
            gemConfirmBody.rectTransform.sizeDelta = new Vector2(-72f, 160f);
            gemConfirmBody.enableAutoSizing = true;
            gemConfirmBody.fontSizeMin = 18f;
            gemConfirmBody.fontSizeMax = 28f;
            gemConfirmBody.overflowMode = TextOverflowModes.Ellipsis;

            Button gemConfirmOkBtn = CreateStyledButton("GemConfirmOkButton", gemConfirmCard, new Vector2(-186f, -162f), new Vector2(336f, 88f), sprites.btnGold, AccentGold, "SPEND GEMS", 28f, out _);
            Button gemConfirmCancelBtn = CreateStyledButton("GemConfirmCancelButton", gemConfirmCard, new Vector2(186f, -162f), new Vector2(336f, 88f), sprites.btnRed, AccentRed, "CANCEL", 28f, out _);

            // 6. Offline "Welcome Back!" Patrol Earnings Modal (P5-3)
            RectTransform offlineRoot = CreateModalBackdrop("OfflineWelcomeModalRoot", modalsLayer);
            RectTransform offlineCard = CreateModalCard("OfflineWelcomeCard", offlineRoot, new Vector2(900f, 860f), sprites.panel);
            Button offlineCloseBtn = CreateCloseXButton(offlineCard, sprites.btnRed);

            TMP_Text offlineTitle = CreateTMP("OfflineTitle", offlineCard, "WELCOME BACK!", 44f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            offlineTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            offlineTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            offlineTitle.rectTransform.anchoredPosition = new Vector2(0f, -48f);
            offlineTitle.rectTransform.sizeDelta = new Vector2(-140f, 60f);

            TMP_Text offlineTime = CreateTMP("OfflineTimeText", offlineCard, "Offline Patrol: 01:00:00", 28f, FontStyles.Bold, TextSilver, TextAlignmentOptions.Center);
            offlineTime.rectTransform.anchorMin = new Vector2(0f, 1f);
            offlineTime.rectTransform.anchorMax = new Vector2(1f, 1f);
            offlineTime.rectTransform.anchoredPosition = new Vector2(0f, -110f);
            offlineTime.rectTransform.sizeDelta = new Vector2(-48f, 42f);

            TMP_Text offlineBody = CreateTMP("OfflineBodyText", offlineCard, "Your survivors gathered loot while you were away!", 24f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            offlineBody.textWrappingMode = TextWrappingModes.Normal;
            offlineBody.rectTransform.anchorMin = new Vector2(0f, 1f);
            offlineBody.rectTransform.anchorMax = new Vector2(1f, 1f);
            offlineBody.rectTransform.anchoredPosition = new Vector2(0f, -172f);
            offlineBody.rectTransform.sizeDelta = new Vector2(-72f, 80f);
            offlineBody.enableAutoSizing = true;
            offlineBody.fontSizeMin = 17f;
            offlineBody.fontSizeMax = 24f;
            offlineBody.overflowMode = TextOverflowModes.Ellipsis;

            RectTransform offlineGrid = CreateRect("OfflineWelcomeGrid", offlineCard);
            offlineGrid.anchorMin = new Vector2(0.5f, 0.5f);
            offlineGrid.anchorMax = new Vector2(0.5f, 0.5f);
            offlineGrid.anchoredPosition = new Vector2(0f, -46f);
            offlineGrid.sizeDelta = new Vector2(820f, 360f);
            GridLayoutGroup oGlg = offlineGrid.gameObject.AddComponent<GridLayoutGroup>();
            oGlg.cellSize = new Vector2(150f, 168f);
            oGlg.spacing = new Vector2(14f, 14f);
            oGlg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            oGlg.constraintCount = 5;
            oGlg.childAlignment = TextAnchor.MiddleCenter;

            MetaItemSlotUI offlineSlotTemplate = CreateItemSlotWidget("OfflineSlotTemplate", offlineGrid, new Vector2(150f, 168f), sprites);
            offlineSlotTemplate.gameObject.SetActive(false);

            Button offlineClaimBtn = CreateStyledButton("OfflineClaimButton", offlineCard, new Vector2(0f, -346f), new Vector2(480f, 92f), sprites.btnGold, AccentGold, "CLAIM EARNINGS!", 32f, out _);
            offlineCloseBtn.transform.SetAsLastSibling();

            // 7. Async Scene Loading Transition Overlay (P5-2)
            RectTransform loadingRoot = CreateRect("LoadingOverlayRoot", modalsLayer);
            StretchFull(loadingRoot);
            Image loadingBg = loadingRoot.gameObject.AddComponent<Image>();
            loadingBg.color = new Color(0.031f, 0.035f, 0.047f, 0.98f);
            loadingBg.raycastTarget = true;

            TMP_Text loadingStatus = CreateTMP("LoadingStatusText", loadingRoot, "DEPLOYING TO BATTLEFIELD...", 40f, FontStyles.Bold, TextHeading, TextAlignmentOptions.Center);
            loadingStatus.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            loadingStatus.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            loadingStatus.rectTransform.anchoredPosition = new Vector2(0f, 90f);
            loadingStatus.rectTransform.sizeDelta = new Vector2(-80f, 68f);
            AddShadow(loadingStatus.gameObject);

            RectTransform loadTrack = CreateRect("LoadingProgressTrack", loadingRoot);
            loadTrack.anchorMin = new Vector2(0.5f, 0.5f);
            loadTrack.anchorMax = new Vector2(0.5f, 0.5f);
            loadTrack.anchoredPosition = new Vector2(0f, 0f);
            loadTrack.sizeDelta = new Vector2(780f, 36f);
            Image loadTrackImg = loadTrack.gameObject.AddComponent<Image>();
            loadTrackImg.sprite = sprites.card;
            loadTrackImg.type = Image.Type.Sliced;
            loadTrackImg.color = CardInset;

            RectTransform loadFillRt = CreateRect("LoadingProgressFill", loadTrack);
            StretchFull(loadFillRt, 4f, 4f, 4f, 4f);
            Image loadFillImg = loadFillRt.gameObject.AddComponent<Image>();
            loadFillImg.sprite = sprites.uiBarFill != null ? sprites.uiBarFill : sprites.btnGreen;
            loadFillImg.type = Image.Type.Filled;
            loadFillImg.fillMethod = Image.FillMethod.Horizontal;
            loadFillImg.fillAmount = 0f;
            loadFillImg.color = BarFillFrost;

            TMP_Text loadingTip = CreateTMP("LoadingTipText", loadingRoot, "Tip: Pair Kunai + Scroll at Lv.5 to unlock Spirit Shuriken!", 26f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            loadingTip.textWrappingMode = TextWrappingModes.Normal;
            loadingTip.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            loadingTip.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            loadingTip.rectTransform.anchoredPosition = new Vector2(0f, -110f);
            loadingTip.rectTransform.sizeDelta = new Vector2(-100f, 110f);
            loadingTip.enableAutoSizing = true;
            loadingTip.fontSizeMin = 18f;
            loadingTip.fontSizeMax = 26f;

            nav.SetupOverlayReferences(
                toastRt.gameObject,
                toastGroup,
                toastMsg,
                rewardRoot.gameObject,
                rewardTitle,
                rewardBody,
                rewardGrid,
                rewardSlotTemplate,
                rewardConfirmBtn,
                adRoot.gameObject,
                adTitle,
                adCountdown,
                adFillImg,
                adCancelBtn,
                iapRoot.gameObject,
                iapTitle,
                iapPrice,
                iapDisclaimer,
                iapConfirmBtn,
                iapCancelBtn);

            nav.SetupExtraOverlays(
                gemConfirmRoot.gameObject,
                gemConfirmTitle,
                gemConfirmBody,
                gemConfirmOkBtn,
                gemConfirmCancelBtn,
                offlineRoot.gameObject,
                offlineTime,
                offlineBody,
                offlineGrid,
                offlineSlotTemplate,
                offlineClaimBtn,
                offlineCloseBtn,
                loadingRoot.gameObject,
                loadFillImg,
                loadingTip,
                loadingStatus);

            toastRt.gameObject.SetActive(false);
            rewardRoot.gameObject.SetActive(false);
            adRoot.gameObject.SetActive(false);
            iapRoot.gameObject.SetActive(false);
            gemConfirmRoot.gameObject.SetActive(false);
            offlineRoot.gameObject.SetActive(false);
            loadingRoot.gameObject.SetActive(false);
        }

        // =====================================================================
        // 3. NON-DESTRUCTIVE UPDATE TO MainGame.unity
        // =====================================================================

        private static void UpdateMainGameSceneNonDestructively(MetaSprites sprites)
        {
            if (!File.Exists(MainGameScenePath))
            {
                Debug.LogError("[MainMenuBootstrapBuilder] MainGame.unity not found at: " + MainGameScenePath);
                return;
            }

            Scene gameScene = EditorSceneManager.OpenScene(MainGameScenePath, OpenSceneMode.Single);

            PlayerController player = UnityEngine.Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
            WeaponManager weaponManager = UnityEngine.Object.FindFirstObjectByType<WeaponManager>(FindObjectsInactive.Include);
            WaveDirector waveDirector = UnityEngine.Object.FindFirstObjectByType<WaveDirector>(FindObjectsInactive.Include);
            FloatingJoystick joystick = UnityEngine.Object.FindFirstObjectByType<FloatingJoystick>(FindObjectsInactive.Include);
            EndScreenController endScreen = UnityEngine.Object.FindFirstObjectByType<EndScreenController>(FindObjectsInactive.Include);
            GameSessionController session = UnityEngine.Object.FindFirstObjectByType<GameSessionController>(FindObjectsInactive.Include);

            // 1. Ensure GameplayMetaBridge GameObject exists & is wired
            GameplayMetaBridge bridge = UnityEngine.Object.FindFirstObjectByType<GameplayMetaBridge>(FindObjectsInactive.Include);
            if (bridge == null)
            {
                GameObject bridgeGo = new GameObject("GameplayMetaBridge");
                bridge = bridgeGo.AddComponent<GameplayMetaBridge>();
            }
            bridge.SetupReferences(player, weaponManager, waveDirector, joystick, endScreen, session);
            GameObject petProjPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PetProjectilePrefabPath);
            bridge.SetupExpansionReferences(petProjPrefab);
            EditorUtility.SetDirty(bridge);

            // 2. Add QuitToMenuButton to PauseOverlayRoot/PauseCard (idempotent, preserves PauseDamageBreakdown layout)
            Sprite btnSprite = sprites.uiBarFill != null ? sprites.uiBarFill : sprites.btnPrimary;
            if (session != null)
            {
                Transform pauseCard = FindTransformByNameInScene(gameScene, "PauseCard");
                if (pauseCard != null)
                {
                    RectTransform pauseCardRt = pauseCard as RectTransform;
                    if (pauseCardRt != null)
                    {
                        pauseCardRt.sizeDelta = new Vector2(820f, 1060f);
                    }

                    Transform resumeTr = pauseCard.Find("ResumeButton");
                    if (resumeTr is RectTransform resumeRt)
                    {
                        resumeRt.anchoredPosition = new Vector2(0f, -108f);
                        resumeRt.sizeDelta = new Vector2(500f, 92f);
                    }

                    Transform restartTr = pauseCard.Find("RestartButton");
                    if (restartTr is RectTransform restartRt)
                    {
                        restartRt.anchoredPosition = new Vector2(0f, -220f);
                        restartRt.sizeDelta = new Vector2(500f, 92f);
                    }

                    Transform existingQuit = pauseCard.Find("QuitToMenuButton");
                    Button quitBtn;
                    if (existingQuit != null)
                    {
                        quitBtn = existingQuit.GetComponent<Button>();
                        RectTransform qRt = existingQuit as RectTransform;
                        if (qRt != null)
                        {
                            qRt.anchoredPosition = new Vector2(0f, -332f);
                            qRt.sizeDelta = new Vector2(500f, 92f);
                        }
                    }
                    else
                    {
                        quitBtn = CreateStyledButton(
                            "QuitToMenuButton",
                            pauseCardRt,
                            new Vector2(0f, -332f),
                            new Vector2(500f, 92f),
                            btnSprite,
                            AccentBlue,
                            "QUIT TO MENU",
                            34f,
                            out _);
                    }

                    AttachModernButtonFeedback(quitBtn.gameObject);
                    quitBtn.gameObject.SetActive(false);
                    session.SetupMetaReferences(quitBtn);
                    EditorUtility.SetDirty(session);
                }
            }

            // 3. Add LootSummaryText + ReturnToMenuButton to EndScreenRoot/EndCard (idempotent, preserves EndDamageBreakdown layout)
            if (endScreen != null)
            {
                Transform endCard = FindTransformByNameInScene(gameScene, "EndCard");
                if (endCard != null)
                {
                    RectTransform endCardRt = endCard as RectTransform;
                    if (endCardRt != null)
                    {
                        endCardRt.sizeDelta = new Vector2(880f, 1340f);
                    }

                    Transform existingLoot = endCard.Find("LootSummaryText");
                    TMP_Text lootText;
                    if (existingLoot != null)
                    {
                        lootText = existingLoot.GetComponent<TMP_Text>();
                    }
                    else
                    {
                        lootText = CreateTMP("LootSummaryText", endCardRt, "+450 Gold  +80 XP", 26f, FontStyles.Bold, TextPearl, TextAlignmentOptions.Center);
                        lootText.textWrappingMode = TextWrappingModes.Normal;
                        AddShadow(lootText.gameObject);
                    }
                    lootText.enableAutoSizing = true;
                    lootText.fontSizeMin = 17f;
                    lootText.fontSizeMax = 26f;
                    lootText.overflowMode = TextOverflowModes.Ellipsis;
                    RectTransform lootRt = lootText.rectTransform;
                    lootRt.anchorMin = new Vector2(0.5f, 0.5f);
                    lootRt.anchorMax = new Vector2(0.5f, 0.5f);
                    lootRt.anchoredPosition = new Vector2(0f, -196f);
                    lootRt.sizeDelta = new Vector2(760f, 94f);
                    lootText.gameObject.SetActive(false);

                    Transform endRestartTr = endCard.Find("EndRestartButton");
                    if (endRestartTr is RectTransform erRt)
                    {
                        erRt.anchoredPosition = new Vector2(0f, -334f);
                        erRt.sizeDelta = new Vector2(540f, 94f);
                    }

                    Transform existingReturn = endCard.Find("ReturnToMenuButton");
                    Button returnBtn;
                    if (existingReturn != null)
                    {
                        returnBtn = existingReturn.GetComponent<Button>();
                        RectTransform rRt = existingReturn as RectTransform;
                        if (rRt != null)
                        {
                            rRt.anchoredPosition = new Vector2(0f, -448f);
                            rRt.sizeDelta = new Vector2(540f, 94f);
                        }
                    }
                    else
                    {
                        returnBtn = CreateStyledButton(
                            "ReturnToMenuButton",
                            endCardRt,
                            new Vector2(0f, -448f),
                            new Vector2(540f, 94f),
                            btnSprite,
                            AccentGold,
                            "RETURN TO MENU",
                            34f,
                            out _);
                    }

                    AttachModernButtonFeedback(returnBtn.gameObject);
                    returnBtn.gameObject.SetActive(false);
                    endScreen.SetupMetaReferences(lootText, returnBtn);
                    EditorUtility.SetDirty(endScreen);
                }
            }

            EditorSceneManager.MarkSceneDirty(gameScene);
            EditorSceneManager.SaveScene(gameScene, MainGameScenePath);
        }

        private static Transform FindTransformByNameInScene(Scene scene, string targetName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform found = FindRecursive(roots[i].transform, targetName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        private static Transform FindRecursive(Transform current, string targetName)
        {
            if (current.name == targetName)
            {
                return current;
            }

            for (int i = 0; i < current.childCount; i++)
            {
                Transform found = FindRecursive(current.GetChild(i), targetName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        // =====================================================================
        // 4. BUILD SETTINGS
        // =====================================================================

        private static void RegisterBuildSettings()
        {
            EditorBuildSettings.scenes = new EditorBuildSettingsScene[]
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(MainGameScenePath, true)
            };
        }

        // =====================================================================
        // SHARED UI FACTORY HELPERS
        // =====================================================================

        private static MetaItemSlotUI CreateItemSlotWidget(string name, Transform parent, Vector2 size, MetaSprites sprites)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.sizeDelta = size;

            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = sprites.card;
            bg.type = Image.Type.Sliced;
            bg.color = CardSlate;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;

            // Rarity border frame (stretched)
            RectTransform frameRt = CreateRect("RarityFrame", rt);
            StretchFull(frameRt);
            Image frameImg = frameRt.gameObject.AddComponent<Image>();
            frameImg.sprite = sprites.frameCommon;
            frameImg.type = Image.Type.Sliced;
            frameImg.color = new Color(0.20f, 0.22f, 0.27f, 0.85f);
            frameImg.raycastTarget = false;

            // Selected highlight overlay
            RectTransform selRt = CreateRect("SelectedHighlight", rt);
            StretchFull(selRt, -4f, -4f, -4f, -4f);
            Image selImg = selRt.gameObject.AddComponent<Image>();
            selImg.sprite = sprites.frameEpic;
            selImg.type = Image.Type.Sliced;
            selImg.color = TextHeading;
            selImg.raycastTarget = false;
            selRt.gameObject.SetActive(false);

            // Item icon
            RectTransform iconRt = CreateRect("Icon", rt);
            iconRt.anchorMin = new Vector2(0.5f, 0.56f);
            iconRt.anchorMax = new Vector2(0.5f, 0.56f);
            float iconSide = Mathf.Min(size.x, size.y) * 0.56f;
            iconRt.sizeDelta = new Vector2(iconSide, iconSide);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            iconImg.enabled = false;

            // S-Grade Badge (top-right)
            RectTransform sRt = CreateRect("SGradeBadge", rt);
            sRt.anchorMin = new Vector2(1f, 1f);
            sRt.anchorMax = new Vector2(1f, 1f);
            sRt.pivot = new Vector2(1f, 1f);
            sRt.anchoredPosition = new Vector2(-6f, -6f);
            sRt.sizeDelta = new Vector2(40f, 40f);
            Image sImg = sRt.gameObject.AddComponent<Image>();
            sImg.sprite = sprites.iconSBadge;
            sImg.preserveAspect = true;
            sImg.raycastTarget = false;
            sRt.gameObject.SetActive(false);

            // Equipped badge (top-left)
            RectTransform eqRt = CreateRect("EquippedBadge", rt);
            eqRt.anchorMin = new Vector2(0f, 1f);
            eqRt.anchorMax = new Vector2(0f, 1f);
            eqRt.pivot = new Vector2(0f, 1f);
            eqRt.anchoredPosition = new Vector2(6f, -6f);
            eqRt.sizeDelta = new Vector2(46f, 28f);
            Image eqBg = eqRt.gameObject.AddComponent<Image>();
            eqBg.sprite = sprites.btnGreen;
            eqBg.type = Image.Type.Sliced;
            eqBg.color = AccentGreen;
            eqBg.raycastTarget = false;
            TMP_Text eqLbl = CreateTMP("Label", eqRt, "EQ", 16f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(eqLbl.rectTransform);
            eqRt.gameObject.SetActive(false);

            // Primary label (Level / Qty)
            TMP_Text primaryLbl = CreateTMP("PrimaryLabel", rt, "Empty", 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            primaryLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            primaryLbl.rectTransform.anchorMax = new Vector2(1f, 0f);
            primaryLbl.rectTransform.pivot = new Vector2(0.5f, 0f);
            primaryLbl.rectTransform.anchoredPosition = new Vector2(0f, 26f);
            primaryLbl.rectTransform.sizeDelta = new Vector2(-12f, 28f);
            AddShadow(primaryLbl.gameObject);

            // Subtitle label (Name / Slot)
            TMP_Text subLbl = CreateTMP("SubtitleLabel", rt, string.Empty, 17f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            subLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            subLbl.rectTransform.anchorMax = new Vector2(1f, 0f);
            subLbl.rectTransform.pivot = new Vector2(0.5f, 0f);
            subLbl.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            subLbl.rectTransform.sizeDelta = new Vector2(-12f, 24f);

            MetaItemSlotUI slot = rt.gameObject.AddComponent<MetaItemSlotUI>();
            slot.SetupReferences(frameImg, iconImg, sRt.gameObject, primaryLbl, eqRt.gameObject, btn, subLbl, selRt.gameObject);
            return slot;
        }

        private static MetaCardRowUI CreateHorizontalCardRow(string name, Transform parent, float height, MetaSprites sprites, Sprite defaultIcon)
        {
            RectTransform rt = CreateRect(name, parent);
            LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;

            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = sprites.card;
            bg.type = Image.Type.Sliced;
            bg.color = CardSlate;

            // Left Icon
            RectTransform iconRt = CreateRect("Icon", rt);
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(18f, 0f);
            iconRt.sizeDelta = new Vector2(72f, 72f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = defaultIcon;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            // Title, Subtitle, Detail (middle — P2-1 non-overlapping vertical bands + AutoSize + Ellipsis)
            TMP_Text title = CreateTMP("Title", rt, "Card Title", 25f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(106f, -46f);
            title.rectTransform.offsetMax = new Vector2(-240f, -10f);
            title.enableAutoSizing = true;
            title.fontSizeMin = 17f;
            title.fontSizeMax = 25f;
            title.overflowMode = TextOverflowModes.Ellipsis;

            TMP_Text subtitle = CreateTMP("Subtitle", rt, "Subtitle info", 20f, FontStyles.Normal, TextMuted, TextAlignmentOptions.MidlineLeft);
            subtitle.textWrappingMode = TextWrappingModes.Normal;
            subtitle.rectTransform.anchorMin = new Vector2(0f, 0f);
            subtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            subtitle.rectTransform.offsetMin = new Vector2(106f, 48f);
            subtitle.rectTransform.offsetMax = new Vector2(-240f, -48f);
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 14f;
            subtitle.fontSizeMax = 20f;
            subtitle.overflowMode = TextOverflowModes.Ellipsis;

            TMP_Text detail = CreateTMP("Detail", rt, "Details", 20f, FontStyles.Bold, TextPearl, TextAlignmentOptions.MidlineLeft);
            detail.rectTransform.anchorMin = new Vector2(0f, 0f);
            detail.rectTransform.anchorMax = new Vector2(1f, 0f);
            detail.rectTransform.offsetMin = new Vector2(106f, 14f);
            detail.rectTransform.offsetMax = new Vector2(-240f, 46f);
            detail.enableAutoSizing = true;
            detail.fontSizeMin = 14f;
            detail.fontSizeMax = 20f;
            detail.overflowMode = TextOverflowModes.Ellipsis;

            // Progress fill strip at bottom
            RectTransform progTrack = CreateRect("ProgressFill", rt);
            progTrack.anchorMin = new Vector2(0f, 0f);
            progTrack.anchorMax = new Vector2(1f, 0f);
            progTrack.offsetMin = new Vector2(106f, 6f);
            progTrack.offsetMax = new Vector2(-240f, 14f);
            Image progImg = progTrack.gameObject.AddComponent<Image>();
            progImg.sprite = sprites.uiBarFill != null ? sprites.uiBarFill : sprites.btnGreen;
            progImg.type = Image.Type.Filled;
            progImg.fillMethod = Image.FillMethod.Horizontal;
            progImg.fillAmount = 0f;
            progImg.color = BarFillFrost;
            progImg.raycastTarget = false;
            progTrack.gameObject.SetActive(false);

            // Badge (top-right above button)
            RectTransform badgeRt = CreateRect("Badge", rt);
            badgeRt.anchorMin = new Vector2(1f, 1f);
            badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-18f, -10f);
            badgeRt.sizeDelta = new Vector2(184f, 30f);
            Image badgeBg = badgeRt.gameObject.AddComponent<Image>();
            badgeBg.sprite = sprites.btnGold;
            badgeBg.type = Image.Type.Sliced;
            badgeBg.color = AccentGold;
            badgeBg.raycastTarget = false;
            badgeBg.raycastTarget = false;
            TMP_Text badgeLbl = CreateTMP("BadgeText", badgeRt, "2x FIRST", 16f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(badgeLbl.rectTransform);
            badgeRt.gameObject.SetActive(false);

            // Action Button (right)
            Button btn = CreateStyledButton("ActionButton", rt, Vector2.zero, new Vector2(204f, 68f), sprites.btnPrimary, AccentBlue, "CLAIM", 24f, out TMP_Text btnLbl);
            RectTransform btnRt = btn.GetComponent<RectTransform>();
            btnRt.anchorMin = new Vector2(1f, 0.5f);
            btnRt.anchorMax = new Vector2(1f, 0.5f);
            btnRt.pivot = new Vector2(1f, 0.5f);
            btnRt.anchoredPosition = new Vector2(-18f, -8f);

            MetaCardRowUI row = rt.gameObject.AddComponent<MetaCardRowUI>();
            row.SetupReferences(bg, iconImg, title, subtitle, detail, progImg, badgeRt.gameObject, badgeLbl, btn, btnLbl);
            return row;
        }

        private static RectTransform CreateVerticalScrollView(string name, RectTransform parent, float padding, float spacing)
        {
            RectTransform scrollRt = CreateRect(name, parent);
            StretchFull(scrollRt);

            ScrollRect scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 32f;

            RectTransform viewport = CreateRect("Viewport", scrollRt);
            StretchFull(viewport);
            Image viewportRay = viewport.gameObject.AddComponent<Image>();
            viewportRay.color = new Color(0f, 0f, 0f, 0f);
            viewportRay.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            RectTransform content = CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(padding);
            vlg.padding = new RectOffset(pad, pad, pad, pad + 16);
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.content = content;
            return content;
        }

        private static RectTransform CreateSimpleSectionHeader(string name, RectTransform parent, string titleText)
        {
            RectTransform rt = CreateRect(name, parent);
            LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 52f;
            TMP_Text lbl = CreateTMP("Label", rt, titleText, 30f, FontStyles.Bold, TextHeading, TextAlignmentOptions.MidlineLeft);
            StretchFull(lbl.rectTransform, 6f, 6f, 0f, 0f);
            return rt;
        }

        private static RectTransform CreateSectionHeader(
            string name,
            RectTransform parent,
            string titleText,
            Sprite btnSprite,
            string btnText,
            out Button rightBtn,
            out TMP_Text rightBtnLbl)
        {
            RectTransform rt = CreateRect(name, parent);
            LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 68f;

            TMP_Text lbl = CreateTMP("Label", rt, titleText, 30f, FontStyles.Bold, TextHeading, TextAlignmentOptions.MidlineLeft);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            lbl.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            lbl.rectTransform.offsetMin = new Vector2(6f, 0f);
            lbl.rectTransform.offsetMax = Vector2.zero;

            rightBtn = CreateStyledButton("HeaderActionButton", rt, Vector2.zero, new Vector2(280f, 58f), btnSprite, AccentGreen, btnText, 22f, out rightBtnLbl);
            RectTransform bRt = rightBtn.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(1f, 0.5f);
            bRt.anchorMax = new Vector2(1f, 0.5f);
            bRt.pivot = new Vector2(1f, 0.5f);
            bRt.anchoredPosition = Vector2.zero;
            return rt;
        }

        private static RectTransform CreateModalBackdrop(string name, RectTransform parent)
        {
            RectTransform rt = CreateRect(name, parent);
            StretchFull(rt);
            Image dimmer = rt.gameObject.AddComponent<Image>();
            dimmer.color = ModalScrim;
            dimmer.raycastTarget = true;
            return rt;
        }

        private static RectTransform CreateModalCard(string name, RectTransform backdrop, Vector2 size, Sprite panelSprite)
        {
            RectTransform card = CreateRect(name, backdrop);
            card.anchorMin = new Vector2(0.5f, 0.5f);
            card.anchorMax = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = size;

            Image bg = card.gameObject.AddComponent<Image>();
            bg.sprite = panelSprite;
            bg.type = Image.Type.Sliced;
            bg.color = PanelSlate;

            // Wire ModernModalAnimator + CanvasGroup on modal backdrop targeting inner card panel
            CanvasGroup cg = backdrop.GetComponent<CanvasGroup>();
            if (cg == null)
            {
                cg = backdrop.gameObject.AddComponent<CanvasGroup>();
            }
            ModernModalAnimator animator = backdrop.GetComponent<ModernModalAnimator>();
            if (animator == null)
            {
                animator = backdrop.gameObject.AddComponent<ModernModalAnimator>();
            }
            animator.SetupTarget(card, cg);

            return card;
        }

        private static void AttachModernButtonFeedback(GameObject buttonGo)
        {
            if (buttonGo == null)
            {
                return;
            }

            if (buttonGo.GetComponent<ModernButtonFeedback>() == null)
            {
                buttonGo.AddComponent<ModernButtonFeedback>();
            }
        }

        private static void AttachModernButtonFeedbackToAll(GameObject canvasRoot)
        {
            if (canvasRoot == null)
            {
                return;
            }

            Button[] buttons = canvasRoot.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                AttachModernButtonFeedback(buttons[i].gameObject);
            }
        }

        private static Button CreateCloseXButton(RectTransform card, Sprite redSprite)
        {
            Button btn = CreateStyledButton("CloseButton", card, Vector2.zero, new Vector2(84f, 84f), redSprite, AccentRed, "X", 38f, out _);
            RectTransform rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-14f, -14f);
            return btn;
        }

        private static Slider CreateLabeledSlider(string name, RectTransform card, float yOffset, string labelText, MetaSprites sprites, out TMP_Text valueLbl)
        {
            RectTransform row = CreateRect(name, card);
            row.anchorMin = new Vector2(0.5f, 1f);
            row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, yOffset);
            row.sizeDelta = new Vector2(820f, 84f);

            TMP_Text lbl = CreateTMP("Label", row, labelText, 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0.52f);
            lbl.rectTransform.anchorMax = new Vector2(0.7f, 1f);
            lbl.rectTransform.offsetMin = Vector2.zero;
            lbl.rectTransform.offsetMax = Vector2.zero;

            valueLbl = CreateTMP("Value", row, "70%", 26f, FontStyles.Bold, TextPearl, TextAlignmentOptions.MidlineRight);
            valueLbl.rectTransform.anchorMin = new Vector2(0.7f, 0.52f);
            valueLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            valueLbl.rectTransform.offsetMin = Vector2.zero;
            valueLbl.rectTransform.offsetMax = Vector2.zero;

            RectTransform sliderRt = CreateRect("Slider", row);
            sliderRt.anchorMin = new Vector2(0f, 0f);
            sliderRt.anchorMax = new Vector2(1f, 0.48f);
            sliderRt.offsetMin = new Vector2(0f, 6f);
            sliderRt.offsetMax = new Vector2(0f, -6f);

            Slider slider = sliderRt.gameObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.7f;

            RectTransform bgRt = CreateRect("Background", sliderRt);
            StretchFull(bgRt, 0f, 0f, 6f, 6f);
            Image bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.color = CardInset;

            RectTransform fillArea = CreateRect("Fill Area", sliderRt);
            StretchFull(fillArea, 0f, 0f, 6f, 6f);
            RectTransform fillRt = CreateRect("Fill", fillArea);
            StretchFull(fillRt);
            Image fillImg = fillRt.gameObject.AddComponent<Image>();
            fillImg.color = BarFillFrost;

            RectTransform handleArea = CreateRect("Handle Slide Area", sliderRt);
            StretchFull(handleArea, 14f, 14f, 0f, 0f);
            RectTransform handleRt = CreateRect("Handle", handleArea);
            handleRt.sizeDelta = new Vector2(36f, 36f);
            Image handleImg = handleRt.gameObject.AddComponent<Image>();
            handleImg.sprite = sprites.btnGold;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = TextHeading;

            slider.fillRect = fillRt;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;
            return slider;
        }

        private static Toggle CreateLabeledToggle(string name, RectTransform card, float yOffset, string labelText, bool defaultOn, MetaSprites sprites, out TMP_Text stateLbl)
        {
            RectTransform row = CreateRect(name, card);
            row.anchorMin = new Vector2(0.5f, 1f);
            row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, yOffset);
            row.sizeDelta = new Vector2(820f, 70f);

            Image rowBg = row.gameObject.AddComponent<Image>();
            rowBg.sprite = sprites.card;
            rowBg.type = Image.Type.Sliced;
            rowBg.color = CardInset;

            TMP_Text lbl = CreateTMP("Label", row, labelText, 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            lbl.rectTransform.anchorMax = new Vector2(0.76f, 1f);
            lbl.rectTransform.offsetMin = new Vector2(24f, 0f);
            lbl.rectTransform.offsetMax = Vector2.zero;

            RectTransform boxRt = CreateRect("CheckBox", row);
            boxRt.anchorMin = new Vector2(1f, 0.5f);
            boxRt.anchorMax = new Vector2(1f, 0.5f);
            boxRt.pivot = new Vector2(1f, 0.5f);
            boxRt.anchoredPosition = new Vector2(-18f, 0f);
            boxRt.sizeDelta = new Vector2(108f, 48f);
            Image boxImg = boxRt.gameObject.AddComponent<Image>();
            boxImg.sprite = sprites.card;
            boxImg.type = Image.Type.Sliced;
            boxImg.color = defaultOn ? AccentGreen : new Color(0.14f, 0.15f, 0.19f, 1f);

            RectTransform checkRt = CreateRect("Checkmark", boxRt);
            StretchFull(checkRt, 4f, 4f, 4f, 4f);
            Image checkImg = checkRt.gameObject.AddComponent<Image>();
            checkImg.sprite = sprites.btnGreen;
            checkImg.type = Image.Type.Sliced;
            checkImg.color = AccentGold;
            checkImg.raycastTarget = false;

            stateLbl = CreateTMP("ToggleStateLabel", boxRt, defaultOn ? "ON" : "OFF", 22f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(stateLbl.rectTransform);
            AddShadow(stateLbl.gameObject);

            Toggle toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = boxImg;
            toggle.graphic = checkImg;
            toggle.isOn = defaultOn;
            return toggle;
        }

        private static TMP_InputField CreateTMPInputField(string name, RectTransform parent, Vector2 anchoredPos, Vector2 size, string placeholderText, Sprite bgSprite)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = bgSprite;
            bg.type = Image.Type.Sliced;
            bg.color = PanelSlate;

            TMP_InputField input = rt.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = bg;

            RectTransform textArea = CreateRect("Text Area", rt);
            StretchFull(textArea, 16f, 16f, 8f, 8f);
            textArea.gameObject.AddComponent<RectMask2D>();

            TMP_Text placeholder = CreateTMP("Placeholder", textArea, placeholderText, 24f, FontStyles.Italic, new Color(0.56f, 0.59f, 0.65f, 0.78f), TextAlignmentOptions.MidlineLeft);
            StretchFull(placeholder.rectTransform);

            TMP_Text textComp = CreateTMP("Text", textArea, string.Empty, 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            StretchFull(textComp.rectTransform);

            input.textViewport = textArea;
            input.textComponent = textComp;
            input.placeholder = placeholder;
            return input;
        }

        private static GameObject CreateRedDot(RectTransform parent, Sprite dotSprite, Vector2 anchoredPos)
        {
            RectTransform dotRt = CreateRect("RedDot", parent);
            dotRt.anchorMin = new Vector2(1f, 1f);
            dotRt.anchorMax = new Vector2(1f, 1f);
            dotRt.pivot = new Vector2(1f, 1f);
            dotRt.anchoredPosition = anchoredPos;
            dotRt.sizeDelta = new Vector2(28f, 28f);

            Image img = dotRt.gameObject.AddComponent<Image>();
            img.sprite = dotSprite;
            img.color = dotSprite != null ? Color.white : AccentRed;
            img.preserveAspect = true;
            img.raycastTarget = false;
            dotRt.gameObject.SetActive(false);
            return dotRt.gameObject;
        }

        private static Button CreateFlexButton(
            string name,
            RectTransform parent,
            Sprite bgSprite,
            Color bgColor,
            string text,
            float fontSize,
            out TMP_Text label)
        {
            RectTransform rt = CreateRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = bgSprite;
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            label = CreateTMP("Label", rt, text, fontSize, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(label.rectTransform, 8f, 8f, 4f, 4f);
            AddShadow(label.gameObject);
            return btn;
        }

        private static Button CreateStyledButton(
            string name,
            RectTransform parent,
            Vector2 anchoredPos,
            Vector2 size,
            Sprite bgSprite,
            Color bgColor,
            string text,
            float fontSize,
            out TMP_Text label)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = bgSprite;
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            label = CreateTMP("Label", rt, text, fontSize, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(label.rectTransform, 10f, 10f, 4f, 4f);
            AddShadow(label.gameObject);
            return btn;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static void StretchFull(RectTransform rt, float left = 0f, float right = 0f, float bottom = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static TMP_Text CreateTMP(
            string name,
            Transform parent,
            string text,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            RectTransform rt = CreateRect(name, parent);
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null)
            {
                tmp.font = TMP_Settings.defaultFontAsset;
            }
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void AddShadow(GameObject go)
        {
            Shadow shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.80f);
            shadow.effectDistance = new Vector2(2f, -2f);
        }
    }
}
