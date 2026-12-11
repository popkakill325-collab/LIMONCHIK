#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using Unity.Profiling;
#endif
using UnityEngine;
namespace NeonCity
{
    /// <summary>Единая метрическая система координат мира. 1 Unity unit = 1 метр.</summary>
    public static class WorldMath
    {
        /// <summary>
        /// Exact nearest-road sample for one axis. Grid generation reuses these
        /// samples across rows/columns because the road coordinate depends on one axis only.
        /// </summary>
        public readonly struct RoadSample
        {
            public readonly int index;
            public readonly float position;

            public RoadSample(int index, float position)
            {
                this.index = index;
                this.position = position;
            }
        }

        public static RoadSample SampleRoadX(float x)
        {
            int index = Near(x, false, out float position);
            return new RoadSample(index, position);
        }

        public static RoadSample SampleRoadZ(float z)
        {
            int index = Near(z, true, out float position);
            return new RoadSample(index, position);
        }

        public const float CH = 96f;
        public const float S = 48f;
        public const float FL = 3.2f;
        public const float LANE = 2.2f;
        public const float DK = 0.6f;
        public static float Jt(int i) => (i & 1) != 0 ? (NoiseUtil.H2(i, 77) - .5f) * 10f : 0f;
        public static float LnX(int i) => i * S + Jt(i);
        public static float LnZ(int j) => j * S + Jt(j + 500);
        // Four-road rhythm: highway, local street, avenue, local street.
        // The global index is the only input, keeping classes identical at chunk seams.
        public static RoadClass RoadType(int i)
        {
            int roadClass = ((i % 4) + 4) % 4;
            if (roadClass == 0) return RoadClass.Highway;
            if (roadClass == 2) return RoadClass.Avenue;
            return RoadClass.Local;
        }

        public static float Rw(int i)
        {
            switch (RoadType(i))
            {
                case RoadClass.Highway: return 8f;
                case RoadClass.Avenue: return 6f;
                default: return 4.4f;
            }
        }

        public static bool IsHw(int i) => RoadType(i) == RoadClass.Highway;
        static int Near(float v, bool z, out float lanePosition)
        {
            int i = Mathf.RoundToInt(v / S), best = i;
            float centerPosition = z ? LnZ(i) : LnX(i);
            lanePosition = centerPosition;
            float m = 1e9f;
            for (int k = i - 1; k <= i + 1; k++)
            {
                // Reuse the immutable centre-line sample when the scan reaches i.
                // lanePosition tracks the current best candidate and must not be used
                // here: it may already have been replaced by the i - 1 candidate.
                float candidate = k == i ? centerPosition : (z ? LnZ(k) : LnX(k));
                float d = Mathf.Abs(candidate - v);
                if (d < m)
                {
                    m = d;
                    best = k;
                    lanePosition = candidate;
                }
            }
            return best;
        }

        static int Near(float v, bool z) => Near(v, z, out _);
        public static int NearX(float x) => Near(x, false);
        public static int NearZ(float z) => Near(z, true);

        /// <summary>1 на дороге, плавно до 0 за 2 метра от кромки.</summary>
        public static float RoadF(float x, float z)
        {
            int i = Near(x, false, out float xLine);
            int j = Near(z, true, out float zLine);
            float d = Mathf.Min(Mathf.Abs(x - xLine) - Rw(i), Mathf.Abs(z - zLine) - Rw(j));
            return d <= 0 ? 1f : d >= 2f ? 0f : 1f - d / 2f;
        }

        /// <summary>
        /// Same road mask as RoadF, using exact pre-resolved axis samples.
        /// </summary>
        public static float RoadF(float x, float z, RoadSample xRoad, RoadSample zRoad)
        {
            float d = Mathf.Min(
                Mathf.Abs(x - xRoad.position) - Rw(xRoad.index),
                Mathf.Abs(z - zRoad.position) - Rw(zRoad.index));
            return d <= 0f ? 1f : d >= 2f ? 0f : 1f - d / 2f;
        }
        public static float HgtB(float x, float z) => Mathf.Max(1.2f, (NoiseUtil.Fbm(x * .003f, z * .003f) - .32f) * 23f);
        public static float BumpF(float x, float z) => (NoiseUtil.Vn(x * .07f + 3, z * .07f + 9) - .5f) * 1.4f;

#if UNITY_EDITOR
        /// <summary>Editor-only ground-call instrumentation; excluded from Player builds.</summary>
        public static long GroundCallCount;
#endif

#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
        static readonly ProfilerMarker GroundMarker =
            new ProfilerMarker("GBC.WorldMath.Ground");
#endif

        public static float Ground(float x, float z)
        {
#if UNITY_EDITOR
            GroundCallCount++;
#endif
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            using (GroundMarker.Auto())
                return GroundUnprofiled(x, z);
#else
            return GroundUnprofiled(x, z);
#endif
        }

        /// <summary>
        /// Ground evaluation with exact pre-resolved road samples. Height/noise math
        /// and the 0.4 m normal sampling contract remain identical to Ground(x,z).
        /// </summary>
        public static float Ground(float x, float z, RoadSample xRoad, RoadSample zRoad)
        {
#if UNITY_EDITOR
            GroundCallCount++;
#endif
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            using (GroundMarker.Auto())
                return GroundUnprofiled(x, z, xRoad, zRoad);
#else
            return GroundUnprofiled(x, z, xRoad, zRoad);
#endif
        }

        static float GroundUnprofiled(float x, float z)
        {
            return GroundFromRoadMask(x, z, RoadF(x, z));
        }

        static float GroundUnprofiled(float x, float z, RoadSample xRoad, RoadSample zRoad)
        {
            return GroundFromRoadMask(x, z, RoadF(x, z, xRoad, zRoad));
        }

        static float GroundFromRoadMask(float x, float z, float r)
        {
            float baseHeight = HgtB(x, z);

            // Road interiors are exactly r == 1. Their bump term is multiplied by
            // zero, so do not evaluate the four-sample bump noise at all.
            if (r >= 1f)
                return Mathf.Max(baseHeight, DK);

            // Outside the road blend, the final height clamp is multiplied by zero.
            if (r <= 0f)
                return baseHeight + BumpF(x, z);

            float height = baseHeight + (1f - r) * BumpF(x, z);
            return height + (Mathf.Max(height, DK) - height) * r;
        }
    }
}