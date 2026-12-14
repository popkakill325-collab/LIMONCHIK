using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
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
                ConfigureValidChunkView(view, 2, -1);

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
                ConfigureValidChunkView(view, 0, 0);
                view.roadSegments[0].to -= 1f;

                Assert.That(view.TryValidate(0, 0, out string error), Is.False);
                Assert.That(error, Does.Contain("chunk boundaries"));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ChunkDataShopIdIsStableWithinAWorldAndChangesWithWorldSeed()
        {
            Vector3 entrance = new Vector3(12.25f, 0f, -30.5f);
            ChunkData first = new ChunkData(2, -1, 12345);
            ChunkData repeated = new ChunkData(2, -1, 12345);
            ChunkData otherWorld = new ChunkData(2, -1, 54321);

            first.AddShopPoint(entrance, 3, DistrictType.Downtown, Vector3.forward * 4f);
            repeated.AddShopPoint(entrance, 3, DistrictType.Downtown, Vector3.forward);
            otherWorld.AddShopPoint(entrance, 3, DistrictType.Downtown, Vector3.forward);

            Assert.That(first.shops.Count, Is.EqualTo(1));
            Assert.That(first.shops[0].shopId, Is.EqualTo(repeated.shops[0].shopId));
            Assert.That(first.shops[0].shopId, Is.Not.EqualTo(otherWorld.shops[0].shopId));
            Assert.That(first.shops[0].approachDirection.sqrMagnitude, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void ChunkViewRejectsDuplicateShopIds()
        {
            GameObject gameObject = new GameObject("ChunkView Duplicate Shop Test");
            try
            {
                ChunkView view = gameObject.AddComponent<ChunkView>();
                ConfigureValidChunkView(view, 0, 0);
                ShopPointData shop = ValidShop("duplicate-shop", 20f, 20f);
                view.shops = new[] { shop, shop };

                Assert.That(view.TryValidate(0, 0, out string error), Is.False);
                Assert.That(error, Does.Contain("duplicate/missing ID"));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ChunkViewRejectsInvalidShopApproachDirection()
        {
            GameObject gameObject = new GameObject("ChunkView Invalid Shop Direction Test");
            try
            {
                ChunkView view = gameObject.AddComponent<ChunkView>();
                ConfigureValidChunkView(view, 0, 0);
                ShopPointData shop = ValidShop("invalid-direction", 20f, 20f);
                shop.approachDirection = Vector3.zero;
                view.shops = new[] { shop };

                Assert.That(view.TryValidate(0, 0, out string error), Is.False);
                Assert.That(error, Does.Contain("approach direction"));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void NearestShopTieResolutionCannotDriftTowardFartherCandidates()
        {
            GameObject streamerObject = new GameObject("Nearest Shop Test Streamer");
            GameObject chunkObject = new GameObject("Nearest Shop Test Chunk");
            try
            {
                streamerObject.SetActive(false);
                ChunkStreamer streamer = streamerObject.AddComponent<ChunkStreamer>();

                FieldInfo initializedField = typeof(ChunkStreamer).GetField(
                    "initialized", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo chunksField = typeof(ChunkStreamer).GetField(
                    "chunks", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(initializedField, Is.Not.Null);
                Assert.That(chunksField, Is.Not.Null);
                initializedField.SetValue(streamer, true);

                var chunks = (Dictionary<Vector2Int, ChunkView>)chunksField.GetValue(streamer);
                ChunkView view = chunkObject.AddComponent<ChunkView>();
                view.shops = new[]
                {
                    new ShopPointData
                    {
                        shopId = "a-outside-tie",
                        position = Vector3.right * 1.00009f,
                        approachDirection = Vector3.forward,
                        storefrontType = 1,
                        district = DistrictType.Residential
                    },
                    new ShopPointData
                    {
                        shopId = "y-near-tie",
                        position = Vector3.right * 1.000045f,
                        approachDirection = Vector3.forward,
                        storefrontType = 1,
                        district = DistrictType.Residential
                    },
                    new ShopPointData
                    {
                        shopId = "z-nearest",
                        position = Vector3.right,
                        approachDirection = Vector3.forward,
                        storefrontType = 1,
                        district = DistrictType.Residential
                    }
                };
                chunks.Add(Vector2Int.zero, view);

                bool found = streamer.TryGetNearestShop(
                    Vector3.zero,
                    2f,
                    out Vector3 position,
                    out _,
                    out string shopId,
                    out _,
                    out _,
                    out _);

                Assert.That(found, Is.True);
                Assert.That(shopId, Is.EqualTo("y-near-tie"));
                Assert.That(position.x, Is.EqualTo(1.000045f).Within(0.000001f));
            }
            finally
            {
                Object.DestroyImmediate(streamerObject);
                Object.DestroyImmediate(chunkObject);
            }
        }

        [Test]
        public void ShopInteractionRequiresActualRangeAndSafeSpeed()
        {
            GameObject gameplayObject = new GameObject("Shop Interaction Range Test");
            gameplayObject.SetActive(false);
            NeonCityGameplayConfig config =
                ScriptableObject.CreateInstance<NeonCityGameplayConfig>();

            try
            {
                NeonCityGameplay gameplay = gameplayObject.AddComponent<NeonCityGameplay>();
                gameplay.config = config;

                SetBackingField(gameplay, "HasNearbyShop", true);
                SetBackingField(gameplay, "NearbyShopDistance", 8f);
                SetBackingField(gameplay, "PlayerSpeed", 0f);

                Assert.That(gameplay.CanInteractWithNearbyShop, Is.False,
                    "Exit hysteresis may keep a shop prompt selected, but must not extend its 7m interaction radius.");

                SetBackingField(gameplay, "NearbyShopDistance", 6.99f);
                Assert.That(gameplay.CanInteractWithNearbyShop, Is.True,
                    "A stopped vehicle inside the actual interaction radius should be allowed.");

                SetBackingField(gameplay, "PlayerSpeed", config.shopMaxInteractionSpeed + 0.01f);
                Assert.That(gameplay.CanInteractWithNearbyShop, Is.False,
                    "A vehicle moving above the interaction speed limit must not be allowed to enter the shop.");
            }
            finally
            {
                Object.DestroyImmediate(gameplayObject);
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void ChunkGeneratorIsDeterministicForSeedAndCoordinate()
        {
            int previousSeed = NoiseUtil.Seed;
            try
            {
                string first = GenerateChunkSignature(314159, -3, 5);
                string repeated = GenerateChunkSignature(314159, -3, 5);
                string otherSeed = GenerateChunkSignature(271828, -3, 5);
                string otherCoordinate = GenerateChunkSignature(314159, -2, 5);

                Assert.That(first, Is.EqualTo(repeated),
                    "The same world seed and chunk coordinate must reproduce identical content.");
                Assert.That(first, Is.Not.EqualTo(otherSeed),
                    "Changing the world seed must change generated content.");
                Assert.That(first, Is.Not.EqualTo(otherCoordinate),
                    "Different chunk coordinates must own different generated content.");
            }
            finally
            {
                NoiseUtil.Seed = previousSeed;
            }
        }

        static string GenerateChunkSignature(int seed, int cx, int cz)
        {
            NoiseUtil.Seed = seed;
            ChunkData data = new ChunkData(cx, cz, seed);
            IEnumerator generation = new ChunkGenerator(data).Run();
            while (generation.MoveNext()) { }

            var signature = new StringBuilder(4096);
            signature.Append(data.roads.Count).Append('|')
                .Append(data.blocks.Count).Append('|')
                .Append(data.lots.Count).Append('|')
                .Append(data.buildings.Count).Append('|')
                .Append(data.trees.Count).Append('|')
                .Append(data.props.Count).Append('|')
                .Append(data.shops.Count).Append('|');

            foreach (RoadLine road in data.roads)
                signature.Append(road.alongZ).Append(':').Append(road.index).Append(':')
                    .Append(road.pos.ToString("R")).Append('|');
            foreach (LotData lot in data.lots)
                signature.Append((int)lot.type).Append(':').Append(lot.rect.x.ToString("R"))
                    .Append(':').Append(lot.rect.z.ToString("R")).Append('|');
            foreach (BuildingData building in data.buildings)
                signature.Append(building.district).Append(':').Append(building.rect.x.ToString("R"))
                    .Append(':').Append(building.rect.z.ToString("R")).Append(':')
                    .Append(building.floors).Append('|');
            foreach (TreeData tree in data.trees)
                signature.Append(tree.pos.x.ToString("R")).Append(':')
                    .Append(tree.pos.z.ToString("R")).Append(':').Append(tree.species).Append('|');
            foreach (PropData prop in data.props)
                signature.Append((int)prop.kind).Append(':').Append(prop.pos.x.ToString("R"))
                    .Append(':').Append(prop.pos.z.ToString("R")).Append('|');

            return Hash128.Compute(signature.ToString()).ToString();
        }

        static void SetBackingField<T>(object instance, string propertyName, T value)
        {
            FieldInfo field = instance.GetType().GetField(
                "<" + propertyName + ">k__BackingField",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "Missing auto-property backing field for " + propertyName + ".");
            field.SetValue(instance, value);
        }

        [Test]
        public void ChunkParcelsStayLargeEnoughForAuthoredBuildingsAndParkingIsRare()
        {
            const int seed = 314159;
            int previousSeed = NoiseUtil.Seed;
            int totalLots = 0;
            int parkingLots = 0;

            try
            {
                NoiseUtil.Seed = seed;
                for (int cx = -2; cx <= 2; cx++)
                {
                    for (int cz = -2; cz <= 2; cz++)
                    {
                        ChunkData data = new ChunkData(cx, cz, seed);
                        IEnumerator generation = new ChunkGenerator(data).Run();
                        while (generation.MoveNext()) { }

                        foreach (LotData lot in data.lots)
                        {
                            totalLots++;
                            Assert.That(
                                Mathf.Min(lot.rect.w, lot.rect.d),
                                Is.GreaterThanOrEqualTo(16.9f),
                                "Parcel " + lot.rect.w.ToString("0.0") + " x " +
                                lot.rect.d.ToString("0.0") +
                                " m is too small for the authored building catalog.");

                            if (lot.type == LotType.Parking)
                                parkingLots++;
                        }

                        foreach (BuildingData building in data.buildings)
                        {
                            if (building.shop || building.house || building.industrial)
                                continue;

                            switch (building.district)
                            {
                                case DistrictType.Downtown:
                                    Assert.That(building.floors, Is.InRange(
                                        building.tall ? 6 : 2,
                                        building.tall ? 25 : 6));
                                    break;
                                case DistrictType.Commercial:
                                    Assert.That(building.floors, Is.InRange(
                                        building.tall ? 6 : 2,
                                        building.tall ? 11 : 4));
                                    break;
                                case DistrictType.Residential:
                                    Assert.That(building.floors, Is.InRange(
                                        building.tall ? 6 : 2,
                                        building.tall ? 11 : 6));
                                    break;
                                case DistrictType.Suburban:
                                    Assert.That(building.floors, Is.InRange(
                                        building.tall ? 4 : 2,
                                        building.tall ? 6 : 4));
                                    break;
                            }
                        }
                    }
                }

                Assert.That(totalLots, Is.GreaterThan(0));
                Assert.That(
                    parkingLots,
                    Is.LessThanOrEqualTo(Mathf.CeilToInt(totalLots * 0.05f)),
                    "Parking must remain an exceptional land use, not a routine filler lot.");
            }
            finally
            {
                NoiseUtil.Seed = previousSeed;
            }
        }

        [Test]
        public void UrbanPlannerIsDeterministicAtNegativeAndPositiveCoordinates()
        {
            UrbanProfile first = UrbanPlanner.Evaluate(-1733.25f, 948.5f, 20261214);
            UrbanProfile repeated = UrbanPlanner.Evaluate(-1733.25f, 948.5f, 20261214);

            Assert.That(repeated.district, Is.EqualTo(first.district));
            Assert.That(repeated.density, Is.EqualTo(first.density));
            Assert.That(repeated.retailDemand, Is.EqualTo(first.retailDemand));
            Assert.That(repeated.forestDensity, Is.EqualTo(first.forestDensity));
            Assert.That(repeated.forestBlock, Is.EqualTo(first.forestBlock));
            Assert.That(first.density, Is.InRange(0f, 1f));
            Assert.That(first.retailDemand, Is.InRange(0f, 1f));
            Assert.That(first.forestDensity, Is.InRange(.5f, 1f));
        }

        [Test]
        public void UrbanAttractorsProduceSpatiallyCoherentDistricts()
        {
            const int sampleCount = 41;
            const float step = 48f;
            const int seed = 314159;
            var districts = new DistrictType[sampleCount, sampleCount];
            int matchingNeighbors = 0;
            int neighborPairs = 0;

            for (int x = 0; x < sampleCount; x++)
            {
                for (int z = 0; z < sampleCount; z++)
                {
                    float worldX = (x - sampleCount / 2) * step;
                    float worldZ = (z - sampleCount / 2) * step;
                    UrbanProfile profile = UrbanPlanner.Evaluate(worldX, worldZ, seed);
                    districts[x, z] = profile.district;

                    Assert.That(float.IsNaN(profile.density), Is.False);
                    Assert.That(profile.density, Is.InRange(0f, 1f));
                    Assert.That(profile.retailDemand, Is.InRange(0f, 1f));
                }
            }

            for (int x = 0; x < sampleCount; x++)
            {
                for (int z = 0; z < sampleCount; z++)
                {
                    if (x + 1 < sampleCount)
                    {
                        neighborPairs++;
                        if (districts[x, z] == districts[x + 1, z])
                            matchingNeighbors++;
                    }

                    if (z + 1 < sampleCount)
                    {
                        neighborPairs++;
                        if (districts[x, z] == districts[x, z + 1])
                            matchingNeighbors++;
                    }
                }
            }

            Assert.That(
                matchingNeighbors / (float)neighborPairs,
                Is.GreaterThan(.35f),
                "Districts should form neighborhoods, not switch identity block by block.");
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

        [Test]
        public void RoadFMatchesOriginalNearestLineSampling()
        {
            int previousSeed = NoiseUtil.Seed;
            int[] seeds = { 1, 314159, 987654 };
            try
            {
                for (int seedIndex = 0; seedIndex < seeds.Length; seedIndex++)
                {
                    NoiseUtil.Seed = seeds[seedIndex];
                    for (int xIndex = -7; xIndex <= 7; xIndex++)
                    {
                        for (int zIndex = -7; zIndex <= 7; zIndex++)
                        {
                            float x = xIndex * (WorldMath.S * 0.5f) +
                                      ((xIndex % 3) - 1) * 0.83f;
                            float z = zIndex * (WorldMath.S * 0.5f) +
                                      ((zIndex % 3) - 1) * 1.17f;

                            float expected = OriginalRoadF(x, z);
                            Assert.That(
                                WorldMath.RoadF(x, z),
                                Is.EqualTo(expected),
                                "RoadF changed at (" + x + ", " + z +
                                ") for seed " + seeds[seedIndex] + ".");
                        }
                    }
                }
            }
            finally
            {
                NoiseUtil.Seed = previousSeed;
            }
        }

        static float OriginalRoadF(float x, float z)
        {
            int i = OriginalNearestRoad(x, false);
            int j = OriginalNearestRoad(z, true);
            float distance = Mathf.Min(
                Mathf.Abs(x - WorldMath.LnX(i)) - WorldMath.Rw(i),
                Mathf.Abs(z - WorldMath.LnZ(j)) - WorldMath.Rw(j));
            return distance <= 0f ? 1f : distance >= 2f ? 0f : 1f - distance / 2f;
        }

        static int OriginalNearestRoad(float value, bool alongZ)
        {
            int center = Mathf.RoundToInt(value / WorldMath.S);
            int best = center;
            float nearest = 1e9f;
            for (int index = center - 1; index <= center + 1; index++)
            {
                float line = alongZ ? WorldMath.LnZ(index) : WorldMath.LnX(index);
                float distance = Mathf.Abs(line - value);
                if (distance < nearest)
                {
                    nearest = distance;
                    best = index;
                }
            }
            return best;
        }

        static void ConfigureValidChunkView(ChunkView view, int cx, int cz)
        {
            view.cx = cx;
            view.cz = cz;
            view.contentHash = "test-content";
            view.roadSegments = CreateRoads(cx, cz);
            view.shops = System.Array.Empty<ShopPointData>();
            view.districtBlocks = CreateDistrictBlocks(cx, cz);
        }

        static RoadLine[] CreateRoads(int cx, int cz)
        {
            float minX = cx * WorldMath.CH;
            float maxX = (cx + 1) * WorldMath.CH;
            float minZ = cz * WorldMath.CH;
            float maxZ = (cz + 1) * WorldMath.CH;
            int verticalFirst = cx * 2;
            int horizontalFirst = cz * 2;

            return new[]
            {
                CreateRoad(true, minX, minZ, maxZ, verticalFirst),
                CreateRoad(true, minX + 48f, minZ, maxZ, verticalFirst + 1),
                CreateRoad(false, minZ, minX, maxX, horizontalFirst),
                CreateRoad(false, minZ + 48f, minX, maxX, horizontalFirst + 1)
            };
        }

        static RoadLine CreateRoad(bool alongZ, float position, float from, float to, int index)
        {
            return new RoadLine
            {
                alongZ = alongZ,
                pos = position,
                halfW = WorldMath.Rw(index),
                from = from,
                to = to,
                roadClass = WorldMath.RoadType(index),
                index = index
            };
        }

        static BlockData[] CreateDistrictBlocks(int cx, int cz)
        {
            float minX = cx * WorldMath.CH;
            float minZ = cz * WorldMath.CH;
            return new[]
            {
                CreateDistrictBlock(minX + 4f, minZ + 4f),
                CreateDistrictBlock(minX + 52f, minZ + 4f),
                CreateDistrictBlock(minX + 4f, minZ + 52f),
                CreateDistrictBlock(minX + 52f, minZ + 52f)
            };
        }

        static BlockData CreateDistrictBlock(float x, float z)
        {
            return new BlockData
            {
                rect = new RectF(x, z, 40f, 40f),
                density = 0.5f,
                district = DistrictType.Residential
            };
        }

        static ShopPointData ValidShop(string id, float localX, float localZ)
        {
            return new ShopPointData
            {
                shopId = id,
                position = new Vector3(localX, 0f, localZ),
                approachDirection = Vector3.forward,
                storefrontType = 1,
                district = DistrictType.Residential
            };
        }
    }
}
