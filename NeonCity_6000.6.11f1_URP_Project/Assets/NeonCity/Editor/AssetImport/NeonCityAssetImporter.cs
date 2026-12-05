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
    /// Builds Unity prefabs from generated FBX + .neoncity.json pairs.
    /// The source FBX remains untouched; colliders are created from the explicit sidecar contract.
    /// </summary>
    public static class NeonCityAssetImporter
    {
        const string OutputFolder = "Assets/NeonCity/Generated/Prefabs";

        [MenuItem("Tools/NeonCity/Build Prefabs From Selected FBXs")]
        static void BuildSelectedPrefabs()
        {
            UnityEngine.Object[] selected = Selection.GetFiltered<UnityEngine.Object>(SelectionMode.Assets);
            var fbxPaths = new List<string>();

            foreach (UnityEngine.Object item in selected)
            {
                string path = AssetDatabase.GetAssetPath(item);
                if (!string.IsNullOrEmpty(path) &&
                    string.Equals(Path.GetExtension(path), ".fbx", StringComparison.OrdinalIgnoreCase))
                    fbxPaths.Add(path);
            }

            if (fbxPaths.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "NeonCity Asset Import",
                    "Select one or more imported .fbx assets in the Project window.",
                    "OK");
                return;
            }

            EnsureOutputFolder();

            int succeeded = 0;
            var failures = new List<string>();
            Scene previewScene = EditorSceneManager.NewPreviewScene();

            try
            {
                for (int i = 0; i < fbxPaths.Count; i++)
                {
                    string fbxPath = fbxPaths[i];
                    EditorUtility.DisplayProgressBar(
                        "NeonCity Asset Import",
                        "Building prefab " + (i + 1) + " / " + fbxPaths.Count + ": " + Path.GetFileName(fbxPath),
                        (float)i / fbxPaths.Count);

                    try
                    {
                        if (BuildPrefab(fbxPath, previewScene))
                            succeeded++;
                    }
                    catch (Exception exception)
                    {
                        failures.Add(fbxPath + ": " + exception.Message);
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
        public static void BuildPrefabForValidation(string fbxPath)
        {
            BuildPrefabForValidation(fbxPath, OutputFolder);
        }

        public static void BuildPrefabForValidation(string fbxPath, string outputFolder)
        {
            if (string.IsNullOrWhiteSpace(fbxPath))
                throw new ArgumentException("A FBX asset path is required.", nameof(fbxPath));
            if (string.IsNullOrWhiteSpace(outputFolder))
                throw new ArgumentException("A prefab output folder is required.", nameof(outputFolder));

            EnsureOutputFolder(outputFolder);
            Scene previewScene = EditorSceneManager.NewPreviewScene();
            try
            {
                if (!BuildPrefab(fbxPath, previewScene, outputFolder))
                    throw new InvalidOperationException("NeonCity prefab import did not produce an asset: " + fbxPath);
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

        static bool BuildPrefab(string fbxPath, Scene previewScene, string outputFolder = OutputFolder)
        {
            ConfigureFbxImporter(fbxPath);
            string sidecarPath = Path.ChangeExtension(ToAbsoluteProjectPath(fbxPath), ".neoncity.json");
            if (!File.Exists(sidecarPath))
                throw new FileNotFoundException("Matching sidecar was not found.", sidecarPath);

            string json = File.ReadAllText(sidecarPath);
            if (!NeonCityAssetManifest.TryParse(json, out NeonCityAssetManifest manifest, out string error))
                throw new InvalidDataException(error);

            GameObject importedAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (importedAsset == null)
                throw new InvalidOperationException(
                    "Unity did not import this FBX as a GameObject. Verify Unity's native FBX ModelImporter is enabled: " + fbxPath);

            GameObject prefabRoot = new GameObject(manifest.assetName);
            SceneManager.MoveGameObjectToScene(prefabRoot, previewScene);

            try
            {
                GameObject visualRoot = UnityEngine.Object.Instantiate(importedAsset, prefabRoot.transform);
                visualRoot.name = manifest.assetName + "_Visual";
                visualRoot.transform.localPosition = Vector3.zero;
                visualRoot.transform.localRotation = Quaternion.identity;
                visualRoot.transform.localScale = Vector3.one;
                ApplyUrpMaterials(visualRoot, manifest);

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

        static void ConfigureFbxImporter(string fbxPath)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException("Unity's native ModelImporter did not recognize FBX: " + fbxPath);

            bool changed = false;
            if (Math.Abs(importer.globalScale - 1f) > 0.0001f) { importer.globalScale = 1f; changed = true; }
            if (!importer.isReadable) { importer.isReadable = true; changed = true; }
            if (importer.importNormals != ModelImporterNormals.Import) { importer.importNormals = ModelImporterNormals.Import; changed = true; }
            if (importer.meshCompression != ModelImporterMeshCompression.Off) { importer.meshCompression = ModelImporterMeshCompression.Off; changed = true; }
            if (!importer.useFileScale) { importer.useFileScale = true; changed = true; }
            if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
            { importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; changed = true; }
            if (changed) importer.SaveAndReimport();
        }

        const string MaterialFolder = "Assets/NeonCity/Generated/Materials";

        static void ApplyUrpMaterials(GameObject visualRoot, NeonCityAssetManifest manifest)
        {
            var palette = new Dictionary<string, NeonCityAssetMaterial>(StringComparer.Ordinal);
            foreach (NeonCityAssetMaterial paletteEntry in manifest.materials)
                palette.Add(paletteEntry.name, paletteEntry);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                throw new InvalidOperationException("URP/Lit shader is unavailable; verify the project's URP package and pipeline asset.");

            EnsureOutputFolder(MaterialFolder);
            Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                Renderer renderer = renderers[rendererIndex];
                Material[] sourceMaterials = renderer.sharedMaterials;
                if (sourceMaterials == null || sourceMaterials.Length == 0)
                    throw new InvalidDataException("FBX renderer has no material slots: " + renderer.name);

                var urpMaterials = new Material[sourceMaterials.Length];
                for (int materialIndex = 0; materialIndex < sourceMaterials.Length; materialIndex++)
                {
                    Material source = sourceMaterials[materialIndex];
                    if (source == null)
                        throw new InvalidDataException("FBX contains an empty material slot: " + renderer.name);

                    if (!palette.TryGetValue(source.name, out NeonCityAssetMaterial definition))
                        throw new InvalidDataException("FBX material is missing from sidecar palette: " + source.name);

                    string materialPath = MaterialFolder + "/" + SanitizeFileName(source.name) + ".mat";
                    Material target = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                    if (target == null)
                    {
                        target = new Material(urpLit);
                        target.name = source.name;
                        AssetDatabase.CreateAsset(target, materialPath);
                    }
                    else if (target.shader != urpLit)
                    {
                        target.shader = urpLit;
                    }

                    CopyFbxMaterialToUrp(source, target, definition);
                    target.enableInstancing = true;
                    EditorUtility.SetDirty(target);
                    urpMaterials[materialIndex] = target;
                }

                renderer.sharedMaterials = urpMaterials;
            }

        }

        static void CopyFbxMaterialToUrp(Material source, Material target, NeonCityAssetMaterial definition)
        {
            Color baseColor = new Color(definition.baseColor[0], definition.baseColor[1], definition.baseColor[2], 1f);
            target.SetColor("_BaseColor", baseColor);
            target.SetFloat("_Metallic", definition.metallic);
            target.SetFloat("_Smoothness", 1f - definition.roughness);

            if (source.HasProperty("_MainTex") && target.HasProperty("_BaseMap"))
            {
                Texture texture = source.GetTexture("_MainTex");
                target.SetTexture("_BaseMap", texture);
                target.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
                target.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
            }

            if (source.HasProperty("_BumpMap") && target.HasProperty("_BumpMap"))
                target.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));

            Color emission = baseColor * definition.emission;
            target.SetColor("_EmissionColor", emission);
            if (emission.maxColorComponent > 0.0001f)
                target.EnableKeyword("_EMISSION");
            else
                target.DisableKeyword("_EMISSION");
        }

        static Dictionary<string, Transform> BuildNodeLookup(Transform root)
        {
            var result = new Dictionary<string, Transform>(StringComparer.Ordinal);
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform item = transforms[i];
                if (result.ContainsKey(item.name))
                    throw new InvalidDataException("FBX contains an ambiguous duplicate node name: " + item.name);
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
                        "FBX is missing a node declared by its sidecar: " + nodeName);

                MeshFilter filter = node.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                    throw new InvalidDataException(
                        "FBX part node has no renderable mesh: " + nodeName);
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
                throw new InvalidDataException("Imported FBX contains no MeshFilter geometry.");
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
