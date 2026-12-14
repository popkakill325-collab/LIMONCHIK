using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using static NeonCity.WorldMath;

namespace NeonCity
{
    /// <summary>
    /// Игровой режим: ждёт стартовый чанк, ставит машину игрока на правую полосу магистрали, отключает камеру-исследователя,
    /// переключает стриминг на машину и включает трафик. Создаётся сам после загрузки сцены, если есть Resources/NeonCityGameplayConfig.
    /// </summary>
    public sealed class NeonCityGameplay : MonoBehaviour
    {
        /// <summary>Тесты стриминга выключают автозапуск: они двигают цель напрямую.</summary>
        public static bool AutoStart = true;

        public ChunkStreamer streamer;
        public NeonCityGameplayConfig config;
        public GameObject Car { get; private set; }

        public bool HasNearbyShop { get; private set; }
        public float NearbyShopDistance { get; private set; } = float.PositiveInfinity;
        public Vector3 NearbyShopPosition { get; private set; }
        public Vector3 NearbyShopApproachDirection { get; private set; } = Vector3.forward;
        public string NearbyShopId { get; private set; }
        public int NearbyShopType { get; private set; }
        public DistrictType NearbyShopDistrict { get; private set; } = DistrictType.Residential;

        /// <summary>
        /// Fires only when the nearby shop changes or enters/leaves interaction range.
        /// Direction points from the entrance toward the storefront.
        /// </summary>
        public event Action<bool, string, Vector3, Vector3, int, DistrictType> ShopProximityChanged;
        public event Action<bool> ShopInteractionReadinessChanged;
        public event Action<string, int, DistrictType> ShopInteractionRequested;

        public float PlayerSpeed { get; private set; }
        public bool CanInteractWithNearbyShop =>
            HasNearbyShop && config != null &&
            NearbyShopDistance <= config.shopInteractionDistance &&
            PlayerSpeed <= config.shopMaxInteractionSpeed;

        Rigidbody playerBody;
        Vector3 previousPlayerPosition;
        bool hasPreviousPlayerPosition;
        bool hasInteractionReadiness;
        bool previousInteractionReadiness;
        float shopScanTimer;
        GameObject spawnAnchor;
        Transform previousStreamingTarget;
        Coroutine startupRoutine;
        bool startupWasStarted;
        bool startupComplete;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterSceneBootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "NeonCity")
                return;

