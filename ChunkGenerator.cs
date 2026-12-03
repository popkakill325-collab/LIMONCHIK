using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static NeonCity.WorldMath;

namespace NeonCity
{
    /// <summary>
    /// Чистая генерация данных чанка (без GameObject'ов) — порт genChunk из HTML-версии.
    /// Run() — итератор: yield между этапами, чтобы стример строил чанк порциями по бюджету мс.
    /// </summary>
    public class ChunkGenerator
    {
        const int MaxTrees = 300;
        readonly ChunkData d;
        readonly Rng r;

        public ChunkGenerator(ChunkData data)
        {
            d = data;
            unchecked { r = new Rng(((d.cx * 73856093) ^ (d.cz * 19349663)) ^ NoiseUtil.Seed); }
        }

        int Ri(int a, int b) => r.Range(a, b);

        // ------------------------------------------------------------ мелкие генераторы
        void Tree(float x, float z, int species = -1)
        {
            if (d.trees.Count >= MaxTrees) return;
            float f = NoiseUtil.Vn(x * .02f + 3, z * .02f + 9);
            if (species < 0) species = f < .45f ? 0 : f < .75f ? 1 : f < .9f ? 2 : 3;
            d.trees.Add(new TreeData { pos = new Vector3(x, Ground(x, z), z), species = species, scale = .8f + r.Next() * .65f, yaw = r.Next() * 360f });
        }

        void Prop(PropKind k, float x, float z, float yaw = 0f, int color = 0, Vector3? size = null)
        {
            d.props.Add(new PropData { kind = k, pos = new Vector3(x, Ground(x, z), z), yaw = yaw, colorIdx = color, size = size ?? Vector3.zero });
        }

        BuildingData Building(RectF rc, float height, int floors, bool tall, int color)
        {
            var b = new BuildingData { rect = rc, height = height, floors = floors, tall = tall, colorIdx = color, baseY = Ground(rc.Center.x, rc.Center.y) };
            d.buildings.Add(b);
            return b;
        }

        void Bld(RectF l, float den, RectF block)
        {
            bool tall = den > .6f, mid = den > .42f;
            int fl = tall ? Ri(14, 30) : mid ? Ri(4, 12) : Ri(2, 4);
            var b = Building(l, fl * FL, fl, tall, tall ? Ri(0, 3) : Ri(0, 4));
            // Первый этаж — магазин/услуга, если здание стоит у тротуара
            if (l.w >= 44 && l.d >= 44 && r.Next() < .6f)
            {
                var cand = new List<int>(4);
                if (l.z - block.z <= 18) cand.Add(0);
                if (block.Top - l.Top <= 18) cand.Add(1);
                if (l.x - block.x <= 18) cand.Add(2);
                if (block.Right - l.Right <= 18) cand.Add(3);
                if (cand.Count > 0) { b.storefrontSide = cand[Ri(0, cand.Count - 1)]; b.storefrontType = Ri(0, 7); }
            }
        }

        void HouseLot(RectF l)
        {
            float hw = Mathf.Min(l.w - 24, Ri(40, 58)), hd = Mathf.Min(l.d - 24, Ri(32, 46));
            float hx = l.x + Ri(8, Mathf.Max(8, (int)(l.w - hw - 8))), hz = l.z + Ri(8, Mathf.Max(8, (int)(l.d - hd - 8)));
            var b = Building(new RectF(hx, hz, hw, hd), FL, 1, false, Ri(0, 4));
            b.house = true;
            if (r.Next() < .8f) Tree(l.Right - 8, l.Top - 8);
            if (r.Next() < .6f) Tree(l.x + 8, l.z + 8);
        }

