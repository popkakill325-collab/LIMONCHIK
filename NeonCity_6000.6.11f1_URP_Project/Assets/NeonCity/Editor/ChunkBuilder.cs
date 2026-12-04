using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static NeonCity.WorldMath;
using Object = UnityEngine.Object;

namespace NeonCity
{
    /// <summary>
    /// Превращает данные чанка в меши и инстансы префабов.
    /// При пустых слотах WorldConfig строит законченный low-poly вариант города.
    /// </summary>
    public sealed class ChunkBuilder
    {
        sealed class Layer
        {
            public MeshBuilder mb;
            public Material mat;
        }

        readonly WorldConfig cfg;
        Dictionary<string, Layer> layers;
        Transform root;
        MeshBuilder buildingCollider;

        public ChunkBuilder(WorldConfig config) { cfg = config; }

        Layer L(string key, Func<Material> material)
        {
            if (!layers.TryGetValue(key, out var layer))
            {
                layer = new Layer
                {
                    mb = new MeshBuilder { UvScale = cfg.uvScale },
                    mat = material()
                };
                layers[key] = layer;
            }
            return layer;
        }

        Layer Surf(SurfaceKind kind) => L("surf_" + kind, () => cfg.Surface(kind));

        static void Flat(MeshBuilder mb, float x0, float z0, float x1, float z1, float yOffset)
        {
            Vector3 a = new Vector3(x0, Ground(x0, z0) + yOffset, z0);
            Vector3 b = new Vector3(x1, Ground(x1, z0) + yOffset, z0);
            Vector3 c = new Vector3(x1, Ground(x1, z1) + yOffset, z1);
            Vector3 d = new Vector3(x0, Ground(x0, z1) + yOffset, z1);
            mb.Quad(a, b, c, d, Vector3.up);
        }

        public IEnumerator Build(ChunkData data, ChunkView view)
        {
            layers = new Dictionary<string, Layer>();
            buildingCollider = new MeshBuilder();
            root = view.transform;
            view.data = data;

            float x0 = data.cx * CH;
            float z0 = data.cz * CH;
            float x1 = x0 + CH;
            float z1 = z0 + CH;

            // 1. Рельеф. Сетка привязана к мировым координатам — границы чанков совпадают.
            Surf(SurfaceKind.Terrain).mb.Grid(Ground, x0, z0, x1, z1, 20f, 0f);
            yield return null;

            // 2. Дороги и разметка.
            foreach (var road in data.roads)
            {
                BuildRoad(road);
                yield return null;
            }

            // 3. Тротуары кварталов и поверхности участков.
            foreach (var block in data.blocks)
            {
                Surf(block.forest ? SurfaceKind.Forest : SurfaceKind.Sidewalk)
                    .mb.Grid(Ground, block.rect.x, block.rect.z, block.rect.Right, block.rect.Top, 20f, .1f);
            }
            yield return null;

            foreach (var lot in data.lots)
            {
                int surface = LotSurface(lot.type);
                if (surface >= 0)
                {
                    Surf((SurfaceKind)surface).mb.Grid(
                        Ground, lot.rect.x, lot.rect.z, lot.rect.Right, lot.rect.Top, 20f, .15f);
                }
            }
            yield return null;

            // 4. Здания. В fallback-режиме фасады получают окна и кровельный кант.
            int count = 0;
            foreach (var building in data.buildings)
            {
                BuildBuilding(building);
                if (++count % 4 == 0) yield return null;
            }

            // 5. Деревья и городские объекты.
            count = 0;
            foreach (var tree in data.trees)
            {
                BuildTree(tree);
                if (++count % 40 == 0) yield return null;
            }

            count = 0;
            foreach (var prop in data.props)
            {
                BuildProp(prop);
                if (++count % 40 == 0) yield return null;
            }

            // 6. Один меш на слой/материал. Все вершины хранятся в мировых координатах.
            foreach (var pair in layers)
            {
                if (pair.Value.mb.VertexCount == 0) continue;

                Mesh mesh = pair.Value.mb.ToMesh(pair.Key);
                view.meshes.Add(mesh);

                var go = new GameObject(pair.Key);
                go.transform.SetParent(root, false);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = pair.Value.mat;

                if (pair.Key == "surf_Terrain" && cfg.terrainCollider)
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;

                yield return null;
            }

            if (buildingCollider.VertexCount > 0)
            {
                Mesh collisionMesh = buildingCollider.ToMesh("building_collision");
                view.meshes.Add(collisionMesh);

                GameObject collisionObject = new GameObject("collision_buildings");
                collisionObject.transform.SetParent(root, false);
                collisionObject.AddComponent<MeshCollider>().sharedMesh = collisionMesh;
            }

            layers = null;
            buildingCollider = null;
        }

