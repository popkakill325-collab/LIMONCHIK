using System;
using System.Collections.Generic;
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
        const string ChunkGroupName = "NeonCity Baked Chunks";

        public static void BuildLinuxPlayer()
        {
            System.Diagnostics.Stopwatch totalTimer = System.Diagnostics.Stopwatch.StartNew();
            TimeSpan bakeElapsed = TimeSpan.Zero;
            TimeSpan addressablesElapsed = TimeSpan.Zero;
            TimeSpan playerElapsed = TimeSpan.Zero;
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string bakeCacheMarker = Path.Combine(projectRoot, ".neoncity-bake-cache-hit");
            string bakeCacheReadyMarker = Path.Combine(projectRoot, ".neoncity-bake-cache-ready");
            if (File.Exists(bakeCacheReadyMarker))
                File.Delete(bakeCacheReadyMarker);
            bool bakeCacheHit = File.Exists(bakeCacheMarker) &&
                string.Equals(File.ReadAllText(bakeCacheMarker).Trim(), "true",
                    StringComparison.OrdinalIgnoreCase);
            string repositoryRoot = Directory.GetParent(projectRoot).FullName;
            string buildDirectory = Path.Combine(
                repositoryRoot, "build", "StandaloneLinux64", "NeonCity");
            string playerPath = Path.Combine(buildDirectory, "NeonCity.x86_64");

            if (!PlayerSettings.bakeCollisionMeshes)
                throw new InvalidOperationException(
                    "Player Settings > Optimization > Prebake Collision Meshes must be enabled for static city collision.");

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

            NeonCityGameplayConfig gameplay = AssetDatabase.LoadAssetAtPath<NeonCityGameplayConfig>(
                "Assets/NeonCity/Resources/NeonCityGameplayConfig.asset");
            if (gameplay == null || gameplay.carPrefab == null)
                throw new InvalidOperationException(
                    "NeonCityGameplayConfig is missing or has no player car prefab.");

            if (gameplay.enableTraffic &&
                (gameplay.trafficPrefabs == null ||
                 gameplay.trafficPrefabs.Length == 0 ||
                 gameplay.trafficPrefabs.Any(prefab => prefab == null)))
                throw new InvalidOperationException(
                    "Traffic is enabled, but one or more traffic vehicle prefabs are missing.");

            WorldConfig worldConfig = AssetDatabase.LoadAssetAtPath<WorldConfig>(
                "Assets/NeonCity/Config/DefaultWorldConfig.asset");
            if (worldConfig == null ||
                !Mathf.Approximately(WorldMath.CH, 96f) ||
                !Mathf.Approximately(WorldMath.S, 48f))
                throw new InvalidOperationException(
                    "DefaultWorldConfig is missing or world grid is not configured in meters (96m chunks / 48m roads).");
            if (!worldConfig.TryGetBakeChunkCount(out int expectedChunkCount, out string regionError))
                throw new InvalidOperationException("WorldConfig bake region is invalid: " + regionError);


            // Batchmode can start with an unsaved Untitled scene. The bake pipeline creates
            // its temporary scene additively, which requires an already-saved scene to exist.
            EditorSceneManager.OpenScene(bootstrapScenePath, OpenSceneMode.Single);

            Debug.Log("[NeonCity CI][1/4] City bake stage started (" +
                      (bakeCacheHit ? "compatible cache hit" : "cache miss; generating city") + ").");
            System.Diagnostics.Stopwatch bakeTimer = System.Diagnostics.Stopwatch.StartNew();
            BakedCityManifest manifest;
            if (bakeCacheHit)
            {
                try
                {
                    manifest = LoadAndValidateCachedBake(projectRoot);
                }
                catch (Exception cacheException)
                {
                    // A cache hit is only a performance optimization. Never let an incomplete
                    // or incompatible restored cache block the authoritative deterministic bake.
                    Debug.LogWarning(
                        "[NeonCity CI][CACHE] Restored bake cache failed integrity validation. " +
                        "Discarding it and rebuilding the configured chunk region. Cause: " + cacheException);
                    manifest = NeonCityCityBakeWindow.BakeCityForCi();
                    bakeCacheHit = false;
                }
            }
            else
            {
                manifest = NeonCityCityBakeWindow.BakeCityForCi();
            }
            bakeTimer.Stop();
            bakeElapsed = bakeTimer.Elapsed;
            Debug.Log("[NeonCity CI][1/4] City bake stage complete in " +
                      FormatDuration(bakeElapsed) + (bakeCacheHit
                          ? " (reused " + expectedChunkCount + " validated chunks)."
                          : " (generated and validated " + expectedChunkCount + " chunks)."));

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
                throw new InvalidOperationException("Addressables settings are missing after city bake.");

            AddressableAssetGroup chunkGroup = settings.FindGroup(ChunkGroupName);
            if (chunkGroup == null || chunkGroup.entries.Count != expectedChunkCount)
                throw new InvalidOperationException(
                    "Addressables chunk group must contain exactly " + expectedChunkCount +
                    " entries. " + DescribeChunkGroup(chunkGroup));

            ProjectConfigData.GenerateBuildLayout = true;
            AssetDatabase.SaveAssets();

            Debug.Log("[NeonCity CI][2/4] Packed Addressables build started for " +
                      EditorUserBuildSettings.activeBuildTarget +
                      ". This Unity API is synchronous and does not expose a reliable incremental percentage.");
            System.Diagnostics.Stopwatch addressablesTimer =
                System.Diagnostics.Stopwatch.StartNew();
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

            if (chunkBundleResults.Length != expectedChunkCount)
                throw new InvalidOperationException(
                    "Expected exactly " + expectedChunkCount +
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

            if (chunkBundlePaths.Length != expectedChunkCount)
                throw new InvalidOperationException(
                    "Expected " + expectedChunkCount +
                    " distinct chunk bundle files, found " + chunkBundlePaths.Length + ".");

            addressablesTimer.Stop();
            addressablesElapsed = addressablesTimer.Elapsed;
            Debug.Log("[NeonCity CI][2/4] Packed Addressables build and bundle validation complete in " +
                      FormatDuration(addressablesElapsed) + " (validated " +
                      chunkBundlePaths.Length + " chunk bundles / " +
                      bundlePaths.Length + " total bundles).");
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

            // The city bake and packed Addressables are now fully validated. Mark the cache
            // reusable before the independent Linux Player build, so a Player failure cannot
            // force the next CI run to regenerate the same configured city chunks.
            File.WriteAllText(bakeCacheReadyMarker, manifest.buildId);
            Debug.Log("[NeonCity CI] Reusable bake cache marked ready after validating all " +
                      expectedChunkCount + " chunk bundles.");

            Directory.CreateDirectory(buildDirectory);
            BuildPlayerOptions buildOptions = new BuildPlayerOptions
            {
                scenes = enabledScenes.Select(scene => scene.path).ToArray(),
                locationPathName = playerPath,
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None
            };

            Debug.Log("[NeonCity CI][3/4] StandaloneLinux64 Player build started.");
            System.Diagnostics.Stopwatch playerTimer = System.Diagnostics.Stopwatch.StartNew();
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

            playerTimer.Stop();
            playerElapsed = playerTimer.Elapsed;
            Debug.Log("[NeonCity CI][3/4] Linux Player build and output validation complete in " +
                      FormatDuration(playerElapsed) + " (" + report.summary.totalSize + " bytes).");

            string reportPath = Path.Combine(repositoryRoot, "build", "NeonCity-CI-validation.txt");
            StringBuilder validation = new StringBuilder();
            validation.AppendLine("Neon City CI validation");
            validation.AppendLine("Unity: " + Application.unityVersion);
            validation.AppendLine("Target: " + EditorUserBuildSettings.activeBuildTarget);
            validation.AppendLine("Bake source: " + (bakeCacheHit ? "compatible bake cache" : "fresh deterministic bake"));
            validation.AppendLine("Bake/restore validation time: " + FormatDuration(bakeElapsed));
            validation.AppendLine("Packed Addressables build time: " + FormatDuration(addressablesElapsed));
            validation.AppendLine("Linux Player build time: " + FormatDuration(playerElapsed));
            totalTimer.Stop();
            validation.AppendLine("Total CI build pipeline time: " + FormatDuration(totalTimer.Elapsed));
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

            Debug.Log("[NeonCity CI][4/4] Validation report saved: " + reportPath);
            Debug.Log("[NeonCity CI] ALL BUILD STAGES PASSED in " +
                      FormatDuration(totalTimer.Elapsed) + ".");
            Debug.Log("Neon City CI: Addressables built (" + bundlePaths.Length +
                      " bundles, including " + chunkBundlePaths.Length +
                      " city chunks); Linux Player built (" + report.summary.totalSize + " bytes).");
        }

        static string DescribeChunkGroup(AddressableAssetGroup group)
        {
            if (group == null)
                return "Addressables group is missing from the loaded settings.";

            string assetPath = AssetDatabase.GetAssetPath(group);
            int serializedGuidCount = CountSerializedGroupEntries(assetPath, "- m_GUID:");
            int serializedAddressCount = CountSerializedGroupEntries(assetPath, "m_Address:");
            return "Group='" + group.Name + "', in-memory entries=" + group.entries.Count +
                   ", serialized GUID entries=" + serializedGuidCount +
                   ", serialized addresses=" + serializedAddressCount +
                   ", asset='" + assetPath + "'.";
        }

        static int CountSerializedGroupEntries(string assetPath, string marker)
        {
            if (string.IsNullOrWhiteSpace(assetPath) || !File.Exists(assetPath))
                return -1;

            int count = 0;
            foreach (string line in File.ReadLines(assetPath))
                if (line.TrimStart().StartsWith(marker, StringComparison.Ordinal))
                    count++;

            return count;
        }

        static BakedCityManifest LoadAndValidateCachedBake(string projectRoot)
        {
            const string configPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
            WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(configPath);
            if (config == null)
                throw new InvalidOperationException("Bake cache hit, but WorldConfig is missing: " + configPath);

            BakedCityManifest manifest = config.bakedCity;
            if (!config.TryGetBakeChunkCount(out int expectedChunkCount, out string regionError))
                throw new InvalidOperationException("Bake cache configuration is invalid: " + regionError);
            if (manifest == null || manifest.chunks == null ||
                manifest.chunks.Length != expectedChunkCount ||
                manifest.seed != config.seed ||
                manifest.minChunkX != config.minChunkX || manifest.maxChunkX != config.maxChunkX ||
                manifest.minChunkZ != config.minChunkZ || manifest.maxChunkZ != config.maxChunkZ ||
                string.IsNullOrWhiteSpace(manifest.buildId))
            {
                throw new InvalidOperationException(
                    "Bake cache hit, but its manifest is incomplete or incompatible with the configured city region.");
            }
            if (!manifest.TryValidate(out string manifestError))
                throw new InvalidOperationException("Bake cache manifest failed structural validation: " + manifestError);

            HashSet<Vector2Int> coordinates = new HashSet<Vector2Int>();
            HashSet<string> addresses = new HashSet<string>();
            foreach (BakedChunkEntry chunk in manifest.chunks)
            {
                if (chunk == null || string.IsNullOrWhiteSpace(chunk.address) ||
                    chunk.coordinate.x < config.minChunkX || chunk.coordinate.x > config.maxChunkX ||
                    chunk.coordinate.y < config.minChunkZ || chunk.coordinate.y > config.maxChunkZ ||
                    !coordinates.Add(chunk.coordinate) || !addresses.Add(chunk.address))
                {
                    throw new InvalidOperationException(
                        "Bake cache manifest contains a missing entry, duplicate, invalid coordinate, or empty address.");
                }
            }

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            AddressableAssetGroup chunkGroup = settings != null
                ? settings.FindGroup(ChunkGroupName)
                : null;
            if (chunkGroup == null || chunkGroup.entries.Count != expectedChunkCount)
                throw new InvalidOperationException(
                    "Bake cache hit, but the chunk Addressables group does not contain exactly " + expectedChunkCount + " entries. " +
                    DescribeChunkGroup(chunkGroup));

            HashSet<string> registeredAddresses = new HashSet<string>();
            foreach (AddressableAssetEntry addressableEntry in chunkGroup.entries)
            {
                if (addressableEntry == null || string.IsNullOrWhiteSpace(addressableEntry.address) ||
                    !registeredAddresses.Add(addressableEntry.address))
                {
                    throw new InvalidOperationException(
                        "Bake cache Addressables group contains a null entry, empty address, or duplicate address.");
                }
            }

            foreach (BakedChunkEntry chunk in manifest.chunks)
            {
                if (!registeredAddresses.Contains(chunk.address))
                    throw new InvalidOperationException(
                        "Bake cache manifest address is missing from Addressables: " + chunk.address);

                AddressableAssetEntry addressableEntry = chunkGroup.entries.FirstOrDefault(
                    entry => entry != null && string.Equals(entry.address, chunk.address,
                        StringComparison.Ordinal));
                if (addressableEntry == null)
                    throw new InvalidOperationException(
                        "Bake cache Addressables entry could not be resolved: " + chunk.address);

                string prefabPath = AssetDatabase.GUIDToAssetPath(addressableEntry.guid);
                if (string.IsNullOrWhiteSpace(prefabPath) ||
                    !File.Exists(Path.Combine(projectRoot, prefabPath)))
                {
                    throw new FileNotFoundException(
                        "Bake cache is missing the persisted chunk prefab for " + chunk.address + ".",
                        prefabPath);
                }

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                ChunkView view = prefab != null ? prefab.GetComponent<ChunkView>() : null;
                if (view == null)
                    throw new InvalidOperationException(
                        "Bake cache prefab has no ChunkView for " + chunk.address + ".");

                if (!view.HasMatchingContentHash(chunk.contentHash))
                    throw new InvalidOperationException(
                        "Bake cache prefab content hash does not match its manifest entry for " +
                        chunk.address + ". Manifest='" + chunk.contentHash +
                        "', prefab='" + view.contentHash + "'.");

                if (!view.TryValidate(chunk.coordinate.x, chunk.coordinate.y, out string chunkError))
                    throw new InvalidOperationException(
                        "Bake cache prefab has invalid road metadata for " + chunk.address +
                        ": " + chunkError);

                if (!NeonCityCityBakeWindow.TryValidatePrebakedCollisionMeshes(prefab, out string collisionError))
                    throw new InvalidOperationException(
                        "Bake cache prefab has invalid collision pre-bake data for " + chunk.address +
                        ": " + collisionError);
            }

            Debug.Log("[NeonCity CI][1/4] Cache validation passed: " +
                      manifest.chunks.Length + " unique chunks, " + manifest.chunks.Length +
                      " persisted prefabs, and matching Addressables entries.");
            return manifest;
        }

        static string FormatDuration(TimeSpan elapsed)
        {
            return elapsed.ToString(@"hh\:mm\:ss\.fff");
        }
    }
}
