using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCity
{
    /// <summary>
    /// Свободная камера для исследования процедурного мира.
    /// Управление через Unity Input System: WASD, Q/E, Shift, правая кнопка мыши и колесо.
    /// Панель исследователя отображается общим UI Toolkit HUD.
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

        [Header("Интерфейс")]
        [Tooltip("Показывать панель исследователя. Переключается клавишей F3.")]
        public bool showHud = true;

        float yaw;
        float pitch;
        bool looking;

        void Awake()
        {
            Vector3 angles = transform.eulerAngles;
            yaw = angles.y;
            pitch = NormalizePitch(angles.x);
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame)
                showHud = !showHud;

            HandleLook(mouse);
            HandleMovement(keyboard, mouse);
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
                if (Mathf.Abs(wheel) > 0.01f)
                    moveSpeed = Mathf.Clamp(moveSpeed * (wheel > 0f ? 1.18f : 0.85f), 12f, 450f);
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

            if (movement.sqrMagnitude < 0.0001f) return;

            float speed = moveSpeed;
            if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                speed *= fastMultiplier;

            transform.position += movement.normalized * speed * Time.unscaledDeltaTime;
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