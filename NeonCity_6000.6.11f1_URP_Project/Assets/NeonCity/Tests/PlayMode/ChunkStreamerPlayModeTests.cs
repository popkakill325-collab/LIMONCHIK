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
        [SetUp]
        public void DisableGameplayAutoStart()
        {
            NeonCityGameplay.AutoStart = false;
        }

        [TearDown]
        public void KeepGameplayAutoStartDisabled()
        {
            // Prevent the sceneLoaded bootstrap from starting gameplay between test cases.
            NeonCityGameplay.AutoStart = false;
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
            Keyboard testKeyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.W));
            yield return null;
            Assert.That(accelerate.ReadValue<float>(), Is.GreaterThan(0.5f),
                "The W key must reach the active Accelerate action.");
            yield return new WaitForSecondsRealtime(1.5f);
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState());
            yield return new WaitForFixedUpdate();
            float forwardDistance = Vector3.Dot(
                gameplay.Car.transform.position - settledPosition,
                startForward);
            InputSystem.RemoveDevice(testKeyboard);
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
            int expectedChunkCount =
                (streamer.config.maxChunkX - streamer.config.minChunkX + 1) *
                (streamer.config.maxChunkZ - streamer.config.minChunkZ + 1);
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

            Vector2Int initialCenter = new Vector2Int(
                Mathf.FloorToInt(streamer.target.position.x / streamer.ChunkSize),
                Mathf.FloorToInt(streamer.target.position.z / streamer.ChunkSize));
            HashSet<Vector2Int> initialRegion = new HashSet<Vector2Int>();
            for (int x = -streamer.config.loadRadius; x <= streamer.config.loadRadius; x++)
                for (int z = -streamer.config.loadRadius; z <= streamer.config.loadRadius; z++)
                    initialRegion.Add(new Vector2Int(initialCenter.x + x, initialCenter.y + z));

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
            handoffTarget.transform.position = streamer.transform.TransformPoint(
                new Vector3(50f, 0f, -50f));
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

            Vector2Int newCenter = new Vector2Int(5, initialCenter.y);
            Debug.Log("[ChunkStreamer CI] CHECKPOINT 4/6: moving target and checking forward prefetch.");

            // Move above the configured runtime threshold without relying on frame rate.
            // The streamer derives velocity from frame displacement / Time.deltaTime.
            float prefetchTestSpeed = streamer.prefetchSpeedThreshold + 2f;
            streamer.target.position += Vector3.right * (streamer.ChunkSize * 5f);
            yield return null;

            Assert.That(streamer.directionalPrefetchRings, Is.GreaterThanOrEqualTo(1),
                "Directional prefetch must include at least one ring outside the load radius.");

            // This test coordinate must exist in the baked manifest; otherwise it would
            // test the city boundary rather than directional prefetch behavior.
            Vector2Int forwardPrefetch = new Vector2Int(newCenter.x + 2, newCenter.y);
            Assert.That(
                streamer.config.bakedCity.TryGetAddress(forwardPrefetch.x, forwardPrefetch.y, out string forwardAddress),
                Is.True,
                "Forward-prefetch coordinate " + forwardPrefetch + " is missing from the baked manifest.");

            // Continue at a frame-rate-independent speed just above the production threshold.
            // This keeps directional prefetch active without crossing another chunk boundary.
            yield return WaitForForwardPrefetchWhileMoving(
                streamer, newCenter, forwardPrefetch, prefetchTestSpeed, 45f);
            Debug.Log("[ChunkStreamer CI] PASS 4/6: new center and forward-prefetch chunk are loaded.");

            Debug.Log("[ChunkStreamer CI] CHECKPOINT 5/6: verifying unload events for the previous area.");
            foreach (Vector2Int coordinate in initialRegion)
            {
                Assert.That(streamer.Chunks.ContainsKey(coordinate), Is.False,
                    "A chunk outside unloadRadius remained loaded: " + coordinate + ".");
                Assert.That(unloadedAfterMove.Contains(coordinate), Is.True,
                    "Unloaded chunk did not raise its unload event: " + coordinate + ".");
            }

            Assert.That(loadedAfterMove.Contains(forwardPrefetch), Is.True,
                "Direction-aware prefetch did not raise ChunkLoaded for the forward chunk.");

            Debug.Log("[ChunkStreamer CI] PASS 5/6: old-area chunks were unloaded and unload events were raised.");
            Debug.Log("[ChunkStreamer CI] CHECKPOINT 6/6: moving outside the baked city and waiting for all handles to release.");

            streamer.target.position = new Vector3(
                streamer.ChunkSize * 12f,
                streamer.target.position.y,
                streamer.target.position.z);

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

        static IEnumerator WaitForForwardPrefetchWhileMoving(
            ChunkStreamer streamer,
            Vector2Int expectedCenter,
            Vector2Int expectedForward,
            float movementSpeed,
            float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (Time.realtimeSinceStartup < deadline &&
                   (!streamer.Chunks.ContainsKey(expectedCenter) ||
                    !streamer.Chunks.ContainsKey(expectedForward)))
            {
                streamer.target.position += Vector3.right * (movementSpeed * Time.deltaTime);
                yield return null;
            }

            Assert.That(
                streamer.Chunks.ContainsKey(expectedCenter) &&
                streamer.Chunks.ContainsKey(expectedForward),
                Is.True,
                "Streamer did not load the new center and the chunk two cells ahead while moving. " +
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
