using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace NeonCity.Editor
{
    /// <summary>Единая русскоязычная панель управления Neon City на UI Toolkit.</summary>
    public sealed class NeonCityControlWindow : EditorWindow
    {
        const string MainScenePath = "Assets/Scenes/NeonCity.unity";
        const string ConfigPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
        const string GalleryScenePath = "Assets/Scenes/AssetGallery.unity";

        static readonly Color Accent = new Color(0.20f, 0.67f, 0.88f);
        static readonly Color CardDark = new Color(0.105f, 0.12f, 0.145f);
        static readonly Color CardLight = new Color(0.91f, 0.925f, 0.945f);
        static readonly Color MutedDark = new Color(0.66f, 0.71f, 0.78f);
        static readonly Color MutedLight = new Color(0.30f, 0.34f, 0.40f);

        Button playButton;
        Button openSceneButton;
        Label mainSceneStatus;
        Label gallerySceneStatus;
        Label configStatus;
        Label buildStatus;
        Label activeSceneValue;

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

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();

            bool isProSkin = EditorGUIUtility.isProSkin;
            Color cardColor = isProSkin ? CardDark : CardLight;
            Color mutedColor = isProSkin ? MutedDark : MutedLight;
            Color textColor = isProSkin ? new Color(0.91f, 0.93f, 0.96f) : new Color(0.12f, 0.14f, 0.17f);

            root.style.flexGrow = 1f;
            root.style.paddingLeft = 14f;
            root.style.paddingRight = 14f;
            root.style.paddingTop = 14f;
            root.style.paddingBottom = 14f;
            root.style.backgroundColor = isProSkin
                ? new Color(0.075f, 0.085f, 0.105f)
                : new Color(0.84f, 0.86f, 0.89f);

            ScrollView scroll = new ScrollView();
            scroll.style.flexGrow = 1f;
            root.Add(scroll);

            BuildHeader(scroll, textColor, mutedColor);

            VisualElement launchCard = AddCard(scroll, "ЗАПУСК", cardColor);
            playButton = AddButton(
                launchCard,
                "ИГРАТЬ",
                NeonCityProjectSetup.OpenMainSceneAndPlay,
                true);
            openSceneButton = AddButton(
                launchCard,
                "ОТКРЫТЬ ОСНОВНУЮ СЦЕНУ",
                NeonCityProjectSetup.OpenStarterScene,
                false);

            VisualElement statusCard = AddCard(scroll, "СОСТОЯНИЕ ПРОЕКТА", cardColor);
            mainSceneStatus = AddStatusRow(statusCard, "Основная сцена", textColor);
            gallerySceneStatus = AddStatusRow(statusCard, "Галерея ассетов", textColor);
            configStatus = AddStatusRow(statusCard, "Конфигурация мира", textColor);
            buildStatus = AddStatusRow(statusCard, "Игровая сцена в сборке", textColor);
            activeSceneValue = AddValueRow(statusCard, "Открыта сейчас", textColor);

            Button refreshButton = AddButton(
                statusCard,
                "ОБНОВИТЬ СОСТОЯНИЕ",
                RefreshStatus,
                false);
            refreshButton.style.marginTop = 8f;

            VisualElement toolsCard = AddCard(scroll, "ИНСТРУМЕНТЫ", cardColor);
            AddButton(
                toolsCard,
                "ОТКРЫТЬ / СОЗДАТЬ ГАЛЕРЕЮ 3D-АССЕТОВ",
                NeonCityAssetGalleryBuilder.OpenOrBuild,
                true);
            AddButton(
                toolsCard,
                "ПЕРЕСОЗДАТЬ ГАЛЕРЕЮ 3D-АССЕТОВ",
                NeonCityAssetGalleryBuilder.RebuildAndOpen,
                false);
            AddDescription(
                toolsCard,
                "Галерея показывает модели ASSET_LIBRARY с постоянными ID, исходными именами паков/файлов " +
                "и дополнительными вариантами палитр там, где они есть.",
                mutedColor);

            AddButton(
                toolsCard,
                "НАСТРОИТЬ ИСХОДНЫЕ АССЕТЫ",
                () => EditorApplication.ExecuteMenuItem("Neon City/Настроить исходные ассеты"),
                false);
            AddButton(
                toolsCard,
                "ПРОВЕРИТЬ ИСХОДНЫЕ АССЕТЫ",
                () => EditorApplication.ExecuteMenuItem("Neon City/Проверить исходные ассеты"),
                false);
            AddButton(
                toolsCard,
                "ПЕРЕСОЗДАТЬ ОСНОВНУЮ СЦЕНУ…",
                () => EditorApplication.ExecuteMenuItem("Neon City/Пересоздать основную сцену"),
                false);

            AddDescription(
                scroll,
                "Галерея ассетов открывается в отдельной сцене редактора и не входит в игровую сборку.",
                mutedColor);

            RefreshStatus();
            RefreshBusyState();
            EditorApplication.update += RefreshBusyState;
        }

        void BuildHeader(VisualElement parent, Color textColor, Color mutedColor)
        {
            VisualElement header = new VisualElement();
            header.style.marginBottom = 14f;
            header.style.paddingTop = 12f;
            header.style.paddingBottom = 14f;
            header.style.alignItems = Align.Center;
            parent.Add(header);

            Label title = new Label("NEON CITY");
            title.style.fontSize = 25f;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = textColor;
            header.Add(title);

            Label subtitle = new Label("ПАНЕЛЬ УПРАВЛЕНИЯ ПРОЕКТОМ");
            subtitle.style.marginTop = 4f;
            subtitle.style.fontSize = 10f;
            subtitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            subtitle.style.letterSpacing = 1.1f;
            subtitle.style.color = mutedColor;
            header.Add(subtitle);

            VisualElement accentLine = new VisualElement();
            accentLine.style.width = 54f;
            accentLine.style.height = 3f;
            accentLine.style.marginTop = 12f;
            accentLine.style.backgroundColor = Accent;
            accentLine.style.borderTopLeftRadius = 2f;
            accentLine.style.borderTopRightRadius = 2f;
            accentLine.style.borderBottomLeftRadius = 2f;
            accentLine.style.borderBottomRightRadius = 2f;
            header.Add(accentLine);
        }

        static VisualElement AddCard(VisualElement parent, string title, Color background)
        {
            VisualElement card = new VisualElement();
            card.style.marginBottom = 10f;
            card.style.paddingLeft = 13f;
            card.style.paddingRight = 13f;
            card.style.paddingTop = 12f;
            card.style.paddingBottom = 13f;
            card.style.backgroundColor = background;
            card.style.borderTopLeftRadius = 7f;
            card.style.borderTopRightRadius = 7f;
            card.style.borderBottomLeftRadius = 7f;
            card.style.borderBottomRightRadius = 7f;
            card.style.borderLeftWidth = 2f;
            card.style.borderLeftColor = Accent;
            parent.Add(card);

            Label heading = new Label(title);
            heading.style.marginBottom = 9f;
            heading.style.fontSize = 11f;
            heading.style.unityFontStyleAndWeight = FontStyle.Bold;
            heading.style.color = Accent;
            card.Add(heading);
            return card;
        }

        static Button AddButton(VisualElement parent, string title, System.Action action, bool primary)
        {
            Button button = new Button(action) { text = title };
            button.style.height = primary ? 44f : 36f;
            button.style.marginTop = 4f;
            button.style.marginBottom = 3f;
            button.style.borderTopWidth = 0f;
            button.style.borderRightWidth = 0f;
            button.style.borderBottomWidth = 0f;
            button.style.borderLeftWidth = 0f;
            button.style.borderTopLeftRadius = 5f;
            button.style.borderTopRightRadius = 5f;
            button.style.borderBottomLeftRadius = 5f;
            button.style.borderBottomRightRadius = 5f;
            button.style.backgroundColor = primary
                ? Accent
                : new Color(0.23f, 0.27f, 0.33f);
            button.style.color = Color.white;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.fontSize = primary ? 13f : 11f;
            parent.Add(button);
            return button;
        }

        Label AddStatusRow(VisualElement parent, string title, Color textColor)
        {
            VisualElement row = CreateValueRow(parent, title, textColor);
            Label value = new Label("—");
            value.style.minWidth = 90f;
            value.style.unityTextAlign = TextAnchor.MiddleRight;
            value.style.fontSize = 10f;
            value.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(value);
            return value;
        }

        Label AddValueRow(VisualElement parent, string title, Color textColor)
        {
            VisualElement row = CreateValueRow(parent, title, textColor);
            Label value = new Label("—");
            value.style.flexShrink = 0f;
            value.style.maxWidth = 180f;
            value.style.unityTextAlign = TextAnchor.MiddleRight;
            value.style.fontSize = 10f;
            value.style.color = textColor;
            row.Add(value);
            return value;
        }

        static VisualElement CreateValueRow(VisualElement parent, string title, Color textColor)
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.minHeight = 24f;
            parent.Add(row);

            Label label = new Label(title);
            label.style.fontSize = 11f;
            label.style.color = textColor;
            row.Add(label);
            return row;
        }

        static void AddDescription(VisualElement parent, string message, Color color)
        {
            Label description = new Label(message);
            description.style.marginTop = 7f;
            description.style.marginBottom = 6f;
            description.style.whiteSpace = WhiteSpace.Normal;
            description.style.fontSize = 10f;
            description.style.color = color;
            parent.Add(description);
        }

        static void SetStatus(Label label, bool valid)
        {
            if (label == null)
                return;

            label.text = valid ? "ГОТОВО" : "НЕ НАЙДЕНО";
            label.style.color = valid
                ? new Color(0.30f, 0.78f, 0.56f)
                : new Color(0.86f, 0.55f, 0.32f);
        }

        void RefreshStatus()
        {
            if (mainSceneStatus == null)
                return;

            bool mainSceneExists =
                AssetDatabase.LoadAssetAtPath<SceneAsset>(MainScenePath) != null;
            bool gallerySceneExists =
                AssetDatabase.LoadAssetAtPath<SceneAsset>(GalleryScenePath) != null;
            bool configExists =
                AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath) != null;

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

            SetStatus(mainSceneStatus, mainSceneExists);
            SetStatus(gallerySceneStatus, gallerySceneExists);
            SetStatus(configStatus, configExists);
            SetStatus(buildStatus, mainSceneInBuild);

            Scene activeScene = SceneManager.GetActiveScene();
            activeSceneValue.text = string.IsNullOrEmpty(activeScene.path)
                ? "Новая сцена без сохранения"
                : activeScene.name;
        }

        void RefreshBusyState()
        {
            bool busy = EditorApplication.isCompiling ||
                        EditorApplication.isUpdating ||
                        EditorApplication.isPlayingOrWillChangePlaymode;

            playButton?.SetEnabled(!busy);
            openSceneButton?.SetEnabled(!busy);
        }

        void OnDisable()
        {
            EditorApplication.update -= RefreshBusyState;
        }
    }
}