        void ParkLot(RectF l)
        {
            int nt = Mathf.FloorToInt(l.w * l.d / 700f) + 1;
            for (int n = 0; n < nt; n++)
            {
                float tx = l.x + Ri(10, Mathf.Max(10, (int)l.w - 10)), tz = l.z + Ri(10, Mathf.Max(10, (int)l.d - 10));
                if (Mathf.Abs(tx - l.Center.x) < 8 || Mathf.Abs(tz - l.Center.y) < 8) continue; // дорожки крестом
                Tree(tx, tz);
            }
            if (r.Next() < .5f) Prop(PropKind.Bench, l.Center.x + 10, l.z + 6, 0f);
            if (r.Next() < .5f) Prop(PropKind.Bench, l.x + 6, l.Center.y + 10, 90f);
        }

        void Plaza(RectF l)
        {
            Prop(PropKind.Planter, l.Center.x, l.Center.y, 0f, 0, new Vector3(24, 4, 24));
            Tree(l.x + 10, l.z + 10); Tree(l.Right - 10, l.z + 10); Tree(l.x + 10, l.Top - 10); Tree(l.Right - 10, l.Top - 10);
        }

        void ParkingLot(RectF l)
        {
            float[] rows = l.d > 70 ? new[] { l.z + 8, l.Top - 26 } : new[] { l.z + Mathf.Floor((l.d - 18) / 2) };
            foreach (float rz in rows)
                for (float xx = l.x + 6; xx + 13 <= l.Right; xx += 13)
                    if (r.Next() < .55f) Prop(PropKind.ParkedCar, xx + 6.5f, rz + 9f, 0f, Ri(0, 4));
        }

        void Industrial(RectF l)
        {
            float b2 = Mathf.Min(60, l.d - 30);
            Building(new RectF(l.x + 4, l.z + 4, l.w - 8, b2), 2 * FL, 2, false, Ri(0, 4)).industrial = true;
            for (float zz = l.z + b2 + 12; zz + 11 <= l.Top - 3; zz += 15)
                for (float xx = l.x + 6; xx + 28 <= l.Right - 3; xx += 32)
                    Prop(PropKind.Container, xx + 14, zz + 5.5f, 0f, Ri(0, 3), new Vector3(28, 8, 11));
        }

        void ShopLot(RectF l, float roadEdgeZ)
        {
            float sw = l.w - 24, s3 = Mathf.Min(56, l.d - 20);
            var b = Building(new RectF(l.x + 12, l.z + 8, sw, s3), 20f, 2, false, 0);
            b.shop = true;
            d.shopPoints.Add(new Vector3(l.Center.x, Ground(l.Center.x, roadEdgeZ + 12), roadEdgeZ + 12));
        }

        void Meadow(RectF l)
        {
            int n2 = Ri(0, Mathf.FloorToInt(l.w * l.d / 2600f) + 1);
            for (int n = 0; n < n2; n++) Tree(l.x + Ri(10, Mathf.Max(10, (int)l.w - 10)), l.z + Ri(10, Mathf.Max(10, (int)l.d - 10)));
        }

        /// <summary>Лес: сетка деревьев с шумом, просеки-тропы, поляны, редкий край.</summary>
        void ForestLot(RectF l, float dn)
        {
            float ty0 = l.z + l.d * (.3f + .4f * r.Next()), tx0 = l.x + l.w * (.3f + .4f * r.Next());
            float p1 = r.Next() * 6.28f, p2 = r.Next() * 6.28f;
            for (float gz = l.z + 8; gz < l.Top - 6; gz += 12)
                for (float gx = l.x + 8; gx < l.Right - 6; gx += 12)
                {
                    float px = gx + (r.Next() - .5f) * 9, pz = gz + (r.Next() - .5f) * 9, q = r.Next();
                    float trailZ = ty0 + Mathf.Sin((px - l.x) * .035f + p1) * 9, trailX = tx0 + Mathf.Sin((pz - l.z) * .035f + p2) * 9;
                    if (Mathf.Abs(pz - trailZ) < 13 || Mathf.Abs(px - trailX) < 13 || NoiseUtil.Vn(px * .03f + 5, pz * .03f + 17) < .25f) continue;
                    float ed = Mathf.Min(Mathf.Min(px - l.x, l.Right - px), Mathf.Min(pz - l.z, l.Top - pz));
                    float f = NoiseUtil.Vn(px * .012f + 31, pz * .012f + 7);
                    float pr = Mathf.Min(1f, .6f + .5f * NoiseUtil.Sst(.2f, .6f, f)) * (.25f + .75f * Mathf.Min(1f, ed / 30f)) * (.75f + .25f * dn);
                    if (q < pr) Tree(px, pz);
                }
        }

