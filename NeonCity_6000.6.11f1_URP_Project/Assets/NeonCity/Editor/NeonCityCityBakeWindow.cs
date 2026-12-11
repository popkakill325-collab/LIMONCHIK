using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.SceneManagement;

namespace NeonCity.Editor
{
    [InitializeOnLoad]
    public sealed class NeonCityCityBakeWindow : EditorWindow
    {
        const string BakedRoot = "Assets/NeonCity/BakedCity";
        const string ConfigPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
        const string StarterScenePath = "Assets/Scenes/NeonCity.unity";
        // Large production bakes must be started explicitly; Play must never trigger a hidden multi-minute bake.
        const int MaxAutomaticBakeChunkCount = 25;

        static bool automaticBakePending;
        bool resumePlayAfterAutomaticBake;

        static NeonCityCityBakeWindow()
        {
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        }

        static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode || automaticBakePending)
                return;

            if (SceneManager.GetActiveScene().path != StarterScenePath)
                return;

            WorldConfig currentConfig = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
            if (currentConfig == null)
            {
                EditorApplication.isPlaying = false;
                Debug.LogError("Neon City: DefaultWorldConfig.asset is missing. Play Mode was stopped; restore the config before baking.");
                return;
            }

            if (!currentConfig.TryGetBakeChunkCount(out int configuredChunkCount, out string regionError))
            {
                EditorApplication.isPlaying = false;
                Debug.LogError("Neon City: Play Mode was stopped because the configured Bake region is invalid: " + regionError);
                EditorApplication.delayCall += () => EditorUtility.DisplayDialog(
                    "Neon City - Bake required",
                    "The configured Bake region is invalid. Correct the bounds in DefaultWorldConfig and run Bake City.",
                    "OK");
                return;
            }

            if (configuredChunkCount > MaxAutomaticBakeChunkCount)
            {
                EditorApplication.isPlaying = false;
                Debug.LogWarning(
                    "Neon City: automatic Bake was blocked for " + configuredChunkCount +
                    " chunks. Open Neon City > Bake City and start this production-sized Bake explicitly.");
                EditorApplication.delayCall += () => EditorUtility.DisplayDialog(
                    "Neon City - explicit Bake required",
                    "The configured world contains " + configuredChunkCount + " chunks. " +
                    "To avoid a hidden multi-minute generation when pressing Play, automatic Bake is limited to " +
                    MaxAutomaticBakeChunkCount + " chunks. Review the region and start Bake City explicitly.",
                    "OK");
                return;
            }

            if (IsBakedWorldReady(currentConfig))
                return;

            automaticBakePending = true;
            EditorApplication.isPlaying = false;
            EditorApplication.update -= WaitForEditModeBeforeAutomaticBake;
            EditorApplication.update += WaitForEditModeBeforeAutomaticBake;

