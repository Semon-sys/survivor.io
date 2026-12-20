using System;
using System.IO;
using System.Reflection;
using SurvivorIO.Core;
using SurvivorIO.Enemies;
using SurvivorIO.Juice;
using SurvivorIO.Player;
using SurvivorIO.Pooling;
using SurvivorIO.UI;
using SurvivorIO.Weapons;
using SurvivorIO.World;
using TMPro;
using Unity.Cinemachine;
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
    /// Programmatic scene, prefab, and ScriptableObject bootstrap builder for Survivor.io (Unity 6.7 / 2D URP).
    /// Idempotent: safe to re-run at any time to rebuild/refresh all prefabs, SOs, and MainGame.unity.
    /// </summary>
    public static class SceneBootstrapBuilder
    {
        private const string GameplayArtDir = "Assets/_Project/Art/Gameplay";
        private const string UIArtDir = "Assets/_Project/Art/UI";

        private const string PrefabsRoot = "Assets/_Project/Prefabs";
        private const string ProjectilesDir = PrefabsRoot + "/Projectiles";
        private const string PickupsDir = PrefabsRoot + "/Pickups";
        private const string VfxDir = PrefabsRoot + "/VFX";
        private const string WorldDir = PrefabsRoot + "/World";
        private const string EnemiesPrefabDir = PrefabsRoot + "/Enemies";

        private const string SoRoot = "Assets/_Project/ScriptableObjects";
        private const string WeaponsSoDir = SoRoot + "/Weapons";
        private const string PassivesSoDir = SoRoot + "/Passives";
        private const string EnemiesSoDir = SoRoot + "/Enemies";
        private const string WavesSoDir = SoRoot + "/Waves";

        private const string ScenesDir = "Assets/_Project/Scenes";
        public const string MainScenePath = ScenesDir + "/MainGame.unity";

        // Cohesive Midnight-Glass & Warm-Gold UI Palette (matches MainMenuBootstrapBuilder)
        private static readonly Color PanelSlate = new Color(0.078f, 0.114f, 0.192f, 0.99f);  // #141D31 (opaque modal card)
        private static readonly Color CardSlate = new Color(0.106f, 0.149f, 0.251f, 0.98f);   // #1B2640
        private static readonly Color CardInset = new Color(0.059f, 0.090f, 0.165f, 0.97f);   // #0F172A
        private static readonly Color ModalScrim = new Color(0.020f, 0.031f, 0.071f, 0.86f);  // rgba(5,8,18,0.86)
        private static readonly Color AccentGold = new Color(0.961f, 0.725f, 0.259f, 1f);     // #F5B942
        private static readonly Color AccentGreen = new Color(0.133f, 0.773f, 0.369f, 1f);    // #22C55E
        private static readonly Color AccentCyan = new Color(0.220f, 0.741f, 0.973f, 1f);     // #38BDF8
        private static readonly Color AccentIndigo = new Color(0.388f, 0.400f, 0.945f, 1f);   // #6366F1
        private static readonly Color AccentRed = new Color(0.937f, 0.267f, 0.267f, 1f);      // #EF4444
        private static readonly Color TextPrimary = new Color(0.945f, 0.961f, 0.976f, 1f);    // #F1F5F9
        private static readonly Color TextMuted = new Color(0.580f, 0.639f, 0.722f, 1f);      // #94A3B8

        private sealed class BuiltPrefabs
        {
            public GameObject kunaiProjectile;
            public GameObject guardianBlade;
            public GameObject lightningStrikeVfx;
            public GameObject soccerBallProjectile;
            public GameObject brickProjectile;
            public GameObject boomerangProjectile;
            public GameObject fireZoneEffect;
            public GameObject petProjectile;
            public GameObject enemyProjectile;
            public GameObject enemyHazardZone;

            public GameObject xpGemSmall;
            public GameObject xpGemMedium;
            public GameObject xpGemLarge;

            public GameObject pickupMeat;
            public GameObject pickupMagnet;
            public GameObject pickupBomb;
            public GameObject pickupLuckyChest;
            public GameObject pickupOverdrive;
            public GameObject pickupShield;
            public GameObject pickupGoldPouch;

            public GameObject supplyCrate;
            public GameObject pooledBurstParticle;
            public GameObject floatingDamageNumber;
            public GameObject groundChunk;

            public GameObject enemyZombie;
            public GameObject enemyRunner;
            public GameObject enemyBrute;
            public GameObject enemyMiniElite;
            public GameObject enemyBoss;
            public GameObject enemyBossGoblin;
            public GameObject enemyBossElf;
            public GameObject enemyFly;
            public GameObject enemyGoblin;
            public GameObject enemyGoblinSlinger;
            public GameObject enemyOrcWarrior;
            public GameObject enemyOrcTank;
            public GameObject enemyOrcWarlord;
            public GameObject enemyElfArcher;
            public GameObject enemyElfMage;
            public GameObject enemyPoisonFlower;

            public GameObject player;
        }

        private sealed class BuiltScriptableObjects
        {
            public WeaponDataSO kunai;
            public WeaponDataSO forcefield;
            public WeaponDataSO guardian;
            public WeaponDataSO lightning;
            public WeaponDataSO soccerBall;
            public WeaponDataSO brick;
            public WeaponDataSO boomerang;
            public WeaponDataSO molotov;

            public PassiveDataSO scroll;
            public PassiveDataSO energyDrink;
            public PassiveDataSO exoBracer;
            public PassiveDataSO energyCube;
            public PassiveDataSO sportsShoes;
            public PassiveDataSO fitnessGuide;
            public PassiveDataSO hiPowerMagnet;
            public PassiveDataSO heFuel;

            public EnemyDataSO zombie;
            public EnemyDataSO runner;
            public EnemyDataSO brute;
            public EnemyDataSO miniElite;
            public EnemyDataSO boss;
            public EnemyDataSO bossGoblin;
            public EnemyDataSO bossElf;
            public EnemyDataSO fly;
            public EnemyDataSO goblinRaider;
            public EnemyDataSO goblinSlinger;
            public EnemyDataSO orcWarrior;
            public EnemyDataSO orcTank;
            public EnemyDataSO orcWarlord;
            public EnemyDataSO elfArcher;
            public EnemyDataSO elfMage;
            public EnemyDataSO poisonFlower;

            public WaveConfigSO waveConfig;
        }

        public static string BuildAll()
        {
            EnsureAllDirectories();

            BuiltPrefabs prefabs = BuildAllPrefabs();
            BuiltScriptableObjects sos = BuildAllScriptableObjects(prefabs);

            // Re-wire WeaponManager on Player.prefab now that all WeaponDataSO & PassiveDataSO assets exist.
            WirePlayerPrefabLoadout(prefabs.player, sos);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            BuildMainGameScene(prefabs, sos);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string summary =
                "SceneBootstrapBuilder.BuildAll() complete: 41 prefabs, 33 ScriptableObjects (8 weapons, 8 passives, 16 enemies incl. 3 distinct bosses, 1 wave config), and MainGame.unity built.";
            Debug.Log("[SceneBootstrapBuilder] " + summary);
            return summary;
        }

        private static void EnsureAllDirectories()
        {
            EnsureFolder(ProjectilesDir);
            EnsureFolder(PickupsDir);
            EnsureFolder(VfxDir);
            EnsureFolder(WorldDir);
            EnsureFolder(EnemiesPrefabDir);
            EnsureFolder(WeaponsSoDir);
            EnsureFolder(PassivesSoDir);
            EnsureFolder(EnemiesSoDir);
            EnsureFolder(WavesSoDir);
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

        private static Sprite LoadGameplaySprite(string name)
        {
            string path = GameplayArtDir + "/" + name + ".png";
            Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null)
            {
                Debug.LogError("[SceneBootstrapBuilder] Missing gameplay sprite at: " + path);
            }
            return s;
        }

        private static Sprite LoadUISprite(string name)
        {
            string path = UIArtDir + "/" + name + ".png";
            Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null)
            {
                Debug.LogError("[SceneBootstrapBuilder] Missing UI sprite at: " + path);
            }
            return s;
        }

        private static GameObject SaveTempAsPrefab(GameObject tempRoot, string prefabPath)
        {
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(tempRoot, prefabPath);
            UnityEngine.Object.DestroyImmediate(tempRoot);
            if (saved == null)
            {
                Debug.LogError("[SceneBootstrapBuilder] Failed to save prefab: " + prefabPath);
            }
            else
            {
                EditorUtility.SetDirty(saved);
            }
            return saved;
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
        // A. PREFABS
        // =====================================================================

        private static BuiltPrefabs BuildAllPrefabs()
        {
            var p = new BuiltPrefabs();

            // Projectiles
            p.kunaiProjectile = BuildKunaiProjectilePrefab();
            p.guardianBlade = BuildGuardianBladePrefab();
            p.lightningStrikeVfx = BuildLightningStrikeVfxPrefab();
            p.soccerBallProjectile = BuildSoccerBallProjectilePrefab();
            p.brickProjectile = BuildBrickProjectilePrefab();
            p.boomerangProjectile = BuildBoomerangProjectilePrefab();
            p.fireZoneEffect = BuildFireZoneEffectPrefab();
            p.petProjectile = BuildPetProjectilePrefab();
            p.enemyProjectile = BuildEnemyProjectilePrefab();
            p.enemyHazardZone = BuildEnemyHazardZonePrefab();

            // XP Gems
            p.xpGemSmall = BuildXPGemPrefab("XPGem_Small", LoadGameplaySprite("spr_gem_small"), 0.45f);
            p.xpGemMedium = BuildXPGemPrefab("XPGem_Medium", LoadGameplaySprite("spr_gem_medium"), 0.56f);
            p.xpGemLarge = BuildXPGemPrefab("XPGem_Large", LoadGameplaySprite("spr_gem_large"), 0.70f);

            // Pickups
            p.pickupMeat = BuildPickupPrefab("Pickup_Meat", LoadGameplaySprite("spr_pickup_meat"), PickupKind.HealMeat);
            p.pickupMagnet = BuildPickupPrefab("Pickup_Magnet", LoadGameplaySprite("spr_pickup_magnet"), PickupKind.ScreenMagnet);
            p.pickupBomb = BuildPickupPrefab("Pickup_Bomb", LoadGameplaySprite("spr_pickup_bomb"), PickupKind.ScreenBomb);
            p.pickupLuckyChest = BuildPickupPrefab("Pickup_LuckyChest", LoadGameplaySprite("spr_pickup_luckychest"), PickupKind.LuckyChest);
            p.pickupOverdrive = BuildPickupPrefab("Pickup_Overdrive", LoadGameplaySprite("spr_pickup_overdrive"), PickupKind.OverdrivePill);
            p.pickupShield = BuildPickupPrefab("Pickup_Shield", LoadGameplaySprite("spr_pickup_shield"), PickupKind.EnergyShield);
            p.pickupGoldPouch = BuildPickupPrefab("Pickup_GoldPouch", LoadGameplaySprite("spr_pickup_goldpouch"), PickupKind.GoldPouch);

            // VFX & World
            p.supplyCrate = BuildSupplyCratePrefab();
            p.pooledBurstParticle = BuildPooledBurstParticlePrefab();
            p.floatingDamageNumber = BuildFloatingDamageNumberPrefab();
            p.groundChunk = BuildGroundChunkPrefab();

            // Enemies (14 distinct races & classes)
            p.enemyZombie = BuildEnemyPrefab("Enemy_SwarmZombie", LoadGameplaySprite("spr_enemy_zombie"), Color.white, 0.85f, 0.42f, 10);
            p.enemyRunner = BuildEnemyPrefab("Enemy_FastRunner", LoadGameplaySprite("spr_enemy_runner"), Color.white, 0.80f, 0.38f, 10);
            p.enemyBrute = BuildEnemyPrefab("Enemy_TankBrute", LoadGameplaySprite("spr_enemy_brute"), Color.white, 1.35f, 0.60f, 10);
            p.enemyMiniElite = BuildEnemyPrefab("Enemy_MiniElite", LoadGameplaySprite("spr_enemy_brute"), new Color(1f, 0.72f, 0.24f, 1f), 1.55f, 0.68f, 11);
            p.enemyBoss = BuildEnemyPrefab("Enemy_Boss", LoadGameplaySprite("spr_enemy_boss"), Color.white, 2.10f, 1.05f, 12);
            p.enemyBossGoblin = BuildEnemyPrefab("Enemy_Boss_GoblinSiegeChief", LoadGameplaySprite("spr_enemy_orc_warlord"), new Color(1f, 0.72f, 0.35f, 1f), 2.15f, 0.96f, 12);
            p.enemyBossElf = BuildEnemyPrefab("Enemy_Boss_VoidElfArchmage", LoadGameplaySprite("spr_enemy_elf_mage"), new Color(0.78f, 0.52f, 1f, 1f), 2.05f, 0.90f, 12);
            p.enemyFly = BuildEnemyPrefab("Enemy_SwarmFly", LoadGameplaySprite("spr_enemy_fly"), Color.white, 0.72f, 0.34f, 10);
            p.enemyGoblin = BuildEnemyPrefab("Enemy_GoblinRaider", LoadGameplaySprite("spr_enemy_goblin"), Color.white, 0.84f, 0.40f, 10);
            p.enemyGoblinSlinger = BuildEnemyPrefab("Enemy_GoblinSlinger", LoadGameplaySprite("spr_enemy_goblin_slinger"), Color.white, 0.84f, 0.40f, 10);
            p.enemyOrcWarrior = BuildEnemyPrefab("Enemy_OrcWarrior", LoadGameplaySprite("spr_enemy_orc_warrior"), Color.white, 1.05f, 0.48f, 10);
            p.enemyOrcTank = BuildEnemyPrefab("Enemy_OrcTank", LoadGameplaySprite("spr_enemy_orc_tank"), Color.white, 1.34f, 0.62f, 10);
            p.enemyOrcWarlord = BuildEnemyPrefab("Enemy_OrcWarlord", LoadGameplaySprite("spr_enemy_orc_warlord"), Color.white, 1.68f, 0.76f, 11);
            p.enemyElfArcher = BuildEnemyPrefab("Enemy_ElfArcher", LoadGameplaySprite("spr_enemy_elf_archer"), Color.white, 0.92f, 0.42f, 10);
            p.enemyElfMage = BuildEnemyPrefab("Enemy_ElfMage", LoadGameplaySprite("spr_enemy_elf_mage"), Color.white, 0.96f, 0.44f, 10);
            p.enemyPoisonFlower = BuildEnemyPrefab("Enemy_PoisonFlower", LoadGameplaySprite("spr_enemy_poison_flower"), Color.white, 1.04f, 0.50f, 10);

            // Player
            p.player = BuildPlayerPrefab();

            return p;
        }

        private static GameObject BuildKunaiProjectilePrefab()
        {
            GameObject go = new GameObject("KunaiProjectile");
            go.layer = GameLayers.PlayerProjectile;
            go.transform.localScale = new Vector3(0.68f, 0.68f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_proj_kunai");
            sr.sortingOrder = 15;

            KunaiProjectile proj = go.AddComponent<KunaiProjectile>();
            proj.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/KunaiProjectile.prefab");
        }

        private static GameObject BuildGuardianBladePrefab()
        {
            GameObject go = new GameObject("GuardianBlade");
            go.layer = GameLayers.PlayerProjectile;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_proj_guardian");
            sr.sortingOrder = 16;

            GuardianBlade blade = go.AddComponent<GuardianBlade>();
            blade.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/GuardianBlade.prefab");
        }

        private static GameObject BuildLightningStrikeVfxPrefab()
        {
            GameObject go = new GameObject("LightningStrikeVFX");

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_vfx_lightning");
            sr.sortingOrder = 25;

            LightningStrikeVFX vfx = go.AddComponent<LightningStrikeVFX>();
            vfx.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/LightningStrikeVFX.prefab");
        }

        private static GameObject BuildSoccerBallProjectilePrefab()
        {
            GameObject go = new GameObject("SoccerBallProjectile");
            go.layer = GameLayers.PlayerProjectile;
            go.transform.localScale = new Vector3(0.72f, 0.72f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_proj_soccer");
            sr.sortingOrder = 16;

            SoccerBallProjectile proj = go.AddComponent<SoccerBallProjectile>();
            proj.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/SoccerBallProjectile.prefab");
        }

        private static GameObject BuildBrickProjectilePrefab()
        {
            GameObject go = new GameObject("BrickProjectile");
            go.layer = GameLayers.PlayerProjectile;
            go.transform.localScale = new Vector3(0.76f, 0.76f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_proj_brick");
            sr.sortingOrder = 16;

            BrickProjectile proj = go.AddComponent<BrickProjectile>();
            proj.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/BrickProjectile.prefab");
        }

        private static GameObject BuildBoomerangProjectilePrefab()
        {
            GameObject go = new GameObject("BoomerangProjectile");
            go.layer = GameLayers.PlayerProjectile;
            go.transform.localScale = new Vector3(0.78f, 0.78f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_proj_boomerang");
            sr.sortingOrder = 16;

            BoomerangProjectile proj = go.AddComponent<BoomerangProjectile>();
            proj.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/BoomerangProjectile.prefab");
        }

        private static GameObject BuildFireZoneEffectPrefab()
        {
            GameObject go = new GameObject("FireZoneEffect");

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_vfx_firepuddle");
            sr.sortingOrder = -1;

            FireZoneEffect effect = go.AddComponent<FireZoneEffect>();
            effect.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/FireZoneEffect.prefab");
        }

        private static GameObject BuildPetProjectilePrefab()
        {
            GameObject go = new GameObject("PetProjectile");
            go.layer = GameLayers.PlayerProjectile;
            go.transform.localScale = new Vector3(0.72f, 0.72f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_petproj_feather");
            sr.sortingOrder = 18;

            PetProjectile proj = go.AddComponent<PetProjectile>();
            proj.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/PetProjectile.prefab");
        }

        private static GameObject BuildEnemyProjectilePrefab()
        {
            GameObject go = new GameObject("EnemyProjectile");
            go.layer = GameLayers.Enemy;
            go.transform.localScale = new Vector3(0.68f, 0.68f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_eproj_bolt");
            sr.sortingOrder = 18;

            EnemyProjectile proj = go.AddComponent<EnemyProjectile>();
            proj.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/EnemyProjectile.prefab");
        }

        private static GameObject BuildEnemyHazardZonePrefab()
        {
            GameObject go = new GameObject("EnemyHazardZone");
            go.layer = GameLayers.Enemy;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_eproj_poison_puddle");
            sr.color = new Color(0.45f, 1f, 0.35f, 0.75f);
            sr.sortingOrder = -1;

            EnemyHazardZone hazard = go.AddComponent<EnemyHazardZone>();
            hazard.SetupReferences(sr);

            return SaveTempAsPrefab(go, ProjectilesDir + "/EnemyHazardZone.prefab");
        }

        private static GameObject BuildSupplyCratePrefab()
        {
            GameObject go = new GameObject("SupplyCrate");
            go.layer = GameLayers.Enemy;
            go.transform.localScale = new Vector3(0.92f, 0.92f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_supply_crate");
            sr.sortingOrder = 7;

            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.55f;

            SupplyCrate crate = go.AddComponent<SupplyCrate>();
            crate.SetupReferences(sr, col);

            return SaveTempAsPrefab(go, WorldDir + "/SupplyCrate.prefab");
        }

        private static GameObject BuildPooledBurstParticlePrefab()
        {
            GameObject go = new GameObject("PooledBurstParticle");

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_vfx_spark");
            sr.sortingOrder = 30;

            PooledBurstParticle particle = go.AddComponent<PooledBurstParticle>();
            particle.SetupReferences(sr);

            return SaveTempAsPrefab(go, VfxDir + "/PooledBurstParticle.prefab");
        }

        private static GameObject BuildXPGemPrefab(string prefabName, Sprite sprite, float scale)
        {
            GameObject go = new GameObject(prefabName);
            go.layer = GameLayers.Pickup;
            go.transform.localScale = new Vector3(scale, scale, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 4;

            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.35f;

            XPGem gem = go.AddComponent<XPGem>();
            gem.SetupReferences(sr, col);

            return SaveTempAsPrefab(go, PickupsDir + "/" + prefabName + ".prefab");
        }

        private static GameObject BuildPickupPrefab(string prefabName, Sprite sprite, PickupKind kind)
        {
            GameObject go = new GameObject(prefabName);
            go.layer = GameLayers.Pickup;
            go.transform.localScale = new Vector3(0.75f, 0.75f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 5;

            PickupItem item = go.AddComponent<PickupItem>();
            item.SetupReferences(sr, kind);

            return SaveTempAsPrefab(go, PickupsDir + "/" + prefabName + ".prefab");
        }

        private static GameObject BuildFloatingDamageNumberPrefab()
        {
            GameObject go = new GameObject("FloatingDamageNumber");

            TextMeshPro tmp = go.AddComponent<TextMeshPro>();
            if (TMP_Settings.defaultFontAsset != null)
            {
                tmp.font = TMP_Settings.defaultFontAsset;
            }
            tmp.text = "99";
            tmp.fontSize = 5.2f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.color = Color.white;
            tmp.sortingOrder = 50;

            RectTransform rt = tmp.rectTransform;
            rt.sizeDelta = new Vector2(4f, 1.5f);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sortingOrder = 50;
            }

            FloatingDamageNumber fdn = go.AddComponent<FloatingDamageNumber>();
            fdn.SetupReferences(tmp);

            return SaveTempAsPrefab(go, VfxDir + "/FloatingDamageNumber.prefab");
        }

        private static GameObject BuildGroundChunkPrefab()
        {
            GameObject go = new GameObject("GroundChunk");

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_ground_chunk");
            sr.sortingOrder = -100;

            return SaveTempAsPrefab(go, WorldDir + "/GroundChunk.prefab");
        }

        private static GameObject BuildEnemyPrefab(
            string prefabName,
            Sprite sprite,
            Color tint,
            float scale,
            float colliderRadius,
            int sortingOrder)
        {
            GameObject go = new GameObject(prefabName);
            go.layer = GameLayers.Enemy;
            go.transform.localScale = new Vector3(scale, scale, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingOrder = sortingOrder;

            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.useFullKinematicContacts = false;

            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = colliderRadius;

            EnemyController controller = go.AddComponent<EnemyController>();
            controller.SetupReferences(sr, col, rb);

            return SaveTempAsPrefab(go, EnemiesPrefabDir + "/" + prefabName + ".prefab");
        }

        private static GameObject BuildPlayerPrefab()
        {
            GameObject root = new GameObject("Player");
            root.layer = GameLayers.Player;

            SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_player");
            sr.sortingOrder = 20;

            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            CircleCollider2D col = root.AddComponent<CircleCollider2D>();
            col.isTrigger = false;
            col.radius = 0.42f;

            // Directional indicator pivot rotated by PlayerController, with +X child sprite at radius 0.85
            GameObject dirPivot = new GameObject("DirectionalArrow");
            dirPivot.transform.SetParent(root.transform, false);
            dirPivot.transform.localPosition = Vector3.zero;

            GameObject dirVisual = new GameObject("ArrowSprite");
            dirVisual.transform.SetParent(dirPivot.transform, false);
            dirVisual.transform.localPosition = new Vector3(0.85f, 0f, 0f);
            dirVisual.transform.localScale = new Vector3(0.55f, 0.55f, 1f);

            SpriteRenderer arrowSr = dirVisual.AddComponent<SpriteRenderer>();
            arrowSr.sprite = LoadGameplaySprite("spr_player_dir_arrow");
            arrowSr.sortingOrder = 19;

            // World mini HP bar below player feet (left-aligned shrinking fill)
            GameObject hpBarRoot = new GameObject("WorldHPBar");
            hpBarRoot.transform.SetParent(root.transform, false);
            hpBarRoot.transform.localPosition = new Vector3(0f, -0.78f, 0f);

            GameObject hpBg = new GameObject("BarBG");
            hpBg.transform.SetParent(hpBarRoot.transform, false);
            hpBg.transform.localPosition = Vector3.zero;
            hpBg.transform.localScale = new Vector3(1.68f, 0.26f, 1f);
            SpriteRenderer hpBgSr = hpBg.AddComponent<SpriteRenderer>();
            hpBgSr.sprite = LoadUISprite("ui_bar_bg");
            hpBgSr.color = new Color(0.06f, 0.08f, 0.12f, 0.90f);
            hpBgSr.sortingOrder = 21;

            GameObject hpFillPivot = new GameObject("HPFillPivot");
            hpFillPivot.transform.SetParent(hpBarRoot.transform, false);
            hpFillPivot.transform.localPosition = new Vector3(-0.50f, 0f, 0f);
            hpFillPivot.transform.localScale = Vector3.one;

            GameObject hpFillVisual = new GameObject("BarFill");
            hpFillVisual.transform.SetParent(hpFillPivot.transform, false);
            hpFillVisual.transform.localPosition = new Vector3(0.50f, 0f, 0f);
            hpFillVisual.transform.localScale = new Vector3(1.56f, 0.18f, 1f);
            SpriteRenderer hpFillSr = hpFillVisual.AddComponent<SpriteRenderer>();
            hpFillSr.sprite = LoadUISprite("ui_bar_fill");
            hpFillSr.color = new Color(0.22f, 0.92f, 0.38f, 1f);
            hpFillSr.sortingOrder = 22;

            // Aegis Shield Bubble Visual (starts inactive)
            GameObject shieldBubble = new GameObject("ShieldBubbleVisual");
            shieldBubble.transform.SetParent(root.transform, false);
            shieldBubble.transform.localPosition = Vector3.zero;
            shieldBubble.transform.localScale = new Vector3(1.35f, 1.35f, 1f);
            SpriteRenderer shieldSr = shieldBubble.AddComponent<SpriteRenderer>();
            shieldSr.sprite = LoadGameplaySprite("spr_vfx_shield_bubble");
            shieldSr.color = new Color(0.55f, 0.92f, 1f, 0.72f);
            shieldSr.sortingOrder = 22;
            shieldBubble.SetActive(false);

            PlayerController pc = root.AddComponent<PlayerController>();
            pc.SetupReferences(sr, dirPivot.transform, hpFillPivot.transform, 100f, 5.2f, 2.4f);
            pc.SetupShieldVisual(shieldBubble);

            root.AddComponent<WeaponManager>();

            return SaveTempAsPrefab(root, PrefabsRoot + "/Player.prefab");
        }

        private static void WirePlayerPrefabLoadout(GameObject playerPrefab, BuiltScriptableObjects sos)
        {
            string prefabPath = AssetDatabase.GetAssetPath(playerPrefab);
            GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                WeaponManager wm = contents.GetComponent<WeaponManager>();
                if (wm == null)
                {
                    wm = contents.AddComponent<WeaponManager>();
                }

                wm.SetupReferences(
                    new[]
                    {
                        sos.kunai, sos.forcefield, sos.guardian, sos.lightning,
                        sos.soccerBall, sos.brick, sos.boomerang, sos.molotov
                    },
                    new[]
                    {
                        sos.scroll, sos.energyDrink, sos.exoBracer, sos.energyCube,
                        sos.sportsShoes, sos.fitnessGuide, sos.hiPowerMagnet, sos.heFuel
                    },
                    WeaponId.Kunai);
                wm.SetupFallbackIcons(
                    LoadGameplaySprite("spr_pickup_meat"),
                    LoadGameplaySprite("spr_pickup_goldpouch"));

                PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }

            EditorUtility.SetDirty(playerPrefab);
        }

        // =====================================================================
        // B. SCRIPTABLE OBJECTS
        // =====================================================================

        private static BuiltScriptableObjects BuildAllScriptableObjects(BuiltPrefabs prefabs)
        {
            var sos = new BuiltScriptableObjects();

            sos.kunai = BuildWeaponKunai(prefabs.kunaiProjectile);
            sos.forcefield = BuildWeaponForcefield();
            sos.guardian = BuildWeaponGuardian(prefabs.guardianBlade);
            sos.lightning = BuildWeaponLightning(prefabs.lightningStrikeVfx);
            sos.soccerBall = BuildWeaponSoccerBall(prefabs.soccerBallProjectile);
            sos.brick = BuildWeaponBrick(prefabs.brickProjectile);
            sos.boomerang = BuildWeaponBoomerang(prefabs.boomerangProjectile);
            sos.molotov = BuildWeaponMolotov(prefabs.fireZoneEffect);

            sos.scroll = BuildPassiveScroll();
            sos.energyDrink = BuildPassiveEnergyDrink();
            sos.exoBracer = BuildPassiveExoBracer();
            sos.energyCube = BuildPassiveEnergyCube();
            sos.sportsShoes = BuildPassiveSportsShoes();
            sos.fitnessGuide = BuildPassiveFitnessGuide();
            sos.hiPowerMagnet = BuildPassiveHiPowerMagnet();
            sos.heFuel = BuildPassiveHEFuel();

            Sprite eprojBolt = LoadGameplaySprite("spr_eproj_bolt");
            Sprite eprojArrow = LoadGameplaySprite("spr_eproj_arrow");
            Sprite eprojArcane = LoadGameplaySprite("spr_eproj_arcane");
            Sprite eprojPoison = LoadGameplaySprite("spr_eproj_poison_puddle");

            sos.zombie = BuildEnemyData(
                EnemiesSoDir + "/Enemy_SwarmZombie.asset",
                EnemyArchetype.SwarmZombie, "Swarm Zombie",
                LoadGameplaySprite("spr_enemy_zombie"), prefabs.enemyZombie,
                Color.white, 0.85f, 28f, 2.3f, 8f, 0.05f, 0.42f, 5, XPGemTier.Small, 0.025f, false, false);
            ConfigureEnemyClass(sos.zombie, EnemyClass.Swarm, EnemyAttackKind.MeleeContact);

            sos.runner = BuildEnemyData(
                EnemiesSoDir + "/Enemy_FastRunner.asset",
                EnemyArchetype.FastRunner, "Fast Runner",
                LoadGameplaySprite("spr_enemy_runner"), prefabs.enemyRunner,
                Color.white, 0.80f, 18f, 4.1f, 7f, 0f, 0.38f, 7, XPGemTier.Small, 0.025f, false, false);
            ConfigureEnemyClass(sos.runner, EnemyClass.Warrior, EnemyAttackKind.MeleeContact);

            sos.brute = BuildEnemyData(
                EnemiesSoDir + "/Enemy_TankBrute.asset",
                EnemyArchetype.TankBrute, "Tank Brute",
                LoadGameplaySprite("spr_enemy_brute"), prefabs.enemyBrute,
                Color.white, 1.35f, 110f, 1.65f, 15f, 0.65f, 0.60f, 18, XPGemTier.Medium, 0.05f, false, false);
            ConfigureEnemyClass(sos.brute, EnemyClass.Tank, EnemyAttackKind.MeleeContact);

            sos.miniElite = BuildEnemyData(
                EnemiesSoDir + "/Enemy_MiniElite.asset",
                EnemyArchetype.MiniElite, "Elite Ravager",
                LoadGameplaySprite("spr_enemy_brute"), prefabs.enemyMiniElite,
                new Color(1f, 0.72f, 0.24f, 1f), 1.55f, 320f, 2.1f, 18f, 0.75f, 0.68f, 50, XPGemTier.Large, 0.35f, true, false);
            ConfigureEnemyClass(sos.miniElite, EnemyClass.MiniBoss, EnemyAttackKind.ChargeDash, 0f, 4.6f, 0.55f);

            sos.boss = BuildEnemyData(
                EnemiesSoDir + "/Enemy_Boss.asset",
                EnemyArchetype.Boss, "Dread Mech Overlord",
                LoadGameplaySprite("spr_enemy_boss"), prefabs.enemyBoss,
                Color.white, 2.1f, 4500f, 2.45f, 25f, 0.90f, 1.05f, 180, XPGemTier.Large, 1.0f, false, true);
            ConfigureEnemyClass(sos.boss, EnemyClass.Boss, EnemyAttackKind.BossBulletRing, 0f, 4.2f, 0.55f, 16f, 6.2f, eprojArcane, new Color(1f, 0.35f, 0.35f, 1f));

            sos.bossGoblin = BuildEnemyData(
                EnemiesSoDir + "/Enemy_Boss_GoblinSiegeChief.asset",
                EnemyArchetype.Boss, "Goblin Siege Chief",
                LoadGameplaySprite("spr_enemy_orc_warlord"), prefabs.enemyBossGoblin,
                new Color(1f, 0.72f, 0.35f, 1f), 2.15f, 2200f, 2.45f, 22f, 0.90f, 0.96f, 150, XPGemTier.Large, 1.0f, false, true);
            ConfigureEnemyClass(sos.bossGoblin, EnemyClass.Boss, EnemyAttackKind.ChargeDash, 0f, 3.6f, 0.55f, 20f, 7.5f, null, Color.white);

            sos.bossElf = BuildEnemyData(
                EnemiesSoDir + "/Enemy_Boss_VoidElfArchmage.asset",
                EnemyArchetype.Boss, "Void Elf Archmage",
                LoadGameplaySprite("spr_enemy_elf_mage"), prefabs.enemyBossElf,
                new Color(0.78f, 0.52f, 1f, 1f), 2.05f, 3200f, 2.75f, 24f, 0.90f, 0.90f, 180, XPGemTier.Large, 1.0f, false, true);
            ConfigureEnemyClass(sos.bossElf, EnemyClass.Boss, EnemyAttackKind.ArcaneSpread, 6.5f, 2.75f, 0.50f, 18f, 7.0f, eprojArcane, new Color(0.84f, 0.42f, 1f, 1f));

            // 9 New Race & Class Enemies
            sos.fly = BuildEnemyData(
                EnemiesSoDir + "/Enemy_SwarmFly.asset",
                EnemyArchetype.SwarmFly, "Giant Swarm Fly",
                LoadGameplaySprite("spr_enemy_fly"), prefabs.enemyFly,
                Color.white, 0.72f, 16f, 3.85f, 6f, 0f, 0.34f, 5, XPGemTier.Small, 0.02f, false, false);
            ConfigureEnemyClass(sos.fly, EnemyClass.Swarm, EnemyAttackKind.MeleeContact, 0f, 2.6f, 0.4f, 6f, 6f, null, Color.white, 1.6f, 4f, 0.90f);

            sos.goblinRaider = BuildEnemyData(
                EnemiesSoDir + "/Enemy_GoblinRaider.asset",
                EnemyArchetype.GoblinRaider, "Goblin Raider",
                LoadGameplaySprite("spr_enemy_goblin"), prefabs.enemyGoblin,
                Color.white, 0.84f, 34f, 3.25f, 9f, 0.10f, 0.40f, 8, XPGemTier.Small, 0.03f, false, false);
            ConfigureEnemyClass(sos.goblinRaider, EnemyClass.Warrior, EnemyAttackKind.MeleeContact);

            sos.goblinSlinger = BuildEnemyData(
                EnemiesSoDir + "/Enemy_GoblinSlinger.asset",
                EnemyArchetype.GoblinSlinger, "Goblin Slinger",
                LoadGameplaySprite("spr_enemy_goblin_slinger"), prefabs.enemyGoblinSlinger,
                Color.white, 0.84f, 28f, 2.55f, 8f, 0.05f, 0.40f, 11, XPGemTier.Small, 0.035f, false, false);
            ConfigureEnemyClass(sos.goblinSlinger, EnemyClass.Ranged, EnemyAttackKind.RangedShot, 5.8f, 2.8f, 0.42f, 9f, 6.4f, eprojBolt, new Color(1f, 0.85f, 0.42f, 1f));

            sos.orcWarrior = BuildEnemyData(
                EnemiesSoDir + "/Enemy_OrcWarrior.asset",
                EnemyArchetype.OrcWarrior, "Orc Warrior",
                LoadGameplaySprite("spr_enemy_orc_warrior"), prefabs.enemyOrcWarrior,
                Color.white, 1.05f, 72f, 2.40f, 13f, 0.30f, 0.48f, 14, XPGemTier.Medium, 0.04f, false, false);
            ConfigureEnemyClass(sos.orcWarrior, EnemyClass.Warrior, EnemyAttackKind.MeleeContact);

            sos.orcTank = BuildEnemyData(
                EnemiesSoDir + "/Enemy_OrcTank.asset",
                EnemyArchetype.OrcTank, "Orc Ironclad",
                LoadGameplaySprite("spr_enemy_orc_tank"), prefabs.enemyOrcTank,
                Color.white, 1.34f, 170f, 1.55f, 17f, 0.78f, 0.62f, 24, XPGemTier.Medium, 0.06f, false, false);
            ConfigureEnemyClass(sos.orcTank, EnemyClass.Tank, EnemyAttackKind.MeleeContact);

            sos.orcWarlord = BuildEnemyData(
                EnemiesSoDir + "/Enemy_OrcWarlord.asset",
                EnemyArchetype.OrcWarlord, "Orc Warlord",
                LoadGameplaySprite("spr_enemy_orc_warlord"), prefabs.enemyOrcWarlord,
                Color.white, 1.68f, 440f, 2.35f, 21f, 0.85f, 0.76f, 65, XPGemTier.Large, 0.45f, true, false);
            ConfigureEnemyClass(sos.orcWarlord, EnemyClass.MiniBoss, EnemyAttackKind.ChargeDash, 0f, 4.1f, 0.55f, 18f, 7f, null, Color.white);

            sos.elfArcher = BuildEnemyData(
                EnemiesSoDir + "/Enemy_ElfArcher.asset",
                EnemyArchetype.ElfArcher, "Dark Elf Archer",
                LoadGameplaySprite("spr_enemy_elf_archer"), prefabs.enemyElfArcher,
                Color.white, 0.92f, 46f, 2.80f, 10f, 0.15f, 0.42f, 16, XPGemTier.Medium, 0.045f, false, false);
            ConfigureEnemyClass(sos.elfArcher, EnemyClass.Ranged, EnemyAttackKind.RangedShot, 6.8f, 2.45f, 0.38f, 11f, 8.2f, eprojArrow, new Color(0.55f, 1f, 0.78f, 1f));

            sos.elfMage = BuildEnemyData(
                EnemiesSoDir + "/Enemy_ElfMage.asset",
                EnemyArchetype.ElfMage, "Elf Arcanist",
                LoadGameplaySprite("spr_enemy_elf_mage"), prefabs.enemyElfMage,
                Color.white, 0.96f, 54f, 2.25f, 11f, 0.20f, 0.44f, 20, XPGemTier.Medium, 0.055f, false, false);
            ConfigureEnemyClass(sos.elfMage, EnemyClass.Mage, EnemyAttackKind.ArcaneSpread, 6.4f, 3.3f, 0.48f, 12f, 5.8f, eprojArcane, new Color(0.84f, 0.45f, 1f, 1f));

            sos.poisonFlower = BuildEnemyData(
                EnemiesSoDir + "/Enemy_PoisonFlower.asset",
                EnemyArchetype.PoisonFlower, "Venom Blossom",
                LoadGameplaySprite("spr_enemy_poison_flower"), prefabs.enemyPoisonFlower,
                Color.white, 1.04f, 64f, 1.75f, 12f, 0.50f, 0.50f, 19, XPGemTier.Medium, 0.05f, false, false);
            ConfigureEnemyClass(sos.poisonFlower, EnemyClass.Mage, EnemyAttackKind.PoisonSpore, 6.0f, 3.7f, 0.48f, 9f, 5.5f, eprojPoison, new Color(0.50f, 1f, 0.36f, 0.78f), 1.70f, 4.2f, 0f);

            sos.waveConfig = BuildWaveConfig(sos);

            return sos;
        }

        private static WeaponDataSO BuildWeaponKunai(GameObject projectilePrefab)
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_Kunai.asset");
            so.id = WeaponId.Kunai;
            so.displayName = "Kunai";
            so.evoDisplayName = "Spirit Shuriken";
            so.description = "Auto-aims throwing kunai at the nearest enemy.";
            so.evoDescription = "Unleashes an unstoppable rapid-fire stream of piercing Spirit Shurikens!";
            so.icon = LoadUISprite("icon_wpn_kunai");
            so.evoIcon = LoadUISprite("icon_wpn_kunai_evo");
            so.projectileSprite = LoadGameplaySprite("spr_proj_kunai");
            so.evoProjectileSprite = LoadGameplaySprite("spr_proj_shuriken_evo");
            so.projectilePrefab = projectilePrefab;
            so.pairedPassive = PassiveId.Scroll;
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 18f, cooldown = 0.95f, areaScale = 1.0f, duration = 2.0f, projectileSpeed = 16f, projectileCount = 1, pierceCount = 1, knockbackForce = 2.5f, upgradeSummary = "Throws a swift auto-aimed kunai." },
                new WeaponLevelStats { damage = 24f, cooldown = 0.86f, areaScale = 1.0f, duration = 2.0f, projectileSpeed = 16f, projectileCount = 2, pierceCount = 1, knockbackForce = 2.7f, upgradeSummary = "+1 Kunai burst, higher damage & faster fire." },
                new WeaponLevelStats { damage = 30f, cooldown = 0.78f, areaScale = 1.0f, duration = 2.0f, projectileSpeed = 16f, projectileCount = 2, pierceCount = 1, knockbackForce = 3.0f, upgradeSummary = "Boosts Kunai damage and reduces cooldown." },
                new WeaponLevelStats { damage = 36f, cooldown = 0.69f, areaScale = 1.0f, duration = 2.0f, projectileSpeed = 16f, projectileCount = 3, pierceCount = 2, knockbackForce = 3.2f, upgradeSummary = "+1 Kunai and pierces through 2 enemies." },
                new WeaponLevelStats { damage = 42f, cooldown = 0.60f, areaScale = 1.0f, duration = 2.0f, projectileSpeed = 16f, projectileCount = 4, pierceCount = 2, knockbackForce = 3.5f, upgradeSummary = "4-kunai piercing volley at rapid cadence." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 55f,
                cooldown = 0.14f,
                areaScale = 1.15f,
                duration = 2.2f,
                projectileSpeed = 22f,
                projectileCount = 1,
                pierceCount = 3,
                knockbackForce = 3.5f,
                upgradeSummary = "EVO: Continuous rapid-fire Spirit Shuriken stream (3 pierce)!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static WeaponDataSO BuildWeaponForcefield()
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_Forcefield.asset");
            so.id = WeaponId.Forcefield;
            so.displayName = "Forcefield";
            so.evoDisplayName = "Pressure Field";
            so.description = "Generates a pulsing aura that damages and slows nearby foes.";
            so.evoDescription = "Massive crushing Pressure Field that severely slows and shreds enemies!";
            so.icon = LoadUISprite("icon_wpn_forcefield");
            so.evoIcon = LoadUISprite("icon_wpn_forcefield_evo");
            so.projectileSprite = LoadGameplaySprite("spr_vfx_forcefield");
            so.evoProjectileSprite = LoadGameplaySprite("spr_vfx_pressurefield_evo");
            so.projectilePrefab = null;
            so.pairedPassive = PassiveId.EnergyDrink;
            // ForcefieldWeapon uses radius = BaseAuraRadius(2.0f) * areaScale -> 1.2..1.9 = 2.4..3.8 world radius; Evo 2.4 = 4.8 world radius.
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 8f, cooldown = 0.60f, areaScale = 1.20f, slowMultiplier = 0.78f, slowDuration = 0.85f, knockbackForce = 0.5f, upgradeSummary = "Emits a damaging slow aura around you." },
                new WeaponLevelStats { damage = 12f, cooldown = 0.56f, areaScale = 1.38f, slowMultiplier = 0.72f, slowDuration = 0.90f, knockbackForce = 0.6f, upgradeSummary = "Expands aura radius, damage & slow." },
                new WeaponLevelStats { damage = 16f, cooldown = 0.52f, areaScale = 1.55f, slowMultiplier = 0.66f, slowDuration = 0.95f, knockbackForce = 0.7f, upgradeSummary = "Faster pulse ticks with heavier slow." },
                new WeaponLevelStats { damage = 20f, cooldown = 0.48f, areaScale = 1.72f, slowMultiplier = 0.60f, slowDuration = 1.05f, knockbackForce = 0.8f, upgradeSummary = "Wide containment field deals strong damage." },
                new WeaponLevelStats { damage = 24f, cooldown = 0.45f, areaScale = 1.90f, slowMultiplier = 0.55f, slowDuration = 1.15f, knockbackForce = 1.0f, upgradeSummary = "Maximum Forcefield radius, slow & damage." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 75f,
                cooldown = 0.25f,
                areaScale = 2.40f,
                slowMultiplier = 0.55f,
                slowDuration = 1.50f,
                knockbackForce = 1.5f,
                upgradeSummary = "EVO: Huge Pressure Field with rapid 0.25s ticks & 45% slow!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static WeaponDataSO BuildWeaponGuardian(GameObject bladePrefab)
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_Guardian.asset");
            so.id = WeaponId.Guardian;
            so.displayName = "Guardian";
            so.evoDisplayName = "Defender";
            so.description = "Summons spinning blades that orbit and knock back enemies.";
            so.evoDescription = "Permanent high-speed ring of 6 massive Defender blades!";
            so.icon = LoadUISprite("icon_wpn_guardian");
            so.evoIcon = LoadUISprite("icon_wpn_guardian_evo");
            so.projectileSprite = LoadGameplaySprite("spr_proj_guardian");
            so.evoProjectileSprite = LoadGameplaySprite("spr_proj_defender_evo");
            so.projectilePrefab = bladePrefab;
            so.pairedPassive = PassiveId.ExoBracer;
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 16f, cooldown = 3.00f, duration = 3.5f, areaScale = 0.95f, projectileSpeed = 3.4f, projectileCount = 2, knockbackForce = 7f, upgradeSummary = "2 orbiting blades knock back incoming mobs." },
                new WeaponLevelStats { damage = 20f, cooldown = 2.75f, duration = 3.8f, areaScale = 1.03f, projectileSpeed = 3.6f, projectileCount = 3, knockbackForce = 8f, upgradeSummary = "+1 spinning blade & longer uptime." },
                new WeaponLevelStats { damage = 25f, cooldown = 2.50f, duration = 4.2f, areaScale = 1.12f, projectileSpeed = 3.8f, projectileCount = 3, knockbackForce = 9f, upgradeSummary = "Stronger knockback, damage & orbit size." },
                new WeaponLevelStats { damage = 30f, cooldown = 2.25f, duration = 4.6f, areaScale = 1.20f, projectileSpeed = 4.0f, projectileCount = 4, knockbackForce = 10f, upgradeSummary = "4 wider blades with shorter downtime." },
                new WeaponLevelStats { damage = 34f, cooldown = 2.00f, duration = 5.0f, areaScale = 1.30f, projectileSpeed = 4.2f, projectileCount = 5, knockbackForce = 11f, upgradeSummary = "5 fierce orbiting blades shred crowds." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 52f,
                cooldown = 0f,
                duration = 999f,
                areaScale = 1.45f,
                projectileSpeed = 5.4f,
                projectileCount = 6,
                knockbackForce = 14f,
                upgradeSummary = "EVO: 6 permanent Defender blades with zero downtime!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static WeaponDataSO BuildWeaponLightning(GameObject strikeVfxPrefab)
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_LightningEmitter.asset");
            so.id = WeaponId.LightningEmitter;
            so.displayName = "Lightning Emitter";
            so.evoDisplayName = "Supercell";
            so.description = "Calls down high-voltage lightning bolts on random nearby targets.";
            so.evoDescription = "Relentless Supercell storm blasting 7 targets with massive AoE thunder!";
            so.icon = LoadUISprite("icon_wpn_lightning");
            so.evoIcon = LoadUISprite("icon_wpn_lightning_evo");
            so.projectileSprite = LoadGameplaySprite("spr_vfx_lightning");
            so.evoProjectileSprite = LoadGameplaySprite("spr_vfx_supercell_evo");
            so.projectilePrefab = strikeVfxPrefab;
            so.pairedPassive = PassiveId.EnergyCube;
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 35f, cooldown = 2.6f, areaScale = 1.00f, projectileCount = 1, knockbackForce = 3f, upgradeSummary = "Strikes a random enemy with AoE lightning." },
                new WeaponLevelStats { damage = 46f, cooldown = 2.4f, areaScale = 1.12f, projectileCount = 2, knockbackForce = 3.5f, upgradeSummary = "+1 Lightning bolt & higher shock damage." },
                new WeaponLevelStats { damage = 57f, cooldown = 2.2f, areaScale = 1.25f, projectileCount = 3, knockbackForce = 4f, upgradeSummary = "3 bolts with larger thunder splash radius." },
                new WeaponLevelStats { damage = 68f, cooldown = 2.0f, areaScale = 1.38f, projectileCount = 4, knockbackForce = 4.5f, upgradeSummary = "4 faster bolts with high burst damage." },
                new WeaponLevelStats { damage = 80f, cooldown = 1.8f, areaScale = 1.50f, projectileCount = 5, knockbackForce = 5f, upgradeSummary = "5 devastating lightning strikes per volley." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 135f,
                cooldown = 1.0f,
                areaScale = 1.85f,
                projectileCount = 7,
                knockbackForce = 6f,
                upgradeSummary = "EVO: 7 Supercell strikes every second with huge AoE!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static WeaponDataSO BuildWeaponSoccerBall(GameObject projectilePrefab)
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_SoccerBall.asset");
            so.id = WeaponId.SoccerBall;
            so.displayName = "Soccer Ball";
            so.evoDisplayName = "Quantum Ball";
            so.description = "Kicks high-speed soccer balls that ricochet between enemies and screen walls.";
            so.evoDescription = "Quantum Balls ricochet with plasma bursts and split into mini-spheres!";
            so.icon = LoadUISprite("icon_wpn_soccer");
            so.evoIcon = LoadUISprite("icon_wpn_soccer_evo");
            so.projectileSprite = LoadGameplaySprite("spr_proj_soccer");
            so.evoProjectileSprite = LoadGameplaySprite("spr_proj_quantumball_evo");
            so.projectilePrefab = projectilePrefab;
            so.pairedPassive = PassiveId.SportsShoes;
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 24f, cooldown = 2.60f, areaScale = 1.00f, duration = 3.2f, projectileSpeed = 12.5f, projectileCount = 1, knockbackForce = 4.0f, upgradeSummary = "Launches a bouncing soccer ball at foes." },
                new WeaponLevelStats { damage = 30f, cooldown = 2.45f, areaScale = 1.05f, duration = 3.6f, projectileSpeed = 13.5f, projectileCount = 2, knockbackForce = 4.5f, upgradeSummary = "+1 Soccer Ball with higher bounce damage." },
                new WeaponLevelStats { damage = 38f, cooldown = 2.25f, areaScale = 1.10f, duration = 4.0f, projectileSpeed = 14.5f, projectileCount = 2, knockbackForce = 5.0f, upgradeSummary = "Faster balls that stay active longer." },
                new WeaponLevelStats { damage = 46f, cooldown = 2.05f, areaScale = 1.15f, duration = 4.4f, projectileSpeed = 15.5f, projectileCount = 3, knockbackForce = 5.5f, upgradeSummary = "3 rapid ricocheting soccer balls!" },
                new WeaponLevelStats { damage = 56f, cooldown = 1.85f, areaScale = 1.22f, duration = 4.8f, projectileSpeed = 16.5f, projectileCount = 4, knockbackForce = 6.0f, upgradeSummary = "4 blazing balls tearing through crowds." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 88f,
                cooldown = 1.35f,
                areaScale = 1.35f,
                duration = 5.6f,
                projectileSpeed = 19.5f,
                projectileCount = 5,
                knockbackForce = 7.5f,
                upgradeSummary = "EVO: 5 Quantum Balls bursting into neon shockwaves & split spheres!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static WeaponDataSO BuildWeaponBrick(GameObject projectilePrefab)
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_Brick.asset");
            so.id = WeaponId.Brick;
            so.displayName = "Brick";
            so.evoDisplayName = "1-Ton Iron";
            so.description = "Hurls heavy bricks upward in an arc that crush enemies as they fall.";
            so.evoDescription = "Blasts an unstoppable 360-degree ring of piercing 1-Ton Iron weights!";
            so.icon = LoadUISprite("icon_wpn_brick");
            so.evoIcon = LoadUISprite("icon_wpn_brick_evo");
            so.projectileSprite = LoadGameplaySprite("spr_proj_brick");
            so.evoProjectileSprite = LoadGameplaySprite("spr_proj_ironweight_evo");
            so.projectilePrefab = projectilePrefab;
            so.pairedPassive = PassiveId.FitnessGuide;
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 32f, cooldown = 2.40f, areaScale = 1.00f, duration = 2.4f, projectileSpeed = 12.0f, projectileCount = 1, pierceCount = 3, knockbackForce = 6.0f, upgradeSummary = "Tosses a heavy brick with high impact." },
                new WeaponLevelStats { damage = 42f, cooldown = 2.20f, areaScale = 1.08f, duration = 2.5f, projectileSpeed = 12.5f, projectileCount = 2, pierceCount = 4, knockbackForce = 6.5f, upgradeSummary = "+1 Brick lobbed in a wide upward fan." },
                new WeaponLevelStats { damage = 54f, cooldown = 2.05f, areaScale = 1.15f, duration = 2.6f, projectileSpeed = 13.0f, projectileCount = 3, pierceCount = 5, knockbackForce = 7.0f, upgradeSummary = "3 heavy bricks smash through crowds." },
                new WeaponLevelStats { damage = 66f, cooldown = 1.85f, areaScale = 1.22f, duration = 2.7f, projectileSpeed = 13.5f, projectileCount = 4, pierceCount = 6, knockbackForce = 7.5f, upgradeSummary = "4 massive bricks with faster volley." },
                new WeaponLevelStats { damage = 80f, cooldown = 1.65f, areaScale = 1.30f, duration = 2.8f, projectileSpeed = 14.0f, projectileCount = 5, pierceCount = 8, knockbackForce = 8.5f, upgradeSummary = "5 crushing bricks flatten waves." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 125f,
                cooldown = 1.40f,
                areaScale = 1.48f,
                duration = 2.6f,
                projectileSpeed = 13.5f,
                projectileCount = 8,
                pierceCount = 999,
                knockbackForce = 10.5f,
                upgradeSummary = "EVO: 8 piercing 1-Ton Iron weights launched radially 360°!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static WeaponDataSO BuildWeaponBoomerang(GameObject projectilePrefab)
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_Boomerang.asset");
            so.id = WeaponId.Boomerang;
            so.displayName = "Boomerang";
            so.evoDisplayName = "Magnetic Dart";
            so.description = "Throws spinning boomerangs that slice enemies and curve back past you.";
            so.evoDescription = "Deploys counter-rotating Magnetic Darts spiraling endlessly around you!";
            so.icon = LoadUISprite("icon_wpn_boomerang");
            so.evoIcon = LoadUISprite("icon_wpn_boomerang_evo");
            so.projectileSprite = LoadGameplaySprite("spr_proj_boomerang");
            so.evoProjectileSprite = LoadGameplaySprite("spr_proj_magdart_evo");
            so.projectilePrefab = projectilePrefab;
            so.pairedPassive = PassiveId.HiPowerMagnet;
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 22f, cooldown = 2.10f, areaScale = 1.00f, duration = 3.0f, projectileSpeed = 13.5f, projectileCount = 1, pierceCount = 99, knockbackForce = 3.5f, upgradeSummary = "Throws a piercing returning boomerang." },
                new WeaponLevelStats { damage = 29f, cooldown = 1.95f, areaScale = 1.08f, duration = 3.2f, projectileSpeed = 14.5f, projectileCount = 2, pierceCount = 99, knockbackForce = 4.0f, upgradeSummary = "+1 Boomerang with wider sweeping arc." },
                new WeaponLevelStats { damage = 36f, cooldown = 1.80f, areaScale = 1.15f, duration = 3.4f, projectileSpeed = 15.5f, projectileCount = 2, pierceCount = 99, knockbackForce = 4.5f, upgradeSummary = "Higher blade speed and slicing power." },
                new WeaponLevelStats { damage = 44f, cooldown = 1.65f, areaScale = 1.24f, duration = 3.6f, projectileSpeed = 16.5f, projectileCount = 3, pierceCount = 99, knockbackForce = 5.0f, upgradeSummary = "3 wide returning boomerangs." },
                new WeaponLevelStats { damage = 54f, cooldown = 1.50f, areaScale = 1.32f, duration = 3.8f, projectileSpeed = 17.5f, projectileCount = 4, pierceCount = 99, knockbackForce = 5.5f, upgradeSummary = "4 razor boomerangs carve the arena." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 78f,
                cooldown = 1.25f,
                areaScale = 1.42f,
                duration = 4.4f,
                projectileSpeed = 16.0f,
                projectileCount = 4,
                pierceCount = 999,
                knockbackForce = 6.0f,
                upgradeSummary = "EVO: Twin counter-rotating Magnetic Dart spirals!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static WeaponDataSO BuildWeaponMolotov(GameObject fireZonePrefab)
        {
            WeaponDataSO so = LoadOrCreateAsset<WeaponDataSO>(WeaponsSoDir + "/Weapon_Molotov.asset");
            so.id = WeaponId.Molotov;
            so.displayName = "Molotov";
            so.evoDisplayName = "Fuel Barrel";
            so.description = "Shatters Molotov bottles around you, leaving searing rings of fire.";
            so.evoDescription = "Ignites a dense 360° sea of electric-blue Fuel Barrel napalm that burns and slows!";
            so.icon = LoadUISprite("icon_wpn_molotov");
            so.evoIcon = LoadUISprite("icon_wpn_molotov_evo");
            so.projectileSprite = LoadGameplaySprite("spr_vfx_firepuddle");
            so.evoProjectileSprite = LoadGameplaySprite("spr_vfx_napalm_evo");
            so.projectilePrefab = fireZonePrefab;
            so.pairedPassive = PassiveId.HEFuel;
            so.levelStats = new[]
            {
                new WeaponLevelStats { damage = 14f, cooldown = 3.60f, areaScale = 1.00f, duration = 3.6f, projectileCount = 2, knockbackForce = 0.5f, upgradeSummary = "Creates 2 blazing fire zones nearby." },
                new WeaponLevelStats { damage = 19f, cooldown = 3.35f, areaScale = 1.10f, duration = 3.9f, projectileCount = 3, knockbackForce = 0.6f, upgradeSummary = "+1 Fire puddle & stronger burn ticks." },
                new WeaponLevelStats { damage = 25f, cooldown = 3.10f, areaScale = 1.20f, duration = 4.2f, projectileCount = 4, knockbackForce = 0.7f, upgradeSummary = "4 larger pools engulf approaching mobs." },
                new WeaponLevelStats { damage = 31f, cooldown = 2.85f, areaScale = 1.30f, duration = 4.5f, projectileCount = 5, knockbackForce = 0.8f, upgradeSummary = "5 intense flames with faster refresh." },
                new WeaponLevelStats { damage = 38f, cooldown = 2.60f, areaScale = 1.42f, duration = 4.8f, projectileCount = 6, knockbackForce = 1.0f, upgradeSummary = "6 roaring fire zones scorch the field." }
            };
            so.evoStats = new WeaponLevelStats
            {
                damage = 42f,
                cooldown = 2.20f,
                areaScale = 1.65f,
                duration = 5.4f,
                projectileCount = 8,
                knockbackForce = 1.2f,
                slowMultiplier = 0.72f,
                slowDuration = 0.75f,
                upgradeSummary = "EVO: 8 blue-flame Fuel Barrel napalm zones that burn & slow!"
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveScroll()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_Scroll.asset");
            so.id = PassiveId.Scroll;
            so.displayName = "Scroll";
            so.description = "Increases all XP gained. Evolves Kunai at Max Level.";
            so.icon = LoadUISprite("icon_pas_scroll");
            so.pairedWeapon = WeaponId.Kunai;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 0.10f, secondaryValue = 0f, upgradeSummary = "+10% XP Gain (Synergy: Kunai)" },
                new PassiveLevelStats { primaryValue = 0.20f, secondaryValue = 0f, upgradeSummary = "+20% XP Gain" },
                new PassiveLevelStats { primaryValue = 0.30f, secondaryValue = 0f, upgradeSummary = "+30% XP Gain" },
                new PassiveLevelStats { primaryValue = 0.40f, secondaryValue = 0f, upgradeSummary = "+40% XP Gain" },
                new PassiveLevelStats { primaryValue = 0.50f, secondaryValue = 0f, upgradeSummary = "+50% XP Gain" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveEnergyDrink()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_EnergyDrink.asset");
            so.id = PassiveId.EnergyDrink;
            so.displayName = "Energy Drink";
            so.description = "Restores HP every second and boosts Max HP. Evolves Forcefield.";
            so.icon = LoadUISprite("icon_pas_energydrink");
            so.pairedWeapon = WeaponId.Forcefield;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 1.0f, secondaryValue = 20f, upgradeSummary = "+1 HP/s Regen, +20 Max HP (Synergy: Forcefield)" },
                new PassiveLevelStats { primaryValue = 2.0f, secondaryValue = 40f, upgradeSummary = "+2 HP/s Regen, +40 Max HP" },
                new PassiveLevelStats { primaryValue = 3.0f, secondaryValue = 60f, upgradeSummary = "+3 HP/s Regen, +60 Max HP" },
                new PassiveLevelStats { primaryValue = 4.0f, secondaryValue = 80f, upgradeSummary = "+4 HP/s Regen, +80 Max HP" },
                new PassiveLevelStats { primaryValue = 5.0f, secondaryValue = 100f, upgradeSummary = "+5 HP/s Regen, +100 Max HP" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveExoBracer()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_ExoBracer.asset");
            so.id = PassiveId.ExoBracer;
            so.displayName = "Exo-Bracer";
            so.description = "Extends weapon duration and attack area. Evolves Guardian.";
            so.icon = LoadUISprite("icon_pas_exobracer");
            so.pairedWeapon = WeaponId.Guardian;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 0.15f, secondaryValue = 0.08f, upgradeSummary = "+15% Duration, +8% Area (Synergy: Guardian)" },
                new PassiveLevelStats { primaryValue = 0.30f, secondaryValue = 0.16f, upgradeSummary = "+30% Duration, +16% Area" },
                new PassiveLevelStats { primaryValue = 0.45f, secondaryValue = 0.24f, upgradeSummary = "+45% Duration, +24% Area" },
                new PassiveLevelStats { primaryValue = 0.60f, secondaryValue = 0.32f, upgradeSummary = "+60% Duration, +32% Area" },
                new PassiveLevelStats { primaryValue = 0.75f, secondaryValue = 0.40f, upgradeSummary = "+75% Duration, +40% Area" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveEnergyCube()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_EnergyCube.asset");
            so.id = PassiveId.EnergyCube;
            so.displayName = "Energy Cube";
            so.description = "Reduces all weapon cooldowns. Evolves Lightning Emitter.";
            so.icon = LoadUISprite("icon_pas_energycube");
            so.pairedWeapon = WeaponId.LightningEmitter;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 0.08f, secondaryValue = 0f, upgradeSummary = "-8% Weapon Cooldown (Synergy: Lightning)" },
                new PassiveLevelStats { primaryValue = 0.16f, secondaryValue = 0f, upgradeSummary = "-16% Weapon Cooldown" },
                new PassiveLevelStats { primaryValue = 0.24f, secondaryValue = 0f, upgradeSummary = "-24% Weapon Cooldown" },
                new PassiveLevelStats { primaryValue = 0.32f, secondaryValue = 0f, upgradeSummary = "-32% Weapon Cooldown" },
                new PassiveLevelStats { primaryValue = 0.40f, secondaryValue = 0f, upgradeSummary = "-40% Weapon Cooldown" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveSportsShoes()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_SportsShoes.asset");
            so.id = PassiveId.SportsShoes;
            so.displayName = "Sports Shoes";
            so.description = "Increases movement speed. Evolves Soccer Ball at Max Level.";
            so.icon = LoadUISprite("icon_pas_shoes");
            so.pairedWeapon = WeaponId.SoccerBall;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 0.10f, secondaryValue = 0f, upgradeSummary = "+10% Move Speed (Synergy: Soccer Ball)" },
                new PassiveLevelStats { primaryValue = 0.20f, secondaryValue = 0f, upgradeSummary = "+20% Move Speed" },
                new PassiveLevelStats { primaryValue = 0.30f, secondaryValue = 0f, upgradeSummary = "+30% Move Speed" },
                new PassiveLevelStats { primaryValue = 0.40f, secondaryValue = 0f, upgradeSummary = "+40% Move Speed" },
                new PassiveLevelStats { primaryValue = 0.50f, secondaryValue = 0f, upgradeSummary = "+50% Move Speed" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveFitnessGuide()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_FitnessGuide.asset");
            so.id = PassiveId.FitnessGuide;
            so.displayName = "Fitness Guide";
            so.description = "Greatly increases Max HP %. Evolves Brick at Max Level.";
            so.icon = LoadUISprite("icon_pas_fitness");
            so.pairedWeapon = WeaponId.Brick;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 0.20f, secondaryValue = 0f, upgradeSummary = "+20% Max HP (Synergy: Brick)" },
                new PassiveLevelStats { primaryValue = 0.40f, secondaryValue = 0f, upgradeSummary = "+40% Max HP" },
                new PassiveLevelStats { primaryValue = 0.60f, secondaryValue = 0f, upgradeSummary = "+60% Max HP" },
                new PassiveLevelStats { primaryValue = 0.80f, secondaryValue = 0f, upgradeSummary = "+80% Max HP" },
                new PassiveLevelStats { primaryValue = 1.00f, secondaryValue = 0f, upgradeSummary = "+100% Max HP" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveHiPowerMagnet()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_HiPowerMagnet.asset");
            so.id = PassiveId.HiPowerMagnet;
            so.displayName = "Hi-Power Magnet";
            so.description = "Expands XP & item magnet pickup range. Evolves Boomerang.";
            so.icon = LoadUISprite("icon_pas_magnet");
            so.pairedWeapon = WeaponId.Boomerang;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 0.8f, secondaryValue = 0f, upgradeSummary = "+0.8m Pickup Magnet Range (Synergy: Boomerang)" },
                new PassiveLevelStats { primaryValue = 1.6f, secondaryValue = 0f, upgradeSummary = "+1.6m Pickup Magnet Range" },
                new PassiveLevelStats { primaryValue = 2.4f, secondaryValue = 0f, upgradeSummary = "+2.4m Pickup Magnet Range" },
                new PassiveLevelStats { primaryValue = 3.2f, secondaryValue = 0f, upgradeSummary = "+3.2m Pickup Magnet Range" },
                new PassiveLevelStats { primaryValue = 4.0f, secondaryValue = 0f, upgradeSummary = "+4.0m Pickup Magnet Range" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static PassiveDataSO BuildPassiveHEFuel()
        {
            PassiveDataSO so = LoadOrCreateAsset<PassiveDataSO>(PassivesSoDir + "/Passive_HEFuel.asset");
            so.id = PassiveId.HEFuel;
            so.displayName = "HE Fuel";
            so.description = "Boosts all weapon attack area & projectile speed. Evolves Molotov.";
            so.icon = LoadUISprite("icon_pas_hefuel");
            so.pairedWeapon = WeaponId.Molotov;
            so.levelStats = new[]
            {
                new PassiveLevelStats { primaryValue = 0.10f, secondaryValue = 0.06f, upgradeSummary = "+10% Area, +6% Proj Speed (Synergy: Molotov)" },
                new PassiveLevelStats { primaryValue = 0.20f, secondaryValue = 0.12f, upgradeSummary = "+20% Area, +12% Proj Speed" },
                new PassiveLevelStats { primaryValue = 0.30f, secondaryValue = 0.18f, upgradeSummary = "+30% Area, +18% Proj Speed" },
                new PassiveLevelStats { primaryValue = 0.40f, secondaryValue = 0.24f, upgradeSummary = "+40% Area, +24% Proj Speed" },
                new PassiveLevelStats { primaryValue = 0.50f, secondaryValue = 0.30f, upgradeSummary = "+50% Area, +30% Proj Speed" }
            };
            EditorUtility.SetDirty(so);
            return so;
        }

        private static EnemyDataSO BuildEnemyData(
            string assetPath,
            EnemyArchetype archetype,
            string displayName,
            Sprite sprite,
            GameObject prefab,
            Color tint,
            float visualScale,
            float maxHp,
            float moveSpeed,
            float contactDamage,
            float knockbackResistance,
            float colliderRadius,
            int xpValue,
            XPGemTier xpTier,
            float pickupDropChance,
            bool isElite,
            bool isBoss)
        {
            EnemyDataSO so = LoadOrCreateAsset<EnemyDataSO>(assetPath);
            so.archetype = archetype;
            so.displayName = displayName;
            so.sprite = sprite;
            so.prefab = prefab;
            so.tint = tint;
            so.visualScale = visualScale;
            so.maxHp = maxHp;
            so.moveSpeed = moveSpeed;
            so.contactDamage = contactDamage;
            so.knockbackResistance = knockbackResistance;
            so.colliderRadius = colliderRadius;
            so.xpValue = xpValue;
            so.xpTier = xpTier;
            so.pickupDropChance = pickupDropChance;
            so.isElite = isElite;
            so.isBoss = isBoss;

            EditorUtility.SetDirty(so);
            return so;
        }

        private static void ConfigureEnemyClass(
            EnemyDataSO so,
            EnemyClass enemyClass,
            EnemyAttackKind attackKind,
            float preferredRange = 0f,
            float attackCooldown = 2.6f,
            float telegraphDuration = 0.45f,
            float projectileDamage = 10f,
            float projectileSpeed = 6.5f,
            Sprite projectileSprite = null,
            Color? projectileTint = null,
            float hazardRadius = 1.65f,
            float hazardDuration = 4.0f,
            float flutterAmplitude = 0f)
        {
            so.enemyClass = enemyClass;
            so.attackKind = attackKind;
            so.preferredRange = preferredRange;
            so.attackCooldown = attackCooldown;
            so.telegraphDuration = telegraphDuration;
            so.projectileDamage = projectileDamage;
            so.projectileSpeed = projectileSpeed;
            so.projectileSprite = projectileSprite;
            so.projectileTint = projectileTint ?? Color.white;
            so.hazardRadius = hazardRadius;
            so.hazardDuration = hazardDuration;
            so.flutterAmplitude = flutterAmplitude;
            EditorUtility.SetDirty(so);
        }

        private static WaveConfigSO BuildWaveConfig(BuiltScriptableObjects sos)
        {
            WaveConfigSO config = LoadOrCreateAsset<WaveConfigSO>(WavesSoDir + "/WaveConfig_Main.asset");
            config.totalDurationSeconds = 900f;
            config.spawnRingPadding = 2.0f;

            config.stages = new[]
            {
                new WaveStageEntry
                {
                    startTimeSeconds = 0f,
                    endTimeSeconds = 90f,
                    spawnInterval = 0.65f,
                    spawnBatchCount = 3,
                    maxAliveCap = 85,
                    hpMultiplier = 1.0f,
                    speedMultiplier = 1.0f,
                    spawnPool = new[] { sos.zombie, sos.fly, sos.goblinRaider },
                    spawnWeights = new[] { 0.45f, 0.30f, 0.25f }
                },
                new WaveStageEntry
                {
                    startTimeSeconds = 90f,
                    endTimeSeconds = 210f,
                    spawnInterval = 0.55f,
                    spawnBatchCount = 4,
                    maxAliveCap = 145,
                    hpMultiplier = 1.08f,
                    speedMultiplier = 1.0f,
                    spawnPool = new[] { sos.goblinRaider, sos.goblinSlinger, sos.fly, sos.runner, sos.poisonFlower },
                    spawnWeights = new[] { 0.30f, 0.20f, 0.20f, 0.18f, 0.12f }
                },
                new WaveStageEntry
                {
                    startTimeSeconds = 210f,
                    endTimeSeconds = 360f,
                    spawnInterval = 0.48f,
                    spawnBatchCount = 5,
                    maxAliveCap = 205,
                    hpMultiplier = 1.38f,
                    speedMultiplier = 1.0f,
                    spawnPool = new[] { sos.orcWarrior, sos.orcTank, sos.goblinSlinger, sos.poisonFlower, sos.elfArcher, sos.zombie },
                    spawnWeights = new[] { 0.26f, 0.14f, 0.16f, 0.14f, 0.16f, 0.14f }
                },
                new WaveStageEntry
                {
                    startTimeSeconds = 360f,
                    endTimeSeconds = 540f,
                    spawnInterval = 0.42f,
                    spawnBatchCount = 6,
                    maxAliveCap = 265,
                    hpMultiplier = 1.90f,
                    speedMultiplier = 1.02f,
                    spawnPool = new[] { sos.orcWarrior, sos.orcTank, sos.elfArcher, sos.elfMage, sos.poisonFlower, sos.orcWarlord },
                    spawnWeights = new[] { 0.24f, 0.18f, 0.20f, 0.18f, 0.14f, 0.06f }
                },
                new WaveStageEntry
                {
                    startTimeSeconds = 540f,
                    endTimeSeconds = 720f,
                    spawnInterval = 0.36f,
                    spawnBatchCount = 7,
                    maxAliveCap = 315,
                    hpMultiplier = 2.55f,
                    speedMultiplier = 1.06f,
                    spawnPool = new[] { sos.orcTank, sos.brute, sos.elfArcher, sos.elfMage, sos.poisonFlower, sos.orcWarlord, sos.miniElite },
                    spawnWeights = new[] { 0.20f, 0.16f, 0.18f, 0.18f, 0.14f, 0.08f, 0.06f }
                },
                new WaveStageEntry
                {
                    startTimeSeconds = 720f,
                    endTimeSeconds = 900f,
                    spawnInterval = 0.30f,
                    spawnBatchCount = 8,
                    maxAliveCap = 345,
                    hpMultiplier = 3.45f,
                    speedMultiplier = 1.14f,
                    spawnPool = new[] { sos.orcTank, sos.elfMage, sos.elfArcher, sos.poisonFlower, sos.orcWarlord, sos.miniElite },
                    spawnWeights = new[] { 0.24f, 0.22f, 0.18f, 0.14f, 0.12f, 0.10f }
                }
            };

            config.surges = new[]
            {
                new SurgeEventEntry
                {
                    triggerTimeSeconds = 60f,
                    enemyData = sos.fly,
                    count = 24,
                    isCircleFormation = true,
                    announcement = "SWARM FLY ENCIRCLEMENT!"
                },
                new SurgeEventEntry
                {
                    triggerTimeSeconds = 180f,
                    enemyData = sos.goblinRaider,
                    count = 28,
                    isCircleFormation = true,
                    announcement = "GOBLIN RAIDING PARTY!"
                },
                new SurgeEventEntry
                {
                    triggerTimeSeconds = 420f,
                    enemyData = sos.orcTank,
                    count = 16,
                    isCircleFormation = true,
                    announcement = "ORC IRONCLAD PHALANX!"
                },
                new SurgeEventEntry
                {
                    triggerTimeSeconds = 420.5f,
                    enemyData = sos.elfMage,
                    count = 12,
                    isCircleFormation = true,
                    announcement = ""
                },
                new SurgeEventEntry
                {
                    triggerTimeSeconds = 660f,
                    enemyData = sos.orcWarlord,
                    count = 4,
                    isCircleFormation = true,
                    announcement = "ORC WARLORD VANGUARD!"
                }
            };

            config.bosses = new[]
            {
                new BossEventEntry
                {
                    triggerTimeSeconds = 300f,
                    bossData = sos.bossGoblin,
                    arenaHalfWidth = 10f,
                    arenaHalfHeight = 14f,
                    isFinalBoss = false
                },
                new BossEventEntry
                {
                    triggerTimeSeconds = 600f,
                    bossData = sos.bossElf,
                    arenaHalfWidth = 10f,
                    arenaHalfHeight = 14f,
                    isFinalBoss = false
                },
                new BossEventEntry
                {
                    triggerTimeSeconds = 900f,
                    bossData = sos.boss,
                    arenaHalfWidth = 11f,
                    arenaHalfHeight = 15f,
                    isFinalBoss = true
                }
            };

            EditorUtility.SetDirty(config);
            return config;
        }

        // =====================================================================
        // C. MAIN GAME SCENE
        // =====================================================================

        private static void BuildMainGameScene(BuiltPrefabs prefabs, BuiltScriptableObjects sos)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Main Camera
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 9.5f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.094f, 0.110f, 0.141f, 1f); // #181C24

            camGo.AddComponent<AudioListener>();
            AddUniversalCameraData(camGo);
            camGo.AddComponent<CinemachineBrain>();

            // 2. GlobalLight2D (URP 2D Global Light)
            GameObject lightGo = new GameObject("GlobalLight2D");
            AddGlobalLight2D(lightGo, 1f);

            // 3. Player Instance
            GameObject playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.player, scene);
            playerInstance.name = "Player";
            playerInstance.transform.position = Vector3.zero;

            // 4. Cinemachine 3 Follow Camera
            GameObject cmGo = new GameObject("CM_PlayerFollow");
            cmGo.transform.position = new Vector3(0f, 0f, -10f);

            CinemachineCamera cmCam = cmGo.AddComponent<CinemachineCamera>();
            cmCam.Target.TrackingTarget = playerInstance.transform;
            LensSettings lens = cmCam.Lens;
            lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
            lens.OrthographicSize = 9.5f;
            lens.NearClipPlane = 0.1f;
            lens.FarClipPlane = 100f;
            cmCam.Lens = lens;

            CinemachinePositionComposer composer = cmGo.AddComponent<CinemachinePositionComposer>();
            composer.Damping = new Vector3(0.25f, 0.25f, 0f);
            composer.CameraDistance = 10f;

            // 5. World (Infinite 3x3 Ground Recycler)
            GameObject worldGo = new GameObject("World");
            Transform[] chunkTransforms = new Transform[9];
            for (int i = 0; i < 9; i++)
            {
                GameObject chunk = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.groundChunk, scene);
                chunk.name = "GroundChunk_" + i;
                chunk.transform.SetParent(worldGo.transform, false);
                chunkTransforms[i] = chunk.transform;
            }
            InfiniteMapRecycler recycler = worldGo.AddComponent<InfiniteMapRecycler>();
            recycler.SetupChunks(chunkTransforms, cam.transform, AtlasBuilder.GroundChunkWorldSize);

            // 6. Boss Arena Visual Root (starts inactive, 4 hazard glow walls)
            GameObject arenaRoot = new GameObject("BossArenaVisualRoot");
            Transform wallTop = CreateArenaWall("Top", arenaRoot.transform);
            Transform wallBottom = CreateArenaWall("Bottom", arenaRoot.transform);
            Transform wallLeft = CreateArenaWall("Left", arenaRoot.transform);
            Transform wallRight = CreateArenaWall("Right", arenaRoot.transform);
            arenaRoot.SetActive(false);

            // 7. GameManagers (PoolManager, WaveDirector, DamageNumberManager)
            GameObject managersGo = new GameObject("GameManagers");

            PoolManager poolManager = managersGo.AddComponent<PoolManager>();
            PoolPrewarmEntry[] prewarmEntries =
            {
                // Enemies: 450+ prewarmed across all 14 races & classes
                new PoolPrewarmEntry { prefab = prefabs.enemyZombie, initialSize = 80, maxSize = 260 },
                new PoolPrewarmEntry { prefab = prefabs.enemyRunner, initialSize = 50, maxSize = 200 },
                new PoolPrewarmEntry { prefab = prefabs.enemyBrute, initialSize = 36, maxSize = 140 },
                new PoolPrewarmEntry { prefab = prefabs.enemyMiniElite, initialSize = 12, maxSize = 48 },
                new PoolPrewarmEntry { prefab = prefabs.enemyBoss, initialSize = 2, maxSize = 6 },
                new PoolPrewarmEntry { prefab = prefabs.enemyBossGoblin, initialSize = 2, maxSize = 6 },
                new PoolPrewarmEntry { prefab = prefabs.enemyBossElf, initialSize = 2, maxSize = 6 },
                new PoolPrewarmEntry { prefab = prefabs.enemyFly, initialSize = 64, maxSize = 220 },
                new PoolPrewarmEntry { prefab = prefabs.enemyGoblin, initialSize = 56, maxSize = 200 },
                new PoolPrewarmEntry { prefab = prefabs.enemyGoblinSlinger, initialSize = 32, maxSize = 120 },
                new PoolPrewarmEntry { prefab = prefabs.enemyOrcWarrior, initialSize = 44, maxSize = 160 },
                new PoolPrewarmEntry { prefab = prefabs.enemyOrcTank, initialSize = 28, maxSize = 120 },
                new PoolPrewarmEntry { prefab = prefabs.enemyOrcWarlord, initialSize = 10, maxSize = 32 },
                new PoolPrewarmEntry { prefab = prefabs.enemyElfArcher, initialSize = 32, maxSize = 120 },
                new PoolPrewarmEntry { prefab = prefabs.enemyElfMage, initialSize = 28, maxSize = 110 },
                new PoolPrewarmEntry { prefab = prefabs.enemyPoisonFlower, initialSize = 28, maxSize = 110 },
                // Projectiles & VFX: 380+ prewarmed
                new PoolPrewarmEntry { prefab = prefabs.kunaiProjectile, initialSize = 160, maxSize = 320 },
                new PoolPrewarmEntry { prefab = prefabs.guardianBlade, initialSize = 16, maxSize = 32 },
                new PoolPrewarmEntry { prefab = prefabs.lightningStrikeVfx, initialSize = 40, maxSize = 96 },
                new PoolPrewarmEntry { prefab = prefabs.soccerBallProjectile, initialSize = 24, maxSize = 64 },
                new PoolPrewarmEntry { prefab = prefabs.brickProjectile, initialSize = 24, maxSize = 64 },
                new PoolPrewarmEntry { prefab = prefabs.boomerangProjectile, initialSize = 24, maxSize = 64 },
                new PoolPrewarmEntry { prefab = prefabs.fireZoneEffect, initialSize = 20, maxSize = 48 },
                new PoolPrewarmEntry { prefab = prefabs.petProjectile, initialSize = 16, maxSize = 48 },
                new PoolPrewarmEntry { prefab = prefabs.enemyProjectile, initialSize = 64, maxSize = 180 },
                new PoolPrewarmEntry { prefab = prefabs.enemyHazardZone, initialSize = 16, maxSize = 48 },
                // XP Gems: 320 prewarmed (>= 300)
                new PoolPrewarmEntry { prefab = prefabs.xpGemSmall, initialSize = 200, maxSize = 400 },
                new PoolPrewarmEntry { prefab = prefabs.xpGemMedium, initialSize = 80, maxSize = 200 },
                new PoolPrewarmEntry { prefab = prefabs.xpGemLarge, initialSize = 40, maxSize = 100 },
                // Pickups & Crates: 62 prewarmed
                new PoolPrewarmEntry { prefab = prefabs.pickupMeat, initialSize = 12, maxSize = 32 },
                new PoolPrewarmEntry { prefab = prefabs.pickupMagnet, initialSize = 10, maxSize = 24 },
                new PoolPrewarmEntry { prefab = prefabs.pickupBomb, initialSize = 10, maxSize = 24 },
                new PoolPrewarmEntry { prefab = prefabs.pickupLuckyChest, initialSize = 6, maxSize = 16 },
                new PoolPrewarmEntry { prefab = prefabs.pickupOverdrive, initialSize = 6, maxSize = 16 },
                new PoolPrewarmEntry { prefab = prefabs.pickupShield, initialSize = 6, maxSize = 16 },
                new PoolPrewarmEntry { prefab = prefabs.pickupGoldPouch, initialSize = 8, maxSize = 24 },
                new PoolPrewarmEntry { prefab = prefabs.supplyCrate, initialSize = 8, maxSize = 16 }
            };
            poolManager.SetupReferences(
                cam,
                prefabs.xpGemSmall,
                prefabs.xpGemMedium,
                prefabs.xpGemLarge,
                prefabs.pickupMeat,
                prefabs.pickupMagnet,
                prefabs.pickupBomb,
                prewarmEntries);
            poolManager.SetupExpansionPickups(
                prefabs.pickupLuckyChest,
                prefabs.pickupOverdrive,
                prefabs.pickupShield,
                prefabs.pickupGoldPouch,
                prefabs.supplyCrate);
            poolManager.SetupEnemyAttackPrefabs(prefabs.enemyProjectile, prefabs.enemyHazardZone);

            WaveDirector waveDirector = managersGo.AddComponent<WaveDirector>();
            waveDirector.SetupReferences(sos.waveConfig, poolManager, cam, arenaRoot);
            waveDirector.SetupArenaWalls(wallTop, wallBottom, wallLeft, wallRight);
            waveDirector.SetupUnlimitedRoster(
                new[]
                {
                    sos.zombie, sos.fly, sos.goblinRaider, sos.goblinSlinger,
                    sos.runner, sos.orcWarrior, sos.orcTank, sos.brute,
                    sos.elfArcher, sos.elfMage, sos.poisonFlower
                },
                new[] { sos.orcWarlord, sos.miniElite },
                new[] { sos.bossGoblin, sos.bossElf, sos.boss });
            waveDirector.SetupBossRotation(new[] { sos.bossGoblin, sos.bossElf, sos.boss });

            DamageNumberManager dmgManager = managersGo.AddComponent<DamageNumberManager>();
            dmgManager.SetupReferences(prefabs.floatingDamageNumber.GetComponent<FloatingDamageNumber>());

            // 8. UI Canvas Hierarchy (returns ScreenFlashOverlay + LowHpVignetteOverlay for CombatJuiceManager)
            Image screenFlashOverlay = BuildUICanvas(waveDirector, poolManager, cam, out Image lowHpVignetteOverlay);

            CombatJuiceManager juiceManager = managersGo.AddComponent<CombatJuiceManager>();
            juiceManager.SetupReferences(
                prefabs.pooledBurstParticle.GetComponent<PooledBurstParticle>(),
                screenFlashOverlay,
                cam);
            juiceManager.SetupLowHpVignette(lowHpVignetteOverlay);

            managersGo.AddComponent<ProceduralAudioManager>();

            // 9. EventSystem (New Input System ONLY)
            GameObject eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            eventSystemGo.AddComponent<InputSystemUIInputModule>();

            // 10. Save Scene & Preserve MainMenu.unity at BuildSettings index 0 if present (P1-14)
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, MainScenePath);
            if (!saved)
            {
                Debug.LogError("[SceneBootstrapBuilder] Failed to save scene: " + MainScenePath);
            }

            const string mainMenuScenePath = ScenesDir + "/MainMenu.unity";
            if (File.Exists(mainMenuScenePath))
            {
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(mainMenuScenePath, true),
                    new EditorBuildSettingsScene(MainScenePath, true)
                };
            }
            else
            {
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(MainScenePath, true)
                };
            }
        }

        private static Transform CreateArenaWall(string wallName, Transform parent)
        {
            GameObject wall = new GameObject(wallName);
            wall.layer = GameLayers.ArenaBoundary;
            wall.transform.SetParent(parent, false);

            SpriteRenderer sr = wall.AddComponent<SpriteRenderer>();
            sr.sprite = LoadGameplaySprite("spr_arena_boundary");
            sr.color = new Color(1f, 0.28f, 0.14f, 0.88f);
            sr.sortingOrder = 8;

            return wall.transform;
        }

        private static void AddUniversalCameraData(GameObject camGo)
        {
            Type urpCamDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (urpCamDataType == null)
            {
                Debug.LogWarning("[SceneBootstrapBuilder] Could not resolve UniversalAdditionalCameraData type.");
                return;
            }

            Component comp = camGo.GetComponent(urpCamDataType) ?? camGo.AddComponent(urpCamDataType);
            PropertyInfo renderTypeProp = urpCamDataType.GetProperty("renderType");
            if (renderTypeProp != null && renderTypeProp.CanWrite)
            {
                // CameraRenderType.Base == 0
                object baseEnum = Enum.ToObject(renderTypeProp.PropertyType, 0);
                renderTypeProp.SetValue(comp, baseEnum);
            }
        }

        private static void AddGlobalLight2D(GameObject lightGo, float intensity)
        {
            Type light2dType = Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.2D.Runtime");
            if (light2dType == null)
            {
                Debug.LogWarning("[SceneBootstrapBuilder] Could not resolve URP Light2D type.");
                return;
            }

            Component lightComp = lightGo.AddComponent(light2dType);
            PropertyInfo lightTypeProp = light2dType.GetProperty("lightType");
            if (lightTypeProp != null && lightTypeProp.CanWrite)
            {
                // Light2D.LightType.Global == 4
                object globalEnum = Enum.ToObject(lightTypeProp.PropertyType, 4);
                lightTypeProp.SetValue(lightComp, globalEnum);
            }

            PropertyInfo intensityProp = light2dType.GetProperty("intensity");
            if (intensityProp != null && intensityProp.CanWrite)
            {
                intensityProp.SetValue(lightComp, intensity);
            }
        }

        // =====================================================================
        // UI HIERARCHY BUILDER (1080x1920 Portrait)
        // =====================================================================

        private static Image BuildUICanvas(
            WaveDirector waveDirector,
            PoolManager poolManager,
            Camera gameplayCamera,
            out Image lowHpVignetteOverlay)
        {
            Sprite panel9Slice = LoadUISprite("ui_panel_9slice");
            Sprite cardNormal = LoadUISprite("ui_card_normal");
            Sprite cardEvo = LoadUISprite("ui_card_evo");
            Sprite barBg = LoadUISprite("ui_bar_bg");
            Sprite barFill = LoadUISprite("ui_bar_fill");
            Sprite slotFrame = LoadUISprite("ui_slot_frame");
            Sprite starFilled = LoadUISprite("ui_star_filled");
            Sprite starEmpty = LoadUISprite("ui_star_empty");
            Sprite iconPause = LoadUISprite("ui_icon_pause");
            Sprite iconSkull = LoadUISprite("ui_icon_skull");
            Sprite joyOuter = LoadUISprite("ui_joystick_outer");
            Sprite joyKnob = LoadUISprite("ui_joystick_knob");

            GameObject canvasGo = new GameObject("UI_Canvas");
            canvasGo.layer = LayerMask.NameToLayer("UI");

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = false;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Keep controllers on ACTIVE UI_Canvas so OnEnable() subscriptions stay alive!
            GameSessionController sessionController = canvasGo.AddComponent<GameSessionController>();
            LevelUpModalController levelUpController = canvasGo.AddComponent<LevelUpModalController>();
            LuckyChestWheelModal luckyWheelController = canvasGo.AddComponent<LuckyChestWheelModal>();
            RevivePromptModal reviveController = canvasGo.AddComponent<RevivePromptModal>();
            EndScreenController endScreenController = canvasGo.AddComponent<EndScreenController>();
            UnlimitedDpsHudController unlimitedHudController = canvasGo.AddComponent<UnlimitedDpsHudController>();

            // SafeAreaRoot
            RectTransform safeRoot = CreateRect("SafeAreaRoot", canvasGo.transform);
            StretchFull(safeRoot);
            safeRoot.gameObject.AddComponent<SafeAreaFitter>();

            // 1. JoystickTouchZone (bottom 80% of screen)
            BuildJoystickUI(safeRoot, joyOuter, joyKnob);

            // 1b. Off-Screen Directional Edge Indicators (8 pooled arrows for Boss/Chests/Pickups/Crates)
            BuildOffscreenIndicators(safeRoot, poolManager, gameplayCamera);

            // 2. TopHUD
            BuildTopHUD(
                safeRoot,
                sessionController,
                panel9Slice,
                barBg,
                barFill,
                slotFrame,
                starFilled,
                iconPause,
                iconSkull);

            // 2b. Unlimited DPS & Build Tester Sandbox Bar (starts inactive; shown only in Unlimited Mode)
            BuildUnlimitedSandboxBar(safeRoot, unlimitedHudController, waveDirector, panel9Slice, barFill);

            // 3. LevelUpModalRoot (starts inactive)
            BuildLevelUpModal(
                safeRoot,
                levelUpController,
                panel9Slice,
                cardNormal,
                cardEvo,
                barFill,
                slotFrame,
                starFilled,
                starEmpty);

            // 3b. LuckyChestWheelModalRoot (starts inactive)
            BuildLuckyChestWheelModal(
                safeRoot,
                luckyWheelController,
                sessionController,
                panel9Slice,
                slotFrame,
                barFill);

            // 3c. RevivePromptModalRoot (starts inactive)
            BuildRevivePromptModal(
                safeRoot,
                reviveController,
                sessionController,
                panel9Slice,
                barBg,
                barFill);

            // 4. PauseOverlayRoot (starts inactive)
            BuildPauseOverlay(safeRoot, sessionController, panel9Slice, barBg, barFill);

            // 5. EndScreenRoot (starts inactive)
            BuildEndScreen(safeRoot, endScreenController, sessionController, panel9Slice, barBg, barFill);

            // 6a. Full-screen non-raycast LowHpVignetteOverlay for CombatJuiceManager (<25% HP red pulse)
            RectTransform vignetteRt = CreateRect("LowHpVignetteOverlay", canvasGo.transform);
            StretchFull(vignetteRt);
            lowHpVignetteOverlay = vignetteRt.gameObject.AddComponent<Image>();
            lowHpVignetteOverlay.sprite = panel9Slice;
            lowHpVignetteOverlay.type = Image.Type.Sliced;
            lowHpVignetteOverlay.color = new Color(0.88f, 0.08f, 0.12f, 0f);
            lowHpVignetteOverlay.raycastTarget = false;
            lowHpVignetteOverlay.enabled = false;

            // 6b. Full-screen non-raycast ScreenFlashOverlay for CombatJuiceManager
            RectTransform flashRt = CreateRect("ScreenFlashOverlay", canvasGo.transform);
            StretchFull(flashRt);
            Image flashImg = flashRt.gameObject.AddComponent<Image>();
            flashImg.color = new Color(1f, 1f, 1f, 0f);
            flashImg.raycastTarget = false;
            flashImg.enabled = false;

            // Attach springy tactile ModernButtonFeedback to every interactive Button in MainGame UI
            AttachModernButtonFeedbackToAll(canvasGo);

            return flashImg;
        }

        private static void BuildOffscreenIndicators(RectTransform safeRoot, PoolManager poolManager, Camera gameplayCamera)
        {
            RectTransform container = CreateRect("OffscreenIndicatorsRoot", safeRoot);
            StretchFull(container);

            Sprite arrowSprite = LoadGameplaySprite("spr_player_dir_arrow");
            Image[] pool = new Image[OffscreenIndicatorController.MaxActiveIndicators];
            for (int i = 0; i < pool.Length; i++)
            {
                RectTransform arrowRt = CreateRect("OffscreenArrow_" + i, container);
                arrowRt.anchorMin = new Vector2(0.5f, 0.5f);
                arrowRt.anchorMax = new Vector2(0.5f, 0.5f);
                arrowRt.pivot = new Vector2(0.5f, 0.5f);
                arrowRt.sizeDelta = new Vector2(48f, 48f);

                Image img = arrowRt.gameObject.AddComponent<Image>();
                img.sprite = arrowSprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                arrowRt.gameObject.SetActive(false);
                pool[i] = img;
            }

            OffscreenIndicatorController ctrl = container.gameObject.AddComponent<OffscreenIndicatorController>();
            ctrl.SetupReferences(container, pool, gameplayCamera);
            ctrl.SetupPoolManager(poolManager);
            ctrl.SetArrowSpriteAngleOffset(0f); // spr_player_dir_arrow points +X (right)
        }

        private static void BuildJoystickUI(RectTransform safeRoot, Sprite outerSprite, Sprite knobSprite)
        {
            RectTransform zone = CreateRect("JoystickTouchZone", safeRoot);
            zone.anchorMin = new Vector2(0f, 0f);
            zone.anchorMax = new Vector2(1f, 0.80f);
            zone.offsetMin = Vector2.zero;
            zone.offsetMax = Vector2.zero;

            Image touchImg = zone.gameObject.AddComponent<Image>();
            touchImg.color = new Color(0f, 0f, 0f, 0f);
            touchImg.raycastTarget = true;

            RectTransform bgRect = CreateRect("JoystickBg", zone);
            bgRect.anchorMin = new Vector2(0.5f, 0.5f);
            bgRect.anchorMax = new Vector2(0.5f, 0.5f);
            bgRect.sizeDelta = new Vector2(220f, 220f);
            bgRect.anchoredPosition = new Vector2(0f, -380f);

            Image bgImg = bgRect.gameObject.AddComponent<Image>();
            bgImg.sprite = outerSprite;
            bgImg.color = new Color(1f, 1f, 1f, 0.78f);
            bgImg.raycastTarget = false;

            CanvasGroup visualsGroup = bgRect.gameObject.AddComponent<CanvasGroup>();
            visualsGroup.alpha = 0f;
            visualsGroup.blocksRaycasts = false;
            visualsGroup.interactable = false;

            RectTransform knobRect = CreateRect("JoystickKnob", bgRect);
            knobRect.anchorMin = new Vector2(0.5f, 0.5f);
            knobRect.anchorMax = new Vector2(0.5f, 0.5f);
            knobRect.sizeDelta = new Vector2(96f, 96f);
            knobRect.anchoredPosition = Vector2.zero;

            Image knobImg = knobRect.gameObject.AddComponent<Image>();
            knobImg.sprite = knobSprite;
            knobImg.color = new Color(1f, 1f, 1f, 0.94f);
            knobImg.raycastTarget = false;

            FloatingJoystick joystick = zone.gameObject.AddComponent<FloatingJoystick>();
            joystick.SetupReferences(zone, bgRect, knobRect, visualsGroup, 110f, 0.08f);
        }

        private static void BuildTopHUD(
            RectTransform safeRoot,
            GameSessionController sessionController,
            Sprite panel9Slice,
            Sprite barBg,
            Sprite barFill,
            Sprite slotFrame,
            Sprite starFilled,
            Sprite iconPause,
            Sprite iconSkull)
        {
            RectTransform topHud = CreateRect("TopHUD", safeRoot);
            StretchFull(topHud);

            // --- XP Bar at very top (height 34px) ---
            RectTransform xpRoot = CreateRect("XPBarRoot", topHud);
            xpRoot.anchorMin = new Vector2(0f, 1f);
            xpRoot.anchorMax = new Vector2(1f, 1f);
            xpRoot.pivot = new Vector2(0.5f, 1f);
            xpRoot.anchoredPosition = Vector2.zero;
            xpRoot.sizeDelta = new Vector2(0f, 34f);

            Image xpBgImg = xpRoot.gameObject.AddComponent<Image>();
            xpBgImg.sprite = barBg;
            xpBgImg.type = Image.Type.Sliced;
            xpBgImg.color = CardInset;
            xpBgImg.raycastTarget = false;

            RectTransform xpFillRt = CreateRect("XPBarFill", xpRoot);
            StretchFull(xpFillRt, 4f, 4f, 4f, 4f);
            Image xpFillImg = xpFillRt.gameObject.AddComponent<Image>();
            xpFillImg.sprite = barFill;
            xpFillImg.type = Image.Type.Filled;
            xpFillImg.fillMethod = Image.FillMethod.Horizontal;
            xpFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            xpFillImg.fillAmount = 0f;
            xpFillImg.color = AccentCyan;
            xpFillImg.raycastTarget = false;

            // Level Badge right-aligned on XP Bar
            RectTransform lvlBadgeRt = CreateRect("LevelBadge", xpRoot);
            lvlBadgeRt.anchorMin = new Vector2(1f, 0.5f);
            lvlBadgeRt.anchorMax = new Vector2(1f, 0.5f);
            lvlBadgeRt.pivot = new Vector2(1f, 0.5f);
            lvlBadgeRt.anchoredPosition = new Vector2(-12f, -2f);
            lvlBadgeRt.sizeDelta = new Vector2(126f, 40f);

            Image lvlBadgeBg = lvlBadgeRt.gameObject.AddComponent<Image>();
            lvlBadgeBg.sprite = barBg;
            lvlBadgeBg.type = Image.Type.Sliced;
            lvlBadgeBg.color = CardSlate;
            lvlBadgeBg.raycastTarget = false;

            TMP_Text levelText = CreateTMP("LevelText", lvlBadgeRt, "Lv.1", 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(levelText.rectTransform);
            AddOutlineShadow(levelText.gameObject);

            // --- Top Info Row (Kill Counter | Wave Timer | Pause Button) ---
            RectTransform infoRow = CreateRect("TopInfoRow", topHud);
            infoRow.anchorMin = new Vector2(0f, 1f);
            infoRow.anchorMax = new Vector2(1f, 1f);
            infoRow.pivot = new Vector2(0.5f, 1f);
            infoRow.anchoredPosition = new Vector2(0f, -44f);
            infoRow.sizeDelta = new Vector2(0f, 84f);

            // Kill Counter (left)
            RectTransform killBox = CreateRect("KillCounter", infoRow);
            killBox.anchorMin = new Vector2(0f, 0.5f);
            killBox.anchorMax = new Vector2(0f, 0.5f);
            killBox.pivot = new Vector2(0f, 0.5f);
            killBox.anchoredPosition = new Vector2(22f, 0f);
            killBox.sizeDelta = new Vector2(210f, 62f);

            Image killBg = killBox.gameObject.AddComponent<Image>();
            killBg.sprite = barBg;
            killBg.type = Image.Type.Sliced;
            killBg.color = new Color(0.08f, 0.10f, 0.16f, 0.72f);
            killBg.raycastTarget = false;

            RectTransform skullRt = CreateRect("SkullIcon", killBox);
            skullRt.anchorMin = new Vector2(0f, 0.5f);
            skullRt.anchorMax = new Vector2(0f, 0.5f);
            skullRt.pivot = new Vector2(0f, 0.5f);
            skullRt.anchoredPosition = new Vector2(12f, 0f);
            skullRt.sizeDelta = new Vector2(42f, 42f);
            Image skullImg = skullRt.gameObject.AddComponent<Image>();
            skullImg.sprite = iconSkull;
            skullImg.preserveAspect = true;
            skullImg.raycastTarget = false;

            TMP_Text killCountText = CreateTMP("KillCountText", killBox, "0", 30f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            killCountText.rectTransform.anchorMin = new Vector2(0f, 0f);
            killCountText.rectTransform.anchorMax = new Vector2(1f, 1f);
            killCountText.rectTransform.offsetMin = new Vector2(62f, 0f);
            killCountText.rectTransform.offsetMax = new Vector2(-10f, 0f);
            AddOutlineShadow(killCountText.gameObject);

            // Wave Timer (center)
            TMP_Text timerText = CreateTMP("WaveTimer", infoRow, "00:00", 48f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            timerText.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            timerText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            timerText.rectTransform.sizeDelta = new Vector2(240f, 74f);
            timerText.rectTransform.anchoredPosition = Vector2.zero;
            AddOutlineShadow(timerText.gameObject);

            // Pause Button (right)
            RectTransform pauseBtnRt = CreateRect("PauseButton", infoRow);
            pauseBtnRt.anchorMin = new Vector2(1f, 0.5f);
            pauseBtnRt.anchorMax = new Vector2(1f, 0.5f);
            pauseBtnRt.pivot = new Vector2(1f, 0.5f);
            pauseBtnRt.anchoredPosition = new Vector2(-22f, 0f);
            pauseBtnRt.sizeDelta = new Vector2(72f, 72f);

            Image pauseBgImg = pauseBtnRt.gameObject.AddComponent<Image>();
            pauseBgImg.sprite = slotFrame;
            pauseBgImg.type = Image.Type.Sliced;
            pauseBgImg.color = CardSlate;

            Button pauseButton = pauseBtnRt.gameObject.AddComponent<Button>();
            pauseButton.targetGraphic = pauseBgImg;

            RectTransform pauseIconRt = CreateRect("PauseIcon", pauseBtnRt);
            pauseIconRt.anchorMin = new Vector2(0.5f, 0.5f);
            pauseIconRt.anchorMax = new Vector2(0.5f, 0.5f);
            pauseIconRt.sizeDelta = new Vector2(36f, 36f);
            Image pauseIconImg = pauseIconRt.gameObject.AddComponent<Image>();
            pauseIconImg.sprite = iconPause;
            pauseIconImg.preserveAspect = true;
            pauseIconImg.raycastTarget = false;

            // --- Buff Status Text (top-center below timer, above Player HP bar) ---
            TMP_Text buffStatusText = CreateTMP("BuffStatusText", topHud, "", 22f, FontStyles.Bold, new Color(0.55f, 0.94f, 1f, 1f), TextAlignmentOptions.Center);
            buffStatusText.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            buffStatusText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            buffStatusText.rectTransform.pivot = new Vector2(0.5f, 1f);
            buffStatusText.rectTransform.anchoredPosition = new Vector2(0f, -124f);
            buffStatusText.rectTransform.sizeDelta = new Vector2(440f, 30f);
            AddOutlineShadow(buffStatusText.gameObject);
            buffStatusText.gameObject.SetActive(false);

            // --- Run Gold Text (left under kill counter, above LoadoutTrays) ---
            TMP_Text runGoldText = CreateTMP("RunGoldText", topHud, "+0g", 24f, FontStyles.Bold, new Color(1f, 0.86f, 0.26f, 1f), TextAlignmentOptions.MidlineLeft);
            runGoldText.rectTransform.anchorMin = new Vector2(0f, 1f);
            runGoldText.rectTransform.anchorMax = new Vector2(0f, 1f);
            runGoldText.rectTransform.pivot = new Vector2(0f, 1f);
            runGoldText.rectTransform.anchoredPosition = new Vector2(28f, -126f);
            runGoldText.rectTransform.sizeDelta = new Vector2(210f, 32f);
            AddOutlineShadow(runGoldText.gameObject);
            runGoldText.gameObject.SetActive(false);

            // --- Combo Counter Text (right side under pause button) ---
            TMP_Text comboText = CreateTMP("ComboText", topHud, "", 32f, FontStyles.Bold, new Color(1f, 0.80f, 0.22f, 1f), TextAlignmentOptions.MidlineRight);
            comboText.rectTransform.anchorMin = new Vector2(1f, 1f);
            comboText.rectTransform.anchorMax = new Vector2(1f, 1f);
            comboText.rectTransform.pivot = new Vector2(1f, 1f);
            comboText.rectTransform.anchoredPosition = new Vector2(-24f, -134f);
            comboText.rectTransform.sizeDelta = new Vector2(300f, 52f);
            AddOutlineShadow(comboText.gameObject);
            comboText.gameObject.SetActive(false);

            // --- Player HP Bar (centered below buff status row, 360x20) ---
            RectTransform hpBarRoot = CreateRect("PlayerHPBar", topHud);
            hpBarRoot.anchorMin = new Vector2(0.5f, 1f);
            hpBarRoot.anchorMax = new Vector2(0.5f, 1f);
            hpBarRoot.pivot = new Vector2(0.5f, 1f);
            hpBarRoot.anchoredPosition = new Vector2(0f, -156f);
            hpBarRoot.sizeDelta = new Vector2(360f, 20f);

            Image hpBgImg = hpBarRoot.gameObject.AddComponent<Image>();
            hpBgImg.sprite = barBg;
            hpBgImg.type = Image.Type.Sliced;
            hpBgImg.color = new Color(0.08f, 0.10f, 0.15f, 0.92f);
            hpBgImg.raycastTarget = false;

            RectTransform hpFillRt = CreateRect("PlayerHPFill", hpBarRoot);
            StretchFull(hpFillRt, 3f, 3f, 3f, 3f);
            Image hpFillImg = hpFillRt.gameObject.AddComponent<Image>();
            hpFillImg.sprite = barFill;
            hpFillImg.type = Image.Type.Filled;
            hpFillImg.fillMethod = Image.FillMethod.Horizontal;
            hpFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            hpFillImg.fillAmount = 1f;
            hpFillImg.color = new Color(0.22f, 0.92f, 0.36f, 1f);
            hpFillImg.raycastTarget = false;

            // --- Loadout Trays (6 Active Weapons 68x68 + 6 Passive Supplies 58x58) ---
            RectTransform traysRoot = CreateRect("LoadoutTrays", topHud);
            traysRoot.anchorMin = new Vector2(0f, 1f);
            traysRoot.anchorMax = new Vector2(0f, 1f);
            traysRoot.pivot = new Vector2(0f, 1f);
            traysRoot.anchoredPosition = new Vector2(22f, -186f);
            traysRoot.sizeDelta = new Vector2(480f, 146f);

            LoadoutSlotUI[] activeSlots = CreateLoadoutRow("ActiveWeaponRow", traysRoot, 0f, 68f, 10f, 6, slotFrame, starFilled);
            LoadoutSlotUI[] passiveSlots = CreateLoadoutRow("PassiveSupplyRow", traysRoot, -78f, 58f, 10f, 6, slotFrame, starFilled);

            // --- Boss HP Bar (starts inactive) ---
            RectTransform bossRoot = CreateRect("BossHPBar", topHud);
            bossRoot.anchorMin = new Vector2(0.5f, 1f);
            bossRoot.anchorMax = new Vector2(0.5f, 1f);
            bossRoot.pivot = new Vector2(0.5f, 1f);
            bossRoot.anchoredPosition = new Vector2(0f, -346f);
            bossRoot.sizeDelta = new Vector2(760f, 64f);

            TMP_Text bossNameText = CreateTMP("BossNameText", bossRoot, "DREAD MECH OVERLORD", 24f, FontStyles.Bold, new Color(1f, 0.85f, 0.35f, 1f), TextAlignmentOptions.Center);
            bossNameText.rectTransform.anchorMin = new Vector2(0f, 1f);
            bossNameText.rectTransform.anchorMax = new Vector2(1f, 1f);
            bossNameText.rectTransform.pivot = new Vector2(0.5f, 1f);
            bossNameText.rectTransform.anchoredPosition = Vector2.zero;
            bossNameText.rectTransform.sizeDelta = new Vector2(0f, 30f);
            AddOutlineShadow(bossNameText.gameObject);

            RectTransform bossBarBgRt = CreateRect("BossBarBg", bossRoot);
            bossBarBgRt.anchorMin = new Vector2(0f, 0f);
            bossBarBgRt.anchorMax = new Vector2(1f, 0f);
            bossBarBgRt.pivot = new Vector2(0.5f, 0f);
            bossBarBgRt.anchoredPosition = Vector2.zero;
            bossBarBgRt.sizeDelta = new Vector2(0f, 30f);

            Image bossBarBgImg = bossBarBgRt.gameObject.AddComponent<Image>();
            bossBarBgImg.sprite = barBg;
            bossBarBgImg.type = Image.Type.Sliced;
            bossBarBgImg.color = new Color(0.14f, 0.04f, 0.06f, 0.94f);
            bossBarBgImg.raycastTarget = false;

            RectTransform bossBarFillRt = CreateRect("BossBarFill", bossBarBgRt);
            StretchFull(bossBarFillRt, 4f, 4f, 4f, 4f);
            Image bossBarFillImg = bossBarFillRt.gameObject.AddComponent<Image>();
            bossBarFillImg.sprite = barFill;
            bossBarFillImg.type = Image.Type.Filled;
            bossBarFillImg.fillMethod = Image.FillMethod.Horizontal;
            bossBarFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            bossBarFillImg.fillAmount = 1f;
            bossBarFillImg.color = new Color(0.92f, 0.16f, 0.22f, 1f);
            bossBarFillImg.raycastTarget = false;

            bossRoot.gameObject.SetActive(false);

            // --- Wave Announcement Banner (starts inactive, sits cleanly below BossHPBar at y = -456) ---
            RectTransform announceRoot = CreateRect("WaveAnnouncementBanner", topHud);
            announceRoot.anchorMin = new Vector2(0.5f, 1f);
            announceRoot.anchorMax = new Vector2(0.5f, 1f);
            announceRoot.pivot = new Vector2(0.5f, 0.5f);
            announceRoot.anchoredPosition = new Vector2(0f, -456f);
            announceRoot.sizeDelta = new Vector2(780f, 84f);

            Image announceBg = announceRoot.gameObject.AddComponent<Image>();
            announceBg.sprite = panel9Slice;
            announceBg.type = Image.Type.Sliced;
            announceBg.color = new Color(0.08f, 0.10f, 0.18f, 0.92f);
            announceBg.raycastTarget = false;

            CanvasGroup announceGroup = announceRoot.gameObject.AddComponent<CanvasGroup>();
            announceGroup.alpha = 0f;
            announceGroup.blocksRaycasts = false;
            announceGroup.interactable = false;

            TMP_Text announceText = CreateTMP("AnnouncementText", announceRoot, "SWARM INCOMING!", 36f, FontStyles.Bold, new Color(1f, 0.85f, 0.24f, 1f), TextAlignmentOptions.Center);
            StretchFull(announceText.rectTransform, 16f, 16f, 8f, 8f);
            announceText.enableAutoSizing = true;
            announceText.fontSizeMin = 20f;
            announceText.fontSizeMax = 36f;
            announceText.overflowMode = TextOverflowModes.Ellipsis;
            AddOutlineShadow(announceText.gameObject);

            announceRoot.gameObject.SetActive(false);

            // Wire HUDController
            HUDController hud = topHud.gameObject.AddComponent<HUDController>();
            hud.SetupReferences(
                xpFillImg,
                levelText,
                timerText,
                killCountText,
                hpFillImg,
                bossRoot.gameObject,
                bossNameText,
                bossBarFillImg,
                announceRoot.gameObject,
                announceGroup,
                announceText,
                activeSlots,
                passiveSlots,
                pauseButton,
                sessionController);
            hud.SetupPolishReferences(comboText, runGoldText, buffStatusText);
        }

        private static void BuildUnlimitedSandboxBar(
            RectTransform safeRoot,
            UnlimitedDpsHudController controller,
            WaveDirector waveDirector,
            Sprite panel9Slice,
            Sprite barFill)
        {
            RectTransform root = CreateRect("UnlimitedSandboxBar", safeRoot);
            root.anchorMin = new Vector2(0.5f, 0f);
            root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = new Vector2(0f, 24f);
            root.sizeDelta = new Vector2(1036f, 134f);

            Image bg = root.gameObject.AddComponent<Image>();
            bg.sprite = panel9Slice;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.08f, 0.06f, 0.16f, 0.92f);
            bg.raycastTarget = true;

            // Left info block: DPS + Peak + Total on top, Scaling readout on bottom
            TMP_Text dpsText = CreateTMP(
                "DpsReadoutText",
                root,
                "DPS: 0  |  PEAK: 0  |  DMG: 0",
                26f,
                FontStyles.Bold,
                new Color(0.98f, 0.86f, 0.30f, 1f),
                TextAlignmentOptions.MidlineLeft);
            dpsText.rectTransform.anchorMin = new Vector2(0f, 0.50f);
            dpsText.rectTransform.anchorMax = new Vector2(0.62f, 1f);
            dpsText.rectTransform.offsetMin = new Vector2(20f, 0f);
            dpsText.rectTransform.offsetMax = new Vector2(-8f, -10f);
            dpsText.enableAutoSizing = true;
            dpsText.fontSizeMin = 18f;
            dpsText.fontSizeMax = 26f;
            AddOutlineShadow(dpsText.gameObject);

            TMP_Text scaleText = CreateTMP(
                "ScaleReadoutText",
                root,
                "UNLIMITED SANDBOX  |  HP x1.00  DMG x1.00",
                21f,
                FontStyles.Bold,
                new Color(0.76f, 0.88f, 1f, 1f),
                TextAlignmentOptions.MidlineLeft);
            scaleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            scaleText.rectTransform.anchorMax = new Vector2(0.62f, 0.50f);
            scaleText.rectTransform.offsetMin = new Vector2(20f, 10f);
            scaleText.rectTransform.offsetMax = new Vector2(-8f, 0f);
            scaleText.enableAutoSizing = true;
            scaleText.fontSizeMin = 16f;
            scaleText.fontSizeMax = 21f;

            // Right quick-action buttons row (+LV, +BOSS, +SURGE)
            RectTransform btnRow = CreateRect("SandboxButtonsRow", root);
            btnRow.anchorMin = new Vector2(0.62f, 0f);
            btnRow.anchorMax = new Vector2(1f, 1f);
            btnRow.offsetMin = new Vector2(4f, 18f);
            btnRow.offsetMax = new Vector2(-18f, -18f);

            HorizontalLayoutGroup hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            Button lvBtn = CreateSandboxActionButton("LevelUpNowButton", btnRow, "+LV", new Color(0.18f, 0.68f, 0.96f, 1f), barFill);
            Button bossBtn = CreateSandboxActionButton("SpawnBossButton", btnRow, "+BOSS", new Color(0.88f, 0.24f, 0.30f, 1f), barFill);
            Button surgeBtn = CreateSandboxActionButton("SpawnSurgeButton", btnRow, "+SURGE", new Color(0.62f, 0.28f, 0.92f, 1f), barFill);

            controller.SetupReferences(root.gameObject, dpsText, scaleText, lvBtn, bossBtn, surgeBtn, waveDirector);
            root.gameObject.SetActive(false);
        }

        private static Button CreateSandboxActionButton(string name, RectTransform parent, string label, Color color, Sprite sprite)
        {
            RectTransform rt = CreateRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = color;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            TMP_Text txt = CreateTMP("Label", rt, label, 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(txt.rectTransform, 4f, 4f, 4f, 4f);
            txt.enableAutoSizing = true;
            txt.fontSizeMin = 16f;
            txt.fontSizeMax = 24f;
            AddOutlineShadow(txt.gameObject);
            return btn;
        }

        private static LoadoutSlotUI[] CreateLoadoutRow(
            string rowName,
            RectTransform parent,
            float yOffset,
            float slotSize,
            float spacing,
            int count,
            Sprite slotFrame,
            Sprite starFilled)
        {
            RectTransform rowRt = CreateRect(rowName, parent);
            rowRt.anchorMin = new Vector2(0f, 1f);
            rowRt.anchorMax = new Vector2(0f, 1f);
            rowRt.pivot = new Vector2(0f, 1f);
            rowRt.anchoredPosition = new Vector2(0f, yOffset);
            rowRt.sizeDelta = new Vector2(count * (slotSize + spacing), slotSize);

            HorizontalLayoutGroup hlg = rowRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            LoadoutSlotUI[] slots = new LoadoutSlotUI[count];
            float starSize = Mathf.Max(8f, Mathf.Round(slotSize * 0.16f));

            for (int i = 0; i < count; i++)
            {
                RectTransform slotRt = CreateRect(rowName + "_Slot_" + i, rowRt);
                slotRt.sizeDelta = new Vector2(slotSize, slotSize);

                Image frameImg = slotRt.gameObject.AddComponent<Image>();
                frameImg.sprite = slotFrame;
                frameImg.type = Image.Type.Sliced;
                frameImg.color = new Color(0.16f, 0.20f, 0.28f, 0.60f);
                frameImg.raycastTarget = false;

                RectTransform iconRt = CreateRect("Icon", slotRt);
                StretchFull(iconRt, 7f, 7f, 11f, 6f);
                Image iconImg = iconRt.gameObject.AddComponent<Image>();
                iconImg.preserveAspect = true;
                iconImg.enabled = false;
                iconImg.raycastTarget = false;

                // 5 tiny golden star dots along bottom edge
                RectTransform starsRowRt = CreateRect("StarsRow", slotRt);
                starsRowRt.anchorMin = new Vector2(0.5f, 0f);
                starsRowRt.anchorMax = new Vector2(0.5f, 0f);
                starsRowRt.pivot = new Vector2(0.5f, 0f);
                starsRowRt.anchoredPosition = new Vector2(0f, 3f);
                starsRowRt.sizeDelta = new Vector2(slotSize - 8f, starSize + 2f);

                HorizontalLayoutGroup starHlg = starsRowRt.gameObject.AddComponent<HorizontalLayoutGroup>();
                starHlg.spacing = 1.5f;
                starHlg.childAlignment = TextAnchor.MiddleCenter;
                starHlg.childControlWidth = false;
                starHlg.childControlHeight = false;
                starHlg.childForceExpandWidth = false;
                starHlg.childForceExpandHeight = false;

                GameObject[] stars = new GameObject[5];
                for (int s = 0; s < 5; s++)
                {
                    RectTransform starRt = CreateRect("Star_" + s, starsRowRt);
                    starRt.sizeDelta = new Vector2(starSize, starSize);
                    Image starImg = starRt.gameObject.AddComponent<Image>();
                    starImg.sprite = starFilled;
                    starImg.color = new Color(1f, 0.84f, 0.22f, 1f);
                    starImg.raycastTarget = false;
                    starRt.gameObject.SetActive(false);
                    stars[s] = starRt.gameObject;
                }

                // Small EVO star badge top-right
                RectTransform evoBadgeRt = CreateRect("EvoBadge", slotRt);
                evoBadgeRt.anchorMin = new Vector2(1f, 1f);
                evoBadgeRt.anchorMax = new Vector2(1f, 1f);
                evoBadgeRt.pivot = new Vector2(1f, 1f);
                evoBadgeRt.anchoredPosition = new Vector2(2f, 2f);
                evoBadgeRt.sizeDelta = new Vector2(20f, 20f);
                Image evoBadgeImg = evoBadgeRt.gameObject.AddComponent<Image>();
                evoBadgeImg.sprite = starFilled;
                evoBadgeImg.color = new Color(1f, 0.38f, 0.82f, 1f);
                evoBadgeImg.raycastTarget = false;
                evoBadgeRt.gameObject.SetActive(false);

                LoadoutSlotUI slotUi = slotRt.gameObject.AddComponent<LoadoutSlotUI>();
                slotUi.SetupReferences(frameImg, iconImg, stars, evoBadgeRt.gameObject);
                slots[i] = slotUi;
            }

            return slots;
        }

        private static void BuildLevelUpModal(
            RectTransform safeRoot,
            LevelUpModalController controller,
            Sprite panel9Slice,
            Sprite cardNormal,
            Sprite cardEvo,
            Sprite barFill,
            Sprite slotFrame,
            Sprite starFilled,
            Sprite starEmpty)
        {
            RectTransform modalRoot = CreateRect("LevelUpModalRoot", safeRoot);
            StretchFull(modalRoot);

            Image dimmer = modalRoot.gameObject.AddComponent<Image>();
            dimmer.color = ModalScrim;
            dimmer.raycastTarget = true;

            RectTransform panelRt = CreateRect("ModalPanel", modalRoot);
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(980f, 1180f);
            panelRt.anchoredPosition = Vector2.zero;

            Image panelBg = panelRt.gameObject.AddComponent<Image>();
            panelBg.sprite = panel9Slice;
            panelBg.type = Image.Type.Sliced;
            panelBg.color = PanelSlate;

            AttachModernModalAnimator(modalRoot, panelRt);

            TMP_Text headerTitle = CreateTMP("HeaderTitle", panelRt, "LEVEL UP!", 58f, FontStyles.Bold, AccentGold, TextAlignmentOptions.Center);
            headerTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            headerTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            headerTitle.rectTransform.anchoredPosition = new Vector2(0f, -30f);
            headerTitle.rectTransform.sizeDelta = new Vector2(0f, 68f);
            AddOutlineShadow(headerTitle.gameObject);

            TMP_Text subtitle = CreateTMP("HeaderSubtitle", panelRt, "Choose an Upgrade", 28f, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
            subtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            subtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            subtitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            subtitle.rectTransform.anchoredPosition = new Vector2(0f, -102f);
            subtitle.rectTransform.sizeDelta = new Vector2(0f, 38f);

            RectTransform cardsContainer = CreateRect("CardsContainer", panelRt);
            cardsContainer.anchorMin = new Vector2(0f, 0f);
            cardsContainer.anchorMax = new Vector2(1f, 1f);
            cardsContainer.offsetMin = new Vector2(40f, 128f);
            cardsContainer.offsetMax = new Vector2(-40f, -158f);

            VerticalLayoutGroup vlg = cardsContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 22f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            UpgradeCardUI[] cards = new UpgradeCardUI[3];
            for (int i = 0; i < 3; i++)
            {
                cards[i] = CreateUpgradeCard(
                    "UpgradeCard_" + i,
                    cardsContainer,
                    cardNormal,
                    cardEvo,
                    barFill,
                    slotFrame,
                    starFilled,
                    starEmpty);
            }

            // Bottom Reroll Skills button (once-per-run free refresh)
            Button rerollBtn = CreateStyledButton(
                "RerollSkillsButton",
                panelRt,
                Vector2.zero,
                new Vector2(460f, 76f),
                barFill,
                AccentIndigo,
                "REFRESH SKILLS (1/1)",
                26f);
            RectTransform rrRt = rerollBtn.GetComponent<RectTransform>();
            rrRt.anchorMin = new Vector2(0.5f, 0f);
            rrRt.anchorMax = new Vector2(0.5f, 0f);
            rrRt.pivot = new Vector2(0.5f, 0f);
            rrRt.anchoredPosition = new Vector2(0f, 30f);
            TMP_Text rerollLabel = rerollBtn.GetComponentInChildren<TMP_Text>();
            if (rerollLabel != null)
            {
                rerollLabel.enableAutoSizing = true;
                rerollLabel.fontSizeMin = 18f;
                rerollLabel.fontSizeMax = 26f;
            }

            controller.SetupReferences(modalRoot.gameObject, cards, headerTitle);
            controller.SetupRerollButton(rerollBtn, rerollLabel);
            controller.SetupFallbackIcons(
                LoadGameplaySprite("spr_pickup_meat"),
                LoadGameplaySprite("spr_pickup_goldpouch"));
            modalRoot.gameObject.SetActive(false);
        }

        private static UpgradeCardUI CreateUpgradeCard(
            string cardName,
            RectTransform parent,
            Sprite cardNormal,
            Sprite cardEvo,
            Sprite barFill,
            Sprite slotFrame,
            Sprite starFilled,
            Sprite starEmpty)
        {
            RectTransform cardRt = CreateRect(cardName, parent);
            cardRt.sizeDelta = new Vector2(900f, 260f);

            Image cardBg = cardRt.gameObject.AddComponent<Image>();
            cardBg.sprite = cardNormal;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = Color.white;

            Button button = cardRt.gameObject.AddComponent<Button>();
            button.targetGraphic = cardBg;

            // Pulsing EVO glow overlay
            RectTransform glowRt = CreateRect("EvoGlowOverlay", cardRt);
            StretchFull(glowRt, -6f, -6f, -6f, -6f);
            Image glowImg = glowRt.gameObject.AddComponent<Image>();
            glowImg.sprite = cardEvo;
            glowImg.type = Image.Type.Sliced;
            glowImg.color = new Color(1f, 0.82f, 0.25f, 0.45f);
            glowImg.raycastTarget = false;
            glowRt.gameObject.SetActive(false);

            // Left 140x140 icon frame
            RectTransform iconFrameRt = CreateRect("IconFrame", cardRt);
            iconFrameRt.anchorMin = new Vector2(0f, 0.5f);
            iconFrameRt.anchorMax = new Vector2(0f, 0.5f);
            iconFrameRt.pivot = new Vector2(0f, 0.5f);
            iconFrameRt.anchoredPosition = new Vector2(28f, 0f);
            iconFrameRt.sizeDelta = new Vector2(140f, 140f);

            Image iconFrameImg = iconFrameRt.gameObject.AddComponent<Image>();
            iconFrameImg.sprite = slotFrame;
            iconFrameImg.type = Image.Type.Sliced;
            iconFrameImg.color = new Color(0.18f, 0.24f, 0.36f, 0.95f);
            iconFrameImg.raycastTarget = false;

            RectTransform iconRt = CreateRect("Icon", iconFrameRt);
            StretchFull(iconRt, 14f, 14f, 14f, 14f);
            Image iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            // Top-right badge ("NEW" / "LV 2" / "EVO!")
            RectTransform badgeRt = CreateRect("Badge", cardRt);
            badgeRt.anchorMin = new Vector2(1f, 1f);
            badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-24f, -20f);
            badgeRt.sizeDelta = new Vector2(120f, 42f);

            Image badgeBg = badgeRt.gameObject.AddComponent<Image>();
            badgeBg.sprite = barFill;
            badgeBg.type = Image.Type.Sliced;
            badgeBg.color = new Color(0.18f, 0.78f, 0.34f, 1f);
            badgeBg.raycastTarget = false;

            TMP_Text badgeLabel = CreateTMP("BadgeText", badgeRt, "NEW", 22f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(badgeLabel.rectTransform);
            AddOutlineShadow(badgeLabel.gameObject);

            // Title
            TMP_Text titleText = CreateTMP("TitleText", cardRt, "Upgrade Name", 34f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            titleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            titleText.rectTransform.pivot = new Vector2(0f, 1f);
            titleText.rectTransform.offsetMin = new Vector2(190f, -68f);
            titleText.rectTransform.offsetMax = new Vector2(-156f, -18f);
            AddOutlineShadow(titleText.gameObject);

            // Description
            TMP_Text descText = CreateTMP("DescriptionText", cardRt, "Upgrade description goes here.", 24f, FontStyles.Normal, new Color(0.84f, 0.90f, 0.97f, 1f), TextAlignmentOptions.TopLeft);
            descText.textWrappingMode = TextWrappingModes.Normal;
            descText.rectTransform.anchorMin = new Vector2(0f, 0f);
            descText.rectTransform.anchorMax = new Vector2(1f, 1f);
            descText.rectTransform.offsetMin = new Vector2(190f, 70f);
            descText.rectTransform.offsetMax = new Vector2(-116f, -74f);

            // 5 Star Icons Row (bottom-left next to icon)
            RectTransform starsRt = CreateRect("StarsRow", cardRt);
            starsRt.anchorMin = new Vector2(0f, 0f);
            starsRt.anchorMax = new Vector2(0f, 0f);
            starsRt.pivot = new Vector2(0f, 0f);
            starsRt.anchoredPosition = new Vector2(190f, 22f);
            starsRt.sizeDelta = new Vector2(210f, 36f);

            HorizontalLayoutGroup starHlg = starsRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            starHlg.spacing = 6f;
            starHlg.childAlignment = TextAnchor.MiddleLeft;
            starHlg.childControlWidth = false;
            starHlg.childControlHeight = false;
            starHlg.childForceExpandWidth = false;
            starHlg.childForceExpandHeight = false;

            Image[] starImages = new Image[5];
            for (int s = 0; s < 5; s++)
            {
                RectTransform sRt = CreateRect("Star_" + s, starsRt);
                sRt.sizeDelta = new Vector2(34f, 34f);
                Image sImg = sRt.gameObject.AddComponent<Image>();
                sImg.sprite = starEmpty;
                sImg.preserveAspect = true;
                sImg.raycastTarget = false;
                starImages[s] = sImg;
            }

            // Synergy Icon Badge (bottom-right)
            RectTransform synergyRt = CreateRect("SynergyBadge", cardRt);
            synergyRt.anchorMin = new Vector2(1f, 0f);
            synergyRt.anchorMax = new Vector2(1f, 0f);
            synergyRt.pivot = new Vector2(1f, 0f);
            synergyRt.anchoredPosition = new Vector2(-24f, 18f);
            synergyRt.sizeDelta = new Vector2(72f, 72f);

            Image synergyBg = synergyRt.gameObject.AddComponent<Image>();
            synergyBg.sprite = slotFrame;
            synergyBg.type = Image.Type.Sliced;
            synergyBg.color = new Color(0.14f, 0.18f, 0.28f, 0.95f);
            synergyBg.raycastTarget = false;

            RectTransform synIconRt = CreateRect("SynergyIcon", synergyRt);
            StretchFull(synIconRt, 10f, 10f, 10f, 10f);
            Image synIconImg = synIconRt.gameObject.AddComponent<Image>();
            synIconImg.preserveAspect = true;
            synIconImg.raycastTarget = false;

            UpgradeCardUI cardUi = cardRt.gameObject.AddComponent<UpgradeCardUI>();
            cardUi.SetupReferences(
                button,
                cardBg,
                cardNormal,
                cardEvo,
                iconImg,
                titleText,
                descText,
                badgeRt.gameObject,
                badgeBg,
                badgeLabel,
                starImages,
                starFilled,
                starEmpty,
                synergyRt.gameObject,
                synIconImg,
                glowImg);

            return cardUi;
        }

        private static void BuildLuckyChestWheelModal(
            RectTransform safeRoot,
            LuckyChestWheelModal controller,
            GameSessionController sessionController,
            Sprite panel9Slice,
            Sprite slotFrame,
            Sprite barFill)
        {
            RectTransform modalRoot = CreateRect("LuckyChestWheelModalRoot", safeRoot);
            StretchFull(modalRoot);

            Image dimmer = modalRoot.gameObject.AddComponent<Image>();
            dimmer.color = ModalScrim;
            dimmer.raycastTarget = true;

            RectTransform card = CreateRect("LuckyWheelCard", modalRoot);
            card.anchorMin = new Vector2(0.5f, 0.5f);
            card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(920f, 1140f);
            card.anchoredPosition = Vector2.zero;

            Image cardBg = card.gameObject.AddComponent<Image>();
            cardBg.sprite = panel9Slice;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = PanelSlate;

            AttachModernModalAnimator(modalRoot, card);

            TMP_Text title = CreateTMP("WheelTitle", card, "LUCKY CHEST!", 50f, FontStyles.Bold, AccentGold, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -28f);
            title.rectTransform.sizeDelta = new Vector2(-40f, 62f);
            AddOutlineShadow(title.gameObject);

            TMP_Text subtitle = CreateTMP("WheelSubtitle", card, "SPINNING FOR JACKPOT UPGRADES...", 26f, FontStyles.Bold, new Color(0.74f, 0.90f, 1f, 1f), TextAlignmentOptions.Center);
            subtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            subtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            subtitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            subtitle.rectTransform.anchoredPosition = new Vector2(0f, -94f);
            subtitle.rectTransform.sizeDelta = new Vector2(-40f, 38f);
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 18f;
            subtitle.fontSizeMax = 26f;

            // Roulette Wheel Grid (8 slots, 4x2)
            RectTransform wheelGridRt = CreateRect("WheelSlotsGrid", card);
            wheelGridRt.anchorMin = new Vector2(0.5f, 1f);
            wheelGridRt.anchorMax = new Vector2(0.5f, 1f);
            wheelGridRt.pivot = new Vector2(0.5f, 1f);
            wheelGridRt.anchoredPosition = new Vector2(0f, -148f);
            wheelGridRt.sizeDelta = new Vector2(780f, 336f);

            GridLayoutGroup glg = wheelGridRt.gameObject.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(154f, 154f);
            glg.spacing = new Vector2(24f, 20f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 4;
            glg.childAlignment = TextAnchor.MiddleCenter;

            Image[] slotIcons = new Image[8];
            Image[] slotHighlights = new Image[8];
            for (int i = 0; i < 8; i++)
            {
                RectTransform sRt = CreateRect("WheelSlot_" + i, wheelGridRt);
                Image hiImg = sRt.gameObject.AddComponent<Image>();
                hiImg.sprite = slotFrame;
                hiImg.type = Image.Type.Sliced;
                hiImg.color = new Color(0.28f, 0.34f, 0.46f, 0.65f);
                hiImg.raycastTarget = false;

                RectTransform iconRt = CreateRect("Icon", sRt);
                StretchFull(iconRt, 22f, 22f, 22f, 22f);
                Image iconImg = iconRt.gameObject.AddComponent<Image>();
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;

                slotHighlights[i] = hiImg;
                slotIcons[i] = iconImg;
            }

            // Earned Rewards Rows (5 rows)
            RectTransform rewardsBox = CreateRect("RewardsContainer", card);
            rewardsBox.anchorMin = new Vector2(0.5f, 1f);
            rewardsBox.anchorMax = new Vector2(0.5f, 1f);
            rewardsBox.pivot = new Vector2(0.5f, 1f);
            rewardsBox.anchoredPosition = new Vector2(0f, -504f);
            rewardsBox.sizeDelta = new Vector2(840f, 470f);

            Image rewardsBg = rewardsBox.gameObject.AddComponent<Image>();
            rewardsBg.sprite = panel9Slice;
            rewardsBg.type = Image.Type.Sliced;
            rewardsBg.color = new Color(0.08f, 0.10f, 0.18f, 0.90f);
            rewardsBg.raycastTarget = false;

            VerticalLayoutGroup rVlg = rewardsBox.gameObject.AddComponent<VerticalLayoutGroup>();
            rVlg.padding = new RectOffset(16, 16, 14, 14);
            rVlg.spacing = 10f;
            rVlg.childControlWidth = true;
            rVlg.childControlHeight = false;
            rVlg.childForceExpandWidth = true;
            rVlg.childForceExpandHeight = false;

            GameObject[] rewardRows = new GameObject[5];
            Image[] rewardIcons = new Image[5];
            TMP_Text[] rewardTitles = new TMP_Text[5];
            TMP_Text[] rewardDescs = new TMP_Text[5];

            for (int i = 0; i < 5; i++)
            {
                RectTransform rowRt = CreateRect("RewardRow_" + i, rewardsBox);
                rowRt.sizeDelta = new Vector2(0f, 80f);

                Image rowBg = rowRt.gameObject.AddComponent<Image>();
                rowBg.sprite = slotFrame;
                rowBg.type = Image.Type.Sliced;
                rowBg.color = new Color(0.16f, 0.21f, 0.34f, 0.92f);
                rowBg.raycastTarget = false;

                RectTransform rIconRt = CreateRect("Icon", rowRt);
                rIconRt.anchorMin = new Vector2(0f, 0.5f);
                rIconRt.anchorMax = new Vector2(0f, 0.5f);
                rIconRt.pivot = new Vector2(0f, 0.5f);
                rIconRt.anchoredPosition = new Vector2(14f, 0f);
                rIconRt.sizeDelta = new Vector2(58f, 58f);
                Image rIconImg = rIconRt.gameObject.AddComponent<Image>();
                rIconImg.preserveAspect = true;
                rIconImg.raycastTarget = false;

                TMP_Text rTitle = CreateTMP("Title", rowRt, "Upgrade", 24f, FontStyles.Bold, new Color(1f, 0.88f, 0.34f, 1f), TextAlignmentOptions.MidlineLeft);
                rTitle.rectTransform.anchorMin = new Vector2(0f, 0.50f);
                rTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
                rTitle.rectTransform.offsetMin = new Vector2(86f, 0f);
                rTitle.rectTransform.offsetMax = new Vector2(-14f, -4f);
                rTitle.enableAutoSizing = true;
                rTitle.fontSizeMin = 17f;
                rTitle.fontSizeMax = 24f;
                rTitle.overflowMode = TextOverflowModes.Ellipsis;

                TMP_Text rDesc = CreateTMP("Desc", rowRt, "Description", 20f, FontStyles.Normal, new Color(0.84f, 0.90f, 0.96f, 1f), TextAlignmentOptions.MidlineLeft);
                rDesc.rectTransform.anchorMin = new Vector2(0f, 0f);
                rDesc.rectTransform.anchorMax = new Vector2(1f, 0.50f);
                rDesc.rectTransform.offsetMin = new Vector2(86f, 4f);
                rDesc.rectTransform.offsetMax = new Vector2(-14f, 0f);
                rDesc.enableAutoSizing = true;
                rDesc.fontSizeMin = 15f;
                rDesc.fontSizeMax = 20f;
                rDesc.overflowMode = TextOverflowModes.Ellipsis;

                rowRt.gameObject.SetActive(false);
                rewardRows[i] = rowRt.gameObject;
                rewardIcons[i] = rIconImg;
                rewardTitles[i] = rTitle;
                rewardDescs[i] = rDesc;
            }

            Button claimBtn = CreateStyledButton(
                "ClaimWheelButton",
                card,
                Vector2.zero,
                new Vector2(520f, 92f),
                barFill,
                new Color(0.95f, 0.72f, 0.14f, 1f),
                "CLAIM REWARDS!",
                32f);
            RectTransform cRt = claimBtn.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0.5f, 0f);
            cRt.anchorMax = new Vector2(0.5f, 0f);
            cRt.pivot = new Vector2(0.5f, 0f);
            cRt.anchoredPosition = new Vector2(0f, 34f);
            TMP_Text claimLbl = claimBtn.GetComponentInChildren<TMP_Text>();

            controller.SetupReferences(
                modalRoot.gameObject,
                title,
                subtitle,
                slotIcons,
                slotHighlights,
                rewardRows,
                rewardIcons,
                rewardTitles,
                rewardDescs,
                claimBtn,
                claimLbl,
                sessionController);
            modalRoot.gameObject.SetActive(false);
        }

        private static void BuildRevivePromptModal(
            RectTransform safeRoot,
            RevivePromptModal controller,
            GameSessionController sessionController,
            Sprite panel9Slice,
            Sprite barBg,
            Sprite barFill)
        {
            RectTransform modalRoot = CreateRect("RevivePromptModalRoot", safeRoot);
            StretchFull(modalRoot);

            Image dimmer = modalRoot.gameObject.AddComponent<Image>();
            dimmer.color = ModalScrim;
            dimmer.raycastTarget = true;

            RectTransform card = CreateRect("ReviveCard", modalRoot);
            card.anchorMin = new Vector2(0.5f, 0.5f);
            card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(840f, 700f);
            card.anchoredPosition = Vector2.zero;

            Image cardBg = card.gameObject.AddComponent<Image>();
            cardBg.sprite = panel9Slice;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = PanelSlate;

            AttachModernModalAnimator(modalRoot, card);

            TMP_Text title = CreateTMP("ReviveTitle", card, "SECOND CHANCE!", 54f, FontStyles.Bold, AccentGold, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -38f);
            title.rectTransform.sizeDelta = new Vector2(-40f, 70f);
            AddOutlineShadow(title.gameObject);

            TMP_Text subtitle = CreateTMP("ReviveSubtitle", card, "Revive at 100% HP with a 3s Invulnerability Shockwave!", 26f, FontStyles.Normal, new Color(0.84f, 0.90f, 0.98f, 1f), TextAlignmentOptions.Center);
            subtitle.textWrappingMode = TextWrappingModes.Normal;
            subtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            subtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            subtitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            subtitle.rectTransform.anchoredPosition = new Vector2(0f, -118f);
            subtitle.rectTransform.sizeDelta = new Vector2(-64f, 72f);

            TMP_Text countdownLbl = CreateTMP("CountdownText", card, "5", 92f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            countdownLbl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            countdownLbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            countdownLbl.rectTransform.anchoredPosition = new Vector2(0f, 52f);
            countdownLbl.rectTransform.sizeDelta = new Vector2(220f, 112f);
            AddOutlineShadow(countdownLbl.gameObject);

            RectTransform barTrack = CreateRect("CountdownTrack", card);
            barTrack.anchorMin = new Vector2(0.5f, 0.5f);
            barTrack.anchorMax = new Vector2(0.5f, 0.5f);
            barTrack.anchoredPosition = new Vector2(0f, -26f);
            barTrack.sizeDelta = new Vector2(620f, 28f);
            Image trackImg = barTrack.gameObject.AddComponent<Image>();
            trackImg.sprite = barBg;
            trackImg.type = Image.Type.Sliced;
            trackImg.color = new Color(0.08f, 0.10f, 0.16f, 0.95f);
            trackImg.raycastTarget = false;

            RectTransform fillRt = CreateRect("CountdownFill", barTrack);
            StretchFull(fillRt, 4f, 4f, 4f, 4f);
            Image fillImg = fillRt.gameObject.AddComponent<Image>();
            fillImg.sprite = barFill;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 1f;
            fillImg.color = new Color(0.22f, 0.90f, 0.44f, 1f);
            fillImg.raycastTarget = false;

            Button reviveBtn = CreateStyledButton(
                "ReviveNowButton",
                card,
                new Vector2(0f, -138f),
                new Vector2(560f, 102f),
                barFill,
                new Color(0.18f, 0.78f, 0.36f, 1f),
                "REVIVE (FREE AD)",
                34f);
            TMP_Text reviveLbl = reviveBtn.GetComponentInChildren<TMP_Text>();

            Button giveUpBtn = CreateStyledButton(
                "GiveUpButton",
                card,
                new Vector2(0f, -252f),
                new Vector2(420f, 76f),
                barFill,
                new Color(0.46f, 0.24f, 0.28f, 1f),
                "GIVE UP",
                28f);
            TMP_Text giveUpLbl = giveUpBtn.GetComponentInChildren<TMP_Text>();

            controller.SetupReferences(
                modalRoot.gameObject,
                title,
                subtitle,
                countdownLbl,
                fillImg,
                reviveBtn,
                reviveLbl,
                giveUpBtn,
                giveUpLbl,
                sessionController);
            modalRoot.gameObject.SetActive(false);
        }

        private static DamageBreakdownUI CreateDamageBreakdownPanel(
            string name,
            RectTransform parent,
            Vector2 anchoredTopPos,
            Vector2 size,
            Sprite panel9Slice,
            Sprite barBg,
            Sprite barFill)
        {
            RectTransform box = CreateRect(name, parent);
            box.anchorMin = new Vector2(0.5f, 1f);
            box.anchorMax = new Vector2(0.5f, 1f);
            box.pivot = new Vector2(0.5f, 1f);
            box.anchoredPosition = anchoredTopPos;
            box.sizeDelta = size;

            Image bg = box.gameObject.AddComponent<Image>();
            bg.sprite = panel9Slice;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.08f, 0.11f, 0.18f, 0.92f);
            bg.raycastTarget = false;

            TMP_Text header = CreateTMP("HeaderText", box, "DAMAGE BREAKDOWN", 24f, FontStyles.Bold, new Color(1f, 0.85f, 0.32f, 1f), TextAlignmentOptions.Center);
            header.rectTransform.anchorMin = new Vector2(0f, 1f);
            header.rectTransform.anchorMax = new Vector2(1f, 1f);
            header.rectTransform.pivot = new Vector2(0.5f, 1f);
            header.rectTransform.anchoredPosition = new Vector2(0f, -12f);
            header.rectTransform.sizeDelta = new Vector2(-24f, 34f);

            TMP_Text emptyLbl = CreateTMP("EmptyStateText", box, "No combat damage recorded yet.", 22f, FontStyles.Italic, new Color(0.68f, 0.76f, 0.88f, 1f), TextAlignmentOptions.Center);
            emptyLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            emptyLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            emptyLbl.rectTransform.offsetMin = new Vector2(20f, 16f);
            emptyLbl.rectTransform.offsetMax = new Vector2(-20f, -52f);

            RectTransform rowsHost = CreateRect("RowsContainer", box);
            StretchFull(rowsHost, 18f, 18f, 14f, 52f);
            VerticalLayoutGroup vlg = rowsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            int count = DamageBreakdownUI.MaxDisplayRows;
            GameObject[] rows = new GameObject[count];
            TMP_Text[] names = new TMP_Text[count];
            TMP_Text[] damages = new TMP_Text[count];
            TMP_Text[] percents = new TMP_Text[count];
            Image[] fills = new Image[count];

            float rowHeight = Mathf.Max(46f, Mathf.Floor((size.y - 74f - (count - 1) * 6f) / count));
            for (int i = 0; i < count; i++)
            {
                RectTransform rowRt = CreateRect("DmgRow_" + i, rowsHost);
                rowRt.sizeDelta = new Vector2(0f, rowHeight);

                TMP_Text nameTxt = CreateTMP("SourceName", rowRt, "Weapon", 21f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
                nameTxt.rectTransform.anchorMin = new Vector2(0f, 0.42f);
                nameTxt.rectTransform.anchorMax = new Vector2(0.56f, 1f);
                nameTxt.rectTransform.offsetMin = Vector2.zero;
                nameTxt.rectTransform.offsetMax = Vector2.zero;
                nameTxt.enableAutoSizing = true;
                nameTxt.fontSizeMin = 15f;
                nameTxt.fontSizeMax = 21f;
                nameTxt.overflowMode = TextOverflowModes.Ellipsis;

                TMP_Text dmgTxt = CreateTMP("DamageValue", rowRt, "0", 20f, FontStyles.Bold, new Color(0.96f, 0.90f, 0.62f, 1f), TextAlignmentOptions.MidlineRight);
                dmgTxt.rectTransform.anchorMin = new Vector2(0.56f, 0.42f);
                dmgTxt.rectTransform.anchorMax = new Vector2(0.84f, 1f);
                dmgTxt.rectTransform.offsetMin = Vector2.zero;
                dmgTxt.rectTransform.offsetMax = new Vector2(-6f, 0f);
                dmgTxt.enableAutoSizing = true;
                dmgTxt.fontSizeMin = 15f;
                dmgTxt.fontSizeMax = 20f;

                TMP_Text pctTxt = CreateTMP("PercentValue", rowRt, "0%", 20f, FontStyles.Bold, new Color(0.56f, 0.88f, 1f, 1f), TextAlignmentOptions.MidlineRight);
                pctTxt.rectTransform.anchorMin = new Vector2(0.84f, 0.42f);
                pctTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
                pctTxt.rectTransform.offsetMin = Vector2.zero;
                pctTxt.rectTransform.offsetMax = Vector2.zero;
                pctTxt.enableAutoSizing = true;
                pctTxt.fontSizeMin = 15f;
                pctTxt.fontSizeMax = 20f;

                RectTransform trackRt = CreateRect("BarTrack", rowRt);
                trackRt.anchorMin = new Vector2(0f, 0f);
                trackRt.anchorMax = new Vector2(1f, 0.36f);
                trackRt.offsetMin = new Vector2(0f, 2f);
                trackRt.offsetMax = new Vector2(0f, -2f);
                Image trackImg = trackRt.gameObject.AddComponent<Image>();
                trackImg.sprite = barBg;
                trackImg.type = Image.Type.Sliced;
                trackImg.color = new Color(0.05f, 0.07f, 0.12f, 0.95f);
                trackImg.raycastTarget = false;

                RectTransform fillRt = CreateRect("BarFill", trackRt);
                StretchFull(fillRt, 2f, 2f, 2f, 2f);
                Image fillImg = fillRt.gameObject.AddComponent<Image>();
                fillImg.sprite = barFill;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
                fillImg.fillAmount = 0f;
                fillImg.color = new Color(1f, 0.78f, 0.22f, 1f);
                fillImg.raycastTarget = false;

                rowRt.gameObject.SetActive(false);
                rows[i] = rowRt.gameObject;
                names[i] = nameTxt;
                damages[i] = dmgTxt;
                percents[i] = pctTxt;
                fills[i] = fillImg;
            }

            DamageBreakdownUI breakdown = box.gameObject.AddComponent<DamageBreakdownUI>();
            breakdown.SetupReferences(box.gameObject, header, emptyLbl, rows, names, damages, percents, fills);
            return breakdown;
        }

        private static void BuildPauseOverlay(
            RectTransform safeRoot,
            GameSessionController sessionController,
            Sprite panel9Slice,
            Sprite barBg,
            Sprite barFill)
        {
            RectTransform pauseRoot = CreateRect("PauseOverlayRoot", safeRoot);
            StretchFull(pauseRoot);

            Image dimmer = pauseRoot.gameObject.AddComponent<Image>();
            dimmer.color = ModalScrim;
            dimmer.raycastTarget = true;

            RectTransform cardRt = CreateRect("PauseCard", pauseRoot);
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(820f, 1060f);
            cardRt.anchoredPosition = Vector2.zero;

            Image cardBg = cardRt.gameObject.AddComponent<Image>();
            cardBg.sprite = panel9Slice;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = PanelSlate;

            AttachModernModalAnimator(pauseRoot, cardRt);

            TMP_Text title = CreateTMP("PauseTitle", cardRt, "PAUSED", 54f, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -28f);
            title.rectTransform.sizeDelta = new Vector2(0f, 68f);
            AddOutlineShadow(title.gameObject);

            // Live Damage Breakdown chart inside PauseOverlay
            CreateDamageBreakdownPanel(
                "PauseDamageBreakdown",
                cardRt,
                new Vector2(0f, -108f),
                new Vector2(740f, 440f),
                panel9Slice,
                barBg,
                barFill);

            Button resumeBtn = CreateStyledButton(
                "ResumeButton",
                cardRt,
                new Vector2(0f, -108f),
                new Vector2(500f, 92f),
                barFill,
                AccentGreen,
                "RESUME",
                36f);

            Button restartBtn = CreateStyledButton(
                "RestartButton",
                cardRt,
                new Vector2(0f, -220f),
                new Vector2(500f, 92f),
                barFill,
                AccentRed,
                "RESTART",
                36f);

            sessionController.SetupReferences(pauseRoot.gameObject, resumeBtn, restartBtn);
            pauseRoot.gameObject.SetActive(false);
        }

        private static void BuildEndScreen(
            RectTransform safeRoot,
            EndScreenController endScreenController,
            GameSessionController sessionController,
            Sprite panel9Slice,
            Sprite barBg,
            Sprite barFill)
        {
            RectTransform endRoot = CreateRect("EndScreenRoot", safeRoot);
            StretchFull(endRoot);

            Image dimmer = endRoot.gameObject.AddComponent<Image>();
            dimmer.color = ModalScrim;
            dimmer.raycastTarget = true;

            RectTransform cardRt = CreateRect("EndCard", endRoot);
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(880f, 1340f);
            cardRt.anchoredPosition = Vector2.zero;

            Image cardBg = cardRt.gameObject.AddComponent<Image>();
            cardBg.sprite = panel9Slice;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = PanelSlate;

            AttachModernModalAnimator(endRoot, cardRt);

            TMP_Text headerTitle = CreateTMP("EndTitleText", cardRt, "VICTORY!", 60f, FontStyles.Bold, AccentGold, TextAlignmentOptions.Center);
            headerTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            headerTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            headerTitle.rectTransform.anchoredPosition = new Vector2(0f, -28f);
            headerTitle.rectTransform.sizeDelta = new Vector2(0f, 76f);
            AddOutlineShadow(headerTitle.gameObject);

            // Compact Stats Box (top)
            RectTransform statsBox = CreateRect("StatsPanel", cardRt);
            statsBox.anchorMin = new Vector2(0.5f, 1f);
            statsBox.anchorMax = new Vector2(0.5f, 1f);
            statsBox.pivot = new Vector2(0.5f, 1f);
            statsBox.sizeDelta = new Vector2(760f, 214f);
            statsBox.anchoredPosition = new Vector2(0f, -118f);

            Image statsBg = statsBox.gameObject.AddComponent<Image>();
            statsBg.sprite = panel9Slice;
            statsBg.type = Image.Type.Sliced;
            statsBg.color = new Color(0.08f, 0.11f, 0.18f, 0.90f);
            statsBg.raycastTarget = false;

            TMP_Text survivalVal = CreateStatRow("SurvivalTimeRow", statsBox, 64f, "Survival Time", "00:00");
            TMP_Text levelVal = CreateStatRow("LevelReachedRow", statsBox, 0f, "Level Reached", "Lv.1");
            TMP_Text killsVal = CreateStatRow("TotalKillsRow", statsBox, -64f, "Total Kills", "0");

            // Damage Breakdown Chart inside EndScreen
            CreateDamageBreakdownPanel(
                "EndDamageBreakdown",
                cardRt,
                new Vector2(0f, -348f),
                new Vector2(760f, 430f),
                panel9Slice,
                barBg,
                barFill);

            Button restartBtn = CreateStyledButton(
                "EndRestartButton",
                cardRt,
                new Vector2(0f, -334f),
                new Vector2(540f, 94f),
                barFill,
                AccentCyan,
                "RESTART",
                36f);

            endScreenController.SetupReferences(
                endRoot.gameObject,
                headerTitle,
                survivalVal,
                levelVal,
                killsVal,
                restartBtn,
                sessionController);

            endRoot.gameObject.SetActive(false);
        }

        private static TMP_Text CreateStatRow(string rowName, RectTransform parent, float yPos, string label, string defaultVal)
        {
            RectTransform rowRt = CreateRect(rowName, parent);
            rowRt.anchorMin = new Vector2(0f, 0.5f);
            rowRt.anchorMax = new Vector2(1f, 0.5f);
            rowRt.sizeDelta = new Vector2(-64f, 64f);
            rowRt.anchoredPosition = new Vector2(0f, yPos);

            TMP_Text lbl = CreateTMP("Label", rowRt, label, 30f, FontStyles.Normal, new Color(0.76f, 0.84f, 0.95f, 1f), TextAlignmentOptions.MidlineLeft);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            lbl.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            lbl.rectTransform.offsetMin = Vector2.zero;
            lbl.rectTransform.offsetMax = Vector2.zero;

            TMP_Text val = CreateTMP("Value", rowRt, defaultVal, 34f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineRight);
            val.rectTransform.anchorMin = new Vector2(0.6f, 0f);
            val.rectTransform.anchorMax = new Vector2(1f, 1f);
            val.rectTransform.offsetMin = Vector2.zero;
            val.rectTransform.offsetMax = Vector2.zero;
            AddOutlineShadow(val.gameObject);

            return val;
        }

        private static Button CreateStyledButton(
            string name,
            RectTransform parent,
            Vector2 anchoredPos,
            Vector2 size,
            Sprite bgSprite,
            Color bgColor,
            string text,
            float fontSize)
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

            TMP_Text label = CreateTMP("Label", rt, text, fontSize, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(label.rectTransform);
            AddOutlineShadow(label.gameObject);

            return btn;
        }

        private static void AttachModernModalAnimator(RectTransform modalRoot, RectTransform innerPanel)
        {
            if (modalRoot == null)
            {
                return;
            }

            CanvasGroup cg = modalRoot.GetComponent<CanvasGroup>();
            if (cg == null)
            {
                cg = modalRoot.gameObject.AddComponent<CanvasGroup>();
            }

            ModernModalAnimator animator = modalRoot.GetComponent<ModernModalAnimator>();
            if (animator == null)
            {
                animator = modalRoot.gameObject.AddComponent<ModernModalAnimator>();
            }
            animator.SetupTarget(innerPanel, cg);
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
                if (buttons[i].GetComponent<ModernButtonFeedback>() == null)
                {
                    buttons[i].gameObject.AddComponent<ModernButtonFeedback>();
                }
            }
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

        private static void AddOutlineShadow(GameObject go)
        {
            Shadow shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.80f);
            shadow.effectDistance = new Vector2(2f, -2f);
        }
    }
}
