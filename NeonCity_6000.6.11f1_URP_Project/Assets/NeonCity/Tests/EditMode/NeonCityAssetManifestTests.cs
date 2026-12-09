using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using NeonCity;
using NUnit.Framework;
using UnityEngine;

namespace NeonCity.Tests
{
    public sealed class NeonCityAssetManifestTests
    {
        const string ValidBoxManifest =
            "{\"schemaVersion\":1," +
            "\"assetName\":\"JP_TestShop\"," +
            "\"assetType\":\"building.shop_house\"," +
            "\"units\":\"meters\"," +
            "\"unityUnitsPerMeter\":1," +
            "\"frontAxis\":\"-Y\"," +
            "\"pivot\":{\"type\":\"front_left_lot_corner\",\"localPosition\":[0,0,0]}," +
            "\"bounds\":{\"min\":[-0.1,-0.2,0],\"max\":[5.1,10.2,9],\"size\":[5.2,10.4,9]}," +
            "\"lotSizeMeters\":[5,10]," +
            "\"parts\":[{\"sourceName\":\"Walls\",\"nodeName\":\"JP_TestShop__Walls\",\"materials\":[\"NC_test\"]}],\"materials\":[{\"name\":\"NC_test\",\"baseColor\":[0.5,0.5,0.5],\"roughness\":0.8,\"metallic\":0,\"emission\":0}]," +
            "\"collider\":{\"type\":\"box\",\"center\":[2.5,5,4.5],\"size\":[5,10,9]}}";

        const string ValidModuleJson =
            @"{""family"":""jp_shop_house_5x10"",""role"":""upper_floor.residential"",""variant"":""front_balcony"",""footprintMeters"":[5,10],""gridMeters"":1,""moduleHeightMeters"":2.82,""frontAxis"":""-Y"",""pivotType"":""lot_front_left_ground"",""snapPoints"":[{""name"":""stack_bottom"",""positionMeters"":[0,0,0],""normal"":[0,0,-1],""accepts"":[""ground_floor.shop""]},{""name"":""stack_top"",""positionMeters"":[0,0,2.82],""normal"":[0,0,1],""accepts"":[""roof.flat_urban""]}],""compatibleWith"":[""upper_floor.residential"",""roof.flat_urban""],""materialSet"":[""NC_JP_wood"",""NC_JP_glass""]}";

