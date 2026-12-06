using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    /// <summary>
    /// Runtime handle for a baked chunk. Geometry and materials are persistent prefab assets;
    /// only the small road graph is retained as gameplay metadata.
    /// </summary>
    public sealed class ChunkView : MonoBehaviour
    {
        public int cx;
        public int cz;
        public RoadLine[] roadSegments = new RoadLine[0];
        public ShopPointData[] shops = new ShopPointData[0];
        public BlockData[] districtBlocks = new BlockData[0];
        public string contentHash;

        public bool HasMatchingContentHash(string expectedContentHash)
        {
            return !string.IsNullOrWhiteSpace(expectedContentHash) &&
                   string.Equals(contentHash, expectedContentHash, StringComparison.Ordinal);
        }

        public bool TryValidate(int expectedCx, int expectedCz, out string error)
        {
            if (cx != expectedCx || cz != expectedCz)
            {
                error = "ChunkView coordinates (" + cx + ", " + cz +
                        ") do not match the manifest coordinate (" + expectedCx + ", " + expectedCz + ").";
                return false;
            }

            if (string.IsNullOrWhiteSpace(contentHash))
            {
                error = "Baked chunk has no content hash.";
                return false;
            }

            if (roadSegments == null || roadSegments.Length != 4)
            {
                error = "Expected exactly four road segments, found " +
                        (roadSegments == null ? "null" : roadSegments.Length.ToString()) + ".";
                return false;
            }

            float minX = expectedCx * WorldMath.CH;
            float maxX = (expectedCx + 1) * WorldMath.CH;
            float minZ = expectedCz * WorldMath.CH;
            float maxZ = (expectedCz + 1) * WorldMath.CH;
            int verticalRoads = 0;
            int horizontalRoads = 0;

            for (int i = 0; i < roadSegments.Length; i++)
            {
                RoadLine road = roadSegments[i];
                if (road == null || !IsFinite(road.pos) || !IsFinite(road.halfW) ||
                    !IsFinite(road.from) || !IsFinite(road.to) || road.halfW <= 0f ||
                    road.roadClass != WorldMath.RoadType(road.index) ||
                    Mathf.Abs(road.halfW - WorldMath.Rw(road.index)) > 0.01f)
                {
                    error = "Road segment " + i + " contains invalid geometry values.";
                    return false;
                }

                if (road.alongZ)
                {
                    verticalRoads++;
                    if (Mathf.Abs(road.from - minZ) > 0.01f ||
                        Mathf.Abs(road.to - maxZ) > 0.01f ||
                        road.pos < minX - 0.1f || road.pos >= maxX - 0.1f)
                    {
                        error = "Vertical road segment " + i + " does not span the expected chunk boundaries.";
                        return false;
                    }
                }
                else
                {
                    horizontalRoads++;
                    if (Mathf.Abs(road.from - minX) > 0.01f ||
                        Mathf.Abs(road.to - maxX) > 0.01f ||
                        road.pos < minZ - 0.1f || road.pos >= maxZ - 0.1f)
                    {
                        error = "Horizontal road segment " + i + " does not span the expected chunk boundaries.";
                        return false;
                    }
                }
            }

            if (verticalRoads != 2 || horizontalRoads != 2)
            {
                error = "Expected two vertical and two horizontal road segments, found " +
                        verticalRoads + " vertical and " + horizontalRoads + " horizontal.";
                return false;
            }

            if (districtBlocks == null || districtBlocks.Length != 4)
            {
                error = "Expected four district blocks in baked gameplay metadata.";
                return false;
            }

            for (int i = 0; i < districtBlocks.Length; i++)
            {
                BlockData block = districtBlocks[i];
                if (block == null || !IsFinite(block.rect.x) || !IsFinite(block.rect.z) ||
                    !IsFinite(block.rect.w) || !IsFinite(block.rect.d) ||
                    !IsFinite(block.density) || block.rect.w <= 0f || block.rect.d <= 0f ||
                    block.density < 0f || block.density > 1f ||
                    !Enum.IsDefined(typeof(DistrictType), block.district))
                {
                    error = "District block " + i + " contains invalid data.";
                    return false;
                }

                if (block.rect.x < minX - 0.1f || block.rect.Right > maxX + 0.1f ||
                    block.rect.z < minZ - 0.1f || block.rect.Top > maxZ + 0.1f)
                {
                    error = "District block " + i + " lies outside the chunk bounds.";
                    return false;
                }
            }

            if (shops == null)
            {
                error = "Shop metadata is null.";
                return false;
            }

            var shopIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < shops.Length; i++)
            {
                ShopPointData shop = shops[i];
                Vector3 point = shop.position;
                Vector3 approach = shop.approachDirection;
                float approachLengthSq = approach.x * approach.x + approach.z * approach.z;

                if (!IsFinite(point.x) || !IsFinite(point.y) || !IsFinite(point.z) ||
                    point.x < minX - 1f || point.x > maxX + 1f ||
                    point.z < minZ - 1f || point.z > maxZ + 1f)
                {
                    error = "Shop point " + i + " is non-finite or outside the chunk bounds.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(shop.shopId) ||
                    !shopIds.Add(shop.shopId) ||
                    shop.storefrontType < 0 || shop.storefrontType > 7 ||
                    !Enum.IsDefined(typeof(DistrictType), shop.district) ||
                    !IsFinite(approach.x) || !IsFinite(approach.y) || !IsFinite(approach.z) ||
                    Mathf.Abs(approach.y) > 0.01f ||
                    approachLengthSq < 0.81f || approachLengthSq > 1.21f)
                {
                    error = "Shop point " + i +
                            " contains a duplicate/missing ID or invalid type, district or approach direction.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        public bool TryGetDistrict(float localX, float localZ, out DistrictType district)
        {
            district = DistrictType.Residential;
            if (districtBlocks == null || districtBlocks.Length == 0)
                return false;

            float nearestDistanceSq = float.MaxValue;
            DistrictType nearestDistrict = DistrictType.Residential;

            for (int i = 0; i < districtBlocks.Length; i++)
            {
                BlockData block = districtBlocks[i];
                if (block == null) continue;

                RectF rect = block.rect;
                float dx = localX < rect.x ? rect.x - localX
                    : localX > rect.Right ? localX - rect.Right : 0f;
                float dz = localZ < rect.z ? rect.z - localZ
                    : localZ > rect.Top ? localZ - rect.Top : 0f;
                float distanceSq = dx * dx + dz * dz;

                if (distanceSq < nearestDistanceSq)
                {
                    nearestDistanceSq = distanceSq;
                    nearestDistrict = block.district;
                }

                if (distanceSq <= 0.0001f)
                {
                    district = block.district;
                    return true;
                }
            }

            // Road lanes sit just outside parcel/block bounds. Resolve their district
            // from the closest adjacent block, but reject unrelated positions.
            if (nearestDistanceSq <= 12f * 12f)
            {
                district = nearestDistrict;
                return true;
            }

            return false;
        }

        static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        [NonSerialized] public ChunkData data;
        [NonSerialized] public readonly List<Mesh> meshes = new List<Mesh>();

        void OnDestroy()
        {
            // Baked prefabs have no transient meshes in this list. Legacy-built chunks can own them.
            foreach (Mesh mesh in meshes)
                if (mesh != null) Destroy(mesh);

            meshes.Clear();
        }
    }
}