        static int LotSurface(LotType type)
        {
            switch (type)
            {
                case LotType.House: return (int)SurfaceKind.House;
                case LotType.Park: return (int)SurfaceKind.Park;
                case LotType.Meadow: return (int)SurfaceKind.Meadow;
                case LotType.Forest: return (int)SurfaceKind.Forest;
                case LotType.Plaza: return (int)SurfaceKind.Plaza;
                case LotType.Parking: return (int)SurfaceKind.Parking;
                case LotType.Industrial: return (int)SurfaceKind.Industrial;
                case LotType.Shop: return (int)SurfaceKind.Shop;
                default: return -1;
            }
        }

        // ---------------------------------------------------------------- roads

        void BuildRoad(RoadLine roadLine)
        {
            MeshBuilder road = Surf(SurfaceKind.Road).mb;
            MeshBuilder yellow = Surf(SurfaceKind.Marking).mb;
            MeshBuilder white = Surf(SurfaceKind.MarkingWhite).mb;

            float p0 = roadLine.pos - roadLine.halfW;
            float p1 = roadLine.pos + roadLine.halfW;

            if (roadLine.alongZ)
                road.Grid(Ground, p0, roadLine.from, p1, roadLine.to, 10f, .05f);
            else
                road.Grid(Ground, roadLine.from, p0, roadLine.to, p1, 10f, .055f);

            for (float p = roadLine.from; p < roadLine.to; p += 20f)
            {
                float middle = p + 5f;

                // Разметка не заходит в зону перекрёстков.
                if (roadLine.alongZ)
                {
                    int j = NearZ(middle);
                    if (Mathf.Abs(middle - LnZ(j)) < Rw(j) + 8f) continue;
                }
                else
                {
                    int i = NearX(middle);
                    if (Mathf.Abs(middle - LnX(i)) < Rw(i) + 8f) continue;
                }

                if (roadLine.highway)
                {
                    Line(yellow, roadLine, -2f, 1f, p, 20f);
                    Line(yellow, roadLine, 1f, 1f, p, 20f);
                }
                else
                {
                    Line(yellow, roadLine, -1f, 2f, p, 10f);
                }

                if (roadLine.halfW > 30f)
                {
                    foreach (float offset in new[] { -20f, 20f, -(roadLine.halfW - 4f), roadLine.halfW - 4f })
                        Line(white, roadLine, offset - .5f, 1f, p, 10f);
                }
            }
        }

        static void Line(MeshBuilder mb, RoadLine road, float offset, float width, float start, float length)
        {
            if (road.alongZ)
                Flat(mb, road.pos + offset, start, road.pos + offset + width, start + length, .12f);
            else
                Flat(mb, start, road.pos + offset, start + length, road.pos + offset + width, .12f);
        }

        // ---------------------------------------------------------------- buildings

        static GameObject Spawn(GameObject prefab, Vector3 position, float yaw, Vector3 scale, Transform parent)
        {
            GameObject instance = Object.Instantiate(
                prefab, position, Quaternion.Euler(0f, yaw, 0f), parent);
            instance.transform.localScale = scale;
            return instance;
        }

        static readonly float[] SideYaw = { 180f, 0f, 270f, 90f };

        bool HasStorefrontPrefab(BuildingData building)
        {
            return building.storefrontSide >= 0 &&
                   cfg.storefrontPrefabs != null &&
                   building.storefrontType >= 0 &&
                   building.storefrontType < cfg.storefrontPrefabs.Length &&
                   cfg.storefrontPrefabs[building.storefrontType] != null;
        }

