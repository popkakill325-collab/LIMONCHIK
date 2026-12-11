using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace NeonCity
{
    public enum LotType { Building, House, Park, Plaza, Parking, Industrial, Shop, Forest, Meadow }

    public enum DistrictType { Downtown, Residential, Commercial, Industrial, GreenBelt, Suburban }

    public enum RoadClass { Local, Avenue, Highway }

    public enum PropKind { Lamp, Hydrant, Mailbox, Bench, Bin, BusStop, ParkedCar, Container, Planter, GroundCover, Worksite }

    /// <summary>Поверхности земли — каждая получает свой материал.</summary>
    public enum SurfaceKind { Terrain, Road, Sidewalk, Park, Meadow, House, Forest, Plaza, Parking, Industrial, Shop, Marking, MarkingWhite }

    [Serializable]
    public struct RectF
    {
        public float x, z, w, d;
        public RectF(float x, float z, float w, float d) { this.x = x; this.z = z; this.w = w; this.d = d; }
        public Vector2 Center => new Vector2(x + w * .5f, z + d * .5f);
        public float Right => x + w;
        public float Top => z + d;
    }

    [Serializable]
    public class BlockData { public RectF rect; public bool forest; public float density; public DistrictType district; }

    public class LotData { public LotType type; public RectF rect; public DistrictType district; }

    public class BuildingData
    {
        public RectF rect;
        public DistrictType district;
        public float height;
        public int floors;
        public bool tall, house, industrial, shop;
        public int colorIdx;
        public int assetVariantIndex;
        public float baseY;
        public int storefrontSide = -1;
        public int storefrontType;
    }

    public class TreeData { public Vector3 pos; public int species; public int variantIdx; public float scale, yaw; public DistrictType district; }

    public class PropData { public PropKind kind; public Vector3 pos; public float yaw; public int colorIdx; public int variantIdx; public Vector3 size; public DistrictType district; }

    [Serializable]
    public struct ShopPointData
    {
        public string shopId;
        public Vector3 position;
        public Vector3 approachDirection;
        public int storefrontType;
        public DistrictType district;
    }

    [Serializable]
    public class RoadLine
    {
        public bool alongZ;
        public float pos, halfW, from, to;
        public RoadClass roadClass;
        public int index;
    }

    public class ChunkData
    {
        public int cx, cz;
        public int worldSeed;
        public List<BlockData> blocks = new List<BlockData>();
        public List<LotData> lots = new List<LotData>();
        public List<BuildingData> buildings = new List<BuildingData>();
        public List<TreeData> trees = new List<TreeData>();
        public List<PropData> props = new List<PropData>();
        public List<RoadLine> roads = new List<RoadLine>();
        public List<ShopPointData> shops = new List<ShopPointData>();

        public void AddShopPoint(
            Vector3 position,
            int storefrontType,
            DistrictType district,
            Vector3 approachDirection)
        {
            approachDirection.y = 0f;
            if (approachDirection.sqrMagnitude < 0.0001f)
                approachDirection = Vector3.forward;
            else
                approachDirection.Normalize();

            string stableId = Hash128.Compute(
                worldSeed.ToString(CultureInfo.InvariantCulture) + "|" +
                cx.ToString(CultureInfo.InvariantCulture) + "|" +
                cz.ToString(CultureInfo.InvariantCulture) + "|" +
                position.x.ToString("R", CultureInfo.InvariantCulture) + "|" +
                position.z.ToString("R", CultureInfo.InvariantCulture)).ToString();

            shops.Add(new ShopPointData
            {
                shopId = stableId,
                position = position,
                approachDirection = approachDirection,
                storefrontType = storefrontType,
                district = district
            });
        }

        public ChunkData(int cx, int cz, int worldSeed = 0)
        {
            this.cx = cx;
            this.cz = cz;
            this.worldSeed = worldSeed;
        }
    }
}