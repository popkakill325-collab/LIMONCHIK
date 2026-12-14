using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace NeonCity
{
    /// <summary>
    /// Runtime HUD rendered by Unity 6.7 UI Toolkit PanelRenderer.
    /// The visual layout is authored in NeonCityHUD.uxml / NeonCityHUD.uss.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonCityRuntimeHud : MonoBehaviour
    {
        const float SampleInterval = 0.25f;
        const string LayoutResourcePath = "UI/NeonCityHUD";

        float sampleTime;
        int sampleFrames;
        float framesPerSecond = 60f;
        float frameTimeMs = 16.67f;
        float gameplaySearchTimer;
        float uiRefreshTimer;
        bool showControls = true;

        NeonCityExplorer explorer;
        NeonCityGameplay gameplay;
        ChunkStreamer streamer;

        GameObject panelObject;
        PanelRenderer panelRenderer;
        PanelSettings panelSettings;
        VisualElement uiRoot;
        VisualElement metricsPanel;
        VisualElement explorerPanel;
        VisualElement drivingControlsPanel;
        Label fpsLabel;
        Label frameTimeLabel;
        Label explorerStatsLabel;

        int uiVersion = int.MinValue;

        void Awake()
        {
            explorer = FindAnyObjectByType<NeonCityExplorer>();
            streamer = FindAnyObjectByType<ChunkStreamer>();
            CreateToolkitPanel();
        }

        void CreateToolkitPanel()
        {
            VisualTreeAsset layout = Resources.Load<VisualTreeAsset>(LayoutResourcePath);
            if (layout == null)
            {
                Debug.LogError(
                    $"[NeonCity] UI Toolkit layout was not found at Resources/{LayoutResourcePath}.uxml.",
                    this);
                enabled = false;
                return;
            }

            // PanelSettings is created once for this runtime panel. The layout and
            // styling remain separate UXML/USS assets and can be edited in UI Builder.
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Neon City Runtime Panel Settings";
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 1000;
            panelSettings.clearColor = false;

            panelObject = new GameObject("Neon City UI Toolkit Panel");
            panelObject.SetActive(false);

            panelRenderer = panelObject.AddComponent<PanelRenderer>();
            panelRenderer.panelSettings = panelSettings;
            panelRenderer.visualTreeAsset = layout;
            panelRenderer.RegisterUIReloadCallback(OnUIReload);

            panelObject.SetActive(true);
        }

        void OnUIReload(PanelRenderer renderer, VisualElement root, int version)
        {
            if (version == uiVersion)
                return;

            uiVersion = version;
            uiRoot = root;
            uiRoot.pickingMode = PickingMode.Ignore;

            metricsPanel = root.Q<VisualElement>("metrics-panel");
            explorerPanel = root.Q<VisualElement>("explorer-panel");
            drivingControlsPanel = root.Q<VisualElement>("driving-controls-panel");
            fpsLabel = root.Q<Label>("fps-value");
            frameTimeLabel = root.Q<Label>("frame-time-value");
            explorerStatsLabel = root.Q<Label>("explorer-stats");

            if (metricsPanel == null || explorerPanel == null ||
                drivingControlsPanel == null || fpsLabel == null ||
                frameTimeLabel == null || explorerStatsLabel == null)
            {
                Debug.LogError("[NeonCity] UI Toolkit HUD layout is missing required named elements.", this);
                return;
            }

            ApplySafeArea();
            RefreshUi();
        }

        void Update()
        {
            float delta = Time.unscaledDeltaTime;
            if (delta > 0f)
            {
                sampleTime += delta;
                sampleFrames++;

                if (sampleTime >= SampleInterval)
                {
                    framesPerSecond = sampleFrames / sampleTime;
                    frameTimeMs = 1000f / Mathf.Max(framesPerSecond, 0.01f);
                    sampleTime = 0f;
                    sampleFrames = 0;
                    uiRefreshTimer = 0f;
                }
            }

            Keyboard keyboard = Keyboard.current;
            if (!Application.isMobilePlatform &&
                keyboard != null && keyboard.f2Key.wasPressedThisFrame)
            {
                showControls = !showControls;
                uiRefreshTimer = 0f;
            }

            if (gameplay == null)
            {
                gameplaySearchTimer -= delta;
                if (gameplaySearchTimer <= 0f)
                {
                    gameplay = FindAnyObjectByType<NeonCityGameplay>();
                    gameplaySearchTimer = 0.5f;
                }
            }

            uiRefreshTimer -= delta;
            if (uiRefreshTimer <= 0f)
            {
                uiRefreshTimer = SampleInterval;
                ApplySafeArea();
                RefreshUi();
            }
        }

        void ApplySafeArea()
        {
            if (metricsPanel == null)
                return;

            float screenWidth = Mathf.Max(1f, Screen.width);
            float screenHeight = Mathf.Max(1f, Screen.height);
            Rect safeArea = Screen.safeArea;

            float left = Mathf.Max(18f, safeArea.xMin / screenWidth * 1920f + 18f);
            float top = Mathf.Max(18f, (screenHeight - safeArea.yMax) / screenHeight * 1080f + 18f);
            float bottom = Mathf.Max(18f, safeArea.yMin / screenHeight * 1080f + 18f);

            metricsPanel.style.left = left;
            metricsPanel.style.top = top;

            if (explorerPanel != null)
            {
                explorerPanel.style.left = left;
                explorerPanel.style.top = top + 78f;
            }

            if (drivingControlsPanel != null)
            {
                drivingControlsPanel.style.left = left;
                drivingControlsPanel.style.bottom = bottom;
            }
        }

        void RefreshUi()
        {
            if (uiRoot == null || fpsLabel == null)
                return;

            bool explorerActive = explorer != null && explorer.isActiveAndEnabled;
            bool hudVisible = !explorerActive || explorer.showHud;

            uiRoot.style.display = hudVisible ? DisplayStyle.Flex : DisplayStyle.None;
            fpsLabel.text = $"{Mathf.RoundToInt(framesPerSecond)} FPS";
            frameTimeLabel.text = $"{frameTimeMs:F1} мс";

            explorerPanel.style.display = explorerActive ? DisplayStyle.Flex : DisplayStyle.None;

            if (explorerActive)
            {
                explorerStatsLabel.text = streamer != null
                    ? $"ЧАНКИ  {streamer.LoadedChunkCount}     ЗЕРНО  {streamer.ActiveSeed}"
                    : "ИССЛЕДОВАНИЕ МИРА";
            }

            bool canShowDrivingControls =
                !explorerActive &&
                !Application.isMobilePlatform &&
                showControls &&
                gameplay != null &&
                gameplay.Car != null;

            drivingControlsPanel.style.display =
                canShowDrivingControls ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void OnDestroy()
        {
            if (panelRenderer != null)
                panelRenderer.UnregisterUIReloadCallback(OnUIReload);

            if (panelObject != null)
                Destroy(panelObject);

            if (panelSettings != null)
                Destroy(panelSettings);
        }
    }
}