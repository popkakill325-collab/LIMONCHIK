using System;
using System.Collections.Generic;
using System.IO;
using NeonCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonCity.Editor
{
    /// <summary>
    /// Builds Unity prefabs from generated GLB + .neoncity.json pairs.
    /// The source GLB remains untouched; colliders are created from the explicit sidecar contract.
    /// </summary>
    public static class NeonCityAssetImporter
    {
        const string OutputFolder = "Assets/NeonCity/Generated/Prefabs";

        [MenuItem("Tools/NeonCity/Build Prefabs From Selected GLBs")]
        static void BuildSelectedPrefabs()
        {
            UnityEngine.Object[] selected = Selection.GetFiltered<UnityEngine.Object>(SelectionMode.Assets);
            var glbPaths = new List<string>();

            foreach (UnityEngine.Object item in selected)
            {
                string path = AssetDatabase.GetAssetPath(item);
                if (!string.IsNullOrEmpty(path) &&
                    string.Equals(Path.GetExtension(path), ".glb", StringComparison.OrdinalIgnoreCase))
                    glbPaths.Add(path);
            }

            if (glbPaths.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "NeonCity Asset Import",
                    "Select one or more imported .glb assets in the Project window.",
                    "OK");
                return;
            }

            EnsureOutputFolder();

            int succeeded = 0;
            var failures = new List<string>();
            Scene previewScene = EditorSceneManager.NewPreviewScene();

            try
            {
                for (int i = 0; i < glbPaths.Count; i++)
                {
                    string glbPath = glbPaths[i];
                    EditorUtility.DisplayProgressBar(
                        "NeonCity Asset Import",
                        "Building prefab " + (i + 1) + " / " + glbPaths.Count + ": " + Path.GetFileName(glbPath),
                        (float)i / glbPaths.Count);

                    try
                    {
                        if (BuildPrefab(glbPath, previewScene))
                            succeeded++;
                    }
                    catch (Exception exception)
                    {
                        failures.Add(glbPath + ": " + exception.Message);
                        Debug.LogException(exception);
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                EditorSceneManager.ClosePreviewScene(previewScene);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = "Created or updated " + succeeded + " prefab(s).";
            if (failures.Count > 0)
                summary += "\n\nFailed (" + failures.Count + "):\n" + string.Join("\n", failures);

            Debug.Log("[NeonCity] " + summary);
            EditorUtility.DisplayDialog("NeonCity Asset Import", summary, "OK");
        }

        /// <summary>
        /// Deterministic entry point for automated EditMode integration tests and editor tooling.
        /// Creates the prefab using the same import path as the menu command.
        /// </summary>
        public static void BuildPrefabForValidation(string glbPath)
        {
            BuildPrefabForValidation(glbPath, OutputFolder);
        }

        public static void BuildPrefabForValidation(string glbPath, string outputFolder)
        {
            if (string.IsNullOrWhiteSpace(glbPath))
                throw new ArgumentException("A GLB asset path is required.", nameof(glbPath));
            if (string.IsNullOrWhiteSpace(outputFolder))
                throw new ArgumentException("A prefab output folder is required.", nameof(outputFolder));

            EnsureOutputFolder(outputFolder);
            Scene previewScene = EditorSceneManager.NewPreviewScene();
            try
            {
                if (!BuildPrefab(glbPath, previewScene, outputFolder))
                    throw new InvalidOperationException("NeonCity prefab import did not produce an asset: " + glbPath);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(previewScene);
            }

            // Preserve the known-good per-asset refresh: it bounds importer state during the
            // full generated catalog test and makes the saved prefab immediately loadable.
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static bool BuildPrefab(string glbPath, Scene previewScene, string outputFolder = OutputFolder)
        {
            string sidecarPath = Path.ChangeExtension(ToAbsoluteProjectPath(glbPath), ".neoncity.json");
            if (!File.Exists(sidecarPath))
                throw new FileNotFoundException("Matching sidecar was not found.", sidecarPath);

            string json = File.ReadAllText(sidecarPath);
            if (!NeonCityAssetManifest.TryParse(json, out NeonCityAssetManifest manifest, out string error))
                throw new InvalidDataException(error);

            GameObject importedAsset = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
            if (importedAsset == null)
                throw new InvalidOperationException(
                    "Unity did not import this GLB as a GameObject. Verify the glTFast importer is enabled: " + glbPath);

            GameObject prefabRoot = new GameObject(manifest.assetName);
            SceneManager.MoveGameObjectToScene(prefabRoot, previewScene);

            try
            {
                GameObject visualRoot = UnityEngine.Object.Instantiate(importedAsset, prefabRoot.transform);
                visualRoot.name = manifest.assetName + "_Visual";
                visualRoot.transform.localPosition = Vector3.zero;
                visualRoot.transform.localRotation = Quaternion.identity;
                visualRoot.transform.localScale = Vector3.one;

                Dictionary<string, Transform> nodes = BuildNodeLookup(visualRoot.transform);
                ValidateManifestNodes(manifest, nodes);
                ApplyColliderContract(prefabRoot.transform, manifest, nodes);

                Bounds importedBounds = CalculateLocalBounds(prefabRoot.transform, visualRoot.transform);
                Vector2 lotSize = manifest.lotSizeMeters != null
                    ? new Vector2(manifest.lotSizeMeters[0], manifest.lotSizeMeters[1])
                    : Vector2.zero;

                NeonCityAssetDescriptor descriptor = prefabRoot.AddComponent<NeonCityAssetDescriptor>();
                descriptor.Initialize(manifest, lotSize, importedBounds);

                string prefabPath = outputFolder + "/" + SanitizeFileName(manifest.assetName) + ".prefab";
                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath, out bool success);
                if (!success || savedPrefab == null)
                    throw new InvalidOperationException("Unity failed to save prefab: " + prefabPath);

                Debug.Log("[NeonCity] Built " + prefabPath + " (" + manifest.assetType + ").");
                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(prefabRoot);
            }
        }

        static Dictionary<string, Transform> BuildNodeLookup(Transform root)
        {
            var result = new Dictionary<string, Transform>(StringComparer.Ordinal);
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform item = transforms[i];
                if (result.ContainsKey(item.name))
                    throw new InvalidDataException("GLB contains an ambiguous duplicate node name: " + item.name);
                result.Add(item.name, item);
            }
            return result;
        }

        static void ValidateManifestNodes(
            NeonCityAssetManifest manifest,
            Dictionary<string, Transform> nodes)
        {
            for (int i = 0; i < manifest.parts.Length; i++)
            {
                string nodeName = manifest.parts[i].nodeName;
                if (!nodes.TryGetValue(nodeName, out Transform node))
                    throw new InvalidDataException(
                        "GLB is missing a node declared by its sidecar: " + nodeName);

                MeshFilter filter = node.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                    throw new InvalidDataException(
                        "GLB part node has no renderable mesh: " + nodeName);
            }
        }

        static void ApplyColliderContract(
            Transform prefabRoot,
            NeonCityAssetManifest manifest,
            Dictionary<string, Transform> nodes)
        {
            if (string.Equals(manifest.collider.type, "box", StringComparison.Ordinal))
            {
                Vector3 sourceCenter = new Vector3(
                    manifest.collider.center[0],
                    manifest.collider.center[1],
                    manifest.collider.center[2]);
                Vector3 sourceSize = new Vector3(
                    manifest.collider.size[0],
                    manifest.collider.size[1],
                    manifest.collider.size[2]);
                Vector3 center = NeonCityAssetCoordinates.BlenderPositionToUnity(sourceCenter);
                Vector3 size = NeonCityAssetCoordinates.BlenderSizeToUnity(sourceSize);
                BoxCollider collider = prefabRoot.gameObject.AddComponent<BoxCollider>();
                collider.center = center;
                collider.size = size;
                return;
            }

            if (string.Equals(manifest.collider.type, "mesh", StringComparison.Ordinal))
            {
                for (int i = 0; i < manifest.collider.parts.Length; i++)
                {
                    string nodeName = manifest.collider.parts[i];
                    Transform node = nodes[nodeName];
                    MeshFilter filter = node.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null)
                        throw new InvalidDataException(
                            "Collider node has no readable MeshFilter mesh: " + nodeName);

                    MeshCollider collider = node.GetComponent<MeshCollider>();
                    if (collider == null)
                        collider = node.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = filter.sharedMesh;
                    collider.convex = false;
                }
                return;
            }

            throw new InvalidDataException("Unsupported collider type: " + manifest.collider.type);
        }

        static Bounds CalculateLocalBounds(Transform prefabRoot, Transform visualRoot)
        {
            MeshFilter[] filters = visualRoot.GetComponentsInChildren<MeshFilter>(true);
            bool hasBounds = false;
            Bounds result = new Bounds(Vector3.zero, Vector3.zero);

            foreach (MeshFilter filter in filters)
            {
                if (filter == null || filter.sharedMesh == null)
                    continue;

                Bounds meshBounds = filter.sharedMesh.bounds;
                Vector3 min = meshBounds.min;
                Vector3 max = meshBounds.max;

                for (int mask = 0; mask < 8; mask++)
                {
                    Vector3 corner = new Vector3(
                        (mask & 1) == 0 ? min.x : max.x,
                        (mask & 2) == 0 ? min.y : max.y,
                        (mask & 4) == 0 ? min.z : max.z);

                    Vector3 world = filter.transform.TransformPoint(corner);
                    Vector3 local = prefabRoot.InverseTransformPoint(world);
                    if (!hasBounds)
                    {
                        result = new Bounds(local, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        result.Encapsulate(local);
                    }
                }
            }

            if (!hasBounds)
                throw new InvalidDataException("Imported GLB contains no MeshFilter geometry.");
            return result;
        }

        static string ToAbsoluteProjectPath(string assetPath)
        {
            if (Path.IsPathRooted(assetPath))
                return assetPath;

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.GetFullPath(Path.Combine(projectRoot, assetPath));
        }

        static string SanitizeFileName(string value)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
                value = value.Replace(invalid[i], '_');
            return value;
        }

        static void EnsureOutputFolder(string folder = OutputFolder)
        {
            string[] segments = folder.Split('/');
            if (segments.Length < 2 || !string.Equals(segments[0], "Assets", StringComparison.Ordinal))
                throw new ArgumentException("Prefab output folder must be inside Assets.", nameof(folder));

            string current = segments[0];
            for (int i = 1; i < segments.Length; i++)
            {
                string next = current + "/" + segments[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    string guid = AssetDatabase.CreateFolder(current, segments[i]);
                    if (string.IsNullOrEmpty(guid))
                        throw new IOException("Unity could not create prefab output folder: " + next);
                }
                current = next;
            }
        }
    }
}
