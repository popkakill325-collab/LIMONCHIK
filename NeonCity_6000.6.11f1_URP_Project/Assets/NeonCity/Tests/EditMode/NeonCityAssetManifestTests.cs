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
            "\"parts\":[{\"sourceName\":\"Walls\",\"nodeName\":\"JP_TestShop__Walls\"}]," +
            "\"collider\":{\"type\":\"box\",\"center\":[2.5,5,4.5],\"size\":[5,10,9]}}";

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
                "\"parts\":[{\"sourceName\":\"Walls\",\"nodeName\":\"JP_TestShop__Walls\"}]",
                "\"parts\":[{\"sourceName\":\"Walls\",\"nodeName\":\"JP_TestShop__Walls\"}," +
                "{\"sourceName\":\"Roof\",\"nodeName\":\"JP_TestShop__Walls\"}]");
            bool parsed = NeonCityAssetManifest.TryParse(json, out _, out string error);

            Assert.That(parsed, Is.False);
            Assert.That(error, Does.Contain("Duplicate part"));
        }
    }
}
