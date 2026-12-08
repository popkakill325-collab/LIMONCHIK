using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace NeonCity
{
    /// <summary>
    /// Простой трафик по сетке CityGenerator.
    /// Машины едут по правой полосе, держат дистанцию, плавно поворачивают на перекрёстках
    /// по дуге и пропускают друг друга (кто ближе к стоп-линии — тот едет; левый поворот уступает встречным).
    /// Машины — кинематические коробки: игрока они не толкают, а тормозят перед ним.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrafficSystem : MonoBehaviour
    {
        public CityGenerator city;
        public Transform target;

        [Range(0, 40)] public int maxCars = 14;
        public float spawnMin = 45f, spawnMax = 120f, despawnDist = 190f;

        [Header("Скорость (м/с)")]
        public float cruiseMin = 8f;
        public float cruiseMax = 12.5f;
        public float acceleration = 3.2f;
        public float braking = 9f;
        public float turnSpeed = 5.5f;

        [Header("Удары")]
        public float crashMinSpeed = 3f;
        public float stunSeconds = 3f;

        /// <summary>Игрок врезался в машину трафика: (машина, скорость удара м/с).</summary>
        public event Action<TrafficCar, float> CarHit;

        public IReadOnlyList<TrafficCar> Cars => cars;

        const int ArcSteps = 8;
        const float WaitRange = 24f;

        static readonly string[] BodyColors =
        {
            "#d6282f", "#e0b030", "#2a6fc0", "#e8e8ec", "#2a9a5a", "#d9742a", "#6b3fa0", "#3a3d46"
        };

        readonly List<TrafficCar> cars = new List<TrafficCar>();
        readonly Stack<TrafficCar> pool = new Stack<TrafficCar>();
        readonly List<Vector2> scratch = new List<Vector2>(16);
        Transform root;
        Vector2 playerPos;
        float spawnTimer;
        int uidCounter;

        void Start()
        {
            if (city == null) city = FindAnyObjectByType<CityGenerator>();
            if (city == null)
            {
                Debug.LogError("TrafficSystem: в сцене нет CityGenerator.", this);
                enabled = false;
                return;
            }

            root = new GameObject("Traffic").transform;
            root.SetParent(transform, false);
        }

        void FixedUpdate()
        {
            if (city == null || !city.IsGenerated) return;

            float dt = Time.fixedDeltaTime;
            if (target != null)
                playerPos = new Vector2(target.position.x, target.position.z);

            spawnTimer -= dt;
            if (target != null && cars.Count < maxCars && spawnTimer <= 0f)
            {
                spawnTimer = 0.3f;
                TrySpawn();
            }

            for (int n = cars.Count - 1; n >= 0; n--)
            {
                TrafficCar c = cars[n];
                if (c == null) { cars.RemoveAt(n); continue; }

                bool far = target != null &&
                           (c.pos - playerPos).sqrMagnitude > despawnDist * despawnDist;
                if (far || c.stuckT > 30f)
                {
                    Release(n);
                    continue;
                }

                Step(c, dt);
            }
        }

        // ------------------------------------------------------------------ шаг машины
        void Step(TrafficCar c, float dt)
        {
            if (c.stunT > 0f)
            {
                c.stunT -= dt;
                c.speed = Mathf.MoveTowards(c.speed, 0f, braking * 2f * dt);
            }
            else
            {
                float tgt = c.cruise;
                Vector2 fwd = Forward(c.yaw);

                float gap = GapAhead(c, fwd);
                if (gap < float.MaxValue)
                    tgt = Mathf.Min(tgt, Mathf.Max(0f, gap - 1.5f) * 1.6f);

                if (c.crossing)
                {
                    if (c.turn != TrafficTurn.Straight)
                        tgt = Mathf.Min(tgt, turnSpeed);
                }
                else if (c.hasEntry)
                {
                    float d = Vector2.Distance(c.pos, c.entry);
                    if (c.turn != TrafficTurn.Straight)
                        tgt = Mathf.Min(tgt, turnSpeed + 0.5f * d);

                    if (d < WaitRange && MustWait(c, d))
                        tgt = Mathf.Min(tgt, Mathf.Max(0f, d - 0.8f) * 1.4f);
                }

                c.speed = Mathf.MoveTowards(c.speed, tgt, (tgt > c.speed ? acceleration : braking) * dt);
            }

            c.stuckT = c.speed < 0.2f ? c.stuckT + dt : 0f;

            Advance(c, c.speed * dt);

            if (c.pi < c.path.Length)
            {
                Vector2 delta = c.path[c.pi] - c.pos;
                if (delta.sqrMagnitude > 0.0001f)
                {
                    float wantYaw = Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg;
                    c.yaw = Mathf.MoveTowardsAngle(c.yaw, wantYaw, 240f * dt);
                }
            }

            c.rb.MovePosition(new Vector3(c.pos.x, 0.02f, c.pos.y));
            c.rb.MoveRotation(Quaternion.Euler(0f, c.yaw, 0f));
        }

        void Advance(TrafficCar c, float dist)
        {
            int guard = 0;
            while (dist > 0f && guard++ < 16)
            {
                if (c.pi >= c.path.Length)
                {
                    // Мы на стоп-линии. Если перекрёсток занят — стоим на месте.
                    if (MustWait(c, 0f))
                    {
                        c.speed = 0f;
                        return;
                    }

                    BeginCrossing(c);
                    continue;
                }

                Vector2 to = c.path[c.pi];
                Vector2 delta = to - c.pos;
                float len = delta.magnitude;

                if (len <= dist)
                {
                    c.pos = to;
                    dist -= len;
                    c.pi++;
                    c.crossing = c.pi <= c.crossEnd;
                }
                else
                {
                    c.pos += delta / len * dist;
                    dist = 0f;
                }
            }
        }

        // ------------------------------------------------------------------ дистанция и перекрёстки
        float GapAhead(TrafficCar c, Vector2 fwd)
        {
            float best = float.MaxValue;
            float look = 7f + c.speed * 1.3f;
            Vector2 right = new Vector2(fwd.y, -fwd.x);

            for (int n = 0; n < cars.Count; n++)
            {
                TrafficCar o = cars[n];
                if (o == c || o == null) continue;
                best = Mathf.Min(best, GapTo(c, fwd, right, look, o.pos, o.length, 1.9f));
            }

            if (target != null)
                best = Mathf.Min(best, GapTo(c, fwd, right, look, playerPos, 4.6f, 2.2f));

            return best;
        }

        static float GapTo(TrafficCar c, Vector2 fwd, Vector2 right, float look,
            Vector2 otherPos, float otherLength, float maxLateral)
        {
            Vector2 r = otherPos - c.pos;
            float f = Vector2.Dot(r, fwd);
            if (f <= 0f || f > look + otherLength) return float.MaxValue;
            if (Mathf.Abs(Vector2.Dot(r, right)) > maxLateral) return float.MaxValue;
            return f - (otherLength + c.length) * 0.5f;
        }

        /// <summary>Нужно ли стоять перед перекрёстком, к которому мы подъезжаем (d — расстояние до стоп-линии).</summary>
        bool MustWait(TrafficCar c, float d)
        {
            if (!c.hasEntry) return false;

            Vector2 center = new Vector2(city.RoadCoord(c.nextI), city.RoadCoord(c.nextJ));
            float half = city.HalfRoad + 1.2f;

            if (target != null &&
                Mathf.Abs(playerPos.x - center.x) < half &&
                Mathf.Abs(playerPos.y - center.y) < half)
                return true;

            for (int n = 0; n < cars.Count; n++)
            {
                TrafficCar o = cars[n];
                if (o == c || o == null) continue;

                if (o.crossing)
                {
                    if (o.crossI == c.nextI && o.crossJ == c.nextJ) return true;
                    continue;
                }

                if (!o.hasEntry || o.nextI != c.nextI || o.nextJ != c.nextJ) continue;

                float od = Vector2.Distance(o.pos, o.entry);
                if (od > WaitRange) continue;

                if (o.axisZ != c.axisZ)
                {
                    // Перпендикулярный подъезд: проезжает тот, кто ближе к стоп-линии.
                    if (od < d - 0.5f || (Mathf.Abs(od - d) <= 0.5f && o.uid < c.uid)) return true;
                }
                else if (o.dir != c.dir && c.turn == TrafficTurn.Left && o.turn != TrafficTurn.Left)
                {
                    // Левый поворот уступает встречным.
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ геометрия полос
        /// <summary>Точка на центре правой полосы. Движение правостороннее.</summary>
        Vector2 Lane(bool axisZ, int roadIdx, int dir, float along)
        {
            float road = city.RoadCoord(roadIdx);
            float lane = city.LaneOffset;
            return axisZ
                ? new Vector2(road + dir * lane, along)
                : new Vector2(along, road - dir * lane);
        }

        static Vector2 Forward(float yawDeg)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(r), Mathf.Cos(r));
        }

        TrafficTurn PickTurn(TrafficCar c)
        {
            int h = city.halfBlocks;
            bool straight, right, left;

            if (c.axisZ)
            {
                straight = InRange(c.nextJ + c.dir, h);
                right = InRange(c.nextI + c.dir, h);
                left = InRange(c.nextI - c.dir, h);
            }
            else
            {
                straight = InRange(c.nextI + c.dir, h);
                right = InRange(c.nextJ - c.dir, h);
                left = InRange(c.nextJ + c.dir, h);
            }

            float ws = straight ? 0.6f : 0f;
            float wr = right ? 0.2f : 0f;
            float wl = left ? 0.2f : 0f;
            float total = ws + wr + wl;
            if (total <= 0f) return TrafficTurn.Straight;

            float roll = Random.value * total;
            if (roll < ws) return TrafficTurn.Straight;
            if (roll < ws + wr) return TrafficTurn.Right;
            return TrafficTurn.Left;
        }

        static bool InRange(int index, int h) => index >= -h && index <= h;

        /// <summary>Строит путь через перекрёсток по дуге и дальше до следующей стоп-линии.</summary>
        void BeginCrossing(TrafficCar c)
        {
            int i = c.nextI, j = c.nextJ;
            Vector2 center = new Vector2(city.RoadCoord(i), city.RoadCoord(j));
            float hw = city.HalfRoad;
            bool axisZ = c.axisZ;
            int d = c.dir;
            Vector2 entryPoint = c.pos;

            scratch.Clear();
            scratch.Add(entryPoint);

            bool nAxisZ;
            int nDir, nRoad, ni, nj;
            Vector2 exitPoint;

            if (c.turn == TrafficTurn.Straight)
            {
                nAxisZ = axisZ;
                nDir = d;
                nRoad = axisZ ? i : j;
                exitPoint = axisZ
                    ? Lane(true, i, d, center.y + d * hw)
                    : Lane(false, j, d, center.x + d * hw);
                ni = axisZ ? i : i + d;
                nj = axisZ ? j + d : j;
                scratch.Add(exitPoint);
            }
            else
            {
                bool right = c.turn == TrafficTurn.Right;
                nAxisZ = !axisZ;
                nDir = axisZ ? (right ? d : -d) : (right ? -d : d);

                if (axisZ)
                {
                    nRoad = j;
                    exitPoint = Lane(false, j, nDir, center.x + nDir * hw);
                    ni = i + nDir;
                    nj = j;
                }
                else
                {
                    nRoad = i;
                    exitPoint = Lane(true, i, nDir, center.y + nDir * hw);
                    ni = i;
                    nj = j + nDir;
                }

                // Контрольная точка дуги — пересечение осей входной и выходной полос.
                Vector2 control = axisZ
                    ? new Vector2(entryPoint.x, exitPoint.y)
                    : new Vector2(exitPoint.x, entryPoint.y);

                for (int s = 1; s <= ArcSteps; s++)
                {
                    float t = s / (float)ArcSteps;
                    float u = 1f - t;
                    scratch.Add(u * u * entryPoint + 2f * u * t * control + t * t * exitPoint);
                }
            }

            int crossEnd = scratch.Count - 1;

            Vector2 nextEntry = nAxisZ
                ? Lane(true, nRoad, nDir, city.RoadCoord(nj) - nDir * hw)
                : Lane(false, nRoad, nDir, city.RoadCoord(ni) - nDir * hw);
            scratch.Add(nextEntry);

            c.path = scratch.ToArray();
            c.pi = 1;
            c.crossEnd = crossEnd;
            c.crossing = true;
            c.crossI = i;
            c.crossJ = j;

            c.axisZ = nAxisZ;
            c.dir = nDir;
            c.roadIdx = nRoad;
            c.nextI = ni;
            c.nextJ = nj;
            c.entry = nextEntry;
            c.hasEntry = true;
            c.turn = PickTurn(c);
        }

        // ------------------------------------------------------------------ появление
        void TrySpawn()
        {
            int h = city.halfBlocks;
            float hw = city.HalfRoad;

            for (int attempt = 0; attempt < 14; attempt++)
            {
                bool axisZ = Random.value < 0.5f;
                int road = Random.Range(-h, h + 1);
                int dir = Random.value < 0.5f ? 1 : -1;
                int k = Random.Range(-h, h + 1);      // индекс перекрёстка впереди
                int prev = k - dir;
                if (!InRange(prev, h)) continue;

                float segStart = city.RoadCoord(prev) + dir * hw;
                float segEnd = city.RoadCoord(k) - dir * hw;
                float along = Mathf.Lerp(segStart, segEnd, Random.Range(0.1f, 0.7f));
                Vector2 pos = Lane(axisZ, road, dir, along);

                float dist = Vector2.Distance(pos, playerPos);
                if (dist < spawnMin || dist > spawnMax) continue;
                if (TooClose(pos, 12f)) continue;

                SpawnCar(axisZ, road, dir, k, pos, Lane(axisZ, road, dir, segEnd));
                return;
            }
        }

        bool TooClose(Vector2 pos, float radius)
        {
            float r2 = radius * radius;
            for (int n = 0; n < cars.Count; n++)
                if (cars[n] != null && (cars[n].pos - pos).sqrMagnitude < r2) return true;
            return (playerPos - pos).sqrMagnitude < r2;
        }

        void SpawnCar(bool axisZ, int road, int dir, int k, Vector2 pos, Vector2 entry)
        {
            TrafficCar c = pool.Count > 0 ? pool.Pop() : BuildCar();
            if (c == null) return;

            c.uid = ++uidCounter;
            c.axisZ = axisZ;
            c.dir = dir;
            c.roadIdx = road;
            c.nextI = axisZ ? road : k;
            c.nextJ = axisZ ? k : road;
            c.pos = pos;
            c.yaw = axisZ ? (dir > 0 ? 0f : 180f) : (dir > 0 ? 90f : 270f);
            c.cruise = Random.Range(cruiseMin, cruiseMax);
            c.speed = Mathf.Min(c.cruise, 6f);
            c.entry = entry;
            c.hasEntry = true;
            c.path = new[] { pos, entry };
            c.pi = 1;
            c.crossEnd = -1;
            c.crossing = false;
            c.stunT = 0f;
            c.stuckT = 0f;
            c.turn = PickTurn(c);

            Color color = Hex(BodyColors[Random.Range(0, BodyColors.Length)]);
            c.bodyRenderer.sharedMaterial = city.GetMaterial(color);

            c.transform.SetPositionAndRotation(
                new Vector3(pos.x, 0.02f, pos.y), Quaternion.Euler(0f, c.yaw, 0f));
            c.gameObject.SetActive(true);
            c.rb.position = c.transform.position;
            c.rb.rotation = c.transform.rotation;
            cars.Add(c);
        }

        void Release(int index)
        {
            TrafficCar c = cars[index];
            cars.RemoveAt(index);
            c.gameObject.SetActive(false);
            pool.Push(c);
        }

        // ------------------------------------------------------------------ коробка-машина
        TrafficCar BuildCar()
        {
            GameObject go = new GameObject("Traffic Car");
            go.transform.SetParent(root, false);

            BoxCollider col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.85f, 0f);
            col.size = new Vector3(1.9f, 1.4f, 4.4f);

            Rigidbody rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            TrafficCar car = go.AddComponent<TrafficCar>();
            car.sys = this;
            car.rb = rb;
            car.length = 4.4f;

            Material glass = city.GetMaterial(Hex("#1d2733"));
            Material tire = city.GetMaterial(Hex("#111114"));
            Material head = city.GetMaterial(Hex("#f4f0d8"));
            Material tail = city.GetMaterial(Hex("#c01818"));

            GameObject body = Part(go.transform, "Body", new Vector3(0f, 0.6f, 0f), new Vector3(1.9f, 0.7f, 4.4f), glass);
            car.bodyRenderer = body.GetComponent<MeshRenderer>();
            Part(go.transform, "Cabin", new Vector3(0f, 1.2f, -0.2f), new Vector3(1.6f, 0.6f, 2.2f), glass);

            Part(go.transform, "WheelFL", new Vector3(-0.95f, 0.35f, 1.4f), new Vector3(0.25f, 0.7f, 0.7f), tire);
            Part(go.transform, "WheelFR", new Vector3(0.95f, 0.35f, 1.4f), new Vector3(0.25f, 0.7f, 0.7f), tire);
            Part(go.transform, "WheelRL", new Vector3(-0.95f, 0.35f, -1.4f), new Vector3(0.25f, 0.7f, 0.7f), tire);
            Part(go.transform, "WheelRR", new Vector3(0.95f, 0.35f, -1.4f), new Vector3(0.25f, 0.7f, 0.7f), tire);

            Part(go.transform, "HeadL", new Vector3(-0.65f, 0.65f, 2.2f), new Vector3(0.4f, 0.2f, 0.05f), head);
            Part(go.transform, "HeadR", new Vector3(0.65f, 0.65f, 2.2f), new Vector3(0.4f, 0.2f, 0.05f), head);
            Part(go.transform, "TailL", new Vector3(-0.65f, 0.65f, -2.2f), new Vector3(0.4f, 0.2f, 0.05f), tail);
            Part(go.transform, "TailR", new Vector3(0.65f, 0.65f, -2.2f), new Vector3(0.4f, 0.2f, 0.05f), tail);

            go.SetActive(false);
            return car;
        }

        static GameObject Part(Transform parent, string name, Vector3 pos, Vector3 size, Material material)
        {
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cube);
            p.name = name;
            Collider c = p.GetComponent<Collider>();
            if (c != null) Destroy(c);
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localScale = size;
            p.GetComponent<MeshRenderer>().sharedMaterial = material;
            return p;
        }

        static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.magenta;
        }

        // ------------------------------------------------------------------ удары
        public void OnCarCollision(TrafficCar car, Collision collision)
        {
            if (target == null || collision == null) return;

            Transform other = collision.transform;
            bool isPlayer = other == target || other.IsChildOf(target) || target.IsChildOf(other);
            if (!isPlayer) return;

            float impact = collision.relativeVelocity.magnitude;
            if (impact < crashMinSpeed) return;

            car.stunT = stunSeconds;
            car.speed = 0f;
            CarHit?.Invoke(car, impact);
        }
    }
}
