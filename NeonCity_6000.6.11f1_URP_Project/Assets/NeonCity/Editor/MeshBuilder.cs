using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;

namespace NeonCity
{
    /// <summary>Накопитель геометрии: все процедурные объекты чанка склеиваются в несколько мешей (1 draw call на материал).</summary>
    public sealed class MeshBuilder
    {
        static readonly ProfilerMarker GridMarker =
            new ProfilerMarker("GBC.MeshBuilder.Grid");
        static readonly ProfilerMarker GridSamplesMarker =
            new ProfilerMarker("GBC.MeshBuilder.Grid.SampleVerticesAndNormals");
        static readonly ProfilerMarker GridIndicesMarker =
            new ProfilerMarker("GBC.MeshBuilder.Grid.BuildIndices");
        static readonly ProfilerMarker ToMeshMarker =
            new ProfilerMarker("GBC.MeshBuilder.ToMesh");

#if UNITY_EDITOR
        // Editor-only totals are reset once per chunk before ChunkBuilder.Build().
        public static long GridCallCount;
        public static long GridElapsedTicks;
        public static long GridSamplesElapsedTicks;
        public static long GridIndicesElapsedTicks;

        public static void ResetProfilerStats()
        {
            GridCallCount = 0;
            GridElapsedTicks = 0;
            GridSamplesElapsedTicks = 0;
            GridIndicesElapsedTicks = 0;
        }
#endif

        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();
        public float UvScale = .5f;
        public int VertexCount => v.Count;

        /// <summary>Четырёхугольник; порядок вершин не важен — направление граней определяется по normal (Unity: лицевая сторона по часовой).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int i = 0; i < 4; i++) n.Add(normal);
            float w = (b - a).magnitude * UvScale, h = (d - a).magnitude * UvScale;
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(w, 0)); uv.Add(new Vector2(w, h)); uv.Add(new Vector2(0, h));
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0)
            { t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3); }
            else
            { t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s); t.Add(s + 3); t.Add(s + 2); }
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            Vector3 nn = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(nn, outward) < 0) { var tmp = b; b = c; c = tmp; nn = -nn; }
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(.5f, 1));
            t.Add(s); t.Add(s + 1); t.Add(s + 2);
        }

        /// <summary>Параллелепипед без днища. (cx,y0,cz) — центр основания; size — (X,Y,Z) до поворота; yaw — градусы вокруг Y.</summary>
        public void Box(float cx, float y0, float cz, float sx, float sy, float sz, float yaw = 0f)
        {
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            Vector3 c = new Vector3(cx, y0, cz);
            float hx = sx * .5f, hz = sz * .5f;
            Vector3 P(float x, float y, float z) => c + q * new Vector3(x, y, z);
            Vector3 p000 = P(-hx, 0, -hz), p100 = P(hx, 0, -hz), p101 = P(hx, 0, hz), p001 = P(-hx, 0, hz);
            Vector3 p010 = P(-hx, sy, -hz), p110 = P(hx, sy, -hz), p111 = P(hx, sy, hz), p011 = P(-hx, sy, hz);
            Quad(p100, p110, p111, p101, q * Vector3.right);
            Quad(p001, p011, p010, p000, q * Vector3.left);
            Quad(p101, p111, p011, p001, q * Vector3.forward);
            Quad(p000, p010, p110, p100, q * Vector3.back);
            Quad(p010, p011, p111, p110, Vector3.up);
        }

        public void Pyramid(float cx, float y0, float cz, float sx, float sz, float h, float yaw = 0f)
        {
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            Vector3 c = new Vector3(cx, y0, cz);
            float hx = sx * .5f, hz = sz * .5f;
            Vector3 a = c + q * new Vector3(-hx, 0, -hz), b = c + q * new Vector3(hx, 0, -hz), d = c + q * new Vector3(hx, 0, hz), e = c + q * new Vector3(-hx, 0, hz);
            Vector3 top = c + Vector3.up * h;
            Tri(a, b, top, a - c + Vector3.up * .2f); Tri(b, d, top, b - c + Vector3.up * .2f);
            Tri(d, e, top, d - c + Vector3.up * .2f); Tri(e, a, top, e - c + Vector3.up * .2f);
        }

        /// <summary>Плотная сетка по рельефу (тротуары, дороги, участки). Мировые UV: текстура тайлится одинаково везде.</summary>
        public void Grid(Func<float, float, float> height, float x0, float z0, float x1, float z1, float step, float yOff)
        {
#if UNITY_EDITOR
            long gridStart = Stopwatch.GetTimestamp();
            GridCallCount++;
#endif
            using (GridMarker.Auto())
            {
                if (height == null)
                    throw new ArgumentNullException(nameof(height));
                if (step <= 0f || float.IsNaN(step) || float.IsInfinity(step))
                    throw new ArgumentOutOfRangeException(nameof(step), "Grid step must be a finite positive value.");
                if (x1 <= x0 || z1 <= z0)
                    return;

                int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / step));
                int nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / step));
                float dx = (x1 - x0) / nx;
                float dz = (z1 - z0) / nz;
                int rowStride = nx + 1;
                int startVertex = v.Count;

                int addedVertices = checked(rowStride * (nz + 1));
                int addedIndices = checked(nx * nz * 6);
                EnsureAdditionalCapacity(v, addedVertices);
                EnsureAdditionalCapacity(n, addedVertices);
                EnsureAdditionalCapacity(uv, addedVertices);
                EnsureAdditionalCapacity(t, addedIndices);

