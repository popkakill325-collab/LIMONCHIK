using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonCity.Editor
{
    /// <summary>Единая русскоязычная панель управления Neon City.</summary>
    public sealed class NeonCityControlWindow : EditorWindow
    {
        const string MainScenePath = "Assets/Scenes/NeonCity.unity";
        const string ConfigPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
        const string GalleryScenePath = "Assets/Scenes/AssetGallery.unity";

        GUIStyle titleStyle;
        GUIStyle sectionStyle;
        GUIStyle primaryButtonStyle;

        [MenuItem("Neon City/Панель управления", priority = 0)]
        public static void Open()
        {
            NeonCityControlWindow window = GetWindow<NeonCityControlWindow>();
            window.titleContent = new GUIContent("Neon City");
            window.minSize = new Vector2(420f, 600f);
            window.Show();
        }

        void OnEnable()
        {
            titleContent = new GUIContent("Neon City");
            minSize = new Vector2(420f, 600f);
        }

        void OnGUI()
        {
            BuildStyles();

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);
            GUILayout.Label("NEON CITY", titleStyle);
            GUILayout.Label("Панель управления проектом", EditorStyles.centeredGreyMiniLabel);
            GUILayout.Space(10);
            EditorGUILayout.EndVertical();

            DrawLaunchSection();
            DrawSceneStatus();
            DrawToolsSection();

            GUILayout.FlexibleSpace();
            EditorGUILayout.HelpBox(
                "Галерея ассетов открывается в отдельной сцене редактора и не входит в игровую сборку.",
                MessageType.Info);
        }

        void DrawLaunchSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Label("ЗАПУСК", sectionStyle);

            using (new EditorGUI.DisabledScope(EditorApplication.isCompiling ||
                                               EditorApplication.isUpdating ||
                                               EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("ИГРАТЬ", primaryButtonStyle))
                    NeonCityProjectSetup.OpenMainSceneAndPlay();

                GUILayout.Space(4);
                if (GUILayout.Button("ОТКРЫТЬ ОСНОВНУЮ СЦЕНУ", GUILayout.Height(34)))
                    NeonCityProjectSetup.OpenStarterScene();
            }
            EditorGUILayout.EndVertical();
        }

        void DrawSceneStatus()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Label("СОСТОЯНИЕ ПРОЕКТА", sectionStyle);

            Scene activeScene = SceneManager.GetActiveScene();
            bool mainSceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainScenePath) != null;
            bool gallerySceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(GalleryScenePath) != null;
            bool configExists = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath) != null;
            bool mainSceneInBuild = false;

            EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
            for (int i = 0; i < buildScenes.Length; i++)
            {
                if (buildScenes[i].path == MainScenePath && buildScenes[i].enabled)
                {
                    mainSceneInBuild = true;
                    break;
                }
            }

            DrawStatusRow("Основная сцена", mainSceneExists);
            DrawStatusRow("Галерея ассетов", gallerySceneExists);
            DrawStatusRow("Конфигурация мира", configExists);
            DrawStatusRow("Игровая сцена в сборке", mainSceneInBuild);
            EditorGUILayout.LabelField("Открыта сейчас",
                string.IsNullOrEmpty(activeScene.path) ? "Новая сцена без сохранения" : activeScene.name);
            EditorGUILayout.EndVertical();
        }

        void DrawToolsSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Label("ИНСТРУМЕНТЫ", sectionStyle);

            using (new EditorGUI.DisabledScope(EditorApplication.isCompiling ||
                                               EditorApplication.isUpdating ||
                                               EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("ОТКРЫТЬ / СОЗДАТЬ ГАЛЕРЕЮ 3D-АССЕТОВ", primaryButtonStyle))
                    NeonCityAssetGalleryBuilder.OpenOrBuild();

                if (GUILayout.Button("ПЕРЕСОЗДАТЬ ГАЛЕРЕЮ 3D-АССЕТОВ", GUILayout.Height(38)))
                    NeonCityAssetGalleryBuilder.RebuildAndOpen();
            }

            EditorGUILayout.HelpBox(
                "Галерея показывает все модели ASSET_LIBRARY с постоянными ID, исходными именами паков/файлов " +
                "и дополнительными вариантами палитр там, где они есть.",
                MessageType.None);

            if (GUILayout.Button("Настроить исходные ассеты", GUILayout.Height(28)))
                EditorApplication.ExecuteMenuItem("Neon City/Настроить исходные ассеты");

            if (GUILayout.Button("Проверить исходные ассеты", GUILayout.Height(28)))
                EditorApplication.ExecuteMenuItem("Neon City/Проверить исходные ассеты");

            if (GUILayout.Button("Пересоздать основную сцену…", GUILayout.Height(28)))
                EditorApplication.ExecuteMenuItem("Neon City/Пересоздать основную сцену");

            EditorGUILayout.EndVertical();
        }

        static void DrawStatusRow(string label, bool valid)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label);
            GUILayout.Label(valid ? "Готово" : "Не найдено",
                valid ? EditorStyles.miniLabel : EditorStyles.boldLabel,
                GUILayout.Width(90));
            EditorGUILayout.EndHorizontal();
        }

        void BuildStyles()
        {
            if (titleStyle != null) return;

            titleStyle = new GUIStyle(EditorStyles.largeLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 22,
                fontStyle = FontStyle.Bold
            };
            sectionStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                margin = new RectOffset(0, 0, 2, 8)
            };
            primaryButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                fixedHeight = 48
            };
        }
    }
}