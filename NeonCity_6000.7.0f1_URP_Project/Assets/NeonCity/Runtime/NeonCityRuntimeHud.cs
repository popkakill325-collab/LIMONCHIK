using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCity
{
    /// <summary>
    /// Lightweight runtime diagnostics and localized driving hints.
    /// Attached to the world root so it remains alive when the explorer camera is replaced by the player car.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonCityRuntimeHud : MonoBehaviour
    {
        const float SampleInterval = .25f;

        float sampleTime;
        int sampleFrames;
        float framesPerSecond = 60f;
        float frameTimeMs = 16.67f;
        string fpsText = "60 FPS";
        string frameTimeText = "16.7 мс";
        NeonCityExplorer explorer;
        NeonCityGameplay gameplay;
        float gameplaySearchTimer;
        bool showControls = true;

        GUIStyle panelStyle;
        GUIStyle titleStyle;
        GUIStyle valueStyle;
        GUIStyle bodyStyle;

        void Awake()
        {
            explorer = FindAnyObjectByType<NeonCityExplorer>();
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
                    frameTimeMs = 1000f / Mathf.Max(framesPerSecond, .01f);
                    fpsText = Mathf.RoundToInt(framesPerSecond) + " FPS";
                    frameTimeText = frameTimeMs.ToString("F1") + " мс";

                    sampleTime = 0f;
                    sampleFrames = 0;
                }
            }

            if (gameplay == null)
            {
                gameplaySearchTimer -= delta;
                if (gameplaySearchTimer <= 0f)
                {
                    gameplay = FindAnyObjectByType<NeonCityGameplay>();
                    gameplaySearchTimer = .5f;
                }
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f2Key.wasPressedThisFrame)
                showControls = !showControls;
        }

        void OnGUI()
        {
            // The explorer already owns an FPS readout. Avoid drawing a duplicate.
            if (explorer != null && explorer.isActiveAndEnabled)
                return;

            EnsureStyles();

            Rect safe = Screen.safeArea;
            float scale = Mathf.Clamp(Screen.width / 1920f, .75f, 1.15f);
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one * scale);

            float left = safe.xMin / scale + 14f;
            float top = (Screen.height - safe.yMax) / scale + 14f;
            const float fpsWidth = 176f;
            const float fpsHeight = 62f;

            Color previousColor = GUI.color;
            GUI.color = new Color(.025f, .045f, .07f, .9f);
            GUI.Box(new Rect(left, top, fpsWidth, fpsHeight), GUIContent.none, panelStyle);
            GUI.color = previousColor;

            GUI.Label(new Rect(left + 12f, top + 7f, fpsWidth - 24f, 30f), fpsText, valueStyle);
            GUI.Label(new Rect(left + 13f, top + 36f, fpsWidth - 24f, 18f), frameTimeText, bodyStyle);

            // Touch controls are created by EzerealMobileControls on Android/iOS.
            // Do not show desktop key bindings over the mobile driving overlay.
            if (showControls && !Application.isMobilePlatform &&
                gameplay != null && gameplay.Car != null)
                DrawDrivingControls(scale);

            GUI.matrix = previousMatrix;
        }

        void DrawDrivingControls(float scale)
        {
            Rect safe = Screen.safeArea;
            const float panelWidth = 354f;
            const float panelHeight = 190f;
            float x = safe.xMin / scale + 14f;
            float y = (Screen.height - safe.yMax) / scale + safe.height / scale - panelHeight - 14f;

            Color previousColor = GUI.color;
            GUI.color = new Color(.025f, .045f, .07f, .9f);
            GUI.Box(new Rect(x, y, panelWidth, panelHeight), GUIContent.none, panelStyle);
            GUI.color = previousColor;

            GUI.Label(new Rect(x + 14f, y + 10f, panelWidth - 28f, 24f), "УПРАВЛЕНИЕ", titleStyle);
            GUI.Label(new Rect(x + 14f, y + 39f, panelWidth - 28f, 137f),
                "W / ↑     Газ                         S / ↓     Тормоз\n" +
                "A / ←     Поворот влево       D / →     Поворот вправо\n" +
                "Пробел   Ручной тормоз       Ctrl       Понизить передачу\n" +
                "Shift      Повысить передачу  Alt        Завести / заглушить\n" +
                "V           Сменить камеру       F2         Скрыть подсказки",
                bodyStyle);
        }

        void EnsureStyles()
        {
            if (panelStyle != null)
                return;

            panelStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(0, 0, 0, 0)
            };

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(.68f, .84f, 1f) }
            };

            valueStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(.55f, .92f, .72f) }
            };

            bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = false,
                normal = { textColor = new Color(.88f, .91f, .96f) }
            };
        }
    }
}