        void BuildBuilding(BuildingData building)
        {
            Vector2 center = building.rect.Center;

            // One simplified combined collision mesh per chunk; rendering meshes stay separate.
            buildingCollider.Box(
                center.x,
                building.baseY - 3f,
                center.y,
                building.rect.w,
                building.height + 3f,
                building.rect.d);

            if (building.house && cfg.housePrefabs != null && cfg.housePrefabs.Length > 0)
            {
                GameObject housePrefab = cfg.housePrefabs[building.colorIdx % cfg.housePrefabs.Length];
                if (housePrefab != null)
                {
                    GameObject houseInstance = Object.Instantiate(
                        housePrefab,
                        new Vector3(center.x, building.baseY, center.y),
                        Quaternion.Euler(0f, 90f * (building.colorIdx % 4), 0f),
                        root);
                    houseInstance.transform.localScale = housePrefab.transform.localScale / cfg.worldScale;
                    return;
                }
            }

            ModularBuilding[] modules = building.tall ? cfg.modularTall : cfg.modularLow;
            if (!building.house && modules != null && modules.Length > 0)
            {
                ModularBuilding module = modules[building.colorIdx % modules.Length];
                if (module != null && module.middle != null)
                {
                    for (int floor = 0; floor < building.floors; floor++)
                    {
                        float y = building.baseY + floor * FL;

                        if (floor == 0 && HasStorefrontPrefab(building))
                        {
                            bool alongX = building.storefrontSide < 2;
                            Spawn(
                                cfg.storefrontPrefabs[building.storefrontType],
                                new Vector3(center.x, y, center.y),
                                SideYaw[building.storefrontSide],
                                new Vector3(
                                    alongX ? building.rect.w : building.rect.d,
                                    FL,
                                    alongX ? building.rect.d : building.rect.w),
                                root);
                        }
                        else
                        {
                            GameObject floorPrefab = floor == 0 && module.ground != null
                                ? module.ground
                                : module.middle;

                            Spawn(
                                floorPrefab,
                                new Vector3(center.x, y, center.y),
                                0f,
                                new Vector3(building.rect.w, FL, building.rect.d),
                                root);
                        }
                    }

                    if (module.roof != null)
                    {
                        Spawn(
                            module.roof,
                            new Vector3(center.x, building.baseY + building.height, center.y),
                            0f,
                            new Vector3(building.rect.w, 1f, building.rect.d),
                            root);
                    }

                    if (building.storefrontSide >= 0 && !HasStorefrontPrefab(building))
                        StorefrontFallback(building);

                    return;
                }
            }

            // Процедурный low-poly fallback: корпус, фасадное остекление и кровельный кант.
            string key = (building.tall ? "bT" : "bL") + building.colorIdx;
            Layer body = L(key, () => cfg.Building(building.tall, building.colorIdx));
            body.mb.Box(
                center.x,
                building.baseY - 3f,
                center.y,
                building.rect.w,
                building.height + 3f,
                building.rect.d);

            AddBuildingWindows(building);
            AddRoofEdge(building);

            if (building.house)
            {
                L("roof", () => cfg.HouseRoof()).mb.Pyramid(
                    center.x,
                    building.baseY + building.height,
                    center.y,
                    building.rect.w + 2f,
                    building.rect.d + 2f,
                    9f);
            }

            if (building.storefrontSide >= 0)
                StorefrontFallback(building);
        }

        void AddBuildingWindows(BuildingData building)
        {
            MeshBuilder windows = L(
                "building_windows",
                () => cfg.Flat("building_windows", "#263e56")).mb;

            const float windowHeight = 3.2f;
            const float windowWidthLimit = 4.2f;

            int countX = Mathf.Clamp(Mathf.FloorToInt(building.rect.w / 13f), 1, 10);
            int countZ = Mathf.Clamp(Mathf.FloorToInt(building.rect.d / 13f), 1, 10);
            float stepX = building.rect.w / (countX + 1f);
            float stepZ = building.rect.d / (countZ + 1f);
            float widthX = Mathf.Min(windowWidthLimit, stepX * .46f);
            float widthZ = Mathf.Min(windowWidthLimit, stepZ * .46f);

            int floors = Mathf.Max(1, building.floors);
            for (int floor = 0; floor < floors; floor++)
            {
                float y = building.baseY + floor * FL + 3.1f;
                if (y + windowHeight > building.baseY + building.height - .8f) continue;

                bool skipFront = floor == 0 && building.storefrontSide == 0;
                bool skipBack = floor == 0 && building.storefrontSide == 1;
                bool skipLeft = floor == 0 && building.storefrontSide == 2;
                bool skipRight = floor == 0 && building.storefrontSide == 3;

                for (int i = 1; i <= countX; i++)
                {
                    float x = building.rect.x + i * stepX;

                    if (!skipFront)
                        WindowOnZ(windows, x, y, building.rect.z - .035f, widthX, windowHeight, Vector3.back);
                    if (!skipBack)
                        WindowOnZ(windows, x, y, building.rect.Top + .035f, widthX, windowHeight, Vector3.forward);
                }

                for (int i = 1; i <= countZ; i++)
                {
                    float z = building.rect.z + i * stepZ;

                    if (!skipLeft)
                        WindowOnX(windows, building.rect.x - .035f, y, z, widthZ, windowHeight, Vector3.left);
                    if (!skipRight)
                        WindowOnX(windows, building.rect.Right + .035f, y, z, widthZ, windowHeight, Vector3.right);
                }
            }
        }

