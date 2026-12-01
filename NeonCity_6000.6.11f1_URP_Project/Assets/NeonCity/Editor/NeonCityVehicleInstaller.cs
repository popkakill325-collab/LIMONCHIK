using NeonCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonCity.Editor
{
    [InitializeOnLoad]
    public static class NeonCityVehicleInstaller
    {
        const string ScenePath = "Assets/Scenes/NeonCity.unity";
        const string PrefabPath =
            "Assets/Ezereal Assets/Ezereal Car Controller/Prefabs/Electric Truck - Ready To Drive.prefab";

        // The procedural city uses approximately 0.2 m per Unity unit.
        // The truck prefab is authored in metre-sized Unity units.
        const float CityVehicleScale = 5f;
        const float SpawnLaneOffset = -WorldMath.LANE;

        static NeonCityVehicleInstaller()
        {
            EditorSceneManager.sceneOpened += HandleSceneOpened;
            EditorApplication.update += InstallIfStarterSceneIsAlreadyOpen;
        }

        static void HandleSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (scene.path != ScenePath)
                return;

            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode &&
                    scene.IsValid() && scene.isLoaded)
                    InstallInScene(scene);
            };
        }

        static void InstallIfStarterSceneIsAlreadyOpen()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling ||
                EditorApplication.isUpdating)
                return;

            EditorApplication.update -= InstallIfStarterSceneIsAlreadyOpen;

            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.path == ScenePath)
                InstallInScene(activeScene);
        }

        [MenuItem("Neon City/Install Ezereal Vehicle")]
        static void InstallFromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Neon City: stop Play Mode before installing the vehicle.");
                return;
            }

            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                {
                    Debug.LogError("Neon City: starter scene was not found. Use Neon City > Open Starter Scene first.");
                    return;
                }

                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            InstallInScene(SceneManager.GetActiveScene());
        }

        public static void InstallInScene(Scene scene)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            if (!scene.IsValid() || scene.path != ScenePath)
            {
                Debug.LogError("Neon City: vehicle can only be installed into Assets/Scenes/NeonCity.unity.");
                return;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("Neon City: Ezereal vehicle prefab was not found at: " + PrefabPath);
                return;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            ChunkStreamer streamer = null;
            GameObject vehicle = null;

            foreach (GameObject root in roots)
            {
                if (streamer == null)
                    streamer = root.GetComponentInChildren<ChunkStreamer>(true);

                if (vehicle == null &&
                    (root.name == "Player Vehicle - Ezereal" ||
                     root.name == "Electric Truck - Ready To Drive" ||
                     root.GetComponent<NeonCityVehicleGrounding>() != null))
                {
                    vehicle = root;
                }
            }

            if (streamer == null)
            {
                Debug.LogError("Neon City: ChunkStreamer was not found in the starter scene.");
                return;
            }

            if (vehicle == null)
            {
                vehicle = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
                if (vehicle == null)
                {
                    Debug.LogError("Neon City: Unity could not instantiate the Ezereal vehicle prefab.");
                    return;
                }

                Undo.RegisterCreatedObjectUndo(vehicle, "Install Ezereal vehicle");
            }

            NeonCityVehicleGrounding grounding = vehicle.GetComponent<NeonCityVehicleGrounding>();
            if (grounding == null)
            {
                vehicle.transform.localScale = Vector3.one * CityVehicleScale;

                // WheelCollider radius and suspension values are explicit physics dimensions.
                // Scale them with the vehicle because the city uses larger world units.
                foreach (WheelCollider wheel in vehicle.GetComponentsInChildren<WheelCollider>(true))
                {
                    wheel.radius *= CityVehicleScale;
                    wheel.suspensionDistance *= CityVehicleScale;
                    wheel.forceAppPointDistance *= CityVehicleScale;
                    EditorUtility.SetDirty(wheel);
                }

                grounding = Undo.AddComponent<NeonCityVehicleGrounding>(vehicle);
            }

            Undo.RecordObject(vehicle.transform, "Place Ezereal vehicle");
            vehicle.name = "Player Vehicle - Ezereal";
            vehicle.transform.SetPositionAndRotation(
                new Vector3(SpawnLaneOffset, 0f, 0f),
                Quaternion.identity);
            vehicle.SetActive(true);

            Rigidbody body = vehicle.GetComponentInChildren<Rigidbody>(true);
            if (body == null)
            {
                Debug.LogError("Neon City: Ezereal prefab has no Rigidbody.");
                return;
            }

            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            Undo.RecordObject(streamer, "Set city streaming target");
            streamer.target = vehicle.transform;
            streamer.preloadAtStart = true;

            Undo.RecordObject(grounding, "Configure vehicle grounding");
            grounding.streamer = streamer;
            grounding.vehicleBody = body;
            grounding.groundClearance = 0.05f;

            // The Explorer camera and the vehicle camera would both claim MainCamera.
            foreach (GameObject root in roots)
            {
                NeonCityExplorer[] explorers = root.GetComponentsInChildren<NeonCityExplorer>(true);
                foreach (NeonCityExplorer explorer in explorers)
                {
                    if (explorer.transform != vehicle.transform &&
                        !explorer.transform.IsChildOf(vehicle.transform))
                    {
                        explorer.gameObject.SetActive(false);
                    }
                }
            }

            Camera vehicleCamera = null;
            foreach (Camera camera in vehicle.GetComponentsInChildren<Camera>(true))
            {
                if (camera.gameObject.name == "Main Camera")
                {
                    vehicleCamera = camera;
                    break;
                }
            }

            if (vehicleCamera == null)
            {
                Debug.LogError("Neon City: the Ezereal prefab has no output Main Camera.");
                return;
            }

            vehicleCamera.gameObject.SetActive(true);
            vehicleCamera.enabled = true;
            vehicleCamera.tag = "MainCamera";

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            Selection.activeGameObject = vehicle;
            Debug.Log("Neon City: Ezereal truck installed. It will be grounded after the first road chunk loads.");
        }
    }
}
