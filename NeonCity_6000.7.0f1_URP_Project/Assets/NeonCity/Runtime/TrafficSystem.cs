using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using Unity.Profiling;
#endif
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
        [Tooltip("Обязательные визуальные префабы машин в метрах, лицом к +Z. Без назначенных моделей трафик не создаётся.")]
        public GameObject[] carPrefabs;

        [Header("Количество и дистанции (метры)")]
        public int maxCars = 18;
        public float spawnMin = 32f, spawnMax = 68f, despawnDist = 92f;

        [Header("Скорость (м/с)")]
        public float cruiseMin = 7.2f, cruiseMax = 11.6f, highwayBoost = 1.3f;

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
        readonly List<GameObject> usableCarPrefabs = new List<GameObject>();
        Transform root;
        float spawnT;
        int uidCounter;
        bool warnedMissingPrefabs;
        bool prewarming;

        void OnValidate()
        {
            SanitizeSettings();
        }

        void SanitizeSettings()
        {
            maxCars = Mathf.Clamp(maxCars, 0, 40);

            if (!IsFinite(spawnMin)) spawnMin = 32f;
            if (!IsFinite(spawnMax)) spawnMax = 68f;
            if (!IsFinite(despawnDist)) despawnDist = 92f;
            spawnMin = Mathf.Clamp(spawnMin, 8f, 200f);
            spawnMax = Mathf.Clamp(spawnMax, spawnMin + 4f, 240f);
            despawnDist = Mathf.Clamp(despawnDist, spawnMax + 8f, 320f);

            if (!IsFinite(cruiseMin)) cruiseMin = 7.2f;
            if (!IsFinite(cruiseMax)) cruiseMax = 11.6f;
            if (!IsFinite(highwayBoost)) highwayBoost = 1.3f;
            cruiseMin = Mathf.Clamp(cruiseMin, 2f, 40f);
            cruiseMax = Mathf.Clamp(cruiseMax, cruiseMin + 0.5f, 50f);
            highwayBoost = Mathf.Clamp(highwayBoost, 0.8f, 2f);

            if (!IsFinite(crashMinSpeed)) crashMinSpeed = 2f;
            if (!IsFinite(detachSpeed)) detachSpeed = 7f;
            if (!IsFinite(crashDespawnSeconds)) crashDespawnSeconds = 8f;
            crashMinSpeed = Mathf.Clamp(crashMinSpeed, 0.5f, 30f);
            detachSpeed = Mathf.Clamp(detachSpeed, crashMinSpeed, 40f);
            crashDespawnSeconds = Mathf.Clamp(crashDespawnSeconds, 1f, 30f);
        }

        static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        void Start()
        {
            SanitizeSettings();
            if (streamer == null) streamer = FindAnyObjectByType<ChunkStreamer>();
            if (streamer == null || streamer.config == null)
            {
                Debug.LogError("TrafficSystem: нужен ChunkStreamer в сцене.", this);
                enabled = false;
                return;
            }

            usableCarPrefabs.Clear();
            if (carPrefabs != null)
            {
                for (int i = 0; i < carPrefabs.Length; i++)
                {
                    GameObject candidate = carPrefabs[i];
                    if (HasUsableVisualPrefab(candidate) && !usableCarPrefabs.Contains(candidate))
                        usableCarPrefabs.Add(candidate);
                }
            }

            if (usableCarPrefabs.Count == 0)
            {
                WarnMissingPrefabs();
                enabled = false;
                return;
            }

            if (target == null) target = streamer.target;

            root = new GameObject("Traffic").transform;
            root.SetParent(streamer.transform, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;

            StartCoroutine(PrewarmPool());
        }

        IEnumerator PrewarmPool()
        {
            prewarming = true;
            // Warm only the first two vehicles. The remaining capacity is created
            // lazily when traffic actually needs it, avoiding a maxCars-sized
            // scene-startup burst and unnecessary resident objects in quiet scenes.
            int warmCount = Mathf.Min(Mathf.Max(0, maxCars), 2);

            for (int i = 0; i < warmCount; i++)
            {
                TrafficCar car;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
                using (PrewarmBuildMarker.Auto())
                    car = Build();
#else
                car = Build();
#endif
                if (car == null)
                    break;

                car.gameObject.SetActive(false);
                pool.Push(car);
                yield return null;
            }

            prewarming = false;
        }

        // ------------------------------------------------------------ помощники координат
        Vector2 ToMeters(Vector3 worldPosition)
        {
            Vector3 local = streamer.transform.InverseTransformPoint(worldPosition);
            return new Vector2(local.x, local.z);
        }
        static Vector2 UPos(TrafficCar c) => c.alongZ ? new Vector2(c.lateral, c.along) : new Vector2(c.along, c.lateral);
        static float LaneCoord(TrafficCar c)
        {
            float laneOffset = LANE * (IsHw(c.roadIdx) && c.outerLane ? 3f : 1f);
            return c.alongZ
                ? c.roadPos + laneOffset * c.dir
                : c.roadPos - laneOffset * c.dir; // правостороннее движение
        }

        static float DistrictCruiseFactor(DistrictType district)
        {
            switch (district)
            {
                case DistrictType.Downtown: return 0.72f;
                case DistrictType.Residential: return 0.80f;
                case DistrictType.Commercial: return 0.88f;
                case DistrictType.Industrial: return 0.78f;
                case DistrictType.GreenBelt: return 0.94f;
                case DistrictType.Suburban: return 1f;
                default: return 0.80f;
            }
        }

        static float DistrictTrafficChance(DistrictType district)
        {
            switch (district)
            {
                case DistrictType.Downtown: return 1f;
                case DistrictType.Commercial: return .95f;
                case DistrictType.Residential: return .76f;
                case DistrictType.Industrial: return .58f;
                case DistrictType.GreenBelt: return .3f;
                case DistrictType.Suburban: return .44f;
                default: return .76f;
            }
        }

        static float RoadTrafficChance(RoadClass roadClass)
        {
            switch (roadClass)
            {
                case RoadClass.Highway: return 1f;
                case RoadClass.Avenue: return .74f;
                default: return .48f;
            }
        }

        float RoadCruiseFactor(int roadIndex)
        {
            switch (RoadType(roadIndex))
            {
                case RoadClass.Highway: return highwayBoost;
                case RoadClass.Avenue: return 1.08f;
                default: return 0.9f;
            }
        }

        void UpdateDistrictSpeed(TrafficCar car, bool resolveDistrict = true)
        {
            if (resolveDistrict)
            {
                Vector2 position = UPos(car);
                if (streamer.TryGetDistrictAtLocal(position.x, position.y, out DistrictType district))
                    car.district = district;
            }

            car.cruise = car.baseCruise * DistrictCruiseFactor(car.district) *
                         RoadCruiseFactor(car.roadIdx);
        }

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
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
        static readonly ProfilerMarker FixedUpdateMarker =
            new ProfilerMarker("GBC.Traffic.FixedUpdate");
        static readonly ProfilerMarker StepMarker =
            new ProfilerMarker("GBC.Traffic.Step");
        static readonly ProfilerMarker BuildMarker =
            new ProfilerMarker("GBC.Traffic.BuildVehicle");
        static readonly ProfilerMarker PrewarmBuildMarker =
            new ProfilerMarker("GBC.Traffic.PrewarmBuildVehicle");
#endif

        void FixedUpdate()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            using var fixedUpdateScope = FixedUpdateMarker.Auto();
#endif
            if (target == null) return;
            float dt = Time.fixedDeltaTime;
            Vector2 pl = ToMeters(target.position);
            Quaternion cityRotation = streamer.transform.rotation;

            spawnT -= dt;
            if (!prewarming && cars.Count < maxCars && spawnT <= 0f)
            {
                spawnT = .25f;
                TrySpawn(pl, cityRotation);
            }

            for (int i = cars.Count - 1; i >= 0; i--)
            {
                var c = cars[i];
                if (c == null) { cars.RemoveAt(i); continue; }
                bool far = (UPos(c) - pl).magnitude > despawnDist;
                if (c.crashed)
                {
                    c.crashT += dt;
                    Vector2 p = ToMeters(c.transform.position);          // разбитая машина — препятствие для остальных
                    c.along = c.alongZ ? p.y : p.x; c.lateral = c.alongZ ? p.x : p.y;
                    if (c.crashT > crashDespawnSeconds || far) { cars.RemoveAt(i); Destroy(c.gameObject); }
                    continue;
                }
                if (far) { cars.RemoveAt(i); c.gameObject.SetActive(false); pool.Push(c); continue; }
                Step(c, dt, pl, cityRotation);
            }
        }

        void Step(TrafficCar c, float dt, Vector2 pl, Quaternion cityRotation)
        {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            using var stepScope = StepMarker.Auto();
#endif
            // District limits change as a vehicle crosses block boundaries, even
            // when it remains on the same road segment.
            UpdateDistrictSpeed(c);

            float tgt = c.cruise;
            float gap = GapAhead(c, pl);
            if (gap < float.MaxValue) tgt = Mathf.Min(tgt, Mathf.Max(0f, (gap - 1.6f) * 2.5f));
            tgt = Mathf.Min(tgt, CrossLimit(c));
            c.speed = Mathf.MoveTowards(c.speed, tgt, (tgt > c.speed ? 4.4f : 18f) * dt);

            float prev = c.along;
            c.along += c.dir * c.speed * dt;
            CrossCheck(c, prev);
            c.lateral = Mathf.MoveTowards(c.lateral, LaneCoord(c), 5.6f * dt);

            Vector2 u = UPos(c);
            Vector2 f = c.alongZ ? new Vector2(0, c.dir) : new Vector2(c.dir, 0);

            // All three samples lie on one axis-aligned road lane. Reuse the
            // unchanged lateral-axis road lookup instead of resolving it three times.
            RoadSample centerXRoad = SampleRoadX(u.x);
            RoadSample centerZRoad = SampleRoadZ(u.y);
            float centerY = Ground(u.x, u.y, centerXRoad, centerZRoad);

            float frontX = u.x + f.x * .8f;
            float frontZ = u.y + f.y * .8f;
            float backX = u.x - f.x * .8f;
            float backZ = u.y - f.y * .8f;

            RoadSample frontXRoad = c.alongZ ? centerXRoad : SampleRoadX(frontX);
            RoadSample frontZRoad = c.alongZ ? SampleRoadZ(frontZ) : centerZRoad;
            RoadSample backXRoad = c.alongZ ? centerXRoad : SampleRoadX(backX);
            RoadSample backZRoad = c.alongZ ? SampleRoadZ(backZ) : centerZRoad;

            float fy = Ground(frontX, frontZ, frontXRoad, frontZRoad);
            float by = Ground(backX, backZ, backXRoad, backZRoad);
            float tyaw = c.alongZ ? (c.dir > 0 ? 0f : 180f) : (c.dir > 0 ? 90f : 270f);
            c.yaw = Mathf.MoveTowardsAngle(c.yaw, tyaw, 200f * dt);
            float pitch = -Mathf.Atan2(fy - by, 1.6f) * Mathf.Rad2Deg;

            c.rb.MovePosition(streamer.WorldPosition(u.x, u.y, centerY));
            Quaternion worldRotation =
                cityRotation * Quaternion.Euler(pitch, c.yaw, 0f);
            c.rb.MoveRotation(worldRotation);

            float deg = c.speed / c.wheelRadius * Mathf.Rad2Deg * dt;
            if (c.wheels != null)
                foreach (var w in c.wheels) if (w != null) w.Rotate(Vector3.right, deg, Space.Self);
        }

        // ------------------------------------------------------------ дистанция и перекрёстки
        float GapAhead(TrafficCar c, Vector2 pl)
        {
            float best = float.MaxValue;
            foreach (var o in cars)
            {
                if (o == c || o.alongZ != c.alongZ || Mathf.Abs(o.lateral - c.lateral) > 1f) continue;
                float g = (o.along - c.along) * c.dir;
                if (g <= 0f) continue;
                g -= (o.length + c.length) * .5f;
                if (g < best) best = g;
            }
            float pa = c.alongZ ? pl.y : pl.x, pLat = c.alongZ ? pl.x : pl.y;   // игрок на нашей полосе впереди — тормозим заранее
            if (Mathf.Abs(pLat - c.lateral) < 1.4f)
            {
                float g = (pa - c.along) * c.dir - (c.length * .5f + 2f);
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
            if (d > 5.2f || d <= 0f) return float.MaxValue;
            Vector2 P = c.alongZ ? new Vector2(c.roadPos, bestC) : new Vector2(bestC, c.roadPos);
            float hx = c.alongZ ? h1 : h2, hz = c.alongZ ? h2 : h1;
            foreach (var o in cars)
            {
                if (o == c || o.alongZ == c.alongZ) continue;
                Vector2 op = UPos(o);
                if (Mathf.Abs(op.x - P.x) < hx + .8f && Mathf.Abs(op.y - P.y) < hz + .8f && (o.speed > 1f || o.crashed) && HasPriority(o, c))
                    return Mathf.Max(0f, (d - .6f) * 2.5f);
            }
            return float.MaxValue;
        }

        void CrossCheck(TrafficCar c, float prev)
        {
            if (c.ignore && Mathf.Abs(c.along - c.ignoreC) > 6f) c.ignore = false;
            int k0 = c.alongZ ? NearZ(prev) : NearX(prev);
            for (int k = k0 - 1; k <= k0 + 1; k++)
            {
                float cc = c.alongZ ? LnZ(k) : LnX(k);
                if (c.ignore && Mathf.Abs(cc - c.ignoreC) < .2f) continue;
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
            c.outerLane = false; // поворот выполняется через внутреннюю полосу перекрёстка
            c.along = oldLat; c.lateral = oldAlong;    // продолжаем с той же точки, плавно перестраиваясь на новую полосу
            UpdateDistrictSpeed(c);
            c.speed = Mathf.Min(c.speed, c.cruise * .6f);
        }

        // ------------------------------------------------------------ появление
        void TrySpawn(Vector2 pl, Quaternion cityRotation)
        {
            for (int a = 0; a < 10; a++)
            {
                bool vert = Random.value < .5f;
                int idx = vert ? NearX(pl.x + Random.Range(-spawnMax, spawnMax)) : NearZ(pl.y + Random.Range(-spawnMax, spawnMax));
                float pos = vert ? LnX(idx) : LnZ(idx);
                float along = (vert ? pl.y : pl.x) + Random.Range(spawnMin, spawnMax) * (Random.value < .5f ? -1f : 1f);
                int dir = Random.value < .5f ? 1 : -1;
                bool outerLane = IsHw(idx) && Random.value < .45f;
                float laneOffset = LANE * (outerLane ? 3f : 1f);
                float lat = vert ? pos + laneOffset * dir : pos - laneOffset * dir;
                Vector2 u = vert ? new Vector2(lat, along) : new Vector2(along, lat);

                float dist = Vector2.Distance(u, pl);
                if (dist < spawnMin || dist > spawnMax) continue;
                int kk = vert ? NearZ(along) : NearX(along);
                float kc = vert ? LnZ(kk) : LnX(kk);
                if (Mathf.Abs(along - kc) < Rw(kk) + 6f) continue;            // не на перекрёстке
                if (!streamer.TryGetRoadAtLocal(
                        u.x, u.y, out RoadLine spawnRoad, out _) ||
                    spawnRoad.alongZ != vert || spawnRoad.index != idx)
                    continue; // Traffic is spawned only on the baked road graph of a loaded chunk.

                Vector3 spawnWorldPosition = streamer.WorldPosition(u.x, u.y);
                DistrictType spawnDistrict = DistrictType.Residential;
                streamer.TryGetDistrictAtLocal(u.x, u.y, out spawnDistrict);
                if (Random.value > DistrictTrafficChance(spawnDistrict) ||
                    Random.value > RoadTrafficChance(spawnRoad.roadClass))
                    continue;

                bool busy = false;
                foreach (var o in cars) if ((UPos(o) - u).sqrMagnitude < 9f * 9f) { busy = true; break; }
                if (busy) continue;

                var car = pool.Count > 0 ? pool.Pop() : Build();
                if (car == null) return;
                car.alongZ = vert; car.roadIdx = idx; car.roadPos = pos; car.dir = dir; car.outerLane = outerLane; car.along = along; car.lateral = lat;
                car.baseCruise = Random.Range(cruiseMin, cruiseMax);
                car.district = spawnDistrict;
                // The spawn position was already resolved above; do not query the
                // same baked district blocks a second time for this new vehicle.
                UpdateDistrictSpeed(car, resolveDistrict: false);
                car.speed = car.cruise * .6f; car.ignore = false; car.crashed = false; car.crashT = 0f; car.uid = ++uidCounter;
                car.yaw = vert ? (dir > 0 ? 0f : 180f) : (dir > 0 ? 90f : 270f);
                car.rb.isKinematic = true;
                car.gameObject.SetActive(true);
                Quaternion spawnRotation =
                    cityRotation * Quaternion.Euler(0f, car.yaw, 0f);
                car.transform.SetPositionAndRotation(spawnWorldPosition, spawnRotation);
                cars.Add(car);
                return;
            }
        }

        // ------------------------------------------------------------ создание машины
        static bool HasUsableVisualPrefab(GameObject candidate)
        {
            if (candidate == null)
                return false;

            Renderer[] renderers = candidate.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled)
                    continue;

                bool activeInPrefab = true;
                for (Transform current = renderer.transform;
                     current != null;
                     current = current.parent)
                {
                    if (!current.gameObject.activeSelf)
                    {
                        activeInPrefab = false;
                        break;
                    }

                    if (current == candidate.transform)
                        break;
                }

                if (activeInPrefab)
                    return true;
            }

            return false;
        }

        TrafficCar Build()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            using var buildScope = BuildMarker.Auto();
