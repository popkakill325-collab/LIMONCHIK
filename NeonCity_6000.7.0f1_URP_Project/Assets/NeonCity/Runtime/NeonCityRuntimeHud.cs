using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace NeonCity
{
    /// <summary>
    /// Compact Russian runtime HUD rendered by Unity 6.7 UI Toolkit PanelRenderer.
    /// Layout and visual styling live in editable UXML/USS assets.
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

        NeonCityExplorer explorer;
        NeonCityGameplay gameplay;
        ChunkStreamer streamer;

        GameObject panelObject;
        PanelRenderer panelRenderer;
        PanelSettings panelSettings;

        VisualElement uiRoot;
        VisualElement metricsPanel;
        VisualElement explorerPanel;
        VisualElement vehiclePanel;

        Label fpsLabel;
        Label frameTimeLabel;
        Label explorerStatsLabel;
        Label speedValueLabel;
        Label gearValueLabel;

        Component vehicleController;
        FieldInfo currentSpeedField;
        FieldInfo currentGearField;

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

            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Neon City Runtime Panel Settings";
            panelSettings.renderMode = PanelRenderMode.ScreenSpaceOverlay;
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
            uiRoot.style.backgroundColor = Color.clear;

            metricsPanel = root.Q<VisualElement>("metrics-panel");
            explorerPanel = root.Q<VisualElement>("explorer-panel");
            vehiclePanel = root.Q<VisualElement>("vehicle-panel");

            fpsLabel = root.Q<Label>("fps-value");
            frameTimeLabel = root.Q<Label>("frame-time-value");
            explorerStatsLabel = root.Q<Label>("explorer-stats");
            speedValueLabel = root.Q<Label>("speed-value");
            gearValueLabel = root.Q<Label>("gear-value");

            if (metricsPanel == null || explorerPanel == null || vehiclePanel == null ||
                fpsLabel == null || frameTimeLabel == null || explorerStatsLabel == null ||
                speedValueLabel == null || gearValueLabel == null)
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
            float right = Mathf.Max(18f, (screenWidth - safeArea.xMax) / screenWidth * 1920f + 18f);

            metricsPanel.style.left = left;
            metricsPanel.style.top = top;

            if (explorerPanel != null)
            {
                explorerPanel.style.left = left;
                explorerPanel.style.top = top + 78f;
            }

            if (vehiclePanel != null)
            {
                vehiclePanel.style.right = right;
                vehiclePanel.style.top = top;
            }
        }

        void RefreshUi()
        {
            if (uiRoot == null || fpsLabel == null)
                return;

            bool explorerActive = explorer != null && explorer.isActiveAndEnabled;
            bool hudVisible = !explorerActive || explorer.showHud;

            uiRoot.style.display = hudVisible ? DisplayStyle.Flex : DisplayStyle.None;
            metricsPanel.style.display = explorerActive ? DisplayStyle.Flex : DisplayStyle.None;
            explorerPanel.style.display = explorerActive ? DisplayStyle.Flex : DisplayStyle.None;

            fpsLabel.text = $"{Mathf.RoundToInt(framesPerSecond)} КАДР/С";
            frameTimeLabel.text = $"{frameTimeMs:F1} МС";

            if (explorerActive)
            {
                explorerStatsLabel.text = streamer != null
                    ? $"ЧАНКИ  {streamer.LoadedChunkCount}     ЗЕРНО  {streamer.ActiveSeed}"
                    : "ИССЛЕДОВАНИЕ МИРА";
            }

            bool inVehicle = !explorerActive && gameplay != null && gameplay.Car != null;
            vehiclePanel.style.display = inVehicle ? DisplayStyle.Flex : DisplayStyle.None;
            if (inVehicle)
                RefreshVehicleTelemetry();
        }

        void RefreshVehicleTelemetry()
        {
            BindVehicleController();

            float speedKmh = gameplay != null ? gameplay.PlayerSpeed * 3.6f : 0f;
            if (vehicleController != null && currentSpeedField != null)
            {
                object rawSpeed = currentSpeedField.GetValue(vehicleController);
                if (rawSpeed is float controllerSpeed && !float.IsNaN(controllerSpeed) &&
                    !float.IsInfinity(controllerSpeed))
                    speedKmh = Mathf.Abs(controllerSpeed);
            }

            speedValueLabel.text = Mathf.RoundToInt(speedKmh).ToString("000");

            string gear = "--";
            if (vehicleController != null && currentGearField != null)
            {
                object rawGear = currentGearField.GetValue(vehicleController);
                if (rawGear != null)
                {
                    string value = rawGear.ToString();
                    gear = value == "Reverse" ? "R" :
                           value == "Neutral" ? "N" :
                           value == "Drive" ? "D" : value;
                }
            }

            gearValueLabel.text = gear;
        }

        void BindVehicleController()
        {
            if (gameplay == null || gameplay.Car == null)
            {
                vehicleController = null;
                currentSpeedField = null;
                currentGearField = null;
                return;
            }

            if (vehicleController != null &&
                vehicleController.gameObject.activeInHierarchy &&
                (vehicleController.transform == gameplay.Car.transform ||
                 vehicleController.transform.IsChildOf(gameplay.Car.transform)))
                return;

            vehicleController = null;
            currentSpeedField = null;
            currentGearField = null;

            Component[] components = gameplay.Car.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                Component candidate = components[i];
                if (candidate == null || candidate.GetType().Name != "EzerealCarController")
                    continue;

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Type type = candidate.GetType();
                FieldInfo speed = type.GetField("currentSpeed", flags);
                FieldInfo gear = type.GetField("currentGear", flags);
                if (speed == null || gear == null)
                    continue;

                vehicleController = candidate;
                currentSpeedField = speed;
                currentGearField = gear;
                return;
            }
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