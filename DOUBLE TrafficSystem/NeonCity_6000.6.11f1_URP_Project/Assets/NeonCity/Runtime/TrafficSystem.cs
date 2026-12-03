using System;
using System.Collections.Generic;
using UnityEngine;
using static NeonCity.WorldMath;
using Random = UnityEngine.Random;

namespace NeonCity
{
    /// <summary>
    /// Трафик по сетке дорог мира (порт логики из HTML-версии + улучшения).
    /// Машины: едут по правым полосам, держат дистанцию, уступают на перекрёстках (приоритет у широкой дороги), на перекрёстках иногда поворачивают.
    /// Пул объектов. Кинематика, пока не было удара; после удара машина становится динамической, отлетает и теряет части (колёса, двери, капот).
    /// </summary>
    public class TrafficSystem : MonoBehaviour
    {
        public ChunkStreamer streamer;
        public Transform target;                 // игрок; по умолчанию берётся из streamer
        [Tooltip("Префабы машин в метрах, лицом к +Z. Пусто = простые заглушки. Колёса — дочерние объекты с «wheel» в имени, ось вращения — X")]
        public GameObject[] carPrefabs;

        [Header("Количество и дистанции (единицы генератора; 5 ед. = 1 м)")]
        public int maxCars = 18;
        public float spawnMin = 160f, spawnMax = 340f, despawnDist = 460f;

        [Header("Скорость (ед./с)")]
        public float cruiseMin = 36f, cruiseMax = 58f, highwayBoost = 1.3f;

        [Header("Аварии")]
        [Tooltip("Минимальная относительная скорость удара (м/с), чтобы машина вылетела")] public float crashMinSpeed = 2f;
        [Tooltip("Скорость удара (м/с), с которой отлетают колёса, двери и т. д.")] public float detachSpeed = 7f;
        public float crashDespawnSeconds = 8f;
        public string[] detachNames = { "wheel", "door", "hood", "trunk", "bumper" };

        /// <summary>Игрок врезался в машину трафика: (машина, скорость удара м/с). Сюда вешайте деньги, розыск, эффекты.</summary>
        public event Action<TrafficCar, float> CarHit;

        public IReadOnlyList<TrafficCar> Cars => cars;

        readonly List<TrafficCar> cars = new List<TrafficCar>();
        readonly Stack<TrafficCar> pool = new Stack<TrafficCar>();
        WorldConfig cfg;
        Transform root;
        float ws, spawnT;
        int uidCounter;

        void Start()
        {
            if (streamer == null) streamer = FindFirstObjectByType<ChunkStreamer>();
            if (streamer == null || streamer.config == null) { Debug.LogError("TrafficSystem: нужен ChunkStreamer в сцене"); enabled = false; return; }
            cfg = streamer.config;
            ws = cfg.worldScale;
            if (target == null) target = streamer.target;
            root = new GameObject("Traffic").transform;   // без масштаба: физика машин в метрах
        }

        // ------------------------------------------------------------ помощники координат
        Vector2 ToUnits(Vector3 w) => new Vector2(w.x / ws, w.z / ws);
        static Vector2 UPos(TrafficCar c) => c.alongZ ? new Vector2(c.lateral, c.along) : new Vector2(c.along, c.lateral);
        static float LaneCoord(TrafficCar c) => c.alongZ ? c.roadPos + LANE * c.dir : c.roadPos - LANE * c.dir;   // правостороннее движение

        static Vector3 GetVel(Rigidbody r)
        {
#if UNITY_6000_0_OR_NEWER
            return r.linearVelocity;
#else
            return r.velocity;
#endif
        }
        static void SetVel(Rigidbody r, Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            r.linearVelocity = v;
#else
            r.velocity = v;
#endif
        }

        // ------------------------------------------------------------ главный цикл
        void FixedUpdate()
        {
            if (target == null) return;
            float dt = Time.fixedDeltaTime;
            Vector2 pl = ToUnits(target.position);

            spawnT -= dt;
            if (cars.Count < maxCars && spawnT <= 0f) { spawnT = .25f; TrySpawn(pl); }

            for (int i = cars.Count - 1; i >= 0; i--)
            {
                var c = cars[i];
                if (c == null) { cars.RemoveAt(i); continue; }
                bool far = (UPos(c) - pl).magnitude > despawnDist;
                if (c.crashed)
                {
                    c.crashT += dt;
                    Vector2 p = ToUnits(c.transform.position);          // разбитая машина — препятствие для остальных
                    c.along = c.alongZ ? p.y : p.x; c.lateral = c.alongZ ? p.x : p.y;
                    if (c.crashT > crashDespawnSeconds || far) { cars.RemoveAt(i); Destroy(c.gameObject); }
                    continue;
                }
                if (far) { cars.RemoveAt(i); c.gameObject.SetActive(false); pool.Push(c); continue; }
                Step(c, dt, pl);
            }
        }

