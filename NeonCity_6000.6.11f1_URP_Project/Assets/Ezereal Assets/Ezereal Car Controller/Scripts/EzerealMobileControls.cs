using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using TMPro;

namespace Ezereal
{
    /// <summary>
    /// Runtime touch overlay for the existing vehicle controller.
    /// Built only on mobile; no prefab wiring or extra input actions are required.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EzerealMobileControls : MonoBehaviour
    {
        static Sprite roundedSprite;
        static Sprite circleSprite;

        EzerealCarController car;
        Canvas canvas;
        EventSystem mobileEventSystem;
        bool ownsEventSystem;
        RectTransform safeRoot;
        RectTransform joystickKnob;
        RectTransform joystickRect;
        int joystickPointerId = int.MinValue;
        readonly List<Action> resetHoldButtons = new List<Action>();

        const float JoystickRadius = 82f;

        void Awake()
        {
            car = GetComponent<EzerealCarController>();
            if (car == null)
            {
                enabled = false;
                return;
            }

            EnsureEventSystem();
            BuildOverlay();
        }

        void OnEnable()
        {
            if (canvas != null) canvas.enabled = true;
        }

        void OnDisable()
        {
            ResetInputs();
            if (canvas != null) canvas.enabled = false;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) ResetInputs();
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetInputs();
        }

        void ResetInputs()
        {
            if (car != null)
            {
                car.SetMobileSteer(0f);
                car.SetMobileThrottle(0f);
                car.SetMobileBrake(0f);
                car.SetMobileHandbrake(0f);
                for (int i = 0; i < resetHoldButtons.Count; i++)
                    resetHoldButtons[i]();
            }

            joystickPointerId = int.MinValue;
            if (joystickKnob != null) joystickKnob.anchoredPosition = Vector2.zero;
        }

        void OnDestroy()
        {
            if (canvas != null) Destroy(canvas.gameObject);
            if (ownsEventSystem && mobileEventSystem != null)
                Destroy(mobileEventSystem.gameObject);
        }

