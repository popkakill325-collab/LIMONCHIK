using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static NeonCity.WorldMath;

namespace NeonCity
{
    /// <summary>
    /// Генерация данных чанка без GameObject.
    /// Длинная генерация лесных участков разделена на шаги, чтобы стример мог выдерживать бюджет кадра.
    /// </summary>
    public sealed class ChunkGenerator
    {
        const int MaxTrees = 300;

        readonly ChunkData data;
        readonly Rng random;

        public ChunkGenerator(ChunkData chunkData)
        {
            data = chunkData;
            unchecked
            {
                random = new Rng(((data.cx * 73856093) ^ (data.cz * 19349663)) ^ NoiseUtil.Seed);
            }
        }

        int Ri(int min, int max) => random.Range(min, max);

        // ------------------------------------------------------------ small generators

        void Tree(float x, float z, int species = -1)
        {
            if (data.trees.Count >= MaxTrees) return;

            float distribution = NoiseUtil.Vn(x * .02f + 3f, z * .02f + 9f);
            if (species < 0)
                species = distribution < .45f ? 0 : distribution < .75f ? 1 : distribution < .9f ? 2 : 3;

            data.trees.Add(new TreeData
            {
                pos = new Vector3(x, Ground(x, z), z),
                species = species,
                scale = .8f + random.Next() * .65f,
                yaw = random.Next() * 360f
            });
        }

        void Prop(
            PropKind kind,
            float x,
            float z,
            float yaw = 0f,
            int color = 0,
            Vector3? size = null)
        {
            data.props.Add(new PropData
            {
                kind = kind,
                pos = new Vector3(x, Ground(x, z), z),
                yaw = yaw,
                colorIdx = color,
                size = size ?? Vector3.zero
            });
        }

        BuildingData Building(RectF rectangle, float height, int floors, bool tall, int color)
        {
            var building = new BuildingData
            {
                rect = rectangle,
                height = height,
                floors = floors,
                tall = tall,
                colorIdx = color,
                baseY = Ground(rectangle.Center.x, rectangle.Center.y)
            };

            data.buildings.Add(building);
            return building;
        }

        void Bld(RectF lot, float density, RectF block)
        {
            bool tall = density > .6f;
            bool medium = density > .42f;

            int floors = tall ? Ri(14, 30) : medium ? Ri(4, 12) : Ri(2, 4);
            BuildingData building = Building(
                lot,
                floors * FL,
                floors,
                tall,
                tall ? Ri(0, 3) : Ri(0, 4));

            // Магазин ориентируется на ближайшую к границе квартала сторону.
            if (lot.w >= 44f && lot.d >= 44f && random.Next() < .6f)
            {
                var candidates = new List<int>(4);

                if (lot.z - block.z <= 18f) candidates.Add(0);
                if (block.Top - lot.Top <= 18f) candidates.Add(1);
                if (lot.x - block.x <= 18f) candidates.Add(2);
                if (block.Right - lot.Right <= 18f) candidates.Add(3);

                if (candidates.Count > 0)
                {
                    building.storefrontSide = candidates[Ri(0, candidates.Count - 1)];
                    building.storefrontType = Ri(0, 7);
                }
            }
        }

        void HouseLot(RectF lot)
        {
            float houseWidth = Mathf.Min(lot.w - 24f, Ri(40, 58));
            float houseDepth = Mathf.Min(lot.d - 24f, Ri(32, 46));
            float houseX = lot.x + Ri(8, Mathf.Max(8, (int)(lot.w - houseWidth - 8f)));
            float houseZ = lot.z + Ri(8, Mathf.Max(8, (int)(lot.d - houseDepth - 8f)));

            BuildingData house = Building(
                new RectF(houseX, houseZ, houseWidth, houseDepth),
                FL,
                1,
                false,
                Ri(0, 4));

            house.house = true;

            if (random.Next() < .8f) Tree(lot.Right - 8f, lot.Top - 8f);
            if (random.Next() < .6f) Tree(lot.x + 8f, lot.z + 8f);
        }

        void ParkLot(RectF lot)
        {
            int treeCount = Mathf.FloorToInt(lot.w * lot.d / 700f) + 1;

            for (int n = 0; n < treeCount; n++)
            {
                float x = lot.x + Ri(10, Mathf.Max(10, (int)lot.w - 10));
                float z = lot.z + Ri(10, Mathf.Max(10, (int)lot.d - 10));

                if (Mathf.Abs(x - lot.Center.x) < 8f || Mathf.Abs(z - lot.Center.y) < 8f)
                    continue;

                Tree(x, z);
            }

            if (random.Next() < .5f) Prop(PropKind.Bench, lot.Center.x + 10f, lot.z + 6f);
            if (random.Next() < .5f) Prop(PropKind.Bench, lot.x + 6f, lot.Center.y + 10f, 90f);
        }

