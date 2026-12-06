using NeonCity;
using NUnit.Framework;
using UnityEngine;

namespace NeonCity.Tests
{
    public sealed class WorldGenerationTests
    {
        [Test]
        public void RngNeverRoundsUpperBoundaryToOne()
        {
            // This seed produces a 32-bit sample of 4294967275. Converting
            // sample / 2^32 directly to float rounds it up to exactly 1.0.
            Rng rng = new Rng(52078625);

            float sample = rng.Next();
            Assert.That(sample, Is.GreaterThanOrEqualTo(0f));
            Assert.That(sample, Is.LessThan(1f));
        }

        [Test]
        public void ChunkViewAcceptsFourRoadsThatMeetChunkBoundaries()
        {
            GameObject gameObject = new GameObject("ChunkView Validation Test");
            try
            {
                ChunkView view = gameObject.AddComponent<ChunkView>();
                view.cx = 2;
                view.cz = -1;
                view.roadSegments = CreateRoads(2, -1);
                view.shopPoints = System.Array.Empty<Vector3>();

                Assert.That(view.TryValidate(2, -1, out string error), Is.True, error);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ChunkViewRejectsRoadSegmentsThatStopBeforeChunkBoundary()
        {
            GameObject gameObject = new GameObject("ChunkView Invalid Road Test");
            try
            {
                ChunkView view = gameObject.AddComponent<ChunkView>();
                view.cx = 0;
                view.cz = 0;
                view.roadSegments = CreateRoads(0, 0);
                view.roadSegments[0].to -= 1f;
                view.shopPoints = System.Array.Empty<Vector3>();

                Assert.That(view.TryValidate(0, 0, out string error), Is.False);
                Assert.That(error, Does.Contain("chunk boundaries"));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        static RoadLine[] CreateRoads(int cx, int cz)
        {
            float minX = cx * WorldMath.CH;
            float maxX = (cx + 1) * WorldMath.CH;
            float minZ = cz * WorldMath.CH;
            float maxZ = (cz + 1) * WorldMath.CH;
            return new[]
            {
                new RoadLine { alongZ = true, pos = minX, halfW = 8f, from = minZ, to = maxZ },
                new RoadLine { alongZ = true, pos = minX + 48f, halfW = 4.4f, from = minZ, to = maxZ },
                new RoadLine { alongZ = false, pos = minZ, halfW = 8f, from = minX, to = maxX },
                new RoadLine { alongZ = false, pos = minZ + 48f, halfW = 4.4f, from = minX, to = maxX }
            };
        }

        [Test]
        public void NoiseHashNeverRoundsUpperBoundaryToOne()
        {
            int previousSeed = NoiseUtil.Seed;
            try
            {
                NoiseUtil.Seed = 52078625;
                Assert.That(NoiseUtil.H2(6519290, 77), Is.LessThan(1f));
            }
            finally
            {
                NoiseUtil.Seed = previousSeed;
            }
        }
    }
}
