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
                { "ui_panel_9slice", new Vector4(24f, 24f, 24f, 24f) },
                { "ui_card_normal", new Vector4(24f, 24f, 24f, 24f) },
                { "ui_card_evo", new Vector4(24f, 24f, 24f, 24f) },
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
        /// Full entry point for editor/integration pipelines: configures all sprite importers,
        /// creates/updates both V2 atlases, and packs them via SpriteAtlasUtility.PackAtlases
        /// for immediate editor preview verification.
        /// </summary>
        public static void BuildAll()
        {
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
    }
}