        void Plaza(RectF lot)
        {
            Prop(PropKind.Planter, lot.Center.x, lot.Center.y, 0f, 0, new Vector3(24f, 4f, 24f));

            Tree(lot.x + 10f, lot.z + 10f);
            Tree(lot.Right - 10f, lot.z + 10f);
            Tree(lot.x + 10f, lot.Top - 10f);
            Tree(lot.Right - 10f, lot.Top - 10f);
        }

        void ParkingLot(RectF lot)
        {
            float[] rows = lot.d > 70f
                ? new[] { lot.z + 8f, lot.Top - 26f }
                : new[] { lot.z + Mathf.Floor((lot.d - 18f) / 2f) };

            foreach (float rowZ in rows)
            {
                for (float x = lot.x + 6f; x + 13f <= lot.Right; x += 13f)
                {
                    if (random.Next() < .55f)
                        Prop(PropKind.ParkedCar, x + 6.5f, rowZ + 9f, 0f, Ri(0, 4));
                }
            }
        }

        void Industrial(RectF lot)
        {
            float buildingDepth = Mathf.Min(60f, lot.d - 30f);

            Building(
                new RectF(lot.x + 4f, lot.z + 4f, lot.w - 8f, buildingDepth),
                2f * FL,
                2,
                false,
                Ri(0, 4)).industrial = true;

            for (float z = lot.z + buildingDepth + 12f; z + 11f <= lot.Top - 3f; z += 15f)
            {
                for (float x = lot.x + 6f; x + 28f <= lot.Right - 3f; x += 32f)
                    Prop(PropKind.Container, x + 14f, z + 5.5f, 0f, Ri(0, 3), new Vector3(28f, 8f, 11f));
            }
        }

        void ShopLot(RectF lot, float roadEdgeZ)
        {
            float shopWidth = lot.w - 24f;
            float shopDepth = Mathf.Min(56f, lot.d - 20f);

            BuildingData shop = Building(
                new RectF(lot.x + 12f, lot.z + 8f, shopWidth, shopDepth),
                20f,
                2,
                false,
                0);

            shop.shop = true;
            shop.storefrontSide = 1;
            shop.storefrontType = Ri(0, 7);

            data.shopPoints.Add(new Vector3(
                lot.Center.x,
                Ground(lot.Center.x, roadEdgeZ + 12f),
                roadEdgeZ + 12f));
        }

        void Meadow(RectF lot)
        {
            int count = Ri(0, Mathf.FloorToInt(lot.w * lot.d / 2600f) + 1);

            for (int n = 0; n < count; n++)
            {
                float x = lot.x + Ri(10, Mathf.Max(10, (int)lot.w - 10));
                float z = lot.z + Ri(10, Mathf.Max(10, (int)lot.d - 10));
                Tree(x, z);
            }
        }

        /// <summary>Лес с шумовыми просеками. Обрабатывает несколько рядов за один шаг итератора.</summary>
        IEnumerator ForestLot(RectF lot, float density)
        {
            float trailZ = lot.z + lot.d * (.3f + .4f * random.Next());
            float trailX = lot.x + lot.w * (.3f + .4f * random.Next());
            float phaseA = random.Next() * 6.28f;
            float phaseB = random.Next() * 6.28f;

            int row = 0;
            for (float gridZ = lot.z + 8f; gridZ < lot.Top - 6f; gridZ += 12f)
            {
                for (float gridX = lot.x + 8f; gridX < lot.Right - 6f; gridX += 12f)
                {
                    float x = gridX + (random.Next() - .5f) * 9f;
                    float z = gridZ + (random.Next() - .5f) * 9f;
                    float roll = random.Next();

                    float pathZ = trailZ + Mathf.Sin((x - lot.x) * .035f + phaseA) * 9f;
                    float pathX = trailX + Mathf.Sin((z - lot.z) * .035f + phaseB) * 9f;

                    if (Mathf.Abs(z - pathZ) < 13f ||
                        Mathf.Abs(x - pathX) < 13f ||
                        NoiseUtil.Vn(x * .03f + 5f, z * .03f + 17f) < .25f)
                        continue;

                    float edgeDistance = Mathf.Min(
                        Mathf.Min(x - lot.x, lot.Right - x),
                        Mathf.Min(z - lot.z, lot.Top - z));

                    float noise = NoiseUtil.Vn(x * .012f + 31f, z * .012f + 7f);
                    float probability =
                        Mathf.Min(1f, .6f + .5f * NoiseUtil.Sst(.2f, .6f, noise)) *
                        (.25f + .75f * Mathf.Min(1f, edgeDistance / 30f)) *
                        (.75f + .25f * density);

                    if (roll < probability) Tree(x, z);
                }

                if (++row % 4 == 0)
                    yield return null;
            }
        }

