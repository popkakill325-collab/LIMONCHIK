using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace NeonCity.Tests
{
    public sealed class ChunkStreamerPlayModeTests
    {
        [UnityTest]
        public IEnumerator BakedCityLoadsFromPackedBundlesPrefetchesAndReleasesChunks()
        {
            AsyncOperation sceneLoad = SceneManager.LoadSceneAsync("NeonCity", LoadSceneMode.Single);
            Assert.That(sceneLoad, Is.Not.Null, "NeonCity must be enabled in Build Settings.");
            yield return sceneLoad;

            ChunkStreamer streamer = null;
            yield return WaitUntil(
                () => (streamer = UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>()) != null,
                30f,
                "NeonCity scene did not create its ChunkStreamer.");

            Assert.That(streamer.enabled, Is.True, "ChunkStreamer was disabled during Awake.");
            Assert.That(streamer.config, Is.Not.Null, "WorldConfig is not assigned.");
            Assert.That(streamer.target, Is.Not.Null, "Streaming target is not assigned.");

            BakedCityManifest manifest = streamer.config.bakedCity;
            Assert.That(manifest, Is.Not.Null, "The scene's WorldConfig has no baked manifest.");
            Assert.That(manifest.chunks, Has.Length.EqualTo(225),
                "The full 15x15 city bake must be assigned to the runtime config.");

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

            Vector2Int initialCenter = new Vector2Int(
                Mathf.FloorToInt(streamer.target.position.x / WorldMath.CH),
                Mathf.FloorToInt(streamer.target.position.z / WorldMath.CH));
            HashSet<Vector2Int> initialRegion = new HashSet<Vector2Int>();
            for (int x = -streamer.config.loadRadius; x <= streamer.config.loadRadius; x++)
                for (int z = -streamer.config.loadRadius; z <= streamer.config.loadRadius; z++)
                    initialRegion.Add(new Vector2Int(initialCenter.x + x, initialCenter.y + z));

            yield return WaitUntil(
                () => streamer.LoadedChunkCount == initialRegion.Count,
                90f,
                "Initial preload did not load the complete near-player chunk square from packed bundles.");

            foreach (Vector2Int coordinate in initialRegion)
                Assert.That(streamer.Chunks.ContainsKey(coordinate), Is.True,
                    "Initial preload is missing chunk " + coordinate + ".");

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

                MeshCollider[] colliders = view.GetComponentsInChildren<MeshCollider>(true);
                bool hasUsableCollision = false;
                foreach (MeshCollider collider in colliders)
                    if (collider != null && collider.enabled && collider.sharedMesh != null)
                        hasUsableCollision = true;

                Assert.That(hasUsableCollision, Is.True,
                    "Chunk " + pair.Key + " has no usable baked MeshCollider.");

                Assert.That(view.roadSegments, Is.Not.Null);
                totalRoadSegments += view.roadSegments.Length;
                Assert.That(view.shopPoints, Is.Not.Null);
                foreach (Vector3 point in view.shopPoints)
                {
                    Assert.That(float.IsNaN(point.x) || float.IsInfinity(point.x), Is.False);
                    Assert.That(float.IsNaN(point.y) || float.IsInfinity(point.y), Is.False);
                    Assert.That(float.IsNaN(point.z) || float.IsInfinity(point.z), Is.False);
                }
            }

            Assert.That(totalRoadSegments, Is.GreaterThan(0),
                "Loaded chunks did not preserve road metadata.");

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

            // The test runner uses a headless Editor and frame pacing can vary substantially.
            // Keep the movement direction branch deterministic; this test targets directional
            // candidate selection, not the configured speed threshold.
            streamer.prefetchSpeedThreshold = 0.1f;
            streamer.target.position += Vector3.right * (WorldMath.CH * 5f);
            yield return null;

            // Keep moving fast inside the new chunk so direction-aware prefetch remains active.
            for (int frame = 0; frame < 90; frame++)
            {
                streamer.target.position += Vector3.right * 2f;
                yield return null;
            }

            Vector2Int forwardPrefetch = new Vector2Int(newCenter.x + 2, newCenter.y);
            yield return WaitUntil(
                () => streamer.Chunks.ContainsKey(newCenter) &&
                      streamer.Chunks.ContainsKey(forwardPrefetch),
                45f,
                () => "Streamer did not load the new center and the chunk two cells ahead while moving. " +
                      DescribeStreamingState(streamer, newCenter, forwardPrefetch));

            foreach (Vector2Int coordinate in initialRegion)
            {
                Assert.That(streamer.Chunks.ContainsKey(coordinate), Is.False,
                    "A chunk outside unloadRadius remained loaded: " + coordinate + ".");
                Assert.That(unloadedAfterMove.Contains(coordinate), Is.True,
                    "Unloaded chunk did not raise its unload event: " + coordinate + ".");
            }

            Assert.That(loadedAfterMove.Contains(forwardPrefetch), Is.True,
                "Direction-aware prefetch did not raise ChunkLoaded for the forward chunk.");

            streamer.target.position = new Vector3(
                WorldMath.CH * 12f,
                streamer.target.position.y,
                streamer.target.position.z);

            yield return WaitUntil(
                () => streamer.LoadedChunkCount == 0,
                45f,
                "Streamer did not release all loaded chunks after the target left the baked city.");

            foreach (Vector2Int coordinate in loadedAfterMove)
                Assert.That(unloadedAfterMove.Contains(coordinate), Is.True,
                    "Chunk " + coordinate + " was loaded but not reported as unloaded.");

            Assert.That(streamer.LoadedChunkCount, Is.Zero,
                "Addressables chunk handles remain represented by loaded runtime chunks.");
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