            Debug.LogWarning(
                "Neon City: baked city data is missing or incomplete. Play Mode is paused while " +
                "the editor prepares the default city using the existing C# Bake pipeline.");
        }

        static void WaitForEditModeBeforeAutomaticBake()
        {
            if (!automaticBakePending)
            {
                EditorApplication.update -= WaitForEditModeBeforeAutomaticBake;
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            EditorApplication.update -= WaitForEditModeBeforeAutomaticBake;
            EditorApplication.delayCall += StartAutomaticBake;
        }

        static void StartAutomaticBake()
        {
            if (!automaticBakePending)
                return;

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.update -= WaitForEditModeBeforeAutomaticBake;
                EditorApplication.update += WaitForEditModeBeforeAutomaticBake;
                return;
            }

            automaticBakePending = false;
            if (SceneManager.GetActiveScene().path != StarterScenePath)
                return;

            WorldConfig currentConfig = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
            if (currentConfig == null)
            {
                Debug.LogError("Neon City: DefaultWorldConfig.asset is missing. Cannot prepare the starter scene.");
                EditorUtility.DisplayDialog(
                    "Neon City",
                    "Не найден DefaultWorldConfig.asset. Проверь импорт проекта и открой стартовую сцену.",
                    "OK");
                return;
            }

            NeonCityCityBakeWindow window = GetWindow<NeonCityCityBakeWindow>("Bake City");
            window.config = currentConfig;
            window.seed = currentConfig.seed;
            window.LoadBoundsFromConfig();
            window.resumePlayAfterAutomaticBake = true;
            window.Show();

            if (!window.baking)
                window.StartBake();

            if (!window.baking)
            {
                window.resumePlayAfterAutomaticBake = false;
                Debug.LogError("Neon City: automatic Bake did not start. Open Neon City → Bake City and check the Console.");
            }
            else
            {
                window.status = "First Play: preparing the configured city region...";
                window.Repaint();
            }
        }

        public static bool TryValidatePrebakedCollisionMeshes(GameObject prefab, out string error)
        {
            if (prefab == null)
            {
                error = "Chunk prefab is null.";
                return false;
            }

            MeshCollider[] colliders = prefab.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                MeshCollider collider = colliders[i];
                if (collider.sharedMesh == null)
                {
                    error = "MeshCollider '" + collider.name + "' has no shared mesh.";
                    return false;
                }

                if (!collider.sharedMesh.HasPreBakeCollisionMesh(collider.convex))
                {
                    error = "Mesh '" + collider.sharedMesh.name +
                            "' has no pre-baked collision data for this MeshCollider.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        static bool IsBakedWorldReady(WorldConfig candidate)
        {
            try
            {
                if (candidate == null || candidate.bakedCity == null)
                    return false;

                BakedCityManifest manifest = candidate.bakedCity;
                if (string.IsNullOrWhiteSpace(manifest.buildId) ||
                    !manifest.MatchesConfig(candidate, out _))
                    return false;

                AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
                AddressableAssetGroup group = settings != null
                    ? settings.FindGroup(AddressableGroupName)
                    : null;
                if (group == null || group.entries == null ||
                    group.entries.Count != manifest.chunks.Length)
                    return false;

                HashSet<string> registeredGuids = new HashSet<string>();
                foreach (BakedChunkEntry chunk in manifest.chunks)
                {
                    bool registered = false;
                    foreach (AddressableAssetEntry entry in group.entries)
                    {
                        if (entry == null ||
                            !string.Equals(entry.address, chunk.address, StringComparison.Ordinal))
                            continue;

                        if (string.IsNullOrWhiteSpace(entry.guid) ||
                            !registeredGuids.Add(entry.guid))
                            return false;

                        string assetPath = AssetDatabase.GUIDToAssetPath(entry.guid);
                        GameObject prefab = string.IsNullOrEmpty(assetPath)
                            ? null
                            : AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                        ChunkView view = prefab != null ? prefab.GetComponent<ChunkView>() : null;
                        if (view == null ||
                            !string.Equals(view.contentHash, chunk.contentHash, StringComparison.Ordinal) ||
                            !view.TryValidate(chunk.coordinate.x, chunk.coordinate.y, out _) ||
                            !TryValidatePrebakedCollisionMeshes(prefab, out _))
                            return false;

                        registered = true;
                        break;
                    }

                    if (!registered)
                        return false;
                }

                return registeredGuids.Count == manifest.chunks.Length;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Neon City: baked-world validation requested a rebuild. " + exception.Message);
                return false;
            }
        }

        static void ResumePlayAfterAutomaticBake()
        {
            if (SceneManager.GetActiveScene().path != StarterScenePath)
            {
                Debug.LogWarning(
                    "Neon City: Bake completed, but the starter scene is no longer active. Play Mode was not started.");
                return;
            }

            WorldConfig currentConfig = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
            if (!IsBakedWorldReady(currentConfig))
            {
                Debug.LogError(
                    "Neon City: Bake finished, but its manifest or Addressables entries failed validation. Check the Console.");
                return;
            }

            Debug.Log("Neon City: first-run Bake validated. Starting Play Mode.");
            EditorApplication.isPlaying = true;
        }
        const string AddressableGroupName = "NeonCity Baked Chunks";
        const string SharedAddressableGroupName = "NeonCity Shared Assets";

        WorldConfig config;
        int seed = 314159;
        int minChunkX = -7;
        int maxChunkX = 7;
        int minChunkZ = -7;
        int maxChunkZ = 7;

        IEnumerator bakeRoutine;
        bool baking;
        float progress;
        string status = "Ready";
        Scene previousActiveScene;
        Scene bakeScene;
        bool hasBakeScene;
        GameObject temporaryRoot;

        readonly Dictionary<Material, Material> materialAssets = new Dictionary<Material, Material>();
        readonly HashSet<Material> temporaryMaterials = new HashSet<Material>();


        /// <summary>
        /// Deterministic CI entry point. Runs the exact editor bake pipeline without opening
        /// an EditorWindow or relying on manual clicks, then validates the manifest and entries.
        /// </summary>
        public static BakedCityManifest BakeCityForCi()
        {
            const string configPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
            WorldConfig bakeConfig = AssetDatabase.LoadAssetAtPath<WorldConfig>(configPath);
            if (bakeConfig == null)
                throw new InvalidOperationException("CI bake cannot load WorldConfig at " + configPath);

            NeonCityCityBakeWindow runner = CreateInstance<NeonCityCityBakeWindow>();
            runner.config = bakeConfig;
            runner.seed = bakeConfig.seed;
            runner.LoadBoundsFromConfig();
            runner.materialAssets.Clear();
            runner.temporaryMaterials.Clear();

            IEnumerator routine = runner.BakeRoutine();
            int yieldedSteps = 0;
            try
            {
                while (routine.MoveNext())
                {
                    yieldedSteps++;
                    if (yieldedSteps % 100 == 0)
                        Debug.Log("[NeonCity CI][BAKE] " + runner.status + " | " +
                                  Mathf.RoundToInt(runner.progress * 100f) +
                                  "% of the city-bake phase (not overall CI).");
                }
            }
            finally
            {
                if (routine is IDisposable disposable)
                    disposable.Dispose();
                DestroyImmediate(runner);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            BakedCityManifest manifest = bakeConfig.bakedCity;
            if (manifest == null)
                throw new InvalidOperationException("CI bake finished without assigning a BakedCityManifest.");

            if (!bakeConfig.TryGetBakeChunkCount(out int expectedChunks, out string regionError))
                throw new InvalidOperationException("CI bake configuration is invalid: " + regionError);
            if (manifest.chunks == null || manifest.chunks.Length != expectedChunks ||
                manifest.minChunkX != bakeConfig.minChunkX || manifest.maxChunkX != bakeConfig.maxChunkX ||
                manifest.minChunkZ != bakeConfig.minChunkZ || manifest.maxChunkZ != bakeConfig.maxChunkZ)
                throw new InvalidOperationException(
                    "CI bake region does not match WorldConfig bounds (" + expectedChunks + " chunks).");
            if (!manifest.TryValidate(out string manifestError))
                throw new InvalidOperationException("CI bake produced an invalid manifest: " + manifestError);

            HashSet<Vector2Int> coordinates = new HashSet<Vector2Int>();
            HashSet<string> addresses = new HashSet<string>();
            foreach (BakedChunkEntry entry in manifest.chunks)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.address) ||
                    !coordinates.Add(entry.coordinate) || !addresses.Add(entry.address))
                {
                    throw new InvalidOperationException(
                        "CI bake manifest contains a null entry, duplicate coordinate/address, or empty address.");
                }
            }

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            AddressableAssetGroup chunkGroup = settings != null
                ? settings.FindGroup(AddressableGroupName)
                : null;
            if (chunkGroup == null)
                throw new InvalidOperationException("CI bake did not create the chunk Addressables group.");

            HashSet<string> registeredAddresses = new HashSet<string>();
            foreach (AddressableAssetEntry entry in chunkGroup.entries)
                if (entry != null && !string.IsNullOrWhiteSpace(entry.address))
                    registeredAddresses.Add(entry.address);

            if (registeredAddresses.Count != expectedChunks)
                throw new InvalidOperationException(
                    "Expected exactly " + expectedChunks + " chunk Addressables entries, found " + registeredAddresses.Count + ".");

            foreach (BakedChunkEntry chunk in manifest.chunks)
            {
                AddressableAssetEntry addressable = null;
                foreach (AddressableAssetEntry entry in chunkGroup.entries)
                {
                    if (entry != null && string.Equals(entry.address, chunk.address, StringComparison.Ordinal))
                    {
                        addressable = entry;
                        break;
                    }
                }

                string prefabPath = addressable != null
                    ? AssetDatabase.GUIDToAssetPath(addressable.guid)
                    : null;
                GameObject prefab = string.IsNullOrEmpty(prefabPath)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                ChunkView view = prefab != null ? prefab.GetComponent<ChunkView>() : null;
                if (view == null)
                    throw new InvalidOperationException(
                        "Newly baked chunk prefab has no ChunkView for address " + chunk.address + ".");

                if (!string.Equals(view.contentHash, chunk.contentHash, StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        "Newly baked chunk content hash does not match its manifest entry: " + chunk.address);

                if (!view.TryValidate(chunk.coordinate.x, chunk.coordinate.y, out string chunkError))
                    throw new InvalidOperationException(
                        "Newly baked chunk prefab has invalid road metadata for address " + chunk.address +
                        ": " + chunkError);

                if (!TryValidatePrebakedCollisionMeshes(prefab, out string collisionError))
                    throw new InvalidOperationException(
                        "Newly baked chunk prefab has invalid collision pre-bake data for address " +
                        chunk.address + ": " + collisionError);
            }

            foreach (string address in addresses)
                if (!registeredAddresses.Contains(address))
                    throw new InvalidOperationException("Manifest address is not registered in Addressables: " + address);

            Debug.Log("[NeonCity CI][BAKE] 100% — " + manifest.chunks.Length +
                      " unique chunks, manifest and Addressables entries validated; seed " +
                      manifest.seed + ", build " + manifest.buildId + ".");
            return manifest;
        }

        [MenuItem("Neon City/Bake City")]
        static void OpenWindow()
        {
            NeonCityCityBakeWindow window = GetWindow<NeonCityCityBakeWindow>("Bake City");
            window.minSize = new Vector2(390f, 340f);
            window.Show();
        }

        [MenuItem("Neon City/Build Addressables Content for Active Platform")]
        static void BuildAddressablesContent()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
            {
                EditorUtility.DisplayDialog(
                    "Neon City",
                    "Addressables settings were not found. Run Neon City > Bake City first.",
                    "OK");
                return;
            }

            try
            {
                AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);
                if (result == null || !string.IsNullOrEmpty(result.Error))
                {
                    string error = result != null ? result.Error : "Unknown Addressables build error.";
                    EditorUtility.DisplayDialog("Neon City", "Addressables build failed:\n" + error, "OK");
                    Debug.LogError("Neon City Addressables build failed: " + error);
                    return;
                }

                EditorUtility.DisplayDialog(
                    "Neon City",
                    "Addressables content was built for the active build target. You can now build the player.",
                    "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Neon City", "Addressables build failed. See Console.", "OK");
            }
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Editor-Baked City Chunks", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "The city is generated and converted to prefab assets here in the Editor. During gameplay, the streamer only loads and releases those baked prefabs.",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(baking))
            {
                WorldConfig selectedConfig = (WorldConfig)EditorGUILayout.ObjectField(
                    "World Config", config, typeof(WorldConfig), false);
                if (selectedConfig != config)
                {
                    config = selectedConfig;
                    if (config != null)
                    {
                        seed = config.seed;
                        LoadBoundsFromConfig();
                    }
                }

                if (config != null)
                    seed = EditorGUILayout.IntField("Generation Seed", seed);

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Chunk bounds (inclusive)", EditorStyles.boldLabel);
                minChunkX = EditorGUILayout.IntField("Min X", minChunkX);
                maxChunkX = EditorGUILayout.IntField("Max X", maxChunkX);
                minChunkZ = EditorGUILayout.IntField("Min Z", minChunkZ);
                maxChunkZ = EditorGUILayout.IntField("Max Z", maxChunkZ);

                bool validRegion = WorldConfig.TryGetBakeChunkCount(
                    minChunkX, maxChunkX, minChunkZ, maxChunkZ,
                    out int total, out string regionError);
                long width = validRegion ? (long)maxChunkX - minChunkX + 1L : 0L;
                long depth = validRegion ? (long)maxChunkZ - minChunkZ + 1L : 0L;
                float chunkMeters = WorldMath.CH;

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Chunks", validRegion ? total.ToString() : "Invalid");
                EditorGUILayout.LabelField(
                    "Approximate footprint",
                    (width * chunkMeters).ToString("0") + " × " +
                    (depth * chunkMeters).ToString("0") + " m");

                if (validRegion)
                {
                    EditorGUILayout.HelpBox(
                        "Bake bounds are configurable in WorldConfig; use a smaller region for quick validation.",
                        MessageType.None);
                }
                else
                {
                    EditorGUILayout.HelpBox(regionError, MessageType.Warning);
                }

                EditorGUILayout.Space(8);
                using (new EditorGUI.DisabledScope(
                           config == null || !validRegion ||
                           EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button("BAKE CITY", GUILayout.Height(34)))
                        StartBake();
                }
            }

            if (baking)
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField(status);
                Rect rect = EditorGUILayout.GetControlRect(false, 18f);
                EditorGUI.ProgressBar(rect, progress, Mathf.RoundToInt(progress * 100f) + "%");
                if (GUILayout.Button("Cancel Bake"))
                    CancelBake();
            }
            else
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("Status", status);
                EditorGUILayout.HelpBox(
                    "After baking, press Play to stream chunks in the Editor. Before making a player build, use Neon City > Build Addressables Content for Active Platform.",
                    MessageType.None);
            }
        }

        void OnEnable()
        {
            if (config == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:WorldConfig");
                if (guids.Length > 0)
                    config = AssetDatabase.LoadAssetAtPath<WorldConfig>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }

            if (config != null)
            {
                seed = config.seed;
                LoadBoundsFromConfig();
            }
        }

        void LoadBoundsFromConfig()
        {
            if (config == null) return;
            minChunkX = config.minChunkX;
            maxChunkX = config.maxChunkX;
            minChunkZ = config.minChunkZ;
            maxChunkZ = config.maxChunkZ;
        }

        void OnDisable()
        {
            if (baking)
                CancelBake();
        }

        void StartBake()
        {
            if (baking || config == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            if (!WorldConfig.TryGetBakeChunkCount(
                    minChunkX, maxChunkX, minChunkZ, maxChunkZ,
                    out _, out string regionError))
            {
                status = regionError;
                Debug.LogError("Neon City: " + regionError);
                Repaint();
                return;
            }

            materialAssets.Clear();
            temporaryMaterials.Clear();
            progress = 0f;
            status = "Preparing bake...";
            bakeRoutine = BakeRoutine();
            baking = true;
            EditorApplication.update += EditorTick;
        }

        IEnumerator BakeRoutine()
        {
            // Zero is a one-shot request for a fresh world. Persist the resolved
            // value into WorldConfig and the Manifest so the baked city is reproducible.
            if (seed == 0)
            {
                seed = Guid.NewGuid().GetHashCode();
                if (seed == 0) seed = 1;
            }

            string buildId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string buildRoot = BakedRoot + "/Builds/" + buildId;
            string contentRoot = BakedRoot + "/Content";
            string manifestPath = buildRoot + "/CityManifest.asset";

            List<BakedChunkEntry> manifestEntries = new List<BakedChunkEntry>();
            List<string> prefabPaths = new List<string>();
            List<string> prefabAddresses = new List<string>();
            List<string> newContentFolders = new List<string>();
            List<string> newlyAddedChunkGuids = new List<string>();
            AddressableAssetSettings settings = null;
            AddressableAssetGroup sharedGroup = null;
            HashSet<string> desiredSharedGuids = null;
            List<string> newlyAddedSharedGuids = new List<string>();
            BakedCityManifest previousManifest = config.bakedCity;
            int previousSeed = config.seed;
            int previousMinChunkX = config.minChunkX;
            int previousMaxChunkX = config.maxChunkX;
            int previousMinChunkZ = config.minChunkZ;
            int previousMaxChunkZ = config.maxChunkZ;
            bool bakeCommitted = false;
            StringBuilder profileCsv = new StringBuilder(2048);
            profileCsv.AppendLine(
                "chunkX,chunkZ,stage,elapsedMs,groundCalls,meshCount,gridCalls,gridElapsedMs,gridSamplesMs,gridIndicesMs");

            previousActiveScene = SceneManager.GetActiveScene();

            try
            {
                EnsureAssetFolder(buildRoot);
                EnsureAssetFolder(contentRoot);

                NoiseUtil.Seed = seed;
                string bakeSourceHash = ComputeBakeSourceHash();
                string sharedAssetHash = ComputeSharedConfigAssetHash(config);
                Dictionary<DistrictType, string> districtAssetHashes = ComputeDistrictAssetHashes(config);
                bakeScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                hasBakeScene = bakeScene.IsValid();
                if (hasBakeScene)
                    EditorSceneManager.SetActiveScene(bakeScene);

                int total = (maxChunkX - minChunkX + 1) * (maxChunkZ - minChunkZ + 1);
                int completed = 0;

                for (int cz = minChunkZ; cz <= maxChunkZ; cz++)
                {
                    for (int cx = minChunkX; cx <= maxChunkX; cx++)
                    {
                        status = "Generating chunk " + cx + ", " + cz;
                        progress = completed / (float)total;

                        ChunkData data = new ChunkData(cx, cz, seed);
                        IEnumerator generation = new ChunkGenerator(data).Run();
                        long generatorTicks = 0;
                        NeonCity.WorldMath.GroundCallCount = 0;
                        while (MoveNextMarked(generation, GeneratorRunMarker, ref generatorTicks))
                            yield return null;
                        long generatorGroundCalls = NeonCity.WorldMath.GroundCallCount;
                        double generatorMs = TicksToMilliseconds(generatorTicks);
                        Debug.LogFormat(
                            "[NeonCity Bake Profile] chunk=({0},{1}) stage=Generator moveNextMs={2:F2} groundCalls={3}",
                            cx, cz, generatorMs, generatorGroundCalls);
                        profileCsv.AppendFormat(
                            CultureInfo.InvariantCulture,
                            "{0},{1},Generator,{2:F3},{3},0,0,0,0,0\n",
                            cx, cz, generatorMs, generatorGroundCalls);

                        string contentHash = ComputeChunkContentHash(data, config, seed, bakeSourceHash, sharedAssetHash, districtAssetHashes);
                        string contentFolderName = "Chunk_" + cx + "_" + cz + "_" + contentHash;
                        string contentFolder = contentRoot + "/" + contentFolderName;
                        string prefabPath = contentFolder + "/Chunk.prefab";

                        bool reused = CanReuseChunk(prefabPath, cx, cz, contentHash);
                        if (reused)
                        {
                            profileCsv.AppendFormat(
                                CultureInfo.InvariantCulture,
                                "{0},{1},Reuse,0,0,0,0,0,0,0\n",
                                cx, cz);
                        }
                        if (AssetDatabase.IsValidFolder(contentFolder) && !reused)
                        {
                            // Preserve old immutable content until the new Manifest is committed.
                            contentFolderName += "_repair_" + buildId;
                            contentFolder = contentRoot + "/" + contentFolderName;
                            prefabPath = contentFolder + "/Chunk.prefab";
                        }

                        if (!reused)
                        {
                            EnsureAssetFolder(contentFolder);
                            newContentFolders.Add(contentFolder);

                            temporaryRoot = new GameObject("Baked Chunk " + cx + "," + cz);
                            SceneManager.MoveGameObjectToScene(temporaryRoot, bakeScene);

                            ChunkView view = temporaryRoot.AddComponent<ChunkView>();
                            view.cx = cx;
                            view.cz = cz;
                            view.contentHash = contentHash;
                            view.roadSegments = data.roads.ToArray();
                            view.shops = data.shops.ToArray();

                            status = "Building meshes for chunk " + cx + ", " + cz;
                            IEnumerator build = new ChunkBuilder(config).Build(data, view);
                            long builderTicks = 0;
                            NeonCity.MeshBuilder.ResetProfilerStats();
                            NeonCity.WorldMath.GroundCallCount = 0;
                            while (MoveNextMarked(build, BuilderBuildMarker, ref builderTicks))
                                yield return null;
                            long builderGroundCalls = NeonCity.WorldMath.GroundCallCount;
                            double builderMs = TicksToMilliseconds(builderTicks);
                            double gridMs = TicksToMilliseconds(NeonCity.MeshBuilder.GridElapsedTicks);
                            double gridSamplesMs = TicksToMilliseconds(NeonCity.MeshBuilder.GridSamplesElapsedTicks);
                            double gridIndicesMs = TicksToMilliseconds(NeonCity.MeshBuilder.GridIndicesElapsedTicks);
                            long gridCalls = NeonCity.MeshBuilder.GridCallCount;
                            Debug.LogFormat(
                                "[NeonCity Bake Profile] chunk=({0},{1}) stage=Builder moveNextMs={2:F2} groundCalls={3} meshes={4} gridCalls={5} gridMs={6:F2} gridSamplesMs={7:F2} gridIndicesMs={8:F2}",
                                cx, cz, builderMs, builderGroundCalls, view.meshes.Count,
                                gridCalls, gridMs, gridSamplesMs, gridIndicesMs);
                            profileCsv.AppendFormat(
                                CultureInfo.InvariantCulture,
                                "{0},{1},Builder,{2:F3},{3},{4},{5},{6:F3},{7:F3},{8:F3}\n",
                                cx, cz, builderMs, builderGroundCalls, view.meshes.Count,
                                gridCalls, gridMs, gridSamplesMs, gridIndicesMs);

                            string chunkMeshFolder = contentFolder + "/Meshes";
                            string chunkMaterialsFolder = contentFolder + "/Materials";
                            EnsureAssetFolder(chunkMeshFolder);
                            EnsureAssetFolder(chunkMaterialsFolder);
                            long persistStart = Stopwatch.GetTimestamp();
                            using (PersistMeshesMarker.Auto())
                                PersistMeshesAndMaterials(
                                    temporaryRoot,
                                    view,
                                    chunkMeshFolder,
                                    chunkMaterialsFolder);
                            double persistMs = TicksToMilliseconds(Stopwatch.GetTimestamp() - persistStart);
                            Debug.LogFormat(
                                "[NeonCity Bake Profile] chunk=({0},{1}) stage=PersistMeshesAndMaterials elapsedMs={2:F2}",
                                cx, cz, persistMs);
                            profileCsv.AppendFormat(
                                CultureInfo.InvariantCulture,
                                "{0},{1},PersistMeshesAndMaterials,{2:F3},0,{3},0,0,0,0\n",
                                cx, cz, persistMs, view.meshes.Count);

                            long saveStart = Stopwatch.GetTimestamp();
                            bool saved;
                            using (SavePrefabMarker.Auto())
                                PrefabUtility.SaveAsPrefabAsset(temporaryRoot, prefabPath, out saved);
                            double saveMs = TicksToMilliseconds(Stopwatch.GetTimestamp() - saveStart);
                            Debug.LogFormat(
                                "[NeonCity Bake Profile] chunk=({0},{1}) stage=SaveAsPrefabAsset elapsedMs={2:F2}",
                                cx, cz, saveMs);
                            profileCsv.AppendFormat(
                                CultureInfo.InvariantCulture,
                                "{0},{1},SaveAsPrefabAsset,{2:F3},0,{3},0,0,0,0\n",
                                cx, cz, saveMs, view.meshes.Count);
                            if (!saved)
                                throw new InvalidOperationException("Failed to save baked prefab: " + prefabPath);

                            DestroyTemporaryRoot();
                        }

                        string address = "NeonCity/Content/" + contentFolderName;
                        manifestEntries.Add(new BakedChunkEntry
                        {
                            coordinate = new Vector2Int(cx, cz),
                            address = address,
                            contentHash = contentHash
                        });
                        prefabPaths.Add(prefabPath);
                        prefabAddresses.Add(address);
                        completed++;
                        progress = completed / (float)total;
                        yield return null;
                    }
                }

                status = "Registering Addressables...";
                settings = GetOrCreateAddressablesSettings();
                AddressableAssetGroup group = GetOrCreateChunkGroup(settings);
                sharedGroup = GetOrCreateSharedAssetGroup(settings);
                desiredSharedGuids = CollectSharedDependencyGuids(prefabPaths, contentRoot);
                RegisterSharedDependencies(
                    settings, sharedGroup, desiredSharedGuids, newlyAddedSharedGuids);

                for (int i = 0; i < prefabPaths.Count; i++)
                {
                    string guid = AssetDatabase.AssetPathToGUID(prefabPaths[i]);
                    if (string.IsNullOrEmpty(guid))
                        throw new InvalidOperationException("Could not obtain asset GUID: " + prefabPaths[i]);

                    bool wasRegistered = settings.FindAssetEntry(guid) != null;
                    AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group);
                    if (!wasRegistered)
                        newlyAddedChunkGuids.Add(guid);
                    entry.address = prefabAddresses[i];
                    settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryMoved, entry, true);
                    progress = 0.95f + 0.04f * ((i + 1f) / prefabPaths.Count);
                    yield return null;
                }

                BakedCityManifest manifest = CreateInstance<BakedCityManifest>();
                manifest.name = "CityManifest";
                manifest.buildId = buildId;
                manifest.seed = seed;
                manifest.minChunkX = minChunkX;
                manifest.maxChunkX = maxChunkX;
                manifest.minChunkZ = minChunkZ;
                manifest.maxChunkZ = maxChunkZ;
                manifest.chunks = manifestEntries.ToArray();
                AssetDatabase.CreateAsset(manifest, manifestPath);

                // Commit bounds and seed only after every chunk and Addressables registration succeeded.
                config.seed = seed;
                config.minChunkX = minChunkX;
                config.maxChunkX = maxChunkX;
                config.minChunkZ = minChunkZ;
                config.maxChunkZ = maxChunkZ;
                config.bakedCity = manifest;
                EditorUtility.SetDirty(config);
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                bakeCommitted = true;

                // Remove older generated maps only after the new manifest is safely assigned.
                // This prevents repeated test bakes from accumulating obsolete Addressables bundles.
                try
                {
                    CleanupPreviousBuilds(
                        settings, buildRoot, sharedGroup, desiredSharedGuids, prefabPaths);
                    CleanupUnusedContentFolders(settings, contentRoot, prefabPaths);
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                }
                catch (Exception cleanupException)
                {
                    Debug.LogWarning("Neon City: new bake is valid, but old bake cleanup failed. " +
                                     cleanupException.Message);
                }

                status = "Bake complete: " + manifestEntries.Count + " chunks";
                progress = 1f;
            }
            finally
            {
                DestroyTemporaryRoot();

                if (!bakeCommitted)
                {
                    // Roll back the manifest assignment and remove any partial Addressables entries.
                    config.bakedCity = previousManifest;
                    config.seed = previousSeed;
                    config.minChunkX = previousMinChunkX;
                    config.maxChunkX = previousMaxChunkX;
                    config.minChunkZ = previousMinChunkZ;
                    config.maxChunkZ = previousMaxChunkZ;
                    EditorUtility.SetDirty(config);

                    if (settings != null)
                    {
                        foreach (string guid in newlyAddedSharedGuids)
                        {
                            if (settings.FindAssetEntry(guid) != null)
                                settings.RemoveAssetEntry(guid);
                        }

                        foreach (string guid in newlyAddedChunkGuids)
                        {
                            if (settings.FindAssetEntry(guid) != null)
                                settings.RemoveAssetEntry(guid);
                        }

                        EditorUtility.SetDirty(settings);
                    }

                    for (int i = 0; i < newContentFolders.Count; i++)
                    {
                        if (AssetDatabase.IsValidFolder(newContentFolders[i]))
                            AssetDatabase.DeleteAsset(newContentFolders[i]);
                    }

                    if (AssetDatabase.IsValidFolder(buildRoot))
                        AssetDatabase.DeleteAsset(buildRoot);

                    AssetDatabase.SaveAssets();
                }

                if (hasBakeScene && bakeScene.IsValid() && bakeScene.isLoaded)
                {
                    EditorSceneManager.CloseScene(bakeScene, true);
                    hasBakeScene = false;
                }

                if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
                    SceneManager.SetActiveScene(previousActiveScene);

                foreach (Material material in temporaryMaterials)
                {
                    if (material != null && !AssetDatabase.Contains(material))
                        DestroyImmediate(material);
                }

                temporaryMaterials.Clear();
                materialAssets.Clear();

                try
                {
                    string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                    string reportDirectory = Path.Combine(projectRoot, "Library");
                    Directory.CreateDirectory(reportDirectory);
                    string reportPath = Path.Combine(reportDirectory, "NeonCityBakeProfile.csv");
                    File.WriteAllText(reportPath, profileCsv.ToString(), new UTF8Encoding(false));
                    Debug.Log("[NeonCity Bake Profile] CSV report: " + reportPath);
                }
                catch (Exception profileException)
                {
                    Debug.LogWarning("[NeonCity Bake Profile] Could not write CSV report: " +
                                     profileException.Message);
                }

                EditorUtility.ClearProgressBar();
            }
        }

        static void CleanupPreviousBuilds(
            AddressableAssetSettings settings,
            string activeBuildRoot,
            AddressableAssetGroup sharedGroup,
            HashSet<string> desiredSharedGuids,
            List<string> activePrefabPaths)
        {
            string buildsRoot = BakedRoot + "/Builds";
            if (AssetDatabase.IsValidFolder(buildsRoot))
            {
                string[] buildFolders = AssetDatabase.GetSubFolders(buildsRoot);
                foreach (string buildFolder in buildFolders)
                {
                    if (!string.Equals(buildFolder, activeBuildRoot, StringComparison.Ordinal))
                        AssetDatabase.DeleteAsset(buildFolder);
                }
            }

            AddressableAssetGroup chunkGroup = settings.FindGroup(AddressableGroupName);
            if (chunkGroup != null)
            {
                var activeChunkGuids = new HashSet<string>();
                foreach (string prefabPath in activePrefabPaths)
                {
                    string guid = AssetDatabase.AssetPathToGUID(prefabPath);
                    if (!string.IsNullOrEmpty(guid))
                        activeChunkGuids.Add(guid);
                }

                List<AddressableAssetEntry> existingEntries =
                    new List<AddressableAssetEntry>(chunkGroup.entries);
                foreach (AddressableAssetEntry entry in existingEntries)
                {
                    if (entry != null && !activeChunkGuids.Contains(entry.guid))
                        settings.RemoveAssetEntry(entry.guid);
                }

                EditorUtility.SetDirty(chunkGroup);
                if (chunkGroup.entries.Count != activeChunkGuids.Count)
                    throw new InvalidOperationException(
                        "Addressables chunk group reconciliation failed. Active prefabs: " +
                        activeChunkGuids.Count + ", group entries: " + chunkGroup.entries.Count + ".");
            }

            if (sharedGroup != null && desiredSharedGuids != null)
            {
                List<AddressableAssetEntry> existingSharedEntries =
                    new List<AddressableAssetEntry>(sharedGroup.entries);
                foreach (AddressableAssetEntry entry in existingSharedEntries)
                {
                    if (entry != null && !desiredSharedGuids.Contains(entry.guid))
                        settings.RemoveAssetEntry(entry.guid);
                }

                EditorUtility.SetDirty(sharedGroup);
            }

            EditorUtility.SetDirty(settings);
        }

        static void CleanupUnusedContentFolders(
            AddressableAssetSettings settings,
            string contentRoot,
            List<string> activePrefabPaths)
        {
            if (!AssetDatabase.IsValidFolder(contentRoot))
                return;

            var activeFolders = new HashSet<string>(StringComparer.Ordinal);
            foreach (string prefabPath in activePrefabPaths)
            {
                string folder = Path.GetDirectoryName(prefabPath);
                if (!string.IsNullOrEmpty(folder))
                    activeFolders.Add(folder.Replace('\\', '/'));
            }

            string[] contentFolders = AssetDatabase.GetSubFolders(contentRoot);
            foreach (string folder in contentFolders)
            {
                if (activeFolders.Contains(folder))
                    continue;

                string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { folder });
                foreach (string guid in prefabGuids)
                {
                    if (settings.FindAssetEntry(guid) != null)
                        settings.RemoveAssetEntry(guid);
                }

                AssetDatabase.DeleteAsset(folder);
            }
        }

        static bool CanReuseChunk(string prefabPath, int chunkX, int chunkZ, string contentHash)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            ChunkView view = prefab != null ? prefab.GetComponent<ChunkView>() : null;
            return view != null &&
                   string.Equals(view.contentHash, contentHash, StringComparison.Ordinal) &&
                   view.TryValidate(chunkX, chunkZ, out _) &&
                   TryValidatePrebakedCollisionMeshes(prefab, out _);
        }

        static string ComputeChunkContentHash(ChunkData data, WorldConfig config, int resolvedSeed, string bakeSourceHash, string sharedAssetHash, Dictionary<DistrictType, string> districtAssetHashes)
        {
            var builder = new StringBuilder(16384);
            builder.Append("city-chunk-schema:4|");
            builder.Append(data.cx).Append('|').Append(data.cz).Append('|');
            builder.Append(resolvedSeed).Append('|');
            AppendFloat(builder, config.uvScale);
            builder.Append(config.terrainCollider).Append('|');

            foreach (BlockData block in data.blocks)
            {
                AppendRect(builder, block.rect);
                builder.Append(block.forest).Append('|').Append(block.district).Append('|');
                AppendFloat(builder, block.density);
            }

            foreach (LotData lot in data.lots)
            {
                builder.Append(lot.type).Append('|').Append(lot.district).Append('|');
                AppendRect(builder, lot.rect);
            }

            foreach (BuildingData building in data.buildings)
            {
                AppendRect(builder, building.rect);
                AppendFloat(builder, building.height);
                AppendFloat(builder, building.baseY);
                builder.Append(building.floors).Append('|')
                    .Append(building.district).Append('|')
                    .Append(building.tall).Append('|')
                    .Append(building.house).Append('|')
                    .Append(building.industrial).Append('|')
                    .Append(building.shop).Append('|')
                    .Append(building.colorIdx).Append('|')
                    .Append(building.storefrontSide).Append('|')
                    .Append(building.storefrontType).Append('|');
            }

            foreach (TreeData tree in data.trees)
            {
                AppendVector3(builder, tree.pos);
                AppendFloat(builder, tree.scale);
                AppendFloat(builder, tree.yaw);
                builder.Append(tree.species).Append('|').Append(tree.district).Append('|');
            }

            foreach (PropData prop in data.props)
            {
                AppendVector3(builder, prop.pos);
                AppendVector3(builder, prop.size);
                AppendFloat(builder, prop.yaw);
                builder.Append(prop.kind).Append('|').Append(prop.colorIdx).Append('|')
                    .Append(prop.district).Append('|');
            }

            foreach (RoadLine road in data.roads)
            {
                builder.Append(road.alongZ).Append('|').Append(road.roadClass).Append('|')
                    .Append(road.index).Append('|');
                AppendFloat(builder, road.pos);
                AppendFloat(builder, road.halfW);
                AppendFloat(builder, road.from);
                AppendFloat(builder, road.to);
            }

            builder.Append("shops:").Append(data.shops.Count).Append('|');
            foreach (ShopPointData shop in data.shops)
            {
                builder.Append(shop.shopId).Append('|');
                AppendVector3(builder, shop.position);
                AppendVector3(builder, shop.approachDirection);
                builder.Append(shop.storefrontType).Append('|')
                    .Append(shop.district).Append('|');
            }

            builder.Append(sharedAssetHash).Append('|');
            AppendDistrictAssetHashes(builder, data, districtAssetHashes);
            builder.Append(bakeSourceHash).Append('|');
            return Hash128.Compute(builder.ToString()).ToString();
        }

        static void AppendFloat(StringBuilder builder, float value)
        {
            builder.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('|');
        }

        static void AppendRect(StringBuilder builder, RectF rect)
        {
            AppendFloat(builder, rect.x);
            AppendFloat(builder, rect.z);
            AppendFloat(builder, rect.w);
            AppendFloat(builder, rect.d);
        }

        static void AppendVector3(StringBuilder builder, Vector3 value)
        {
            AppendFloat(builder, value.x);
            AppendFloat(builder, value.y);
            AppendFloat(builder, value.z);
        }

        static void AppendAsset(StringBuilder builder, UnityEngine.Object asset)
        {
            if (asset == null)
            {
                builder.Append("null|");
                return;
            }

            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path))
            {
                builder.Append(asset.name).Append('|');
                return;
            }

            builder.Append(AssetDatabase.AssetPathToGUID(path)).Append('|')
                .Append(AssetDatabase.GetAssetDependencyHash(path).ToString()).Append('|');
        }

        static void AppendAssets(StringBuilder builder, UnityEngine.Object[] assets)
        {
            if (assets == null)
            {
                builder.Append("null-array|");
                return;
            }

            builder.Append(assets.Length).Append('|');
            for (int i = 0; i < assets.Length; i++)
                AppendAsset(builder, assets[i]);
        }

        static void AppendModules(StringBuilder builder, ModularBuilding[] modules)
        {
            if (modules == null)
            {
                builder.Append("null-modules|");
                return;
            }

            builder.Append(modules.Length).Append('|');
            for (int i = 0; i < modules.Length; i++)
            {
                ModularBuilding module = modules[i];
                if (module == null)
                {
                    builder.Append("null-module|");
                    continue;
                }

                AppendAsset(builder, module.ground);
                AppendAsset(builder, module.middle);
                AppendAsset(builder, module.roof);
            }
        }

        static string ComputeSharedConfigAssetHash(WorldConfig config)
        {
            var builder = new StringBuilder(8192);
            AppendAssets(builder, config.surfaces);
            AppendAsset(builder, config.localRoadMaterial);
            AppendAsset(builder, config.avenueRoadMaterial);
            AppendAsset(builder, config.highwayRoadMaterial);
            AppendAssets(builder, config.tallBuildingMaterials);
            AppendAssets(builder, config.lowBuildingMaterials);
            AppendAsset(builder, config.houseRoofMaterial);
            AppendAsset(builder, config.storefrontGlassMaterial);
            AppendAssets(builder, config.storefrontSignMaterials);
            AppendModules(builder, config.modularLow);
            AppendModules(builder, config.modularTall);
            AppendAssets(builder, config.housePrefabs);
            AppendAssets(builder, config.storefrontPrefabs);
            AppendAssets(builder, config.treePrefabs);
            AppendAssets(builder, config.propPrefabs);
            return Hash128.Compute(builder.ToString()).ToString();
        }

        static Dictionary<DistrictType, string> ComputeDistrictAssetHashes(WorldConfig config)
        {
            var hashes = new Dictionary<DistrictType, string>();
            if (config.districtAssetSets == null)
                return hashes;

            for (int i = 0; i < config.districtAssetSets.Length; i++)
            {
                DistrictAssetSet district = config.districtAssetSets[i];
                if (district == null || hashes.ContainsKey(district.district))
                    continue;

                var builder = new StringBuilder(2048);
                builder.Append(district.district).Append('|');
                AppendAssets(builder, district.buildingMaterials);
                AppendAssets(builder, district.surfaceMaterials);
                AppendModules(builder, district.modularLow);
                AppendModules(builder, district.modularTall);
                AppendAssets(builder, district.housePrefabs);
                AppendAssets(builder, district.storefrontPrefabs);
                AppendAssets(builder, district.treePrefabs);
                AppendAssets(builder, district.propPrefabs);
                hashes.Add(district.district, Hash128.Compute(builder.ToString()).ToString());
            }

            return hashes;
        }

        static void AppendDistrictAssetHashes(
            StringBuilder builder,
            ChunkData data,
            Dictionary<DistrictType, string> districtAssetHashes)
        {
            var usedDistricts = new HashSet<DistrictType>();
            foreach (BlockData block in data.blocks)
                usedDistricts.Add(block.district);
            foreach (LotData lot in data.lots)
                usedDistricts.Add(lot.district);
            foreach (BuildingData building in data.buildings)
                usedDistricts.Add(building.district);
            foreach (TreeData tree in data.trees)
                usedDistricts.Add(tree.district);
            foreach (PropData prop in data.props)
                usedDistricts.Add(prop.district);

            var orderedDistricts = new List<DistrictType>(usedDistricts);
            orderedDistricts.Sort();
            for (int i = 0; i < orderedDistricts.Count; i++)
            {
                DistrictType district = orderedDistricts[i];
                builder.Append(district).Append('|');
                if (districtAssetHashes.TryGetValue(district, out string hash))
                    builder.Append(hash);
                else
                    builder.Append("no-profile");
                builder.Append('|');
            }
        }

        static string ComputeBakeSourceHash()
        {
            string[] sourcePaths =
            {
                "Assets/NeonCity/Editor/ChunkGenerator.cs",
                "Assets/NeonCity/Editor/ChunkBuilder.cs",
                "Assets/NeonCity/Editor/MeshBuilder.cs",
                "Assets/NeonCity/Editor/NeonCityCityBakeWindow.cs",
                "Assets/NeonCity/Runtime/WorldMath.cs",
                "Assets/NeonCity/Runtime/NoiseUtil.cs",
                "Assets/NeonCity/Runtime/WorldConfig.cs",
                "Assets/NeonCity/Runtime/ChunkData.cs",
                "Assets/NeonCity/Runtime/ChunkView.cs"
            };

            var sourceBuilder = new StringBuilder(8192);
            for (int i = 0; i < sourcePaths.Length; i++)
            {
                string relativePath = sourcePaths[i];
                string absolutePath = Path.Combine(
                    Application.dataPath,
                    relativePath.Substring("Assets/".Length));
                if (!File.Exists(absolutePath))
                    throw new InvalidOperationException("Bake source file is missing: " + relativePath);

                sourceBuilder.Append(relativePath).Append('|')
                    .Append(Hash128.Compute(File.ReadAllText(absolutePath)).ToString()).Append('|');
            }

            return Hash128.Compute(sourceBuilder.ToString()).ToString();
        }

        void PersistMeshesAndMaterials(
            GameObject root,
            ChunkView view,
            string chunkMeshFolder,
            string materialsFolder)
        {
            Dictionary<Mesh, Mesh> meshAssets = new Dictionary<Mesh, Mesh>();
            HashSet<Mesh> transientMeshes = new HashSet<Mesh>(view.meshes);

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh source = filters[i].sharedMesh;
                if (source != null)
                    filters[i].sharedMesh = GetOrCreateMeshAsset(source, chunkMeshFolder, meshAssets);
            }

            MeshCollider[] colliders = root.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Mesh source = colliders[i].sharedMesh;
                if (source == null)
                    continue;

                Mesh persistentMesh = GetOrCreateMeshAsset(source, chunkMeshFolder, meshAssets);
                persistentMesh.SetPreBakeCollisionMesh(colliders[i].convex, true);
                EditorUtility.SetDirty(persistentMesh);
                AssetDatabase.SaveAssetIfDirty(persistentMesh);
                colliders[i].sharedMesh = persistentMesh;
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] sourceMaterials = renderers[i].sharedMaterials;
                bool changed = false;

                for (int m = 0; m < sourceMaterials.Length; m++)
                {
                    Material source = sourceMaterials[m];
                    if (source == null || AssetDatabase.Contains(source))
                        continue;

                    if (!materialAssets.TryGetValue(source, out Material persistent))
                    {
                        persistent = new Material(source);
                        string name = SafeFileName(source.name);
                        string path = AssetDatabase.GenerateUniqueAssetPath(
                            materialsFolder + "/Generated_" + name + ".mat");
                        AssetDatabase.CreateAsset(persistent, path);
                        materialAssets.Add(source, persistent);
                        temporaryMaterials.Add(source);
                    }

                    sourceMaterials[m] = persistent;
                    changed = true;
                }

                if (changed)
                    renderers[i].sharedMaterials = sourceMaterials;
            }

            view.meshes.Clear();
            foreach (Mesh mesh in transientMeshes)
            {
                if (mesh != null && !AssetDatabase.Contains(mesh))
                    DestroyImmediate(mesh);
            }
        }

        static Mesh GetOrCreateMeshAsset(
            Mesh source,
            string folder,
            Dictionary<Mesh, Mesh> cache)
        {
            if (AssetDatabase.Contains(source))
                return source;

            if (cache.TryGetValue(source, out Mesh existing))
                return existing;

            Mesh copy = UnityEngine.Object.Instantiate(source);
            copy.name = source.name;
            string path = AssetDatabase.GenerateUniqueAssetPath(
                folder + "/" + SafeFileName(source.name) + ".asset");
            AssetDatabase.CreateAsset(copy, path);
            cache.Add(source, copy);
            return copy;
        }

        static HashSet<string> CollectSharedDependencyGuids(
            List<string> prefabPaths,
            string contentRoot)
        {
            var dependencyUsageCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            string normalizedContentRoot = string.IsNullOrWhiteSpace(contentRoot)
                ? string.Empty
                : contentRoot.Replace('\\', '/').TrimEnd('/') + "/";

            foreach (string prefabPath in prefabPaths)
            {
                var prefabDependencyGuids = new HashSet<string>(StringComparer.Ordinal);
                string[] dependencies = AssetDatabase.GetDependencies(prefabPath, true);
                foreach (string dependencyPath in dependencies)
                {
                    if (string.IsNullOrEmpty(dependencyPath) ||
                        !dependencyPath.StartsWith("Assets/", StringComparison.Ordinal))
                        continue;

                    string normalizedDependencyPath = dependencyPath.Replace('\\', '/');
                    if (IsGeneratedChunkContentPath(normalizedDependencyPath, normalizedContentRoot))
                        continue;

                    string extension = Path.GetExtension(normalizedDependencyPath).ToLowerInvariant();
                    if (extension == ".cs" || extension == ".asmdef" || extension == ".dll")
                        continue;

                    Type assetType = AssetDatabase.GetMainAssetTypeAtPath(dependencyPath);
                    if (assetType == null || typeof(MonoScript).IsAssignableFrom(assetType))
                        continue;

                    string guid = AssetDatabase.AssetPathToGUID(dependencyPath);
                    if (!string.IsNullOrEmpty(guid))
                        prefabDependencyGuids.Add(guid);
                }

                // Count each dependency once per chunk prefab, even when several
                // components in the same prefab reference the same asset.
                foreach (string guid in prefabDependencyGuids)
                {
                    dependencyUsageCounts.TryGetValue(guid, out int usageCount);
                    dependencyUsageCounts[guid] = usageCount + 1;
                }
            }

            var sharedGuids = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> dependency in dependencyUsageCounts)
            {
                if (dependency.Value > 1)
                    sharedGuids.Add(dependency.Key);
            }

            return sharedGuids;
        }

        static bool IsGeneratedChunkContentPath(string dependencyPath, string contentRootPrefix)
        {
            if (string.IsNullOrEmpty(contentRootPrefix) ||
                !dependencyPath.StartsWith(contentRootPrefix, StringComparison.Ordinal))
                return false;

            string relativePath = dependencyPath.Substring(contentRootPrefix.Length);
            int separator = relativePath.IndexOf('/');
            string topLevelFolder = separator >= 0
                ? relativePath.Substring(0, separator)
                : relativePath;

            return topLevelFolder.StartsWith("Chunk_", StringComparison.Ordinal);
        }

        static void RegisterSharedDependencies(
            AddressableAssetSettings settings,
            AddressableAssetGroup sharedGroup,
            HashSet<string> desiredGuids,
            List<string> newlyAddedGuids)
        {
            foreach (string guid in desiredGuids)
            {
                // Preserve assets already owned by another Addressables group.
                if (settings.FindAssetEntry(guid) != null)
                    continue;

                AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, sharedGroup);
                entry.address = "NeonCity/Shared/" + guid;
                settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryMoved, entry, true);
                newlyAddedGuids.Add(guid);
            }
        }

        static AddressableAssetGroup GetOrCreateSharedAssetGroup(AddressableAssetSettings settings)
        {
            AddressableAssetGroup group = settings.FindGroup(SharedAddressableGroupName);
            if (group == null)
            {
                group = settings.CreateGroup(
                    SharedAddressableGroupName,
                    false,
                    false,
                    true,
                    null,
                    typeof(BundledAssetGroupSchema),
                    typeof(ContentUpdateGroupSchema));
            }

            BundledAssetGroupSchema schema = group.GetSchema<BundledAssetGroupSchema>();
            if (schema == null)
                schema = group.AddSchema<BundledAssetGroupSchema>();

            // Shared materials, prefabs and their textures get their own dependency bundles.
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
            EditorUtility.SetDirty(group);
            EditorUtility.SetDirty(schema);
            return group;
        }

        static AddressableAssetSettings GetOrCreateAddressablesSettings()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            if (settings == null)
                throw new InvalidOperationException("Could not create Addressables settings.");
            return settings;
        }

        static AddressableAssetGroup GetOrCreateChunkGroup(AddressableAssetSettings settings)
        {
            AddressableAssetGroup group = settings.FindGroup(AddressableGroupName);
            if (group == null)
            {
                group = settings.CreateGroup(
                    AddressableGroupName,
                    false,
                    false,
                    true,
                    null,
                    typeof(BundledAssetGroupSchema),
                    typeof(ContentUpdateGroupSchema));
            }

            BundledAssetGroupSchema schema = group.GetSchema<BundledAssetGroupSchema>();
            if (schema == null)
                schema = group.AddSchema<BundledAssetGroupSchema>();

            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
            EditorUtility.SetDirty(group);
            EditorUtility.SetDirty(schema);
            return group;
        }

        static void EnsureAssetFolder(string folderPath)
        {
            string[] parts = folderPath.Split('/');
            string current = parts[0];

            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        static string SafeFileName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "GeneratedAsset";

            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_' && chars[i] != '-')
                    chars[i] = '_';
            }

            return new string(chars);
        }

        void DestroyTemporaryRoot()
        {
            if (temporaryRoot == null)
                return;

            DestroyImmediate(temporaryRoot);
            temporaryRoot = null;
        }

        static readonly ProfilerMarker GeneratorRunMarker =
            new ProfilerMarker("GBC.ChunkGenerator.Run");
        static readonly ProfilerMarker BuilderBuildMarker =
            new ProfilerMarker("GBC.ChunkBuilder.Build");
        static readonly ProfilerMarker PersistMeshesMarker =
            new ProfilerMarker("GBC.Bake.PersistMeshesAndMaterials");
        static readonly ProfilerMarker SavePrefabMarker =
            new ProfilerMarker("GBC.Bake.SaveAsPrefabAsset");

        static bool MoveNextMarked(IEnumerator routine, ProfilerMarker marker, ref long elapsedTicks)
        {
            long start = Stopwatch.GetTimestamp();
            bool hasNext;
            using (marker.Auto())
                hasNext = routine.MoveNext();
            elapsedTicks += Stopwatch.GetTimestamp() - start;
            return hasNext;
        }

        static double TicksToMilliseconds(long ticks)
        {
            return ticks * 1000.0 / Stopwatch.Frequency;
        }

        void EditorTick()
        {
            if (!baking || bakeRoutine == null)
                return;

            double start = EditorApplication.timeSinceStartup;
            // This is a cooperative per-Editor-update slice: one MoveNext may exceed it,
            // but the editor yields between generator/build steps. CI intentionally runs synchronously.
            double workBudgetMs = config != null
                ? Mathf.Clamp(config.chunkBudgetMs, 0.1f, 10f)
                : 2.0f;

            try
            {
                do
                {
                    if (!bakeRoutine.MoveNext())
                    {
                        FinishBake(true, null);
                        return;
                    }
                }
                while ((EditorApplication.timeSinceStartup - start) * 1000.0 < workBudgetMs);

                if (EditorUtility.DisplayCancelableProgressBar("Baking Neon City", status, progress))
                    FinishBake(false, null);
            }
            catch (Exception exception)
            {
                FinishBake(false, exception);
            }

            Repaint();
        }

        void CancelBake()
        {
            FinishBake(false, null);
        }

        void FinishBake(bool completed, Exception exception)
        {
            EditorApplication.update -= EditorTick;
            ChunkBuilder.ClearPrefabBatchTemplateCache();

            if (bakeRoutine is IDisposable disposable)
            {
                try { disposable.Dispose(); }
                catch (Exception disposeException) { Debug.LogException(disposeException); }
            }

            bakeRoutine = null;
            baking = false;
            EditorUtility.ClearProgressBar();

            bool resumePlay = resumePlayAfterAutomaticBake;
            resumePlayAfterAutomaticBake = false;

            if (exception != null)
            {
                status = "Bake failed";
                Debug.LogException(exception);
                if (resumePlay)
                    Debug.LogError("Neon City: automatic Bake failed. Play Mode remains stopped.");
                else
                    EditorUtility.DisplayDialog("Neon City", "Bake failed. See Console for details.", "OK");
            }
            else if (completed)
            {
                status = "Bake complete";
                if (resumePlay)
                {
                    Debug.Log("Neon City: automatic Bake completed. Verifying manifest and Addressables before Play Mode.");
                    EditorApplication.delayCall += ResumePlayAfterAutomaticBake;
                }
                else
                {
                    EditorUtility.DisplayDialog(
                        "Neon City",
                        "City chunks have been baked and assigned to World Config. Press Play to stream them.",
                        "OK");
                }
            }
            else
            {
                status = "Bake cancelled. The previous baked city remains assigned.";
                if (resumePlay)
                    Debug.LogWarning("Neon City: automatic Bake was cancelled. Play Mode remains stopped.");
            }

            Repaint();
        }
    }
}