        void Split(RectF lot, int depth, List<RectF> output)
        {
            if (depth >= 3 || (lot.w < 100f && lot.d < 100f) ||
                (depth > 0 && random.Next() < .12f))
            {
                output.Add(lot);
                return;
            }

            if (lot.w >= lot.d)
            {
                int split = Ri(Mathf.FloorToInt(lot.w * .38f), Mathf.FloorToInt(lot.w * .62f));
                if (split < 46 || lot.w - split - 6f < 46f)
                {
                    output.Add(lot);
                    return;
                }

                Split(new RectF(lot.x, lot.z, split, lot.d), depth + 1, output);
                Split(new RectF(lot.x + split + 6f, lot.z, lot.w - split - 6f, lot.d), depth + 1, output);
            }
            else
            {
                int split = Ri(Mathf.FloorToInt(lot.d * .38f), Mathf.FloorToInt(lot.d * .62f));
                if (split < 46 || lot.d - split - 6f < 46f)
                {
                    output.Add(lot);
                    return;
                }

                Split(new RectF(lot.x, lot.z, lot.w, split), depth + 1, output);
                Split(new RectF(lot.x, lot.z + split + 6f, lot.w, lot.d - split - 6f), depth + 1, output);
            }
        }

        // ------------------------------------------------------------ main pass