        void Split(RectF l, int dep, List<RectF> outp)
        {
            if (dep >= 3 || (l.w < 100 && l.d < 100) || (dep > 0 && r.Next() < .12f)) { outp.Add(l); return; }
            if (l.w >= l.d)
            {
                int s2 = Ri(Mathf.FloorToInt(l.w * .38f), Mathf.FloorToInt(l.w * .62f));
                if (s2 < 46 || l.w - s2 - 6 < 46) { outp.Add(l); return; }
                Split(new RectF(l.x, l.z, s2, l.d), dep + 1, outp);
                Split(new RectF(l.x + s2 + 6, l.z, l.w - s2 - 6, l.d), dep + 1, outp);
            }
            else
            {
                int s2 = Ri(Mathf.FloorToInt(l.d * .38f), Mathf.FloorToInt(l.d * .62f));
                if (s2 < 46 || l.d - s2 - 6 < 46) { outp.Add(l); return; }
                Split(new RectF(l.x, l.z, l.w, s2), dep + 1, outp);
                Split(new RectF(l.x, l.z + s2 + 6, l.w, l.d - s2 - 6), dep + 1, outp);
            }
        }

        // ------------------------------------------------------------ основной проход
        public IEnumerator Run()
        {
            int cx = d.cx, cz = d.cz;

            // Дороги этого чанка (каждая линия принадлежит одному чанку, стыки совпадают по построению)
            for (int k = cx * 2 - 2; k <= cx * 2 + 4; k++)
            {
                float x = LnX(k);
                if (x >= cx * CH - .5f && x < (cx + 1) * CH - .5f)
                    d.roads.Add(new RoadLine { alongZ = true, pos = x, halfW = Rw(k), highway = IsHw(k), index = k, from = cz * CH, to = (cz + 1) * CH });
            }
            for (int k = cz * 2 - 2; k <= cz * 2 + 4; k++)
            {
                float z = LnZ(k);
                if (z >= cz * CH - .5f && z < (cz + 1) * CH - .5f)
                    d.roads.Add(new RoadLine { alongZ = false, pos = z, halfW = Rw(k), highway = IsHw(k), index = k, from = cx * CH, to = (cx + 1) * CH });
            }
            yield return null;

            for (int i = 2 * cx; i < 2 * cx + 2; i++)
                for (int j = 2 * cz; j < 2 * cz + 2; j++)
                {
                    float x0 = LnX(i) + Rw(i), x1 = LnX(i + 1) - Rw(i + 1), z0 = LnZ(j) + Rw(j), z1 = LnZ(j + 1) - Rw(j + 1);
                    float bw = x1 - x0, bd = z1 - z0, mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
                    float den = NoiseUtil.Fbm(mx * .0011f, mz * .0011f);
                    float grn = NoiseUtil.Vn(mx * .0016f + 3, mz * .0016f + 8), indn = NoiseUtil.Vn(mx * .0013f + 5, mz * .0013f + 1);
                    float fo = NoiseUtil.Vn(mx * .0014f + 21, mz * .0014f + 17);
                    bool forb = (den < .5f && fo > .5f) || (den < .34f && fo > .4f);
                    float dn = NoiseUtil.Sst(.46f, .66f, fo) * .5f + .5f;
                    var block = new RectF(x0, z0, bw, bd);
                    d.blocks.Add(new BlockData { rect = block, forest = forb, density = den });

                    var lots = new List<RectF>();
                    Split(new RectF(x0 + 16, z0 + 16, bw - 32, bd - 32), 0, lots);   // тротуар 16 единиц (~3 м)
                    foreach (var l in lots)
                    {
                        yield return null;
                        bool nearB = Mathf.Abs(l.Top - (z1 - 16)) < 6;
                        float v = r.Next();
                        LotType ty;
                        if (grn > .78f) ty = v < .7f ? LotType.Park : LotType.Plaza;
                        else if (forb) ty = v < .82f ? LotType.Forest : v < .92f ? LotType.Meadow : LotType.Park;
                        else if (den < .34f && v < .45f) ty = LotType.Meadow;
                        else if (indn > .75f && den < .5f) ty = v < .6f ? LotType.Industrial : LotType.Parking;
                        else if (nearB && l.w >= 100 && den > .3f && d.shopPoints.Count < 2 && v < .2f) ty = LotType.Shop;
                        else if (den > .6f) ty = v < .86f ? LotType.Building : v < .93f ? LotType.Plaza : LotType.Park;
                        else if (den > .42f) ty = v < .55f ? LotType.Building : v < .68f ? LotType.Park : v < .76f ? LotType.Plaza : v < .88f ? LotType.Parking : LotType.Industrial;
                        else ty = (l.w >= 70 && l.d >= 60 && v < .65f) ? LotType.House : v < .78f ? LotType.Park : v < .88f ? LotType.Parking : LotType.Building;
                        if (ty == LotType.House && (l.w < 70 || l.d < 60)) ty = LotType.Park;
                        if ((ty == LotType.Industrial || ty == LotType.Shop) && l.d < 80) ty = LotType.Parking;

                        d.lots.Add(new LotData { type = ty, rect = l });
                        switch (ty)
                        {
                            case LotType.Building: Bld(l, den, block); break;
                            case LotType.House: HouseLot(l); break;
                            case LotType.Park: ParkLot(l); break;
                            case LotType.Forest: ForestLot(l, dn); break;
                            case LotType.Meadow: Meadow(l); break;
                            case LotType.Plaza: Plaza(l); break;
                            case LotType.Parking: ParkingLot(l); break;
                            case LotType.Industrial: Industrial(l); break;
                            case LotType.Shop: ShopLot(l, z1); break;
                        }
                    }

                    // Уличная мебель по тротуару
                    Prop(PropKind.Lamp, x0 + 4, z0 + 4); Prop(PropKind.Lamp, x1 - 4, z1 - 4);
                    if (r.Next() < .5f) Prop(PropKind.Hydrant, x1 - 4, z0 + 4);
                    if (r.Next() < .4f) Prop(PropKind.Mailbox, x0 + 4, z1 - 4);
                    if (r.Next() < .25f) Prop(PropKind.PhoneBox, x0 + Ri(20, Mathf.Max(21, (int)bw - 20)), z0 + 4);
                    if (!forb)
                    {
                        for (int n = 0; n < 3; n++)
                            if (r.Next() < .45f)
                                Tree(x0 + Ri(24, Mathf.Max(25, (int)bw - 24)), n == 2 ? z1 - Ri(5, 9) : z0 + Ri(5, 9), r.Next() < .6f ? 0 : 2);
                        if (r.Next() < .35f) Prop(PropKind.Bench, x0 + Ri(20, Mathf.Max(21, (int)bw - 20)), z1 - 4, 0f);
                        if (r.Next() < .4f) Prop(PropKind.Bin, x1 - 4, z0 + Ri(20, Mathf.Max(21, (int)bd - 20)));
                        if (r.Next() < .25f) Prop(PropKind.Bin, x0 + 4, z1 - Ri(20, Mathf.Max(21, (int)bd - 20)));
                        if (bw > 120 && r.Next() < .15f) Prop(PropKind.BusStop, x0 + Ri(40, Mathf.Max(41, (int)bw - 60)), z0 + 4, 0f);   // остановки редко
                    }
                }
        }
    }
}
