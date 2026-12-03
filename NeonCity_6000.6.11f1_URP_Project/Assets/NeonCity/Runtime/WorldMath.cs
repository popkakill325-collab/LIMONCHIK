using UnityEngine;

namespace NeonCity
{
    /// <summary>Сетка дорог и высота рельефа. Оси: Unity X = X из игры, Unity Z = Y из игры. Единица ≈ 0.2 м.</summary>
    public static class WorldMath
    {
        public const float S = 240f;      // шаг сетки дорог
        public const float CH = 480f;     // размер чанка (2x2 квартала)
        public const float FL = 10.7f;    // высота этажа
        public const float LANE = 11f;    // смещение полосы от оси дороги
        public const float DK = 3f;

        public static float Jt(int i) => (i & 1) != 0 ? (NoiseUtil.H2(i, 77) - .5f) * 50f : 0f;
        public static float LnX(int i) => i * S + Jt(i);          // ось вертикальной дороги (const X)
        public static float LnZ(int j) => j * S + Jt(j + 500);    // ось горизонтальной дороги (const Z)
        public static float Rw(int i) => (i & 1) != 0 ? 22f : 40f; // полуширина дороги
        public static bool IsHw(int i) => (((i % 4) + 4) % 4) == 0; // магистраль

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

        /// <summary>1 на дороге, плавно до 0 за 10 единиц от кромки.</summary>
        public static float RoadF(float x, float z)
        {
            int i = NearX(x), j = NearZ(z);
            float d = Mathf.Min(Mathf.Abs(x - LnX(i)) - Rw(i), Mathf.Abs(z - LnZ(j)) - Rw(j));
            return d <= 0 ? 1f : d >= 10f ? 0f : 1f - d / 10f;
        }

        // Воды и мостов в этой версии нет: рельеф всегда выше DK.
        public static float HgtB(float x, float z) => Mathf.Max(6f, (NoiseUtil.Fbm(x * .0006f, z * .0006f) - .32f) * 115f);
        public static float BumpF(float x, float z) => (NoiseUtil.Vn(x * .014f + 3, z * .014f + 9) - .5f) * 7f;

        /// <summary>Высота земли: холмы + бугры, под дорогами бугры убираются.</summary>
        public static float Ground(float x, float z)
        {
            float r = RoadF(x, z), b = HgtB(x, z);
            float t = b + (1f - r) * BumpF(x, z);
            return t + (Mathf.Max(t, DK) - t) * r;
        }
    }
}