#endif
            if (usableCarPrefabs.Count == 0)
            {
                WarnMissingPrefabs();
                return null;
            }

            GameObject prefab = usableCarPrefabs[Random.Range(0, usableCarPrefabs.Count)];

            GameObject go = Instantiate(prefab, root);
            go.name = "TrafficCar";
            go.SetActive(false);

            TrafficCar car = go.GetComponent<TrafficCar>();
            if (car == null) car = go.AddComponent<TrafficCar>();
            car.sys = this;

            // Disable scripts first. Their OnDisable callbacks can alter the hierarchy,
            // so collect the remaining components only after those callbacks have run.
            Behaviour[] behaviours = go.GetComponentsInChildren<Behaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                Behaviour behaviour = behaviours[i];
                if (behaviour != null && behaviour != car)
                    behaviour.enabled = false;
            }

            // One post-callback component snapshot replaces the separate nested-body,
            // renderer, collider and transform scans used by the old setup path.
            Component[] components = go.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                WheelCollider wheelCollider = components[i] as WheelCollider;
                if (wheelCollider != null)
                    wheelCollider.enabled = false;
            }

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.mass = 1200f;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            car.rb = rb;

            // Traffic uses one root body. Nested vehicle bodies would otherwise
            // simulate independently and detach from the kinematic traffic controller.
            for (int i = 0; i < components.Length; i++)
            {
                Rigidbody nestedBody = components[i] as Rigidbody;
                if (nestedBody == null || nestedBody == rb)
                    continue;

                nestedBody.isKinematic = true;
                nestedBody.detectCollisions = false;
                nestedBody.interpolation = RigidbodyInterpolation.None;
            }

            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < components.Length; i++)
            {
                Renderer renderer = components[i] as Renderer;
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeSelf)
                    continue;

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (!hasBounds)
            {
                Debug.LogError("TrafficSystem: vehicle prefab has no renderers: " + prefab.name, prefab);
                Destroy(go);
                return null;
            }

            bool hasSolidCollider = false;
            for (int i = 0; i < components.Length; i++)
            {
                Collider collider = components[i] as Collider;
                if (collider == null)
                    continue;

                if (collider is WheelCollider || collider.isTrigger)
                {
                    collider.enabled = false;
                    continue;
                }

                MeshCollider meshCollider = collider as MeshCollider;
                if (meshCollider != null && !meshCollider.convex)
                {
                    // A non-convex mesh cannot safely become the dynamic crash body.
                    collider.enabled = false;
                    continue;
                }

                Rigidbody attachedBody = collider.attachedRigidbody;
                if (collider.enabled && (attachedBody == null || attachedBody == rb))
                    hasSolidCollider = true;
            }

            if (!hasSolidCollider)
            {
                BoxCollider box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(bounds.center);
                box.size = bounds.size;
            }

            car.length = Mathf.Max(bounds.size.x, bounds.size.z);

            // Identify wheel pivots once, then collect each wheel's descendant renderer
            // bounds in a single hierarchy pass. Avoid scanning every component once per wheel.
            List<Transform> wheelMeshes = new List<Transform>();
            Dictionary<Transform, int> wheelMeshIndices = new Dictionary<Transform, int>();
            List<Bounds> wheelBounds = new List<Bounds>();
            List<bool> hasWheelBounds = new List<bool>();

            for (int i = 0; i < components.Length; i++)
            {
                Transform child = components[i] as Transform;
                if (child == null ||
                    child == go.transform ||
                    !HasWheelVisualName(child.name) ||
                    HasWheelVisualAncestor(child, go.transform))
                    continue;

                int wheelIndex = wheelMeshes.Count;
                wheelMeshes.Add(child);
                wheelMeshIndices.Add(child, wheelIndex);
                wheelBounds.Add(default);
                hasWheelBounds.Add(false);
            }

            for (int i = 0; i < components.Length; i++)
            {
                Renderer wheelRenderer = components[i] as Renderer;
                if (wheelRenderer == null)
                    continue;

                Bounds rendererBounds = wheelRenderer.bounds;
                for (Transform ancestor = wheelRenderer.transform;
                     ancestor != null && ancestor != go.transform;
                     ancestor = ancestor.parent)
                {
                    if (!wheelMeshIndices.TryGetValue(ancestor, out int wheelIndex))
                        continue;

                    if (hasWheelBounds[wheelIndex])
                    {
                        Bounds accumulated = wheelBounds[wheelIndex];
                        accumulated.Encapsulate(rendererBounds);
                        wheelBounds[wheelIndex] = accumulated;
                    }
                    else
                    {
                        wheelBounds[wheelIndex] = rendererBounds;
                        hasWheelBounds[wheelIndex] = true;
                    }
                }
            }

            float detectedWheelRadius = 0f;
            for (int i = wheelMeshes.Count - 1; i >= 0; i--)
            {
                if (!hasWheelBounds[i])
                {
                    wheelMeshes.RemoveAt(i);
                    wheelBounds.RemoveAt(i);
                    hasWheelBounds.RemoveAt(i);
                    continue;
                }

                Bounds wheel = wheelBounds[i];
                float radius = Mathf.Max(wheel.extents.y, wheel.extents.z);
                if (radius > 0.05f && radius < 1.5f)
                    detectedWheelRadius = Mathf.Max(detectedWheelRadius, radius);
            }

            car.wheels = wheelMeshes.ToArray();
            if (detectedWheelRadius > 0f)
                car.wheelRadius = detectedWheelRadius;

            return car;
        }

        static bool HasWheelVisualName(string objectName)
        {
            string name = objectName.ToLowerInvariant()
                .Replace(" ", string.Empty)
                .Replace("_", string.Empty)
                .Replace("-", string.Empty);

            if (name.Contains("steering") || name.Contains("collider") ||
                name.Contains("arch") || name.Contains("well") || name.EndsWith("s"))
                return false;

            return name.Contains("wheel") || name.Contains("tire") || name.Contains("tyre");
        }

        static bool HasWheelVisualAncestor(Transform candidate, Transform rootTransform)
        {
            for (Transform parent = candidate.parent;
                 parent != null && parent != rootTransform;
                 parent = parent.parent)
            {
                if (HasWheelVisualName(parent.name))
                    return true;
            }

            return false;
        }

        void WarnMissingPrefabs()
        {
            if (warnedMissingPrefabs)
                return;

            warnedMissingPrefabs = true;
            Debug.LogError(
                "TrafficSystem: traffic is enabled but no valid vehicle prefabs are assigned. " +
                "Primitive placeholder cars are intentionally disabled.",
                this);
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
            Vector3 own = car.transform.forward * car.speed;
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
                Rigidbody prb = t.GetComponent<Rigidbody>();
                if (prb == null)
                    prb = t.gameObject.AddComponent<Rigidbody>();
                prb.isKinematic = false;
                prb.detectCollisions = true;
                prb.mass = 25f;

                var rr = t.GetComponentInChildren<Renderer>();
                if (rr != null)
                {
                    bool hasDetachedCollider = false;
                    foreach (Collider partCollider in t.GetComponents<Collider>())
                    {
                        if (partCollider.enabled && !partCollider.isTrigger &&
                            !(partCollider is WheelCollider))
                        {
                            MeshCollider mesh = partCollider as MeshCollider;
                            if (mesh == null || mesh.convex)
                            {
                                hasDetachedCollider = true;
                                break;
                            }

                            partCollider.enabled = false;
                        }
                    }

                    if (!hasDetachedCollider)
                    {
                        Bounds b = rr.bounds;
                        Vector3 ls = t.lossyScale;
                        var bc = t.gameObject.AddComponent<BoxCollider>();
                        bc.center = t.InverseTransformPoint(b.center);
                        bc.size = new Vector3(
                            b.size.x / Mathf.Max(.001f, ls.x),
                            b.size.y / Mathf.Max(.001f, ls.y),
                            b.size.z / Mathf.Max(.001f, ls.z));
                    }
                }
                SetVel(prb, vel + Random.insideUnitSphere * 3f + Vector3.up * 2f);
                prb.angularVelocity = Random.insideUnitSphere * 6f;
                Destroy(t.gameObject, 6f);
            }
        }

        void OnDestroy()
        {
            StopAllCoroutines();
            prewarming = false;

            if (root != null)
                Destroy(root.gameObject);

            root = null;
            cars.Clear();
            pool.Clear();
        }
    }
}
