#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif
using UnityEngine;
namespace NeonCity
{
    /// <summary>Единая метрическая система координат мира. 1 Unity unit = 1 метр.</summary>
    public static class WorldMath
    {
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
        static int Near(float v, bool z)
        {
            int i = Mathf.RoundToInt(v / S), best = i;
            float m = 1e9f;
            for (int k = i - 1; k <= i + 1; k++)
            {
                float d = Mathf.Abs((z ? LnZ(k) : LnX(k)) - v);
                if (d < m) { m = d; best = k; }
            }
            return best;
        }
        public static int NearX(float x) => Near(x, false);
        public static int NearZ(float z) => Near(z, true);
        /// <summary>1 на дороге, плавно до 0 за 2 метра от кромки.</summary>
        public static float RoadF(float x, float z)
        {
            int i = NearX(x), j = NearZ(z);
            float d = Mathf.Min(Mathf.Abs(x - LnX(i)) - Rw(i), Mathf.Abs(z - LnZ(j)) - Rw(j));
            return d <= 0 ? 1f : d >= 2f ? 0f : 1f - d / 2f;
        }
        public static float HgtB(float x, float z) => Mathf.Max(1.2f, (NoiseUtil.Fbm(x * .003f, z * .003f) - .32f) * 23f);
        public static float BumpF(float x, float z) => (NoiseUtil.Vn(x * .07f + 3, z * .07f + 9) - .5f) * 1.4f;

#if UNITY_EDITOR
        /// <summary>Editor Bake instrumentation; excluded from Player builds.</summary>
        public static long GroundCallCount;
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        static readonly ProfilerMarker GroundMarker =
            new ProfilerMarker("GBC.WorldMath.Ground");
#endif

        public static float Ground(float x, float z)
        {
#if UNITY_EDITOR
            GroundCallCount++;
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (GroundMarker.Auto())
                return GroundUnprofiled(x, z);
#else
            return GroundUnprofiled(x, z);
#endif
        }

        static float GroundUnprofiled(float x, float z)
        {
            float r = RoadF(x, z);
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