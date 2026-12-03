using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonCity
{
    /// <summary>Накопитель геометрии: все процедурные объекты чанка склеиваются в несколько мешей (1 draw call на материал).</summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();
        public float UvScale = .1f;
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
            int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / step)), nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / step));
            float dx = (x1 - x0) / nx, dz = (z1 - z0) / nz;
            int s = v.Count;
            for (int iz = 0; iz <= nz; iz++)
                for (int ix = 0; ix <= nx; ix++)
                {
                    float x = x0 + ix * dx, z = z0 + iz * dz;
                    v.Add(new Vector3(x, height(x, z) + yOff, z));
                    float hl = height(x - 2, z), hr = height(x + 2, z), hd = height(x, z - 2), hu = height(x, z + 2);
                    n.Add(new Vector3(hl - hr, 4f, hd - hu).normalized);
                    uv.Add(new Vector2(x * UvScale, z * UvScale));
                }
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    int i00 = s + iz * (nx + 1) + ix, i10 = i00 + 1, i01 = i00 + nx + 1, i11 = i01 + 1;
                    t.Add(i00); t.Add(i01); t.Add(i10);
                    t.Add(i01); t.Add(i11); t.Add(i10);
                }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
