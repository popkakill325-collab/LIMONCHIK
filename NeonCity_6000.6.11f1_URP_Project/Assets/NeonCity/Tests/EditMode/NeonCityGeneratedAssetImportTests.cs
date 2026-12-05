using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeonCity;
using NeonCity.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace NeonCity.Tests
{
    public sealed class NeonCityGeneratedAssetImportTests
    {
        const string SourceFolder = "Assets/NeonCity/Source/JapanStreet";

        [Test]
        public void GeneratedFbxLibraryImportsBatchA()
        {
            ValidateBatch(0);
        }

        [Test]
        public void GeneratedFbxLibraryImportsBatchB()
        {
            ValidateBatch(1);
        }

        [Test]
        public void GeneratedFbxLibraryImportsBatchC()
        {
            ValidateBatch(2);
        }

        [Test]
        public void GeneratedFbxLibraryImportsBatchD()
        {
            ValidateBatch(3);
        }

        [Test]
        public void GeneratedFbxLibraryImportsBatchE()
        {
            ValidateBatch(4);
        }

        [Test]
        public void GeneratedFbxLibraryImportsBatchF()
        {
            ValidateBatch(5);
        }

        [Test]
        public void GeneratedFbxLibraryImportsBatchG()
        {
            ValidateBatch(6);
        }

        [Test]
        public void GeneratedFbxLibraryImportsBatchH()
        {
            ValidateBatch(7);
        }

        static void ValidateBatch(int batchIndex)
        {
            string absoluteSourceFolder = Path.Combine(
                Application.dataPath, "NeonCity", "Source", "JapanStreet");
            if (!Directory.Exists(absoluteSourceFolder))
                Assert.Ignore("No generated Japanese FBX artifact was injected into this Unity test run.");

            string[] allFbxPaths = Directory.GetFiles(absoluteSourceFolder, "*.fbx")
                .Select(path => SourceFolder + "/" + Path.GetFileName(path))
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .ToArray();

            if (allFbxPaths.Length == 0)
                Assert.Ignore("Japanese FBX artifact contains no .fbx files.");

            string[] fbxPaths = allFbxPaths;
            Assert.That(fbxPaths.Length, Is.GreaterThan(0), "Import batch must not be empty.");
            Assert.That(fbxPaths.Length, Is.LessThanOrEqualTo(4),
                "At most four staged assets may be imported by one Unity Editor process.");
            WriteProgress("BATCH " + batchIndex + " START; assets=" + fbxPaths.Length);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            const string generatedRoot = "Assets/NeonCity/Generated";
            bool generatedRootExisted = AssetDatabase.IsValidFolder(generatedRoot);
            string prefabFolder = generatedRoot + "/Validation_" + System.Guid.NewGuid().ToString("N");
            int importedCount = 0;

            try
            {
                foreach (string fbxPath in fbxPaths)
                {
                    string assetFileName = Path.GetFileName(fbxPath);
                    WriteProgress("IMPORT START " + assetFileName);
                    AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);
                    WriteProgress("IMPORT DONE " + assetFileName);

                    string absoluteGlbPath = Path.Combine(
                        absoluteSourceFolder, assetFileName);
                    string sidecarPath = Path.ChangeExtension(absoluteGlbPath, ".neoncity.json");
                    Assert.That(File.Exists(sidecarPath), Is.True,
                        "Missing sidecar for " + fbxPath);

                    string json = File.ReadAllText(sidecarPath);
                    Assert.That(NeonCityAssetManifest.TryParse(
                        json,
                        out NeonCityAssetManifest manifest,
                        out string parseError), Is.True, parseError);

                    GameObject importedFbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                    Assert.That(importedFbx, Is.Not.Null,
                        "Unity's native FBX ModelImporter did not expose a GameObject for " + fbxPath);

                    Transform[] importedNodes = importedFbx.GetComponentsInChildren<Transform>(true);
                    var importedNodeNames = new HashSet<string>(
                        importedNodes.Select(transform => transform.name),
                        System.StringComparer.Ordinal);

                    foreach (NeonCityAssetPart part in manifest.parts)
                    {
                        Assert.That(importedNodeNames.Contains(part.nodeName), Is.True,
                            "FBX node is missing: " + part.nodeName + " in " + fbxPath);
                    }

                    WriteProgress("PREFAB BUILD START " + assetFileName);
                    NeonCityAssetImporter.BuildPrefabForValidation(fbxPath, prefabFolder);

                    ModelImporter configuredImporter = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                    Assert.That(configuredImporter, Is.Not.Null, "Native ModelImporter missing: " + fbxPath);
                    Assert.That(configuredImporter.isReadable, Is.True, "FBX mesh data must remain readable for colliders.");
                    Assert.That(configuredImporter.useFileScale, Is.True, "FBX file unit scale must be respected.");
                    Assert.That(configuredImporter.importNormals, Is.EqualTo(ModelImporterNormals.Import));
                    Assert.That(configuredImporter.meshCompression, Is.EqualTo(ModelImporterMeshCompression.Off));
                    Assert.That(configuredImporter.materialImportMode, Is.EqualTo(ModelImporterMaterialImportMode.ImportStandard));
                    WriteProgress("PREFAB BUILD DONE " + assetFileName);

                    string prefabPath = prefabFolder + "/" + manifest.assetName + ".prefab";
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    Assert.That(prefab, Is.Not.Null, "Prefab was not saved: " + prefabPath);
                    Assert.That(prefab.transform.localScale, Is.EqualTo(Vector3.one),
                        "Prefab root must remain metric and unscaled: " + manifest.assetName);

                    Renderer[] prefabRenderers = prefab.GetComponentsInChildren<Renderer>(true);
                    Assert.That(manifest.materials, Is.Not.Empty, "Sidecar PBR palette is missing: " + manifest.assetName);
                    Assert.That(prefabRenderers.Length, Is.GreaterThan(0), "Prefab has no renderers: " + manifest.assetName);
                    foreach (Renderer renderer in prefabRenderers)
                    {
                        Assert.That(renderer.sharedMaterials, Is.Not.Empty, "Renderer has no materials: " + renderer.name);
                        foreach (Material material in renderer.sharedMaterials)
                        {
                            Assert.That(material, Is.Not.Null, "Renderer contains a null material: " + renderer.name);
                            Assert.That(material.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"),
                                "Generated material is not URP-compatible: " + material.name);
                        }
                    }

                    NeonCityAssetDescriptor descriptor = prefab.GetComponent<NeonCityAssetDescriptor>();
                    Assert.That(descriptor, Is.Not.Null, "Prefab descriptor missing: " + manifest.assetName);
                    Assert.That(descriptor.AssetName, Is.EqualTo(manifest.assetName));
                    Assert.That(descriptor.SchemaVersion, Is.EqualTo(1));
                    Assert.That(descriptor.SourceUnits, Is.EqualTo("meters"));
                    if (manifest.module != null)
                    {
                        Assert.That(descriptor.Module, Is.Not.Null,
                            "Module metadata was not preserved: " + manifest.assetName);
                        Assert.That(descriptor.Module.family, Is.EqualTo(manifest.module.family));
                        Assert.That(descriptor.Module.role, Is.EqualTo(manifest.module.role));
                        Assert.That(descriptor.Module.variant, Is.EqualTo(manifest.module.variant));
                        Assert.That(descriptor.Module.snapPoints, Has.Length.EqualTo(manifest.module.snapPoints.Length));
                        Assert.That(descriptor.Module.compatibleWith, Is.EqualTo(manifest.module.compatibleWith));
                        Assert.That(descriptor.Module.materialSet, Is.EqualTo(manifest.module.materialSet));
                    }

                    Vector3 expectedUnityBoundsSize = new Vector3(
                        manifest.bounds.size[0], manifest.bounds.size[2], manifest.bounds.size[1]);
                    Assert.That(
                        Vector3.Distance(descriptor.ImportedBounds.size, expectedUnityBoundsSize),
                        Is.LessThan(0.02f),
                        "Imported mesh bounds must preserve meter scale and axis conversion: " + manifest.assetName);

                    if (manifest.collider.type == "box")
                    {
                        BoxCollider box = prefab.GetComponent<BoxCollider>();
                        Assert.That(box, Is.Not.Null, "BoxCollider missing: " + manifest.assetName);
                        Assert.That(box.size.x, Is.GreaterThan(0f));
                        Assert.That(box.size.y, Is.GreaterThan(0f));
                        Assert.That(box.size.z, Is.GreaterThan(0f));
                        Vector3 expectedCenter = new Vector3(
                            manifest.collider.center[0],
                            manifest.collider.center[2],
                            -manifest.collider.center[1]);
                        Vector3 expectedSize = new Vector3(
                            manifest.collider.size[0],
                            manifest.collider.size[2],
                            manifest.collider.size[1]);
                        Assert.That(Vector3.Distance(box.center, expectedCenter), Is.LessThan(0.001f));
                        Assert.That(Vector3.Distance(box.size, expectedSize), Is.LessThan(0.001f));
                    }
                    else if (manifest.collider.type == "mesh")
                    {
                        Transform[] prefabNodes = prefab.GetComponentsInChildren<Transform>(true);
                        var byName = prefabNodes.ToDictionary(
                            transform => transform.name,
                            transform => transform,
                            System.StringComparer.Ordinal);

                        foreach (string colliderNodeName in manifest.collider.parts)
                        {
                            Assert.That(byName.ContainsKey(colliderNodeName), Is.True,
                                "Collider node missing: " + colliderNodeName);
                            MeshCollider meshCollider = byName[colliderNodeName].GetComponent<MeshCollider>();
                            Assert.That(meshCollider, Is.Not.Null,
                                "MeshCollider missing: " + colliderNodeName);
                            Assert.That(meshCollider.sharedMesh, Is.Not.Null,
                                "MeshCollider has no geometry: " + colliderNodeName);
                            Assert.That(meshCollider.convex, Is.False);
                        }
                    }
                    else
                    {
                        Assert.Fail("Unexpected collider type " + manifest.collider.type);
                    }

                    importedCount++;
                    WriteProgress("ASSET COMPLETE " + assetFileName);
                }

                Assert.That(importedCount, Is.EqualTo(fbxPaths.Length));
                WriteProgress("BATCH " + batchIndex + " COMPLETE; imported=" + importedCount);
            }
            finally
            {
                WriteProgress("BATCH " + batchIndex + " CLEANUP START; imported=" + importedCount);
                if (AssetDatabase.IsValidFolder(prefabFolder))
                    AssetDatabase.DeleteAsset(prefabFolder);

                if (!generatedRootExisted && AssetDatabase.IsValidFolder(generatedRoot) &&
                    AssetDatabase.GetSubFolders(generatedRoot).Length == 0 &&
                    AssetDatabase.FindAssets("", new[] { generatedRoot }).Length == 0)
                    AssetDatabase.DeleteAsset(generatedRoot);

                AssetDatabase.Refresh();
                WriteProgress("BATCH " + batchIndex + " END; imported=" + importedCount);
            }
        }

        static void WriteProgress(string message)
        {
            try
            {
                string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                string logDirectory = Path.Combine(projectRoot, "Logs");
                Directory.CreateDirectory(logDirectory);
                string logPath = Path.Combine(logDirectory, "NeonCityImportProgress.log");
                File.AppendAllText(
                    logPath,
                    System.DateTime.UtcNow.ToString("O") + " " + message + System.Environment.NewLine);
                Debug.Log("[NeonCityImport] " + message);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("[NeonCityImport] Could not write progress log: " + exception.Message);
            }
        }
    }
}