        void Step(TrafficCar c, float dt, Vector2 pl)
        {
            float tgt = c.cruise;
            float gap = GapAhead(c, pl);
            if (gap < float.MaxValue) tgt = Mathf.Min(tgt, Mathf.Max(0f, (gap - 8f) * 2.5f));
            tgt = Mathf.Min(tgt, CrossLimit(c));
            c.speed = Mathf.MoveTowards(c.speed, tgt, (tgt > c.speed ? 22f : 90f) * dt);

            float prev = c.along;
            c.along += c.dir * c.speed * dt;
            CrossCheck(c, prev);
            c.lateral = Mathf.MoveTowards(c.lateral, LaneCoord(c), 28f * dt);

            Vector2 u = UPos(c);
            float y = Ground(u.x, u.y);
            Vector2 f = c.alongZ ? new Vector2(0, c.dir) : new Vector2(c.dir, 0);
            float fy = Ground(u.x + f.x * 4f, u.y + f.y * 4f), by = Ground(u.x - f.x * 4f, u.y - f.y * 4f);
            float tyaw = c.alongZ ? (c.dir > 0 ? 0f : 180f) : (c.dir > 0 ? 90f : 270f);
            c.yaw = Mathf.MoveTowardsAngle(c.yaw, tyaw, 200f * dt);
            float pitch = -Mathf.Atan2(fy - by, 8f) * Mathf.Rad2Deg;

            c.rb.MovePosition(new Vector3(u.x * ws, y * ws, u.y * ws));
            c.rb.MoveRotation(Quaternion.Euler(pitch, c.yaw, 0f));

            float deg = c.speed * ws / c.wheelRadius * Mathf.Rad2Deg * dt;
            if (c.wheels != null)
                foreach (var w in c.wheels) if (w != null) w.Rotate(Vector3.right, deg, Space.Self);
        }

        // ------------------------------------------------------------ дистанция и перекрёстки
        float GapAhead(TrafficCar c, Vector2 pl)
        {
            float best = float.MaxValue;
            foreach (var o in cars)
            {
                if (o == c || o.alongZ != c.alongZ || Mathf.Abs(o.lateral - c.lateral) > 5f) continue;
                float g = (o.along - c.along) * c.dir;
                if (g <= 0f) continue;
                g -= (o.length + c.length) * .5f;
                if (g < best) best = g;
            }
            float pa = c.alongZ ? pl.y : pl.x, pLat = c.alongZ ? pl.x : pl.y;   // игрок на нашей полосе впереди — тормозим заранее
            if (Mathf.Abs(pLat - c.lateral) < 7f)
            {
                float g = (pa - c.along) * c.dir - (c.length * .5f + 10f);
                if (g > -c.length && g < best && (pa - c.along) * c.dir > 0f) best = Mathf.Max(0f, g);
            }
            return best;
        }

        static bool HasPriority(TrafficCar o, TrafficCar c)
        {
            if (o.crashed) return true;
            float ho = Rw(o.roadIdx), hc = Rw(c.roadIdx);
            if (!Mathf.Approximately(ho, hc)) return ho > hc;   // широкая дорога главная
            return o.uid < c.uid;                               // иначе по очереди появления
        }

        // перед перекрёстком: если в зоне есть машина с приоритетом — плавно останавливаемся до границы
        float CrossLimit(TrafficCar c)
        {
            int k0 = c.alongZ ? NearZ(c.along) : NearX(c.along);
            int bestK = int.MinValue; float bestAhead = float.MaxValue, bestC = 0f;
            for (int k = k0 - 1; k <= k0 + 2; k++)
            {
                float cc = c.alongZ ? LnZ(k) : LnX(k);
                float ahead = (cc - c.along) * c.dir;
                if (ahead > 0f && ahead < bestAhead) { bestAhead = ahead; bestK = k; bestC = cc; }
            }
            if (bestK == int.MinValue) return float.MaxValue;
            float h1 = Rw(c.roadIdx), h2 = Rw(bestK);
            float d = bestAhead - h2;                 // расстояние до границы перекрёстка
            if (d > 26f || d <= 0f) return float.MaxValue;
            Vector2 P = c.alongZ ? new Vector2(c.roadPos, bestC) : new Vector2(bestC, c.roadPos);
            float hx = c.alongZ ? h1 : h2, hz = c.alongZ ? h2 : h1;
            foreach (var o in cars)
            {
                if (o == c || o.alongZ == c.alongZ) continue;
                Vector2 op = UPos(o);
                if (Mathf.Abs(op.x - P.x) < hx + 4f && Mathf.Abs(op.y - P.y) < hz + 4f && (o.speed > 1f || o.crashed) && HasPriority(o, c))
                    return Mathf.Max(0f, (d - 3f) * 2.5f);
            }
            return float.MaxValue;
        }

