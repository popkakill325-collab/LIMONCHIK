using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using static NeonCity.WorldMath;
using Debug = UnityEngine.Debug;

namespace NeonCity
{
    /// <summary>
    /// Loads pre-baked chunk prefabs around the target. No procedural geometry is generated at runtime.
    /// Each chunk is an independent Addressables instance and releases its dependencies when unloaded.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChunkStreamer : MonoBehaviour
    {
        static readonly ProfilerMarker UpdateMarker =
            new ProfilerMarker("GBC.ChunkStreamer.Update");
        static readonly ProfilerMarker UnloadScanMarker =
            new ProfilerMarker("GBC.ChunkStreamer.UnloadScan");
        static readonly ProfilerMarker CandidateSelectionMarker =
            new ProfilerMarker("GBC.ChunkStreamer.SelectCandidate");
        static readonly ProfilerMarker StartLoadMarker =
            new ProfilerMarker("GBC.ChunkStreamer.StartAddressablesInstantiate");

        const int MaxUnloadChecksPerFrame = 32;
        const float TeleportDisplacement = CH * 0.75f;

        public WorldConfig config;
        public Transform target;

        [Tooltip("Load the start area from the baked manifest after the scene starts.")]
        public bool preloadAtStart = true;

        public event Action<ChunkView> ChunkLoaded;
        public event Action<ChunkView> ChunkUnloaded;

        readonly Dictionary<Vector2Int, ChunkView> chunks = new Dictionary<Vector2Int, ChunkView>();
        readonly Dictionary<Vector2Int, AsyncOperationHandle<GameObject>> handles =
            new Dictionary<Vector2Int, AsyncOperationHandle<GameObject>>();
        readonly List<Vector2Int> unloadCandidates = new List<Vector2Int>(32);
        int unloadCandidateIndex;

        AsyncOperationHandle<GameObject> pendingHandle;
        bool hasPendingHandle;
        bool initialized;
        bool busy;
        bool preloading;
        int loadRadius;
        int unloadRadius;

        [Header("Directional prefetch")]
        [Min(0f)] public float prefetchSpeedThreshold = 18f;
        [Range(0, 2)] public int directionalPrefetchRings = 1;

        Transform previousTarget;
        Vector3 previousTargetLocalPosition;
        bool hasPreviousTargetPosition;

        // Candidate selection is only repeated when the streaming plan can have changed.
        // A successful load dirties the plan so the next missing chunk is selected.
        Vector2Int previousChunkCenter;
        bool hasPreviousChunkCenter;
        bool previousMovingFast;
        int previousPrefetchRings;
        Vector2 previousDirection;
        bool hasPreviousDirection;
        bool needsSchedule = true;
        bool needsUnloadScan;

        const float InitialRetryDelay = 1f;
        const float MaxRetryDelay = 30f;
        float retryDelay = InitialRetryDelay;
        float retryAt;
        bool hasLoadRetry;

        public IReadOnlyDictionary<Vector2Int, ChunkView> Chunks => chunks;
        public int LoadedChunkCount => chunks.Count;
        public int ActiveSeed => config != null && config.bakedCity != null ? config.bakedCity.seed : 0;
        public float ChunkSize => CH;

        public Vector3 WorldPosition(float x, float z)
        {
            return transform.TransformPoint(new Vector3(x, WorldMath.Ground(x, z), z));
        }

        /// <summary>Transforms a generator-space position using an already evaluated ground height.</summary>
        public Vector3 WorldPosition(float x, float z, float groundHeight)
        {
            return transform.TransformPoint(new Vector3(x, groundHeight, z));
        }

        /// <summary>Resolves the baked district for a world-space position.</summary>
        public bool TryGetDistrictAt(Vector3 worldPosition, out DistrictType district)
        {
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            return TryGetDistrictAtLocal(local.x, local.z, out district);
        }

        /// <summary>Resolves a district directly from generator-space X/Z coordinates.</summary>
        public bool TryGetDistrictAtLocal(float localX, float localZ, out DistrictType district)
        {
            district = DistrictType.Residential;
            if (!initialized || !IsFinite(localX) || !IsFinite(localZ))
                return false;

            var coordinate = new Vector2Int(
                Mathf.FloorToInt(localX / CH),
                Mathf.FloorToInt(localZ / CH));

            return chunks.TryGetValue(coordinate, out ChunkView view) &&
                   view != null &&
                   view.TryGetDistrict(localX, localZ, out district);
        }

        /// <summary>Resolves the baked road surface under a world-space position.</summary>
        public bool TryGetRoadAt(
            Vector3 worldPosition,
            out RoadLine road,
            out float lateralOffset)
        {
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            return TryGetRoadAtLocal(local.x, local.z, out road, out lateralOffset);
        }

        /// <summary>
        /// Resolves a road from the loaded chunk's baked road graph.
        /// lateralOffset is signed from the road centre line (X for vertical roads, Z for horizontal roads).
        /// </summary>
        public bool TryGetRoadAtLocal(
            float localX,
            float localZ,
            out RoadLine road,
            out float lateralOffset)
        {
            road = null;
            lateralOffset = 0f;
            if (!initialized || float.IsNaN(localX) || float.IsInfinity(localX) ||
                float.IsNaN(localZ) || float.IsInfinity(localZ))
                return false;

            Vector2Int coordinate = new Vector2Int(
                Mathf.FloorToInt(localX / CH),
                Mathf.FloorToInt(localZ / CH));

            if (!chunks.TryGetValue(coordinate, out ChunkView view) ||
                view == null || view.roadSegments == null)
                return false;

            float nearestDistance = float.MaxValue;
            for (int i = 0; i < view.roadSegments.Length; i++)
            {
                RoadLine candidate = view.roadSegments[i];
                if (candidate == null)
                    continue;

                float along = candidate.alongZ ? localZ : localX;
                if (along < candidate.from - 0.01f || along > candidate.to + 0.01f)
                    continue;

                float offset = candidate.alongZ
                    ? localX - candidate.pos
                    : localZ - candidate.pos;
                float distance = Mathf.Abs(offset);
                if (distance > candidate.halfW || distance >= nearestDistance)
                    continue;

                nearestDistance = distance;
                road = candidate;
                lateralOffset = offset;
            }

            return road != null;
        }

        /// <summary>
        /// Finds the nearest generated shop in currently loaded chunks.
        /// Distance is measured in world metres; unloaded chunks are intentionally ignored.
        /// </summary>
        public bool TryGetNearestShop(
            Vector3 worldPosition,
            float maxDistance,
            out Vector3 shopWorldPosition,
            out ChunkView owner)
        {
            return TryGetNearestShop(
                worldPosition, maxDistance,
                out shopWorldPosition, out _, out _, out _, out owner);
        }

        public bool TryGetNearestShop(
            Vector3 worldPosition,
            float maxDistance,
            out Vector3 shopWorldPosition,
            out ChunkView owner,
            out int storefrontType,
            out DistrictType district)
        {
            return TryGetNearestShop(
                worldPosition, maxDistance,
                out shopWorldPosition, out _, out storefrontType, out district, out owner);
        }

        public bool TryGetNearestShop(
            Vector3 worldPosition,
            float maxDistance,
            out Vector3 shopWorldPosition,
            out Vector3 approachDirection,
            out int storefrontType,
            out DistrictType district,
            out ChunkView owner)
        {
            return TryGetNearestShop(
                worldPosition, maxDistance,
                out shopWorldPosition, out approachDirection, out _, out storefrontType,
                out district, out owner);
        }

        public bool TryGetNearestShop(
            Vector3 worldPosition,
            float maxDistance,
            out Vector3 shopWorldPosition,
            out Vector3 approachDirection,
            out string shopId,
            out int storefrontType,
            out DistrictType district,
            out ChunkView owner)
        {
            shopWorldPosition = Vector3.zero;
            approachDirection = Vector3.forward;
            shopId = null;
            storefrontType = 0;
            district = DistrictType.Residential;
            owner = null;

            if (!initialized || maxDistance < 0f || !IsFinite(maxDistance) ||
                !IsFinite(worldPosition.x) || !IsFinite(worldPosition.y) ||
                !IsFinite(worldPosition.z))
                return false;

            Vector3 localPosition = transform.InverseTransformPoint(worldPosition);
            if (!IsFinite(localPosition.x) || !IsFinite(localPosition.z))
                return false;

            const float tieDistanceSquaredEpsilon = 0.0001f;
            float maxDistanceSq = maxDistance * maxDistance;
            float nearestDistanceSq = float.MaxValue;
            bool foundNearest = false;

            // First find the true nearest distance without applying stable-ID
            // tie-breaking. This pass is independent of chunk dictionary order.
            foreach (KeyValuePair<Vector2Int, ChunkView> entry in chunks)
            {
                ChunkView view = entry.Value;
                if (view == null || view.shops == null)
                    continue;

                for (int i = 0; i < view.shops.Length; i++)
                {
                    ShopPointData candidate = view.shops[i];
                    float dx = candidate.position.x - localPosition.x;
                    float dz = candidate.position.z - localPosition.z;
                    if (!IsFinite(dx) || !IsFinite(dz))
                        continue;

                    float distanceSq = dx * dx + dz * dz;
                    if (!IsFinite(distanceSq) || distanceSq > maxDistanceSq)
                        continue;

                    if (distanceSq < nearestDistanceSq)
                    {
                        nearestDistanceSq = distanceSq;
                        foundNearest = true;
                    }
                }
            }

            if (!foundNearest)
                return false;

            // Then choose a deterministic ID only among shops genuinely close
            // to that exact nearest distance. A farther chain can never drift
            // the selected result outside this fixed band.
            float tieDistanceLimit = nearestDistanceSq + tieDistanceSquaredEpsilon;
            ShopPointData bestShop = default;
            bool found = false;

            foreach (KeyValuePair<Vector2Int, ChunkView> entry in chunks)
            {
                ChunkView view = entry.Value;
                if (view == null || view.shops == null)
                    continue;

                for (int i = 0; i < view.shops.Length; i++)
                {
                    ShopPointData candidate = view.shops[i];
                    float dx = candidate.position.x - localPosition.x;
                    float dz = candidate.position.z - localPosition.z;
                    if (!IsFinite(dx) || !IsFinite(dz))
                        continue;

                    float distanceSq = dx * dx + dz * dz;
                    if (!IsFinite(distanceSq) || distanceSq > maxDistanceSq ||
                        distanceSq > tieDistanceLimit)
                        continue;

                    if (found && string.CompareOrdinal(candidate.shopId, bestShop.shopId) >= 0)
                        continue;

                    bestShop = candidate;
                    owner = view;
                    found = true;
                }
            }

            if (!found)
                return false;

            shopWorldPosition = transform.TransformPoint(bestShop.position);
            approachDirection = transform.TransformDirection(bestShop.approachDirection).normalized;
            shopId = bestShop.shopId;
            storefrontType = bestShop.storefrontType;
            district = bestShop.district;
            return true;
        }

        void Awake()
        {
            if (config == null)
            {
                Debug.LogError("ChunkStreamer: assign a WorldConfig.", this);
                enabled = false;
                return;
            }

            if (config.bakedCity == null)
            {
                Debug.LogError(
                    "ChunkStreamer: WorldConfig has no BakedCityManifest assigned. " +
                    "Assign a valid baked manifest before starting gameplay.",
                    this);
                enabled = false;
                return;
            }

            if (string.IsNullOrWhiteSpace(config.bakedCity.buildId))
            {
                Debug.LogError(
                    "ChunkStreamer: the assigned BakedCityManifest has no build ID. Bake the city again before starting gameplay.",
                    config.bakedCity);
                enabled = false;
                return;
            }

            if (config.bakedCity.seed != config.seed)
            {
                Debug.LogError(
                    "ChunkStreamer: WorldConfig seed (" + config.seed +
                    ") does not match the baked manifest seed (" + config.bakedCity.seed +
                    "). Bake the city again before starting gameplay.",
                    config.bakedCity);
                enabled = false;
                return;
            }

            if (!config.bakedCity.TryValidate(out string manifestError))
            {
                Debug.LogError(
                    "ChunkStreamer: the assigned BakedCityManifest is invalid: " + manifestError,
                    config.bakedCity);
                enabled = false;
                return;
            }

            if ((transform.lossyScale - Vector3.one).sqrMagnitude > 0.0001f)
            {
                Debug.LogError(
                    "ChunkStreamer must have unit world scale: 1 Unity unit equals 1 meter.",
                    this);
                enabled = false;
                return;
            }


            loadRadius = Mathf.Clamp(config.loadRadius, 1, 4);
            unloadRadius = Mathf.Clamp(config.unloadRadius, loadRadius + 1, 6);
            NoiseUtil.Seed = config.bakedCity.seed;
            initialized = true;
        }

        void OnEnable()
        {
            if (!initialized)
                return;

            if (preloadAtStart && target != null)
            {
                preloading = true;
                StartCoroutine(PreloadRoutine());
            }
        }

        void Update()
        {
            using (UpdateMarker.Auto())
                UpdateStreaming();
        }

        void UpdateStreaming()
        {
            if (!initialized || target == null)
                return;

            Vector3 position = target.position;
            Vector3 localPosition = transform.InverseTransformPoint(position);
            bool targetChanged = previousTarget != target;
            Vector3 displacement = hasPreviousTargetPosition && !targetChanged
                ? localPosition - previousTargetLocalPosition
                : Vector3.zero;

            previousTarget = target;
            previousTargetLocalPosition = localPosition;
            hasPreviousTargetPosition = true;

            // Respawns, teleports and long-distance handoffs must not look like
            // extreme vehicle velocity and bias directional prefetch in a false direction.
            Vector2 planarDisplacement = new Vector2(displacement.x, displacement.z);
            bool teleported = planarDisplacement.sqrMagnitude >
                              TeleportDisplacement * TeleportDisplacement;
            if (teleported)
            {
                displacement = Vector3.zero;
                previousMovingFast = false;
                previousPrefetchRings = 0;
                hasPreviousDirection = false;
                needsSchedule = true;
            }

            if (targetChanged)
            {
                // A gameplay handoff (explorer camera -> player car) is not movement.
                // Reset velocity history so the new target does not trigger a false
                // high-speed prefetch in an arbitrary direction.
                previousMovingFast = false;
                hasPreviousDirection = false;
                needsSchedule = true;
            }

            float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
            // Chunk offsets are expressed in the streamer's local X/Z grid. Keep
            // prefetch direction in that same space even if the world root is rotated.
            planarDisplacement = new Vector2(displacement.x, displacement.z);
            float minimumPrefetchDisplacement = prefetchSpeedThreshold * deltaTime;
            bool movingFast = planarDisplacement.sqrMagnitude >=
                              minimumPrefetchDisplacement * minimumPrefetchDisplacement;
            float planarSpeed = planarDisplacement.magnitude / deltaTime;

            // Keep the default one-ring prefetch inexpensive. Projects that allow two
            // rings can expand the look-ahead only when the vehicle is moving fast
            // enough to cross a chunk before the next Addressables load completes.
            int prefetchRings = movingFast && directionalPrefetchRings > 0 ? 1 : 0;
            if (prefetchRings > 0 && directionalPrefetchRings > 1 &&
                planarSpeed >= prefetchSpeedThreshold * 1.75f)
                prefetchRings = 2;

            if (prefetchRings != previousPrefetchRings)
            {
                previousPrefetchRings = prefetchRings;
                needsSchedule = true;
            }

            Vector2 direction = movingFast ? planarDisplacement.normalized : Vector2.zero;
            Vector2Int center = ChunkAt(position);

            bool centerChanged = !hasPreviousChunkCenter || center != previousChunkCenter;
            if (centerChanged)
            {
                previousChunkCenter = center;
                hasPreviousChunkCenter = true;
                needsSchedule = true;
                BeginUnloadScan();
            }

            if (movingFast != previousMovingFast)
            {
                previousMovingFast = movingFast;
                needsSchedule = true;
            }

            if (movingFast)
            {
                // A direction change can alter which outer-ring chunk should be prefetched.
                // Ignore tiny frame-to-frame noise to avoid rescanning while moving steadily.
                if (!hasPreviousDirection || Vector2.Dot(direction, previousDirection) < 0.985f)
                    needsSchedule = true;

                previousDirection = direction;
                hasPreviousDirection = true;
            }
            else
            {
                hasPreviousDirection = false;
            }

            if (needsUnloadScan)
            {
                using (UnloadScanMarker.Auto())
                    needsUnloadScan = UnloadOneOutsideRadius(center);
            }

            if (hasLoadRetry)
            {
                if (Time.unscaledTime < retryAt)
                    return;

                hasLoadRetry = false;
                needsSchedule = true;
            }

            if (busy || preloading || !needsSchedule)
                return;

            needsSchedule = false;

            Vector2Int best = default;
            int bestDistance = int.MaxValue;
            float bestScore = float.MaxValue;
            string bestAddress = null;
            int scanRadius = Mathf.Min(loadRadius + prefetchRings, unloadRadius);

            using (CandidateSelectionMarker.Auto())
            {
                for (int dx = -scanRadius; dx <= scanRadius; dx++)
                {
                    for (int dz = -scanRadius; dz <= scanRadius; dz++)
                    {
                        int ring = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz));
                        bool insideCore = ring <= loadRadius;
                        Vector2 offset = new Vector2(dx, dz);
                        float forwardDot = movingFast && offset.sqrMagnitude > 0f
                            ? Vector2.Dot(direction, offset.normalized)
                            : 0f;
                        bool forwardPrefetch = movingFast && !insideCore &&
                                               ring <= scanRadius && forwardDot >= 0.35f;

                        if (!insideCore && !forwardPrefetch)
                            continue;

                        Vector2Int candidate = new Vector2Int(center.x + dx, center.y + dz);
                        if (chunks.ContainsKey(candidate) ||
                            !config.bakedCity.TryGetAddress(candidate.x, candidate.y, out string address))
                            continue;

                        int distance = dx * dx + dz * dz;

                        // When moving, prioritize chunks in front of the target over lateral and
                        // rear neighbors. Give the first forward prefetch ring enough priority to
                        // load immediately after the near forward cell instead of after the whole
                        // surrounding square has been filled.
                        float score = distance - (movingFast ? forwardDot * 1.5f : 0f) -
                                      (forwardPrefetch ? 2.5f : 0f);
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestDistance = distance;
                            best = candidate;
                            bestAddress = address;
                        }
                    }
                }
            }

            if (bestDistance != int.MaxValue)
                StartCoroutine(LoadRoutine(best, bestAddress));
        }

        IEnumerator PreloadRoutine()
        {
            Transform preloadTarget = target;
            Vector2Int center = ChunkAt(preloadTarget.position);

            for (int ring = 0; ring <= loadRadius; ring++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    for (int dz = -ring; dz <= ring; dz++)
                    {
                        if (target == null || target != preloadTarget)
                        {
                            preloading = false;
                            needsSchedule = true;
                            yield break;
                        }

                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring)
                            continue;

                        Vector2Int coordinate = new Vector2Int(center.x + dx, center.y + dz);
                        if (chunks.ContainsKey(coordinate) ||
                            !config.bakedCity.TryGetAddress(coordinate.x, coordinate.y, out string address))
                            continue;

                        yield return StartCoroutine(LoadRoutine(coordinate, address));
                    }
                }
            }

            preloading = false;
            needsSchedule = true;
        }

        IEnumerator LoadRoutine(Vector2Int coordinate, string address)
        {
            busy = true;
            using (StartLoadMarker.Auto())
                pendingHandle = Addressables.InstantiateAsync(address, transform, false, false);
            hasPendingHandle = true;

            yield return pendingHandle;

            AsyncOperationHandle<GameObject> completedHandle = pendingHandle;
            pendingHandle = default;
            hasPendingHandle = false;

            if (completedHandle.Status != AsyncOperationStatus.Succeeded ||
                completedHandle.Result == null)
            {
                Exception exception = completedHandle.OperationException;
                ReleaseHandle(completedHandle);
                if (exception != null)
                    Debug.LogException(exception, this);
                else
                    Debug.LogError("ChunkStreamer: failed to load chunk " + coordinate + " (" + address + ").", this);

                busy = false;
                ScheduleLoadRetry();
                yield break;
            }

            if (!StillNeeded(coordinate))
            {
                ReleaseHandle(completedHandle);
                busy = false;
                needsSchedule = true;
                yield break;
            }

            ChunkView view = completedHandle.Result.GetComponent<ChunkView>();
            if (view == null)
            {
                Debug.LogError("Chunk prefab has no ChunkView: " + address, completedHandle.Result);
                ReleaseHandle(completedHandle);
                busy = false;
                ScheduleLoadRetry();
                yield break;
            }

            if (!config.bakedCity.TryGetChunk(coordinate.x, coordinate.y, out BakedChunkEntry manifestEntry) ||
                !string.Equals(view.contentHash, manifestEntry.contentHash, StringComparison.Ordinal))
            {
                Debug.LogError(
                    "ChunkStreamer: loaded prefab content hash does not match the baked manifest for chunk " +
                    coordinate + " (" + address + ").",
                    view);
                ReleaseHandle(completedHandle);
                busy = false;
                enabled = false;
                yield break;
            }

            if (!view.TryValidate(coordinate.x, coordinate.y, out string chunkError))
            {
                Debug.LogError(
                    "ChunkStreamer: loaded prefab for chunk " + coordinate +
                    " failed road/metadata validation: " + chunkError,
                    view);
                ReleaseHandle(completedHandle);
                busy = false;
                enabled = false;
                yield break;
            }

            hasLoadRetry = false;
            retryDelay = InitialRetryDelay;
            chunks[coordinate] = view;
            handles[coordinate] = completedHandle;
            RaiseLoaded(view);
            busy = false;
            needsSchedule = true;
        }

        void ScheduleLoadRetry()
        {
            hasLoadRetry = true;
            retryAt = Time.unscaledTime + retryDelay;
            retryDelay = Mathf.Min(retryDelay * 2f, MaxRetryDelay);
            needsSchedule = true;
        }

        void BeginUnloadScan()
        {
            unloadCandidates.Clear();
            unloadCandidates.AddRange(chunks.Keys);
            unloadCandidateIndex = 0;
            needsUnloadScan = unloadCandidates.Count > 0;
        }

        bool UnloadOneOutsideRadius(Vector2Int center)
        {
            int checks = 0;
            while (unloadCandidateIndex < unloadCandidates.Count &&
                   checks < MaxUnloadChecksPerFrame)
            {
                Vector2Int coordinate = unloadCandidates[unloadCandidateIndex++];
                checks++;

                // The snapshot can outlive an entry if another lifecycle path released it.
                if (!chunks.ContainsKey(coordinate))
                    continue;

                if (Mathf.Abs(coordinate.x - center.x) <= unloadRadius &&
                    Mathf.Abs(coordinate.y - center.y) <= unloadRadius)
                    continue;

                // Keep unloading incremental: release at most one instance per frame.
                UnloadChunk(coordinate);
                break;
            }

            bool hasMoreCandidates = unloadCandidateIndex < unloadCandidates.Count;
            if (!hasMoreCandidates)
            {
                unloadCandidates.Clear();
                unloadCandidateIndex = 0;
            }

            return hasMoreCandidates;
        }

        void UnloadChunk(Vector2Int coordinate)
        {
            if (chunks.TryGetValue(coordinate, out ChunkView view))
            {
                RaiseUnloaded(view);
                chunks.Remove(coordinate);
            }

            if (handles.TryGetValue(coordinate, out AsyncOperationHandle<GameObject> handle))
            {
                handles.Remove(coordinate);
                ReleaseHandle(handle);
            }
        }

        bool StillNeeded(Vector2Int coordinate)
        {
            if (target == null || !config.bakedCity.Contains(coordinate.x, coordinate.y))
                return false;

            Vector2Int center = ChunkAt(target.position);
            return Mathf.Abs(coordinate.x - center.x) <= unloadRadius &&
                   Mathf.Abs(coordinate.y - center.y) <= unloadRadius;
        }

        Vector2Int ChunkAt(Vector3 position)
        {
            Vector3 local = transform.InverseTransformPoint(position);
            return new Vector2Int(
                Mathf.FloorToInt(local.x / CH),
                Mathf.FloorToInt(local.z / CH));
        }

        void RaiseLoaded(ChunkView view)
        {
            try { ChunkLoaded?.Invoke(view); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        void RaiseUnloaded(ChunkView view)
        {
            try { ChunkUnloaded?.Invoke(view); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        static void ReleaseHandle(AsyncOperationHandle<GameObject> handle)
        {
            if (!handle.IsValid())
                return;

            if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
                Addressables.ReleaseInstance(handle);
            else
                Addressables.Release(handle);
        }

        static void ReleaseCancelledHandle(AsyncOperationHandle<GameObject> handle)
        {
            ReleaseHandle(handle);
        }

        static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        void ReleaseAllLoadedChunks()
        {
            foreach (KeyValuePair<Vector2Int, ChunkView> pair in chunks)
                RaiseUnloaded(pair.Value);

            chunks.Clear();

            foreach (KeyValuePair<Vector2Int, AsyncOperationHandle<GameObject>> pair in handles)
                ReleaseHandle(pair.Value);

            handles.Clear();
        }

        void ReleasePendingHandle()
        {
            if (!hasPendingHandle)
                return;

            AsyncOperationHandle<GameObject> handle = pendingHandle;
            pendingHandle = default;
            hasPendingHandle = false;

            if (!handle.IsValid())
                return;

            if (handle.IsDone)
                ReleaseHandle(handle);
            else
                handle.Completed += ReleaseCancelledHandle;
        }

        void OnDisable()
        {
            StopAllCoroutines();
            busy = false;
            preloading = false;
            needsSchedule = true;
            previousTarget = null;
            hasPreviousTargetPosition = false;
            hasPreviousChunkCenter = false;
            hasPreviousDirection = false;
            previousMovingFast = false;
            previousPrefetchRings = 0;
            needsUnloadScan = false;
            unloadCandidates.Clear();
            unloadCandidateIndex = 0;
            hasLoadRetry = false;
            retryAt = 0f;
            retryDelay = InitialRetryDelay;
            ReleasePendingHandle();
            ReleaseAllLoadedChunks();
        }

        void OnDestroy()
        {
            ReleasePendingHandle();
            ReleaseAllLoadedChunks();
        }

        /// <summary>Deterministic terrain height for gameplay systems that need ground placement.</summary>
        public static float GroundHeight(float x, float z) => Ground(x, z);
    }
}