        static void WindowOnZ(
            MeshBuilder mb, float x, float y, float z, float width, float height, Vector3 normal)
        {
            float half = width * .5f;
            Vector3 a = new Vector3(x - half, y, z);
            Vector3 b = new Vector3(x + half, y, z);
            Vector3 c = new Vector3(x + half, y + height, z);
            Vector3 d = new Vector3(x - half, y + height, z);
            mb.Quad(a, b, c, d, normal);
        }

        static void WindowOnX(
            MeshBuilder mb, float x, float y, float z, float width, float height, Vector3 normal)
        {
            float half = width * .5f;
            Vector3 a = new Vector3(x, y, z - half);
            Vector3 b = new Vector3(x, y, z + half);
            Vector3 c = new Vector3(x, y + height, z + half);
            Vector3 d = new Vector3(x, y + height, z - half);
            mb.Quad(a, b, c, d, normal);
        }

        void AddRoofEdge(BuildingData building)
        {
            if (building.house) return;

            MeshBuilder edge = L(
                "roof_edge",
                () => cfg.Flat("roof_edge", "#c5c7d2")).mb;

            Vector2 center = building.rect.Center;
            float y = building.baseY + building.height - 1.4f;

            edge.Box(center.x, y, building.rect.z + .5f, building.rect.w + 1f, 1.4f, 1f);
            edge.Box(center.x, y, building.rect.Top - .5f, building.rect.w + 1f, 1.4f, 1f);
            edge.Box(building.rect.x + .5f, y, center.y, 1f, 1.4f, building.rect.d);
            edge.Box(building.rect.Right - .5f, y, center.y, 1f, 1.4f, building.rect.d);
        }

        void StorefrontFallback(BuildingData building)
        {
            bool alongX = building.storefrontSide < 2;
            Vector2 center = building.rect.Center;
            float px = center.x;
            float pz = center.y;

            switch (building.storefrontSide)
            {
                case 0: pz = building.rect.z - .25f; break;
                case 1: pz = building.rect.Top + .25f; break;
                case 2: px = building.rect.x - .25f; break;
                default: px = building.rect.Right + .25f; break;
            }

            float length = alongX ? building.rect.w : building.rect.d;
            MeshBuilder glass = L("glass", () => cfg.StoreGlass()).mb;
            MeshBuilder sign = L(
                "sign" + building.storefrontType,
                () => cfg.StoreSign(building.storefrontType)).mb;

            glass.Box(
                px, building.baseY + 1.2f, pz,
                alongX ? length : .5f,
                FL - 3.6f,
                alongX ? .5f : length);

            sign.Box(
                px, building.baseY + FL - 2.4f, pz,
                alongX ? length : .8f,
                2.4f,
                alongX ? .8f : length);
        }

        // ---------------------------------------------------------------- trees

        static readonly string[] CrownHex =
        {
            "#2a8a44", "#1f6b3a", "#7cbf4a", "#d9822b"
        };

        void BuildTree(TreeData tree)
        {
            if (cfg.treePrefabs != null &&
                tree.species >= 0 &&
                tree.species < cfg.treePrefabs.Length &&
                cfg.treePrefabs[tree.species] != null)
            {
                Spawn(cfg.treePrefabs[tree.species], tree.pos, tree.yaw, Vector3.one * tree.scale / cfg.worldScale, root);
                return;
            }

            float scale = tree.scale;
            MeshBuilder trunk = L("trunk", () => cfg.Flat("trunk", "#6a4a2a")).mb;
            MeshBuilder crown = L(
                "crown" + tree.species,
                () => cfg.Flat("crown" + tree.species, CrownHex[Mathf.Abs(tree.species) % CrownHex.Length])).mb;

            Vector3 position = tree.pos;
            trunk.Box(position.x, position.y, position.z, 3.2f * scale, 8f * scale, 3.2f * scale, tree.yaw);

            switch (tree.species)
            {
                case 1:
                    crown.Box(position.x, position.y + 5f * scale, position.z, 12f * scale, 9f * scale, 12f * scale, tree.yaw);
                    crown.Box(position.x, position.y + 13f * scale, position.z, 7.2f * scale, 12f * scale, 7.2f * scale, tree.yaw);
                    break;
                case 2:
                    crown.Box(position.x, position.y + 9f * scale, position.z, 9f * scale, 8f * scale, 9f * scale, tree.yaw);
                    crown.Box(position.x, position.y + 16f * scale, position.z, 5.2f * scale, 5f * scale, 5.2f * scale, tree.yaw);
                    break;
                default:
                    crown.Box(position.x, position.y + 7f * scale, position.z, 13f * scale, 8f * scale, 13f * scale, tree.yaw);
                    crown.Box(position.x, position.y + 14f * scale, position.z, 8f * scale, 7f * scale, 8f * scale, tree.yaw);
                    break;
            }
        }

