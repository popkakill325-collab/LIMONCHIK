using UnityEngine;

namespace NeonCity
{
    /// <summary>Детерминированный шум и ГПСЧ — точный порт из HTML-версии (один и тот же seed даёт тот же город).</summary>
    public static class NoiseUtil
    {
        public static int Seed = 12345;

        public static float H2(int i, int j)
        {
            unchecked
            {
                int h = (i * 374761393) ^ (j * 668265263) ^ (Seed * (int)0x85EBCA77);
                h = (h ^ (int)((uint)h >> 13)) * 1274126177;
                uint u = (uint)(h ^ (int)((uint)h >> 16));
                // Convert only the upper 24 bits: every possible result is representable
                // as a float strictly below 1.0, preserving the [0, 1) contract.
                return (u >> 8) * (1f / 16777216f);
            }
        }

        public static float Vn(float x, float y)
        {
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            float fx = x - i, fy = y - j;
            float u = fx * fx * (3 - 2 * fx), v = fy * fy * (3 - 2 * fy);
            return H2(i, j) * (1 - u) * (1 - v) + H2(i + 1, j) * u * (1 - v)
                 + H2(i, j + 1) * (1 - u) * v + H2(i + 1, j + 1) * u * v;
        }

        public static float Fbm(float x, float y) => Vn(x, y) * .65f + Vn(x * 2.1f + 7, y * 2.1f + 3) * .35f;

        public static float Sst(float a, float b, float x)
        {
            x = Mathf.Clamp01((x - a) / (b - a));
            return x * x * (3 - 2 * x);
        }
    }

    /// <summary>mulberry32 — тот же ГПСЧ, что и в игре.</summary>
    public sealed class Rng
    {
        int a;
        public Rng(int seed) { a = seed; }

        static int Imul(int x, int y) { unchecked { return x * y; } }

        public float Next()
        {
            unchecked
            {
                a += 0x6D2B79F5;
                int t = Imul(a ^ (int)((uint)a >> 15), 1 | a);
                t = (t + Imul(t ^ (int)((uint)t >> 7), 61 | t)) ^ t;
                uint value = (uint)(t ^ (int)((uint)t >> 14));
                // A float conversion of uint / 2^32 can round the largest values to 1.0.
                // Keep the generator's half-open [0, 1) range exact.
                return (value >> 8) * (1f / 16777216f);
            }
        }

        /// <summary>Целое в [lo, hi] включительно.</summary>
        public int Range(int lo, int hi) => Mathf.FloorToInt(lo + Next() * (hi - lo + 1));
        public float Range(float lo, float hi) => lo + Next() * (hi - lo);
        public T Pick<T>(T[] arr) => arr[Range(0, arr.Length - 1)];
    }
}