        static string BuildValidModuleManifest(string moduleJson)
        {
            string json = ValidBoxManifest
                .Replace(@"""assetType"":""building.shop_house""",
                         @"""assetType"":""building.module.upper_floor.residential""")
                .Replace(@"""type"":""front_left_lot_corner""",
                         @"""type"":""lot_front_left_ground""")
                .Replace(@"""max"":[5.1,10.2,9]", @"""max"":[5.1,10.2,2.82]")
                .Replace(@"""size"":[5.2,10.4,9]", @"""size"":[5.2,10.4,2.82]");

            return json.Replace(
                @"""collider"":{""type"":""box"",""center"":[2.5,5,4.5],""size"":[5,10,9]}}",
                @"""module"":" + moduleJson + @",""collider"":{""type"":""box"",""center"":[2.5,5,1.41],""size"":[5,10,2.82]}}");
        }
        [Test]
        public void BlenderPositionAndSizeConvertToUnityYUpWithoutScale()
        {
            Vector3 position = NeonCityAssetCoordinates.BlenderPositionToUnity(
                new Vector3(2.5f, 5f, 4.5f));
            Vector3 size = NeonCityAssetCoordinates.BlenderSizeToUnity(
                new Vector3(5f, 10f, 9f));
            Vector3 front = NeonCityAssetCoordinates.BlenderPositionToUnity(
                new Vector3(0f, -1f, 0f));

            Assert.That(position, Is.EqualTo(new Vector3(2.5f, 4.5f, -5f)));
            Assert.That(size, Is.EqualTo(new Vector3(5f, 9f, 10f)));
            Assert.That(front, Is.EqualTo(Vector3.forward));
        }

        [Test]
        public void ValidMeterBasedBoxManifestParses()
        {
            bool parsed = NeonCityAssetManifest.TryParse(
                ValidBoxManifest,
                out NeonCityAssetManifest manifest,
                out string error);

            Assert.That(parsed, Is.True, error);
            Assert.That(manifest.assetName, Is.EqualTo("JP_TestShop"));
            Assert.That(manifest.collider.type, Is.EqualTo("box"));
            Assert.That(manifest.bounds.size[0], Is.EqualTo(5.2f).Within(0.0001f));
        }

        [Test]
        public void ModuleConnectionContractIsDeserializedAndValidated()
        {
            string json = BuildValidModuleManifest(ValidModuleJson);

            bool parsed = NeonCityAssetManifest.TryParse(
                json, out NeonCityAssetManifest manifest, out string error);

            Assert.That(parsed, Is.True, error);
            Assert.That(manifest.module.family, Is.EqualTo("jp_shop_house_5x10"));
            Assert.That(manifest.module.role, Is.EqualTo("upper_floor.residential"));
            Assert.That(manifest.module.snapPoints, Has.Length.EqualTo(2));
            Assert.That(manifest.module.snapPoints[1].positionMeters[2], Is.EqualTo(2.82f).Within(0.0001f));
            Assert.That(manifest.module.compatibleWith, Does.Contain("roof.flat_urban"));
            Assert.That(manifest.module.materialSet, Does.Contain("NC_JP_glass"));
        }

        [Test]
        public void InvalidModuleSnapNormalIsRejected()
        {
            string module = ValidModuleJson.Replace(@"""normal"":[0,0,1]", @"""normal"":[0,0,2]");
            string json = BuildValidModuleManifest(module);

            bool parsed = NeonCityAssetManifest.TryParse(json, out _, out string error);

            Assert.That(parsed, Is.False);
            Assert.That(error, Does.Contain("normalized"));
        }

        [Test]
        public void LegacyScaledManifestIsRejected()
        {
            string json = ValidBoxManifest.Replace("\"unityUnitsPerMeter\":1",
                                                    "\"unityUnitsPerMeter\":0.2");
            bool parsed = NeonCityAssetManifest.TryParse(json, out _, out string error);

            Assert.That(parsed, Is.False);
            Assert.That(error, Does.Contain("unityUnitsPerMeter"));
        }

        [Test]
        public void InconsistentBoundsAreRejected()
        {
            string json = ValidBoxManifest.Replace("\"size\":[5.2,10.4,9]",
                                                    "\"size\":[5.2,10.4,8]");
            bool parsed = NeonCityAssetManifest.TryParse(json, out _, out string error);

            Assert.That(parsed, Is.False);
            Assert.That(error, Does.Contain("bounds.size"));
        }

        [Test]
        public void MeshColliderMustReferenceAnExistingRenderableNode()
        {
            string json = ValidBoxManifest
                .Replace("\"type\":\"box\",\"center\":[2.5,5,4.5],\"size\":[5,10,9]",
                         "\"type\":\"mesh\",\"parts\":[\"JP_TestShop__Missing\"]");
            bool parsed = NeonCityAssetManifest.TryParse(json, out _, out string error);

            Assert.That(parsed, Is.False);
            Assert.That(error, Does.Contain("unknown part"));
        }

        [Test]
        public void ValidMeshColliderManifestParses()
        {
            string json = ValidBoxManifest
                .Replace("\"type\":\"box\",\"center\":[2.5,5,4.5],\"size\":[5,10,9]",
                         "\"type\":\"mesh\",\"parts\":[\"JP_TestShop__Walls\"]");
            bool parsed = NeonCityAssetManifest.TryParse(json, out NeonCityAssetManifest manifest, out string error);

            Assert.That(parsed, Is.True, error);
            Assert.That(manifest.collider.type, Is.EqualTo("mesh"));
            Assert.That(manifest.collider.parts, Is.EquivalentTo(new[] { "JP_TestShop__Walls" }));
        }

        [Test]
        public void DuplicateNodeNamesAreRejected()
        {
            string json = ValidBoxManifest.Replace(
                "\"parts\":[{\"sourceName\":\"Walls\",\"nodeName\":\"JP_TestShop__Walls\",\"materials\":[\"NC_test\"]}]",
                "\"parts\":[{\"sourceName\":\"Walls\",\"nodeName\":\"JP_TestShop__Walls\",\"materials\":[\"NC_test\"]}," +
                "{\"sourceName\":\"Roof\",\"nodeName\":\"JP_TestShop__Walls\",\"materials\":[\"NC_test\"]}]");
            bool parsed = NeonCityAssetManifest.TryParse(json, out _, out string error);

            Assert.That(parsed, Is.False);
            Assert.That(error, Does.Contain("Duplicate part"));
        }

        [Test]
        public void VehicleDashboardDefaultTmpFontIsInstalled()
        {
            const string liberationSansGuid = "8f586378b4e144a9851e7b34d9b748ee";
            string assetPath = AssetDatabase.GUIDToAssetPath(liberationSansGuid);

            Assert.That(assetPath, Is.Not.Null.And.Not.Empty,
                "Import TMP Essential Resources before using vehicle prefabs with serialized TMP font references.");
            Assert.That(AssetDatabase.LoadMainAssetAtPath(assetPath), Is.Not.Null,
                "The LiberationSans SDF GUID must resolve to a real imported font asset.");
        }

        [Test]
        public void PlayerVehiclePrefabHasNoMissingMonoBehaviours()
        {
            const string prefabPath =
                "Assets/Ezereal Assets/Ezereal Car Controller/Prefabs/Electric Truck - Ready To Drive.prefab";

            GameObject prefab = PrefabUtility.LoadPrefabContents(prefabPath);
            Assert.That(prefab, Is.Not.Null, "The player vehicle prefab must be loadable.");

            try
            {
                MonoBehaviour[] behaviours = prefab.GetComponentsInChildren<MonoBehaviour>(true);
                int missingCount = 0;
                foreach (MonoBehaviour behaviour in behaviours)
                {
                    if (behaviour == null)
                        missingCount++;
                }

                Assert.That(missingCount, Is.Zero,
                    "The player vehicle prefab contains missing MonoBehaviour scripts. Check package references and script GUIDs.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefab);
            }
        }
        [Test]
        public void SharedDependencyCollectionOnlyPromotesExternalAssetsUsedByMultipleChunks()
        {
            const string root = "Assets/__NeonCitySharedDependencyTest";
            AssetDatabase.DeleteAsset(root);

            try
            {
                string contentRoot = root + "/Content";
                string chunkA = contentRoot + "/Chunk_0_0_hashA";
                string chunkB = contentRoot + "/Chunk_1_0_hashB";
                EnsureTestFolder(root + "/Shared");
                EnsureTestFolder(root + "/Unique");
                EnsureTestFolder(chunkA + "/Meshes");
                EnsureTestFolder(chunkA + "/Materials");
                EnsureTestFolder(chunkB + "/Meshes");
                EnsureTestFolder(chunkB + "/Materials");

                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Assert.That(shader, Is.Not.Null, "A render pipeline shader is required to create dependency test materials.");

                Material sharedMaterial = CreateTestMaterial(shader, root + "/Shared/Common.mat");
                Material uniqueMaterial = CreateTestMaterial(shader, root + "/Unique/OnlyChunkA.mat");
                Material localMaterialA = CreateTestMaterial(shader, chunkA + "/Materials/GeneratedA.mat");
                Material localMaterialB = CreateTestMaterial(shader, chunkB + "/Materials/GeneratedB.mat");
                Mesh localMeshA = CreateTestMesh(chunkA + "/Meshes/GeneratedA.asset");
                Mesh localMeshB = CreateTestMesh(chunkB + "/Meshes/GeneratedB.asset");

                string prefabAPath = chunkA + "/Chunk.prefab";
                string prefabBPath = chunkB + "/Chunk.prefab";
                CreateDependencyTestPrefab("Chunk A", prefabAPath, localMeshA, sharedMaterial, localMaterialA, uniqueMaterial);
                CreateDependencyTestPrefab("Chunk B", prefabBPath, localMeshB, sharedMaterial, localMaterialB, null);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Type bakeWindowType = null;
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    bakeWindowType = assembly.GetType("NeonCity.Editor.NeonCityCityBakeWindow", false);
                    if (bakeWindowType != null)
                        break;
                }

                Assert.That(bakeWindowType, Is.Not.Null,
                    "The Neon City bake editor assembly must be loaded for dependency classification tests.");
                MethodInfo collectMethod = bakeWindowType.GetMethod(
                    "CollectSharedDependencyGuids",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(collectMethod, Is.Not.Null,
                    "The bake pipeline must expose its shared-dependency collector to this regression test.");

                var prefabPaths = new List<string> { prefabAPath, prefabBPath };
                var collected = collectMethod.Invoke(null, new object[] { prefabPaths, contentRoot }) as HashSet<string>;
                Assert.That(collected, Is.Not.Null, "Dependency collection must return a GUID set.");

                string sharedGuid = AssetDatabase.AssetPathToGUID(root + "/Shared/Common.mat");
                string uniqueGuid = AssetDatabase.AssetPathToGUID(root + "/Unique/OnlyChunkA.mat");
                string localMeshGuidA = AssetDatabase.AssetPathToGUID(chunkA + "/Meshes/GeneratedA.asset");
                string localMaterialGuidA = AssetDatabase.AssetPathToGUID(chunkA + "/Materials/GeneratedA.mat");

                Assert.That(collected, Does.Contain(sharedGuid),
                    "An external material referenced by multiple chunk prefabs must be shared.");
                Assert.That(collected, Does.Not.Contain(uniqueGuid),
                    "An external dependency used by only one chunk must stay with that chunk.");
                Assert.That(collected, Does.Not.Contain(localMeshGuidA),
                    "Generated mesh assets under Content/Chunk_* must not enter the shared group.");
                Assert.That(collected, Does.Not.Contain(localMaterialGuidA),
                    "Generated material assets under Content/Chunk_* must not enter the shared group.");
                Assert.That(collected, Has.Count.EqualTo(1),
                    "Only the one external dependency used by both test chunks should be promoted.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(root);
                AssetDatabase.Refresh();
            }
        }

        static void EnsureTestFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
                return;

            int separator = folderPath.LastIndexOf('/');
            string parent = folderPath.Substring(0, separator);
            string name = folderPath.Substring(separator + 1);
            EnsureTestFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        static Material CreateTestMaterial(Shader shader, string path)
        {
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Mesh CreateTestMesh(string path)
        {
            var mesh = new Mesh
            {
                name = "GeneratedDependencyTestMesh",
                vertices = new[] { Vector3.zero, Vector3.right, Vector3.up },
                triangles = new[] { 0, 1, 2 }
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void CreateDependencyTestPrefab(
            string objectName,
            string prefabPath,
            Mesh localMesh,
            Material sharedMaterial,
            Material localMaterial,
            Material oneOffExternalMaterial)
        {
            GameObject root = new GameObject(objectName);
            try
            {
                root.AddComponent<MeshFilter>().sharedMesh = localMesh;
                root.AddComponent<MeshRenderer>().sharedMaterial = sharedMaterial;

                var generatedNode = new GameObject("Generated Local Material");
                generatedNode.transform.SetParent(root.transform, false);
                generatedNode.AddComponent<MeshFilter>().sharedMesh = localMesh;
                generatedNode.AddComponent<MeshRenderer>().sharedMaterial = localMaterial;

                if (oneOffExternalMaterial != null)
                {
                    var oneOffNode = new GameObject("Single Chunk External Material");
                    oneOffNode.transform.SetParent(root.transform, false);
                    oneOffNode.AddComponent<MeshFilter>().sharedMesh = localMesh;
                    oneOffNode.AddComponent<MeshRenderer>().sharedMaterial = oneOffExternalMaterial;
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

    }
}
