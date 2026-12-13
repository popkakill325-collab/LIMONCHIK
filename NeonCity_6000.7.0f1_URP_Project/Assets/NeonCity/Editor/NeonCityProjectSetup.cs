using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace NeonCity.Editor
{
    /// <summary>
    /// Создаёт настройки рендера, WorldConfig и стартовую сцену.
    /// Пользовательские несохранённые сцены не закрываются и не перезаписываются.
    /// </summary>
    [InitializeOnLoad]
    public static class NeonCityProjectSetup
    {
        const string ConfigFolder = "Assets/NeonCity/Config";
        const string ConfigPath = ConfigFolder + "/DefaultWorldConfig.asset";
        const string RenderingFolder = "Assets/NeonCity/Rendering";
        const string RendererPath = RenderingFolder + "/NeonCity_UniversalRenderer.asset";
        const string PipelinePath = RenderingFolder + "/NeonCity_URP.asset";
        const string SceneFolder = "Assets/Scenes";
        const string ScenePath = SceneFolder + "/NeonCity.unity";
        const string PostProcessDataPath =
            "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

        static bool setupQueued;

        static NeonCityProjectSetup()
        {
            QueueSetup();
        }

        static void QueueSetup()
        {
            if (setupQueued) return;
            setupQueued = true;
            EditorApplication.delayCall += RunQueuedSetup;
        }

        static void RunQueuedSetup()
        {
            setupQueued = false;
            EnsureStarterContent();
        }

        static void EnsureStarterContent()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                QueueSetup();
                return;
            }

            try
            {
                EnsureFolder("Assets/NeonCity", "Config");
                EnsureFolder("Assets/NeonCity", "Rendering");
                EnsureFolder("Assets", "Scenes");

                EnsureUrpAssets();

                WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
                if (config == null)
                {
                    config = ScriptableObject.CreateInstance<WorldConfig>();
                    config.seed = 314159;
                    config.loadRadius = 1;
                    config.unloadRadius = 2;
                    config.uvScale = .1f;
                    config.terrainCollider = true;

                    AssetDatabase.CreateAsset(config, ConfigPath);
                    AssetDatabase.SaveAssets();
                }

                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                {
                    if (!TryChooseSceneCreationMode(out NewSceneMode mode))
                    {
                        Debug.LogWarning(
                            "Neon City: конфигурация и URP готовы. Стартовая сцена будет создана " +
                            "через Neon City → Open Starter Scene. Команда предложит сохранить " +
                            "текущую Untitled-сцену и не удалит её содержимое.");
                        return;
                    }

                    CreateStarterScene(config, mode);
                    Debug.Log("Neon City: создана стартовая сцена Assets/Scenes/NeonCity.unity.");
                }

                EnsureBuildSettings();
                AssetDatabase.SaveAssets();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        static void EnsureUrpAssets()
        {
            UniversalRendererData rendererData =
                AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);

            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                rendererData.name = "NeonCity_UniversalRenderer";
                rendererData.postProcessData =
                    AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);

                if (rendererData.postProcessData == null)
                {
                    UnityEngine.Object.DestroyImmediate(rendererData);
                    throw new InvalidOperationException(
                        "Не найден стандартный URP PostProcessData: " + PostProcessDataPath);
                }

                AssetDatabase.CreateAsset(rendererData, RendererPath);
            }

            UniversalRenderPipelineAsset pipeline =
                AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);

            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(rendererData);
                if (pipeline == null)
                    throw new InvalidOperationException("Unity не смог создать Universal Render Pipeline Asset.");

                pipeline.name = "NeonCity_URP";
                pipeline.msaaSampleCount = 2;
                pipeline.renderScale = 1f;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            EditorUtility.SetDirty(pipeline);
            EditorUtility.SetDirty(rendererData);
            AssetDatabase.SaveAssets();
        }

        static bool TryChooseSceneCreationMode(out NewSceneMode mode)
        {
            bool hasUntitledScene = false;
            bool untitledSceneIsEmptyAndClean = true;
            int loadedSceneCount = 0;

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene loaded = SceneManager.GetSceneAt(i);
                if (!loaded.IsValid() || !loaded.isLoaded) continue;

                loadedSceneCount++;

                if (string.IsNullOrEmpty(loaded.path))
                {
                    hasUntitledScene = true;
                    if (loaded.rootCount > 0 || loaded.isDirty)
                        untitledSceneIsEmptyAndClean = false;
                }
            }

            if (!hasUntitledScene)
            {
                mode = NewSceneMode.Additive;
                return true;
            }

            if (loadedSceneCount == 1 && untitledSceneIsEmptyAndClean)
            {
                mode = NewSceneMode.Single;
                return true;
            }

            mode = NewSceneMode.Single;
            return false;
        }

        static bool TryPrepareOpenScenesForCreation(out NewSceneMode mode)
        {
            // Помечаем наполненную Untitled-сцену изменённой, чтобы Unity показала Save As.
            // Никакие объекты сцены не изменяются.
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded) continue;

                if (string.IsNullOrEmpty(scene.path) && scene.rootCount > 0 && !scene.isDirty)
                    EditorSceneManager.MarkSceneDirty(scene);
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                mode = NewSceneMode.Additive;
                return false;
            }

            List<Scene> emptyUntitledScenes = new List<Scene>();

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded || !string.IsNullOrEmpty(scene.path))
                    continue;

                // Если пользователь отказался сохранять Untitled с объектами — оставляем её как есть.
                if (scene.rootCount > 0 || scene.isDirty)
                {
                    EditorUtility.DisplayDialog(
                        "Neon City",
                        "Стартовая сцена не создана: Untitled-сцена осталась несохранённой. " +
                        "Сохрани её через File → Save As и повтори Neon City → Open Starter Scene.",
                        "OK");

                    mode = NewSceneMode.Additive;
                    return false;
                }

                emptyUntitledScenes.Add(scene);
            }

            if (emptyUntitledScenes.Count == 1 && SceneManager.sceneCount == 1)
            {
                mode = NewSceneMode.Single;
                return true;
            }

            // Закрываются только пустые Untitled-сцены. Сохранённые сцены остаются открытыми.
            foreach (Scene emptyScene in emptyUntitledScenes)
            {
                if (emptyScene.IsValid() && emptyScene.isLoaded)
                    EditorSceneManager.CloseScene(emptyScene, true);
            }

            mode = SceneManager.sceneCount == 0 ? NewSceneMode.Single : NewSceneMode.Additive;
            return true;
        }

        static void EnsureFolder(string parent, string folderName)
        {
            string path = parent + "/" + folderName;
            if (AssetDatabase.IsValidFolder(path)) return;

            if (!AssetDatabase.IsValidFolder(parent))
                throw new InvalidOperationException("Не найдена папка: " + parent);

            AssetDatabase.CreateFolder(parent, folderName);
        }

        static void CreateStarterScene(WorldConfig config, NewSceneMode mode)
        {
            Scene previousScene = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
            EditorSceneManager.SetActiveScene(scene);

            try
            {
                ConfigureLighting();

                GameObject sunObject = new GameObject("Sun");
                Light sun = sunObject.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sun.color = new Color(1f, .91f, .78f);
                sun.shadows = LightShadows.Soft;
                sunObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

                GameObject worldObject = new GameObject("Neon City World");
                ChunkStreamer streamer = worldObject.AddComponent<ChunkStreamer>();
                streamer.config = config;
                streamer.preloadAtStart = true;

                GameObject cameraObject = new GameObject("Explorer Camera");
                cameraObject.tag = "MainCamera";
                cameraObject.transform.position = new Vector3(0f, 18.8f, -37f);
                cameraObject.transform.rotation = Quaternion.Euler(22f, 0f, 0f);

                Camera camera = cameraObject.AddComponent<Camera>();
                // URP scene does not depend on the Built-in Procedural Skybox shader.
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.51f, .65f, .79f, 1f);
                camera.fieldOfView = 65f;
                camera.nearClipPlane = .3f;
                camera.farClipPlane = 3200f;
                camera.allowHDR = true;
                camera.allowMSAA = true;

                cameraObject.AddComponent<AudioListener>();

                NeonCityExplorer explorer = cameraObject.AddComponent<NeonCityExplorer>();
                explorer.moveSpeed = 14f;
                explorer.fastMultiplier = 2.8f;
                explorer.lookSensitivity = 2.2f;
                explorer.showHud = true;


                if (!EditorSceneManager.SaveScene(scene, ScenePath, false))
                    throw new InvalidOperationException("Unity не смог сохранить стартовую сцену: " + ScenePath);
            }
            finally
            {
                if (mode == NewSceneMode.Additive)
                {
                    EditorSceneManager.CloseScene(scene, true);
                    if (previousScene.IsValid() && previousScene.isLoaded)
                        SceneManager.SetActiveScene(previousScene);
                }
            }
        }

        static void ConfigureLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.48f, .58f, .72f);
            RenderSettings.ambientEquatorColor = new Color(.30f, .34f, .40f);
            RenderSettings.ambientGroundColor = new Color(.13f, .15f, .18f);
            RenderSettings.ambientIntensity = 1.05f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(.58f, .66f, .76f);
            RenderSettings.fogDensity = .00022f;
        }

        static void EnsureBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes =
                new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);

            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path != ScenePath) continue;

                if (!scenes[i].enabled)
                    scenes[i] = new EditorBuildSettingsScene(ScenePath, true);

                EditorBuildSettings.scenes = scenes.ToArray();
                return;
            }

            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        [MenuItem("Neon City/Открыть основную сцену")]
        public static void OpenStarterScene()
        {
            EnsureStarterContent();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
                if (config == null)
                {
                    EditorUtility.DisplayDialog(
                        "Neon City",
                        "Не удалось создать DefaultWorldConfig.asset. Проверь Console.",
                        "OK");
                    return;
                }

                try
                {
                    EnsureUrpAssets();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    EditorUtility.DisplayDialog(
                        "Neon City",
                        "Не удалось настроить URP. Подробности находятся в Console.",
                        "OK");
                    return;
                }

                if (!TryPrepareOpenScenesForCreation(out NewSceneMode mode))
                    return;

                try
                {
                    CreateStarterScene(config, mode);
                    EnsureBuildSettings();
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    EditorUtility.DisplayDialog(
                        "Neon City",
                        "Не удалось создать стартовую сцену. Подробности находятся в Console.",
                        "OK");
                    return;
                }
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }


        /// <summary>Открывает основную сцену и переводит редактор в Play Mode.</summary>
        public static void OpenMainSceneAndPlay()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += OpenMainSceneAndPlay;
                return;
            }

            OpenStarterScene();

            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.path != ScenePath)
            {
                EditorUtility.DisplayDialog(
                    "Neon City",
                    "Не удалось запустить игру: основная сцена не открыта. Проверьте сообщения в Console.",
                    "Понятно");
                return;
            }

            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    EditorApplication.isPlaying = true;
            };
        }

        [MenuItem("Neon City/Пересоздать основную сцену")]
        static void RebuildStarterScene()
        {
            EnsureFolder("Assets/NeonCity", "Config");
            EnsureFolder("Assets/NeonCity", "Rendering");
            EnsureFolder("Assets", "Scenes");

            WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<WorldConfig>();
                config.seed = 314159;
                AssetDatabase.CreateAsset(config, ConfigPath);
                AssetDatabase.SaveAssets();
            }

            if (!EditorUtility.DisplayDialog(
                "Neon City",
                "Пересоздать стартовую сцену? Unity предложит сохранить открытые изменения.",
                "Пересоздать",
                "Отмена"))
                return;

            try
            {
                EnsureUrpAssets();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return;
            }

            if (!TryPrepareOpenScenesForCreation(out NewSceneMode mode))
                return;

            Scene existingStarter = SceneManager.GetSceneByPath(ScenePath);
            if (existingStarter.IsValid() && existingStarter.isLoaded)
            {
                EditorSceneManager.CloseScene(existingStarter, true);
                if (SceneManager.sceneCount == 0)
                    mode = NewSceneMode.Single;
            }

            AssetDatabase.DeleteAsset(ScenePath);
            CreateStarterScene(config, mode);
            EnsureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
    }
}