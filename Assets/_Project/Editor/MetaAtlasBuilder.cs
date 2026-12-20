// [UNITY-SKILL:SPRITEATLAS]
// [TYPE:PREBUILD]
// Option A: Built-in Data (includeInBuild = true) for Survivor.io Meta UI (Unity 6.7 Android 2D URP)

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace SurvivorIO.Editor
{
    /// <summary>
    /// Procedural Meta UI texture generator (2x supersampled SDF vector rasterizer),
    /// Sprite TextureImporter configurator (PPU 100, 9-slice borders, Android ASTC_6x6),
    /// and strict SpriteAtlas V2 builder (MetaUIAtlas.spriteatlasv2, Option A Built-in Data).
    /// Runs automatically on build via IPreprocessBuildWithReport and exposes public static
    /// entry points for meta-scene-integrator.
    /// </summary>
    public sealed class MetaAtlasBuilder : IPreprocessBuildWithReport
    {
        public const string MetaArtFolder = "Assets/_Project/Art/Meta";
        public const string AtlasOutputFolder = "Assets/_Project/Atlases";
        public const string MetaAtlasPath = "Assets/_Project/Atlases/MetaUIAtlas.spriteatlasv2";

        public const float DefaultPixelsPerUnit = 100f;

        private const int MaxAtlasTextureSize = 2048;
        private const int AtlasPadding = 4;
        private const int DefaultIconSize = 128;
        private const int RedDotSize = 64;

        private static readonly Vector4 Border24 = new Vector4(24f, 24f, 24f, 24f);
        private static readonly Vector4 Border28 = new Vector4(28f, 28f, 28f, 28f);

        private static readonly Dictionary<string, Vector4> NineSliceBorders =
            new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase)
            {
                // Rarity Frame Borders (6)
                { "frame_common", Border24 },
                { "frame_good", Border24 },
                { "frame_better", Border24 },
                { "frame_excellent", Border24 },
                { "frame_epic", Border24 },
                { "frame_legend", Border24 },

                // 9-Sliced UI Chrome (8) — 28px border fits crisp 24-26px rounded corners cleanly
                { "meta_panel", Border28 },
                { "meta_card", Border28 },
                { "meta_btn_primary", Border28 },
                { "meta_btn_green", Border28 },
                { "meta_btn_gold", Border28 },
                { "meta_btn_red", Border28 },
                { "meta_tab_active", Border28 },
                { "meta_tab_inactive", Border28 }
            };

        private readonly struct SpriteSpec
        {
            public readonly string FileName;
            public readonly int Size;
            public readonly Action<PixelCanvas> Draw;

            public SpriteSpec(string fileName, int size, Action<PixelCanvas> draw)
            {
                FileName = fileName;
                Size = size;
                Draw = draw;
            }
        }

        private static readonly SpriteSpec[] AllSpriteSpecs =
        {
            // 1. Bottom Nav Icons (5)
            new SpriteSpec("nav_shop.png", DefaultIconSize, DrawNavShop),
            new SpriteSpec("nav_equipment.png", DefaultIconSize, DrawNavEquipment),
            new SpriteSpec("nav_battle.png", DefaultIconSize, DrawNavBattle),
            new SpriteSpec("nav_talents.png", DefaultIconSize, DrawNavTalents),
            new SpriteSpec("nav_trials.png", DefaultIconSize, DrawNavTrials),

            // 2. Top Bar & Side Icons (9)
            new SpriteSpec("icon_energy.png", DefaultIconSize, DrawIconEnergy),
            new SpriteSpec("icon_gold.png", DefaultIconSize, DrawIconGold),
            new SpriteSpec("icon_gem.png", DefaultIconSize, DrawIconGem),
            new SpriteSpec("icon_settings.png", DefaultIconSize, DrawIconSettings),
            new SpriteSpec("icon_mail.png", DefaultIconSize, DrawIconMail),
            new SpriteSpec("icon_mission.png", DefaultIconSize, DrawIconMission),
            new SpriteSpec("icon_calendar.png", DefaultIconSize, DrawIconCalendar),
            new SpriteSpec("icon_patrol.png", DefaultIconSize, DrawIconPatrol),
            new SpriteSpec("icon_ad_play.png", DefaultIconSize, DrawIconAdPlay),

            // 3. Utility & Badges (4)
            new SpriteSpec("icon_red_dot.png", RedDotSize, DrawIconRedDot),
            new SpriteSpec("icon_lock.png", DefaultIconSize, DrawIconLock),
            new SpriteSpec("icon_s_badge.png", DefaultIconSize, DrawIconSBadge),
            new SpriteSpec("icon_recycle.png", DefaultIconSize, DrawIconRecycle),

            // 4. Equipment Slot Silhouettes (6)
            new SpriteSpec("slot_weapon.png", DefaultIconSize, DrawSlotWeapon),
            new SpriteSpec("slot_necklace.png", DefaultIconSize, DrawSlotNecklace),
            new SpriteSpec("slot_gloves.png", DefaultIconSize, DrawSlotGloves),
            new SpriteSpec("slot_suit.png", DefaultIconSize, DrawSlotSuit),
            new SpriteSpec("slot_belt.png", DefaultIconSize, DrawSlotBelt),
            new SpriteSpec("slot_boots.png", DefaultIconSize, DrawSlotBoots),

            // 5. Distinct Equipment Item Icons (10)
            new SpriteSpec("eq_wpn_kunai.png", DefaultIconSize, DrawEqKunai),
            new SpriteSpec("eq_wpn_katana.png", DefaultIconSize, DrawEqKatana),
            new SpriteSpec("eq_wpn_lightchaser_s.png", DefaultIconSize, DrawEqLightchaserS),
            new SpriteSpec("eq_wpn_voidstaff.png", DefaultIconSize, DrawEqVoidstaff),
            new SpriteSpec("eq_neck_trendy.png", DefaultIconSize, DrawEqNeckTrendy),
            new SpriteSpec("eq_gloves_fingerless.png", DefaultIconSize, DrawEqGlovesFingerless),
            new SpriteSpec("eq_suit_eternal_s.png", DefaultIconSize, DrawEqSuitEternalS),
            new SpriteSpec("eq_suit_tactical.png", DefaultIconSize, DrawEqSuitTactical),
            new SpriteSpec("eq_belt_stylish.png", DefaultIconSize, DrawEqBeltStylish),
            new SpriteSpec("eq_boots_lightrunners.png", DefaultIconSize, DrawEqBootsLightrunners),

            // 6. Rarity Frame Borders (6, 9-sliced 24px border, transparent center)
            new SpriteSpec("frame_common.png", DefaultIconSize, c => DrawRarityFrame(c, Hex("#C8D2E0"), Hex("#8A96AA"), Hex("#535D6E"), false)),
            new SpriteSpec("frame_good.png", DefaultIconSize, c => DrawRarityFrame(c, Hex("#7BFF9E"), Hex("#2CD962"), Hex("#147D36"), false)),
            new SpriteSpec("frame_better.png", DefaultIconSize, c => DrawRarityFrame(c, Hex("#7CD4FF"), Hex("#2B9AFF"), Hex("#1255B8"), false)),
            new SpriteSpec("frame_excellent.png", DefaultIconSize, c => DrawRarityFrame(c, Hex("#E399FF"), Hex("#B24DFF"), Hex("#6A1BB8"), false)),
            new SpriteSpec("frame_epic.png", DefaultIconSize, c => DrawRarityFrame(c, Hex("#FFF08A"), Hex("#FFC424"), Hex("#C77406"), true)),
            new SpriteSpec("frame_legend.png", DefaultIconSize, c => DrawRarityFrame(c, Hex("#FF9A8B"), Hex("#FF384B"), Hex("#A80E22"), true)),

            // 7. Chests, Keys & Designs (7)
            new SpriteSpec("chest_army.png", DefaultIconSize, DrawChestArmy),
            new SpriteSpec("chest_edf.png", DefaultIconSize, DrawChestEdf),
            new SpriteSpec("chest_sgrade.png", DefaultIconSize, DrawChestSGrade),
            new SpriteSpec("icon_key_army.png", DefaultIconSize, DrawKeyArmy),
            new SpriteSpec("icon_key_edf.png", DefaultIconSize, DrawKeyEdf),
            new SpriteSpec("icon_key_sgrade.png", DefaultIconSize, DrawKeySGrade),
            new SpriteSpec("icon_design.png", DefaultIconSize, DrawIconDesign),

            // 8. 9-Sliced UI Chrome (8, 28px border on 128x128) — Modern Monochrome Frosted-Glass
            new SpriteSpec("meta_panel.png", DefaultIconSize, c => DrawNineSliceGlassPanel(c, 25f, isCard: false)),
            new SpriteSpec("meta_card.png", DefaultIconSize, c => DrawNineSliceGlassPanel(c, 24f, isCard: true)),
            new SpriteSpec("meta_btn_primary.png", DefaultIconSize, c => DrawNineSliceModernButton(c, Hex("#FAFAFA"), Hex("#DCDCDC"), Hex("#A6A6A6"))),
            new SpriteSpec("meta_btn_green.png", DefaultIconSize, c => DrawNineSliceModernButton(c, Hex("#F8F8F8"), Hex("#DADADA"), Hex("#A2A2A2"))),
            new SpriteSpec("meta_btn_gold.png", DefaultIconSize, c => DrawNineSliceModernButton(c, Hex("#FFFFFF"), Hex("#E2E2E2"), Hex("#ACACAC"))),
            new SpriteSpec("meta_btn_red.png", DefaultIconSize, c => DrawNineSliceModernButton(c, Hex("#F4F4F4"), Hex("#D4D4D4"), Hex("#9C9C9C"))),
            new SpriteSpec("meta_tab_active.png", DefaultIconSize, c => DrawNineSliceModernTab(c, Hex("#262932"), Hex("#1A1C23"), new Color(1f, 1f, 1f, 0.22f), Color.white, true)),
            new SpriteSpec("meta_tab_inactive.png", DefaultIconSize, c => DrawNineSliceModernTab(c, Hex("#0C0D11", 0.96f), Hex("#090A0D", 0.96f), new Color(1f, 1f, 1f, 0.09f), Color.clear, false))
        };

        private static readonly HashSet<string> ChromeFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "meta_panel.png",
            "meta_card.png",
            "meta_btn_primary.png",
            "meta_btn_green.png",
            "meta_btn_gold.png",
            "meta_btn_red.png",
            "meta_tab_active.png",
            "meta_tab_inactive.png"
        };

        public int callbackOrder => 1;

        public void OnPreprocessBuild(BuildReport report)
        {
            Debug.Log("[MetaAtlasBuilder] Running prebuild Meta UI sprite & SpriteAtlas V2 pipeline...");
            if (HasMissingTextures())
            {
                GenerateAllTextures();
            }

            ConfigureAllSpriteImporters();
            BuildMetaAtlas();
        }

        /// <summary>
        /// Generates all 55 crisp 2x-supersampled procedural Meta UI PNGs under Assets/_Project/Art/Meta/
        /// via ImageConversion.EncodeToPNG and refreshes the AssetDatabase.
        /// </summary>
        public static void GenerateAllTextures()
        {
            EnsureDirectoryExists(MetaArtFolder);

            for (int i = 0; i < AllSpriteSpecs.Length; i++)
            {
                SpriteSpec spec = AllSpriteSpecs[i];
                PixelCanvas canvas = new PixelCanvas(spec.Size * 2);
                spec.Draw(canvas);
                string outputPath = Path.Combine(MetaArtFolder, spec.FileName);
                canvas.WriteDownsampledPng(outputPath, spec.Size);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[MetaAtlasBuilder] Generated {AllSpriteSpecs.Length} procedural Meta UI PNGs in {MetaArtFolder}.");
        }

        /// <summary>
        /// Configures TextureImporter settings for all textures in Assets/_Project/Art/Meta/:
        /// Sprite (Single), PPU 100, Bilinear, mipmapEnabled=false, Clamp, 9-slice 24px borders
        /// on rarity frames and UI chrome, and Android ASTC_6x6 (maxTextureSize 2048).
        /// </summary>
        public static void ConfigureAllSpriteImporters()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            if (!AssetDatabase.IsValidFolder(MetaArtFolder))
            {
                Debug.LogWarning($"[MetaAtlasBuilder] Meta art folder not found: {MetaArtFolder}");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { MetaArtFolder });
            int configuredCount = 0;

            try
            {
                AssetDatabase.StartAssetEditing();

                foreach (string guid in guids)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    if (!IsValidProjectAsset(assetPath))
                    {
                        continue;
                    }

                    TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null)
                    {
                        continue;
                    }

                    string fileName = Path.GetFileNameWithoutExtension(assetPath);
                    Vector4 targetBorder = NineSliceBorders.TryGetValue(fileName, out Vector4 border)
                        ? border
                        : Vector4.zero;

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = DefaultPixelsPerUnit;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.mipmapEnabled = false;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.alphaIsTransparency = true;
                    importer.sRGBTexture = true;
                    importer.spriteBorder = targetBorder;

                    TextureImporterPlatformSettings androidSettings = new TextureImporterPlatformSettings
                    {
                        name = "Android",
                        overridden = true,
                        maxTextureSize = MaxAtlasTextureSize,
                        format = TextureImporterFormat.ASTC_6x6
                    };
                    importer.SetPlatformTextureSettings(androidSettings);

                    importer.SaveAndReimport();
                    configuredCount++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[MetaAtlasBuilder] Configured {configuredCount} Meta sprite TextureImporters (PPU={DefaultPixelsPerUnit}, Android ASTC_6x6).");
        }

        /// <summary>
        /// Enables SpritePackerMode.SpriteAtlasV2, confirms it took, and builds/updates
        /// Assets/_Project/Atlases/MetaUIAtlas.spriteatlasv2 using the strict V2 two-step workflow:
        /// SpriteAtlasAsset -> Save -> ImportAsset -> SpriteAtlasImporter -> SaveAndReimport.
        /// </summary>
        public static void BuildMetaAtlas()
        {
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            SpritePackerMode verifiedMode = EditorSettings.spritePackerMode;
            if (verifiedMode == SpritePackerMode.Disabled)
            {
                Debug.LogError("[MetaAtlasBuilder] Failed to enable SpriteAtlasV2 packer mode; EditorSettings.spritePackerMode is still Disabled.");
            }
            else
            {
                Debug.Log($"[MetaAtlasBuilder] Confirmed EditorSettings.spritePackerMode = {verifiedMode}");
            }

            EnsureDirectoryExists(AtlasOutputFolder);

            if (!AssetDatabase.IsValidFolder(MetaArtFolder))
            {
                Debug.LogWarning($"[MetaAtlasBuilder] Meta art folder not found: {MetaArtFolder}");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { MetaArtFolder });
            UnityEngine.Object[] sprites = guids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(IsValidProjectAsset)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .Select(path => AssetDatabase.LoadAssetAtPath<Sprite>(path))
                .Where(sprite => sprite != null)
                .Cast<UnityEngine.Object>()
                .ToArray();

            if (sprites.Length == 0)
            {
                Debug.LogWarning($"[MetaAtlasBuilder] No sprites found in {MetaArtFolder}; skipping {MetaAtlasPath}.");
                return;
            }

            // Step 1: Author packables on SpriteAtlasAsset (editor-only)
            SpriteAtlasAsset atlasAsset = null;
            if (File.Exists(MetaAtlasPath))
            {
                atlasAsset = SpriteAtlasAsset.Load(MetaAtlasPath);
                if (atlasAsset != null)
                {
                    SpriteAtlas existingRuntimeAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(MetaAtlasPath);
                    if (existingRuntimeAtlas != null)
                    {
                        UnityEngine.Object[] existingPackables = existingRuntimeAtlas.GetPackables();
                        if (existingPackables != null && existingPackables.Length > 0)
                        {
                            atlasAsset.Remove(existingPackables);
                        }
                    }
                }
            }

            if (atlasAsset == null)
            {
                atlasAsset = new SpriteAtlasAsset();
                EnsureDirectoryExists(Path.GetDirectoryName(MetaAtlasPath));
            }

            atlasAsset.Add(sprites);
            SpriteAtlasAsset.Save(atlasAsset, MetaAtlasPath);
            AssetDatabase.ImportAsset(MetaAtlasPath, ImportAssetOptions.ForceUpdate);

            // Step 2: Configure all settings via SpriteAtlasImporter (never deprecated SpriteAtlasAsset setters)
            SpriteAtlasImporter importer = AssetImporter.GetAtPath(MetaAtlasPath) as SpriteAtlasImporter;
            if (importer == null)
            {
                Debug.LogError($"[MetaAtlasBuilder] Could not obtain SpriteAtlasImporter at {MetaAtlasPath}");
                return;
            }

            SpriteAtlasPackingSettings packingSettings = importer.packingSettings;
            packingSettings.padding = AtlasPadding;
            packingSettings.enableTightPacking = false;
            packingSettings.enableRotation = false;
            packingSettings.enableAlphaDilation = true;
            importer.packingSettings = packingSettings;

            SpriteAtlasTextureSettings textureSettings = importer.textureSettings;
            textureSettings.filterMode = FilterMode.Bilinear;
            textureSettings.generateMipMaps = false;
            textureSettings.sRGB = true;
            importer.textureSettings = textureSettings;

            TextureImporterPlatformSettings androidSettings = new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = MaxAtlasTextureSize,
                format = TextureImporterFormat.ASTC_6x6
            };
            importer.SetPlatformSettings(androidSettings);

            importer.includeInBuild = true;
            importer.SaveAndReimport();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log($"[MetaAtlasBuilder] Built '{MetaAtlasPath}' with {sprites.Length} sprites (tightPacking=false, rotation=false, padding={AtlasPadding}, includeInBuild=true, Android ASTC_6x6).");
        }

        /// <summary>
        /// Force-regenerates ONLY the 8 UI chrome textures (panels, cards, buttons, tabs) while keeping
        /// all character/enemy/item/chest icons intact. Any missing non-chrome textures are generated only if absent.
        /// </summary>
        public static void GenerateChromeTextures()
        {
            EnsureDirectoryExists(MetaArtFolder);

            int chromeCount = 0;
            int missingRestored = 0;
            for (int i = 0; i < AllSpriteSpecs.Length; i++)
            {
                SpriteSpec spec = AllSpriteSpecs[i];
                string outputPath = Path.Combine(MetaArtFolder, spec.FileName);
                bool isChrome = ChromeFileNames.Contains(spec.FileName);
                if (!isChrome && File.Exists(outputPath))
                {
                    continue;
                }

                PixelCanvas canvas = new PixelCanvas(spec.Size * 2);
                spec.Draw(canvas);
                canvas.WriteDownsampledPng(outputPath, spec.Size);
                if (isChrome)
                {
                    chromeCount++;
                }
                else
                {
                    missingRestored++;
                }
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[MetaAtlasBuilder] Force-regenerated {chromeCount} modern UI chrome PNGs (restored {missingRestored} missing icons) in {MetaArtFolder}.");
        }

        /// <summary>
        /// Full entry point for meta-scene-integrator:
        /// GenerateChromeTextures -> ConfigureAllSpriteImporters -> BuildMetaAtlas -> SpriteAtlasUtility.PackAtlases preview verification.
        /// Returns a structured status summary string.
        /// </summary>
        public static string BuildAll()
        {
            GenerateChromeTextures();
            ConfigureAllSpriteImporters();
            BuildMetaAtlas();

            SpritePackerMode packerMode = EditorSettings.spritePackerMode;
            SpriteAtlas metaAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(MetaAtlasPath);
            if (metaAtlas == null)
            {
                string failSummary = $"[MetaAtlasBuilder] ERROR: Failed to load {MetaAtlasPath} after build. packerMode={packerMode}";
                Debug.LogError(failSummary);
                return failSummary;
            }

            SpriteAtlasUtility.PackAtlases(
                new[] { metaAtlas },
                EditorUserBuildSettings.activeBuildTarget,
                false);

            Sprite sampleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(MetaArtFolder + "/nav_battle.png");
            bool canBindSample = sampleSprite != null && metaAtlas.CanBindTo(sampleSprite);

            string summary =
                $"MetaAtlasBuilder.BuildAll OK | generated={AllSpriteSpecs.Length} | atlas={MetaAtlasPath} | spriteCount={metaAtlas.spriteCount} | canBind(nav_battle)={canBindSample} | packerMode={packerMode} | includeInBuild=true | android=ASTC_6x6";
            Debug.Log("[MetaAtlasBuilder] " + summary);
            return summary;
        }

        private static bool HasMissingTextures()
        {
            if (!Directory.Exists(MetaArtFolder))
            {
                return true;
            }

            for (int i = 0; i < AllSpriteSpecs.Length; i++)
            {
                if (!File.Exists(Path.Combine(MetaArtFolder, AllSpriteSpecs[i].FileName)))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsValidProjectAsset(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath)
                   && assetPath.StartsWith("Assets/", StringComparison.Ordinal)
                   && !assetPath.Contains("/Packages/");
        }

        private static void EnsureDirectoryExists(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath))
            {
                return;
            }

            if (!Directory.Exists(relativePath))
            {
                Directory.CreateDirectory(relativePath);
            }
        }

        // =====================================================================
        // COLOR UTILITIES
        // =====================================================================

        private static readonly Color OutlineDark = new Color(0.06f, 0.08f, 0.13f, 1f);
        private static readonly Color White = Color.white;

        private static Color Hex(string hex, float alpha = 1f)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c))
            {
                c.a = alpha;
                return c;
            }

            return new Color(1f, 0f, 1f, alpha);
        }

        private static Color Darken(Color c, float factor)
        {
            return new Color(c.r * factor, c.g * factor, c.b * factor, c.a);
        }

        private static Color Lighten(Color c, float amount)
        {
            return new Color(
                Mathf.Lerp(c.r, 1f, amount),
                Mathf.Lerp(c.g, 1f, amount),
                Mathf.Lerp(c.b, 1f, amount),
                c.a);
        }

        private static Color WithAlpha(Color c, float alpha)
        {
            return new Color(c.r, c.g, c.b, alpha);
        }

        // =====================================================================
        // 2X SUPERSAMPLED SDF VECTOR CANVAS
        // =====================================================================

        private sealed class PixelCanvas
        {
            public readonly int Size;
            public readonly float PixelStep;
            private readonly Color[] _buffer;

            public PixelCanvas(int size)
            {
                Size = size;
                PixelStep = 2f / size;
                _buffer = new Color[size * size];
            }

            public void BlendPixel(int x, int y, Color src)
            {
                if (src.a <= 0.0005f)
                {
                    return;
                }

                int idx = y * Size + x;
                Color dst = _buffer[idx];
                float invA = 1f - src.a;
                float outA = src.a + dst.a * invA;

                if (outA <= 0.0005f)
                {
                    _buffer[idx] = Color.clear;
                    return;
                }

                float r = (src.r * src.a + dst.r * dst.a * invA) / outA;
                float g = (src.g * src.a + dst.g * dst.a * invA) / outA;
                float b = (src.b * src.a + dst.b * dst.a * invA) / outA;
                _buffer[idx] = new Color(r, g, b, outA);
            }

            public void SetPixelRaw(int x, int y, Color c)
            {
                _buffer[y * Size + x] = c;
            }

            public Color GetPixelRaw(int x, int y)
            {
                return _buffer[y * Size + x];
            }

            public void ForEachPixel(Func<Vector2, Color> shader)
            {
                float inv = 2f / Size;
                for (int y = 0; y < Size; y++)
                {
                    float ny = (y + 0.5f) * inv - 1f;
                    for (int x = 0; x < Size; x++)
                    {
                        float nx = (x + 0.5f) * inv - 1f;
                        Color c = shader(new Vector2(nx, ny));
                        if (c.a > 0.0005f)
                        {
                            BlendPixel(x, y, c);
                        }
                    }
                }
            }

            /// <summary>
            /// Paints an SDF shape with bold dark outline, vertical gradient, bevel lighting, and subtle specular sheen.
            /// </summary>
            public void PaintShape(
                Func<Vector2, float> sdf,
                Color topColor,
                Color bottomColor,
                Color outlineColor,
                float outlineWidth = 0.048f,
                float bevelAmount = 0.24f,
                float specStrength = 0.22f)
            {
                float aa = PixelStep * 1.15f;
                float eps = PixelStep * 1.5f;

                ForEachPixel(p =>
                {
                    float d = sdf(p);
                    if (d > outlineWidth + aa)
                    {
                        return Color.clear;
                    }

                    float outerAlpha = 1f - SmoothStep(outlineWidth - aa, outlineWidth + aa, d);
                    if (outerAlpha <= 0.001f)
                    {
                        return Color.clear;
                    }

                    if (d > aa)
                    {
                        return WithAlpha(outlineColor, outlineColor.a * outerAlpha);
                    }

                    // Fill shading
                    float tGrad = Mathf.Clamp01(p.y * 0.65f + 0.52f);
                    Color fill = Color.Lerp(bottomColor, topColor, tGrad);

                    if (bevelAmount > 0.001f || specStrength > 0.001f)
                    {
                        float gx = sdf(new Vector2(p.x + eps, p.y)) - sdf(new Vector2(p.x - eps, p.y));
                        float gy = sdf(new Vector2(p.x, p.y + eps)) - sdf(new Vector2(p.x, p.y - eps));
                        float len = Mathf.Sqrt(gx * gx + gy * gy) + 1e-5f;
                        float nx = gx / len;
                        float ny = gy / len;

                        // Rim bevel strongest near interior boundary
                        float edgeWeight = 1f - SmoothStep(-0.18f, -0.01f, -d);
                        float rimFactor = Mathf.Clamp01(1f - Mathf.Clamp01(-d / 0.14f));
                        float lightDot = (-nx * 0.45f + ny * 0.89f);

                        if (lightDot > 0f)
                        {
                            fill = Lighten(fill, lightDot * bevelAmount * (0.45f + 0.55f * rimFactor));
                        }
                        else
                        {
                            fill = Darken(fill, 1f + lightDot * bevelAmount * 0.75f * (0.4f + 0.6f * rimFactor));
                        }

                        // Top-left glossy highlight band
                        if (specStrength > 0.001f)
                        {
                            float specBand = SmoothStep(0.15f, 0.72f, ny * 0.75f - nx * 0.45f) *
                                             (1f - SmoothStep(0.02f, 0.12f, Mathf.Abs(-d - 0.045f)));
                            float softGloss = SmoothStep(0.05f, 0.55f, p.y - p.x * 0.25f) * (1f - edgeWeight * 0.4f) * 0.35f;
                            fill = Lighten(fill, Mathf.Clamp01((specBand + softGloss) * specStrength));
                        }
                    }

                    // Blend fill onto outline smoothly across d in [-aa, aa]
                    float fillMask = 1f - SmoothStep(-aa, aa, d);
                    Color combined = Color.Lerp(outlineColor, fill, fillMask);
                    combined.a = Mathf.Lerp(outlineColor.a, fill.a, fillMask) * outerAlpha;
                    return combined;
                });
            }

            public void PaintFlat(Func<Vector2, float> sdf, Color color)
            {
                float aa = PixelStep * 1.15f;
                ForEachPixel(p =>
                {
                    float d = sdf(p);
                    if (d > aa)
                    {
                        return Color.clear;
                    }

                    float alpha = 1f - SmoothStep(-aa, aa, d);
                    return WithAlpha(color, color.a * alpha);
                });
            }

            public void PaintGlow(Func<Vector2, float> sdf, Color glowColor, float radius, float intensity)
            {
                ForEachPixel(p =>
                {
                    float d = sdf(p);
                    if (d > radius)
                    {
                        return Color.clear;
                    }

                    float falloff = 1f - Mathf.Clamp01(Mathf.Max(0f, d) / radius);
                    falloff = falloff * falloff * intensity;
                    return WithAlpha(glowColor, glowColor.a * falloff);
                });
            }

            public void PaintSparkle(Vector2 center, float size, Color color)
            {
                ForEachPixel(p =>
                {
                    Vector2 q = p - center;
                    float ax = Mathf.Abs(q.x);
                    float ay = Mathf.Abs(q.y);
                    float dCross = Mathf.Min(
                        Mathf.Max(ax / size, ay / (size * 0.22f)),
                        Mathf.Max(ay / size, ax / (size * 0.22f)));
                    float dCore = q.magnitude / (size * 0.32f);
                    float d = Mathf.Min(dCross, dCore);
                    if (d > 1.05f)
                    {
                        return Color.clear;
                    }

                    float a = 1f - SmoothStep(0.45f, 1.02f, d);
                    return WithAlpha(color, color.a * a);
                });
            }

            public void WriteDownsampledPng(string outputPath, int targetSize)
            {
                int scale = Size / targetSize;
                Color32[] pixels = new Color32[targetSize * targetSize];

                for (int ty = 0; ty < targetSize; ty++)
                {
                    for (int tx = 0; tx < targetSize; tx++)
                    {
                        float sumR = 0f;
                        float sumG = 0f;
                        float sumB = 0f;
                        float sumA = 0f;
                        float samples = scale * scale;

                        for (int sy = 0; sy < scale; sy++)
                        {
                            int y = ty * scale + sy;
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int x = tx * scale + sx;
                                Color c = _buffer[y * Size + x];
                                sumR += c.r * c.a;
                                sumG += c.g * c.a;
                                sumB += c.b * c.a;
                                sumA += c.a;
                            }
                        }

                        float avgA = sumA / samples;
                        Color finalColor;
                        if (sumA > 0.0005f)
                        {
                            finalColor = new Color(
                                Mathf.Clamp01(sumR / sumA),
                                Mathf.Clamp01(sumG / sumA),
                                Mathf.Clamp01(sumB / sumA),
                                Mathf.Clamp01(avgA));
                        }
                        else
                        {
                            finalColor = Color.clear;
                        }

                        pixels[ty * targetSize + tx] = finalColor;
                    }
                }

                Texture2D tex = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
                tex.SetPixels32(pixels);
                tex.Apply(false, false);

                byte[] pngBytes = ImageConversion.EncodeToPNG(tex);
                UnityEngine.Object.DestroyImmediate(tex);

                EnsureDirectoryExists(Path.GetDirectoryName(outputPath));
                File.WriteAllBytes(outputPath, pngBytes);
            }
        }

        // =====================================================================
        // SDF GEOMETRY PRIMITIVES
        // =====================================================================

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static float SmoothUnion(float d1, float d2, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (d2 - d1) / k);
            return Mathf.Lerp(d2, d1, h) - k * h * (1f - h);
        }

        private static Vector2 Rot(Vector2 p, Vector2 pivot, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad);
            float sn = Mathf.Sin(rad);
            Vector2 q = p - pivot;
            return new Vector2(q.x * cs - q.y * sn, q.x * sn + q.y * cs) + pivot;
        }

        private static float SdCircle(Vector2 p, Vector2 c, float r)
        {
            return (p - c).magnitude - r;
        }

        private static float SdEllipse(Vector2 p, Vector2 c, Vector2 r)
        {
            Vector2 q = p - c;
            float k0 = new Vector2(q.x / r.x, q.y / r.y).magnitude;
            if (k0 < 1e-5f)
            {
                return -Mathf.Min(r.x, r.y);
            }

            float k1 = new Vector2(q.x / (r.x * r.x), q.y / (r.y * r.y)).magnitude;
            return k0 * (k0 - 1f) / k1;
        }

        private static float SdBox(Vector2 p, Vector2 c, Vector2 halfSize)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - c.x) - halfSize.x, Mathf.Abs(p.y - c.y) - halfSize.y);
            float outside = new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude;
            float inside = Mathf.Min(Mathf.Max(d.x, d.y), 0f);
            return outside + inside;
        }

        private static float SdRoundedBox(Vector2 p, Vector2 c, Vector2 halfSize, float radius)
        {
            Vector2 inner = new Vector2(Mathf.Max(0.001f, halfSize.x - radius), Mathf.Max(0.001f, halfSize.y - radius));
            return SdBox(p, c, inner) - radius;
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float denom = Vector2.Dot(ba, ba);
            float h = denom > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
            return (pa - ba * h).magnitude;
        }

        private static float SdCapsule(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            return SdSegment(p, a, b) - r;
        }

        private static float SdTaperedCapsule(Vector2 p, Vector2 a, Vector2 b, float r1, float r2)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float denom = Vector2.Dot(ba, ba);
            float h = denom > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
            float r = Mathf.Lerp(r1, r2, h);
            return (pa - ba * h).magnitude - r;
        }

        private static float SdTriangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0;
            Vector2 e1 = p2 - p1;
            Vector2 e2 = p0 - p2;
            Vector2 v0 = p - p0;
            Vector2 v1 = p - p1;
            Vector2 v2 = p - p2;

            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Mathf.Max(1e-6f, Vector2.Dot(e0, e0)));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Mathf.Max(1e-6f, Vector2.Dot(e1, e1)));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Mathf.Max(1e-6f, Vector2.Dot(e2, e2)));

            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d0 = new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x));
            Vector2 d1 = new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x));
            Vector2 d2 = new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x));

            float minDistSq = Mathf.Min(d0.x, Mathf.Min(d1.x, d2.x));
            float minCross = Mathf.Min(d0.y, Mathf.Min(d1.y, d2.y));
            return -Mathf.Sqrt(minDistSq) * Mathf.Sign(minCross);
        }

        private static float SdQuad(Vector2 p, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            return Mathf.Min(SdTriangle(p, a, b, c), SdTriangle(p, a, c, d));
        }

        private static float SdPolygon(Vector2 p, Vector2 center, float radius, int sides, float rotDeg)
        {
            Vector2 q = Rot(p, center, -rotDeg) - center;
            float angle = Mathf.Atan2(q.y, q.x);
            float halfSector = Mathf.PI / sides;
            float a = Mathf.Abs(Mathf.Repeat(angle + halfSector, halfSector * 2f) - halfSector);
            Vector2 pt = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * q.magnitude;
            float apothem = radius * Mathf.Cos(halfSector);
            float halfEdge = radius * Mathf.Sin(halfSector);
            if (pt.x <= apothem)
            {
                return pt.x - apothem;
            }

            Vector2 outside = new Vector2(pt.x - apothem, Mathf.Max(0f, pt.y - halfEdge));
            return outside.magnitude;
        }

        private static float SdStar5(Vector2 p, Vector2 center, float outerR, float innerR)
        {
            Vector2 q = p - center;
            float angle = Mathf.Atan2(q.y, q.x) - Mathf.PI * 0.5f;
            float sector = (Mathf.PI * 2f) / 5f;
            float halfSector = sector * 0.5f;
            float a = Mathf.Abs(Mathf.Repeat(angle + halfSector, sector) - halfSector);
            Vector2 pt = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * q.magnitude;
            Vector2 vOuter = new Vector2(outerR, 0f);
            Vector2 vInner = new Vector2(Mathf.Cos(halfSector), Mathf.Sin(halfSector)) * innerR;
            float dist = SdSegment(pt, vOuter, vInner);
            Vector2 e = vInner - vOuter;
            Vector2 v = pt - vOuter;
            float cross = e.x * v.y - e.y * v.x;
            return cross >= 0f ? -dist : dist;
        }

        private static float SdArc(Vector2 p, Vector2 center, float radius, float centerDeg, float halfApertureDeg, float thickness)
        {
            Vector2 q = Rot(p, center, -centerDeg) - center;
            q.y = Mathf.Abs(q.y);
            float ap = halfApertureDeg * Mathf.Deg2Rad;
            Vector2 sc = new Vector2(Mathf.Cos(ap), Mathf.Sin(ap));
            if (sc.y * q.x < sc.x * q.y)
            {
                return (q - sc * radius).magnitude - thickness;
            }

            return Mathf.Abs(q.magnitude - radius) - thickness;
        }

        private static float SdShield(Vector2 p, Vector2 c, float w, float h)
        {
            Vector2 q = p - c;
            float topPart = SdRoundedBox(q, new Vector2(0f, h * 0.28f), new Vector2(w, h * 0.55f), w * 0.22f);
            float botTri = SdTriangle(
                q,
                new Vector2(-w * 0.96f, h * 0.05f),
                new Vector2(w * 0.96f, h * 0.05f),
                new Vector2(0f, -h * 0.98f));
            return SmoothUnion(topPart, botTri, 0.08f);
        }

        // =====================================================================
        // 1. BOTTOM NAV ICONS (5)
        // =====================================================================

        private static void DrawNavShop(PixelCanvas c)
        {
            // Storefront body
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.22f), new Vector2(0.62f, 0.44f), 0.10f),
                Hex("#4269A8"), Hex("#243A66"), OutlineDark, 0.052f);

            // Warm glowing display window
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(-0.18f, -0.24f), new Vector2(0.24f, 0.20f), 0.06f),
                Hex("#8DF0FF"), Hex("#349CE8"), OutlineDark, 0.032f, 0.2f, 0.35f);

            // Doorway / gold coin crate
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0.28f, -0.34f), new Vector2(0.16f, 0.28f), 0.05f),
                Hex("#FFD954"), Hex("#D67D0E"), OutlineDark, 0.032f);

            // Striped awning scallops across top
            float awningY = 0.32f;
            c.PaintShape(
                p => SdQuad(p,
                    new Vector2(-0.76f, awningY - 0.16f),
                    new Vector2(0.76f, awningY - 0.16f),
                    new Vector2(0.64f, awningY + 0.36f),
                    new Vector2(-0.64f, awningY + 0.36f)),
                Hex("#FF5468"), Hex("#C71C34"), OutlineDark, 0.052f);

            // Crisp cream-white awning stripes
            for (int i = -1; i <= 1; i += 2)
            {
                float xOff = i * 0.26f;
                c.PaintFlat(
                    p =>
                    {
                        float awningMask = SdQuad(p,
                            new Vector2(-0.72f, awningY - 0.14f),
                            new Vector2(0.72f, awningY - 0.14f),
                            new Vector2(0.61f, awningY + 0.33f),
                            new Vector2(-0.61f, awningY + 0.33f));
                        float stripe = SdBox(p, new Vector2(xOff, awningY + 0.10f), new Vector2(0.11f, 0.28f));
                        return Mathf.Max(awningMask, stripe);
                    },
                    Hex("#FFF4DC"));
            }

            // Awning scalloped fringe circles
            for (int i = 0; i < 5; i++)
            {
                float sx = -0.58f + i * 0.29f;
                bool isRed = (i % 2 == 0);
                c.PaintShape(
                    p => SdCircle(p, new Vector2(sx, awningY - 0.17f), 0.14f),
                    isRed ? Hex("#FF5C6E") : Hex("#FFF6E5"),
                    isRed ? Hex("#BD1A30") : Hex("#D6CBB8"),
                    OutlineDark, 0.036f, 0.18f, 0.15f);
            }

            c.PaintSparkle(new Vector2(-0.26f, -0.14f), 0.12f, WithAlpha(White, 0.9f));
        }

        private static void DrawNavEquipment(PixelCanvas c)
        {
            // Diagonal sword behind armor
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 42f);
                    float blade = SdQuad(q,
                        new Vector2(-0.08f, -0.10f),
                        new Vector2(0.08f, -0.10f),
                        new Vector2(0.06f, 0.72f),
                        new Vector2(-0.06f, 0.72f));
                    float tip = SdTriangle(q, new Vector2(-0.07f, 0.70f), new Vector2(0.07f, 0.70f), new Vector2(0f, 0.92f));
                    float guard = SdRoundedBox(q, new Vector2(0f, -0.14f), new Vector2(0.24f, 0.06f), 0.02f);
                    float grip = SdCapsule(q, new Vector2(0f, -0.18f), new Vector2(0f, -0.52f), 0.055f);
                    return Mathf.Min(Mathf.Min(blade, tip), Mathf.Min(guard, grip));
                },
                Hex("#E8F5FF"), Hex("#7BA6D6"), OutlineDark, 0.048f);

            // Heroic chestplate armor foreground
            c.PaintShape(
                p =>
                {
                    float torso = SdRoundedBox(p, new Vector2(0f, -0.10f), new Vector2(0.42f, 0.44f), 0.12f);
                    float shoulderL = SdRoundedBox(p, new Vector2(-0.46f, 0.18f), new Vector2(0.22f, 0.18f), 0.10f);
                    float shoulderR = SdRoundedBox(p, new Vector2(0.46f, 0.18f), new Vector2(0.22f, 0.18f), 0.10f);
                    float neckCut = SdCircle(p, new Vector2(0f, 0.42f), 0.20f);
                    float body = SmoothUnion(torso, Mathf.Min(shoulderL, shoulderR), 0.06f);
                    return Mathf.Max(body, -neckCut);
                },
                Hex("#5CC8FF"), Hex("#1E57B5"), OutlineDark, 0.052f, 0.28f, 0.28f);

            // Golden belt & chest trim
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.34f), new Vector2(0.38f, 0.08f), 0.03f),
                Hex("#FFE159"), Hex("#C97B0C"), OutlineDark, 0.032f);
            c.PaintShape(
                p => SdPolygon(p, new Vector2(0f, 0.02f), 0.15f, 4, 45f),
                Hex("#FFE875"), Hex("#DE8F12"), OutlineDark, 0.030f);
        }

        private static void DrawNavBattle(PixelCanvas c)
        {
            // Crossed twin swords
            for (int side = -1; side <= 1; side += 2)
            {
                float angle = side * 40f;
                c.PaintShape(
                    p =>
                    {
                        Vector2 q = Rot(p, new Vector2(0f, -0.02f), angle);
                        float blade = SdQuad(q,
                            new Vector2(-0.08f, -0.20f),
                            new Vector2(0.08f, -0.20f),
                            new Vector2(0.07f, 0.66f),
                            new Vector2(-0.07f, 0.66f));
                        float tip = SdTriangle(q, new Vector2(-0.075f, 0.64f), new Vector2(0.075f, 0.64f), new Vector2(0f, 0.88f));
                        float guard = SdRoundedBox(q, new Vector2(0f, -0.24f), new Vector2(0.22f, 0.055f), 0.02f);
                        float grip = SdCapsule(q, new Vector2(0f, -0.28f), new Vector2(0f, -0.64f), 0.055f);
                        float pommel = SdCircle(q, new Vector2(0f, -0.68f), 0.085f);
                        return Mathf.Min(Mathf.Min(blade, tip), Mathf.Min(guard, Mathf.Min(grip, pommel)));
                    },
                    Hex("#F2FAFF"), Hex("#8AA5C4"), OutlineDark, 0.048f, 0.25f, 0.30f);
            }

            // Fiery orange/gold battle shield emblem in center
            c.PaintShape(
                p => SdShield(p, new Vector2(0f, -0.02f), 0.44f, 0.54f),
                Hex("#FFB833"), Hex("#E04514"), OutlineDark, 0.052f, 0.28f, 0.30f);

            // Inner flame/star emblem
            c.PaintShape(
                p => SdStar5(p, new Vector2(0f, 0.04f), 0.24f, 0.10f),
                Hex("#FFF7B2"), Hex("#FFD026"), OutlineDark, 0.028f, 0.15f, 0.3f);
        }

        private static void DrawNavTalents(PixelCanvas c)
        {
            c.PaintGlow(p => SdCircle(p, Vector2.zero, 0.40f), Hex("#FFD038"), 0.55f, 0.35f);

            // Triple rising golden upgrade chevrons
            float[] ys = { -0.42f, -0.04f, 0.34f };
            float[] widths = { 0.48f, 0.56f, 0.64f };
            for (int i = 0; i < 3; i++)
            {
                float cy = ys[i];
                float w = widths[i];
                c.PaintShape(
                    p =>
                    {
                        float left = SdCapsule(p, new Vector2(-w, cy - 0.18f), new Vector2(0f, cy + 0.16f), 0.095f);
                        float right = SdCapsule(p, new Vector2(w, cy - 0.18f), new Vector2(0f, cy + 0.16f), 0.095f);
                        return Mathf.Min(left, right);
                    },
                    Hex("#FFF078"), Hex("#EB8909"), OutlineDark, 0.048f, 0.26f, 0.32f);
            }

            c.PaintSparkle(new Vector2(-0.56f, 0.54f), 0.20f, Hex("#FFF8C2"));
            c.PaintSparkle(new Vector2(0.58f, 0.18f), 0.16f, Hex("#FFF8C2"));
        }

        private static void DrawNavTrials(PixelCanvas c)
        {
            // Crowned royal-purple & gold trial skull/trophy crest
            c.PaintShape(
                p =>
                {
                    float baseBar = SdRoundedBox(p, new Vector2(0f, 0.32f), new Vector2(0.46f, 0.14f), 0.05f);
                    float spL = SdTriangle(p, new Vector2(-0.46f, 0.34f), new Vector2(-0.18f, 0.34f), new Vector2(-0.42f, 0.78f));
                    float spC = SdTriangle(p, new Vector2(-0.22f, 0.34f), new Vector2(0.22f, 0.34f), new Vector2(0f, 0.86f));
                    float spR = SdTriangle(p, new Vector2(0.18f, 0.34f), new Vector2(0.46f, 0.34f), new Vector2(0.42f, 0.78f));
                    return Mathf.Min(baseBar, Mathf.Min(spC, Mathf.Min(spL, spR)));
                },
                Hex("#FFE866"), Hex("#D47B0A"), OutlineDark, 0.048f);

            // Stylized arena skull badge below crown
            c.PaintShape(
                p =>
                {
                    float cranium = SdEllipse(p, new Vector2(0f, -0.06f), new Vector2(0.46f, 0.38f));
                    float jaw = SdRoundedBox(p, new Vector2(0f, -0.44f), new Vector2(0.26f, 0.22f), 0.08f);
                    return SmoothUnion(cranium, jaw, 0.08f);
                },
                Hex("#D596FF"), Hex("#7D2ECC"), OutlineDark, 0.052f, 0.26f, 0.28f);

            // Glowing golden eyes & nose
            c.PaintShape(p => SdEllipse(p, new Vector2(-0.17f, -0.08f), new Vector2(0.11f, 0.12f)), Hex("#FFF48A"), Hex("#FF9E1A"), OutlineDark, 0.032f);
            c.PaintShape(p => SdEllipse(p, new Vector2(0.17f, -0.08f), new Vector2(0.11f, 0.12f)), Hex("#FFF48A"), Hex("#FF9E1A"), OutlineDark, 0.032f);
            c.PaintFlat(p => SdTriangle(p, new Vector2(-0.06f, -0.32f), new Vector2(0.06f, -0.32f), new Vector2(0f, -0.18f)), OutlineDark);
        }

        // =====================================================================
        // 2. TOP BAR & SIDE ICONS (9)
        // =====================================================================

        private static void DrawIconEnergy(PixelCanvas c)
        {
            c.PaintGlow(p => SdCircle(p, Vector2.zero, 0.42f), Hex("#FFD838"), 0.45f, 0.30f);

            // Classic crisp lightning bolt from two welded quads/triangles
            c.PaintShape(
                p =>
                {
                    float upper = SdQuad(p,
                        new Vector2(-0.34f, -0.02f),
                        new Vector2(0.16f, -0.02f),
                        new Vector2(0.26f, 0.80f),
                        new Vector2(-0.14f, 0.80f));
                    float lower = SdTriangle(p,
                        new Vector2(-0.08f, 0.10f),
                        new Vector2(0.42f, 0.10f),
                        new Vector2(-0.24f, -0.82f));
                    return Mathf.Min(upper, lower);
                },
                Hex("#FFF57A"), Hex("#FF9500"), OutlineDark, 0.056f, 0.26f, 0.35f);

            // Bright white-yellow inner lightning streak
            c.PaintFlat(
                p => SdCapsule(p, new Vector2(0.04f, 0.62f), new Vector2(-0.14f, 0.12f), 0.045f),
                WithAlpha(White, 0.72f));
        }

        private static void DrawIconGold(PixelCanvas c)
        {
            // Thick bottom rim shadow for 3D coin feel
            c.PaintShape(
                p => SdCircle(p, new Vector2(0f, -0.06f), 0.74f),
                Hex("#D9820B"), Hex("#8C4800"), OutlineDark, 0.054f, 0.15f, 0.10f);

            // Front face of gold coin
            c.PaintShape(
                p => SdCircle(p, new Vector2(0f, 0.02f), 0.72f),
                Hex("#FFF17A"), Hex("#F09B0A"), OutlineDark, 0.052f, 0.28f, 0.32f);

            // Recessed inner ring
            c.PaintShape(
                p => SdCircle(p, new Vector2(0f, 0.02f), 0.54f),
                Hex("#E8920C"), Hex("#FFD747"), Hex("#AD5D00"), 0.028f, 0.15f, 0.12f);

            // Embossed center star
            c.PaintShape(
                p => SdStar5(p, new Vector2(0f, 0.02f), 0.34f, 0.15f),
                Hex("#FFF9BA"), Hex("#F5A614"), Hex("#995200"), 0.026f, 0.20f, 0.35f);

            c.PaintSparkle(new Vector2(-0.42f, 0.46f), 0.18f, WithAlpha(White, 0.92f));
        }

        private static void DrawIconGem(PixelCanvas c)
        {
            c.PaintGlow(p => SdCircle(p, Vector2.zero, 0.45f), Hex("#FF59E6"), 0.45f, 0.30f);

            // Outer diamond silhouette (classic brilliant-cut gem)
            Func<Vector2, float> gemOuter = p =>
            {
                float crown = SdQuad(p,
                    new Vector2(-0.76f, 0.16f),
                    new Vector2(0.76f, 0.16f),
                    new Vector2(0.46f, 0.66f),
                    new Vector2(-0.46f, 0.66f));
                float pavilion = SdTriangle(p,
                    new Vector2(-0.76f, 0.18f),
                    new Vector2(0.76f, 0.18f),
                    new Vector2(0f, -0.78f));
                return Mathf.Min(crown, pavilion);
            };

            c.PaintShape(gemOuter, Hex("#FF69F0"), Hex("#8A18C4"), OutlineDark, 0.056f, 0.22f, 0.25f);

            // Prismatic facet highlights (cyan & bright pink facets)
            c.PaintFlat(
                p => SdQuad(p, new Vector2(-0.34f, 0.18f), new Vector2(0.34f, 0.18f), new Vector2(0.24f, 0.58f), new Vector2(-0.24f, 0.58f)),
                Hex("#A8F7FF", 0.72f));
            c.PaintFlat(
                p => SdTriangle(p, new Vector2(-0.68f, 0.16f), new Vector2(-0.34f, 0.16f), new Vector2(-0.44f, 0.58f)),
                Hex("#FFF0FF", 0.52f));
            c.PaintFlat(
                p => SdTriangle(p, new Vector2(-0.34f, 0.16f), new Vector2(0.34f, 0.16f), new Vector2(0f, -0.68f)),
                Hex("#FF8AF5", 0.42f));
            c.PaintFlat(
                p => SdTriangle(p, new Vector2(0.34f, 0.16f), new Vector2(0.68f, 0.16f), new Vector2(0f, -0.68f)),
                Hex("#4C0B7A", 0.48f));
            c.PaintFlat(
                p => SdTriangle(p, new Vector2(-0.68f, 0.16f), new Vector2(-0.34f, 0.16f), new Vector2(0f, -0.68f)),
                Hex("#54E0FF", 0.35f));

            c.PaintSparkle(new Vector2(-0.30f, 0.44f), 0.24f, White);
        }

        private static void DrawIconSettings(PixelCanvas c)
        {
            // 8-tooth precision metallic gear cog
            c.PaintShape(
                p =>
                {
                    float ring = SdCircle(p, Vector2.zero, 0.56f);
                    float teeth = 10f;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector2 q = Rot(p, Vector2.zero, i * 45f);
                        float tooth = SdRoundedBox(q, new Vector2(0f, 0.66f), new Vector2(0.14f, 0.16f), 0.04f);
                        teeth = Mathf.Min(teeth, tooth);
                    }

                    float body = SmoothUnion(ring, teeth, 0.04f);
                    float hole = SdCircle(p, Vector2.zero, 0.25f);
                    return Mathf.Max(body, -hole);
                },
                Hex("#D9E6F7"), Hex("#677E9E"), OutlineDark, 0.052f, 0.28f, 0.30f);

            // Inner bevel ring
            c.PaintFlat(
                p => Mathf.Abs(SdCircle(p, Vector2.zero, 0.38f)) - 0.03f,
                Hex("#3C4D66", 0.55f));
        }

        private static void DrawIconMail(PixelCanvas c)
        {
            // Envelope body
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.02f), new Vector2(0.76f, 0.54f), 0.10f),
                Hex("#F5FAFF"), Hex("#B8CCE8"), OutlineDark, 0.054f, 0.22f, 0.25f);

            // Lower fold shadow
            c.PaintFlat(
                p =>
                {
                    float body = SdRoundedBox(p, new Vector2(0f, -0.02f), new Vector2(0.72f, 0.50f), 0.08f);
                    float tri = SdTriangle(p, new Vector2(-0.74f, -0.52f), new Vector2(0.74f, -0.52f), new Vector2(0f, 0.08f));
                    return Mathf.Max(body, tri);
                },
                Hex("#9BB5DB", 0.45f));

            // Top V-flap
            c.PaintShape(
                p =>
                {
                    float body = SdRoundedBox(p, new Vector2(0f, -0.02f), new Vector2(0.74f, 0.52f), 0.09f);
                    float flap = SdTriangle(p, new Vector2(-0.78f, 0.52f), new Vector2(0.78f, 0.52f), new Vector2(0f, -0.14f));
                    return Mathf.Max(body, flap);
                },
                Hex("#FFFFFF"), Hex("#D6E4F7"), OutlineDark, 0.036f, 0.16f, 0.20f);

            // Crimson wax seal at flap tip
            c.PaintShape(
                p => SdCircle(p, new Vector2(0f, -0.12f), 0.18f),
                Hex("#FF5263"), Hex("#BA1428"), OutlineDark, 0.034f, 0.24f, 0.32f);
            c.PaintFlat(p => SdCircle(p, new Vector2(0f, -0.12f), 0.09f), Hex("#FFD952"));
        }

        private static void DrawIconMission(PixelCanvas c)
        {
            // Clipboard board
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.08f), new Vector2(0.62f, 0.72f), 0.10f),
                Hex("#D48A3B"), Hex("#8A4E16"), OutlineDark, 0.052f);

            // White checklist paper
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.10f), new Vector2(0.48f, 0.58f), 0.05f),
                Hex("#FFFFFF"), Hex("#DCE6F5"), OutlineDark, 0.032f, 0.12f, 0.15f);

            // Top metallic clip
            c.PaintShape(
                p =>
                {
                    float bar = SdRoundedBox(p, new Vector2(0f, 0.58f), new Vector2(0.28f, 0.11f), 0.05f);
                    float arch = SdCircle(p, new Vector2(0f, 0.68f), 0.12f);
                    return Mathf.Min(bar, arch);
                },
                Hex("#DCE8F7"), Hex("#7289A8"), OutlineDark, 0.038f);

            // 3 emerald checkmarks + slate text lines
            float[] rowY = { 0.22f, -0.08f, -0.38f };
            for (int i = 0; i < 3; i++)
            {
                float y = rowY[i];
                c.PaintShape(
                    p =>
                    {
                        float s1 = SdCapsule(p, new Vector2(-0.34f, y), new Vector2(-0.25f, y - 0.08f), 0.035f);
                        float s2 = SdCapsule(p, new Vector2(-0.25f, y - 0.08f), new Vector2(-0.10f, y + 0.08f), 0.035f);
                        return Mathf.Min(s1, s2);
                    },
                    Hex("#47EB7B"), Hex("#149E42"), OutlineDark, 0.022f, 0.15f, 0.2f);

                c.PaintFlat(
                    p => SdCapsule(p, new Vector2(0.02f, y), new Vector2(0.34f, y), 0.042f),
                    Hex("#526685"));
            }
        }

        private static void DrawIconCalendar(PixelCanvas c)
        {
            // White calendar page body
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.06f), new Vector2(0.70f, 0.66f), 0.12f),
                Hex("#FFFFFF"), Hex("#D5E1F2"), OutlineDark, 0.052f, 0.18f, 0.20f);

            // Crimson top header bar
            c.PaintShape(
                p =>
                {
                    float body = SdRoundedBox(p, new Vector2(0f, -0.06f), new Vector2(0.70f, 0.66f), 0.12f);
                    float header = SdBox(p, new Vector2(0f, 0.44f), new Vector2(0.74f, 0.22f));
                    return Mathf.Max(body, header);
                },
                Hex("#FF5768"), Hex("#C71A30"), OutlineDark, 0.044f, 0.22f, 0.28f);

            // Twin silver binding rings
            for (int side = -1; side <= 1; side += 2)
            {
                float rx = side * 0.34f;
                c.PaintShape(
                    p => SdRoundedBox(p, new Vector2(rx, 0.62f), new Vector2(0.08f, 0.16f), 0.05f),
                    Hex("#F2F7FF"), Hex("#8094B0"), OutlineDark, 0.034f);
            }

            // Bold "7" for 7-day login
            c.PaintShape(
                p =>
                {
                    float topBar = SdCapsule(p, new Vector2(-0.26f, 0.06f), new Vector2(0.22f, 0.06f), 0.075f);
                    float stem = SdCapsule(p, new Vector2(0.20f, 0.05f), new Vector2(-0.10f, -0.48f), 0.078f);
                    return Mathf.Min(topBar, stem);
                },
                Hex("#3898FF"), Hex("#174FB8"), OutlineDark, 0.032f, 0.22f, 0.25f);

            // Golden reward star badge in bottom-right corner
            c.PaintShape(
                p => SdStar5(p, new Vector2(0.42f, -0.38f), 0.26f, 0.12f),
                Hex("#FFF27A"), Hex("#E88C0C"), OutlineDark, 0.032f);
        }

        private static void DrawIconPatrol(PixelCanvas c)
        {
            // Radar antenna on roof right
            c.PaintShape(
                p =>
                {
                    float pole = SdCapsule(p, new Vector2(0.38f, 0.22f), new Vector2(0.38f, 0.62f), 0.045f);
                    float orb = SdCircle(p, new Vector2(0.38f, 0.68f), 0.11f);
                    return Mathf.Min(pole, orb);
                },
                Hex("#78FF9E"), Hex("#1CAD4E"), OutlineDark, 0.036f);

            // Shelter base walls
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.24f), new Vector2(0.58f, 0.44f), 0.08f),
                Hex("#B6C9E3"), Hex("#647A9C"), OutlineDark, 0.052f);

            // Pitched tactical roof
            c.PaintShape(
                p => SdTriangle(p, new Vector2(-0.78f, 0.08f), new Vector2(0.78f, 0.08f), new Vector2(0f, 0.72f)),
                Hex("#3BA3FF"), Hex("#1A4FA8"), OutlineDark, 0.054f, 0.26f, 0.30f);

            // Glowing golden doorway
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.40f), new Vector2(0.18f, 0.26f), 0.06f),
                Hex("#FFE466"), Hex("#D97F0C"), OutlineDark, 0.034f);

            // Side armored windows
            c.PaintShape(p => SdRoundedBox(p, new Vector2(-0.36f, -0.22f), new Vector2(0.10f, 0.10f), 0.03f), Hex("#8DF0FF"), Hex("#2B8CE0"), OutlineDark, 0.026f);
            c.PaintShape(p => SdRoundedBox(p, new Vector2(0.36f, -0.22f), new Vector2(0.10f, 0.10f), 0.03f), Hex("#8DF0FF"), Hex("#2B8CE0"), OutlineDark, 0.026f);
        }

        private static void DrawIconAdPlay(PixelCanvas c)
        {
            // Glossy emerald & gold rounded video badge
            c.PaintShape(
                p => SdRoundedBox(p, Vector2.zero, new Vector2(0.76f, 0.58f), 0.20f),
                Hex("#FFE466"), Hex("#CC7606"), OutlineDark, 0.054f, 0.22f, 0.25f);

            c.PaintShape(
                p => SdRoundedBox(p, Vector2.zero, new Vector2(0.66f, 0.48f), 0.14f),
                Hex("#4FF082"), Hex("#129942"), Hex("#0D5E29"), 0.032f, 0.26f, 0.32f);

            // Crisp centered white play triangle
            c.PaintShape(
                p => SdTriangle(p, new Vector2(-0.20f, 0.30f), new Vector2(-0.20f, -0.30f), new Vector2(0.32f, 0f)),
                White, Hex("#D9F7E4"), OutlineDark, 0.036f, 0.18f, 0.28f);
        }

        // =====================================================================
        // 3. UTILITY & BADGES (4)
        // =====================================================================

        private static void DrawIconRedDot(PixelCanvas c)
        {
            // Crisp white rim with subtle dark contour
            c.PaintShape(
                p => SdCircle(p, Vector2.zero, 0.80f),
                White, Hex("#E6EDF7"), OutlineDark, 0.075f, 0.12f, 0.10f);

            // Glossy crimson core
            c.PaintShape(
                p => SdCircle(p, Vector2.zero, 0.62f),
                Hex("#FF4A5C"), Hex("#B80C1F"), Hex("#820512"), 0.035f, 0.25f, 0.32f);

            // Specular highlight pip
            c.PaintFlat(p => SdEllipse(p, new Vector2(-0.20f, 0.24f), new Vector2(0.18f, 0.12f)), WithAlpha(White, 0.72f));
        }

        private static void DrawIconLock(PixelCanvas c)
        {
            // Steel shackle arch
            c.PaintShape(
                p =>
                {
                    float arc = SdArc(p, new Vector2(0f, 0.26f), 0.34f, 90f, 90f, 0.095f);
                    float legL = SdCapsule(p, new Vector2(-0.34f, 0.26f), new Vector2(-0.34f, -0.02f), 0.095f);
                    float legR = SdCapsule(p, new Vector2(0.34f, 0.26f), new Vector2(0.34f, -0.02f), 0.095f);
                    return Mathf.Min(arc, Mathf.Min(legL, legR));
                },
                Hex("#E8F1FC"), Hex("#798FA8"), OutlineDark, 0.048f, 0.24f, 0.30f);

            // Armored golden-slate lock body
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.26f), new Vector2(0.56f, 0.44f), 0.12f),
                Hex("#FFD95C"), Hex("#C77510"), OutlineDark, 0.054f, 0.26f, 0.28f);

            // Dark keyhole
            c.PaintFlat(
                p =>
                {
                    float hole = SdCircle(p, new Vector2(0f, -0.18f), 0.12f);
                    float slot = SdTriangle(p, new Vector2(-0.08f, -0.46f), new Vector2(0.08f, -0.46f), new Vector2(0f, -0.16f));
                    return Mathf.Min(hole, slot);
                },
                OutlineDark);
        }

        private static void DrawIconSBadge(PixelCanvas c)
        {
            c.PaintGlow(p => SdShield(p, Vector2.zero, 0.62f, 0.74f), Hex("#FFD84D"), 0.34f, 0.38f);

            // Ornate golden outer shield rim
            c.PaintShape(
                p => SdShield(p, Vector2.zero, 0.68f, 0.78f),
                Hex("#FFF078"), Hex("#D67D08"), OutlineDark, 0.054f, 0.28f, 0.34f);

            // Royal crimson shield core
            c.PaintShape(
                p => SdShield(p, new Vector2(0f, 0.01f), 0.54f, 0.62f),
                Hex("#E82E4A"), Hex("#7D0A1E"), Hex("#630615"), 0.028f, 0.20f, 0.22f);

            // Bold embossed golden "S" composed from smooth upper & lower S-arcs + diagonal spine
            c.PaintShape(
                p =>
                {
                    float topArc = SdArc(p, new Vector2(0.02f, 0.20f), 0.19f, 125f, 105f, 0.082f);
                    float botArc = SdArc(p, new Vector2(-0.02f, -0.18f), 0.19f, -55f, 105f, 0.082f);
                    float midBar = SdCapsule(p, new Vector2(-0.10f, 0.055f), new Vector2(0.10f, -0.035f), 0.080f);
                    return SmoothUnion(Mathf.Min(topArc, botArc), midBar, 0.045f);
                },
                Hex("#FFF9BA"), Hex("#FFA812"), OutlineDark, 0.036f, 0.24f, 0.38f);

            c.PaintSparkle(new Vector2(-0.42f, 0.54f), 0.22f, White);
        }

        private static void DrawIconRecycle(PixelCanvas c)
        {
            // Twin crimson circular recycle arrows (100% Free Level Down)
            Func<Vector2, float> arrowsSdf = p =>
            {
                float arc1 = SdArc(p, Vector2.zero, 0.52f, 80f, 65f, 0.105f);
                float head1 = SdTriangle(
                    Rot(p, Vector2.zero, -15f),
                    new Vector2(0.32f, 0.12f),
                    new Vector2(0.74f, 0.12f),
                    new Vector2(0.52f, -0.22f));

                float arc2 = SdArc(p, Vector2.zero, 0.52f, -100f, 65f, 0.105f);
                float head2 = SdTriangle(
                    Rot(p, Vector2.zero, 165f),
                    new Vector2(0.32f, 0.12f),
                    new Vector2(0.74f, 0.12f),
                    new Vector2(0.52f, -0.22f));

                return Mathf.Min(Mathf.Min(arc1, head1), Mathf.Min(arc2, head2));
            };

            c.PaintShape(arrowsSdf, Hex("#FF6978"), Hex("#C71A2F"), OutlineDark, 0.050f, 0.26f, 0.32f);
        }

        // =====================================================================
        // 4. EQUIPMENT SLOT SILHOUETTES (6)
        // =====================================================================

        private static readonly Color SilTop = Hex("#6C82A6", 0.78f);
        private static readonly Color SilBot = Hex("#475875", 0.78f);
        private static readonly Color SilOut = Hex("#1C2536", 0.72f);

        private static void DrawSlotWeapon(PixelCanvas c)
        {
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    float blade = SdQuad(q, new Vector2(-0.10f, -0.18f), new Vector2(0.10f, -0.18f), new Vector2(0.08f, 0.58f), new Vector2(-0.08f, 0.58f));
                    float tip = SdTriangle(q, new Vector2(-0.09f, 0.56f), new Vector2(0.09f, 0.56f), new Vector2(0f, 0.84f));
                    float guard = SdRoundedBox(q, new Vector2(0f, -0.22f), new Vector2(0.30f, 0.07f), 0.03f);
                    float grip = SdCapsule(q, new Vector2(0f, -0.26f), new Vector2(0f, -0.64f), 0.065f);
                    float pommel = SdCircle(q, new Vector2(0f, -0.68f), 0.10f);
                    return Mathf.Min(Mathf.Min(blade, tip), Mathf.Min(guard, Mathf.Min(grip, pommel)));
                },
                SilTop, SilBot, SilOut, 0.040f, 0.16f, 0.10f);
        }

        private static void DrawSlotNecklace(PixelCanvas c)
        {
            c.PaintShape(
                p =>
                {
                    float chain = Mathf.Abs(SdCircle(p, new Vector2(0f, 0.20f), 0.44f)) - 0.062f;
                    float clasp = SdRoundedBox(p, new Vector2(0f, -0.24f), new Vector2(0.08f, 0.08f), 0.03f);
                    float pendant = SdPolygon(p, new Vector2(0f, -0.50f), 0.24f, 4, 45f);
                    return Mathf.Min(chain, Mathf.Min(clasp, pendant));
                },
                SilTop, SilBot, SilOut, 0.040f, 0.16f, 0.10f);
        }

        private static void DrawSlotGloves(PixelCanvas c)
        {
            c.PaintShape(
                p =>
                {
                    float palm = SdRoundedBox(p, new Vector2(0.02f, -0.08f), new Vector2(0.32f, 0.30f), 0.10f);
                    float cuff = SdRoundedBox(p, new Vector2(0.02f, -0.52f), new Vector2(0.28f, 0.18f), 0.06f);
                    float thumb = SdCapsule(p, new Vector2(-0.28f, -0.10f), new Vector2(-0.50f, 0.14f), 0.11f);
                    float f1 = SdCapsule(p, new Vector2(-0.20f, 0.18f), new Vector2(-0.22f, 0.56f), 0.085f);
                    float f2 = SdCapsule(p, new Vector2(-0.04f, 0.22f), new Vector2(-0.04f, 0.64f), 0.085f);
                    float f3 = SdCapsule(p, new Vector2(0.12f, 0.20f), new Vector2(0.12f, 0.60f), 0.085f);
                    float f4 = SdCapsule(p, new Vector2(0.27f, 0.14f), new Vector2(0.28f, 0.48f), 0.080f);
                    float fingers = Mathf.Min(Mathf.Min(f1, f2), Mathf.Min(f3, f4));
                    return SmoothUnion(Mathf.Min(palm, cuff), Mathf.Min(thumb, fingers), 0.05f);
                },
                SilTop, SilBot, SilOut, 0.040f, 0.16f, 0.10f);
        }

        private static void DrawSlotSuit(PixelCanvas c)
        {
            c.PaintShape(
                p =>
                {
                    float torso = SdRoundedBox(p, new Vector2(0f, -0.08f), new Vector2(0.46f, 0.56f), 0.12f);
                    float shL = SdRoundedBox(p, new Vector2(-0.52f, 0.26f), new Vector2(0.20f, 0.22f), 0.10f);
                    float shR = SdRoundedBox(p, new Vector2(0.52f, 0.26f), new Vector2(0.20f, 0.22f), 0.10f);
                    float neck = SdCircle(p, new Vector2(0f, 0.52f), 0.24f);
                    return Mathf.Max(SmoothUnion(torso, Mathf.Min(shL, shR), 0.06f), -neck);
                },
                SilTop, SilBot, SilOut, 0.040f, 0.16f, 0.10f);
        }

        private static void DrawSlotBelt(PixelCanvas c)
        {
            c.PaintShape(
                p =>
                {
                    float strap = SdRoundedBox(p, Vector2.zero, new Vector2(0.76f, 0.22f), 0.08f);
                    float buckleOuter = SdRoundedBox(p, Vector2.zero, new Vector2(0.26f, 0.32f), 0.07f);
                    float buckleHole = SdRoundedBox(p, Vector2.zero, new Vector2(0.12f, 0.16f), 0.03f);
                    return Mathf.Max(Mathf.Min(strap, buckleOuter), -buckleHole);
                },
                SilTop, SilBot, SilOut, 0.040f, 0.16f, 0.10f);
        }

        private static void DrawSlotBoots(PixelCanvas c)
        {
            c.PaintShape(
                p =>
                {
                    float shaft = SdRoundedBox(p, new Vector2(-0.20f, 0.14f), new Vector2(0.26f, 0.52f), 0.09f);
                    float foot = SdRoundedBox(p, new Vector2(0.14f, -0.44f), new Vector2(0.52f, 0.22f), 0.14f);
                    return SmoothUnion(shaft, foot, 0.08f);
                },
                SilTop, SilBot, SilOut, 0.040f, 0.16f, 0.10f);
        }

        // =====================================================================
        // 5. DISTINCT EQUIPMENT ITEM ICONS (10)
        // =====================================================================

        private static void DrawEqKunai(PixelCanvas c)
        {
            // Diagonal throwing kunai (+45 deg, pointing up-right)
            // Pommel ring
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    float outer = SdCircle(q, new Vector2(0f, -0.66f), 0.19f);
                    float inner = SdCircle(q, new Vector2(0f, -0.66f), 0.085f);
                    return Mathf.Max(outer, -inner);
                },
                Hex("#E8F2FF"), Hex("#8FA9C9"), OutlineDark, 0.046f);

            // Hilt grip with cyan wraps
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    return SdRoundedBox(q, new Vector2(0f, -0.34f), new Vector2(0.09f, 0.24f), 0.03f);
                },
                Hex("#384B6E"), Hex("#1B263B"), OutlineDark, 0.044f);

            for (int i = 0; i < 3; i++)
            {
                float wy = -0.46f + i * 0.11f;
                c.PaintFlat(
                    p =>
                    {
                        Vector2 q = Rot(p, Vector2.zero, 45f);
                        return SdCapsule(q, new Vector2(-0.08f, wy - 0.02f), new Vector2(0.08f, wy + 0.03f), 0.028f);
                    },
                    Hex("#54E4FF"));
            }

            // Guard collar
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    return SdRoundedBox(q, new Vector2(0f, -0.10f), new Vector2(0.18f, 0.065f), 0.04f);
                },
                Hex("#B5C9E3"), Hex("#5E7494"), OutlineDark, 0.042f);

            // Faceted diamond kunai blade
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    float upper = SdTriangle(q, new Vector2(-0.28f, 0.22f), new Vector2(0.28f, 0.22f), new Vector2(0f, 0.88f));
                    float lower = SdTriangle(q, new Vector2(-0.28f, 0.22f), new Vector2(0.28f, 0.22f), new Vector2(0f, -0.08f));
                    return Mathf.Min(upper, lower);
                },
                Hex("#F0F8FF"), Hex("#7EA9DB"), OutlineDark, 0.050f, 0.26f, 0.34f);

            // Bright left facet specular highlight
            c.PaintFlat(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    float leftUpper = SdTriangle(q, new Vector2(-0.24f, 0.22f), new Vector2(0f, 0.22f), new Vector2(0f, 0.80f));
                    float leftLower = SdTriangle(q, new Vector2(-0.24f, 0.22f), new Vector2(0f, 0.22f), new Vector2(0f, -0.02f));
                    return Mathf.Min(leftUpper, leftLower);
                },
                WithAlpha(White, 0.45f));
        }

        private static void DrawEqKatana(PixelCanvas c)
        {
            // Curved samurai katana blade (pointing up-right)
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 42f);
                    // Gentle horizontal curve along blade
                    q.x -= (q.y + 0.10f) * (q.y + 0.10f) * 0.14f;
                    float blade = SdQuad(q,
                        new Vector2(-0.075f, -0.18f),
                        new Vector2(0.075f, -0.18f),
                        new Vector2(0.065f, 0.72f),
                        new Vector2(-0.055f, 0.76f));
                    float tip = SdTriangle(q, new Vector2(-0.055f, 0.74f), new Vector2(0.065f, 0.70f), new Vector2(-0.04f, 0.94f));
                    return Mathf.Min(blade, tip);
                },
                Hex("#F5FBFF"), Hex("#7D9BBF"), OutlineDark, 0.046f, 0.24f, 0.36f);

            // Crimson wrapped tsuka handle
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 42f);
                    return SdRoundedBox(q, new Vector2(0f, -0.50f), new Vector2(0.072f, 0.28f), 0.03f);
                },
                Hex("#E83B4E"), Hex("#821220"), OutlineDark, 0.042f);

            // Handle diamond wraps
            for (int i = 0; i < 4; i++)
            {
                float wy = -0.68f + i * 0.11f;
                c.PaintFlat(
                    p =>
                    {
                        Vector2 q = Rot(p, Vector2.zero, 42f);
                        return SdPolygon(q, new Vector2(0f, wy), 0.045f, 4, 45f);
                    },
                    Hex("#1E2433"));
            }

            // Golden oval tsuba handguard + pommel
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 42f);
                    return SdRoundedBox(q, new Vector2(0f, -0.20f), new Vector2(0.22f, 0.062f), 0.045f);
                },
                Hex("#FFE866"), Hex("#C77608"), OutlineDark, 0.040f);

            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 42f);
                    return SdRoundedBox(q, new Vector2(0f, -0.78f), new Vector2(0.09f, 0.06f), 0.03f);
                },
                Hex("#FFE866"), Hex("#B86906"), OutlineDark, 0.036f);

            c.PaintSparkle(new Vector2(0.46f, 0.56f), 0.20f, White);
        }

        private static void DrawEqLightchaserS(PixelCanvas c)
        {
            // Radiant S-Grade golden aura
            c.PaintGlow(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 44f);
                    return SdCapsule(q, new Vector2(0f, -0.25f), new Vector2(0f, 0.72f), 0.18f);
                },
                Hex("#FFE052"), 0.52f, 0.45f);

            // Heroic radiant double-edged golden greatsword blade
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 44f);
                    float blade = SdQuad(q,
                        new Vector2(-0.15f, -0.14f),
                        new Vector2(0.15f, -0.14f),
                        new Vector2(0.12f, 0.64f),
                        new Vector2(-0.12f, 0.64f));
                    float tip = SdTriangle(q, new Vector2(-0.125f, 0.62f), new Vector2(0.125f, 0.62f), new Vector2(0f, 0.94f));
                    return Mathf.Min(blade, tip);
                },
                Hex("#FFFCE0"), Hex("#FFB921"), OutlineDark, 0.050f, 0.28f, 0.40f);

            // Glowing cyan energy core vein along blade center
            c.PaintFlat(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 44f);
                    return SdTaperedCapsule(q, new Vector2(0f, -0.06f), new Vector2(0f, 0.74f), 0.052f, 0.015f);
                },
                Hex("#69F5FF", 0.92f));

            // Ornate winged golden crossguard
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 44f);
                    float center = SdRoundedBox(q, new Vector2(0f, -0.18f), new Vector2(0.24f, 0.09f), 0.04f);
                    float wingL = SdTriangle(q, new Vector2(-0.14f, -0.22f), new Vector2(-0.14f, -0.08f), new Vector2(-0.46f, 0.06f));
                    float wingR = SdTriangle(q, new Vector2(0.14f, -0.22f), new Vector2(0.14f, -0.08f), new Vector2(0.46f, 0.06f));
                    float grip = SdCapsule(q, new Vector2(0f, -0.26f), new Vector2(0f, -0.68f), 0.068f);
                    float pommel = SdPolygon(q, new Vector2(0f, -0.74f), 0.13f, 4, 45f);
                    return Mathf.Min(Mathf.Min(center, Mathf.Min(wingL, wingR)), Mathf.Min(grip, pommel));
                },
                Hex("#FFF078"), Hex("#D47708"), OutlineDark, 0.046f, 0.28f, 0.34f);

            // Cyan reactor gem in crossguard
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 44f);
                    return SdPolygon(q, new Vector2(0f, -0.17f), 0.11f, 4, 45f);
                },
                Hex("#C4FFFF"), Hex("#14B8FF"), OutlineDark, 0.028f);

            c.PaintSparkle(new Vector2(0.50f, 0.56f), 0.24f, White);
            c.PaintSparkle(new Vector2(-0.12f, 0.42f), 0.16f, Hex("#FFF8B0"));
        }

        private static void DrawEqVoidstaff(PixelCanvas c)
        {
            // Void violet aura around head
            c.PaintGlow(p => SdCircle(p, new Vector2(0.32f, 0.34f), 0.24f), Hex("#C94AFF"), 0.50f, 0.45f);

            // Obsidian-violet staff shaft (pointing up-right to cradle void orb)
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 44f);
                    float shaft = SdCapsule(q, new Vector2(0f, -0.76f), new Vector2(0f, 0.22f), 0.068f);
                    float endCap = SdPolygon(q, new Vector2(0f, -0.78f), 0.11f, 4, 45f);
                    return Mathf.Min(shaft, endCap);
                },
                Hex("#69528F"), Hex("#2B1C47"), OutlineDark, 0.046f);

            // Twin silver-violet crescent prongs cradling the void orb
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 44f);
                    float collar = SdRoundedBox(q, new Vector2(0f, 0.14f), new Vector2(0.18f, 0.07f), 0.03f);
                    float arc = SdArc(q, new Vector2(0f, 0.46f), 0.30f, -90f, 118f, 0.068f);
                    return SmoothUnion(collar, arc, 0.04f);
                },
                Hex("#D5B8FF"), Hex("#6730A8"), OutlineDark, 0.044f);

            // Glowing swirling void orb
            c.PaintShape(
                p => SdCircle(p, new Vector2(0.32f, 0.34f), 0.23f),
                Hex("#FF85FF"), Hex("#7A12C4"), OutlineDark, 0.042f, 0.28f, 0.38f);

            c.PaintFlat(p => SdCircle(p, new Vector2(0.28f, 0.39f), 0.11f), Hex("#FFE6FF", 0.82f));
            c.PaintSparkle(new Vector2(0.26f, 0.42f), 0.20f, White);
        }

        private static void DrawEqNeckTrendy(PixelCanvas c)
        {
            // Golden-silver closed chain ring connecting seamlessly into clasp
            c.PaintShape(
                p => Mathf.Abs(SdCircle(p, new Vector2(0f, 0.20f), 0.44f)) - 0.056f,
                Hex("#FFF199"), Hex("#C78618"), OutlineDark, 0.042f);

            // Gold bezel clasp & pendant frame
            c.PaintShape(
                p =>
                {
                    float clasp = SdRoundedBox(p, new Vector2(0f, -0.22f), new Vector2(0.10f, 0.10f), 0.04f);
                    float bezel = SdPolygon(p, new Vector2(0f, -0.48f), 0.32f, 6, 30f);
                    return Mathf.Min(clasp, bezel);
                },
                Hex("#FFE866"), Hex("#C47208"), OutlineDark, 0.046f);

            // Emerald-teal trendy crystal gem inside bezel
            c.PaintShape(
                p => SdPolygon(p, new Vector2(0f, -0.48f), 0.22f, 6, 30f),
                Hex("#78FFE6"), Hex("#0D9E8A"), OutlineDark, 0.028f, 0.25f, 0.40f);

            c.PaintSparkle(new Vector2(-0.08f, -0.40f), 0.18f, White);
        }

        private static void DrawEqGlovesFingerless(PixelCanvas c)
        {
            // Exposed finger tips (warm skin/accent cuffs sticking out top)
            c.PaintShape(
                p =>
                {
                    float f1 = SdCapsule(p, new Vector2(-0.22f, 0.22f), new Vector2(-0.24f, 0.56f), 0.082f);
                    float f2 = SdCapsule(p, new Vector2(-0.06f, 0.26f), new Vector2(-0.06f, 0.64f), 0.082f);
                    float f3 = SdCapsule(p, new Vector2(0.10f, 0.24f), new Vector2(0.10f, 0.60f), 0.082f);
                    float f4 = SdCapsule(p, new Vector2(0.26f, 0.18f), new Vector2(0.27f, 0.48f), 0.076f);
                    float thumb = SdCapsule(p, new Vector2(-0.34f, -0.02f), new Vector2(-0.54f, 0.18f), 0.090f);
                    return Mathf.Min(thumb, Mathf.Min(Mathf.Min(f1, f2), Mathf.Min(f3, f4)));
                },
                Hex("#FFCCA3"), Hex("#D68F5E"), OutlineDark, 0.044f);

            // Rugged dark-leather fingerless combat glove body
            c.PaintShape(
                p =>
                {
                    float palm = SdRoundedBox(p, new Vector2(0.02f, -0.06f), new Vector2(0.36f, 0.34f), 0.10f);
                    float thumbBase = SdCapsule(p, new Vector2(-0.26f, -0.10f), new Vector2(-0.42f, 0.06f), 0.11f);
                    float cuff = SdRoundedBox(p, new Vector2(0.02f, -0.52f), new Vector2(0.30f, 0.20f), 0.07f);
                    return SmoothUnion(Mathf.Min(palm, cuff), thumbBase, 0.05f);
                },
                Hex("#54627A"), Hex("#242C3D"), OutlineDark, 0.050f, 0.24f, 0.22f);

            // Reinforced metallic knuckle studs
            for (int i = 0; i < 4; i++)
            {
                float kx = -0.22f + i * 0.155f;
                c.PaintShape(
                    p => SdCircle(p, new Vector2(kx, 0.18f), 0.065f),
                    Hex("#EEF6FF"), Hex("#7D91AD"), OutlineDark, 0.026f);
            }

            // Vibrant orange-gold Velcro wrist strap
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0.02f, -0.44f), new Vector2(0.33f, 0.095f), 0.04f),
                Hex("#FFB833"), Hex("#CC6606"), OutlineDark, 0.032f);
        }

        private static void DrawEqSuitEternalS(PixelCanvas c)
        {
            // Regal S-Grade golden halo
            c.PaintGlow(p => SdCircle(p, Vector2.zero, 0.44f), Hex("#FFE052"), 0.50f, 0.42f);

            // Winged golden shoulder pauldrons
            c.PaintShape(
                p =>
                {
                    float pL = SdTriangle(p, new Vector2(-0.28f, 0.10f), new Vector2(-0.28f, 0.50f), new Vector2(-0.80f, 0.54f));
                    float pR = SdTriangle(p, new Vector2(0.28f, 0.10f), new Vector2(0.28f, 0.50f), new Vector2(0.80f, 0.54f));
                    return Mathf.Min(pL, pR);
                },
                Hex("#FFF278"), Hex("#D67D0A"), OutlineDark, 0.048f);

            // Sculpted white-gold & royal-sapphire cuirass
            c.PaintShape(
                p =>
                {
                    float chest = SdRoundedBox(p, new Vector2(0f, 0.06f), new Vector2(0.46f, 0.44f), 0.12f);
                    float waist = SdRoundedBox(p, new Vector2(0f, -0.42f), new Vector2(0.34f, 0.28f), 0.09f);
                    float neck = SdCircle(p, new Vector2(0f, 0.54f), 0.22f);
                    return Mathf.Max(SmoothUnion(chest, waist, 0.08f), -neck);
                },
                Hex("#F7FBFF"), Hex("#8EB4E6"), OutlineDark, 0.050f, 0.26f, 0.34f);

            // Royal blue lower armor plate & golden trim
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.34f), new Vector2(0.32f, 0.18f), 0.06f),
                Hex("#3888FF"), Hex("#1742A8"), Hex("#FFD54A"), 0.032f);

            // Glowing cyan hexagonal reactor core in chest
            c.PaintShape(
                p => SdPolygon(p, new Vector2(0f, 0.10f), 0.19f, 6, 30f),
                Hex("#C9FFFF"), Hex("#12B8FF"), Hex("#D9820B"), 0.038f, 0.25f, 0.42f);

            c.PaintSparkle(new Vector2(0f, 0.14f), 0.20f, White);
        }

        private static void DrawEqSuitTactical(PixelCanvas c)
        {
            // Olive-drab & gunmetal Kevlar tactical vest
            c.PaintShape(
                p =>
                {
                    float vest = SdRoundedBox(p, new Vector2(0f, -0.06f), new Vector2(0.50f, 0.54f), 0.11f);
                    float strapL = SdRoundedBox(p, new Vector2(-0.30f, 0.48f), new Vector2(0.14f, 0.22f), 0.06f);
                    float strapR = SdRoundedBox(p, new Vector2(0.30f, 0.48f), new Vector2(0.14f, 0.22f), 0.06f);
                    float neck = SdCircle(p, new Vector2(0f, 0.52f), 0.22f);
                    return Mathf.Max(SmoothUnion(vest, Mathf.Min(strapL, strapR), 0.05f), -neck);
                },
                Hex("#6B8258"), Hex("#36452C"), OutlineDark, 0.052f, 0.24f, 0.20f);

            // Gunmetal upper armor plate
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, 0.14f), new Vector2(0.34f, 0.16f), 0.05f),
                Hex("#697A94"), Hex("#384457"), OutlineDark, 0.032f);

            // 3 stitched front tactical pouches
            for (int i = -1; i <= 1; i++)
            {
                float px = i * 0.27f;
                c.PaintShape(
                    p => SdRoundedBox(p, new Vector2(px, -0.32f), new Vector2(0.11f, 0.17f), 0.04f),
                    Hex("#859E6E"), Hex("#485C3B"), OutlineDark, 0.028f);
            }
        }

        private static void DrawEqBeltStylish(PixelCanvas c)
        {
            // Sleek dark navy-leather belt strap
            c.PaintShape(
                p => SdRoundedBox(p, Vector2.zero, new Vector2(0.78f, 0.24f), 0.10f),
                Hex("#465980"), Hex("#1E2840"), OutlineDark, 0.052f, 0.24f, 0.22f);

            // Metallic gold rivets on strap
            for (int side = -1; side <= 1; side += 2)
            {
                c.PaintShape(p => SdCircle(p, new Vector2(side * 0.54f, 0f), 0.06f), Hex("#FFE666"), Hex("#B86E08"), OutlineDark, 0.022f);
            }

            // Ornate golden beveled buckle
            c.PaintShape(
                p => SdRoundedBox(p, Vector2.zero, new Vector2(0.28f, 0.34f), 0.08f),
                Hex("#FFF078"), Hex("#D17908"), OutlineDark, 0.046f, 0.28f, 0.32f);

            // Inlaid cyan diamond emblem
            c.PaintShape(
                p => SdPolygon(p, Vector2.zero, 0.15f, 4, 45f),
                Hex("#A8FFFF"), Hex("#17A8FF"), OutlineDark, 0.028f, 0.22f, 0.38f);
        }

        private static void DrawEqBootsLightrunners(PixelCanvas c)
        {
            // Swept golden-cyan speed wing fins at ankle back
            c.PaintShape(
                p =>
                {
                    float w1 = SdTriangle(p, new Vector2(-0.32f, 0.34f), new Vector2(-0.32f, 0.10f), new Vector2(-0.84f, 0.52f));
                    float w2 = SdTriangle(p, new Vector2(-0.32f, 0.14f), new Vector2(-0.32f, -0.08f), new Vector2(-0.78f, 0.20f));
                    return Mathf.Min(w1, w2);
                },
                Hex("#FFF27A"), Hex("#38D6FF"), OutlineDark, 0.042f);

            // Aerodynamic white & cyan sprint boot body
            c.PaintShape(
                p =>
                {
                    float shaft = SdRoundedBox(p, new Vector2(-0.14f, 0.18f), new Vector2(0.25f, 0.44f), 0.10f);
                    float foot = SdRoundedBox(p, new Vector2(0.18f, -0.34f), new Vector2(0.50f, 0.22f), 0.14f);
                    return SmoothUnion(shaft, foot, 0.10f);
                },
                Hex("#F2FAFF"), Hex("#67B8FF"), OutlineDark, 0.050f, 0.26f, 0.32f);

            // Glowing cyan sprint sole
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0.18f, -0.54f), new Vector2(0.52f, 0.095f), 0.06f),
                Hex("#8CFFFF"), Hex("#129EFF"), OutlineDark, 0.036f);

            // Speed stripe accent on side
            c.PaintFlat(
                p => SdCapsule(p, new Vector2(-0.14f, -0.18f), new Vector2(0.46f, -0.28f), 0.052f),
                Hex("#FFD94A"));
        }

        // =====================================================================
        // 6. RARITY FRAME BORDERS (6, 9-SLICED 24px, TRANSPARENT CENTER)
        // =====================================================================

        private static void DrawRarityFrame(PixelCanvas c, Color highlight, Color body, Color shadow, bool ornateCorners)
        {
            // In 128x128 space: 24px = 0.375 normalized units from edge (edge = 1.0, 24px in = 0.625).
            // Outer box half-size = 0.965 (~2.2px margin), corner radius = 0.24 (~15px, safely inside 24px!).
            // Inner transparent cutout half-size = 0.775 (~14.4px from edge, so center [24..103] is 100% alpha=0!).
            const float outerHalf = 0.960f;
            const float outerRad = 0.23f;
            const float innerHalf = 0.785f;
            const float innerRad = 0.12f;
            const float outlineW = 0.032f;
            float aa = c.PixelStep * 1.15f;

            c.ForEachPixel(p =>
            {
                float dOuter = SdRoundedBox(p, Vector2.zero, new Vector2(outerHalf, outerHalf), outerRad);
                float dInner = SdRoundedBox(p, Vector2.zero, new Vector2(innerHalf, innerHalf), innerRad);

                // Strictly transparent center cutout!
                if (dInner < -outlineW - aa)
                {
                    return Color.clear;
                }

                // Outside outer silhouette
                if (dOuter > outlineW + aa)
                {
                    return Color.clear;
                }

                float dRing = Mathf.Max(dOuter, -dInner);
                float outerMask = 1f - SmoothStep(outlineW - aa, outlineW + aa, dRing);
                if (outerMask <= 0.001f)
                {
                    return Color.clear;
                }

                // Frame interior metallic gradient + bevel
                float vGrad = Mathf.Clamp01(p.y * 0.55f + 0.52f);
                Color col = Color.Lerp(shadow, body, vGrad);

                // Bright specular bevel on upper edge and outer rim
                float distFromOuter = Mathf.Clamp01(-dOuter / 0.16f);
                float rimSpec = SmoothStep(0.0f, 0.35f, distFromOuter) * (1f - SmoothStep(0.35f, 0.75f, distFromOuter));
                col = Color.Lerp(col, highlight, rimSpec * (0.45f + 0.45f * vGrad));

                // Subtle ornate corner accents (strictly within the 24px corner zones: |x|>0.68 && |y|>0.68)
                if (ornateCorners && Mathf.Abs(p.x) > 0.70f && Mathf.Abs(p.y) > 0.70f)
                {
                    Vector2 cornerCenter = new Vector2(Mathf.Sign(p.x) * 0.855f, Mathf.Sign(p.y) * 0.855f);
                    float gemDist = SdPolygon(p, cornerCenter, 0.062f, 4, 45f);
                    if (gemDist < 0.01f)
                    {
                        col = Color.Lerp(col, White, 0.65f * (1f - SmoothStep(-0.02f, 0.01f, gemDist)));
                    }
                }

                // Crisp dark outline on both outer and inner edges of the ring
                float fillMask = 1f - SmoothStep(-aa, aa, dRing);
                Color finalCol = Color.Lerp(OutlineDark, col, fillMask);
                finalCol.a = outerMask;
                return finalCol;
            });
        }

        // =====================================================================
        // 7. CHESTS, KEYS & DESIGNS (7)
        // =====================================================================

        private static void DrawChestBase(
            PixelCanvas c,
            Color lidTop, Color lidBot,
            Color bodyTop, Color bodyBot,
            Color bandTop, Color bandBot,
            Color claspTop, Color claspBot,
            bool isSGrade, bool isArmy)
        {
            if (isSGrade)
            {
                c.PaintGlow(p => SdRoundedBox(p, Vector2.zero, new Vector2(0.55f, 0.45f), 0.14f), Hex("#FFD438"), 0.46f, 0.42f);
            }

            // Chest lower box body
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, -0.22f), new Vector2(0.72f, 0.42f), 0.10f),
                bodyTop, bodyBot, OutlineDark, 0.052f, 0.24f, 0.22f);

            // Chest upper lid (slightly wider & beveled)
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, 0.34f), new Vector2(0.78f, 0.26f), 0.13f),
                lidTop, lidBot, OutlineDark, 0.052f, 0.28f, 0.32f);

            // Twin vertical metallic reinforcement bands
            for (int side = -1; side <= 1; side += 2)
            {
                float bx = side * 0.46f;
                c.PaintShape(
                    p => SdRoundedBox(p, new Vector2(bx, 0.02f), new Vector2(0.095f, 0.60f), 0.03f),
                    bandTop, bandBot, OutlineDark, 0.032f, 0.22f, 0.28f);
            }

            // Horizontal lid seam band
            c.PaintShape(
                p => SdRoundedBox(p, new Vector2(0f, 0.12f), new Vector2(0.76f, 0.065f), 0.03f),
                bandTop, bandBot, OutlineDark, 0.030f);

            // Center lock clasp / emblem
            if (isSGrade)
            {
                // Ornate winged golden S-Grade clasp + glowing cyan gem
                c.PaintShape(
                    p =>
                    {
                        float plate = SdPolygon(p, new Vector2(0f, 0.08f), 0.26f, 4, 45f);
                        float wingL = SdTriangle(p, new Vector2(-0.14f, 0.18f), new Vector2(-0.14f, 0.00f), new Vector2(-0.42f, 0.26f));
                        float wingR = SdTriangle(p, new Vector2(0.14f, 0.18f), new Vector2(0.14f, 0.00f), new Vector2(0.42f, 0.26f));
                        return Mathf.Min(plate, Mathf.Min(wingL, wingR));
                    },
                    Hex("#FFF480"), Hex("#D67A08"), OutlineDark, 0.036f, 0.28f, 0.38f);
                c.PaintShape(p => SdPolygon(p, new Vector2(0f, 0.08f), 0.13f, 4, 45f), Hex("#C9FFFF"), Hex("#14B8FF"), OutlineDark, 0.024f);
                c.PaintSparkle(new Vector2(-0.56f, 0.56f), 0.22f, White);
            }
            else if (isArmy)
            {
                c.PaintShape(
                    p => SdRoundedBox(p, new Vector2(0f, 0.06f), new Vector2(0.16f, 0.18f), 0.04f),
                    claspTop, claspBot, OutlineDark, 0.032f);
                c.PaintFlat(p => SdStar5(p, new Vector2(0f, -0.34f), 0.18f, 0.08f), Hex("#EDE6C5", 0.85f));
            }
            else
            {
                // EDF tactical glowing cyan lock core
                c.PaintShape(
                    p => SdRoundedBox(p, new Vector2(0f, 0.08f), new Vector2(0.18f, 0.20f), 0.06f),
                    bandTop, bandBot, OutlineDark, 0.034f);
                c.PaintShape(
                    p => SdCircle(p, new Vector2(0f, 0.08f), 0.10f),
                    claspTop, claspBot, OutlineDark, 0.024f, 0.20f, 0.38f);
            }
        }

        private static void DrawChestArmy(PixelCanvas c)
        {
            DrawChestBase(c,
                Hex("#859E5E"), Hex("#536638"),
                Hex("#6D854C"), Hex("#3E4F29"),
                Hex("#A2B0C2"), Hex("#525E70"),
                Hex("#FFD954"), Hex("#B8710C"),
                isSGrade: false, isArmy: true);
        }

        private static void DrawChestEdf(PixelCanvas c)
        {
            DrawChestBase(c,
                Hex("#54B8FF"), Hex("#246CD9"),
                Hex("#3888F0"), Hex("#18459E"),
                Hex("#E8F2FF"), Hex("#7D94B5"),
                Hex("#9EFFFF"), Hex("#12B8FF"),
                isSGrade: false, isArmy: false);
        }

        private static void DrawChestSGrade(PixelCanvas c)
        {
            DrawChestBase(c,
                Hex("#FF5468"), Hex("#B0122A"),
                Hex("#DB233E"), Hex("#7A0A1D"),
                Hex("#FFF075"), Hex("#CC7306"),
                Hex("#C9FFFF"), Hex("#14B8FF"),
                isSGrade: true, isArmy: false);
        }

        private static void DrawKeyBase(PixelCanvas c, Color headTop, Color headBot, Color shaftTop, Color shaftBot, Color gemColor, bool ornate)
        {
            if (ornate)
            {
                c.PaintGlow(p => SdCircle(p, new Vector2(-0.34f, -0.32f), 0.28f), Hex("#FFD84D"), 0.45f, 0.36f);
            }

            // Angled key shaft + teeth (+45 deg, pointing up-right)
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    float shaft = SdCapsule(q, new Vector2(0f, -0.20f), new Vector2(0f, 0.78f), 0.082f);
                    float tooth1 = SdRoundedBox(q, new Vector2(0.18f, 0.66f), new Vector2(0.16f, 0.075f), 0.025f);
                    float tooth2 = SdRoundedBox(q, new Vector2(0.15f, 0.44f), new Vector2(0.13f, 0.070f), 0.025f);
                    float tooth3 = ornate ? SdRoundedBox(q, new Vector2(0.18f, 0.24f), new Vector2(0.14f, 0.065f), 0.025f) : 10f;
                    return Mathf.Min(Mathf.Min(shaft, tooth1), Mathf.Min(tooth2, tooth3));
                },
                shaftTop, shaftBot, OutlineDark, 0.046f, 0.24f, 0.30f);

            // Key bow (handle head)
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, 45f);
                    float bow = ornate
                        ? SdPolygon(q, new Vector2(0f, -0.44f), 0.34f, 6, 30f)
                        : SdPolygon(q, new Vector2(0f, -0.44f), 0.32f, 8, 22.5f);
                    float hole = SdCircle(q, new Vector2(0f, -0.44f), 0.11f);
                    return ornate ? bow : Mathf.Max(bow, -hole);
                },
                headTop, headBot, OutlineDark, 0.048f, 0.28f, 0.32f);

            if (ornate || gemColor.a > 0.01f)
            {
                c.PaintShape(
                    p =>
                    {
                        Vector2 q = Rot(p, Vector2.zero, 45f);
                        return SdPolygon(q, new Vector2(0f, -0.44f), 0.14f, 4, 45f);
                    },
                    Lighten(gemColor, 0.45f), gemColor, OutlineDark, 0.028f, 0.22f, 0.40f);
            }
        }

        private static void DrawKeyArmy(PixelCanvas c)
        {
            DrawKeyBase(c, Hex("#9AB570"), Hex("#4E6133"), Hex("#D4DFEE"), Hex("#74869E"), Color.clear, ornate: false);
        }

        private static void DrawKeyEdf(PixelCanvas c)
        {
            DrawKeyBase(c, Hex("#52BDFF"), Hex("#1A5BC9"), Hex("#EFF7FF"), Hex("#7E9AC2"), Hex("#1CE8FF"), ornate: false);
        }

        private static void DrawKeySGrade(PixelCanvas c)
        {
            DrawKeyBase(c, Hex("#FFF27A"), Hex("#D67A08"), Hex("#FFE866"), Hex("#BA6606"), Hex("#FF2B4B"), ornate: true);
            c.PaintSparkle(new Vector2(-0.34f, -0.26f), 0.20f, White);
        }

        private static void DrawIconDesign(PixelCanvas c)
        {
            // Rolled engineering blueprint scroll (+35 deg)
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, -35f);
                    return SdRoundedBox(q, Vector2.zero, new Vector2(0.46f, 0.56f), 0.06f);
                },
                Hex("#38A3FF"), Hex("#1552B5"), OutlineDark, 0.050f, 0.22f, 0.24f);

            // White technical blueprint grid lines + gear diagram inside scroll
            c.PaintFlat(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, -35f);
                    float mask = SdRoundedBox(q, Vector2.zero, new Vector2(0.40f, 0.44f), 0.04f);
                    float hLine1 = Mathf.Abs(q.y - 0.16f) - 0.016f;
                    float hLine2 = Mathf.Abs(q.y + 0.16f) - 0.016f;
                    float vLine1 = Mathf.Abs(q.x - 0.16f) - 0.016f;
                    float vLine2 = Mathf.Abs(q.x + 0.16f) - 0.016f;
                    float grid = Mathf.Min(Mathf.Min(hLine1, hLine2), Mathf.Min(vLine1, vLine2));
                    float diagCircle = Mathf.Abs(SdCircle(q, Vector2.zero, 0.19f)) - 0.025f;
                    return Mathf.Max(mask, Mathf.Min(grid, diagCircle));
                },
                WithAlpha(White, 0.78f));

            // Top and bottom rolled paper cylinders
            for (int side = -1; side <= 1; side += 2)
            {
                float ry = side * 0.56f;
                c.PaintShape(
                    p =>
                    {
                        Vector2 q = Rot(p, Vector2.zero, -35f);
                        return SdRoundedBox(q, new Vector2(0f, ry), new Vector2(0.56f, 0.13f), 0.11f);
                    },
                    Hex("#E6F4FF"), Hex("#8DBAE8"), OutlineDark, 0.044f, 0.24f, 0.28f);
            }

            // Golden ribbon clasp accent
            c.PaintShape(
                p =>
                {
                    Vector2 q = Rot(p, Vector2.zero, -35f);
                    return SdRoundedBox(q, new Vector2(0.28f, -0.56f), new Vector2(0.08f, 0.15f), 0.03f);
                },
                Hex("#FFE866"), Hex("#CC7808"), OutlineDark, 0.028f);
        }

        // =====================================================================
        // 8. 9-SLICED UI CHROME (8, 28px BORDER ON 128x128) — MODERN MONOCHROME FROSTED-GLASS
        // =====================================================================

        private static void DrawNineSliceGlassPanel(PixelCanvas c, float cornerPx, bool isCard)
        {
            // Pure neutral white-tinted glassmorphic base (R=G=B, 100% opaque center A=255 so modal cards
            // NEVER bleed through), 24-26px anti-aliased rounded corners, luminous frosted-white top-edge
            // refraction highlight (rgba(255,255,255,0.28)), razor-thin crisp silver border (rgba(255,255,255,0.16)),
            // and subtle pure-neutral soft drop shadow bevel inside the 28px 9-slice border.
            float half = 0.955f;
            float rad = cornerPx / 64f;
            float borderW = 0.024f;
            float shadowW = 0.042f;
            float aa = c.PixelStep * 1.15f;

            // Pure neutral R=G=B glass luminance gradient so rim & top highlight pop crisply under dark obsidian tints
            float topLum = isCard ? 0.90f : 0.88f;
            float botLum = isCard ? 0.78f : 0.75f;
            Color topNeutral = new Color(topLum, topLum, topLum, 1f);
            Color botNeutral = new Color(botLum, botLum, botLum, 1f);
            Color outerShadow = new Color(0f, 0f, 0f, 0.56f);

            c.ForEachPixel(p =>
            {
                float d = SdRoundedBox(p, Vector2.zero, new Vector2(half, half), rad);
                if (d > shadowW + aa)
                {
                    return Color.clear;
                }

                // Soft neutral outer drop shadow bevel outside panel edge
                if (d > aa)
                {
                    float shadowFalloff = 1f - SmoothStep(0f, shadowW + aa, d);
                    float yBias = p.y < 0f ? 1.18f : 0.68f;
                    return WithAlpha(outerShadow, outerShadow.a * shadowFalloff * shadowFalloff * yBias);
                }

                float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
                Color fill = Color.Lerp(botNeutral, topNeutral, vGrad);

                // Subtle frosted-glass upper surface sheen (pure neutral R=G=B)
                float glassSheen = SmoothStep(0.32f, 0.96f, vGrad) * 0.07f;
                fill = Lighten(fill, glassSheen);

                // Razor-thin crisp silver border (rgba(255,255,255,0.16) lift, stronger along upper edge)
                float innerMask = 1f - SmoothStep(-borderW - aa, -borderW + aa, d);
                Color borderTint = Color.Lerp(fill, Color.white, 0.42f + SmoothStep(0.45f, 0.98f, vGrad) * 0.48f);
                Color col = Color.Lerp(borderTint, fill, innerMask);

                // Luminous crisp frosted-white top-edge refraction highlight (rgba(255,255,255,0.28) lift)
                float topEdgeDist = Mathf.Abs(d + borderW * 0.85f);
                if (p.y > 0.58f && d <= 0f)
                {
                    float topBand = (1f - SmoothStep(0f, 0.034f, topEdgeDist)) * SmoothStep(0.58f, 0.88f, p.y);
                    col = Color.Lerp(col, Color.white, Mathf.Clamp01(topBand * 0.72f));
                }

                // Anti-aliased outer edge blend with soft shadow; center is 100% opaque (A = 1.0)
                float edgeMask = 1f - SmoothStep(-aa, aa, d);
                Color finalCol = Color.Lerp(outerShadow, col, edgeMask);
                finalCol.a = Mathf.Lerp(outerShadow.a, 1f, edgeMask);
                return finalCol;
            });
        }

        private static void DrawNineSliceModernButton(PixelCanvas c, Color topCol, Color botCol, Color lipCol)
        {
            // Pure neutral frosted-glass pill button (R=G=B, zero hue tint) with crisp top specular sheen (0.24),
            // subtle hairline silver rim (rgba(255,255,255,0.20)), and subtle bottom depth lip inside 28px 9-slice border.
            const float half = 0.955f;
            const float rad = 0.375f; // 24px smooth pill corners inside 28px 9-slice border
            const float borderW = 0.022f;
            const float shadowW = 0.042f;
            float aa = c.PixelStep * 1.15f;
            Color outerShadow = new Color(0f, 0f, 0f, 0.50f);

            c.ForEachPixel(p =>
            {
                float d = SdRoundedBox(p, Vector2.zero, new Vector2(half, half), rad);
                if (d > shadowW + aa)
                {
                    return Color.clear;
                }

                if (d > aa)
                {
                    float shadowFalloff = 1f - SmoothStep(0f, shadowW + aa, d);
                    float yBias = p.y < 0f ? 1.22f : 0.52f;
                    return WithAlpha(outerShadow, outerShadow.a * shadowFalloff * shadowFalloff * yBias);
                }

                float vGrad = Mathf.Clamp01(p.y * 0.52f + 0.48f);
                Color fill = Color.Lerp(botCol, topCol, vGrad);

                // Subtle bottom sculpted depth lip (inside bottom 28px border, y < -0.74)
                float lipMask = 1f - SmoothStep(-0.79f - aa, -0.72f + aa, p.y);
                fill = Color.Lerp(fill, lipCol, lipMask * 0.52f);

                // Crisp top specular glass sheen (0.24)
                float topGloss = SmoothStep(0.30f, 0.94f, p.y) * 0.24f;
                fill = Lighten(fill, topGloss);

                // Subtle hairline silver rim (rgba(255,255,255,0.20) brightens cleanly on top edge)
                float rimMask = 1f - SmoothStep(-borderW - aa, -borderW + aa, d);
                Color rimHighlight = Color.Lerp(lipCol, Color.white, 0.55f + SmoothStep(-0.10f, 0.85f, p.y) * 0.45f);
                Color col = Color.Lerp(rimHighlight, fill, rimMask);

                // Crisp top-edge frosted specular refraction line
                if (p.y > 0.62f && d <= 0f)
                {
                    float topEdgeDist = Mathf.Abs(d + borderW * 0.9f);
                    float topLine = (1f - SmoothStep(0f, 0.028f, topEdgeDist)) * SmoothStep(0.62f, 0.90f, p.y);
                    col = Color.Lerp(col, Color.white, topLine * 0.65f);
                }

                float edgeMask = 1f - SmoothStep(-aa, aa, d);
                Color finalCol = Color.Lerp(outerShadow, col, edgeMask);
                finalCol.a = Mathf.Lerp(outerShadow.a, 1f, edgeMask);
                return finalCol;
            });
        }

        private static void DrawNineSliceModernTab(
            PixelCanvas c,
            Color topBg,
            Color botBg,
            Color rimColor,
            Color indicatorColor,
            bool isActive)
        {
            // Active: sleek frosted graphite-silver glass pill (#262932 -> #1A1C23) with pure-white top indicator bar.
            // Inactive: ultra-clean obsidian smoke (#0C0D11) with faint hairline silver rim.
            const float half = 0.955f;
            const float rad = 0.34f; // ~22px sleek rounded nav pill inside 28px border
            const float rimW = 0.024f;
            const float shadowW = 0.038f;
            float aa = c.PixelStep * 1.15f;
            Color outerShadow = new Color(0f, 0f, 0f, isActive ? 0.52f : 0.28f);

            c.ForEachPixel(p =>
            {
                float d = SdRoundedBox(p, Vector2.zero, new Vector2(half, half), rad);
                if (d > shadowW + aa)
                {
                    return Color.clear;
                }

                if (d > aa)
                {
                    float shadowFalloff = 1f - SmoothStep(0f, shadowW + aa, d);
                    return WithAlpha(outerShadow, outerShadow.a * shadowFalloff * shadowFalloff);
                }

                float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
                Color fill = Color.Lerp(botBg, topBg, vGrad);

                if (isActive)
                {
                    // Frosted glass upper sheen on active tab
                    float sheen = SmoothStep(0.28f, 0.95f, vGrad) * 0.12f;
                    fill = Lighten(fill, sheen);
                }

                // Crisp hairline silver rim
                float innerMask = 1f - SmoothStep(-rimW - aa, -rimW + aa, d);
                Color borderCol = Color.Lerp(fill, rimColor, rimColor.a);
                Color col = Color.Lerp(borderCol, fill, innerMask);

                // Crisp glowing PURE-WHITE top indicator bar on active tab (inside top 28px border)
                if (isActive && p.y > 0.68f)
                {
                    float glowMask = SmoothStep(0.68f, 0.90f, p.y) * 0.24f;
                    col = Color.Lerp(col, indicatorColor, glowMask);

                    float barDist = SdRoundedBox(p, new Vector2(0f, 0.875f), new Vector2(0.56f, 0.040f), 0.036f);
                    if (barDist < aa)
                    {
                        float barAlpha = 1f - SmoothStep(-aa, aa, barDist);
                        col = Color.Lerp(col, indicatorColor, barAlpha * 0.98f);
                    }
                }

                float edgeMask = 1f - SmoothStep(-aa, aa, d);
                Color finalCol = Color.Lerp(outerShadow, col, edgeMask);
                finalCol.a = Mathf.Lerp(outerShadow.a, fill.a, edgeMask);
                return finalCol;
            });
        }
    }
}
