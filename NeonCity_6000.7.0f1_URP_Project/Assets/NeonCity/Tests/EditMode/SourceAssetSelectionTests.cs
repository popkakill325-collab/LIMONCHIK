using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace NeonCity.Tests
{
    public sealed class SourceAssetSelectionTests
    {
        WorldConfig config;
        readonly List<GameObject> created = new List<GameObject>();

        GameObject[] downtownTall;
        GameObject[] commercialStorefronts;
        GameObject[] sharedHouses;
        GameObject[] vehicles;
        GameObject[] treeSpecies0;
        GameObject[] treeSpecies3;
        GameObject[] sharedBenchVariants;
        GameObject suburbanLamp;
        GameObject industrialContainer;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<WorldConfig>();

            downtownTall = CreateNamedObjects("downtown_tall", 3);
            GameObject[] sharedTall = CreateNamedObjects("shared_tall", 2);
            GameObject[] sharedLow = CreateNamedObjects("shared_low", 2);
            commercialStorefronts = CreateNamedObjects("commercial_storefront", 3);
            sharedHouses = CreateNamedObjects("house", 3);
            vehicles = CreateNamedObjects("vehicle", 6);
            treeSpecies0 = CreateNamedObjects("tree_broadleaf", 2);
            treeSpecies3 = CreateNamedObjects("tree_hedge", 3);
            sharedBenchVariants = CreateNamedObjects("bench", 2);

            suburbanLamp = CreateNamedObject("suburban_lamp");
            industrialContainer = CreateNamedObject("industrial_container");
            GameObject downtownBench = CreateNamedObject("downtown_bench");
            GameObject sharedLamp = CreateNamedObject("shared_lamp");
            GameObject sharedContainer = CreateNamedObject("shared_container");
            GameObject[] planters = CreateNamedObjects("planter", 1);

            config.tallBuildingPrefabs = sharedTall;
            config.lowBuildingPrefabs = sharedLow;
            config.housePrefabs = sharedHouses;
            config.storefrontPrefabs = commercialStorefronts;
            config.parkedVehiclePrefabs = vehicles;
            config.treeVariants = new[]
            {
                new TreePrefabVariants { species = 0, prefabs = treeSpecies0 },
                new TreePrefabVariants { species = 3, prefabs = treeSpecies3 }
            };
            config.propVariants = new[]
            {
                new PropPrefabVariants { kind = PropKind.Lamp, prefabs = new[] { sharedLamp } },
                new PropPrefabVariants { kind = PropKind.Bench, prefabs = sharedBenchVariants },
                new PropPrefabVariants { kind = PropKind.Container, prefabs = new[] { sharedContainer } },
                new PropPrefabVariants { kind = PropKind.Planter, prefabs = planters }
            };
            config.districtAssetSets = new[]
            {
                new DistrictAssetSet
                {
                    district = DistrictType.Downtown,
                    tallBuildingPrefabs = downtownTall,
                    storefrontPrefabs = commercialStorefronts,
                    propVariants = new[]
                    {
                        new PropPrefabVariants { kind = PropKind.Bench, prefabs = new[] { downtownBench } }
                    }
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Suburban,
                    housePrefabs = sharedHouses,
                    propVariants = new[]
                    {
                        new PropPrefabVariants { kind = PropKind.Lamp, prefabs = new[] { suburbanLamp } }
                    }
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Industrial,
                    propVariants = new[]
                    {
                        new PropPrefabVariants { kind = PropKind.Container, prefabs = new[] { industrialContainer } }
                    }
                }
            };
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < created.Count; i++)
                if (created[i] != null)
                    Object.DestroyImmediate(created[i]);
            created.Clear();

            if (config != null)
                Object.DestroyImmediate(config);
        }

        [Test]
        public void BuildingModelsUseDistrictPoolsAndDeterministicVariantIndices()
        {
            Assert.AreSame(
                downtownTall[2],
                config.BuildingPrefabFor(DistrictType.Downtown, true, false, false, 2));

            Assert.AreSame(
                commercialStorefronts[1],
                config.BuildingPrefabFor(DistrictType.Commercial, false, false, true, 1));

            Assert.AreSame(
                sharedHouses[2],
                config.BuildingPrefabFor(DistrictType.Suburban, false, true, false, 2));

            // Empty district pools fall back to the shared pools.
            Assert.AreSame(
                config.tallBuildingPrefabs[1],
                config.BuildingPrefabFor(DistrictType.GreenBelt, true, false, false, 1));
        }

        [Test]
        public void TreeSpeciesAndVariantIndicesSelectTheirOwnPools()
        {
            Assert.AreSame(treeSpecies0[1], config.TreePrefabFor(DistrictType.GreenBelt, 0, 1));
            Assert.AreSame(treeSpecies3[2], config.TreePrefabFor(DistrictType.Suburban, 3, 2));
            Assert.IsNull(config.TreePrefabFor(DistrictType.Downtown, 2, 0));
        }

        [Test]
        public void PropKindsSelectVariantPoolsWithoutHardCodedArraySlots()
        {
            Assert.AreSame(
                sharedBenchVariants[1],
                config.PropPrefabFor(DistrictType.Commercial, (int)PropKind.Bench, 1));

            Assert.AreSame(
                vehicles[5],
                config.PropPrefabFor(DistrictType.Suburban, (int)PropKind.ParkedCar, 5));

            Assert.AreSame(
                config.propVariants[3].prefabs[0],
                config.PropPrefabFor(DistrictType.GreenBelt, (int)PropKind.Planter, 0));
        }

        [Test]
        public void DistrictPropOverridesTakePrecedenceAndUseSharedFallbacks()
        {
            Assert.AreSame(
                suburbanLamp,
                config.PropPrefabFor(DistrictType.Suburban, (int)PropKind.Lamp, 0));

            Assert.AreSame(
                sharedBenchVariants[0],
                config.PropPrefabFor(DistrictType.Suburban, (int)PropKind.Bench, 0));

            Assert.AreSame(
                industrialContainer,
                config.PropPrefabFor(DistrictType.Industrial, (int)PropKind.Container, 0));

            Assert.AreSame(
                config.propVariants[3].prefabs[0],
                config.PropPrefabFor(DistrictType.Industrial, (int)PropKind.Planter, 0));
        }

        [Test]
        public void MissingImportedBuildingModelsDoNotSelectAProceduralFallback()
        {
            config.tallBuildingPrefabs = null;
            config.districtAssetSets = new[]
            {
                new DistrictAssetSet { district = DistrictType.Downtown }
            };

            Assert.IsNull(config.BuildingPrefabFor(
                DistrictType.Downtown, true, false, false, 0));
        }

        GameObject[] CreateNamedObjects(string prefix, int count)
        {
            var result = new GameObject[count];
            for (int i = 0; i < count; i++)
                result[i] = CreateNamedObject(prefix + "_" + i);
            return result;
        }

        GameObject CreateNamedObject(string objectName)
        {
            var item = new GameObject(objectName);
            created.Add(item);
            return item;
        }
    }
}