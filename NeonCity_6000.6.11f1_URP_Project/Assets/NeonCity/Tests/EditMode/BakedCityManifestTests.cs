using NeonCity;
using NUnit.Framework;
using UnityEngine;

namespace NeonCity.Tests
{
    public sealed class BakedCityManifestTests
    {
        BakedCityManifest manifest;

        [SetUp]
        public void SetUp()
        {
            manifest = ScriptableObject.CreateInstance<BakedCityManifest>();
            manifest.buildId = "test-build";
            manifest.minChunkX = -1;
            manifest.maxChunkX = 1;
            manifest.minChunkZ = 4;
            manifest.maxChunkZ = 5;
            manifest.chunks = new[]
            {
                Entry(-1, 4, "chunk_-1_4"),
                Entry(0, 4, "chunk_0_4"),
                Entry(1, 4, "chunk_1_4"),
                Entry(-1, 5, "chunk_-1_5"),
                Entry(0, 5, "chunk_0_5"),
                Entry(1, 5, "chunk_1_5")
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (manifest != null)
                Object.DestroyImmediate(manifest);
        }

        [Test]
        public void CompleteRectangularRegionIsValid()
        {
            Assert.That(manifest.TryValidate(out string error), Is.True, error);
        }

        [Test]
        public void MissingChunkInsideBoundsIsRejected()
        {
            manifest.chunks = new[]
            {
                Entry(-1, 4, "chunk_-1_4"),
                Entry(0, 4, "chunk_0_4"),
                Entry(1, 4, "chunk_1_4"),
                Entry(-1, 5, "chunk_-1_5"),
                Entry(1, 5, "chunk_1_5")
            };

            Assert.That(manifest.TryValidate(out string error), Is.False);
            Assert.That(error, Does.Contain("requires 6 chunk entries"));
        }

        [Test]
        public void RegionLargerThanSupportedLimitIsRejected()
        {
            manifest.minChunkX = 0;
            manifest.maxChunkX = 64;
            manifest.minChunkZ = 0;
            manifest.maxChunkZ = 64;
            manifest.chunks = new[] { Entry(0, 0, "chunk_0_0") };

            Assert.That(manifest.TryValidate(out string error), Is.False);
            Assert.That(error, Does.Contain("4096-chunk limit"));
        }

        [Test]
        public void IntegerBoundsCannotOverflowCoverageCalculation()
        {
            manifest.minChunkX = int.MinValue;
            manifest.maxChunkX = int.MaxValue;
            manifest.minChunkZ = int.MinValue;
            manifest.maxChunkZ = int.MaxValue;
            manifest.chunks = new[] { Entry(0, 0, "chunk_0_0") };

            Assert.That(manifest.TryValidate(out string error), Is.False);
            Assert.That(error, Does.Contain("4096-chunk limit"));
        }

        static BakedChunkEntry Entry(int x, int z, string address)
        {
            return new BakedChunkEntry
            {
                coordinate = new Vector2Int(x, z),
                address = address,
                contentHash = "hash_" + address
            };
        }
        [TestCase("expected", "expected", true)]
        [TestCase("expected", "stale", false)]
        [TestCase("", "expected", false)]
        [TestCase(null, "expected", false)]
        public void ChunkViewHashMustExactlyMatchManifestEntry(
            string expectedHash,
            string actualHash,
            bool expectedMatch)
        {
            GameObject chunkObject = new GameObject("Chunk Hash Validation Test");
            try
            {
                ChunkView view = chunkObject.AddComponent<ChunkView>();
                view.contentHash = actualHash;

                System.Reflection.MethodInfo method = typeof(ChunkView).GetMethod(
                    "HasMatchingContentHash",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
                Assert.That(method, Is.Not.Null,
                    "ChunkView must expose the manifest content-hash comparison used by CI cache validation.");

                bool matches = (bool)method.Invoke(view, new object[] { expectedHash });
                Assert.That(matches, Is.EqualTo(expectedMatch));
            }
            finally
            {
                Object.DestroyImmediate(chunkObject);
            }
        }

    }
}
