using System;
using System.Collections.Generic;
using System.IO;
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
        const string DefaultTmpFontGuid = "8f586378b4e144a9851e7b34d9b748ee";
        const string TmpEssentialsPackageName = "TMP Essential Resources.unitypackage";

        static bool setupQueued;
        static bool tmpImportStarted;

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
                // Vehicle prefabs reference the standard LiberationSans SDF asset.
                // Unity 6.6 ships TMP's code in uGUI, but the project's essential
                // font/material assets still need a one-time import into Assets.
                if (!EnsureTmpEssentialResources())
                    return;

                EnsureFolder("Assets/NeonCity", "Config");
                EnsureFolder("Assets/NeonCity", "Rendering");
                EnsureFolder("Assets", "Scenes");

                EnsureUrpAssets();

                WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
                if (config == null)
                {
                    config = ScriptableObject.CreateInstance<WorldConfig>();
                    config.seed = 314159;
                    config.chunkBudgetMs = 2f;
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

        static bool EnsureTmpEssentialResources()
        {
            string fontAssetPath = AssetDatabase.GUIDToAssetPath(DefaultTmpFontGuid);
            if (!string.IsNullOrEmpty(fontAssetPath) &&
                AssetDatabase.LoadMainAssetAtPath(fontAssetPath) != null)
                return true;

            if (tmpImportStarted)
                return false;

            string packagePath = FindTmpEssentialResourcesPackage();
            if (string.IsNullOrEmpty(packagePath))
            {
                Debug.LogError(
                    "Neon City: TMP Essential Resources.unitypackage was not found in the resolved " +
                    "com.unity.ugui package cache. Let Unity finish resolving packages, then restart the Editor. " +
                    "The vehicle dashboard references LiberationSans SDF and cannot render correctly without it.");
                return false;
            }

            tmpImportStarted = true;
            AssetDatabase.importPackageCompleted -= OnTmpResourcesImported;
            AssetDatabase.importPackageCancelled -= OnTmpResourcesImportCancelled;
            AssetDatabase.importPackageFailed -= OnTmpResourcesImportFailed;
            AssetDatabase.importPackageCompleted += OnTmpResourcesImported;
            AssetDatabase.importPackageCancelled += OnTmpResourcesImportCancelled;
            AssetDatabase.importPackageFailed += OnTmpResourcesImportFailed;

            try
            {
                AssetDatabase.ImportPackage(packagePath, false);
                Debug.Log("Neon City: importing TMP Essential Resources required by the vehicle dashboard.");
            }
            catch (Exception exception)
            {
                StopTmpImportTracking();
                Debug.LogException(exception);
                return false;
            }

            return false;
        }

        static string FindTmpEssentialResourcesPackage()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string packageCache = Path.Combine(projectRoot, "Library", "PackageCache");

            if (Directory.Exists(packageCache))
            {
                string[] packageDirectories = Directory.GetDirectories(
                    packageCache, "com.unity.ugui@*", SearchOption.TopDirectoryOnly);

                foreach (string packageDirectory in packageDirectories)
                {
                    string candidate = Path.Combine(
                        packageDirectory, "Package Resources", TmpEssentialsPackageName);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            // Supports package layouts exposed directly under Packages on some editors.
            string directPackagePath = Path.Combine(
                projectRoot, "Packages", "com.unity.ugui",
                "Package Resources", TmpEssentialsPackageName);
            return File.Exists(directPackagePath) ? directPackagePath : null;
        }

        static void StopTmpImportTracking()
        {
            AssetDatabase.importPackageCompleted -= OnTmpResourcesImported;
            AssetDatabase.importPackageCancelled -= OnTmpResourcesImportCancelled;
            AssetDatabase.importPackageFailed -= OnTmpResourcesImportFailed;
            tmpImportStarted = false;
        }

        static void OnTmpResourcesImported(string packageName)
        {
            StopTmpImportTracking();

            string fontAssetPath = AssetDatabase.GUIDToAssetPath(DefaultTmpFontGuid);
            if (string.IsNullOrEmpty(fontAssetPath) ||
                AssetDatabase.LoadMainAssetAtPath(fontAssetPath) == null)
            {
                Debug.LogError(
                    "Neon City: TMP Essential Resources import finished, but LiberationSans SDF is still missing. " +
                    "The vehicle dashboard font reference could not be restored.");
                return;
            }

            Debug.Log("Neon City: TMP Essential Resources imported; vehicle dashboard font reference is valid.");
            QueueSetup();
        }

        static void OnTmpResourcesImportCancelled(string packageName)
        {
            StopTmpImportTracking();
            Debug.LogError(
                "Neon City: TMP Essential Resources import was cancelled. " +
                "Use Window > TextMeshPro > Import TMP Essential Resources, then reopen the starter scene.");
        }

        static void OnTmpResourcesImportFailed(string packageName, string error)
        {
            StopTmpImportTracking();
            Debug.LogError(
                "Neon City: TMP Essential Resources import failed for " + packageName + ". " + error);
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

                streamer.target = cameraObject.transform;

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

        [MenuItem("Neon City/Open Starter Scene")]
        static void OpenStarterScene()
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

        [MenuItem("Neon City/Rebuild Starter Scene")]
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