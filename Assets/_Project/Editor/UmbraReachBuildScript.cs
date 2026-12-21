using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Standalone Windows 64-bit (.exe) release build script for Umbra Reach.
/// CLI: -executeMethod UmbraReachBuildScript.PerformWindowsBuild
/// Menu: Umbra Reach ▸ Build Windows x64 (.exe)
/// </summary>
public static class UmbraReachBuildScript
{
    private const string OutputDir = "Builds/Win64";
    private const string OutputExe = "Builds/Win64/UmbraReach.exe";

    private static readonly string[] ExpectedScenes =
    {
        "Assets/_Project/Scenes/MainMenu.unity",
        "Assets/_Project/Scenes/ColonyOutpost_Level1.unity",
        "Assets/_Project/Scenes/EndScreen.unity",
    };

    [MenuItem("Umbra Reach/Build Windows x64 (.exe)", false, 40)]
    public static void PerformWindowsBuild()
    {
        try
        {
            Debug.Log("[UmbraReachBuild] Starting Standalone Windows 64-bit release build...");

            // 1. Verify exact Build Settings scene order
            string[] enabledScenes = EditorBuildSettings.scenes
                .Where(s => s != null && s.enabled && !string.IsNullOrEmpty(s.path))
                .Select(s => s.path)
                .ToArray();

            if (enabledScenes.Length < 3 ||
                enabledScenes[0] != ExpectedScenes[0] ||
                enabledScenes[1] != ExpectedScenes[1] ||
                enabledScenes[2] != ExpectedScenes[2])
            {
                Debug.LogWarning("[UmbraReachBuild] Enforcing canonical 3-scene Build Settings order (MainMenu -> Level1 -> EndScreen).");
                EditorBuildSettings.scenes = ExpectedScenes
                    .Select(p => new EditorBuildSettingsScene(p, true))
                    .ToArray();
                enabledScenes = ExpectedScenes;
            }

            foreach (string s in enabledScenes)
            {
                if (!File.Exists(s))
                    throw new FileNotFoundException($"Required scene missing on disk: {s}");
            }

            // 2. Enforce Standalone Win64 PlayerSettings (Mono2x required for Linux -> Win64 cross-compile)
            PlayerSettings.productName = "Umbra Reach";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            AssetDatabase.SaveAssets();

            // 3. Clean stale output folder so no leftover junk enters the build
            if (Directory.Exists(OutputDir))
                Directory.Delete(OutputDir, true);
            Directory.CreateDirectory(OutputDir);

            // 4. Build Win64 Release
            var options = new BuildPlayerOptions
            {
                scenes = enabledScenes,
                locationPathName = OutputExe,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log($"[UmbraReachBuild] Result={summary.result} | Size={summary.totalSize / (1024f * 1024f):0.0} MB | Time={summary.totalTime.TotalSeconds:0.0}s | Errors={summary.totalErrors} | Warnings={summary.totalWarnings}");

            if (summary.result != BuildResult.Succeeded)
            {
                foreach (BuildStep step in report.steps)
                {
                    foreach (BuildStepMessage msg in step.messages)
                    {
                        if (msg.type == LogType.Error || msg.type == LogType.Exception || msg.type == LogType.Assert)
                            Debug.LogError($"[UmbraReachBuild] [{step.name}] {msg.content}");
                    }
                }
                throw new Exception($"Windows x64 build failed with result: {summary.result} ({summary.totalErrors} errors).");
            }

            if (!File.Exists(OutputExe))
                throw new Exception($"Build reported Succeeded, but output executable was not found at {OutputExe}.");

            Debug.Log($"[UmbraReachBuild] Windows x64 build SUCCEEDED: {Path.GetFullPath(OutputExe)}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[UmbraReachBuild] FATAL BUILD FAILURE: {ex}");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else throw;
        }
    }
}
