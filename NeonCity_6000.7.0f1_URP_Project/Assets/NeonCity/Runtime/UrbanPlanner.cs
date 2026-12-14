using UnityEngine;

namespace NeonCity
{
    /// <summary>
    /// A deterministic urban land-use plan. Settlement cores, local markets,
    /// freight yards and green-space anchors create persistent neighborhoods
    /// across chunk boundaries without storing a world-sized city graph.
    /// </summary>
    public readonly struct UrbanProfile
    {
        public readonly DistrictType district;
        public readonly float density;
        public readonly float retailDemand;
        public readonly float forestDensity;
        public readonly bool forestBlock;

        public UrbanProfile(
            DistrictType district,
            float density,
            float retailDemand,
            float forestDensity,
            bool forestBlock)
        {
            this.district = district;
            this.density = density;
            this.retailDemand = retailDemand;
            this.forestDensity = forestDensity;
            this.forestBlock = forestBlock;
        }
    }

    public static class UrbanPlanner
    {
        // A 960 m planning cell is much larger than a chunk. Its attractors are
        // sampled from neighboring cells, so the result is independent of load order.
        const int RegionBlocks = 20;
        const float RegionSize = WorldMath.S * RegionBlocks;

        static int RegionSeed(int x, int z, int worldSeed, int salt)
        {
            unchecked
            {
                int hash = worldSeed ^ salt;
                hash = (hash ^ x) * 16777619;
                hash = (hash ^ z) * 16777619;
                hash ^= (int)((uint)hash >> 16);
                return hash;
            }
        }

        static float Influence(float distance, float innerRadius, float outerRadius)
        {
            if (distance <= innerRadius)
                return 1f;
            if (distance >= outerRadius)
                return 0f;
            return 1f - NoiseUtil.Sst(innerRadius, outerRadius, distance);
        }