            Boot();
        }

        static void Boot()
        {
            if (!AutoStart) return;
            var s = FindAnyObjectByType<ChunkStreamer>();
            if (s == null || FindAnyObjectByType<NeonCityGameplay>() != null)
                return;

            if (!s.enabled)
            {
                Debug.LogError(
                    "[NeonCity] Gameplay startup aborted: ChunkStreamer is disabled. " +
                    "Check the preceding ChunkStreamer error; the player car and traffic were not spawned.",
                    s);
                return;
            }
            var cfg = Resources.Load<NeonCityGameplayConfig>("NeonCityGameplayConfig");
            if (cfg == null || cfg.carPrefab == null)
            {
                Debug.LogWarning("[NeonCity] Игровой режим не запущен: нет Resources/NeonCityGameplayConfig или в нём не назначена машина.");
                return;
            }
            var go = new GameObject("Neon City Gameplay");
            var g = go.AddComponent<NeonCityGameplay>();
            g.streamer = s;
            g.config = cfg;
        }

        void Update()
        {
            if (Car == null || streamer == null || config == null)
            {
                ClearNearbyShop();
                PlayerSpeed = 0f;
                UpdateShopInteractionReadiness();
                return;
            }

            UpdatePlayerSpeed();
            RefreshNearbyShopDistance();

            shopScanTimer -= Time.unscaledDeltaTime;
            if (shopScanTimer <= 0f)
            {
                shopScanTimer = Mathf.Clamp(config.shopScanInterval, 0.05f, 1f);
                UpdateShopProximity();
            }

            UpdateShopInteractionReadiness();
        }

        void UpdateShopInteractionReadiness()
        {
            bool ready = CanInteractWithNearbyShop;
            if (hasInteractionReadiness && ready == previousInteractionReadiness)
                return;

            hasInteractionReadiness = true;
            previousInteractionReadiness = ready;

            if (!ready && ShopInteractionReadinessChanged == null)
                return;

            try
            {
                ShopInteractionReadinessChanged?.Invoke(ready);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        void UpdatePlayerSpeed()
        {
            Vector3 position = Car.transform.position;
            Vector3 up = streamer != null ? streamer.transform.up : Vector3.up;

            if (playerBody != null && !playerBody.isKinematic)
            {
                Vector3 velocity = GetBodyVelocity(playerBody);
                PlayerSpeed = Vector3.ProjectOnPlane(velocity, up).magnitude;
            }
            else
            {
                float deltaTime = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
                if (hasPreviousPlayerPosition)
                {
                    Vector3 velocity = (position - previousPlayerPosition) / deltaTime;
                    PlayerSpeed = Vector3.ProjectOnPlane(velocity, up).magnitude;
                }
            }

            if (float.IsNaN(PlayerSpeed) || float.IsInfinity(PlayerSpeed))
                PlayerSpeed = 0f;

            previousPlayerPosition = position;
            hasPreviousPlayerPosition = true;
        }

        static Vector3 GetBodyVelocity(Rigidbody body)
        {
#if UNITY_6000_0_OR_NEWER
            return body.linearVelocity;
#else
            return body.velocity;
#endif
        }

        void RefreshNearbyShopDistance()
        {
            if (!HasNearbyShop || Car == null || streamer == null)
            {
                if (!HasNearbyShop)
                    NearbyShopDistance = float.PositiveInfinity;
                return;
            }

            float distance = Vector3.ProjectOnPlane(
                NearbyShopPosition - Car.transform.position,
                streamer.transform.up).magnitude;
            NearbyShopDistance = !float.IsNaN(distance) && !float.IsInfinity(distance)
                ? distance
                : float.PositiveInfinity;
        }

        /// <summary>
        /// Requests entry into the currently selected shop. The caller should use
        /// CanInteractWithNearbyShop to show or disable its interaction control.
        /// </summary>
        public bool TryRequestNearbyShopInteraction()
        {
            if (streamer == null || Car == null || config == null)
                return false;

            UpdatePlayerSpeed();
            RefreshNearbyShopDistance();
            UpdateShopInteractionReadiness();

            if (!CanInteractWithNearbyShop ||
                string.IsNullOrWhiteSpace(NearbyShopId) ||
                ShopInteractionRequested == null)
                return false;

            // Hysteresis preserves prompt stability only. The actual input must
            // still be inside the configured interaction radius.
            float detectionDistance = config.shopInteractionDistance;
            bool stillAvailable = streamer.TryGetNearestShop(
                Car.transform.position,
                detectionDistance,
                out _,
                out _,
                out string currentShopId,
                out int currentStorefrontType,
                out DistrictType currentDistrict,
                out _);

            if (!stillAvailable ||
                !string.Equals(currentShopId, NearbyShopId, StringComparison.Ordinal))
            {
                UpdateShopProximity();
                UpdateShopInteractionReadiness();
                return false;
            }

            try
            {
                ShopInteractionRequested.Invoke(
                    currentShopId,
                    currentStorefrontType,
                    currentDistrict);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                return false;
            }
        }

        void UpdateShopProximity()
        {
            float detectionDistance = config.shopInteractionDistance +
                                     (HasNearbyShop ? config.shopExitHysteresis : 0f);
            bool found = streamer.TryGetNearestShop(
                Car.transform.position,
                detectionDistance,
                out Vector3 position,
                out Vector3 approachDirection,
                out string shopId,
                out int storefrontType,
                out DistrictType district,
                out _);

            if (!found)
            {
                ClearNearbyShop();
                return;
            }

            Vector3 shopDelta = position - Car.transform.position;
            float distance = Vector3.ProjectOnPlane(
                shopDelta, streamer.transform.up).magnitude;
            NearbyShopDistance = distance;

            bool changed = !HasNearbyShop ||
                           !string.Equals(NearbyShopId, shopId, StringComparison.Ordinal) ||
                           (NearbyShopPosition - position).sqrMagnitude > 0.04f ||
                           NearbyShopType != storefrontType ||
                           NearbyShopDistrict != district;

            if (!changed)
                return;

            HasNearbyShop = true;
            NearbyShopPosition = position;
            NearbyShopApproachDirection = approachDirection;
            NearbyShopId = shopId;
            NearbyShopType = storefrontType;
            NearbyShopDistrict = district;
            RaiseShopProximityChanged(true);
        }

        void ClearNearbyShop()
        {
            if (!HasNearbyShop)
            {
                NearbyShopDistance = float.PositiveInfinity;
                return;
            }

            HasNearbyShop = false;
            NearbyShopDistance = float.PositiveInfinity;
            RaiseShopProximityChanged(false);
        }

        void RaiseShopProximityChanged(bool available)
        {
            try
            {
                ShopProximityChanged?.Invoke(
                    available,
                    NearbyShopId,
                    NearbyShopPosition,
                    NearbyShopApproachDirection,
                    NearbyShopType,
                    NearbyShopDistrict);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        public bool TryGetNearbyShop(
            out string shopId,
            out Vector3 position,
            out Vector3 approachDirection,
            out int storefrontType,
            out DistrictType district)
        {
            shopId = NearbyShopId;
            position = NearbyShopPosition;
            approachDirection = NearbyShopApproachDirection;
            storefrontType = NearbyShopType;
            district = NearbyShopDistrict;
            return HasNearbyShop;
        }

        void Start()
        {
            BeginStartup();
        }

        void OnEnable()
        {
            if (startupWasStarted && !startupComplete && startupRoutine == null)
                BeginStartup();
        }

        void BeginStartup()
        {
            if (startupComplete || startupRoutine != null)
                return;

            startupWasStarted = true;
            startupRoutine = StartCoroutine(StartGameplay());
        }

        static bool TryResolveStartPose(out float x, out float z, out float yaw)
        {
            // Fixed eastbound lane on the origin chunk. The streamer generates this
            // chunk on demand, so every seed has a playable deterministic start.
            x = LnX(0) + Rw(0) + 14f;
            z = LnZ(0) - LANE;
            yaw = 90f;
            return !float.IsNaN(x) && !float.IsInfinity(x) &&
                   !float.IsNaN(z) && !float.IsInfinity(z);
        }

        IEnumerator StartGameplay()
        {
            // Let StartCoroutine return its handle before this routine can finish.
            yield return null;

            if (streamer == null || !streamer.enabled || streamer.config == null ||
                config == null || config.carPrefab == null)
            {
                Debug.LogError(
                    "[NeonCity] Gameplay startup aborted: streamer, world config or player car prefab is unavailable.",
                    this);
                startupRoutine = null;
                yield break;
            }

            // Spawn at the same origin-road position for every run. World geometry is
            // generated from the configured seed as the spawn anchor requests its chunk.
            if (!TryResolveStartPose(
                    out float x,
                    out float z,
                    out float startYaw))
            {
                Debug.LogError(
                    "[NeonCity] The deterministic spawn position could not be resolved.",
                    this);
                startupRoutine = null;
                yield break;
            }

            Vector2Int chunk = new Vector2Int(
                Mathf.FloorToInt(x / CH),
                Mathf.FloorToInt(z / CH));

            // The explorer camera may be parked in a distant district. Anchor streaming
            // to the actual spawn point so the required start chunk is guaranteed to load.
            previousStreamingTarget = streamer.target;
            spawnAnchor = new GameObject("Player Spawn Anchor");
            Quaternion startRotation =
                streamer.transform.rotation * Quaternion.Euler(0f, startYaw, 0f);
            spawnAnchor.transform.SetPositionAndRotation(
                streamer.WorldPosition(x, z),
                startRotation);
            streamer.target = spawnAnchor.transform;

            float waited = 0f;
            while (streamer != null && streamer.enabled &&
                   (streamer.IsPreloading || !streamer.Chunks.ContainsKey(chunk)) &&
                   waited < 90f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            if (streamer == null || !streamer.enabled)
            {
                Debug.LogError("[NeonCity] ChunkStreamer был отключён во время стартовой загрузки. Машина не создана.");
                ReleaseSpawnAnchor(true);
                startupRoutine = null;
                yield break;
            }

            if (streamer.IsPreloading || !streamer.Chunks.ContainsKey(chunk))
            {
                Debug.LogError(
                    "[NeonCity] Стартовое кольцо вокруг чанка " + chunk +
                    " не было полностью сгенерировано за 90 секунд. Машина не создана.");
                ReleaseSpawnAnchor(true);
                startupRoutine = null;
                yield break;
            }

            Vector3 pos = streamer.WorldPosition(x, z) +
                          streamer.transform.up * 1.2f;
            Car = Instantiate(config.carPrefab, pos, startRotation);

            // The supplied vehicle prefab has an empty container root and keeps its
            // Rigidbody, controller, cameras and overlay as sibling children. The
            // Rigidbody object must be the gameplay root: every world system consumes
            // Car.transform as the player's authoritative position.
            Rigidbody body = Car.GetComponent<Rigidbody>();
            if (body == null)
            {
                body = Car.GetComponentInChildren<Rigidbody>();
                if (body != null && body.transform != Car.transform)
                {
                    Transform container = Car.transform;
                    body.transform.SetParent(container.parent, true);

                    // Keep the existing prefab hierarchy and every serialized reference,
                    // but make cameras, PlayerInput/controller and UI follow the physics body.
                    while (container.childCount > 0)
                        container.GetChild(0).SetParent(body.transform, true);

                    Destroy(container.gameObject);
                    Car = body.gameObject;
                }
            }

            Car.name = "Player Car";
            DisableLegacyVehicleScreenOverlay(Car);
            playerBody = body;
            Car.AddComponent<NeonCityAudio>();
            previousPlayerPosition = Car.transform.position;
            hasPreviousPlayerPosition = true;

            var explorer = FindAnyObjectByType<NeonCityExplorer>();
            if (explorer != null)
                explorer.gameObject.SetActive(false);

            streamer.target = Car.transform;
            ReleaseSpawnAnchor(false);

            if (config.enableTraffic)
            {
                var traffic = gameObject.AddComponent<TrafficSystem>();
                traffic.streamer = streamer;
                traffic.target = Car.transform;
                traffic.maxCars = config.maxTraffic;
                if (config.trafficPrefabs != null && config.trafficPrefabs.Length > 0)
                    traffic.carPrefabs = config.trafficPrefabs;
            }

            startupComplete = true;
            startupRoutine = null;
        }

        static void DisableLegacyVehicleScreenOverlay(GameObject vehicle)
        {
            if (vehicle == null)
                return;

            // Ezereal ships a full-screen English help canvas with an opaque backdrop.
            // Keep the separate cockpit Canvas; disable only the screen-space overlay.
            Transform[] hierarchy = vehicle.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < hierarchy.Length; i++)
            {
                Transform item = hierarchy[i];
                if (!string.Equals(item.name, "Overlay Canvas", StringComparison.Ordinal))
                    continue;

                item.gameObject.SetActive(false);
                Debug.Log("[NeonCity] Отключён старый экранный интерфейс Ezereal. Приборная панель в кабине сохранена.", vehicle);
                return;
            }
        }

        void ReleaseSpawnAnchor(bool restorePreviousTarget)
        {
            if (spawnAnchor == null)
                return;

            if (restorePreviousTarget && streamer != null &&
                streamer.target == spawnAnchor.transform)
                streamer.target = previousStreamingTarget;

            Destroy(spawnAnchor);
            spawnAnchor = null;
            previousStreamingTarget = null;
        }

        void OnDisable()
        {
            if (!startupComplete && startupRoutine != null)
            {
                StopCoroutine(startupRoutine);
                startupRoutine = null;
                ReleaseSpawnAnchor(true);
            }

            ClearNearbyShop();
            PlayerSpeed = 0f;
            playerBody = null;
            hasPreviousPlayerPosition = false;
            UpdateShopInteractionReadiness();
        }

        void OnDestroy()
        {
            ReleaseSpawnAnchor(true);
        }
    }
}
