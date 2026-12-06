using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonCity.Editor
{
    [InitializeOnLoad]
    public sealed class NeonCityCityBakeWindow : EditorWindow
    {
        const string BakedRoot = "Assets/NeonCity/BakedCity";
        const string ConfigPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
        const string StarterScenePath = "Assets/Scenes/NeonCity.unity";
        const int DefaultMinChunk = -7;
        const int DefaultMaxChunk = 7;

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
            window.minChunkX = DefaultMinChunk;
            window.maxChunkX = DefaultMaxChunk;
            window.minChunkZ = DefaultMinChunk;
            window.maxChunkZ = DefaultMaxChunk;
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
                window.status = "First Play: preparing the default 225-chunk world...";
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
                    manifest.seed != candidate.seed ||
                    !manifest.TryValidate(out _))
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
        const double EditorWorkBudgetMs = 8.0;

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
            runner.minChunkX = -7;
            runner.maxChunkX = 7;
            runner.minChunkZ = -7;
            runner.maxChunkZ = 7;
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

            const int expectedChunks = 225;
            if (manifest.chunks == null || manifest.chunks.Length != expectedChunks ||
                manifest.minChunkX != -7 || manifest.maxChunkX != 7 ||
                manifest.minChunkZ != -7 || manifest.maxChunkZ != 7)
            {
                throw new InvalidOperationException(
                    "CI bake produced an unexpected region. Expected 225 chunks with bounds -7..7.");
            }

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
                    "Expected exactly 225 chunk Addressables entries, found " + registeredAddresses.Count + ".");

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
                config = (WorldConfig)EditorGUILayout.ObjectField(
                    "World Config", config, typeof(WorldConfig), false);

                if (config != null)
                    seed = EditorGUILayout.IntField("Generation Seed", seed);

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Chunk bounds (inclusive)", EditorStyles.boldLabel);
                minChunkX = EditorGUILayout.IntField("Min X", minChunkX);
                maxChunkX = EditorGUILayout.IntField("Max X", maxChunkX);
                minChunkZ = EditorGUILayout.IntField("Min Z", minChunkZ);
                maxChunkZ = EditorGUILayout.IntField("Max Z", maxChunkZ);

                int width = Math.Max(0, maxChunkX - minChunkX + 1);
                int depth = Math.Max(0, maxChunkZ - minChunkZ + 1);
                int total = width * depth;
                float chunkMeters = WorldMath.CH;

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Chunks", total.ToString());
                EditorGUILayout.LabelField(
                    "Approximate footprint",
                    (width * chunkMeters).ToString("0") + " × " +
                    (depth * chunkMeters).ToString("0") + " m");

                if (total > 0 && total <= 4096)
                {
                    EditorGUILayout.HelpBox(
                        "Default 15×15 = 225 chunks, approximately 1.44×1.44 km = 2.07 km². Reduce bounds for a smaller test bake.",
                        MessageType.None);
                }
                else
                {
                    EditorGUILayout.HelpBox("Choose a valid region containing 1–4096 chunks.", MessageType.Warning);
                }

                EditorGUILayout.Space(8);
                using (new EditorGUI.DisabledScope(
                           config == null || total <= 0 || total > 4096 ||
                           maxChunkX < minChunkX || maxChunkZ < minChunkZ ||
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
            if (config != null)
                return;

            string[] guids = AssetDatabase.FindAssets("t:WorldConfig");
            if (guids.Length == 0)
                return;

            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            config = AssetDatabase.LoadAssetAtPath<WorldConfig>(path);
            if (config != null)
                seed = config.seed;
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

            int total = (maxChunkX - minChunkX + 1) * (maxChunkZ - minChunkZ + 1);
            if (total <= 0 || total > 4096)
                return;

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
            string chunksFolder = buildRoot + "/Chunks";
            string meshesFolder = buildRoot + "/Meshes";
            string materialsFolder = buildRoot + "/Materials";
            string manifestPath = buildRoot + "/CityManifest.asset";

            List<BakedChunkEntry> manifestEntries = new List<BakedChunkEntry>();
            List<string> prefabPaths = new List<string>();
            List<string> prefabAddresses = new List<string>();
            AddressableAssetSettings settings = null;
            AddressableAssetGroup sharedGroup = null;
            HashSet<string> desiredSharedGuids = null;
            List<string> newlyAddedSharedGuids = new List<string>();
            BakedCityManifest previousManifest = config.bakedCity;
            int previousSeed = config.seed;
            bool bakeCommitted = false;

            previousActiveScene = SceneManager.GetActiveScene();

            try
            {
                EnsureAssetFolder(chunksFolder);
                EnsureAssetFolder(meshesFolder);
                EnsureAssetFolder(materialsFolder);

                NoiseUtil.Seed = seed;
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

                        ChunkData data = new ChunkData(cx, cz);
                        IEnumerator generation = new ChunkGenerator(data).Run();
                        while (generation.MoveNext())
                            yield return null;

                        temporaryRoot = new GameObject("Baked Chunk " + cx + "," + cz);
                        SceneManager.MoveGameObjectToScene(temporaryRoot, bakeScene);

                        ChunkView view = temporaryRoot.AddComponent<ChunkView>();
                        view.cx = cx;
                        view.cz = cz;
                        view.roadSegments = data.roads.ToArray();
                        view.shopPoints = data.shopPoints.ToArray();

                        status = "Building meshes for chunk " + cx + ", " + cz;
                        IEnumerator build = new ChunkBuilder(config).Build(data, view);
                        while (build.MoveNext())
                            yield return null;

                        string chunkMeshFolder = meshesFolder + "/Chunk_" + cx + "_" + cz;
                        EnsureAssetFolder(chunkMeshFolder);
                        PersistMeshesAndMaterials(
                            temporaryRoot,
                            view,
                            chunkMeshFolder,
                            materialsFolder);

                        string prefabPath = chunksFolder + "/Chunk_" + cx + "_" + cz + ".prefab";
                        PrefabUtility.SaveAsPrefabAsset(temporaryRoot, prefabPath, out bool saved);
                        if (!saved)
                            throw new InvalidOperationException("Failed to save baked prefab: " + prefabPath);

                        string address = "NeonCity/" + buildId + "/Chunk_" + cx + "_" + cz;
                        manifestEntries.Add(new BakedChunkEntry
                        {
                            coordinate = new Vector2Int(cx, cz),
                            address = address
                        });
                        prefabPaths.Add(prefabPath);
                        prefabAddresses.Add(address);

                        DestroyTemporaryRoot();
                        completed++;
                        progress = completed / (float)total;
                        yield return null;
                    }
                }

                status = "Registering Addressables...";
                settings = GetOrCreateAddressablesSettings();
                AddressableAssetGroup group = GetOrCreateChunkGroup(settings);
                sharedGroup = GetOrCreateSharedAssetGroup(settings);
                desiredSharedGuids = CollectSharedDependencyGuids(prefabPaths, buildRoot);
                RegisterSharedDependencies(
                    settings, sharedGroup, desiredSharedGuids, newlyAddedSharedGuids);

                for (int i = 0; i < prefabPaths.Count; i++)
                {
                    string guid = AssetDatabase.AssetPathToGUID(prefabPaths[i]);
                    if (string.IsNullOrEmpty(guid))
                        throw new InvalidOperationException("Could not obtain asset GUID: " + prefabPaths[i]);

                    AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group);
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

                config.seed = seed;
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
                    CleanupPreviousBuilds(settings, buildRoot, sharedGroup, desiredSharedGuids);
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
                    EditorUtility.SetDirty(config);

                    if (settings != null)
                    {
                        foreach (string guid in newlyAddedSharedGuids)
                        {
                            if (settings.FindAssetEntry(guid) != null)
                                settings.RemoveAssetEntry(guid);
                        }

                        foreach (string prefabPath in prefabPaths)
                        {
                            string guid = AssetDatabase.AssetPathToGUID(prefabPath);
                            if (!string.IsNullOrEmpty(guid) && settings.FindAssetEntry(guid) != null)
                                settings.RemoveAssetEntry(guid);
                        }

                        EditorUtility.SetDirty(settings);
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
                EditorUtility.ClearProgressBar();
            }
        }

        static void CleanupPreviousBuilds(
            AddressableAssetSettings settings,
            string activeBuildRoot,
            AddressableAssetGroup sharedGroup,
            HashSet<string> desiredSharedGuids)
        {
            string buildsRoot = BakedRoot + "/Builds";
            if (!AssetDatabase.IsValidFolder(buildsRoot))
                return;

            string[] buildFolders = AssetDatabase.GetSubFolders(buildsRoot);
            foreach (string buildFolder in buildFolders)
            {
                if (string.Equals(buildFolder, activeBuildRoot, StringComparison.Ordinal))
                    continue;

                string chunksFolder = buildFolder + "/Chunks";
                if (AssetDatabase.IsValidFolder(chunksFolder))
                {
                    string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { chunksFolder });
                    foreach (string guid in prefabGuids)
                    {
                        if (settings.FindAssetEntry(guid) != null)
                            settings.RemoveAssetEntry(guid);
                    }
                }

                AssetDatabase.DeleteAsset(buildFolder);
            }

            // The chunk group is dedicated to the active bake. Reconcile it against the
            // actual chunk prefabs instead of assuming every historical entry was removed
            // with its old build folder. This prevents orphaned Addressables entries from
            // accumulating across repeated bakes or restored caches.
            AddressableAssetGroup chunkGroup = settings.FindGroup(AddressableGroupName);
            if (chunkGroup != null)
            {
                string activeChunksFolder = activeBuildRoot + "/Chunks";
                HashSet<string> activeChunkGuids = new HashSet<string>();
                if (AssetDatabase.IsValidFolder(activeChunksFolder))
                {
                    string[] activePrefabGuids =
                        AssetDatabase.FindAssets("t:Prefab", new[] { activeChunksFolder });
                    foreach (string guid in activePrefabGuids)
                        activeChunkGuids.Add(guid);
                }

                List<AddressableAssetEntry> existingChunkEntries =
                    new List<AddressableAssetEntry>(chunkGroup.entries);
                foreach (AddressableAssetEntry entry in existingChunkEntries)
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
                List<AddressableAssetEntry> existingEntries =
                    new List<AddressableAssetEntry>(sharedGroup.entries);
                foreach (AddressableAssetEntry entry in existingEntries)
                {
                    if (entry != null && !desiredSharedGuids.Contains(entry.guid))
                        settings.RemoveAssetEntry(entry.guid);
                }

                EditorUtility.SetDirty(sharedGroup);
            }

            EditorUtility.SetDirty(settings);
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
            string buildRoot)
        {
            HashSet<string> guids = new HashSet<string>();
            string chunksPrefix = buildRoot + "/Chunks/";
            string meshesPrefix = buildRoot + "/Meshes/";

            foreach (string prefabPath in prefabPaths)
            {
                string[] dependencies = AssetDatabase.GetDependencies(prefabPath, true);
                foreach (string dependencyPath in dependencies)
                {
                    if (string.IsNullOrEmpty(dependencyPath) ||
                        !dependencyPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                        dependencyPath.StartsWith(chunksPrefix, StringComparison.Ordinal) ||
                        dependencyPath.StartsWith(meshesPrefix, StringComparison.Ordinal))
                        continue;

                    string extension = Path.GetExtension(dependencyPath).ToLowerInvariant();
                    if (extension == ".cs" || extension == ".asmdef" || extension == ".dll")
                        continue;

                    Type assetType = AssetDatabase.GetMainAssetTypeAtPath(dependencyPath);
                    if (assetType == null || typeof(MonoScript).IsAssignableFrom(assetType))
                        continue;

                    string guid = AssetDatabase.AssetPathToGUID(dependencyPath);
                    if (!string.IsNullOrEmpty(guid))
                        guids.Add(guid);
                }
            }

            return guids;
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

        void EditorTick()
        {
            if (!baking || bakeRoutine == null)
                return;

            double start = EditorApplication.timeSinceStartup;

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
                while ((EditorApplication.timeSinceStartup - start) * 1000.0 < EditorWorkBudgetMs);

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