        void CrossCheck(TrafficCar c, float prev)
        {
            if (c.ignore && Mathf.Abs(c.along - c.ignoreC) > 30f) c.ignore = false;
            int k0 = c.alongZ ? NearZ(prev) : NearX(prev);
            for (int k = k0 - 1; k <= k0 + 1; k++)
            {
                float cc = c.alongZ ? LnZ(k) : LnX(k);
                if (c.ignore && Mathf.Abs(cc - c.ignoreC) < 1f) continue;
                if ((prev - cc) * (c.along - cc) < 0f) { OnCross(c, k, cc); return; }
            }
        }

        void OnCross(TrafficCar c, int k, float cc)
        {
            float r = Random.value;
            if (r < .6f) return;                       // 60% — прямо
            bool right = r < .8f;                      // по 20% направо/налево
            int newDir = c.alongZ ? (right ? c.dir : -c.dir) : (right ? -c.dir : c.dir);
            float oldAlong = c.along, oldLat = c.lateral;
            c.ignoreC = c.roadPos; c.ignore = true;
            c.alongZ = !c.alongZ; c.roadIdx = k; c.roadPos = cc; c.dir = newDir;
            c.along = oldLat; c.lateral = oldAlong;    // продолжаем с той же точки, плавно перестраиваясь на новую полосу
            c.cruise = c.baseCruise * (IsHw(k) ? highwayBoost : 1f);
            c.speed = Mathf.Min(c.speed, c.cruise * .6f);
        }

        // ------------------------------------------------------------ появление
        void TrySpawn(Vector2 pl)
        {
            for (int a = 0; a < 10; a++)
            {
                bool vert = Random.value < .5f;
                int idx = vert ? NearX(pl.x + Random.Range(-spawnMax, spawnMax)) : NearZ(pl.y + Random.Range(-spawnMax, spawnMax));
                float pos = vert ? LnX(idx) : LnZ(idx);
                float along = (vert ? pl.y : pl.x) + Random.Range(spawnMin, spawnMax) * (Random.value < .5f ? -1f : 1f);
                int dir = Random.value < .5f ? 1 : -1;
                float lat = vert ? pos + LANE * dir : pos - LANE * dir;
                Vector2 u = vert ? new Vector2(lat, along) : new Vector2(along, lat);

                float dist = Vector2.Distance(u, pl);
                if (dist < spawnMin || dist > spawnMax) continue;
                int kk = vert ? NearZ(along) : NearX(along);
                float kc = vert ? LnZ(kk) : LnX(kk);
                if (Mathf.Abs(along - kc) < Rw(kk) + 30f) continue;            // не на перекрёстке
                if (!streamer.Chunks.ContainsKey(new Vector2Int(Mathf.FloorToInt(u.x / CH), Mathf.FloorToInt(u.y / CH)))) continue;   // чанк ещё не построен
                bool busy = false;
                foreach (var o in cars) if ((UPos(o) - u).sqrMagnitude < 45f * 45f) { busy = true; break; }
                if (busy) continue;

                var car = pool.Count > 0 ? pool.Pop() : Build();
                car.alongZ = vert; car.roadIdx = idx; car.roadPos = pos; car.dir = dir; car.along = along; car.lateral = lat;
                car.baseCruise = Random.Range(cruiseMin, cruiseMax);
                car.cruise = car.baseCruise * (IsHw(idx) ? highwayBoost : 1f);
                car.speed = car.cruise * .6f; car.ignore = false; car.crashed = false; car.crashT = 0f; car.uid = ++uidCounter;
                car.yaw = vert ? (dir > 0 ? 0f : 180f) : (dir > 0 ? 90f : 270f);
                car.rb.isKinematic = true;
                car.gameObject.SetActive(true);
                car.transform.SetPositionAndRotation(new Vector3(u.x * ws, Ground(u.x, u.y) * ws, u.y * ws), Quaternion.Euler(0, car.yaw, 0));
                cars.Add(car);
                return;
            }
        }

        // ------------------------------------------------------------ создание машины
        static readonly string[] CarHex = { "#c0392b", "#2e6fb7", "#d9d9e0", "#2a9d8f", "#d98a2b" };