        static float Distance(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx;
            float dz = az - bz;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static float MajorRoadDistance(float value, bool alongZ, bool highwaysOnly)
        {
            int nearest = Mathf.RoundToInt(value / WorldMath.S);
            int span = highwaysOnly ? 5 : 3;
            float distance = float.PositiveInfinity;

            for (int i = nearest - span; i <= nearest + span; i++)
            {
                RoadClass roadClass = WorldMath.RoadType(i);
                if (roadClass == RoadClass.Local ||
                    (highwaysOnly && roadClass != RoadClass.Highway))
                    continue;

                float position = alongZ ? WorldMath.LnZ(i) : WorldMath.LnX(i);
                distance = Mathf.Min(distance, Mathf.Abs(value - position));
            }

            return distance;
        }

        public static UrbanProfile Evaluate(float x, float z, int worldSeed)
        {
            int regionX = Mathf.FloorToInt(x / RegionSize);
            int regionZ = Mathf.FloorToInt(z / RegionSize);

            float downtown = 0f;
            float retail = 0f;
            float residential = 0f;
            float settlement = 0f;
            float green = 0f;
            float industrial = 0f;

            // Attractors are generated from region coordinates, not from the
            // requesting chunk. Adjacent chunks therefore evaluate identical fields.
            for (int rz = regionZ - 1; rz <= regionZ + 1; rz++)
            {
                for (int rx = regionX - 1; rx <= regionX + 1; rx++)
                {
                    Rng random = new Rng(RegionSeed(rx, rz, worldSeed, unchecked((int)0x51ED270B)));
                    float centerX = (rx + Mathf.Lerp(.30f, .70f, random.Next())) * RegionSize;
                    float centerZ = (rz + Mathf.Lerp(.30f, .70f, random.Next())) * RegionSize;
                    float settlementStrength = Mathf.Lerp(.88f, 1f, random.Next());
                    float centerDistance = Distance(x, z, centerX, centerZ);

                    downtown = Mathf.Max(
                        downtown,
                        Influence(centerDistance, 0f, 112f) * settlementStrength);
                    retail = Mathf.Max(
                        retail,
                        Influence(centerDistance, 72f, 248f) * settlementStrength);
                    residential = Mathf.Max(
                        residential,
                        Influence(centerDistance, 185f, 438f) * settlementStrength);
                    settlement = Mathf.Max(
                        settlement,
                        Influence(centerDistance, 0f, 535f) * settlementStrength);

                    // Secondary markets form recognizable commercial pockets away
                    // from the founding centre instead of appearing as random shop lots.
                    if (random.Next() < .72f)
                    {
                        float angle = random.Next() * Mathf.PI * 2f;
                        float offset = Mathf.Lerp(125f, 235f, random.Next());
                        float marketX = centerX + Mathf.Cos(angle) * offset;
                        float marketZ = centerZ + Mathf.Sin(angle) * offset;
                        float marketInfluence = Influence(
                            Distance(x, z, marketX, marketZ), 18f, 142f) * .9f;
                        retail = Mathf.Max(retail, marketInfluence);
                    }

                    // Freight activity is seeded separately and becomes a district
                    // only when it has reasonable access to a major road.
                    if (random.Next() < .56f)
                    {
                        float industryX = (rx + Mathf.Lerp(.12f, .88f, random.Next())) * RegionSize;
                        float industryZ = (rz + Mathf.Lerp(.12f, .88f, random.Next())) * RegionSize;
                        float industryRadius = Mathf.Lerp(175f, 255f, random.Next());
                        industrial = Mathf.Max(
                            industrial,
                            Influence(Distance(x, z, industryX, industryZ), 0f, industryRadius));
                    }

                    // Green anchors create larger connected park/woodland pockets.
                    if (random.Next() < .68f)
                    {
                        float greenX = (rx + Mathf.Lerp(.12f, .88f, random.Next())) * RegionSize;
                        float greenZ = (rz + Mathf.Lerp(.12f, .88f, random.Next())) * RegionSize;
                        float greenRadius = Mathf.Lerp(155f, 265f, random.Next());
                        green = Mathf.Max(
                            green,
                            Influence(Distance(x, z, greenX, greenZ), 0f, greenRadius));
                    }
                }
            }

            float arterialDistance = Mathf.Min(
                MajorRoadDistance(x, false, false),
                MajorRoadDistance(z, true, false));
            float highwayDistance = Mathf.Min(
                MajorRoadDistance(x, false, true),
                MajorRoadDistance(z, true, true));
            float transportAccess = 1f - NoiseUtil.Sst(6f, 58f, arterialDistance);
            float freightAccess = 1f - NoiseUtil.Sst(8f, 104f, highwayDistance);
            industrial *= .55f + freightAccess * .45f;

            float retailDemand = Mathf.Clamp01(
                Mathf.Max(retail, downtown * .72f) * .76f +
                transportAccess * .24f);

            DistrictType district;
            if (industrial > .55f && freightAccess > .12f)
                district = DistrictType.Industrial;
            else if (green > .76f && settlement < .72f)
                district = DistrictType.GreenBelt;
            else if (downtown > .44f)
                district = DistrictType.Downtown;
            else if (retail > .43f)
                district = DistrictType.Commercial;
            else if (residential > .34f)
                district = DistrictType.Residential;
            else if (green > .52f)
                district = DistrictType.GreenBelt;
            else
                district = DistrictType.Suburban;

            float density = Mathf.Clamp01(
                .12f +
                settlement * .12f +
                residential * .28f +
                retail * .20f +
                downtown * .20f +
                transportAccess * .08f -
                green * .16f -
                industrial * .08f);

            switch (district)
            {
                case DistrictType.Downtown:
                    density = Mathf.Max(density, .66f + downtown * .08f);
                    break;
                case DistrictType.Commercial:
                    density = Mathf.Max(density, .43f + retailDemand * .13f);
                    break;
                case DistrictType.Residential:
                    density = Mathf.Clamp(
                        Mathf.Max(density, .36f + residential * .12f) + retailDemand * .12f,
                        .36f,
                        .68f);
                    break;
                case DistrictType.Industrial:
                    density = Mathf.Min(density, .49f);
                    break;
                case DistrictType.Suburban:
                    density = Mathf.Min(density, .43f);
                    break;
                case DistrictType.GreenBelt:
                    density = Mathf.Min(density, .36f);
                    break;
            }

            float vegetationNoise = NoiseUtil.Vn(x * .007f + 21f, z * .007f + 17f);
            float forestDensity = NoiseUtil.Sst(.46f, .66f, vegetationNoise) * .5f + .5f;
            bool forestBlock = district == DistrictType.GreenBelt &&
                               green > .72f &&
                               vegetationNoise > .38f;

            return new UrbanProfile(
                district,
                density,
                retailDemand,
                forestDensity,
                forestBlock);
        }
    }
}
