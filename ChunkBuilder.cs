using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static NeonCity.WorldMath;
using Object = UnityEngine.Object;

namespace NeonCity
{
    /// <summary>
    /// Превращает ChunkData в геометрию. Если в WorldConfig назначены префабы (GLB/FBX) — ставит их,
    /// иначе строит процедурные заглушки, склеенные в несколько мешей на чанк.
    /// </summary>
    public sealed class ChunkBuilder
    {
        sealed class Layer { public MeshBuilder mb; public Material mat; }

        readonly WorldConfig cfg;
        Dictionary<string, Layer> layers;
        Transform root;

        public ChunkBuilder(WorldConfig config) { cfg = config; }

        Layer L(string key, Func<Material> mat)
        {
            if (!layers.TryGetValue(key, out var l))
            {
                l = new Layer { mb = new MeshBuilder { UvScale = cfg.uvScale }, mat = mat() };
                layers[key] = l;
            }
            return l;
        }

        Layer Surf(SurfaceKind k) => L("surf_" + k, () => cfg.Surface(k));

        static void Flat(MeshBuilder mb, float x0, float z0, float x1, float z1, float yOff)
        {
            Vector3 a = new Vector3(x0, Ground(x0, z0) + yOff, z0), b = new Vector3(x1, Ground(x1, z0) + yOff, z0);
            Vector3 c = new Vector3(x1, Ground(x1, z1) + yOff, z1), d = new Vector3(x0, Ground(x0, z1) + yOff, z1);
            mb.Quad(a, b, c, d, Vector3.up);
        }