        TrafficCar Build()
        {
            GameObject go;
            GameObject prefab = (carPrefabs != null && carPrefabs.Length > 0) ? carPrefabs[Random.Range(0, carPrefabs.Length)] : null;
            if (prefab != null) { go = Instantiate(prefab, root); go.name = "TrafficCar"; }
            else go = BuildFallback();
            go.SetActive(false);

            var car = go.GetComponent<TrafficCar>();
            if (car == null) car = go.AddComponent<TrafficCar>();
            car.sys = this;

            var rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.mass = 1200f; rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            car.rb = rb;

            var rends = go.GetComponentsInChildren<Renderer>(true);
            Bounds b = default; bool has = false;
            foreach (var r in rends) { if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds); }
            if (prefab != null && has)
            {
                car.length = Mathf.Max(b.size.x, b.size.z) / ws;
                if (go.GetComponentInChildren<Collider>(true) == null)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = go.transform.InverseTransformPoint(b.center);
                    bc.size = b.size;
                }
            }
            else car.length = 3.8f / ws;

            var ws2 = new List<Transform>();
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t != go.transform && t.name.ToLowerInvariant().Contains("wheel")) ws2.Add(t);
            car.wheels = ws2.ToArray();
            return car;
        }

        GameObject BuildFallback()
        {
            var go = new GameObject("TrafficCar");
            go.transform.SetParent(root, false);
            int ci = Random.Range(0, CarHex.Length);
            Prim(PrimitiveType.Cube, go.transform, new Vector3(0, .55f, 0), new Vector3(1.8f, .7f, 3.8f), cfg.Flat("tcar" + ci, CarHex[ci]));
            Prim(PrimitiveType.Cube, go.transform, new Vector3(0, 1.15f, -.2f), new Vector3(1.5f, .55f, 2f), cfg.Flat("tglass", "#9fd8f0"));
            var dark = cfg.Flat("twheel", "#14161f");
            foreach (float sx in new[] { -.95f, .95f })
                foreach (float sz in new[] { -1.25f, 1.25f })
                {
                    var pivot = new GameObject("Wheel").transform;
                    pivot.SetParent(go.transform, false);
                    pivot.localPosition = new Vector3(sx, .33f, sz);
                    var cyl = Prim(PrimitiveType.Cylinder, pivot, Vector3.zero, new Vector3(.66f, .14f, .66f), dark);
                    cyl.localRotation = Quaternion.Euler(0, 0, 90f);
                }
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, .7f, 0); col.size = new Vector3(1.8f, 1.4f, 3.8f);
            return go;
        }

        static Transform Prim(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(type);
            var col = g.GetComponent<Collider>();
            if (col != null) Destroy(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return g.transform;
        }

        // ------------------------------------------------------------ аварии
        public void OnCarCollision(TrafficCar car, Collision col)
        {
            if (car.crashed) return;
            if (col.collider.GetComponentInParent<TrafficCar>() != null) return;
            float rel = col.relativeVelocity.magnitude;
            if (rel < crashMinSpeed) return;
            Vector3 v = col.rigidbody != null ? GetVel(col.rigidbody) : Vector3.zero;
            Crash(car, v, rel);
        }

        void Crash(TrafficCar car, Vector3 hitterVel, float rel)
        {
            car.crashed = true; car.crashT = 0f;
            var rb = car.rb;
            rb.isKinematic = false;
            Vector3 own = car.transform.forward * car.speed * ws;
            SetVel(rb, own * .4f + hitterVel * .9f + Vector3.up * Mathf.Min(6f, rel * .25f));
            rb.angularVelocity = new Vector3(Random.Range(-1f, 1f), Random.Range(-2f, 2f), Random.Range(-1f, 1f)) * Mathf.Clamp(rel * .15f, 0f, 6f);
            car.speed = 0f;
            if (rel > detachSpeed) Detach(car, GetVel(rb));
            CarHit?.Invoke(car, rel);
        }

        void Detach(TrafficCar car, Vector3 vel)
        {
            int n = 0;
            foreach (var t in car.GetComponentsInChildren<Transform>())
            {
                if (t == car.transform || n >= 5) continue;
                string nm = t.name.ToLowerInvariant();
                bool match = false;
                foreach (var s in detachNames) if (nm.Contains(s)) { match = true; break; }
                if (!match) continue;
                n++;
                t.SetParent(null, true);
                var prb = t.gameObject.AddComponent<Rigidbody>();
                prb.mass = 25f;
                var rr = t.GetComponentInChildren<Renderer>();
                if (rr != null)
                {
                    Bounds b = rr.bounds; Vector3 ls = t.lossyScale;
                    var bc = t.gameObject.AddComponent<BoxCollider>();
                    bc.center = t.InverseTransformPoint(b.center);
                    bc.size = new Vector3(b.size.x / Mathf.Max(.001f, ls.x), b.size.y / Mathf.Max(.001f, ls.y), b.size.z / Mathf.Max(.001f, ls.z));
                }
                SetVel(prb, vel + Random.insideUnitSphere * 3f + Vector3.up * 2f);
                prb.angularVelocity = Random.insideUnitSphere * 6f;
                Destroy(t.gameObject, 6f);
            }
        }
    }
}