#if UNITY_EDITOR
                long samplesStart = Stopwatch.GetTimestamp();
#endif
                using (GridSamplesMarker.Auto())
                {
                    for (int iz = 0; iz <= nz; iz++)
                    {
                        float z = z0 + iz * dz;
                        for (int ix = 0; ix <= nx; ix++)
                        {
                            float x = x0 + ix * dx;
                            v.Add(new Vector3(x, height(x, z) + yOff, z));
                            uv.Add(new Vector2(x * UvScale, z * UvScale));
                        }
                    }

                    // Reuse the already sampled mesh heights for interior normals.
                    // Keep the original +/-0.4m central difference on every grid edge:
                    // adjacent chunks/patches therefore retain identical seam normals.
                    for (int iz = 0; iz <= nz; iz++)
                    {
                        float z = z0 + iz * dz;
                        int row = startVertex + iz * rowStride;

                        for (int ix = 0; ix <= nx; ix++)
                        {
                            float x = x0 + ix * dx;
                            int index = row + ix;

                            float left = ix == 0
                                ? height(x - .4f, z)
                                : v[index - 1].y;
                            float right = ix == nx
                                ? height(x + .4f, z)
                                : v[index + 1].y;
                            float down = iz == 0
                                ? height(x, z - .4f)
                                : v[index - rowStride].y;
                            float up = iz == nz
                                ? height(x, z + .4f)
                                : v[index + rowStride].y;

                            float normalY = 4f;
                            float normalX = left - right;
                            float normalZ = down - up;

                            if (ix > 0 && ix < nx)
                                normalY = 2f * dx;
                            if (iz > 0 && iz < nz)
                            {
                                if (ix > 0 && ix < nx)
                                    normalY = Mathf.Min(2f * dx, 2f * dz);
                                else
                                    normalY = 2f * dz;
                            }

                            n.Add(new Vector3(normalX, normalY, normalZ).normalized);
                        }
                    }
                }
#if UNITY_EDITOR
                GridSamplesElapsedTicks += Stopwatch.GetTimestamp() - samplesStart;
                long indicesStart = Stopwatch.GetTimestamp();
#endif

                using (GridIndicesMarker.Auto())
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        int row = startVertex + iz * rowStride;
                        int nextRow = row + rowStride;
                        for (int ix = 0; ix < nx; ix++)
                        {
                            int i00 = row + ix;
                            int i10 = i00 + 1;
                            int i01 = nextRow + ix;
                            int i11 = i01 + 1;
                            t.Add(i00); t.Add(i01); t.Add(i10);
                            t.Add(i01); t.Add(i11); t.Add(i10);
                        }
                    }
                }
#if UNITY_EDITOR
                GridIndicesElapsedTicks += Stopwatch.GetTimestamp() - indicesStart;
#endif
            }
#if UNITY_EDITOR
            GridElapsedTicks += Stopwatch.GetTimestamp() - gridStart;
#endif
        }

        static void EnsureAdditionalCapacity<T>(List<T> list, int additionalCount)
        {
            int required = checked(list.Count + additionalCount);
            if (list.Capacity >= required)
                return;

            int capacity = Mathf.Max(4, list.Capacity);
            while (capacity < required)
            {
                if (capacity > int.MaxValue / 2)
                {
                    capacity = required;
                    break;
                }

                capacity *= 2;
            }

            list.Capacity = capacity;
        }

        public Mesh ToMesh(string name)
        {
            using (ToMeshMarker.Auto())
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
