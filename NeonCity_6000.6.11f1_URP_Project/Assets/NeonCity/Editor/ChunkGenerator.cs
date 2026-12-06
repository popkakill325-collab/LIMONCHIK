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

            float distribution = NoiseUtil.Vn(x * .1f + 3f, z * .1f + 9f);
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

        void Bld(RectF lot, float density, RectF block, DistrictType district)
        {
            bool tall = district == DistrictType.Downtown || density > .72f;
            bool medium = district == DistrictType.Commercial ||
                          district == DistrictType.Residential || density > .42f;

            int floors;
            switch (district)
            {
                case DistrictType.Downtown:
                    floors = Ri(18, 35);
                    break;
                case DistrictType.Commercial:
                    floors = Ri(3, 10);
                    break;
                case DistrictType.Residential:
                    floors = density > .62f ? Ri(8, 17) : Ri(4, 9);
                    break;
                case DistrictType.Suburban:
                    floors = Ri(2, 4);
                    break;
                default:
                    floors = tall ? Ri(14, 30) : medium ? Ri(4, 12) : Ri(2, 4);
                    break;
            }
            BuildingData building = Building(
                lot,
                floors * FL,
                floors,
                tall,
                tall ? Ri(0, 3) : Ri(0, 4));

            // Магазин ориентируется на ближайшую к границе квартала сторону.
            if (lot.w >= 8.8f && lot.d >= 8.8f && random.Next() < .6f)
            {
                var candidates = new List<int>(4);

                if (lot.z - block.z <= 3.6f) candidates.Add(0);
                if (block.Top - lot.Top <= 3.6f) candidates.Add(1);
                if (lot.x - block.x <= 3.6f) candidates.Add(2);
                if (block.Right - lot.Right <= 3.6f) candidates.Add(3);

                if (candidates.Count > 0)
                {
                    building.storefrontSide = candidates[Ri(0, candidates.Count - 1)];
                    building.storefrontType = Ri(0, 7);
                }
            }
        }

        void HouseLot(RectF lot)
        {
            float houseWidth = Mathf.Min(lot.w - 4.8f, Ri(8, 12));
            float houseDepth = Mathf.Min(lot.d - 4.8f, Ri(6, 9));
            float houseX = lot.x + Ri(2, Mathf.Max(2, (int)(lot.w - houseWidth - 1.6f)));
            float houseZ = lot.z + Ri(2, Mathf.Max(2, (int)(lot.d - houseDepth - 1.6f)));

            BuildingData house = Building(
                new RectF(houseX, houseZ, houseWidth, houseDepth),
                FL,
                1,
                false,
                Ri(0, 4));

            house.house = true;

            if (random.Next() < .8f) Tree(lot.Right - 1.6f, lot.Top - 1.6f);
            if (random.Next() < .6f) Tree(lot.x + 1.6f, lot.z + 1.6f);
        }

        void ParkLot(RectF lot)
        {
            int treeCount = Mathf.FloorToInt(lot.w * lot.d / 28f) + 1;

            for (int n = 0; n < treeCount; n++)
            {
                float x = lot.x + Ri(2, Mathf.Max(2, (int)lot.w - 2));
                float z = lot.z + Ri(2, Mathf.Max(2, (int)lot.d - 2));

                if (Mathf.Abs(x - lot.Center.x) < 1.6f || Mathf.Abs(z - lot.Center.y) < 1.6f)
                    continue;

                Tree(x, z);
            }

            if (random.Next() < .5f) Prop(PropKind.Bench, lot.Center.x + 2f, lot.z + 1.2f);
            if (random.Next() < .5f) Prop(PropKind.Bench, lot.x + 1.2f, lot.Center.y + 2f, 90f);
        }

        void Plaza(RectF lot)
        {
            Prop(PropKind.Planter, lot.Center.x, lot.Center.y, 0f, 0, new Vector3(4.8f, 0.8f, 4.8f));

            Tree(lot.x + 2f, lot.z + 2f);
            Tree(lot.Right - 2f, lot.z + 2f);
            Tree(lot.x + 2f, lot.Top - 2f);
            Tree(lot.Right - 2f, lot.Top - 2f);
        }

        void ParkingLot(RectF lot)
        {
            float[] rows = lot.d > 14f
                ? new[] { lot.z + 1.6f, lot.Top - 5.2f }
                : new[] { lot.z + Mathf.Floor((lot.d - 3.6f) / 0.4f) };

            foreach (float rowZ in rows)
            {
                for (float x = lot.x + 1.2f; x + 2.6f <= lot.Right; x += 2.6f)
                {
                    if (random.Next() < .55f)
                        Prop(PropKind.ParkedCar, x + 1.3f, rowZ + 1.8f, 0f, Ri(0, 4));
                }
            }
        }

        void Industrial(RectF lot)
        {
            float buildingDepth = Mathf.Min(12f, lot.d - 6f);

            Building(
                new RectF(lot.x + 0.8f, lot.z + 0.8f, lot.w - 1.6f, buildingDepth),
                2f * FL,
                2,
                false,
                Ri(0, 4)).industrial = true;

            for (float z = lot.z + buildingDepth + 2.4f; z + 2.2f <= lot.Top - 0.6f; z += 3f)
            {
                for (float x = lot.x + 1.2f; x + 5.6f <= lot.Right - 0.6f; x += 6.4f)
                    Prop(PropKind.Container, x + 2.8f, z + 1.1f, 0f, Ri(0, 3), new Vector3(5.6f, 1.6f, 2.2f));
            }
        }

        void ShopLot(RectF lot)
        {
            float shopWidth = lot.w - 4.8f;
            float shopDepth = Mathf.Min(11.2f, lot.d - 4f);
            var shopRect = new RectF(lot.x + 2.4f, lot.z + 1.6f, shopWidth, shopDepth);

            BuildingData shop = Building(
                shopRect,
                2f * FL,
                2,
                false,
                0);

            shop.shop = true;
            shop.storefrontSide = 1;
            shop.storefrontType = Ri(0, 7);

            // The interaction point belongs to the pedestrian forecourt, just
            // outside the +Z storefront, not inside the adjacent road surface.
            float entranceZ = shopRect.Top + 1.4f;
            data.shopPoints.Add(new Vector3(
                shopRect.Center.x,
                Ground(shopRect.Center.x, entranceZ),
                entranceZ));
        }

        void Meadow(RectF lot)
        {
            int count = Ri(0, Mathf.FloorToInt(lot.w * lot.d / 104f) + 1);

            for (int n = 0; n < count; n++)
            {
                float x = lot.x + Ri(2, Mathf.Max(2, (int)lot.w - 2));
                float z = lot.z + Ri(2, Mathf.Max(2, (int)lot.d - 2));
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
            for (float gridZ = lot.z + 1.6f; gridZ < lot.Top - 1.2f; gridZ += 2.4f)
            {
                for (float gridX = lot.x + 1.6f; gridX < lot.Right - 1.2f; gridX += 2.4f)
                {
                    float x = gridX + (random.Next() - .5f) * 1.8f;
                    float z = gridZ + (random.Next() - .5f) * 1.8f;
                    float roll = random.Next();

                    float pathZ = trailZ + Mathf.Sin((x - lot.x) * .175f + phaseA) * 1.8f;
                    float pathX = trailX + Mathf.Sin((z - lot.z) * .175f + phaseB) * 1.8f;

                    if (Mathf.Abs(z - pathZ) < 2.6f ||
                        Mathf.Abs(x - pathX) < 2.6f ||
                        NoiseUtil.Vn(x * .15f + 5f, z * .15f + 17f) < .25f)
                        continue;

                    float edgeDistance = Mathf.Min(
                        Mathf.Min(x - lot.x, lot.Right - x),
                        Mathf.Min(z - lot.z, lot.Top - z));

                    float noise = NoiseUtil.Vn(x * .06f + 31f, z * .06f + 7f);
                    float probability =
                        Mathf.Min(1f, .6f + .5f * NoiseUtil.Sst(.2f, .6f, noise)) *
                        (.25f + .75f * Mathf.Min(1f, edgeDistance / 6f)) *
                        (.75f + .25f * density);

                    if (roll < probability) Tree(x, z);
                }

                if (++row % 4 == 0)
                    yield return null;
            }
        }

        void Split(RectF lot, int depth, int maxDepth, List<RectF> output)
        {
            if (depth >= maxDepth || (lot.w < 20f && lot.d < 20f) ||
                (depth > 0 && random.Next() < .12f))
            {
                output.Add(lot);
                return;
            }

            if (lot.w >= lot.d)
            {
                int split = Ri(Mathf.FloorToInt(lot.w * .38f), Mathf.FloorToInt(lot.w * .62f));
                if (split < 9 || lot.w - split - 1.2f < 9.2f)
                {
                    output.Add(lot);
                    return;
                }

                Split(new RectF(lot.x, lot.z, split, lot.d), depth + 1, maxDepth, output);
                Split(new RectF(lot.x + split + 1.2f, lot.z, lot.w - split - 1.2f, lot.d), depth + 1, maxDepth, output);
            }
            else
            {
                int split = Ri(Mathf.FloorToInt(lot.d * .38f), Mathf.FloorToInt(lot.d * .62f));
                if (split < 9 || lot.d - split - 1.2f < 9.2f)
                {
                    output.Add(lot);
                    return;
                }

                Split(new RectF(lot.x, lot.z, lot.w, split), depth + 1, maxDepth, output);
                Split(new RectF(lot.x, lot.z + split + 1.2f, lot.w, lot.d - split - 1.2f), depth + 1, maxDepth, output);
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
                if (x >= cx * CH - .1f && x < (cx + 1) * CH - .1f)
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
                if (z >= cz * CH - .1f && z < (cz + 1) * CH - .1f)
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

                    // Large-scale fields define a persistent district identity. Their
                    // frequency is lower than block-level variation so neighboring blocks
                    // form coherent urban areas instead of switching style independently.
                    float densityField = NoiseUtil.Fbm(middleX * .0055f, middleZ * .0055f);
                    float green = NoiseUtil.Vn(middleX * .008f + 3f, middleZ * .008f + 8f);
                    float industrial = NoiseUtil.Vn(middleX * .0065f + 5f, middleZ * .0065f + 1f);
                    float forest = NoiseUtil.Vn(middleX * .007f + 21f, middleZ * .007f + 17f);
                    float districtField = NoiseUtil.Fbm(middleX * .0018f + 41f, middleZ * .0018f - 19f);
                    float districtDetail = NoiseUtil.Vn(middleX * .0032f - 7f, middleZ * .0032f + 53f);

                    DistrictType district;
                    if (green > .79f || forest > .76f)
                        district = DistrictType.GreenBelt;
                    else if (industrial > .77f && densityField < .58f)
                        district = DistrictType.Industrial;
                    else if (districtField > .69f && densityField > .48f)
                        district = DistrictType.Downtown;
                    else if (districtDetail > .62f && densityField > .34f)
                        district = DistrictType.Commercial;
                    else if (densityField < .38f)
                        district = DistrictType.Suburban;
                    else
                        district = DistrictType.Residential;

                    // District identity controls the baseline intensity; local fields
                    // retain variation inside each district.
                    float density = densityField;
                    switch (district)
                    {
                        case DistrictType.Downtown: density = Mathf.Max(density, .64f); break;
                        case DistrictType.Commercial: density = Mathf.Max(density, .48f); break;
                        case DistrictType.Industrial: density = Mathf.Min(density, .49f); break;
                        case DistrictType.Suburban: density = Mathf.Min(density, .43f); break;
                        case DistrictType.GreenBelt: density = Mathf.Min(density, .36f); break;
                    }

                    bool forestBlock =
                        (density < .5f && forest > .5f) ||
                        (density < .34f && forest > .4f);

                    float forestDensity = NoiseUtil.Sst(.46f, .66f, forest) * .5f + .5f;
                    var block = new RectF(x0, z0, blockWidth, blockDepth);

                    data.blocks.Add(new BlockData
                    {
                        rect = block,
                        forest = forestBlock,
                        density = density,
                        district = district
                    });

                    var lots = new List<RectF>();
                    int subdivisionDepth = district == DistrictType.Downtown ? 4
                        : district == DistrictType.Commercial || district == DistrictType.Residential ? 3
                        : 2;
                    Split(
                        new RectF(x0 + 3.2f, z0 + 3.2f, blockWidth - 6.4f, blockDepth - 6.4f),
                        0,
                        subdivisionDepth,
                        lots);

                    foreach (RectF lot in lots)
                    {
                        yield return null;

                        bool nearRoad = Mathf.Abs(lot.Top - (z1 - 3.2f)) < 1.2f;
                        float roll = random.Next();
                        LotType type;

                        // District rules choose land use first; local randomness only
                        // varies parcels inside the district.
                        switch (district)
                        {
                            case DistrictType.Downtown:
                                type = nearRoad && lot.w >= 18f && lot.d >= 14f &&
                                       data.shopPoints.Count < 3 && roll < .16f
                                    ? LotType.Shop
                                    : roll < .78f ? LotType.Building
                                    : roll < .88f ? LotType.Plaza
                                    : roll < .95f ? LotType.Parking
                                    : LotType.Park;
                                break;

                            case DistrictType.Commercial:
                                type = nearRoad && lot.w >= 16f && lot.d >= 14f &&
                                       data.shopPoints.Count < 4 && roll < .34f
                                    ? LotType.Shop
                                    : roll < .66f ? LotType.Building
                                    : roll < .78f ? LotType.Parking
                                    : roll < .89f ? LotType.Plaza
                                    : LotType.Park;
                                break;

                            case DistrictType.Industrial:
                                type = roll < .68f ? LotType.Industrial
                                    : roll < .9f ? LotType.Parking
                                    : LotType.Meadow;
                                break;

                            case DistrictType.GreenBelt:
                                type = forestBlock
                                    ? (roll < .62f ? LotType.Forest : roll < .82f ? LotType.Meadow : LotType.Park)
                                    : (roll < .62f ? LotType.Park : roll < .82f ? LotType.Meadow : LotType.Plaza);
                                break;

                            case DistrictType.Suburban:
                                type = lot.w >= 14f && lot.d >= 12f && roll < .72f
                                    ? LotType.House
                                    : roll < .58f ? LotType.Park
                                    : roll < .78f ? LotType.Meadow
                                    : roll < .9f ? LotType.Parking
                                    : LotType.Building;
                                break;

                            default: // Residential
                                type = nearRoad && lot.w >= 18f && lot.d >= 14f &&
                                       data.shopPoints.Count < 2 && roll < .09f
                                    ? LotType.Shop
                                    : roll < .66f ? LotType.Building
                                    : roll < .78f ? LotType.House
                                    : roll < .88f ? LotType.Park
                                    : roll < .95f ? LotType.Plaza
                                    : LotType.Parking;
                                break;
                        }

                        if (type == LotType.House && (lot.w < 14f || lot.d < 12f))
                            type = LotType.Park;

                        if ((type == LotType.Industrial || type == LotType.Shop) && lot.d < 16f)
                            type = LotType.Parking;

                        data.lots.Add(new LotData { type = type, rect = lot });

                        switch (type)
                        {
                            case LotType.Building:
                                Bld(lot, density, block, district);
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
                                ShopLot(lot);
                                break;
                        }
                    }

                    // Уличная мебель по тротуару.
                    Prop(PropKind.Lamp, x0 + 0.8f, z0 + 0.8f);
                    Prop(PropKind.Lamp, x1 - 0.8f, z1 - 0.8f);

                    if (random.Next() < .5f) Prop(PropKind.Hydrant, x1 - 0.8f, z0 + 0.8f);
                    if (random.Next() < .4f) Prop(PropKind.Mailbox, x0 + 0.8f, z1 - 0.8f);

                    if (random.Next() < .25f)
                        Prop(PropKind.PhoneBox, x0 + Ri(4, Mathf.Max(5, (int)blockWidth - 4)), z0 + 0.8f);

                    if (!forestBlock)
                    {
                        int streetTrees = district == DistrictType.GreenBelt ? 5
                            : district == DistrictType.Residential || district == DistrictType.Suburban ? 4
                            : district == DistrictType.Industrial ? 1 : 2;
                        float treeChance = district == DistrictType.Industrial ? .18f : .45f;

                        for (int n = 0; n < streetTrees; n++)
                        {
                            if (random.Next() < treeChance)
                            {
                                float x = x0 + Ri(5, Mathf.Max(6, (int)blockWidth - 5));
                                float z = n % 2 == 0 ? z0 + Ri(1, 2) : z1 - Ri(1, 2);
                                Tree(x, z, random.Next() < .6f ? 0 : 2);
                            }
                        }

                        float benchChance = district == DistrictType.GreenBelt ? .8f
                            : district == DistrictType.Residential || district == DistrictType.Suburban ? .48f : .2f;
                        if (random.Next() < benchChance)
                            Prop(PropKind.Bench, x0 + Ri(4, Mathf.Max(5, (int)blockWidth - 4)), z1 - 0.8f);

                        if (random.Next() < (district == DistrictType.Commercial ? .65f : .4f))
                            Prop(PropKind.Bin, x1 - 0.8f, z0 + Ri(4, Mathf.Max(5, (int)blockDepth - 4)));

                        if (district == DistrictType.Commercial && blockWidth > 24f && random.Next() < .32f)
                        {
                            float stopX = x0 + Ri(8, Mathf.Max(9, (int)blockWidth - 12));
                            Prop(PropKind.BusStop, stopX, z0 + 0.8f);
                        }
                    }
                }
            }
        }
    }
}