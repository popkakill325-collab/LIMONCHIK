using System.Collections.Generic;
using System.IO;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;

namespace NeonCity.Tests
{
    public sealed class NeonCityImportedModelTests
    {
        const string JapaneseTownRoot = "Assets/NeonCity/Art/Models/JapaneseTown";

        [Test]
        public void EveryJapaneseTownGlbImportsAsARenderableModel()
        {
            Assert.That(Directory.Exists(JapaneseTownRoot), Is.True, "JapaneseTown model catalog folder is missing.");
            string[] paths = Directory.GetFiles(JapaneseTownRoot, "*.glb", SearchOption.AllDirectories);
            Assert.That(paths.Length, Is.GreaterThan(0), "No JapaneseTown GLB source models were found.");
            var failures = new List<string>();
            int renderable = 0;
            foreach (string absolutePath in paths)
            {
                string assetPath = absolutePath.Replace('\\', '/');
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (prefab == null) { failures.Add(assetPath + " — no imported GameObject asset"); continue; }
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) { failures.Add(assetPath + " — imported model has no Renderer"); continue; }
                bool valid = true;
                foreach (Renderer renderer in renderers)
                {
                    if (renderer == null || renderer.sharedMaterials == null || renderer.sharedMaterials.Length == 0) { valid = false; break; }
                    foreach (Material material in renderer.sharedMaterials)
                        if (material == null || material.shader == null) { valid = false; break; }
                    if (!valid) break;
                }
                if (!valid) { failures.Add(assetPath + " — missing material or shader"); continue; }
                renderable++;
            }
            TestContext.WriteLine("JapaneseTown GLB files: " + paths.Length);
            TestContext.WriteLine("Renderable imported models: " + renderable);
            TestContext.WriteLine("Invalid models: " + failures.Count);
            Assert.That(failures, Is.Empty, "JapaneseTown GLB import validation failed:\n" + string.Join("\n", failures));
        }

        [Test]
        public void DefaultWorldConfigReferencesOnlyImportedBuildingModels()
        {
            WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>("Assets/NeonCity/Config/DefaultWorldConfig.asset");
            Assert.That(config, Is.Not.Null, "DefaultWorldConfig.asset is missing.");
            var missing = new List<string>();
            Validate(config.tallBuildingPrefabs, "tall buildings", missing);
            Validate(config.lowBuildingPrefabs, "low buildings", missing);
            Validate(config.housePrefabs, "houses", missing);
            Validate(config.storefrontPrefabs, "storefronts", missing);
            Assert.That(missing, Is.Empty, "WorldConfig contains missing building prefabs:\n" + string.Join("\n", missing));
        }

        static void Validate(GameObject[] prefabs, string label, List<string> missing)
        {
            if (prefabs == null) { missing.Add(label + " pool is null"); return; }
            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject prefab = prefabs[i];
                if (prefab == null) { missing.Add(label + "[" + i + "] is missing"); continue; }
                if (prefab.GetComponentsInChildren<Renderer>(true).Length == 0)
                    missing.Add(label + "[" + i + "] has no renderers: " + prefab.name);
            }
        }
    }
}