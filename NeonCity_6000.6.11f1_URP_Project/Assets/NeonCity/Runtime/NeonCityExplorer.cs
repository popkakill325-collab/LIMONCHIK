using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCity
{
    /// <summary>
    /// Свободная камера для исследования процедурного мира.
    /// Управление через Unity Input System: WASD, Q/E, Shift, правая кнопка мыши и колесо.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonCityExplorer : MonoBehaviour
    {
        [Header("Перемещение")]
        [Min(1f)] public float moveSpeed = 70f;
        [Min(1f)] public float fastMultiplier = 2.8f;
        [Min(0.1f)] public float lookSensitivity = 0.12f;
        public float minPitch = -80f;
        public float maxPitch = 80f;

        [Header("Отладка")]
        public bool showHud = true;

        float yaw;
        float pitch;
        float currentFps = 60f;
        bool looking;
        ChunkStreamer streamer;

        GUIStyle panelStyle;
        GUIStyle titleStyle;
        GUIStyle bodyStyle;

        void Awake()
        {
            Vector3 angles = transform.eulerAngles;
            yaw = angles.y;
            pitch = NormalizePitch(angles.x);
            streamer = FindAnyObjectByType<ChunkStreamer>();
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame)
                showHud = !showHud;

            HandleLook(mouse);
            HandleMovement(keyboard, mouse);

            float delta = Mathf.Max(Time.unscaledDeltaTime, .0001f);
            float instantaneousFps = 1f / delta;
            currentFps = Mathf.Lerp(currentFps, instantaneousFps, 1f - Mathf.Exp(-delta * 4f));
        }

        void HandleLook(Mouse mouse)
        {
            if (mouse == null) return;

            if (mouse.rightButton.wasPressedThisFrame)
            {
                looking = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else if (mouse.rightButton.wasReleasedThisFrame)
            {
                looking = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (!looking) return;

            Vector2 delta = mouse.delta.ReadValue();
            yaw += delta.x * lookSensitivity;
            pitch -= delta.y * lookSensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        void HandleMovement(Keyboard keyboard, Mouse mouse)
        {
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > .01f)
                    moveSpeed = Mathf.Clamp(moveSpeed * (wheel > 0f ? 1.18f : .85f), 12f, 450f);
            }

            if (keyboard == null) return;

            float horizontal =
                (keyboard.dKey.isPressed ? 1f : 0f) -
                (keyboard.aKey.isPressed ? 1f : 0f);

            float vertical =
                (keyboard.wKey.isPressed ? 1f : 0f) -
                (keyboard.sKey.isPressed ? 1f : 0f);

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;

            Vector3 movement = forward * vertical + right * horizontal;

            if (keyboard.eKey.isPressed) movement += Vector3.up;
            if (keyboard.qKey.isPressed) movement += Vector3.down;

            if (movement.sqrMagnitude < .0001f) return;

            float speed = moveSpeed;
            if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                speed *= fastMultiplier;

            transform.position += movement.normalized * speed * Time.unscaledDeltaTime;
        }

        void OnGUI()
        {
            if (!showHud) return;

            EnsureStyles();

            const float width = 392f;
            const float height = 112f;
            Rect panel = new Rect(18f, 18f, width, height);

            Color previous = GUI.color;
            GUI.color = new Color(.035f, .055f, .085f, .88f);
            GUI.Box(panel, GUIContent.none, panelStyle);
            GUI.color = previous;

            GUI.Label(new Rect(34f, 28f, width - 32f, 24f), "NEON CITY  /  ИССЛЕДОВАНИЕ МИРА", titleStyle);
            GUI.Label(
                new Rect(34f, 56f, width - 32f, 42f),
                "WASD — движение    ПКМ — обзор    Q / E — высота\nShift — ускорение    Колесо — скорость    F3 — скрыть панель",
                bodyStyle);

            string status = streamer != null
                ? $"ЧАНКИ  {streamer.LoadedChunkCount}     ЗЕРНО  {streamer.ActiveSeed}     FPS  {Mathf.RoundToInt(currentFps)}"
                : $"КАДРЫ/С  {Mathf.RoundToInt(currentFps)}";

            GUI.Label(new Rect(34f, 91f, width - 32f, 20f), status, bodyStyle);
        }

        void EnsureStyles()
        {
            if (panelStyle != null) return;

            panelStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(0, 0, 0, 0)
            };

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(.70f, .86f, 1f) }
            };

            bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                normal = { textColor = new Color(.83f, .88f, .95f) }
            };
        }

        static float NormalizePitch(float value)
        {
            if (value > 180f) value -= 360f;
            return value;
        }

        void OnDisable()
        {
            looking = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                looking = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}