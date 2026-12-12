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
        Rng random;
        DistrictType currentDistrict;

        public ChunkGenerator(ChunkData chunkData)
        {
            data = chunkData;
            unchecked
            {
                random = new Rng(((data.cx * 73856093) ^ (data.cz * 19349663)) ^ NoiseUtil.Seed);
            }
        }

        int Ri(int min, int max) => random.Range(min, max);

        static int BlockSeed(int blockX, int blockZ)
        {
            unchecked
            {
                // A stable independent stream per world block. Adding objects to one
                // block cannot shift random choices in any other block or chunk.
                int seed = NoiseUtil.Seed ^ (int)0x9E3779B9;
                seed = (seed ^ blockX) * 16777619;
                seed = (seed ^ blockZ) * 16777619;
                seed ^= (int)((uint)seed >> 16);
                return seed;
            }
        }

        static int LotSeed(int blockX, int blockZ, RectF lot)
        {
            unchecked
            {
                int seed = BlockSeed(blockX, blockZ);
                seed = (seed ^ Mathf.RoundToInt(lot.x * 16f)) * 16777619;
                seed = (seed ^ Mathf.RoundToInt(lot.z * 16f)) * 16777619;
                seed = (seed ^ Mathf.RoundToInt(lot.w * 16f)) * 16777619;
                seed = (seed ^ Mathf.RoundToInt(lot.d * 16f)) * 16777619;
                seed ^= (int)((uint)seed >> 16);
                return seed;
            }
        }

        static int StreetFurnitureSeed(int blockX, int blockZ)
        {
            unchecked { return BlockSeed(blockX, blockZ) ^ (int)0x6A09E667; }
        }

        // ------------------------------------------------------------ small generators

        int AssetVariantIndex(float x, float z)
        {
            unchecked
            {
                int hash = data.worldSeed;
                hash = (hash * 397) ^ Mathf.RoundToInt(x * 10f);
                hash = (hash * 397) ^ Mathf.RoundToInt(z * 10f);
                return hash & int.MaxValue;
            }
        }

        void Tree(float x, float z, int species = -1)
        {
            if (data.trees.Count >= MaxTrees) return;

            float distribution = NoiseUtil.Vn(x * .1f + 3f, z * .1f + 9f);
            float scaleMin;
            float scaleMax;

            if (species < 0)
            {
                switch (currentDistrict)
                {
                    case DistrictType.Downtown:
                        species = distribution < .76f ? 0 : 1;
                        scaleMin = .68f;
                        scaleMax = 1.02f;
                        break;

                    case DistrictType.Commercial:
                        species = distribution < .68f ? 0 : distribution < .92f ? 1 : 2;
                        scaleMin = .7f;
                        scaleMax = 1.08f;
                        break;

                    case DistrictType.Industrial:
                        species = distribution < .78f ? 0 : 2;
                        scaleMin = .72f;
                        scaleMax = 1.06f;
                        break;

                    case DistrictType.GreenBelt:
                        species = distribution < .24f ? 1
                            : distribution < .62f ? 2
                            : distribution < .91f ? 3 : 0;
                        scaleMin = 1f;
                        scaleMax = 1.48f;
                        break;

                    case DistrictType.Suburban:
                        species = distribution < .2f ? 1
                            : distribution < .68f ? 2 : 3;
                        scaleMin = .92f;
                        scaleMax = 1.38f;
                        break;

                    default:
                        species = distribution < .34f ? 0
                            : distribution < .72f ? 1
                            : distribution < .92f ? 2 : 3;
                        scaleMin = .82f;
                        scaleMax = 1.3f;
                        break;
                }
            }
            else
            {
                scaleMin = currentDistrict == DistrictType.GreenBelt ? 1f : .8f;
                scaleMax = currentDistrict == DistrictType.GreenBelt ? 1.48f : 1.3f;
            }

            data.trees.Add(new TreeData
            {
                pos = new Vector3(x, Ground(x, z), z),
                species = species,
                variantIdx = AssetVariantIndex(x, z),
                scale = Mathf.Lerp(scaleMin, scaleMax, random.Next()),
                yaw = random.Next() * 360f,
                district = currentDistrict
            });
        }

        void Prop(
            PropKind kind,
            float x,
            float z,
            float yaw = 0f,
            Vector3? size = null)
        {
            data.props.Add(new PropData
            {
                kind = kind,
                pos = new Vector3(x, Ground(x, z), z),
                yaw = yaw,
                variantIdx = AssetVariantIndex(x, z),
                size = size ?? Vector3.zero,
                district = currentDistrict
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
                assetVariantIndex = AssetVariantIndex(rectangle.Center.x, rectangle.Center.y),
                baseY = Ground(rectangle.Center.x, rectangle.Center.y),
                district = currentDistrict
            };

            data.buildings.Add(building);
            return building;
        }

        int FrontageSide(RectF lot, RectF block)
        {
            // 0/1 = south/north, 2/3 = west/east. The 3.6 m threshold
            // matches the street setback used by the parcel subdivision.
            float nearest = 3.6f;
            int side = -1;

            float distance = lot.z - block.z;
            if (distance <= nearest) { nearest = distance; side = 0; }

            distance = block.Top - lot.Top;
            if (distance < nearest) { nearest = distance; side = 1; }

            distance = lot.x - block.x;
            if (distance < nearest) { nearest = distance; side = 2; }

            distance = block.Right - lot.Right;
            if (distance < nearest) { side = 3; }

            return side;
        }

        void Bld(RectF lot, float density, RectF block, DistrictType district)
        {
            // Pool choice and floor range must describe the same authored families.
            // Previously Downtown was always tall, while Commercial and Suburban could
            // never reach their tall pools because their district density was clamped.
            bool tall =
                (district == DistrictType.Downtown && density > .72f) ||
                (district == DistrictType.Commercial && density > .55f) ||
                (district == DistrictType.Residential && density > .62f) ||
                (district == DistrictType.Suburban && density > .36f);

            int floors;
            switch (district)
            {
                case DistrictType.Downtown:
                    floors = tall ? Ri(6, 25) : Ri(2, 6);
                    break;
                case DistrictType.Commercial:
                    floors = tall ? Ri(6, 11) : Ri(2, 4);
                    break;
                case DistrictType.Residential:
                    floors = tall ? Ri(6, 11) : Ri(2, 6);
                    break;
                case DistrictType.Suburban:
                    floors = tall ? Ri(4, 6) : Ri(2, 4);
                    break;
                default:
                    floors = Ri(2, 4);
                    break;
            }
            BuildingData building = Building(
                lot,
                floors * FL,
                floors,
                tall,
                tall ? Ri(0, 3) : Ri(0, 4));

            int frontageSide = FrontageSide(lot, block);
            if (lot.w >= 8.8f && lot.d >= 8.8f &&
                frontageSide >= 0 && random.Next() < .6f)
            {
                building.storefrontSide = frontageSide;
                building.storefrontType = Ri(0, 7);
            }
        }

        void HouseLot(RectF lot)
        {
            // The parcel is a placement envelope, not a scale target. The selected
            // house keeps its authored dimensions and is centred inside this envelope.
            BuildingData house = Building(lot, FL, 1, false, Ri(0, 4));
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

            int coverCount = Mathf.Clamp(Mathf.FloorToInt(lot.w * lot.d / 150f), 2, 8);
            for (int n = 0; n < coverCount; n++)
            {
                float x = lot.x + 1.5f + random.Next() * Mathf.Max(0.1f, lot.w - 3f);
                float z = lot.z + 1.5f + random.Next() * Mathf.Max(0.1f, lot.d - 3f);
                Prop(PropKind.GroundCover, x, z, random.Next() * 360f);
            }
        }

        void Plaza(RectF lot)
        {
            if (lot.w >= 13f && lot.d >= 13f)
            {
                // A planted island and seating replace the unsupported fountain placeholder.
                Prop(PropKind.Planter, lot.Center.x, lot.Center.y, 0f);

                if (lot.w >= 18f && lot.d >= 18f)
                {
                    Prop(PropKind.Bench, lot.Center.x - 4f, lot.Center.y - 3.8f, 0f);
                    Prop(PropKind.Bench, lot.Center.x + 4f, lot.Center.y + 3.8f, 180f);
                }
            }
            else
            {
                Prop(PropKind.Planter, lot.Center.x, lot.Center.y, 0f);
            }

            Tree(lot.x + 2f, lot.z + 2f);
            Tree(lot.Right - 2f, lot.z + 2f);
            Tree(lot.x + 2f, lot.Top - 2f);
            Tree(lot.Right - 2f, lot.Top - 2f);
        }

        void ParkingLot(RectF lot)
        {
            if (lot.w >= lot.d)
            {
                float[] rows = lot.d > 14f
                    ? new[] { lot.z + 1.6f, lot.Top - 5.2f }
                    : new[] { lot.z + Mathf.Max(0f, (lot.d - 3.6f) * 0.5f) };

                foreach (float rowZ in rows)
                {
                    for (float x = lot.x + 1.2f; x + 2.6f <= lot.Right; x += 2.6f)
                    {
                        if (random.Next() < .55f)
                            Prop(PropKind.ParkedCar, x + 1.3f, rowZ + 1.8f, 0f);
                    }
                }
            }
            else
            {
                float[] columns = lot.w > 14f
                    ? new[] { lot.x + 1.6f, lot.Right - 5.2f }
                    : new[] { lot.x + Mathf.Max(0f, (lot.w - 3.6f) * 0.5f) };

                foreach (float columnX in columns)
                {
                    for (float z = lot.z + 1.2f; z + 2.6f <= lot.Top; z += 2.6f)
                    {
                        if (random.Next() < .55f)
                            Prop(PropKind.ParkedCar, columnX + 1.8f, z + 1.3f, 90f);
                    }
                }
            }
        }

        void Industrial(RectF lot)
        {
            // The warehouse is placed in its authored footprint; the remaining lot
            // stays available for loading lanes and industrial props.
            const float warehouseWidth = 17.2f;
            const float warehouseDepth = 12.88f;
            float buildingDepth = Mathf.Min(warehouseDepth, lot.d - 6f);
            float buildingWidth = Mathf.Min(warehouseWidth, lot.w - 1.6f);

            Building(
                new RectF(lot.x + (lot.w - buildingWidth) * 0.5f,
                          lot.z + 0.8f,
                          buildingWidth,
                          buildingDepth),
                2f * FL,
                2,
                false,
                Ri(0, 4)).industrial = true;

            for (float z = lot.z + buildingDepth + 2.4f; z + 2.2f <= lot.Top - 0.6f; z += 3f)
            {
                for (float x = lot.x + 1.2f; x + 5.6f <= lot.Right - 0.6f; x += 6.4f)
                    Prop(PropKind.Container, x + 2.8f, z + 1.1f, 0f, new Vector3(5.6f, 1.6f, 2.2f));
            }

            if (lot.w >= 14f && lot.d >= 16f)
            {
                // Construction-yard detail: keep small site equipment near the lot edge,
                // away from the warehouse footprint and container lanes.
                Prop(PropKind.Worksite, lot.x + 2.2f, lot.Top - 2.2f, 90f);
                if (random.Next() < .7f)
                    Prop(PropKind.Worksite, lot.Right - 2.2f, lot.z + buildingDepth + 2.1f, 0f);
            }
        }

        void ShopLot(RectF lot, int frontageSide)
        {
            bool alongX = frontageSide < 2;
            float streetWidth = alongX ? lot.w : lot.d;
            float depthAcrossStreet = alongX ? lot.d : lot.w;
            float shopWidth = streetWidth - 4.8f;
            float shopDepth = Mathf.Min(11.2f, depthAcrossStreet - 4f);

            RectF shopRect;
            switch (frontageSide)
            {
                case 0: // South: entrance faces -Z.
                    shopRect = new RectF(lot.x + 2.4f, lot.z + 1.6f, shopWidth, shopDepth);
                    break;
                case 1: // North: entrance faces +Z.
                    shopRect = new RectF(lot.x + 2.4f, lot.Top - 1.6f - shopDepth, shopWidth, shopDepth);
                    break;
                case 2: // West: entrance faces -X.
                    shopRect = new RectF(lot.x + 1.6f, lot.z + 2.4f, shopDepth, shopWidth);
                    break;
                default: // East: entrance faces +X.
                    shopRect = new RectF(lot.Right - 1.6f - shopDepth, lot.z + 2.4f, shopDepth, shopWidth);
                    break;
            }

            BuildingData shop = Building(shopRect, 2f * FL, 2, false, 0);
            shop.shop = true;
            shop.storefrontSide = frontageSide;
            shop.storefrontType = Ri(0, 7);

            // Keep the interaction point just outside the active facade, on the
            // lot's pedestrian surface rather than on the carriageway.
            Vector2 center = shopRect.Center;
            float entranceX = center.x;
            float entranceZ = center.y;
            switch (frontageSide)
            {
                case 0: entranceZ = shopRect.z - 1.4f; break;
                case 1: entranceZ = shopRect.Top + 1.4f; break;
                case 2: entranceX = shopRect.x - 1.4f; break;
                case 3: entranceX = shopRect.Right + 1.4f; break;
            }

            Vector3 approachDirection;
            switch (frontageSide)
            {
                case 0: approachDirection = Vector3.forward; break; // South entrance.
                case 1: approachDirection = Vector3.back; break;    // North entrance.
                case 2: approachDirection = Vector3.right; break;  // West entrance.
                default: approachDirection = Vector3.left; break;  // East entrance.
            }

            data.AddShopPoint(
                new Vector3(entranceX, Ground(entranceX, entranceZ), entranceZ),
                shop.storefrontType,
                shop.district,
                approachDirection);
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

            int coverCount = Mathf.Clamp(Mathf.FloorToInt(lot.w * lot.d / 55f), 3, 18);
            for (int n = 0; n < coverCount; n++)
            {
                float x = lot.x + 1f + random.Next() * Mathf.Max(.1f, lot.w - 2f);
                float z = lot.z + 1f + random.Next() * Mathf.Max(.1f, lot.d - 2f);
                Prop(PropKind.GroundCover, x, z, random.Next() * 360f);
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

                    if (roll < probability)
                    {
                        Tree(x, z);
                    }
                    else if (roll < probability + .12f)
                    {
                        Prop(PropKind.GroundCover, x, z, random.Next() * 360f);
                    }
                }

                if (++row % 4 == 0)
                    yield return null;
            }
        }

        void Split(RectF lot, int depth, int maxDepth, List<RectF> output)
        {
            // Use a mixed parcel rhythm: some full blocks for towers, long lots
            // for 20–22 m apartment footprints, and smaller 17 m lots for shops,
            // offices and houses. Do not recursively fragment below authored scale.
            if (depth >= maxDepth ||
                lot.w < 17f || lot.d < 17f ||
                (depth == 0 && lot.w >= 32f && lot.d >= 32f && random.Next() < .15f) ||
                (depth > 0 && random.Next() < .55f))
            {
                output.Add(lot);
                return;
            }

            if (lot.w >= lot.d)
            {
                int split = Ri(Mathf.FloorToInt(lot.w * .44f), Mathf.FloorToInt(lot.w * .56f));
                if (split < 17 || lot.w - split - 1.2f < 17f)
                {
                    output.Add(lot);
                    return;
                }

                Split(new RectF(lot.x, lot.z, split, lot.d), depth + 1, maxDepth, output);
                Split(new RectF(lot.x + split + 1.2f, lot.z, lot.w - split - 1.2f, lot.d), depth + 1, maxDepth, output);
            }
            else
            {
                int split = Ri(Mathf.FloorToInt(lot.d * .44f), Mathf.FloorToInt(lot.d * .56f));
                if (split < 17 || lot.d - split - 1.2f < 17f)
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
                        roadClass = RoadType(k),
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
                        roadClass = RoadType(k),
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
                    random = new Rng(BlockSeed(i, j));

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

                    currentDistrict = district;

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
                    // Parcels must remain large enough for the authored JapaneseTown footprints.
                    // Deep recursive splitting produced 8-10 m lots, then BuildBuilding
                    // rejected every real building that could not fit without scaling.
                    int subdivisionDepth = district == DistrictType.GreenBelt ? 1 : 2;
                    Split(
                        new RectF(x0 + 3.2f, z0 + 3.2f, blockWidth - 6.4f, blockDepth - 6.4f),
                        0,
                        subdivisionDepth,
                        lots);

                    foreach (RectF lot in lots)
                    {
                        yield return null;

                        // Each parcel owns its random stream. Content changes in one
                        // lot cannot reorder building/tree/prop choices in its neighbors.
                        random = new Rng(LotSeed(i, j, lot));

                        int frontageSide = FrontageSide(lot, block);
                        bool nearRoad = frontageSide >= 0;
                        float roll = random.Next();
                        LotType type;

                        // District rules choose land use first; local randomness only
                        // varies parcels inside the district.
                        switch (district)
                        {
                            case DistrictType.Downtown:
                                type = nearRoad && lot.w >= 16f && lot.d >= 16f &&
                                       data.shops.Count < 3 && roll < .12f
                                    ? LotType.Shop
                                    : roll < .88f ? LotType.Building
                                    : roll < .93f ? LotType.Plaza
                                    : roll < .99f ? LotType.Park
                                    : LotType.Parking;
                                break;

                            case DistrictType.Commercial:
                                type = nearRoad && lot.w >= 16f && lot.d >= 14f &&
                                       data.shops.Count < 4 && roll < .22f
                                    ? LotType.Shop
                                    : roll < .88f ? LotType.Building
                                    : roll < .92f ? LotType.Plaza
                                    : roll < .99f ? LotType.Park
                                    : LotType.Parking;
                                break;

                            case DistrictType.Industrial:
                                type = lot.w >= 18f && lot.d >= 14f && roll < .84f
                                    ? LotType.Industrial
                                    : roll < .98f ? LotType.Meadow
                                    : LotType.Parking;
                                break;

                            case DistrictType.GreenBelt:
                                type = forestBlock
                                    ? (roll < .62f ? LotType.Forest : roll < .82f ? LotType.Meadow : LotType.Park)
                                    : (roll < .62f ? LotType.Park : roll < .82f ? LotType.Meadow : LotType.Plaza);
                                break;

                            case DistrictType.Suburban:
                                type = lot.w >= 14f && lot.d >= 12f && roll < .58f
                                    ? LotType.House
                                    : roll < .75f ? LotType.Building
                                    : roll < .85f ? LotType.Park
                                    : roll < .98f ? LotType.Meadow
                                    : LotType.Parking;
                                break;

                            default: // Residential
                                type = nearRoad && lot.w >= 16f && lot.d >= 14f &&
                                       data.shops.Count < 2 && roll < .07f
                                    ? LotType.Shop
                                    : roll < .88f ? LotType.Building
                                    : roll < .95f ? LotType.House
                                    : roll < .98f ? LotType.Park
                                    : roll < .995f ? LotType.Plaza
                                    : LotType.Parking;
                                break;
                        }

                        if (type == LotType.House && (lot.w < 14f || lot.d < 12f))
                            type = LotType.Building;

                        if (type == LotType.Industrial && (lot.w < 18f || lot.d < 14f))
                            type = LotType.Meadow;

                        if (type == LotType.Shop &&
                            (frontageSide < 0 || (frontageSide < 2 ? lot.d : lot.w) < 16f))
                            type = LotType.Building;

                        data.lots.Add(new LotData { type = type, rect = lot, district = district });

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
                                ShopLot(lot, frontageSide);
                                break;
                        }
                    }

                    // Street furniture uses a separate block stream, independent
                    // from parcel contents and parcel iteration order.
                    random = new Rng(StreetFurnitureSeed(i, j));

                    // Street furniture follows the district's public-space character.
                    // Dense centres and commercial blocks receive more lighting and
                    // public-service props; residential streets retain quieter edges.
                    Prop(PropKind.Lamp, x0 + 0.8f, z0 + 0.8f);
                    Prop(PropKind.Lamp, x1 - 0.8f, z1 - 0.8f);

                    if (district == DistrictType.Downtown || district == DistrictType.Commercial)
                    {
                        if (random.Next() < .72f)
                            Prop(PropKind.Lamp, x0 + 0.8f, z1 - 0.8f);
                        if (random.Next() < .72f)
                            Prop(PropKind.Lamp, x1 - 0.8f, z0 + 0.8f);
                    }

                    float hydrantChance = district == DistrictType.Industrial ? .62f
                        : district == DistrictType.Downtown || district == DistrictType.Commercial ? .48f : .32f;
                    if (random.Next() < hydrantChance)
                        Prop(PropKind.Hydrant, x1 - 0.8f, z0 + 0.8f);

                    float mailboxChance = district == DistrictType.Residential || district == DistrictType.Suburban ? .62f
                        : district == DistrictType.Commercial ? .16f : .28f;
                    if (random.Next() < mailboxChance)
                        Prop(PropKind.Mailbox, x0 + 0.8f, z1 - 0.8f);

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