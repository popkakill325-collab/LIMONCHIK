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
        public void GeneratedGlbLibraryImportsIntoMeterBasedPrefabs()
        {
            string absoluteSourceFolder = Path.Combine(
                Application.dataPath, "NeonCity", "Source", "JapanStreet");
            if (!Directory.Exists(absoluteSourceFolder))
                Assert.Ignore("No generated Japanese GLB artifact was injected into this Unity test run.");

            string[] glbPaths = Directory.GetFiles(absoluteSourceFolder, "*.glb")
                .Select(path => SourceFolder + "/" + Path.GetFileName(path))
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .ToArray();

            if (glbPaths.Length == 0)
                Assert.Ignore("Japanese GLB artifact contains no .glb files.");

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            const string generatedRoot = "Assets/NeonCity/Generated";
            bool generatedRootExisted = AssetDatabase.IsValidFolder(generatedRoot);
            string prefabFolder = generatedRoot + "/Validation_" + System.Guid.NewGuid().ToString("N");
            int importedCount = 0;

            try
            {
                foreach (string glbPath in glbPaths)
                {
                    AssetDatabase.ImportAsset(glbPath, ImportAssetOptions.ForceSynchronousImport);

                    string absoluteGlbPath = Path.Combine(
                        absoluteSourceFolder, Path.GetFileName(glbPath));
                    string sidecarPath = Path.ChangeExtension(absoluteGlbPath, ".neoncity.json");
                    Assert.That(File.Exists(sidecarPath), Is.True,
                        "Missing sidecar for " + glbPath);

                    string json = File.ReadAllText(sidecarPath);
                    Assert.That(NeonCityAssetManifest.TryParse(
                        json,
                        out NeonCityAssetManifest manifest,
                        out string parseError), Is.True, parseError);

                    GameObject importedGlb = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
                    Assert.That(importedGlb, Is.Not.Null,
                        "glTFast did not expose a GameObject for " + glbPath);

                    Transform[] importedNodes = importedGlb.GetComponentsInChildren<Transform>(true);
                    var importedNodeNames = new HashSet<string>(
                        importedNodes.Select(transform => transform.name),
                        System.StringComparer.Ordinal);

                    foreach (NeonCityAssetPart part in manifest.parts)
                    {
                        Assert.That(importedNodeNames.Contains(part.nodeName), Is.True,
                            "GLB node is missing: " + part.nodeName + " in " + glbPath);
                    }

                    NeonCityAssetImporter.BuildPrefabForValidation(glbPath, prefabFolder);

                    string prefabPath = prefabFolder + "/" + manifest.assetName + ".prefab";
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    Assert.That(prefab, Is.Not.Null, "Prefab was not saved: " + prefabPath);
                    Assert.That(prefab.transform.localScale, Is.EqualTo(Vector3.one),
                        "Prefab root must remain metric and unscaled: " + manifest.assetName);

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
                }

                Assert.That(importedCount, Is.EqualTo(glbPaths.Length));
                Assert.That(importedCount, Is.GreaterThanOrEqualTo(16),
                    "The production library should contain all current Japanese assets.");
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(prefabFolder))
                    AssetDatabase.DeleteAsset(prefabFolder);

                if (!generatedRootExisted && AssetDatabase.IsValidFolder(generatedRoot) &&
                    AssetDatabase.GetSubFolders(generatedRoot).Length == 0 &&
                    AssetDatabase.FindAssets("", new[] { generatedRoot }).Length == 0)
                    AssetDatabase.DeleteAsset(generatedRoot);

                AssetDatabase.Refresh();
            }
        }
    }
}
