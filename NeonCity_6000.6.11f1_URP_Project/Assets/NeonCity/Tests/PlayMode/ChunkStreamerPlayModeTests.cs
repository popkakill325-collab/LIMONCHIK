using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace NeonCity.Tests
{
    public sealed class ChunkStreamerPlayModeTests
    {
        InputSettings.BackgroundBehavior previousBackgroundBehavior;
        InputSettings.EditorInputBehaviorInPlayMode previousEditorInputBehavior;
        bool previousAutoStart;
        Keyboard testKeyboard;

        [SetUp]
        public void DisableGameplayAutoStart()
        {
            previousAutoStart = NeonCityGameplay.AutoStart;
            NeonCityGameplay.AutoStart = false;
            testKeyboard = null;

            // Batch-mode PlayMode runs have no focused Game view, so the Input System routes
            // keyboard state to the editor and the game never observes it. Real builds always
            // have focused input, so only the test environment needs to opt out of that filter.
            InputSettings settings = InputSystem.settings;
            previousBackgroundBehavior = settings.backgroundBehavior;
            previousEditorInputBehavior = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        }

        [TearDown]
        public void KeepGameplayAutoStartDisabled()
        {
            // Always remove the synthetic device, including when an assertion fails midway
            // through the coroutine. Restore all process-wide settings in the same cleanup.
            Keyboard keyboard = testKeyboard;
            testKeyboard = null;
            try
            {
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
            }
            finally
            {
                NeonCityGameplay.AutoStart = previousAutoStart;

                InputSettings settings = InputSystem.settings;
                if (settings != null)
                {
                    settings.backgroundBehavior = previousBackgroundBehavior;
                    settings.editorInputBehaviorInPlayMode = previousEditorInputBehavior;
                }
            }
        }

        [UnityTest]
        public IEnumerator GameplayBootSpawnsPlayerCarAndTrafficFromBakedCity()
        {
            NeonCityGameplay.AutoStart = true;
            Debug.Log("[NeonCity Gameplay CI] Loading the real starter scene with gameplay auto-start enabled.");

            AsyncOperation sceneLoad = SceneManager.LoadSceneAsync("NeonCity", LoadSceneMode.Single);
            Assert.That(sceneLoad, Is.Not.Null, "NeonCity must be enabled in Build Settings.");
            yield return sceneLoad;

            NeonCityGameplay gameplay = null;
            yield return WaitUntil(
                () => (gameplay = UnityEngine.Object.FindAnyObjectByType<NeonCityGameplay>()) != null,
                30f,
                "NeonCityGameplay did not bootstrap after the starter scene loaded.");

            yield return WaitUntil(
                () => gameplay.Car != null,
                90f,
                () => "Gameplay did not spawn the player vehicle after the initial chunk preload. " +
                      "Streamer state: " +
                      DescribeLoadedChunks(UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>()));

            ChunkStreamer streamer = UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>();
            Assert.That(streamer, Is.Not.Null);
            Assert.That(streamer.enabled, Is.True);
            Assert.That(streamer.target, Is.SameAs(gameplay.Car.transform),
                "Streaming must follow the player vehicle after the gameplay handoff.");

            BakedCityManifest gameplayManifest = streamer.config.bakedCity;
            Vector3 localSpawn = streamer.transform.InverseTransformPoint(gameplay.Car.transform.position);
            Vector2Int spawnChunk = new Vector2Int(
                Mathf.FloorToInt(localSpawn.x / WorldMath.CH),
                Mathf.FloorToInt(localSpawn.z / WorldMath.CH));
            Assert.That(gameplayManifest.Contains(spawnChunk.x, spawnChunk.y), Is.True,
                "The player must spawn inside the baked manifest region.");

            Vector3 localForward = streamer.transform.InverseTransformDirection(
                gameplay.Car.transform.forward).normalized;
            bool bakedRunwayAlongX =
                gameplayManifest.maxChunkX - gameplayManifest.minChunkX >=
                gameplayManifest.maxChunkZ - gameplayManifest.minChunkZ;
            Vector3 expectedForward;
            if (bakedRunwayAlongX)
                expectedForward = gameplayManifest.maxChunkX >= -gameplayManifest.minChunkX
                    ? Vector3.right
                    : Vector3.left;
            else
                expectedForward = gameplayManifest.maxChunkZ >= -gameplayManifest.minChunkZ
                    ? Vector3.forward
                    : Vector3.back;

            Assert.That(Vector3.Dot(localForward, expectedForward), Is.GreaterThan(0.99f),
                "The player must face along the longest available baked axis toward its larger runway.");

            Assert.That(gameplay.Car.GetComponent<Rigidbody>(), Is.Not.Null,
                "The Rigidbody must be on the gameplay root so streaming, traffic and shop checks track the moving vehicle.");

            Camera playerCamera = Camera.main;
            Assert.That(playerCamera, Is.Not.Null,
                "The player vehicle must activate its camera after the explorer camera is disabled.");
            Assert.That(playerCamera.transform.IsChildOf(gameplay.Car.transform), Is.True,
                "The active main camera must belong to the spawned player vehicle.");

            PlayerInput playerInput = gameplay.Car.GetComponentInChildren<PlayerInput>(true);
            Assert.That(playerInput, Is.Not.Null, "The player car must have its Input System PlayerInput component.");
            Assert.That(playerInput.actions, Is.Not.Null, "The player car must have its input action asset.");
            Assert.That(playerInput.currentActionMap, Is.Not.Null, "The player car must enable its default action map.");
            InputAction accelerate = playerInput.currentActionMap.FindAction("Accelerate", false);
            Assert.That(accelerate, Is.Not.Null, "The active Car action map must expose Accelerate.");

            yield return new WaitForSecondsRealtime(0.75f);
            Vector3 settledPosition = gameplay.Car.transform.position;
            Vector3 startForward = gameplay.Car.transform.forward;
            testKeyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.W));
            // QueueStateEvent is consumed by the next Input System update, which is not
            // guaranteed to run between two coroutine steps. Wait for the action to observe
            // the key instead of reading it after a single frame.
            float inputDeadline = Time.realtimeSinceStartup + 2f;
            while (accelerate.ReadValue<float>() <= 0.5f &&
                   Time.realtimeSinceStartup < inputDeadline)
            {
                yield return null;
            }

            Assert.That(accelerate.ReadValue<float>(), Is.GreaterThan(0.5f),
                "The W key must reach the active Accelerate action. Action enabled: " +
                accelerate.enabled + ", action map enabled: " + accelerate.actionMap.enabled +
                ", player input active: " + playerInput.inputIsActive +
                ", test keyboard enabled: " + testKeyboard.enabled +
                ", W pressed: " + testKeyboard.wKey.isPressed + ".");
            yield return new WaitForSecondsRealtime(1.5f);
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState());
            yield return new WaitForFixedUpdate();
            float forwardDistance = Vector3.Dot(
                gameplay.Car.transform.position - settledPosition,
                startForward);
            Assert.That(forwardDistance, Is.GreaterThan(0.5f),
                "Holding W must move the player vehicle forward through its PlayerInput action map.");

            TrafficSystem traffic = gameplay.GetComponent<TrafficSystem>();
            Assert.That(traffic, Is.Not.Null,
                "Gameplay configuration enables traffic, so TrafficSystem must be attached.");

            yield return WaitUntil(
                () => traffic.Cars.Count > 0,
                30f,
                () => "TrafficSystem did not spawn any configured vehicle. Loaded chunks: " +
                      DescribeLoadedChunks(streamer));

            Assert.That(traffic.Cars.Count, Is.GreaterThan(0),
                "At least one real traffic prefab must be active around the player.");

            GameObject firstPlayerCar = gameplay.Car;
            Debug.Log("[NeonCity Gameplay CI] Reloading the starter scene to verify the restart path.");
            AsyncOperation reload = SceneManager.LoadSceneAsync("NeonCity", LoadSceneMode.Single);
            Assert.That(reload, Is.Not.Null, "The starter scene must be reloadable.");
            yield return reload;

            gameplay = null;
            yield return WaitUntil(
                () => (gameplay = UnityEngine.Object.FindAnyObjectByType<NeonCityGameplay>()) != null &&
                      gameplay.Car != null,
                90f,
                "Gameplay did not bootstrap a new player vehicle after reloading the starter scene.");

            Assert.That(gameplay.Car, Is.Not.SameAs(firstPlayerCar),
                "Scene reload must create a fresh player vehicle rather than leave gameplay uninitialized.");

            streamer = UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>();
            Assert.That(streamer, Is.Not.Null);
            Assert.That(streamer.target, Is.SameAs(gameplay.Car.transform),
                "Streaming must be rebound to the new player vehicle after scene reload.");

            traffic = gameplay.GetComponent<TrafficSystem>();
            Assert.That(traffic, Is.Not.Null,
                "TrafficSystem must be recreated after restarting the scene.");
            yield return WaitUntil(
                () => traffic.Cars.Count > 0,
                30f,
                () => "AI traffic did not restart after the scene reload. " + DescribeLoadedChunks(streamer));

            Assert.That(Camera.main, Is.Not.Null,
                "The vehicle camera must be active after the scene restart.");
            Assert.That(Camera.main.transform.IsChildOf(gameplay.Car.transform), Is.True,
                "The active camera after restart must belong to the new player vehicle.");

            Debug.Log("[NeonCity Gameplay CI] PASS: player vehicle, camera, streaming and AI traffic survive a full scene restart.");
        }

        [UnityTest]
        public IEnumerator BakedCityLoadsFromPackedBundlesPrefetchesAndReleasesChunks()
        {
            Debug.Log("[ChunkStreamer CI] CHECKPOINT 0/6: loading the NeonCity bootstrap scene.");
            AsyncOperation sceneLoad = SceneManager.LoadSceneAsync("NeonCity", LoadSceneMode.Single);
            Assert.That(sceneLoad, Is.Not.Null, "NeonCity must be enabled in Build Settings.");
            yield return sceneLoad;
            Debug.Log("[ChunkStreamer CI] PASS 0/6: bootstrap scene loaded.");

            ChunkStreamer streamer = null;
            Debug.Log("[ChunkStreamer CI] CHECKPOINT 1/6: waiting for ChunkStreamer initialization.");
            yield return WaitUntil(
                () => (streamer = UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>()) != null,
                30f,
                "NeonCity scene did not create its ChunkStreamer.");
            Debug.Log("[ChunkStreamer CI] INFO: ChunkStreamer instance found; validating its config and manifest.");

            Assert.That(streamer.enabled, Is.True, "ChunkStreamer was disabled during Awake.");
            Assert.That(streamer.config, Is.Not.Null, "WorldConfig is not assigned.");
            Assert.That(streamer.target, Is.Not.Null, "Streaming target is not assigned.");
            Assert.That(streamer.ChunkSize, Is.EqualTo(96f),
                "A runtime chunk must occupy exactly 96 Unity units (meters).");
            Assert.That(streamer.transform.lossyScale, Is.EqualTo(Vector3.one),
                "The world root must remain at unit scale; do not scale the city to convert units.");
            Assert.That(
                WorldMath.CH,
                Is.EqualTo(streamer.ChunkSize).Within(0.0001f),
                "Generator and runtime use the same 96-meter chunk size.");
            Assert.That(WorldMath.S, Is.EqualTo(48f), "Road grid spacing must be 48 meters.");

            BakedCityManifest manifest = streamer.config.bakedCity;
            Assert.That(manifest, Is.Not.Null, "The scene's WorldConfig has no baked manifest.");
            Assert.That(string.IsNullOrWhiteSpace(manifest.buildId), Is.False,
                "The baked manifest must identify the build that produced its chunk assets.");
            Assert.That(manifest.seed, Is.EqualTo(streamer.config.seed),
                "The baked world must match the seed selected in WorldConfig.");
            Assert.That(
                streamer.config.TryGetBakeChunkCount(out int expectedChunkCount, out string configError),
                Is.True, configError);
            Assert.That(manifest.chunks, Has.Length.EqualTo(expectedChunkCount),
                "The baked region must match the bounds selected in WorldConfig.");
            Assert.That(manifest.TryValidate(out string manifestError), Is.True, manifestError);
            Assert.That(manifest.minChunkX, Is.EqualTo(streamer.config.minChunkX));
            Assert.That(manifest.maxChunkX, Is.EqualTo(streamer.config.maxChunkX));
            Assert.That(manifest.minChunkZ, Is.EqualTo(streamer.config.minChunkZ));
            Assert.That(manifest.maxChunkZ, Is.EqualTo(streamer.config.maxChunkZ));

            HashSet<Vector2Int> manifestCoordinates = new HashSet<Vector2Int>();
            HashSet<string> manifestAddresses = new HashSet<string>();
            foreach (BakedChunkEntry entry in manifest.chunks)
            {
                Assert.That(entry, Is.Not.Null, "Manifest contains a null chunk entry.");
                Assert.That(manifestCoordinates.Add(entry.coordinate), Is.True,
                    "Manifest contains duplicate chunk coordinates.");
                Assert.That(string.IsNullOrWhiteSpace(entry.address), Is.False,
                    "Manifest contains an empty Addressables address.");
                Assert.That(manifestAddresses.Add(entry.address), Is.True,
                    "Manifest contains duplicate Addressables addresses.");
            }

            Debug.Log("[ChunkStreamer CI] PASS 1/6: streamer config and " + expectedChunkCount + " unique manifest entries validated.");

            Vector3 initialLocalPosition =
                streamer.transform.InverseTransformPoint(streamer.target.position);
            Vector2Int initialCenter = new Vector2Int(
                Mathf.FloorToInt(initialLocalPosition.x / streamer.ChunkSize),
                Mathf.FloorToInt(initialLocalPosition.z / streamer.ChunkSize));
            Assert.That(manifest.Contains(initialCenter.x, initialCenter.y), Is.True,
                "The bootstrap camera must start inside the baked region, not merely within one preload radius.");
            int loadRadius = Mathf.Clamp(streamer.config.loadRadius, 1, 4);
            int minInitialX = Mathf.Max(manifest.minChunkX, initialCenter.x - loadRadius);
            int maxInitialX = Mathf.Min(manifest.maxChunkX, initialCenter.x + loadRadius);
            int minInitialZ = Mathf.Max(manifest.minChunkZ, initialCenter.y - loadRadius);
            int maxInitialZ = Mathf.Min(manifest.maxChunkZ, initialCenter.y + loadRadius);
            HashSet<Vector2Int> initialRegion = new HashSet<Vector2Int>();
            for (int x = minInitialX; x <= maxInitialX; x++)
            {
                for (int z = minInitialZ; z <= maxInitialZ; z++)
                {
                    Vector2Int coordinate = new Vector2Int(x, z);
                    if (manifestCoordinates.Contains(coordinate))
                        initialRegion.Add(coordinate);
                }
            }

            Assert.That(initialRegion.Count, Is.GreaterThan(0),
                "The starter target must overlap at least one chunk in the configured baked region.");

            Debug.Log("[ChunkStreamer CI] CHECKPOINT 2/6: waiting for initial preload of " +
                      initialRegion.Count + " near-player chunks.");
            yield return WaitUntil(
                () => streamer.LoadedChunkCount == initialRegion.Count,
                90f,
                () => "Initial preload timed out. Expected " + initialRegion.Count + " chunks. " +
                      DescribeLoadedChunks(streamer));
            Debug.Log("[ChunkStreamer CI] PASS 2/6: initial preload completed.");

            foreach (Vector2Int coordinate in initialRegion)
                Assert.That(streamer.Chunks.ContainsKey(coordinate), Is.True,
                    "Initial preload is missing chunk " + coordinate + ".");

            foreach (KeyValuePair<Vector2Int, ChunkView> pair in streamer.Chunks)
            {
                Assert.That(
                    pair.Value.TryValidate(pair.Key.x, pair.Key.y, out string chunkError),
                    Is.True,
                    "Loaded chunk metadata/road topology is invalid: " + chunkError);
            }

            Debug.Log("[ChunkStreamer CI] CHECKPOINT 2A/6: changing the streaming target without moving the player.");
            GameObject handoffTarget = new GameObject("Streaming Target Handoff Test");
            handoffTarget.transform.position = streamer.target.position;
            streamer.target = handoffTarget.transform;
            yield return new WaitForSeconds(1f);

            Assert.That(streamer.LoadedChunkCount, Is.EqualTo(initialRegion.Count),
                "Changing target references inside the same chunk must not be interpreted as high-speed movement or trigger directional prefetch.");

            Debug.Log("[ChunkStreamer CI] PASS 2A/6: target handoff did not create false directional prefetch.");

            Debug.Log("[ChunkStreamer CI] CHECKPOINT 3/6: validating render meshes, collision meshes and chunk metadata.");
            int totalRoadSegments = 0;
            foreach (KeyValuePair<Vector2Int, ChunkView> pair in streamer.Chunks)
            {
                ChunkView view = pair.Value;
                Assert.That(view, Is.Not.Null, "Addressables created a chunk without ChunkView.");
                Assert.That(view.cx, Is.EqualTo(pair.Key.x));
                Assert.That(view.cz, Is.EqualTo(pair.Key.y));

                MeshRenderer[] renderers = view.GetComponentsInChildren<MeshRenderer>(true);
                Assert.That(renderers.Length, Is.GreaterThan(0),
                    "Chunk " + pair.Key + " has no render geometry.");

                MeshFilter terrainFilter = null;
                foreach (MeshFilter filter in view.GetComponentsInChildren<MeshFilter>(true))
                    if (filter != null && filter.gameObject.name == "surf_Terrain")
                    {
                        terrainFilter = filter;
                        break;
                    }

                Assert.That(terrainFilter, Is.Not.Null,
                    "Chunk " + pair.Key + " has no terrain mesh.");
                Assert.That(terrainFilter.sharedMesh.bounds.size.x, Is.EqualTo(96f).Within(0.01f),
                    "Chunk " + pair.Key + " terrain width must be 96 meters.");
                Assert.That(terrainFilter.sharedMesh.bounds.size.z, Is.EqualTo(96f).Within(0.01f),
                    "Chunk " + pair.Key + " terrain depth must be 96 meters.");

                MeshCollider[] colliders = view.GetComponentsInChildren<MeshCollider>(true);
                bool hasUsableCollision = false;
                foreach (MeshCollider collider in colliders)
                    if (collider != null && collider.enabled && collider.sharedMesh != null)
                        hasUsableCollision = true;

                Assert.That(hasUsableCollision, Is.True,
                    "Chunk " + pair.Key + " has no usable baked MeshCollider.");

                Assert.That(view.roadSegments, Is.Not.Null);
                totalRoadSegments += view.roadSegments.Length;
                Assert.That(view.shops, Is.Not.Null);
                foreach (ShopPointData shop in view.shops)
                {
                    Vector3 point = shop.position;
                    Vector3 approach = shop.approachDirection;
                    Assert.That(string.IsNullOrWhiteSpace(shop.shopId), Is.False);
                    Assert.That(float.IsNaN(point.x) || float.IsInfinity(point.x), Is.False);
                    Assert.That(float.IsNaN(point.y) || float.IsInfinity(point.y), Is.False);
                    Assert.That(float.IsNaN(point.z) || float.IsInfinity(point.z), Is.False);
                    Assert.That(float.IsNaN(approach.x) || float.IsInfinity(approach.x), Is.False);
                    Assert.That(float.IsNaN(approach.y) || float.IsInfinity(approach.y), Is.False);
                    Assert.That(float.IsNaN(approach.z) || float.IsInfinity(approach.z), Is.False);
                }
            }

            Assert.That(totalRoadSegments, Is.GreaterThan(0),
                "Loaded chunks did not preserve road metadata.");
            Debug.Log("[ChunkStreamer CI] PASS 3/6: loaded chunks contain geometry, collision and road/shop metadata.");

            HashSet<Vector2Int> loadedAfterMove = new HashSet<Vector2Int>();
            HashSet<Vector2Int> unloadedAfterMove = new HashSet<Vector2Int>();
            streamer.ChunkLoaded += view =>
            {
                if (view != null)
                    loadedAfterMove.Add(new Vector2Int(view.cx, view.cz));
            };
            streamer.ChunkUnloaded += view =>
            {
                if (view != null)
                    unloadedAfterMove.Add(new Vector2Int(view.cx, view.cz));
            };

            int unloadRadius = Mathf.Clamp(streamer.config.unloadRadius, loadRadius + 1, 6);

            // Initialize before the short-circuit expression: when prefetch is disabled,
            // TryChoosePrefetchSweep is intentionally skipped and its out parameters
            // would otherwise be considered potentially unassigned by the compiler.
            Vector2Int newCenter = Vector2Int.zero;
            Vector2Int forwardPrefetch = Vector2Int.zero;
            Vector2 localDirection = Vector2.zero;
            bool canExercisePrefetch = streamer.directionalPrefetchRings > 0 &&
                TryChoosePrefetchSweep(
                    manifest,
                    initialCenter,
                    loadRadius,
                    unloadRadius,
                    out newCenter,
                    out forwardPrefetch,
                    out localDirection);

            if (canExercisePrefetch)
            {
                Debug.Log("[ChunkStreamer CI] CHECKPOINT 4/6: moving target and checking forward prefetch.");

                Assert.That(
                    streamer.config.bakedCity.TryGetAddress(
                        forwardPrefetch.x, forwardPrefetch.y, out _),
                    Is.True,
                    "Forward-prefetch coordinate " + forwardPrefetch + " is missing from the baked manifest.");

                // Start near the trailing edge of the destination chunk. This leaves
                // enough in-chunk travel for the speed threshold to register without
                // crossing into another center chunk while Addressables loads.
                Vector3 destinationLocalPosition = streamer.transform.InverseTransformPoint(
                    streamer.target.position);
                if (Mathf.Abs(localDirection.x) > 0.5f)
                {
                    destinationLocalPosition.x = (localDirection.x > 0f
                        ? newCenter.x + 0.02f
                        : newCenter.x + 0.98f) * streamer.ChunkSize;
                }
                else
                {
                    destinationLocalPosition.z = (localDirection.y > 0f
                        ? newCenter.y + 0.02f
                        : newCenter.y + 0.98f) * streamer.ChunkSize;
                }

                streamer.target.position = streamer.transform.TransformPoint(destinationLocalPosition);
                yield return null;

                float prefetchTestSpeed = Mathf.Max(
                    streamer.prefetchSpeedThreshold + 2f,
                    streamer.prefetchSpeedThreshold * 1.1f);
                Vector3 worldDirection = streamer.transform.TransformDirection(
                    new Vector3(localDirection.x, 0f, localDirection.y)).normalized;

                yield return WaitForForwardPrefetchWhileMoving(
                    streamer,
                    newCenter,
                    forwardPrefetch,
                    worldDirection,
                    prefetchTestSpeed,
                    45f);
                Debug.Log("[ChunkStreamer CI] PASS 4/6: new center and forward-prefetch chunk are loaded.");
            }
            else
            {
                Debug.Log(
                    "[ChunkStreamer CI] CHECKPOINT 4/6: configured region is too small for a complete " +
                    "directional-prefetch sweep; validating bounded-region unload instead.");

                // A 3x3 or 5x5 bake cannot both move beyond unloadRadius and retain
                // an outer prefetch ring inside its bounds. Do not invent coordinates
                // outside the manifest just to make this test pass.
                Vector3 outsideLocalPosition =
                    streamer.transform.InverseTransformPoint(streamer.target.position);
                int outsideCenterX = manifest.maxChunkX + unloadRadius + 1;
                outsideLocalPosition.x = (outsideCenterX + 0.5f) * streamer.ChunkSize;
                streamer.target.position = streamer.transform.TransformPoint(outsideLocalPosition);

                yield return WaitUntil(
                    () => streamer.LoadedChunkCount == 0,
                    45f,
                    () => "Bounded-region unload timed out. " + DescribeLoadedChunks(streamer));
            }

            Debug.Log("[ChunkStreamer CI] CHECKPOINT 5/6: verifying unload events for the previous area.");
            yield return WaitUntil(
                () => AreChunksUnloaded(streamer, initialRegion),
                45f,
                () => "Previous loaded region did not fully unload. " + DescribeLoadedChunks(streamer));

            foreach (Vector2Int coordinate in initialRegion)
            {
                Assert.That(streamer.Chunks.ContainsKey(coordinate), Is.False,
                    "A chunk outside unloadRadius remained loaded: " + coordinate + ".");
                Assert.That(unloadedAfterMove.Contains(coordinate), Is.True,
                    "Unloaded chunk did not raise its unload event: " + coordinate + ".");
            }

            if (canExercisePrefetch)
            {
                Assert.That(loadedAfterMove.Contains(forwardPrefetch), Is.True,
                    "Direction-aware prefetch did not raise ChunkLoaded for the forward chunk.");
            }

            Debug.Log("[ChunkStreamer CI] PASS 5/6: previous-area chunks were unloaded and unload events were raised.");
            Debug.Log("[ChunkStreamer CI] CHECKPOINT 6/6: moving outside the baked city and waiting for all handles to release.");

            Vector3 outsideBoundsLocal =
                streamer.transform.InverseTransformPoint(streamer.target.position);
            int outsideBoundsCenterX = manifest.maxChunkX + unloadRadius + 1;
            outsideBoundsLocal.x = (outsideBoundsCenterX + 0.5f) * streamer.ChunkSize;
            streamer.target.position = streamer.transform.TransformPoint(outsideBoundsLocal);

            yield return WaitUntil(
                () => streamer.LoadedChunkCount == 0,
                45f,
                () => "Out-of-bounds unload timed out. " + DescribeLoadedChunks(streamer));
            Debug.Log("[ChunkStreamer CI] PASS 6/6: all chunks released outside the baked city.");

            foreach (Vector2Int coordinate in loadedAfterMove)
                Assert.That(unloadedAfterMove.Contains(coordinate), Is.True,
                    "Chunk " + coordinate + " was loaded but not reported as unloaded.");

            Assert.That(streamer.LoadedChunkCount, Is.Zero,
                "Addressables chunk handles remain represented by loaded runtime chunks.");
        }

        static string DescribeLoadedChunks(ChunkStreamer streamer)
        {
            List<string> loaded = new List<string>();
            foreach (KeyValuePair<Vector2Int, ChunkView> pair in streamer.Chunks)
                loaded.Add(pair.Key.x + "," + pair.Key.y);
            loaded.Sort(StringComparer.Ordinal);

            string targetPosition = streamer.target != null
                ? streamer.target.position.ToString()
                : "<null>";

            return "loaded count: " + streamer.LoadedChunkCount +
                   "; target position: " + targetPosition +
                   "; active seed: " + streamer.ActiveSeed +
                   "; loaded coordinates: [" + string.Join("; ", loaded) + "]";
        }

        static bool AreChunksUnloaded(
            ChunkStreamer streamer,
            HashSet<Vector2Int> expectedUnloaded)
        {
            foreach (Vector2Int coordinate in expectedUnloaded)
                if (streamer.Chunks.ContainsKey(coordinate))
                    return false;

            return true;
        }

        static string DescribeStreamingState(
            ChunkStreamer streamer,
            Vector2Int expectedCenter,
            Vector2Int expectedForward)
        {
            List<string> loaded = new List<string>();
            foreach (KeyValuePair<Vector2Int, ChunkView> pair in streamer.Chunks)
                loaded.Add(pair.Key.x + "," + pair.Key.y);
            loaded.Sort(StringComparer.Ordinal);

            return "Center " + expectedCenter + " loaded: " +
                   streamer.Chunks.ContainsKey(expectedCenter) +
                   "; forward " + expectedForward + " loaded: " +
                   streamer.Chunks.ContainsKey(expectedForward) +
                   "; loaded count: " + streamer.LoadedChunkCount +
                   "; loaded coordinates: [" + string.Join("; ", loaded) + "]" +
                   "; target position: " + streamer.target.position +
                   "; prefetch threshold: " + streamer.prefetchSpeedThreshold + ".";
        }

        static bool TryChoosePrefetchSweep(
            BakedCityManifest manifest,
            Vector2Int origin,
            int loadRadius,
            int unloadRadius,
            out Vector2Int center,
            out Vector2Int forward,
            out Vector2 direction)
        {
            center = default;
            forward = default;
            direction = Vector2.zero;

            int minimumTravel = loadRadius + unloadRadius + 1;
            int forwardOffset = loadRadius + 1;
            int bestTravel = 0;

            int candidate = manifest.maxChunkX - forwardOffset;
            int travel = candidate - origin.x;
            if (origin.y >= manifest.minChunkZ && origin.y <= manifest.maxChunkZ &&
                travel >= minimumTravel)
            {
                bestTravel = travel;
                center = new Vector2Int(candidate, origin.y);
                forward = new Vector2Int(candidate + forwardOffset, origin.y);
                direction = Vector2.right;
            }

            candidate = manifest.minChunkX + forwardOffset;
            travel = origin.x - candidate;
            if (origin.y >= manifest.minChunkZ && origin.y <= manifest.maxChunkZ &&
                travel >= minimumTravel && travel > bestTravel)
            {
                bestTravel = travel;
                center = new Vector2Int(candidate, origin.y);
                forward = new Vector2Int(candidate - forwardOffset, origin.y);
                direction = Vector2.left;
            }

            candidate = manifest.maxChunkZ - forwardOffset;
            travel = candidate - origin.y;
            if (origin.x >= manifest.minChunkX && origin.x <= manifest.maxChunkX &&
                travel >= minimumTravel && travel > bestTravel)
            {
                bestTravel = travel;
                center = new Vector2Int(origin.x, candidate);
                forward = new Vector2Int(origin.x, candidate + forwardOffset);
                direction = Vector2.up;
            }

            candidate = manifest.minChunkZ + forwardOffset;
            travel = origin.y - candidate;
            if (origin.x >= manifest.minChunkX && origin.x <= manifest.maxChunkX &&
                travel >= minimumTravel && travel > bestTravel)
            {
                bestTravel = travel;
                center = new Vector2Int(origin.x, candidate);
                forward = new Vector2Int(origin.x, candidate - forwardOffset);
                direction = Vector2.down;
            }

            return bestTravel > 0;
        }

        static IEnumerator WaitForForwardPrefetchWhileMoving(
            ChunkStreamer streamer,
            Vector2Int expectedCenter,
            Vector2Int expectedForward,
            Vector3 worldDirection,
            float movementSpeed,
            float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (Time.realtimeSinceStartup < deadline &&
                   (!streamer.Chunks.ContainsKey(expectedCenter) ||
                    !streamer.Chunks.ContainsKey(expectedForward)))
            {
                streamer.target.position += worldDirection * (movementSpeed * Time.deltaTime);
                yield return null;
            }

            Assert.That(
                streamer.Chunks.ContainsKey(expectedCenter) &&
                streamer.Chunks.ContainsKey(expectedForward),
                Is.True,
                "Streamer did not load the new center and the forward prefetch chunk while moving. " +
                DescribeStreamingState(streamer, expectedCenter, expectedForward));
        }

        static IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds, string failureMessage)
        {
            return WaitUntil(condition, timeoutSeconds, () => failureMessage);
        }

        static IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds, Func<string> failureMessage)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(condition(), Is.True, failureMessage());
        }
    }
}
