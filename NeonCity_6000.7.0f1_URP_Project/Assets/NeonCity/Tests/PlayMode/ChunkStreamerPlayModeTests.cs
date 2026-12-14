using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace NeonCity.Tests
{
    public sealed class ChunkStreamerPlayModeTests
    {
        InputSettings.BackgroundBehavior previousBackgroundBehavior;
        InputSettings.EditorInputBehaviorInPlayMode previousEditorInputBehavior;
        bool previousAutoStart;
        Keyboard testKeyboard;
        GameObject worldRoot;
        GameObject targetObject;
        WorldConfig worldConfig;
        int previousNoiseSeed;

        [SetUp]
        public void SetUp()
        {
            previousAutoStart = NeonCityGameplay.AutoStart;
            NeonCityGameplay.AutoStart = false;
            previousNoiseSeed = NoiseUtil.Seed;
            testKeyboard = null;

            // Batch-mode PlayMode runs have no focused Game view, so route synthetic
            // keyboard input to the game just as a focused standalone Player receives it.
            InputSettings settings = InputSystem.settings;
            previousBackgroundBehavior = settings.backgroundBehavior;
            previousEditorInputBehavior = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Keyboard keyboard = testKeyboard;
            testKeyboard = null;
            try
            {
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
            }
            finally
            {
                InputSettings settings = InputSystem.settings;
                if (settings != null)
                {
                    settings.backgroundBehavior = previousBackgroundBehavior;
                    settings.editorInputBehaviorInPlayMode = previousEditorInputBehavior;
                }
            }

            if (worldRoot != null)
                UnityEngine.Object.Destroy(worldRoot);
            if (targetObject != null)
                UnityEngine.Object.Destroy(targetObject);
            if (worldConfig != null)
                UnityEngine.Object.Destroy(worldConfig);

            NoiseUtil.Seed = previousNoiseSeed;

            // Remove any runtime gameplay objects before the next test. AutoStart stays
            // disabled during this scene reload, so the clean scene generates no chunks.
            if (SceneManager.GetActiveScene().name == "NeonCity")
            {
                NeonCityGameplay.AutoStart = false;
                AsyncOperation reset = SceneManager.LoadSceneAsync("NeonCity", LoadSceneMode.Single);
                if (reset != null)
                    yield return reset;
            }

            NeonCityGameplay.AutoStart = previousAutoStart;
        }

        [UnityTest]
        public IEnumerator GameplayBootSpawnsPlayerCarTrafficAndRestartsWithoutBake()
        {
            NeonCityGameplay.AutoStart = true;
            Debug.Log("[NeonCity Gameplay CI] Loading the real starter scene with runtime generation enabled.");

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
                () => "Gameplay did not spawn the player vehicle from a runtime-generated start chunk. " +
                      DescribeLoadedChunks(UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>()));

            ChunkStreamer streamer = UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>();
            Assert.That(streamer, Is.Not.Null);
            Assert.That(streamer.enabled, Is.True);
            Assert.That(streamer.ActiveSeed, Is.EqualTo(streamer.config.seed));
            Assert.That(streamer.target, Is.SameAs(gameplay.Car.transform),
                "Streaming must follow the player vehicle after the gameplay handoff.");

            Vector3 localSpawn = streamer.transform.InverseTransformPoint(gameplay.Car.transform.position);
            Vector2Int spawnChunk = new Vector2Int(
                Mathf.FloorToInt(localSpawn.x / WorldMath.CH),
                Mathf.FloorToInt(localSpawn.z / WorldMath.CH));
            Assert.That(spawnChunk, Is.EqualTo(new Vector2Int(0, -1)),
                "The world must use the deterministic origin-road spawn, independent of world bounds.");
            Assert.That(streamer.Chunks.ContainsKey(spawnChunk), Is.True,
                "Gameplay may spawn only after its runtime-generated chunk is loaded.");

            Vector3 localForward = streamer.transform.InverseTransformDirection(
                gameplay.Car.transform.forward).normalized;
            Assert.That(Vector3.Dot(localForward, Vector3.right), Is.GreaterThan(0.99f),
                "The player must face east along the deterministic start road.");

            Assert.That(gameplay.Car.GetComponent<Rigidbody>(), Is.Not.Null,
                "The Rigidbody must be on the gameplay root so streaming, traffic and shop checks track the vehicle.");
            NeonCityAudio vehicleAudio = gameplay.Car.GetComponent<NeonCityAudio>();
            Assert.That(vehicleAudio, Is.Not.Null, "The spawned player vehicle must initialize its engine, road and city audio.");
            Assert.That(vehicleAudio.IsInitialized, Is.True, "All procedural vehicle audio clips and sources must be ready.");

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

            Vector3 cameraOffset = Camera.main.transform.position - gameplay.Car.transform.position;
            Vector3 planarCameraOffset = Vector3.ProjectOnPlane(cameraOffset, Vector3.up).normalized;
            float cameraBehindDot = Vector3.Dot(planarCameraOffset, gameplay.Car.transform.forward);
            Assert.That(cameraBehindDot, Is.LessThan(-0.5f),
                "The active driving camera must stay behind the vehicle's forward direction, not at a fixed world-space side angle.");

            Vector3 settledPosition = gameplay.Car.transform.position;
            Vector3 startForward = gameplay.Car.transform.forward;
            testKeyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.W));

            float inputDeadline = Time.realtimeSinceStartup + 2f;
            while (accelerate.ReadValue<float>() <= 0.5f &&
                   Time.realtimeSinceStartup < inputDeadline)
                yield return null;

            Assert.That(accelerate.ReadValue<float>(), Is.GreaterThan(0.5f),
                "W must reach the active Accelerate action. Action enabled: " +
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
                "Holding W must move the player vehicle through its PlayerInput action map.");

            Component carController = FindComponentByTypeName(
                gameplay.Car,
                "Ezereal.EzerealCarController");
            Assert.That(carController, Is.Not.Null,
                "The spawned vehicle must expose its driving controller.");

            Rigidbody vehicleBody = ReadControllerField<Rigidbody>(carController, "vehicleRB");
            Assert.That(vehicleBody, Is.Not.Null,
                "The driving controller must reference the vehicle Rigidbody.");
            vehicleBody.linearVelocity = startForward * 10f;
            yield return new WaitForFixedUpdate();

            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.LeftCtrl));
            yield return null;
            AssertControllerGear(carController, "Neutral",
                "The first downshift from Drive must select Neutral.");

            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState());
            yield return null;
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.LeftCtrl));
            yield return null;
            AssertControllerGear(carController, "Neutral",
                "The keyboard gearbox must refuse to engage Reverse while the vehicle is moving.");

            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState());
            vehicleBody.linearVelocity = Vector3.zero;
            yield return new WaitForFixedUpdate();

            WriteControllerGear(carController, "Reverse");
            InvokeControllerMethod(carController, "SetMobileThrottle", 0.25f);
            yield return new WaitForFixedUpdate();
            float horsePower = ReadControllerField<float>(carController, "horsePower");
            float expectedReverseTorque = -horsePower * 0.25f;
            WheelCollider rearLeft = ReadControllerField<WheelCollider>(carController, "rearLeftWheelCollider");
            WheelCollider rearRight = ReadControllerField<WheelCollider>(carController, "rearRightWheelCollider");
            Assert.That(rearLeft.motorTorque,
                Is.EqualTo(expectedReverseTorque).Within(1f),
                "Reverse must preserve the analogue throttle value instead of forcing full throttle.");
            Assert.That(rearRight.motorTorque, Is.EqualTo(expectedReverseTorque).Within(1f));

            WriteControllerGear(carController, "Neutral");
            yield return new WaitForFixedUpdate();
            Assert.That(ReadControllerField<WheelCollider>(carController, "frontLeftWheelCollider").motorTorque,
                Is.EqualTo(0f).Within(0.01f));
            Assert.That(ReadControllerField<WheelCollider>(carController, "frontRightWheelCollider").motorTorque,
                Is.EqualTo(0f).Within(0.01f));
            Assert.That(rearLeft.motorTorque, Is.EqualTo(0f).Within(0.01f));
            Assert.That(rearRight.motorTorque, Is.EqualTo(0f).Within(0.01f));
            InvokeControllerMethod(carController, "SetMobileThrottle", 0f);
            WriteControllerGear(carController, "Drive");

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

            yield return CaptureGameplayScreenshot("01-gameplay-with-traffic.png");

            GameObject firstPlayerCar = gameplay.Car;
            Debug.Log("[NeonCity Gameplay CI] Reloading the starter scene to verify runtime-generation restart.");
            AsyncOperation reload = SceneManager.LoadSceneAsync("NeonCity", LoadSceneMode.Single);
            Assert.That(reload, Is.Not.Null, "The starter scene must be reloadable.");
            yield return reload;

            gameplay = null;
            yield return WaitUntil(
                () => (gameplay = UnityEngine.Object.FindAnyObjectByType<NeonCityGameplay>()) != null &&
                      gameplay.Car != null,
                90f,
                "Gameplay did not create a new player vehicle after the scene restart.");

            Assert.That(gameplay.Car, Is.Not.SameAs(firstPlayerCar),
                "Scene reload must create a fresh player vehicle.");
            streamer = UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>();
            Assert.That(streamer, Is.Not.Null);
            Assert.That(streamer.target, Is.SameAs(gameplay.Car.transform),
                "Runtime streaming must be rebound to the new player vehicle after restart.");
            Assert.That(Camera.main, Is.Not.Null);
            Assert.That(Camera.main.transform.IsChildOf(gameplay.Car.transform), Is.True);

            traffic = gameplay.GetComponent<TrafficSystem>();
            Assert.That(traffic, Is.Not.Null,
                "TrafficSystem must be recreated after restarting the scene.");
            yield return WaitUntil(
                () => traffic.Cars.Count > 0,
                30f,
                () => "AI traffic did not restart after the scene reload. " + DescribeLoadedChunks(streamer));

            yield return CaptureGameplayScreenshot("02-gameplay-after-restart.png");

            Debug.Log("[NeonCity Gameplay CI] PASS: player vehicle, input, camera, runtime chunks, traffic, restart and screenshots.");
        }

        [UnityTest]
        public IEnumerator RuntimeStreamerGeneratesAcrossPositiveAndNegativeChunksAndUnloadsOldMeshes()
        {
            worldConfig = ScriptableObject.CreateInstance<WorldConfig>();
            worldConfig.seed = 314159;
            worldConfig.terrainCollider = false;
            worldConfig.loadRadius = 1;
            worldConfig.unloadRadius = 2;

            targetObject = new GameObject("Runtime Generation Test Target");
            targetObject.transform.position = Vector3.zero;

            worldRoot = new GameObject("Runtime Generated World");
            worldRoot.SetActive(false);
            ChunkStreamer streamer = worldRoot.AddComponent<ChunkStreamer>();
            streamer.config = worldConfig;
            streamer.target = targetObject.transform;
            streamer.preloadAtStart = true;
            worldRoot.SetActive(true);

            yield return WaitUntil(
                () => streamer.Chunks.ContainsKey(Vector2Int.zero),
                90f,
                () => "The origin chunk was not generated from the configured seed. " +
                      DescribeLoadedChunks(streamer));

            Assert.That(streamer.enabled, Is.True,
                "ChunkStreamer must initialize without a baked manifest or Addressables.");
            Assert.That(streamer.ActiveSeed, Is.EqualTo(worldConfig.seed));

            ChunkView origin = streamer.Chunks[Vector2Int.zero];
            Assert.That(origin, Is.Not.Null);
            Assert.That(origin.TryValidate(0, 0, out string error), Is.True, error);
            Assert.That(origin.districtBlocks, Has.Length.EqualTo(4));
            Assert.That(origin.roadSegments, Has.Length.EqualTo(4));
            Assert.That(origin.meshes.Count, Is.GreaterThan(0),
                "Generated chunks must own runtime-created terrain and surface meshes.");

            MeshFilter[] generatedMeshes = origin.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(generatedMeshes.Length, Is.GreaterThan(0), "Generated chunk must contain renderable mesh filters.");
            for (int i = 0; i < generatedMeshes.Length; i++)
                Assert.That(generatedMeshes[i].sharedMesh, Is.Not.Null, "Generated chunk contains a MeshFilter without a mesh at index " + i + ".");
            Renderer[] generatedRenderers = origin.GetComponentsInChildren<Renderer>(true);
            Assert.That(generatedRenderers.Length, Is.GreaterThan(0), "Generated chunk must contain visible renderers.");

            Vector3 positiveDestination = streamer.WorldPosition(
                WorldMath.CH * 4f + 18f,
                WorldMath.CH * 4f + 18f);
            targetObject.transform.position = positiveDestination;

            Vector2Int positiveChunk = new Vector2Int(4, 4);
            yield return WaitUntil(
                () => streamer.Chunks.ContainsKey(positiveChunk) &&
                      !streamer.Chunks.ContainsKey(Vector2Int.zero),
                120f,
                () => "The streamer did not generate the positive chunk and unload the origin. " +
                      DescribeLoadedChunks(streamer));

            yield return null;
            Assert.That(origin == null, Is.True,
                "Unloading a chunk must destroy its runtime root and release its generated meshes.");
            Assert.That(streamer.LoadedChunkCount, Is.LessThanOrEqualTo(25),
                "Loaded content must remain bounded by the streaming radii.");

            Vector3 negativeDestination = streamer.WorldPosition(
                -WorldMath.CH * 4f - 18f,
                -WorldMath.CH * 4f - 18f);
            targetObject.transform.position = negativeDestination;

            Vector2Int negativeChunk = new Vector2Int(-5, -5);
            yield return WaitUntil(
                () => streamer.Chunks.ContainsKey(negativeChunk) &&
                      !streamer.Chunks.ContainsKey(positiveChunk),
                120f,
                () => "The streamer did not generate negative coordinates and unload the positive region. " +
                      DescribeLoadedChunks(streamer));

            Assert.That(streamer.Chunks.ContainsKey(negativeChunk), Is.True,
                "The world must continue generating beyond the origin in negative coordinates.");
            Assert.That(streamer.LoadedChunkCount, Is.LessThanOrEqualTo(25));
        }

        static IEnumerator CaptureGameplayScreenshot(string fileName)
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "CI_REPORTS", "screenshots"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileName);
            if (File.Exists(path)) File.Delete(path);
            Camera captureCamera = Camera.main;
            Assert.That(captureCamera, Is.Not.Null, "A live gameplay camera is required for CI capture.");
            RenderTexture previousTarget = captureCamera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            Texture2D image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                captureCamera.targetTexture = target;
                captureCamera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                image.Apply(false, false);
                Type imageConversionType = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule");
                System.Reflection.MethodInfo encodeToPng = imageConversionType?.GetMethod(
                    "EncodeToPNG",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                    null,
                    new[] { typeof(Texture2D) },
                    null);
                Assert.That(encodeToPng, Is.Not.Null,
                    "UnityEngine.ImageConversion.EncodeToPNG is unavailable in this Unity editor.");
                byte[] png = (byte[])encodeToPng.Invoke(null, new object[] { image });
                Assert.That(png, Is.Not.Null.And.Not.Empty, "Camera capture did not produce PNG data.");
                File.WriteAllBytes(path, png);
            }
            finally
            {
                captureCamera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(image);
            }

            Assert.That(File.Exists(path), Is.True, "Unity did not write gameplay screenshot: " + path);
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(24), "Gameplay screenshot is empty: " + path);
            byte[] header = new byte[8];
            using (FileStream stream = File.OpenRead(path))
                Assert.That(stream.Read(header, 0, header.Length), Is.EqualTo(8));
            CollectionAssert.AreEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, header, "Screenshot must be a valid PNG.");
            Debug.Log("[NeonCity Gameplay CI] Screenshot captured from " + captureCamera.name + ": " + path);
            yield return null;
        }

        static string DescribeLoadedChunks(ChunkStreamer streamer)
        {
            if (streamer == null)
                return "ChunkStreamer is null.";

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

        static Component FindComponentByTypeName(GameObject root, string fullTypeName)
        {
            MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour != null && behaviour.GetType().FullName == fullTypeName)
                    return behaviour;
            }

            return null;
        }

        static FieldInfo RequireControllerField(Component controller, string fieldName)
        {
            Assert.That(controller, Is.Not.Null, "Vehicle controller is missing.");
            FieldInfo field = controller.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null,
                "Vehicle controller field '" + fieldName + "' was not found.");
            return field;
        }

        static T ReadControllerField<T>(Component controller, string fieldName)
        {
            FieldInfo field = RequireControllerField(controller, fieldName);
            object value = field.GetValue(controller);
            Assert.That(value, Is.TypeOf<T>(),
                "Vehicle controller field '" + fieldName + "' has an unexpected type.");
            return (T)value;
        }

        static void WriteControllerField(Component controller, string fieldName, object value)
        {
            RequireControllerField(controller, fieldName).SetValue(controller, value);
        }

        static object ControllerGearValue(Component controller, string gearName)
        {
            FieldInfo field = RequireControllerField(controller, "currentGear");
            Assert.That(field.FieldType.IsEnum, Is.True,
                "The vehicle gearbox state must remain an enum.");
            return Enum.Parse(field.FieldType, gearName);
        }

        static void AssertControllerGear(Component controller, string expectedGear, string message)
        {
            FieldInfo field = RequireControllerField(controller, "currentGear");
            Assert.That(field.GetValue(controller), Is.EqualTo(ControllerGearValue(controller, expectedGear)), message);
        }

        static void WriteControllerGear(Component controller, string gearName)
        {
            WriteControllerField(controller, "currentGear", ControllerGearValue(controller, gearName));
        }

        static void InvokeControllerMethod(Component controller, string methodName, object argument)
        {
            MethodInfo method = controller.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { argument.GetType() },
                null);
            Assert.That(method, Is.Not.Null,
                "Vehicle controller method '" + methodName + "' was not found.");
            method.Invoke(controller, new[] { argument });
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