        public IEnumerator Run()
        {
            int cx = data.cx;
            int cz = data.cz;

            // Каждая дорога создаётся одним владельцем чанка; её сегмент тянется до границ чанка.
            for (int k = cx * 2 - 2; k <= cx * 2 + 4; k++)
            {
                float x = LnX(k);
                if (x >= cx * CH - .5f && x < (cx + 1) * CH - .5f)
                {
                    data.roads.Add(new RoadLine
                    {
                        alongZ = true,
                        pos = x,
                        halfW = Rw(k),
                        highway = IsHw(k),
                        index = k,
                        from = cz * CH,
                        to = (cz + 1) * CH
                    });
                }
            }

            for (int k = cz * 2 - 2; k <= cz * 2 + 4; k++)
            {
                float z = LnZ(k);
                if (z >= cz * CH - .5f && z < (cz + 1) * CH - .5f)
                {
                    data.roads.Add(new RoadLine
                    {
                        alongZ = false,
                        pos = z,
                        halfW = Rw(k),
                        highway = IsHw(k),
                        index = k,
                        from = cx * CH,
                        to = (cx + 1) * CH
                    });
                }
            }

            yield return null;

            for (int i = 2 * cx; i < 2 * cx + 2; i++)
            {
                for (int j = 2 * cz; j < 2 * cz + 2; j++)
                {
                    float x0 = LnX(i) + Rw(i);
                    float x1 = LnX(i + 1) - Rw(i + 1);
                    float z0 = LnZ(j) + Rw(j);
                    float z1 = LnZ(j + 1) - Rw(j + 1);

                    float blockWidth = x1 - x0;
                    float blockDepth = z1 - z0;
                    float middleX = (x0 + x1) * .5f;
                    float middleZ = (z0 + z1) * .5f;

                    float density = NoiseUtil.Fbm(middleX * .0011f, middleZ * .0011f);
                    float green = NoiseUtil.Vn(middleX * .0016f + 3f, middleZ * .0016f + 8f);
                    float industrial = NoiseUtil.Vn(middleX * .0013f + 5f, middleZ * .0013f + 1f);
                    float forest = NoiseUtil.Vn(middleX * .0014f + 21f, middleZ * .0014f + 17f);

                    bool forestBlock =
                        (density < .5f && forest > .5f) ||
                        (density < .34f && forest > .4f);

                    float forestDensity = NoiseUtil.Sst(.46f, .66f, forest) * .5f + .5f;
                    var block = new RectF(x0, z0, blockWidth, blockDepth);

                    data.blocks.Add(new BlockData
                    {
                        rect = block,
                        forest = forestBlock,
                        density = density
                    });

                    var lots = new List<RectF>();
                    Split(new RectF(x0 + 16f, z0 + 16f, blockWidth - 32f, blockDepth - 32f), 0, lots);

                    foreach (RectF lot in lots)
                    {
                        yield return null;

                        bool nearRoad = Mathf.Abs(lot.Top - (z1 - 16f)) < 6f;
                        float roll = random.Next();
                        LotType type;

                        if (green > .78f)
                            type = roll < .7f ? LotType.Park : LotType.Plaza;
                        else if (forestBlock)
                            type = roll < .82f ? LotType.Forest : roll < .92f ? LotType.Meadow : LotType.Park;
                        else if (density < .34f && roll < .45f)
                            type = LotType.Meadow;
                        else if (industrial > .75f && density < .5f)
                            type = roll < .6f ? LotType.Industrial : LotType.Parking;
                        else if (nearRoad && lot.w >= 100f && density > .3f &&
                                 data.shopPoints.Count < 2 && roll < .2f)
                            type = LotType.Shop;
                        else if (density > .6f)
                            type = roll < .86f ? LotType.Building : roll < .93f ? LotType.Plaza : LotType.Park;
                        else if (density > .42f)
                            type = roll < .55f ? LotType.Building :
                                   roll < .68f ? LotType.Park :
                                   roll < .76f ? LotType.Plaza :
                                   roll < .88f ? LotType.Parking : LotType.Industrial;
                        else
                            type = lot.w >= 70f && lot.d >= 60f && roll < .65f
                                ? LotType.House
                                : roll < .78f ? LotType.Park :
                                  roll < .88f ? LotType.Parking : LotType.Building;

                        if (type == LotType.House && (lot.w < 70f || lot.d < 60f))
                            type = LotType.Park;

                        if ((type == LotType.Industrial || type == LotType.Shop) && lot.d < 80f)
                            type = LotType.Parking;

                        data.lots.Add(new LotData { type = type, rect = lot });

                        switch (type)
                        {
                            case LotType.Building:
                                Bld(lot, density, block);
                                break;

                            case LotType.House:
                                HouseLot(lot);
                                break;

                            case LotType.Park:
                                ParkLot(lot);
                                break;

                            case LotType.Forest:
                                IEnumerator forestRoutine = ForestLot(lot, forestDensity);
                                while (forestRoutine.MoveNext())
                                    yield return forestRoutine.Current;
                                break;

                            case LotType.Meadow:
                                Meadow(lot);
                                break;

                            case LotType.Plaza:
                                Plaza(lot);
                                break;

                            case LotType.Parking:
                                ParkingLot(lot);
                                break;

                            case LotType.Industrial:
                                Industrial(lot);
                                break;

                            case LotType.Shop:
                                ShopLot(lot, z1);
                                break;
                        }
                    }

                    // Уличная мебель по тротуару.
                    Prop(PropKind.Lamp, x0 + 4f, z0 + 4f);
                    Prop(PropKind.Lamp, x1 - 4f, z1 - 4f);

                    if (random.Next() < .5f) Prop(PropKind.Hydrant, x1 - 4f, z0 + 4f);
                    if (random.Next() < .4f) Prop(PropKind.Mailbox, x0 + 4f, z1 - 4f);

                    if (random.Next() < .25f)
                        Prop(PropKind.PhoneBox, x0 + Ri(20, Mathf.Max(21, (int)blockWidth - 20)), z0 + 4f);

                    if (!forestBlock)
                    {
                        for (int n = 0; n < 3; n++)
                        {
                            if (random.Next() < .45f)
                            {
                                float x = x0 + Ri(24, Mathf.Max(25, (int)blockWidth - 24));
                                float z = n == 2 ? z1 - Ri(5, 9) : z0 + Ri(5, 9);
                                Tree(x, z, random.Next() < .6f ? 0 : 2);
                            }
                        }

                        if (random.Next() < .35f)
                            Prop(PropKind.Bench, x0 + Ri(20, Mathf.Max(21, (int)blockWidth - 20)), z1 - 4f);

                        if (random.Next() < .4f)
                            Prop(PropKind.Bin, x1 - 4f, z0 + Ri(20, Mathf.Max(21, (int)blockDepth - 20)));

                        if (random.Next() < .25f)
                            Prop(PropKind.Bin, x0 + 4f, z1 - Ri(20, Mathf.Max(21, (int)blockDepth - 20)));

                        if (blockWidth > 120f && random.Next() < .15f)
                        {
                            float stopX = x0 + Ri(40, Mathf.Max(41, (int)blockWidth - 60));
                            Prop(PropKind.BusStop, stopX, z0 + 4f);
                        }
                    }
                }
            }
        }
    }
}