        // ---------------------------------------------------------------- props

        static readonly string[] CarHex =
        {
            "#c0392b", "#2e6fb7", "#d9d9e0", "#2a9d8f", "#d98a2b"
        };

        void BuildProp(PropData prop)
        {
            int kindIndex = (int)prop.kind;

            if (cfg.propPrefabs != null &&
                kindIndex >= 0 &&
                kindIndex < cfg.propPrefabs.Length &&
                cfg.propPrefabs[kindIndex] != null)
            {
                GameObject propInstance = Object.Instantiate(
                    cfg.propPrefabs[kindIndex],
                    prop.pos,
                    Quaternion.Euler(0f, prop.yaw, 0f),
                    root);
                propInstance.transform.localScale = cfg.propPrefabs[kindIndex].transform.localScale / cfg.worldScale;
                return;
            }

            Vector3 p = prop.pos;
            MeshBuilder M(string key, string hex) => L(key, () => cfg.Flat(key, hex)).mb;

            switch (prop.kind)
            {
                case PropKind.Lamp:
                    M("p_dark", "#555a7a").Box(p.x, p.y, p.z, .8f, 15f, .8f);
                    M("p_light", "#ffe9a0").Box(p.x, p.y + 15f, p.z, 3f, .8f, 1.6f);
                    break;

                case PropKind.Hydrant:
                    M("p_red", "#d63a3a").Box(p.x, p.y, p.z, 1.6f, 3.5f, 1.6f, prop.yaw);
                    break;

                case PropKind.Mailbox:
                    M("p_blue", "#2a9de0").Box(p.x, p.y, p.z, 2f, 3.2f, 2f, prop.yaw);
                    break;

                case PropKind.PhoneBox:
                    M("p_blue", "#2a9de0").Box(p.x, p.y, p.z, 3f, 8f, 3f, prop.yaw);
                    break;

                case PropKind.Bench:
                    M("p_wood", "#8a5a2a").Box(p.x, p.y + 1f, p.z, 6f, 1.2f, 2.4f, prop.yaw);
                    M("p_dark", "#555a7a").Box(p.x, p.y, p.z, 5.2f, 1f, 1.6f, prop.yaw);
                    break;

                case PropKind.Bin:
                    M("p_green", "#3a8a5a").Box(p.x, p.y, p.z, 2.6f, 4f, 2.6f, prop.yaw);
                    break;

                case PropKind.BusStop:
                    {
                        MeshBuilder dark = M("p_dark", "#4a4f66");
                        MeshBuilder blue = M("p_blue", "#2a9de0");
                        MeshBuilder glass = M("p_glass", "#9fd8f0");

                        blue.Box(p.x + 7f, p.y + 8f, p.z, 15f, .8f, 5f);
                        dark.Box(p.x, p.y, p.z - 2f, .8f, 8f, .8f);
                        dark.Box(p.x + 14f, p.y, p.z - 2f, .8f, 8f, .8f);
                        glass.Box(p.x + 7f, p.y + 1f, p.z + 2.2f, 14f, 6.8f, .4f);
                        M("p_wood", "#8a5a2a").Box(p.x + 7f, p.y, p.z + .5f, 8f, 1.2f, 1.6f);
                        break;
                    }

                case PropKind.ParkedCar:
                    {
                        string color = CarHex[Mathf.Abs(prop.colorIdx) % CarHex.Length];
                        M("car" + prop.colorIdx, color).Box(p.x, p.y, p.z, 9f, 3.2f, 16f, prop.yaw);
                        M("p_glass", "#9fd8f0").Box(p.x, p.y + 3.2f, p.z - .5f, 7.5f, 2.2f, 8f, prop.yaw);
                        break;
                    }

                case PropKind.Container:
                    M("cont" + prop.colorIdx, CarHex[Mathf.Abs(prop.colorIdx) % CarHex.Length])
                        .Box(p.x, p.y, p.z, 28f, 8f, 11f, prop.yaw);
                    break;

                case PropKind.Planter:
                    M("p_stone", "#7b8098").Box(p.x, p.y, p.z, 24f, 3f, 24f);
                    M("p_green", "#3e9a4c").Box(p.x, p.y + 3f, p.z, 20f, .6f, 20f);
                    break;
            }
        }
    }
}