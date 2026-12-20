using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SurvivorIO.Editor
{
    /// <summary>
    /// One-click release optimizer and exporter for Android APK (ARM64 IL2CPP) and WebGL (Gzip + Fallback, Wasm2023, DiskSize).
    /// Applies Player Settings, persists to ProjectSettings/ProjectSettings.asset, and exports cleanly to Builds/.
    /// </summary>
    public static class ReleaseBuildPipeline
    {
        private static readonly string[] BuildScenes =
        {
            "Assets/_Project/Scenes/MainMenu.unity",
            "Assets/_Project/Scenes/MainGame.unity"
        };

        private const string AndroidOutputPath = "Builds/Android/SurvivorIO.apk";
        private const string WebGLOutputPath = "Builds/WebGL";

        [MenuItem("Tools/SurvivorIO/1. Apply Release Optimizations (Android + WebGL)")]
        public static string ApplyAllReleaseOptimizations()
        {
            // Shared app metadata & stripping
            PlayerSettings.companyName = "SurvivorStudio";
            PlayerSettings.productName = "Survivor.io";
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.stripUnusedMeshComponents = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.bakeCollisionMeshes = true;

            // --- ANDROID RELEASE OPTIMIZATIONS ---
            NamedBuildTarget androidTarget = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(androidTarget, "com.survivorstudio.survivorio");
            PlayerSettings.SetScriptingBackend(androidTarget, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(androidTarget, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.SetManagedStrippingLevel(androidTarget, ManagedStrippingLevel.Medium);
            PlayerSettings.SetIl2CppCodeGeneration(androidTarget, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.forceSDCardPermission = false;
            EditorUserBuildSettings.buildAppBundle = false; // APK export

            // --- WEBGL RELEASE OPTIMIZATIONS (per Unity 6 optimize-web guidelines) ---
            NamedBuildTarget webTarget = NamedBuildTarget.WebGL;
            PlayerSettings.SetApiCompatibilityLevel(webTarget, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.SetManagedStrippingLevel(webTarget, ManagedStrippingLevel.Medium);
            PlayerSettings.SetIl2CppCodeGeneration(webTarget, Il2CppCodeGeneration.OptimizeSize);
            // Gzip + Decompression Fallback = true ensures small payload AND works on any static host or local server
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.wasm2023 = true;
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.maximumMemorySize = 1024;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.WebGL.template = "APPLICATION:Default";
            PlayerSettings.defaultWebScreenWidth = 540;
            PlayerSettings.defaultWebScreenHeight = 960;
            PlayerSettings.runInBackground = false;
            UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSize;

            // Quality & VSync (0 lets mobile lock 60fps and WebGL follow requestAnimationFrame)
            QualitySettings.vSyncCount = 0;

            // Ensure Build Settings scene list is locked [0: MainMenu, 1: MainGame]
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BuildScenes[0], true),
                new EditorBuildSettingsScene(BuildScenes[1], true)
            };

            // Persist all ProjectSettings cleanly to disk!
            AssetDatabase.SaveAssets();

            string report = string.Format(
                "ReleaseOptimizations APPLIED | Pkg={0} | StripEngine={1} | Android={2}/{3}/{4}/APK | WebGL={5}/Fallback={6}/Wasm2023={7}/CodeOpt={8}/Mem={9}..{10}MB/Res={11}x{12}",
                PlayerSettings.GetApplicationIdentifier(androidTarget),
                PlayerSettings.stripEngineCode,
                PlayerSettings.GetScriptingBackend(androidTarget),
                PlayerSettings.Android.targetArchitectures,
                PlayerSettings.GetManagedStrippingLevel(androidTarget),
                PlayerSettings.WebGL.compressionFormat,
                PlayerSettings.WebGL.decompressionFallback,
                PlayerSettings.WebGL.wasm2023,
                UnityEditor.WebGL.UserBuildSettings.codeOptimization,
                PlayerSettings.WebGL.initialMemorySize,
                PlayerSettings.WebGL.maximumMemorySize,
                PlayerSettings.defaultWebScreenWidth,
                PlayerSettings.defaultWebScreenHeight);
            Debug.Log("[ReleaseBuildPipeline] " + report);
            return report;
        }

        [MenuItem("Tools/SurvivorIO/2. Export Android APK")]
        public static string BuildAndroidApk()
        {
            ApplyAllReleaseOptimizations();

            string fullPath = Path.GetFullPath(AndroidOutputPath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }

            EditorUserBuildSettings.buildAppBundle = false;

            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = BuildScenes,
                locationPathName = AndroidOutputPath,
                target = BuildTarget.Android,
                options = BuildOptions.CompressWithLz4HC
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary s = report.summary;
            long fileBytes = File.Exists(fullPath) ? new FileInfo(fullPath).Length : 0L;
            string result = string.Format(
                "ANDROID_BUILD | Result={0} | Time={1:0.0}s | Errors={2} | Warnings={3} | ApkMB={4:0.00} | Path={5}",
                s.result,
                s.totalTime.TotalSeconds,
                s.totalErrors,
                s.totalWarnings,
                fileBytes / (1024.0 * 1024.0),
                fullPath);
            Debug.Log("[ReleaseBuildPipeline] " + result);
            return result;
        }

        [MenuItem("Tools/SurvivorIO/3. Export WebGL Build")]
        public static string BuildWebGL()
        {
            ApplyAllReleaseOptimizations();

            string fullPath = Path.GetFullPath(WebGLOutputPath);
            if (!Directory.Exists(fullPath))
            {
                Directory.CreateDirectory(fullPath);
            }

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            }

            UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSize;

            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = BuildScenes,
                locationPathName = WebGLOutputPath,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary s = report.summary;
            long totalBytes = ComputeDirectorySize(fullPath);
            string result = string.Format(
                "WEBGL_BUILD | Result={0} | Time={1:0.0}s | Errors={2} | Warnings={3} | TotalMB={4:0.00} | Path={5}",
                s.result,
                s.totalTime.TotalSeconds,
                s.totalErrors,
                s.totalWarnings,
                totalBytes / (1024.0 * 1024.0),
                fullPath);
            Debug.Log("[ReleaseBuildPipeline] " + result);
            return result;
        }

        private static long ComputeDirectorySize(string dirPath)
        {
            if (!Directory.Exists(dirPath))
            {
                return 0L;
            }

            long total = 0L;
            string[] files = Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                total += new FileInfo(files[i]).Length;
            }
            return total;
        }
    }
}
