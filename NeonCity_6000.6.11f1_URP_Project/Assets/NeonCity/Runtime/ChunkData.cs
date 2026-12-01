using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    public enum LotType { Building, House, Park, Plaza, Parking, Industrial, Shop, Forest, Meadow }

    public enum PropKind { Lamp, Hydrant, Mailbox, PhoneBox, Bench, Bin, BusStop, ParkedCar, Container, Planter }

    /// <summary>Поверхности земли — каждая получает свой материал (сюда кидаете текстуры).</summary>
    public enum SurfaceKind { Terrain, Road, Sidewalk, Park, Meadow, House, Forest, Plaza, Parking, Industrial, Shop, Marking, MarkingWhite }

    public struct RectF
    {
        public float x, z, w, d;   // x,z — минимальный угол, w — размер по X, d — по Z
        public RectF(float x, float z, float w, float d) { this.x = x; this.z = z; this.w = w; this.d = d; }
        public Vector2 Center => new Vector2(x + w * .5f, z + d * .5f);
        public float Right => x + w;
        public float Top => z + d;
    }

    public class BlockData { public RectF rect; public bool forest; public float density; }

    public class LotData { public LotType type; public RectF rect; }

    public class BuildingData
    {
        public RectF rect;
        public float height;
        public int floors;
        public bool tall, house, industrial, shop;
        public int colorIdx;
        public float baseY;
        // Первый этаж — магазин/услуга. side: 0=грань −Z, 1=+Z, 2=−X, 3=+X, -1 = нет
        public int storefrontSide = -1;
        public int storefrontType;   // 0..7: продукты A/B/C, салон, аптека, пекарня, шаурма, кофе
    }

    public class TreeData { public Vector3 pos; public int species; public float scale, yaw; }

    public class PropData { public PropKind kind; public Vector3 pos; public float yaw; public int colorIdx; public Vector3 size; }

    public class RoadLine
    {
        public bool alongZ;       // true: дорога идёт вдоль Z (постоянный X)
        public float pos, halfW, from, to;
        public bool highway;
        public int index;
    }

    public class ChunkData
    {
        public int cx, cz;
        public List<BlockData> blocks = new List<BlockData>();
        public List<LotData> lots = new List<LotData>();
        public List<BuildingData> buildings = new List<BuildingData>();
        public List<TreeData> trees = new List<TreeData>();
        public List<PropData> props = new List<PropData>();
        public List<RoadLine> roads = new List<RoadLine>();
        public List<Vector3> shopPoints = new List<Vector3>();   // точки магазинов/заправок для геймплея
        public ChunkData(int cx, int cz) { this.cx = cx; this.cz = cz; }
    }
}
