using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.Build.Reporting;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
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

            EditorBuildSettingsScene[] enabledScenes =
                EditorBuildSettings.scenes.Where(scene => scene.enabled).ToArray();
            if (enabledScenes.Length == 0)
                throw new InvalidOperationException("No enabled scenes are configured in Build Settings.");

            string bootstrapScenePath = enabledScenes[0].path;
            if (!File.Exists(Path.Combine(projectRoot, bootstrapScenePath)))
                throw new FileNotFoundException(
                    "The first enabled Build Settings scene is missing: " + bootstrapScenePath);

            // Игровой режим (машина + трафик) обязан быть настроен: иначе в плеере будет пустой город.
            NeonCityGameplayConfig gameplay = AssetDatabase.LoadAssetAtPath<NeonCityGameplayConfig>(
                "Assets/NeonCity/Resources/NeonCityGameplayConfig.asset");
            if (gameplay == null || gameplay.carPrefab == null)
                throw new InvalidOperationException(
                    "Assets/NeonCity/Resources/NeonCityGameplayConfig.asset is missing or has no car prefab assigned.");

            // Batchmode can start with an unsaved Untitled scene. The bake pipeline creates
            // its temporary scene additively, which requires an already-saved scene to exist.
            EditorSceneManager.OpenScene(bootstrapScenePath, OpenSceneMode.Single);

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

            // Use the build result's bundle records as the source of truth. Addressables
            // profile paths may contain an intermediate platform folder (for example
            // aa/Linux/StandaloneLinux64), so reconstructing a path from BuildTarget is brittle.
            var bundleBuildResults = addressablesResult.AssetBundleBuildResults;
            if (bundleBuildResults == null || bundleBuildResults.Count == 0)
                throw new InvalidOperationException(
                    "Addressables reported success but returned no AssetBundle build results.");

            var chunkBundleResults = bundleBuildResults
                .Where(bundle => bundle != null &&
                                 bundle.SourceAssetGroup != null &&
                                 string.Equals(bundle.SourceAssetGroup.Name, chunkGroup.Name,
                                     StringComparison.Ordinal))
                .ToArray();

            if (chunkBundleResults.Length != ExpectedChunkCount)
                throw new InvalidOperationException(
                    "Expected exactly " + ExpectedChunkCount +
                    " chunk bundles in group '" + chunkGroup.Name +
                    "', found " + chunkBundleResults.Length + ".");

            string[] bundlePaths = bundleBuildResults
                .Where(bundle => bundle != null && !string.IsNullOrWhiteSpace(bundle.FilePath))
                .Select(bundle => Path.GetFullPath(
                    Path.IsPathRooted(bundle.FilePath)
                        ? bundle.FilePath
                        : Path.Combine(projectRoot, bundle.FilePath)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (bundlePaths.Length != bundleBuildResults.Count)
                throw new InvalidOperationException(
                    "Addressables build results contain missing or duplicate bundle file paths. " +
                    "Results: " + bundleBuildResults.Count + ", unique paths: " + bundlePaths.Length + ".");

            string[] missingBundlePaths = bundlePaths.Where(path => !File.Exists(path)).ToArray();
            if (missingBundlePaths.Length > 0)
                throw new FileNotFoundException(
                    "Addressables reported " + bundlePaths.Length +
                    " bundles, but " + missingBundlePaths.Length +
                    " output files are missing. First missing file: " + missingBundlePaths[0]);

            string[] chunkBundlePaths = chunkBundleResults
                .Where(bundle => !string.IsNullOrWhiteSpace(bundle.FilePath))
                .Select(bundle => Path.GetFullPath(
                    Path.IsPathRooted(bundle.FilePath)
                        ? bundle.FilePath
                        : Path.Combine(projectRoot, bundle.FilePath)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (chunkBundlePaths.Length != ExpectedChunkCount)
                throw new InvalidOperationException(
                    "Expected " + ExpectedChunkCount +
                    " distinct chunk bundle files, found " + chunkBundlePaths.Length + ".");

            Debug.Log("Neon City CI: Addressables runtime settings: " + addressablesResult.OutputPath);
            Debug.Log("Neon City CI: validated " + chunkBundlePaths.Length +
                      " chunk bundles and " + bundlePaths.Length + " total bundle files.");
            Debug.Log("Neon City CI: sample chunk bundle output: " + chunkBundlePaths[0]);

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
            validation.AppendLine("Addressables chunk bundle files: " + chunkBundlePaths.Length);
            validation.AppendLine("Addressables total bundle files: " + bundlePaths.Length);
            validation.AppendLine("Build Layout: " + buildLayoutPath);
            validation.AppendLine("Play Mode data builder: " + settings.DataBuilders[packedPlayModeIndex].name);
            validation.AppendLine("Player: " + playerPath);
            validation.AppendLine("Player bytes: " + report.summary.totalSize);
            validation.AppendLine("Player build result: " + report.summary.result);
            File.WriteAllText(reportPath, validation.ToString());

            Debug.Log("Neon City CI: Addressables built (" + bundlePaths.Length +
                      " bundles, including " + chunkBundlePaths.Length +
                      " city chunks); Linux Player built (" + report.summary.totalSize + " bytes).");
        }
    }
}
