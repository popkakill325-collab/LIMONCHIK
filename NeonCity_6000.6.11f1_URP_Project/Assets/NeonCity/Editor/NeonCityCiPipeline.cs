using System;
using System.IO;
using System.Linq;
using System.Text;
using Build.Reporting;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace NeonCity.Editor
{
    /// <summary>
    /// Reproducible CI pipeline: bake the full city, build packed Addressables,
    /// select the packed Play Mode data builder, and produce a Linux player.
    /// </summary>
    public static class NeonCityCiPipeline
    {
        const int ExpectedChunkCount = 225;
        const string ChunkGroupName = "NeonCity Baked Chunks";

        public static void BuildLinuxPlayer()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string repositoryRoot = Directory.GetParent(projectRoot).FullName;
            string buildDirectory = Path.Combine(
                repositoryRoot, "build", "StandaloneLinux64", "NeonCity");
            string playerPath = Path.Combine(buildDirectory, "NeonCity.x86_64");

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneLinux64)
                throw new InvalidOperationException(
                    "GameCI must activate StandaloneLinux64 before calling the CI build method.");

            Debug.Log("Neon City CI: starting deterministic 225-chunk bake.");
            BakedCityManifest manifest = NeonCityCityBakeWindow.BakeCityForCi();

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
                throw new InvalidOperationException("Addressables settings are missing after city bake.");

            AddressableAssetGroup chunkGroup = settings.FindGroup(ChunkGroupName);
            if (chunkGroup == null || chunkGroup.entries.Count != ExpectedChunkCount)
                throw new InvalidOperationException(
                    "Addressables chunk group must contain exactly " + ExpectedChunkCount + " entries.");

            ProjectConfigData.GenerateBuildLayout = true;
            AssetDatabase.SaveAssets();

            Debug.Log("Neon City CI: building packed Addressables content for " +
                      EditorUserBuildSettings.activeBuildTarget + ".");
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult addressablesResult);
            if (addressablesResult == null || !string.IsNullOrEmpty(addressablesResult.Error))
            {
                string error = addressablesResult != null
                    ? addressablesResult.Error
                    : "Addressables returned no build result.";
                throw new InvalidOperationException("Addressables build failed: " + error);
            }

            string addressablesRoot = Path.Combine(
                projectRoot, "Library", "com.unity.addressables");
            string buildLayoutPath = Path.Combine(addressablesRoot, "buildlayout.json");
            if (!File.Exists(buildLayoutPath))
                throw new FileNotFoundException(
                    "Addressables Build Layout report was not generated.", buildLayoutPath);

            string bundleRoot = Path.Combine(addressablesRoot, "aa",
                EditorUserBuildSettings.activeBuildTarget.ToString());
            if (!Directory.Exists(bundleRoot))
                throw new DirectoryNotFoundException(
                    "Addressables bundle output directory was not found: " + bundleRoot);

            string[] bundles = Directory.GetFiles(bundleRoot, "*.bundle", SearchOption.AllDirectories);
            if (bundles.Length < ExpectedChunkCount)
                throw new InvalidOperationException(
                    "Expected at least 225 packed chunk bundles; found " + bundles.Length + ".");

            int packedPlayModeIndex = -1;
            for (int i = 0; i < settings.DataBuilders.Count; i++)
            {
                ScriptableObject builder = settings.DataBuilders[i];
                if (builder != null && builder.GetType().Name == "BuildScriptPackedPlayMode")
                {
                    packedPlayModeIndex = i;
                    break;
                }
            }

            if (packedPlayModeIndex < 0)
                throw new InvalidOperationException(
                    "Addressables 'Use Existing Build' Play Mode data builder is not configured.");

            settings.ActivePlayModeDataBuilderIndex = packedPlayModeIndex;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();

            EditorBuildSettingsScene[] enabledScenes =
                EditorBuildSettings.scenes.Where(scene => scene.enabled).ToArray();
            if (enabledScenes.Length == 0)
                throw new InvalidOperationException("No enabled scenes are configured in Build Settings.");

            Directory.CreateDirectory(buildDirectory);
            BuildPlayerOptions buildOptions = new BuildPlayerOptions
            {
                scenes = enabledScenes.Select(scene => scene.path).ToArray(),
                locationPathName = playerPath,
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None
            };

            Debug.Log("Neon City CI: building StandaloneLinux64 Player.");
            BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
            if (report == null || report.summary.result != BuildResult.Succeeded)
            {
                string result = report != null ? report.summary.result.ToString() : "No BuildReport";
                throw new InvalidOperationException("Linux Player build failed: " + result);
            }

            if (!File.Exists(playerPath))
                throw new FileNotFoundException("Linux Player executable was not created.", playerPath);

            string dataDirectory = Path.Combine(buildDirectory, "NeonCity_Data");
            if (!Directory.Exists(dataDirectory))
                throw new DirectoryNotFoundException("Linux Player data directory is missing: " + dataDirectory);

            string reportPath = Path.Combine(repositoryRoot, "build", "NeonCity-CI-validation.txt");
            StringBuilder validation = new StringBuilder();
            validation.AppendLine("Neon City CI validation");
            validation.AppendLine("Unity: " + Application.unityVersion);
            validation.AppendLine("Target: " + EditorUserBuildSettings.activeBuildTarget);
            validation.AppendLine("Bake build id: " + manifest.buildId);
            validation.AppendLine("Seed: " + manifest.seed);
            validation.AppendLine("Baked chunks: " + manifest.chunks.Length);
            validation.AppendLine("Addressables chunk entries: " + chunkGroup.entries.Count);
            validation.AppendLine("Addressables bundles: " + bundles.Length);
            validation.AppendLine("Build Layout: " + buildLayoutPath);
            validation.AppendLine("Play Mode data builder: " + settings.DataBuilders[packedPlayModeIndex].name);
            validation.AppendLine("Player: " + playerPath);
            validation.AppendLine("Player bytes: " + report.summary.totalSize);
            validation.AppendLine("Player build result: " + report.summary.result);
            File.WriteAllText(reportPath, validation.ToString());

            Debug.Log("Neon City CI: Addressables built (" + bundles.Length +
                      " bundles); Linux Player built (" + report.summary.totalSize + " bytes).");
        }
    }
}
