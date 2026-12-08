using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonCity
{
    /// <summary>
    /// Игровой режим: ждёт генерацию города, ставит машину игрока на правую полосу дороги, отключает камеру-исследователя
    /// и включает трафик. Создаётся сам после загрузки сцены, если есть Resources/NeonCityGameplayConfig.
    /// </summary>
    public sealed class NeonCityGameplay : MonoBehaviour
    {
        /// <summary>Тесты стриминга выключают автозапуск: они двигают цель напрямую.</summary>
        public static bool AutoStart = true;

        public CityGenerator city;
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
            var s = FindAnyObjectByType<CityGenerator>();
            if (s == null || FindAnyObjectByType<NeonCityGameplay>() != null)
                return;

            if (!s.enabled)
            {
                Debug.LogError(
                    "[NeonCity] Gameplay startup aborted: CityGenerator is disabled. " +
                    "The player car and traffic were not spawned.",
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
            g.city = s;
            g.config = cfg;
        }

        void Update()
        {
            if (Car == null || city == null || config == null)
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
            Vector3 up = Vector3.up;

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
            if (!HasNearbyShop || Car == null || city == null)
            {
                if (!HasNearbyShop)
                    NearbyShopDistance = float.PositiveInfinity;
                return;
            }

            float distance = Vector3.ProjectOnPlane(
                NearbyShopPosition - Car.transform.position,
                Vector3.up).magnitude;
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
            if (city == null || Car == null || config == null)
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
            bool stillAvailable = city.TryGetNearestShop(
                Car.transform.position,
                detectionDistance,
                out _,
                out _,
                out string currentShopId,
                out int currentStorefrontType,
                out DistrictType currentDistrict);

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
            bool found = city.TryGetNearestShop(
                Car.transform.position,
                detectionDistance,
                out Vector3 position,
                out Vector3 approachDirection,
                out string shopId,
                out int storefrontType,
                out DistrictType district);

            if (!found)
            {
                ClearNearbyShop();
                return;
            }

            Vector3 shopDelta = position - Car.transform.position;
            float distance = Vector3.ProjectOnPlane(
                shopDelta, Vector3.up).magnitude;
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

        IEnumerator StartGameplay()
        {
            // Город генерируется в Awake, но подождём кадр, чтобы всё в сцене успело стартовать.
            yield return null;

            if (city == null || !city.enabled || config == null || config.carPrefab == null)
            {
                Debug.LogError("[NeonCity] Gameplay startup aborted: city, config or player car prefab is unavailable.", this);
                startupRoutine = null;
                yield break;
            }

            float waited = 0f;
            while (!city.IsGenerated && waited < 10f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            if (!city.IsGenerated)
            {
                Debug.LogError("[NeonCity] Город не сгенерировался. Машина не создана.", this);
                startupRoutine = null;
                yield break;
            }

            Vector3 pos = city.PlayerSpawnPosition + Vector3.up * 1.2f;
            Car = Instantiate(config.carPrefab, pos, city.PlayerSpawnRotation);
            Car.name = "Player Car";
            playerBody = Car.GetComponent<Rigidbody>();
            if (playerBody == null)
                playerBody = Car.GetComponentInChildren<Rigidbody>();
            previousPlayerPosition = Car.transform.position;
            hasPreviousPlayerPosition = true;

            var explorer = FindAnyObjectByType<NeonCityExplorer>();
            if (explorer != null)
                explorer.gameObject.SetActive(false);

            if (config.enableTraffic)
            {
                var traffic = gameObject.AddComponent<TrafficSystem>();
                traffic.city = city;
                traffic.target = Car.transform;
                traffic.maxCars = config.maxTraffic;
            }

            startupComplete = true;
            startupRoutine = null;
        }

        void OnDisable()
        {
            if (!startupComplete && startupRoutine != null)
            {
                StopCoroutine(startupRoutine);
                startupRoutine = null;
            }

            ClearNearbyShop();
            PlayerSpeed = 0f;
            playerBody = null;
            hasPreviousPlayerPosition = false;
            UpdateShopInteractionReadiness();
        }

    }
}
