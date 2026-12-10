using NUnit.Framework;
using UnityEngine;

namespace NeonCity.Tests
{
    public sealed class SourceAssetSelectionTests
    {
        WorldConfig config;
        GameObject[] buildings;
        GameObject[] houses;
        GameObject[] trees;
        GameObject[] props;
        GameObject[] vehicles;
        GameObject[] suburbanProps;
        GameObject industrialDumpster;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<WorldConfig>();
            buildings = CreateNamedObjects("building", 15);
            houses = CreateNamedObjects("house", 2);
            trees = CreateNamedObjects("tree", 4);
            props = CreateNamedObjects("prop", 12);
            vehicles = CreateNamedObjects("vehicle", 5);
            suburbanProps = new GameObject[12];
            suburbanProps[(int)PropKind.Lamp] = new GameObject("suburban_lamp");
            suburbanProps[(int)PropKind.Bin] = new GameObject("suburban_bin");
            industrialDumpster = new GameObject("industrial_dumpster");

            config.buildingPrefabs = buildings;
            config.housePrefabs = houses;
            config.treePrefabs = trees;
            config.propPrefabs = props;
            config.parkedVehiclePrefabs = vehicles;
            config.storefrontPrefabs = new[] { buildings[3], buildings[4] };
            config.districtAssetSets = new[]
            {
                new DistrictAssetSet
                {
                    district = DistrictType.Suburban,
                    propPrefabs = suburbanProps
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Industrial,
                    propPrefabs = new GameObject[(int)PropKind.TrafficLight + 1]
                    {
                        null, null, null, null, null, null, null, null,
                        industrialDumpster, null, null, null
                    }
                }
            };
        }

        [TearDown]
        public void TearDown()
        {
            DestroyAll(buildings);
            DestroyAll(houses);
            DestroyAll(trees);
            DestroyAll(props);
            DestroyAll(vehicles);
            DestroyAll(suburbanProps);
            if (industrialDumpster != null) Object.DestroyImmediate(industrialDumpster);
            if (config != null)
                Object.DestroyImmediate(config);
        }

        [Test]
        public void BuildingModelsFollowDistrictAndHeightSelection()
        {
            Assert.AreSame(
                buildings[6],
                config.BuildingPrefabFor(DistrictType.Downtown, true, false, false, 0));
            Assert.AreSame(
                buildings[7],
                config.BuildingPrefabFor(DistrictType.Downtown, true, false, false, 1));
            Assert.AreSame(
                buildings[13],
                config.BuildingPrefabFor(DistrictType.Industrial, false, false, false, 0));
            Assert.AreSame(
                buildings[8],
                config.BuildingPrefabFor(DistrictType.GreenBelt, false, false, false, 3));
        }

        [Test]
        public void StorefrontAndHouseModelsUseTheirOwnAssetSets()
        {
            Assert.AreSame(
                buildings[4],
                config.BuildingPrefabFor(DistrictType.Commercial, false, false, true, 1));
            Assert.AreSame(
                houses[1],
                config.BuildingPrefabFor(DistrictType.Suburban, false, true, false, 1));
        }

        [Test]
        public void TreeSpeciesSelectionWrapsAcrossTheImportedSet()
        {
            Assert.AreSame(trees[3], config.TreePrefabFor(DistrictType.GreenBelt, 3));
            Assert.AreSame(trees[0], config.TreePrefabFor(DistrictType.GreenBelt, 4));
        }

        [Test]
        public void StreetPropIndicesMatchPropKindContract()
        {
            Assert.AreSame(
                props[(int)PropKind.Bench],
                config.PropPrefabFor(DistrictType.Downtown, (int)PropKind.Bench));
            Assert.AreSame(
                vehicles[4],
                config.PropPrefabFor(DistrictType.Suburban, (int)PropKind.ParkedCar, 4));
        }

        [Test]
        public void DistrictPropOverridesTakePrecedenceAndFallBackToSharedAssets()
        {
            Assert.AreSame(
                suburbanProps[(int)PropKind.Lamp],
                config.PropPrefabFor(DistrictType.Suburban, (int)PropKind.Lamp));
            Assert.AreSame(
                props[(int)PropKind.Bench],
                config.PropPrefabFor(DistrictType.Suburban, (int)PropKind.Bench));
            Assert.AreSame(
                industrialDumpster,
                config.PropPrefabFor(DistrictType.Industrial, (int)PropKind.Container));
        }

        [Test]
        public void MissingImportedBuildingModelsDoNotSelectAProceduralFallback()
        {
            config.buildingPrefabs = null;
            Assert.IsNull(config.BuildingPrefabFor(
                DistrictType.Downtown, true, false, false, 0));
        }

        static GameObject[] CreateNamedObjects(string prefix, int count)
        {
            var result = new GameObject[count];
            for (int i = 0; i < count; i++)
                result[i] = new GameObject(prefix + "_" + i);
            return result;
        }

        static void DestroyAll(GameObject[] objects)
        {
            if (objects == null)
                return;

            for (int i = 0; i < objects.Length; i++)
                if (objects[i] != null)
                    Object.DestroyImmediate(objects[i]);
        }
    }
}
