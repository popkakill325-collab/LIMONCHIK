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

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<WorldConfig>();
            buildings = CreateNamedObjects("building", 15);
            houses = CreateNamedObjects("house", 2);
            trees = CreateNamedObjects("tree", 4);
            props = CreateNamedObjects("prop", 12);
            vehicles = CreateNamedObjects("vehicle", 4);

            config.buildingPrefabs = buildings;
            config.housePrefabs = houses;
            config.treePrefabs = trees;
            config.propPrefabs = props;
            config.parkedVehiclePrefabs = vehicles;
            config.storefrontPrefabs = new[] { buildings[3], buildings[4] };
        }

        [TearDown]
        public void TearDown()
        {
            DestroyAll(buildings);
            DestroyAll(houses);
            DestroyAll(trees);
            DestroyAll(props);
            DestroyAll(vehicles);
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
                vehicles[2],
                config.PropPrefabFor(DistrictType.Suburban, (int)PropKind.ParkedCar, 2));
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
