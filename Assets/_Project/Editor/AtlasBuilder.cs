// [UNITY-SKILL:SPRITEATLAS]
// [TYPE:PREBUILD]
// Option A: Built-in Data (includeInBuild = true) for Survivor.io Unity 6.7 Android 2D URP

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
    /// Configures all gameplay & UI sprite importers (PPU 100, 9-slice borders, Android ASTC 6x6)
    /// and builds/updates SpriteAtlas V2 assets (GameplayAtlas & UIAtlas) with Option A (Built-in Data).
    /// Runs automatically during Unity builds via IPreprocessBuildWithReport and exposes public static
    /// entry points for scene integration tooling.
    /// </summary>
    public sealed class AtlasBuilder : IPreprocessBuildWithReport
    {
        public const string GameplayArtFolder = "Assets/_Project/Art/Gameplay";
        public const string UIArtFolder = "Assets/_Project/Art/UI";
        public const string AtlasOutputFolder = "Assets/_Project/Atlases";

        public const string GameplayAtlasPath = "Assets/_Project/Atlases/GameplayAtlas.spriteatlasv2";
        public const string UIAtlasPath = "Assets/_Project/Atlases/UIAtlas.spriteatlasv2";

        public const float DefaultPixelsPerUnit = 100f;
        /// <summary>
        /// spr_ground_chunk.png is 1024x1024 at PPU 100 => 10.24 x 10.24 world units per seamless chunk.
        /// </summary>
        public const float GroundChunkWorldSize = 10.24f;

        private const int MaxAtlasTextureSize = 2048;
        private const int AtlasPadding = 4;

        private static readonly Dictionary<string, Vector4> NineSliceBorders =
            new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase)
            {
                { "ui_panel_9slice", new Vector4(28f, 28f, 28f, 28f) },
                { "ui_card_normal", new Vector4(28f, 28f, 28f, 28f) },
                { "ui_card_evo", new Vector4(28f, 28f, 28f, 28f) },
                { "ui_bar_bg", new Vector4(16f, 16f, 16f, 16f) },
                { "ui_bar_fill", new Vector4(16f, 16f, 16f, 16f) },
                { "ui_slot_frame", new Vector4(16f, 16f, 16f, 16f) }
            };

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            Debug.Log("[AtlasBuilder] Running prebuild sprite import & SpriteAtlas V2 generation...");
            ConfigureAllSpriteImporters();
            BuildAllAtlases();
        }

        /// <summary>
        /// Configures TextureImporter settings for every texture under Gameplay & UI art folders:
        /// Sprite (Single), PPU 100 (spr_ground_chunk 1024px = 10.24 world units), Bilinear,
        /// no mipmaps, Clamp wrap mode, 9-slice borders on UI panels/cards/bars/slots, and
        /// Android ASTC_6x6 platform override (maxTextureSize 2048).
        /// </summary>
        public static void ConfigureAllSpriteImporters()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var searchFolders = new List<string>(2);
            if (AssetDatabase.IsValidFolder(GameplayArtFolder))
            {
                searchFolders.Add(GameplayArtFolder);
            }
            if (AssetDatabase.IsValidFolder(UIArtFolder))
            {
                searchFolders.Add(UIArtFolder);
            }

            if (searchFolders.Count == 0)
            {
                Debug.LogWarning("[AtlasBuilder] Neither Gameplay nor UI art folders exist in Assets/_Project/Art.");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", searchFolders.ToArray());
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

            Debug.Log($"[AtlasBuilder] Configured {configuredCount} sprite TextureImporters (PPU={DefaultPixelsPerUnit}, Android ASTC_6x6).");
        }

        /// <summary>
        /// Enables SpritePackerMode.SpriteAtlasV2, reads it back to confirm, and builds/updates
        /// GameplayAtlas.spriteatlasv2 and UIAtlas.spriteatlasv2 using the strict SpriteAtlas V2
        /// two-step workflow (SpriteAtlasAsset -> Save -> ImportAsset -> SpriteAtlasImporter -> SaveAndReimport).
        /// </summary>
        public static void BuildAllAtlases()
        {
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            SpritePackerMode verifiedMode = EditorSettings.spritePackerMode;
            if (verifiedMode == SpritePackerMode.Disabled)
            {
                Debug.LogError("[AtlasBuilder] Failed to enable SpriteAtlasV2 packer mode; EditorSettings.spritePackerMode is still Disabled.");
            }
            else
            {
                Debug.Log($"[AtlasBuilder] Confirmed EditorSettings.spritePackerMode = {verifiedMode}");
            }

            EnsureDirectoryExists(AtlasOutputFolder);

            BuildAtlasFromFolder(
                GameplayArtFolder,
                GameplayAtlasPath,
                enableTightPacking: true,
                enableRotation: false,
                includeInBuild: true);

            BuildAtlasFromFolder(
                UIArtFolder,
                UIAtlasPath,
                enableTightPacking: false,
                enableRotation: false,
                includeInBuild: true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>
        /// Full entry point for editor/integration pipelines: force-regenerates the 6 modern UI chrome
        /// PNGs (keeping all gameplay/icon art intact), configures all sprite importers, creates/updates
        /// both V2 atlases, and packs them via SpriteAtlasUtility.PackAtlases for immediate editor preview.
        /// </summary>
        public static void BuildAll()
        {
            GenerateModernUIChromeTextures();
            ConfigureAllSpriteImporters();
            BuildAllAtlases();

            var atlasesToPack = new List<SpriteAtlas>(2);
            SpriteAtlas gameplayAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(GameplayAtlasPath);
            SpriteAtlas uiAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(UIAtlasPath);

            if (gameplayAtlas != null)
            {
                atlasesToPack.Add(gameplayAtlas);
            }
            if (uiAtlas != null)
            {
                atlasesToPack.Add(uiAtlas);
            }

            if (atlasesToPack.Count > 0)
            {
                SpriteAtlasUtility.PackAtlases(
                    atlasesToPack.ToArray(),
                    EditorUserBuildSettings.activeBuildTarget,
                    false);

                foreach (SpriteAtlas atlas in atlasesToPack)
                {
                    Debug.Log($"[AtlasBuilder] Preview packed '{atlas.name}' -> spriteCount={atlas.spriteCount}, packerMode={EditorSettings.spritePackerMode}");
                }
            }
            else
            {
                Debug.LogWarning("[AtlasBuilder] No SpriteAtlas assets found to preview pack.");
            }
        }

        private static void BuildAtlasFromFolder(
            string spriteFolder,
            string atlasPath,
            bool enableTightPacking,
            bool enableRotation,
            bool includeInBuild)
        {
            if (!AssetDatabase.IsValidFolder(spriteFolder))
            {
                Debug.LogWarning($"[AtlasBuilder] Sprite folder not found: {spriteFolder}");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { spriteFolder });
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
                Debug.LogWarning($"[AtlasBuilder] No sprites found in {spriteFolder}; skipping {atlasPath}.");
                return;
            }

            // Step 1: Author packables on SpriteAtlasAsset (editor-only)
            SpriteAtlasAsset atlasAsset = null;
            if (File.Exists(atlasPath))
            {
                atlasAsset = SpriteAtlasAsset.Load(atlasPath);
                if (atlasAsset != null)
                {
                    SpriteAtlas existingRuntimeAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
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
                EnsureDirectoryExists(Path.GetDirectoryName(atlasPath));
            }

            atlasAsset.Add(sprites);
            SpriteAtlasAsset.Save(atlasAsset, atlasPath);
            AssetDatabase.ImportAsset(atlasPath, ImportAssetOptions.ForceUpdate);

            // Step 2: Configure all settings via SpriteAtlasImporter (never deprecated SpriteAtlasAsset setters)
            ConfigureAtlasImporter(atlasPath, enableTightPacking, enableRotation, includeInBuild);

            Debug.Log($"[AtlasBuilder] Built '{atlasPath}' with {sprites.Length} sprites (tightPacking={enableTightPacking}, rotation={enableRotation}, includeInBuild={includeInBuild}).");
        }

        private static void ConfigureAtlasImporter(
            string atlasPath,
            bool enableTightPacking,
            bool enableRotation,
            bool includeInBuild)
        {
            SpriteAtlasImporter importer = AssetImporter.GetAtPath(atlasPath) as SpriteAtlasImporter;
            if (importer == null)
            {
                Debug.LogError($"[AtlasBuilder] Could not obtain SpriteAtlasImporter at {atlasPath}");
                return;
            }

            SpriteAtlasPackingSettings packingSettings = importer.packingSettings;
            packingSettings.padding = AtlasPadding;
            packingSettings.enableTightPacking = enableTightPacking;
            packingSettings.enableRotation = enableRotation;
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

            importer.includeInBuild = includeInBuild;
            importer.SaveAndReimport();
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
        // MODERN GLASSMORPHIC UI CHROME GENERATOR (UIArtFolder — 6 CHROME PNGs ONLY)
        // =====================================================================

        /// <summary>
        /// Force-regenerates ONLY the 6 gameplay UI chrome PNGs in Assets/_Project/Art/UI/
        /// (ui_panel_9slice, ui_card_normal, ui_card_evo, ui_bar_bg, ui_bar_fill, ui_slot_frame)
        /// using 2x-supersampled anti-aliased SDF rendering. All icons & gameplay sprites stay intact.
        /// </summary>
        public static void GenerateModernUIChromeTextures()
        {
            EnsureDirectoryExists(UIArtFolder);

            WriteSupersampledPng(Path.Combine(UIArtFolder, "ui_panel_9slice.png"), 128, ShadeNeutralGlassPanel);
            WriteSupersampledPng(Path.Combine(UIArtFolder, "ui_card_normal.png"), 128, ShadeMonochromeGlassCard);
            WriteSupersampledPng(Path.Combine(UIArtFolder, "ui_card_evo.png"), 128, ShadeEvoGlassCard);
            WriteSupersampledPng(Path.Combine(UIArtFolder, "ui_bar_bg.png"), 64, ShadePillBarBg);
            WriteSupersampledPng(Path.Combine(UIArtFolder, "ui_bar_fill.png"), 64, ShadePillBarFill);
            WriteSupersampledPng(Path.Combine(UIArtFolder, "ui_slot_frame.png"), 96, ShadeSlotFrame);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[AtlasBuilder] Force-regenerated 6 Modern Monochrome Frosted-Glass UI chrome PNGs in " + UIArtFolder + ".");
        }

        private static void WriteSupersampledPng(string outputPath, int targetSize, Func<Vector2, float, Color> shader)
        {
            int superSize = targetSize * 2;
            float inv = 2f / superSize;
            float pixelStep = 2f / superSize;
            Color[] buf = new Color[superSize * superSize];

            for (int y = 0; y < superSize; y++)
            {
                float ny = (y + 0.5f) * inv - 1f;
                for (int x = 0; x < superSize; x++)
                {
                    float nx = (x + 0.5f) * inv - 1f;
                    buf[y * superSize + x] = shader(new Vector2(nx, ny), pixelStep);
                }
            }

            Color32[] pixels = new Color32[targetSize * targetSize];
            for (int ty = 0; ty < targetSize; ty++)
            {
                for (int tx = 0; tx < targetSize; tx++)
                {
                    float sr = 0f, sg = 0f, sb = 0f, sa = 0f;
                    for (int sy = 0; sy < 2; sy++)
                    {
                        int y = ty * 2 + sy;
                        for (int sx = 0; sx < 2; sx++)
                        {
                            int x = tx * 2 + sx;
                            Color c = buf[y * superSize + x];
                            sr += c.r * c.a;
                            sg += c.g * c.a;
                            sb += c.b * c.a;
                            sa += c.a;
                        }
                    }

                    float avgA = sa * 0.25f;
                    if (sa > 0.0005f)
                    {
                        pixels[ty * targetSize + tx] = new Color(
                            Mathf.Clamp01(sr / sa),
                            Mathf.Clamp01(sg / sa),
                            Mathf.Clamp01(sb / sa),
                            Mathf.Clamp01(avgA));
                    }
                    else
                    {
                        pixels[ty * targetSize + tx] = Color.clear;
                    }
                }
            }

            Texture2D tex = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            byte[] png = ImageConversion.EncodeToPNG(tex);
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(outputPath, png);
        }

        private static Color ShadeNeutralGlassPanel(Vector2 p, float pixelStep)
        {
            // Pure neutral white-tinted frosted-glass panel (R=G=B, 100% opaque center A=255, 28px 9-slice border)
            // so Image.color tints cleanly into obsidian/graphite glass with crisp frosted edge refraction.
            const float half = 0.955f;
            const float rad = 0.390f; // ~25px anti-aliased corner radius inside 28px border
            const float borderW = 0.024f;
            const float shadowW = 0.042f;
            float aa = pixelStep * 1.15f;

            float d = SdRoundedBox(p, new Vector2(half, half), rad);
            if (d > shadowW + aa) return Color.clear;

            Color outerShadow = new Color(0f, 0f, 0f, 0.56f);
            if (d > aa)
            {
                float sf = 1f - SmoothStep(0f, shadowW + aa, d);
                return WithAlpha(outerShadow, outerShadow.a * sf * sf * (p.y < 0f ? 1.18f : 0.68f));
            }

            float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
            Color fill = Color.Lerp(new Color(0.76f, 0.76f, 0.76f, 1f), new Color(0.89f, 0.89f, 0.89f, 1f), vGrad);
            fill = Lighten(fill, SmoothStep(0.32f, 0.96f, vGrad) * 0.07f);

            float innerMask = 1f - SmoothStep(-borderW - aa, -borderW + aa, d);
            Color rim = Color.Lerp(fill, Color.white, 0.42f + SmoothStep(0.45f, 0.98f, vGrad) * 0.48f);
            Color col = Color.Lerp(rim, fill, innerMask);

            if (p.y > 0.58f && d <= 0f)
            {
                float topEdgeDist = Mathf.Abs(d + borderW * 0.85f);
                float topBand = (1f - SmoothStep(0f, 0.034f, topEdgeDist)) * SmoothStep(0.58f, 0.88f, p.y);
                col = Color.Lerp(col, Color.white, Mathf.Clamp01(topBand * 0.72f));
            }

            float edgeMask = 1f - SmoothStep(-aa, aa, d);
            Color finalCol = Color.Lerp(outerShadow, col, edgeMask);
            finalCol.a = Mathf.Lerp(outerShadow.a, 1f, edgeMask);
            return finalCol;
        }

        private static Color ShadeMonochromeGlassCard(Vector2 p, float pixelStep)
        {
            // Pure Modern Monochrome Frosted-Glass upgrade card (used with Color.white tint in UpgradeCardUI):
            // 100% opaque obsidian center (A=255), 25px anti-aliased corners, frosted-white top refraction
            // highlight (rgba(255,255,255,0.28)), razor-thin silver border (rgba(255,255,255,0.16)).
            const float half = 0.955f;
            const float rad = 0.390f; // ~25px corner radius inside 28px border
            const float borderW = 0.025f;
            const float shadowW = 0.042f;
            float aa = pixelStep * 1.15f;

            float d = SdRoundedBox(p, new Vector2(half, half), rad);
            if (d > shadowW + aa) return Color.clear;

            Color outerShadow = new Color(0f, 0f, 0f, 0.62f);
            if (d > aa)
            {
                float sf = 1f - SmoothStep(0f, shadowW + aa, d);
                return WithAlpha(outerShadow, outerShadow.a * sf * sf * (p.y < 0f ? 1.18f : 0.70f));
            }

            float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
            Color topBg = new Color(0.114f, 0.122f, 0.145f, 1f); // Frosted Graphite-Obsidian
            Color botBg = new Color(0.067f, 0.071f, 0.086f, 1f); // Deep Obsidian
            Color fill = Color.Lerp(botBg, topBg, vGrad);

            // Subtle neutral frosted sheen across upper half
            fill = Lighten(fill, SmoothStep(0.34f, 0.96f, vGrad) * 0.055f);

            // Razor-thin crisp silver border rgba(255,255,255,0.16) -> brighter toward top edge
            float innerMask = 1f - SmoothStep(-borderW - aa, -borderW + aa, d);
            Color rimBase = Color.Lerp(fill, Color.white, 0.16f);
            Color rimTop = Color.Lerp(fill, Color.white, 0.28f);
            Color rim = Color.Lerp(rimBase, rimTop, SmoothStep(0.45f, 0.95f, vGrad));
            Color col = Color.Lerp(rim, fill, innerMask);

            // Luminous crisp frosted-white top-edge refraction highlight (rgba(255,255,255,0.28))
            if (p.y > 0.58f && d <= 0f)
            {
                float topEdgeDist = Mathf.Abs(d + borderW * 0.85f);
                float topBand = (1f - SmoothStep(0f, 0.032f, topEdgeDist)) * SmoothStep(0.58f, 0.88f, p.y);
                col = Color.Lerp(col, Color.white, topBand * 0.28f);
            }

            float edgeMask = 1f - SmoothStep(-aa, aa, d);
            Color finalCol = Color.Lerp(outerShadow, col, edgeMask);
            finalCol.a = Mathf.Lerp(outerShadow.a, 1f, edgeMask);
            return finalCol;
        }

        private static Color ShadeEvoGlassCard(Vector2 p, float pixelStep)
        {
            // Sleek frosted obsidian-platinum glass EVO card (128x128, 28px border, A=255 opaque center)
            // with a bright luminous pure-white/silver double-rim glow — ZERO purple/gold tint!
            const float half = 0.950f;
            const float rad = 0.390f;
            const float outerRimW = 0.030f;
            const float innerRimOffset = 0.068f;
            const float innerRimW = 0.016f;
            const float shadowW = 0.048f;
            float aa = pixelStep * 1.15f;

            float d = SdRoundedBox(p, new Vector2(half, half), rad);
            if (d > shadowW + aa) return Color.clear;

            Color platinumGlow = new Color(0.95f, 0.96f, 0.98f, 1f);
            Color silverGlow = new Color(0.76f, 0.79f, 0.84f, 1f);
            float diagMix = Mathf.Clamp01((p.x * 0.35f + p.y * 0.65f) * 0.5f + 0.5f);
            Color rimAccent = Color.Lerp(silverGlow, platinumGlow, diagMix);

            // Soft luminous white/silver outer halo
            if (d > aa)
            {
                float sf = 1f - SmoothStep(0f, shadowW + aa, d);
                return WithAlpha(rimAccent, 0.38f * sf * sf);
            }

            float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
            Color topBg = new Color(0.155f, 0.165f, 0.195f, 1f); // Frosted Platinum-Obsidian
            Color botBg = new Color(0.082f, 0.088f, 0.106f, 1f); // Deep Obsidian
            Color fill = Color.Lerp(botBg, topBg, vGrad);

            // Subtle platinum inner aura near border
            float innerAura = 1f - SmoothStep(-0.18f, -0.02f, d);
            fill = Color.Lerp(fill, platinumGlow, (1f - innerAura) * 0.14f);

            // Secondary crisp inner silver hairline (double-rim glow)
            float secondRimDist = Mathf.Abs(d + innerRimOffset);
            float secondRimMask = 1f - SmoothStep(innerRimW * 0.5f, innerRimW + aa, secondRimDist);
            fill = Color.Lerp(fill, Color.white, secondRimMask * 0.34f);

            // Primary outer luminous pure-white/silver rim
            float innerMask = 1f - SmoothStep(-outerRimW - aa, -outerRimW + aa, d);
            Color col = Color.Lerp(Lighten(rimAccent, 0.25f), fill, innerMask);

            // Extra top refraction flare
            if (p.y > 0.58f && d <= 0f)
            {
                float topEdgeDist = Mathf.Abs(d + outerRimW * 0.85f);
                float topBand = (1f - SmoothStep(0f, 0.034f, topEdgeDist)) * SmoothStep(0.58f, 0.88f, p.y);
                col = Color.Lerp(col, Color.white, topBand * 0.40f);
            }

            float edgeMask = 1f - SmoothStep(-aa, aa, d);
            Color finalCol = Color.Lerp(WithAlpha(rimAccent, 0.38f), col, edgeMask);
            finalCol.a = Mathf.Lerp(0.38f, 1f, edgeMask);
            return finalCol;
        }

        private static Color ShadePillBarBg(Vector2 p, float pixelStep)
        {
            // Pure neutral monochrome frosted-glass pill bar track (64x64, 16px border, R=G=B).
            const float half = 0.94f;
            const float rad = 0.44f; // ~14px pill radius inside 16px border
            const float borderW = 0.042f;
            float aa = pixelStep * 1.15f;

            float d = SdRoundedBox(p, new Vector2(half, half), rad);
            if (d > aa) return Color.clear;

            float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
            // Slightly darker top (recessed frosted track)
            Color fill = Color.Lerp(new Color(0.92f, 0.92f, 0.92f, 1f), new Color(0.76f, 0.76f, 0.76f, 1f), vGrad);

            float innerMask = 1f - SmoothStep(-borderW - aa, -borderW + aa, d);
            Color rim = Color.Lerp(Color.white, new Color(0.66f, 0.66f, 0.66f, 1f), vGrad);
            Color col = Color.Lerp(rim, fill, innerMask);
            col.a = 1f - SmoothStep(-aa, aa, d);
            return col;
        }

        private static Color ShadePillBarFill(Vector2 p, float pixelStep)
        {
            // Pure neutral monochrome frosted-glass pill fill/button (64x64, 16px border, R=G=B)
            // with crisp 0.24 top specular sheen, subtle hairline silver rim, and bottom depth lip.
            const float half = 0.94f;
            const float rad = 0.44f;
            const float borderW = 0.034f;
            float aa = pixelStep * 1.15f;

            float d = SdRoundedBox(p, new Vector2(half, half), rad);
            if (d > aa) return Color.clear;

            float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
            Color fill = Color.Lerp(new Color(0.84f, 0.84f, 0.84f, 1f), Color.white, vGrad);

            // Subtle bottom depth lip
            float lipMask = 1f - SmoothStep(-0.78f - aa, -0.68f + aa, p.y);
            fill = Color.Lerp(fill, new Color(0.66f, 0.66f, 0.66f, 1f), lipMask * 0.42f);

            // Crisp top specular sheen (0.24)
            float gloss = SmoothStep(0.24f, 0.92f, p.y) * 0.24f;
            fill = Lighten(fill, gloss);

            float innerMask = 1f - SmoothStep(-borderW - aa, -borderW + aa, d);
            Color rim = Color.Lerp(new Color(0.76f, 0.76f, 0.76f, 1f), Color.white, vGrad);
            Color col = Color.Lerp(rim, fill, innerMask);
            col.a = 1f - SmoothStep(-aa, aa, d);
            return col;
        }

        private static Color ShadeSlotFrame(Vector2 p, float pixelStep)
        {
            // Pure neutral monochrome frosted-glass rounded square slot frame (96x96, 16px border, R=G=B).
            const float half = 0.945f;
            const float rad = 0.27f; // ~13px corner radius inside 16px border
            const float borderW = 0.044f;
            const float shadowW = 0.045f;
            float aa = pixelStep * 1.15f;

            float d = SdRoundedBox(p, new Vector2(half, half), rad);
            if (d > shadowW + aa) return Color.clear;

            Color outerShadow = new Color(0f, 0f, 0f, 0.46f);
            if (d > aa)
            {
                float sf = 1f - SmoothStep(0f, shadowW + aa, d);
                return WithAlpha(outerShadow, outerShadow.a * sf * sf);
            }

            float vGrad = Mathf.Clamp01(p.y * 0.5f + 0.5f);
            Color fill = Color.Lerp(new Color(0.78f, 0.78f, 0.78f, 1f), new Color(0.92f, 0.92f, 0.92f, 1f), vGrad);

            float innerMask = 1f - SmoothStep(-borderW - aa, -borderW + aa, d);
            Color rim = Color.Lerp(new Color(0.76f, 0.76f, 0.76f, 1f), Color.white, 0.35f + SmoothStep(0.35f, 0.95f, vGrad) * 0.65f);
            Color col = Color.Lerp(rim, fill, innerMask);

            float edgeMask = 1f - SmoothStep(-aa, aa, d);
            Color finalCol = Color.Lerp(outerShadow, col, edgeMask);
            finalCol.a = Mathf.Lerp(outerShadow.a, 1f, edgeMask);
            return finalCol;
        }

        private static float SdRoundedBox(Vector2 p, Vector2 halfSize, float radius)
        {
            Vector2 inner = new Vector2(Mathf.Max(0.001f, halfSize.x - radius), Mathf.Max(0.001f, halfSize.y - radius));
            Vector2 d = new Vector2(Mathf.Abs(p.x) - inner.x, Mathf.Abs(p.y) - inner.y);
            float outside = new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude;
            float inside = Mathf.Min(Mathf.Max(d.x, d.y), 0f);
            return outside + inside - radius;
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static Color Lighten(Color c, float amount)
        {
            return new Color(Mathf.Lerp(c.r, 1f, amount), Mathf.Lerp(c.g, 1f, amount), Mathf.Lerp(c.b, 1f, amount), c.a);
        }

        private static Color WithAlpha(Color c, float alpha)
        {
            return new Color(c.r, c.g, c.b, alpha);
        }
    }
}