        public IEnumerator Build(ChunkData d, ChunkView view)
        {
            layers = new Dictionary<string, Layer>();
            root = view.transform;
            view.data = d;
            float x0 = d.cx * CH, z0 = d.cz * CH, x1 = x0 + CH, z1 = z0 + CH;

            // 1) Рельеф (сетка 20 ед., выровнена по миру — стыки чанков совпадают)
            Surf(SurfaceKind.Terrain).mb.Grid(Ground, x0, z0, x1, z1, 20f, 0f);
            yield return null;

            // 2) Дороги + разметка
            foreach (var rd in d.roads) { BuildRoad(rd); yield return null; }

            // 3) Тротуары кварталов и покрытие участков
            foreach (var b in d.blocks)
            {
                Surf(b.forest ? SurfaceKind.Forest : SurfaceKind.Sidewalk).mb.Grid(Ground, b.rect.x, b.rect.z, b.rect.Right, b.rect.Top, 20f, .1f);
            }
            yield return null;
            foreach (var l in d.lots)
            {
                int k = LotSurface(l.type);
                if (k >= 0) Surf((SurfaceKind)k).mb.Grid(Ground, l.rect.x, l.rect.z, l.rect.Right, l.rect.Top, 20f, .15f);
            }
            yield return null;

            // 4) Здания
            int n = 0;
            foreach (var b in d.buildings)
            {
                BuildBuilding(b);
                if (++n % 6 == 0) yield return null;
            }

            // 5) Деревья и мелкие объекты
            n = 0;
            foreach (var t in d.trees) { BuildTree(t); if (++n % 60 == 0) yield return null; }
            n = 0;
            foreach (var p in d.props) { BuildProp(p); if (++n % 60 == 0) yield return null; }

            // 6) Склейка слоёв в игровые объекты
            foreach (var kv in layers)
            {
                if (kv.Value.mb.VertexCount == 0) continue;
                var mesh = kv.Value.mb.ToMesh(kv.Key);
                view.meshes.Add(mesh);
                var go = new GameObject(kv.Key);
                go.transform.SetParent(root, false);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = kv.Value.mat;
                if (kv.Key == "surf_Terrain" && cfg.terrainCollider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
                yield return null;
            }
            layers = null;
        }

        static int LotSurface(LotType t)
        {
            switch (t)
            {
                case LotType.House: return (int)SurfaceKind.House;
                case LotType.Park: return (int)SurfaceKind.Park;
                case LotType.Meadow: return (int)SurfaceKind.Meadow;
                case LotType.Forest: return (int)SurfaceKind.Forest;
                case LotType.Plaza: return (int)SurfaceKind.Plaza;
                case LotType.Parking: return (int)SurfaceKind.Parking;
                case LotType.Industrial: return (int)SurfaceKind.Industrial;
                case LotType.Shop: return (int)SurfaceKind.Shop;
                default: return -1;   // здание стоит на тротуарной плитке квартала
            }
        }

        // ------------------------------------------------------------ дороги
        void BuildRoad(RoadLine rd)
        {
            var road = Surf(SurfaceKind.Road).mb;
            var yel = Surf(SurfaceKind.Marking).mb;
            var wht = Surf(SurfaceKind.MarkingWhite).mb;
            float p0 = rd.pos - rd.halfW, p1 = rd.pos + rd.halfW;
            if (rd.alongZ) road.Grid(Ground, p0, rd.from, p1, rd.to, 10f, .05f);
            else road.Grid(Ground, rd.from, p0, rd.to, p1, 10f, .055f);

            for (float p = rd.from; p < rd.to; p += 20f)
            {
                float mid = p + 5f;
                // не рисуем разметку в зоне перекрёстка
                if (rd.alongZ) { int j = NearZ(mid); if (Mathf.Abs(mid - LnZ(j)) < Rw(j) + 8) continue; }
                else { int i = NearX(mid); if (Mathf.Abs(mid - LnX(i)) < Rw(i) + 8) continue; }

                if (rd.highway) { Line(yel, rd, -2f, 1f, p, 20f); Line(yel, rd, 1f, 1f, p, 20f); }
                else Line(yel, rd, -1f, 2f, p, 10f);
                if (rd.halfW > 30f)
                {
                    foreach (float o in new[] { -20f, 20f, -(rd.halfW - 4f), rd.halfW - 4f }) Line(wht, rd, o - .5f, 1f, p, 10f);
                }
            }
        }

        // линия шириной w, смещённая на off от оси, длиной len начиная с p
        static void Line(MeshBuilder mb, RoadLine rd, float off, float w, float p, float len)
        {
            if (rd.alongZ) Flat(mb, rd.pos + off, p, rd.pos + off + w, p + len, .12f);
            else Flat(mb, p, rd.pos + off, p + len, rd.pos + off + w, .12f);
        }

        // ------------------------------------------------------------ здания
        static GameObject Spawn(GameObject prefab, Vector3 pos, float yaw, Vector3 scale, Transform parent)
        {
            var g = Object.Instantiate(prefab, pos, Quaternion.Euler(0, yaw, 0), parent);
            g.transform.localScale = scale;
            return g;
        }

        static readonly float[] SideYaw = { 180f, 0f, 270f, 90f };   // префаб смотрит на +Z; грани: −Z, +Z, −X, +X

        void BuildBuilding(BuildingData b)
        {
            Vector2 c = b.rect.Center;
            // --- префабы
            if (b.house && cfg.housePrefabs != null && cfg.housePrefabs.Length > 0)
            {
                var hp = cfg.housePrefabs[b.colorIdx % cfg.housePrefabs.Length];
                if (hp != null) { Object.Instantiate(hp, new Vector3(c.x, b.baseY, c.y), Quaternion.Euler(0, 90f * (b.colorIdx % 4), 0), root); return; }
            }
            var mods = b.tall ? cfg.modularTall : cfg.modularLow;
            if (!b.house && mods != null && mods.Length > 0)
            {
                var m = mods[b.colorIdx % mods.Length];
                if (m != null && m.middle != null)
                {
                    for (int f = 0; f < b.floors; f++)
                    {
                        float y = b.baseY + f * FL;
                        if (f == 0 && b.storefrontSide >= 0 && cfg.storefrontPrefabs != null && b.storefrontType < cfg.storefrontPrefabs.Length && cfg.storefrontPrefabs[b.storefrontType] != null)
                        {
                            bool alongX = b.storefrontSide < 2;
                            Spawn(cfg.storefrontPrefabs[b.storefrontType], new Vector3(c.x, y, c.y), SideYaw[b.storefrontSide],
                                  new Vector3(alongX ? b.rect.w : b.rect.d, FL, alongX ? b.rect.d : b.rect.w), root);
                        }
                        else Spawn(f == 0 && m.ground != null ? m.ground : m.middle, new Vector3(c.x, y, c.y), 0f, new Vector3(b.rect.w, FL, b.rect.d), root);
                    }
                    if (m.roof != null) Spawn(m.roof, new Vector3(c.x, b.baseY + b.height, c.y), 0f, new Vector3(b.rect.w, 1f, b.rect.d), root);
                    return;
                }
            }

            // --- процедурная заглушка
            string key = (b.tall ? "bT" : "bL") + b.colorIdx;
            var layer = L(key, () => cfg.Building(b.tall, b.colorIdx));
            layer.mb.Box(c.x, b.baseY - 3f, c.y, b.rect.w, b.height + 3f, b.rect.d);
            if (b.house) L("roof", () => cfg.HouseRoof()).mb.Pyramid(c.x, b.baseY + b.height, c.y, b.rect.w + 2f, b.rect.d + 2f, 9f);

            if (b.storefrontSide >= 0 && !(cfg.storefrontPrefabs != null && b.storefrontType < cfg.storefrontPrefabs.Length && cfg.storefrontPrefabs[b.storefrontType] != null))
                StorefrontFallback(b);
        }

        void StorefrontFallback(BuildingData b)
        {
            bool alongX = b.storefrontSide < 2;
            Vector2 c = b.rect.Center;
            float px = c.x, pz = c.y;
            switch (b.storefrontSide)
            {
                case 0: pz = b.rect.z - .25f; break;
                case 1: pz = b.rect.Top + .25f; break;
                case 2: px = b.rect.x - .25f; break;
                default: px = b.rect.Right + .25f; break;
            }
            float len = alongX ? b.rect.w : b.rect.d;
            var glass = L("glass", () => cfg.StoreGlass()).mb;
            var sign = L("sign" + b.storefrontType, () => cfg.StoreSign(b.storefrontType)).mb;
            glass.Box(px, b.baseY + 1.2f, pz, alongX ? len : .5f, FL - 3.6f, alongX ? .5f : len);
            sign.Box(px, b.baseY + FL - 2.4f, pz, alongX ? len : .8f, 2.4f, alongX ? .8f : len);
        }

        // ------------------------------------------------------------ деревья и мелкие объекты
        static readonly string[] CrownHex = { "#2a8a44", "#1f6b3a", "#7cbf4a", "#d9822b" };

        void BuildTree(TreeData t)
        {
            if (cfg.treePrefabs != null && t.species < cfg.treePrefabs.Length && cfg.treePrefabs[t.species] != null)
            {
                Spawn(cfg.treePrefabs[t.species], t.pos, t.yaw, Vector3.one * t.scale, root);
                return;
            }
            float s = t.scale;
            var trunk = L("trunk", () => cfg.Flat("trunk", "#6a4a2a")).mb;
            var crown = L("crown" + t.species, () => cfg.Flat("crown" + t.species, CrownHex[t.species % 4])).mb;
            Vector3 p = t.pos;
            trunk.Box(p.x, p.y, p.z, 3.2f * s, 8f * s, 3.2f * s, t.yaw);
            switch (t.species)
            {
                case 1: crown.Box(p.x, p.y + 5 * s, p.z, 12 * s, 9 * s, 12 * s, t.yaw); crown.Box(p.x, p.y + 13 * s, p.z, 7.2f * s, 12 * s, 7.2f * s, t.yaw); break;
                case 2: crown.Box(p.x, p.y + 9 * s, p.z, 9 * s, 8 * s, 9 * s, t.yaw); crown.Box(p.x, p.y + 16 * s, p.z, 5.2f * s, 5 * s, 5.2f * s, t.yaw); break;
                default: crown.Box(p.x, p.y + 7 * s, p.z, 13 * s, 8 * s, 13 * s, t.yaw); crown.Box(p.x, p.y + 14 * s, p.z, 8 * s, 7 * s, 8 * s, t.yaw); break;
            }
        }

        static readonly string[] CarHex = { "#c0392b", "#2e6fb7", "#d9d9e0", "#2a9d8f", "#d98a2b" };

        void BuildProp(PropData p)
        {
            int ki = (int)p.kind;
            if (cfg.propPrefabs != null && ki < cfg.propPrefabs.Length && cfg.propPrefabs[ki] != null)
            {
                Object.Instantiate(cfg.propPrefabs[ki], p.pos, Quaternion.Euler(0, p.yaw, 0), root);
                return;
            }
            Vector3 q = p.pos;
            MeshBuilder M(string key, string hex) => L(key, () => cfg.Flat(key, hex)).mb;
            switch (p.kind)
            {
                case PropKind.Lamp: M("p_dark", "#555a7a").Box(q.x, q.y, q.z, .8f, 15f, .8f); M("p_light", "#ffe9a0").Box(q.x, q.y + 15f, q.z, 3f, .8f, 1.6f); break;
                case PropKind.Hydrant: M("p_red", "#d63a3a").Box(q.x, q.y, q.z, 1.6f, 3.5f, 1.6f, p.yaw); break;
                case PropKind.Mailbox: M("p_blue", "#2a9de0").Box(q.x, q.y, q.z, 2f, 3.2f, 2f, p.yaw); break;
                case PropKind.PhoneBox: M("p_blue", "#2a9de0").Box(q.x, q.y, q.z, 3f, 8f, 3f, p.yaw); break;
                case PropKind.Bench: M("p_wood", "#8a5a2a").Box(q.x, q.y + 1f, q.z, 6f, 1.2f, 2.4f, p.yaw); M("p_dark", "#555a7a").Box(q.x, q.y, q.z, 5.2f, 1f, 1.6f, p.yaw); break;
                case PropKind.Bin: M("p_green", "#3a8a5a").Box(q.x, q.y, q.z, 2.6f, 4f, 2.6f, p.yaw); break;
                case PropKind.BusStop:
                    {
                        var dk = M("p_dark", "#4a4f66"); var bl = M("p_blue", "#2a9de0"); var gl = M("p_glass", "#9fd8f0");
                        bl.Box(q.x + 7f, q.y + 8f, q.z, 15f, .8f, 5f);
                        dk.Box(q.x, q.y, q.z - 2f, .8f, 8f, .8f); dk.Box(q.x + 14f, q.y, q.z - 2f, .8f, 8f, .8f);
                        gl.Box(q.x + 7f, q.y + 1f, q.z + 2.2f, 14f, 6.8f, .4f);
                        M("p_wood", "#8a5a2a").Box(q.x + 7f, q.y, q.z + .5f, 8f, 1.2f, 1.6f);
                        break;
                    }
                case PropKind.ParkedCar:
                    {
                        string hex = CarHex[p.colorIdx % CarHex.Length];
                        M("car" + (p.colorIdx % CarHex.Length), hex).Box(q.x, q.y, q.z, 9f, 3.2f, 16f, p.yaw);
                        M("p_glass", "#9fd8f0").Box(q.x, q.y + 3.2f, q.z - .5f, 7.5f, 2.2f, 8f, p.yaw);
                        break;
                    }
                case PropKind.Container: M("cont" + (p.colorIdx % 4), CarHex[p.colorIdx % 4]).Box(q.x, q.y, q.z, 28f, 8f, 11f, p.yaw); break;
                case PropKind.Planter: M("p_stone", "#7b8098").Box(q.x, q.y, q.z, 24f, 3f, 24f); M("p_green", "#3e9a4c").Box(q.x, q.y + 3f, q.z, 20f, .6f, 20f); break;
            }
        }
    }
}
