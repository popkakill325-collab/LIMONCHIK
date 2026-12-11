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

        [TestCase(-1, 1, -1, 1, 9)]
        [TestCase(-2, 2, -2, 2, 25)]
        [TestCase(-7, 7, -7, 7, 225)]
        public void WorldConfigAcceptsConfiguredBakeRegions(
            int minX, int maxX, int minZ, int maxZ, int expectedCount)
        {
            WorldConfig config = ScriptableObject.CreateInstance<WorldConfig>();
            try
            {
                config.minChunkX = minX;
                config.maxChunkX = maxX;
                config.minChunkZ = minZ;
                config.maxChunkZ = maxZ;

                Assert.That(config.TryGetBakeChunkCount(out int count, out string error), Is.True, error);
                Assert.That(count, Is.EqualTo(expectedCount));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void WorldConfigRejectsInvertedBounds()
        {
            WorldConfig config = ScriptableObject.CreateInstance<WorldConfig>();
            try
            {
                config.minChunkX = 2;
                config.maxChunkX = 1;
                Assert.That(config.TryGetBakeChunkCount(out _, out string error), Is.False);
                Assert.That(error, Does.Contain("inverted"));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void WorldConfigRejectsCoordinatesOutsideSupportedRange()
        {
            WorldConfig config = ScriptableObject.CreateInstance<WorldConfig>();
            try
            {
                config.minChunkX = -4097;
                config.maxChunkX = -4097;
                Assert.That(config.TryGetBakeChunkCount(out _, out string error), Is.False);
                Assert.That(error, Does.Contain("-4096..4096"));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void WorldConfigRejectsRegionAboveChunkLimit()
        {
            WorldConfig config = ScriptableObject.CreateInstance<WorldConfig>();
            try
            {
                config.minChunkX = 0;
                config.maxChunkX = 64;
                config.minChunkZ = 0;
                config.maxChunkZ = 64;

                Assert.That(config.TryGetBakeChunkCount(out _, out string error), Is.False);
                Assert.That(error, Does.Contain("4096-chunk limit"));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void GroundFastPathsPreserveTheOriginalHeightFormula()
        {
            int previousSeed = NoiseUtil.Seed;
            float[] coordinates = { -145f, -96f, -48f, -10f, -8f, -6f, -2f, 0f, 2f, 6f, 8f, 10f, 48f, 96f, 145f };
            int[] seeds = { 0, 12345, 314159 };

            try
            {
                foreach (int seed in seeds)
                {
                    NoiseUtil.Seed = seed;
                    foreach (float x in coordinates)
                    {
                        foreach (float z in coordinates)
                        {
                            float road = WorldMath.RoadF(x, z);
                            float baseHeight = WorldMath.HgtB(x, z);
                            float originalIntermediate = baseHeight + (1f - road) * WorldMath.BumpF(x, z);
                            float expected = originalIntermediate +
                                (Mathf.Max(originalIntermediate, WorldMath.DK) - originalIntermediate) * road;

                            Assert.That(WorldMath.Ground(x, z), Is.EqualTo(expected).Within(0.000001f),
                                "Ground changed at (" + x + ", " + z + ") with seed " + seed + ".");
                        }
                    }
                }
            }
            finally
            {
                NoiseUtil.Seed = previousSeed;
            }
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

        [Test]
        public void ManifestMustMatchWorldConfigBoundsAndSeed()
        {
            WorldConfig config = ScriptableObject.CreateInstance<WorldConfig>();
            try
            {
                config.seed = manifest.seed;
                config.minChunkX = manifest.minChunkX;
                config.maxChunkX = manifest.maxChunkX;
                config.minChunkZ = manifest.minChunkZ;
                config.maxChunkZ = manifest.maxChunkZ;

                Assert.That(manifest.MatchesConfig(config, out string error), Is.True, error);

                config.minChunkX--;
                Assert.That(manifest.MatchesConfig(config, out error), Is.False);
                Assert.That(error, Does.Contain("bounds"));
                config.minChunkX = manifest.minChunkX;

                config.maxChunkX++;
                Assert.That(manifest.MatchesConfig(config, out error), Is.False);
                Assert.That(error, Does.Contain("bounds"));
                config.maxChunkX = manifest.maxChunkX;

                config.minChunkZ--;
                Assert.That(manifest.MatchesConfig(config, out error), Is.False);
                Assert.That(error, Does.Contain("bounds"));
                config.minChunkZ = manifest.minChunkZ;

                config.maxChunkZ++;
                Assert.That(manifest.MatchesConfig(config, out error), Is.False);
                Assert.That(error, Does.Contain("bounds"));
                config.maxChunkZ = manifest.maxChunkZ;

                config.seed++;
                Assert.That(manifest.MatchesConfig(config, out error), Is.False);
                Assert.That(error, Does.Contain("seed"));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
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
        [TestCase("expected", null, false)]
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

                Assert.That(
                    view.HasMatchingContentHash(expectedHash),
                    Is.EqualTo(expectedMatch),
                    "Cached ChunkView content hashes must exactly match their manifest entry.");
            }
            finally
            {
                Object.DestroyImmediate(chunkObject);
            }
        }

    }
}