        void EnsureEventSystem()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                GameObject eventObject = new GameObject(
                    "Mobile UI EventSystem",
                    typeof(EventSystem),
                    typeof(InputSystemUIInputModule));
                eventSystem = eventObject.GetComponent<EventSystem>();
                ownsEventSystem = true;
            }
            else
            {
                StandaloneInputModule legacyModule = eventSystem.GetComponent<StandaloneInputModule>();
                if (legacyModule != null) legacyModule.enabled = false;

                if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
                    eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            }

            mobileEventSystem = eventSystem;
        }

        void BuildOverlay()
        {
            GameObject canvasObject = new GameObject(
                "Neon City Mobile Controls",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            scaler.referencePixelsPerUnit = 100f;

            safeRoot = CreateRect("Safe Area", canvasObject.transform);
            Rect safe = Screen.safeArea;
            safeRoot.anchorMin = new Vector2(
                safe.xMin / Screen.width,
                safe.yMin / Screen.height);
            safeRoot.anchorMax = new Vector2(
                safe.xMax / Screen.width,
                safe.yMax / Screen.height);
            safeRoot.offsetMin = Vector2.zero;
            safeRoot.offsetMax = Vector2.zero;

            BuildJoystick();
            BuildPedals();
            BuildUtilityButtons();
        }

        void BuildJoystick()
        {
            GameObject baseObject = CreateImage(
                "Steering Joystick",
                safeRoot,
                circleSprite ?? (circleSprite = CreateShapeSprite(false)),
                new Color(.035f, .075f, .105f, .48f),
                new Vector2(0f, 0f),
                new Vector2(166f, 166f),
                new Vector2(236f, 236f));

            joystickRect = baseObject.GetComponent<RectTransform>();
            joystickKnob = CreateRect("Joystick Knob", baseObject.transform);
            joystickKnob.sizeDelta = new Vector2(104f, 104f);
            Image knobImage = joystickKnob.gameObject.AddComponent<Image>();
            knobImage.sprite = circleSprite;
            knobImage.color = new Color(.34f, .78f, .86f, .78f);
            knobImage.raycastTarget = false;

            AddEvent(baseObject, EventTriggerType.PointerDown, data =>
            {
                PointerEventData pointer = (PointerEventData)data;
                if (joystickPointerId != int.MinValue) return;
                joystickPointerId = pointer.pointerId;
                UpdateJoystick(pointer);
            });
            AddEvent(baseObject, EventTriggerType.Drag, data =>
            {
                PointerEventData pointer = (PointerEventData)data;
                if (pointer.pointerId == joystickPointerId)
                    UpdateJoystick(pointer);
            });
            AddEvent(baseObject, EventTriggerType.PointerUp, data =>
            {
                PointerEventData pointer = (PointerEventData)data;
                if (pointer.pointerId == joystickPointerId)
                    ResetJoystick();
            });

            CreateLabel(baseObject.transform, "РУЛЬ", 22f,
                new Color(.88f, .95f, 1f, .78f), new Vector2(0f, -72f));
        }

        void UpdateJoystick(PointerEventData eventData)
        {
            if (joystickRect == null || joystickKnob == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    joystickRect,
                    eventData.position,
                    eventData.pressEventCamera,
                    out Vector2 local))
                return;

            Vector2 value = Vector2.ClampMagnitude(
                local / (joystickRect.rect.width * .5f), 1f);

            joystickKnob.anchoredPosition = value * JoystickRadius;
            car.SetMobileSteer(Mathf.Abs(value.x) < .055f ? 0f : value.x);
        }

        void ResetJoystick()
        {
            joystickPointerId = int.MinValue;
            if (joystickKnob != null) joystickKnob.anchoredPosition = Vector2.zero;
            if (car != null) car.SetMobileSteer(0f);
        }

        void BuildPedals()
        {
            CreateHoldButton(
                "Brake Pedal",
                "ТОРМОЗ",
                new Vector2(1f, 0f),
                new Vector2(-330f, 158f),
                new Vector2(136f, 176f),
                new Color(.72f, .31f, .24f, .82f),
                () => car.SetMobileBrake(1f),
                () => car.SetMobileBrake(0f));

            CreateHoldButton(
                "Accelerator Pedal",
                "ГАЗ",
                new Vector2(1f, 0f),
                new Vector2(-166f, 178f),
                new Vector2(142f, 204f),
                new Color(.13f, .58f, .48f, .88f),
                () => car.SetMobileThrottle(1f),
                () => car.SetMobileThrottle(0f));
        }

        void BuildUtilityButtons()
        {
            CreateHoldButton(
                "Handbrake",
                "РУЧНИК",
                new Vector2(1f, 0f),
                new Vector2(-420f, 370f),
                new Vector2(118f, 76f),
                new Color(.19f, .27f, .38f, .82f),
                () => car.SetMobileHandbrake(1f),
                () => car.SetMobileHandbrake(0f));

            CreateTapButton(
                "Reverse Toggle",
                "R  /  D",
                new Vector2(1f, 0f),
                new Vector2(-270f, 392f),
                new Vector2(118f, 76f),
                new Color(.18f, .34f, .48f, .86f),
                car.ToggleMobileReverse);

            CreateTapButton(
                "Camera Switch",
                "КАМЕРА",
                new Vector2(1f, 0f),
                new Vector2(-120f, 392f),
                new Vector2(118f, 76f),
                new Color(.19f, .27f, .38f, .82f),
                SwitchCamera);
        }

        void SwitchCamera()
        {
            EzerealCameraController cameraController =
                GetComponentInChildren<EzerealCameraController>(true);
            if (cameraController == null)
                cameraController = FindAnyObjectByType<EzerealCameraController>();

            if (cameraController != null)
                cameraController.SwitchCamera();
        }

        void CreateHoldButton(
            string objectName,
            string caption,
            Vector2 anchor,
            Vector2 position,
            Vector2 size,
            Color color,
            Action pressed,
            Action released)
        {
            GameObject button = CreateImage(
                objectName,
                safeRoot,
                roundedSprite ?? (roundedSprite = CreateShapeSprite(true)),
                color,
                anchor,
                position,
                size);

            CreateLabel(button.transform, caption, size.y > 120f ? 25f : 19f,
                Color.white, Vector2.zero);

            var heldPointers = new HashSet<int>();
            AddEvent(button, EventTriggerType.PointerDown, data =>
            {
                int pointerId = ((PointerEventData)data).pointerId;
                if (heldPointers.Add(pointerId) && heldPointers.Count == 1)
                    pressed();
            });

            Action<BaseEventData> releasePointer = data =>
            {
                int pointerId = ((PointerEventData)data).pointerId;
                if (heldPointers.Remove(pointerId) && heldPointers.Count == 0)
                    released();
            };
            AddEvent(button, EventTriggerType.PointerUp, releasePointer);
            AddEvent(button, EventTriggerType.PointerExit, releasePointer);
            resetHoldButtons.Add(() =>
            {
                heldPointers.Clear();
                released();
            });
        }

        void CreateTapButton(
            string objectName,
            string caption,
            Vector2 anchor,
            Vector2 position,
            Vector2 size,
            Color color,
            Action clicked)
        {
            GameObject button = CreateImage(
                objectName,
                safeRoot,
                roundedSprite ?? (roundedSprite = CreateShapeSprite(true)),
                color,
                anchor,
                position,
                size);

            CreateLabel(button.transform, caption, 18f, Color.white, Vector2.zero);
            AddEvent(button, EventTriggerType.PointerClick, _ => clicked());
        }

        static GameObject CreateImage(
            string name,
            Transform parent,
            Sprite sprite,
            Color color,
            Vector2 anchor,
            Vector2 position,
            Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = true;
            return go;
        }

        static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(.5f, .5f);
            return rect;
        }

        static void CreateLabel(
            Transform parent,
            string value,
            float fontSize,
            Color color,
            Vector2 position)
        {
            GameObject labelObject = new GameObject(
                "Label",
                typeof(RectTransform),
                typeof(TextMeshProUGUI));

            labelObject.transform.SetParent(parent, false);
            RectTransform rect = labelObject.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(8f, 6f);
            rect.offsetMax = new Vector2(-8f, -6f);
            rect.anchoredPosition += position;

            TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
            label.text = value;
            label.fontSize = fontSize;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = color;
            label.raycastTarget = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSize * .72f;
            label.fontSizeMax = fontSize;
        }

        static void AddEvent(
            GameObject target,
            EventTriggerType eventType,
            Action<BaseEventData> callback)
        {
            EventTrigger trigger = target.GetComponent<EventTrigger>();
            if (trigger == null) trigger = target.AddComponent<EventTrigger>();

            EventTrigger.Entry entry = new EventTrigger.Entry { eventID = eventType };
            entry.callback.AddListener(data => callback(data));
            trigger.triggers.Add(entry);
        }

        static Sprite CreateShapeSprite(bool roundedRectangle)
        {
            const int size = 96;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = roundedRectangle ? "Mobile UI Rounded Sprite" : "Mobile UI Circle Sprite",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32[] pixels = new Color32[size * size];
            float half = size * .5f;
            float radius = roundedRectangle ? 13f : half - 2f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + .5f - half);
                    float dy = Mathf.Abs(y + .5f - half);
                    float distance;

                    if (roundedRectangle)
                    {
                        float qx = dx - (half - radius);
                        float qy = dy - (half - radius);
                        distance = Mathf.Min(Mathf.Max(qx, qy), 0f) +
                                   Mathf.Sqrt(
                                       Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) +
                                       Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) - radius;
                    }
                    else
                    {
                        distance = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    }

                    byte alpha = (byte)(Mathf.Clamp01(.5f - distance) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            Vector4 border = roundedRectangle
                ? new Vector4(18f, 18f, 18f, 18f)
                : new Vector4(48f, 48f, 48f, 48f);

            return Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(.5f, .5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                border);
        }
    }
}
