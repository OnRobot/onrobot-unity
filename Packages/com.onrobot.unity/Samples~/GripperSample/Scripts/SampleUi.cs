using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;
#if ONROBOT_SAMPLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace OnRobot.Samples
{
    /// <summary>
    /// Builds the sample's flat uGUI widgets in code, so the sample needs no prefabs, sprites or
    /// TextMesh Pro. Not specific to grippers; you can ignore this file when reading the sample.
    /// </summary>
    static class SampleUi
    {
        static readonly Color k_Panel = new Color(0.08f, 0.10f, 0.13f, 0.88f);
        static readonly Color k_Button = new Color(0.20f, 0.24f, 0.30f, 1f);
        static readonly Color k_Selected = new Color(0.00f, 0.45f, 0.80f, 1f);
        static readonly Color k_Field = new Color(0.14f, 0.17f, 0.21f, 1f);
        static readonly Color k_Text = new Color(0.92f, 0.94f, 0.96f, 1f);
        const int k_FontSize = 18;
        const float k_RowHeight = 36f;

        static Font s_Font;

        static Font Font => s_Font != null ? s_Font : s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>Creates a screen-space canvas with a titled panel on the left, and an EventSystem if the scene has none.</summary>
        public static RectTransform CreatePanel(Transform parent, string title)
        {
            EnsureEventSystem();

            var canvasGo = new GameObject("Sample UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(parent, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            var panel = NewRect("Panel", canvasGo.transform);
            panel.anchorMin = new Vector2(0, 1);
            panel.anchorMax = new Vector2(0, 1);
            panel.pivot = new Vector2(0, 1);
            panel.anchoredPosition = new Vector2(24, -24);
            panel.sizeDelta = new Vector2(560, 0);
            panel.gameObject.AddComponent<Image>().color = k_Panel;
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 16, 18);
            layout.spacing = 10;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var heading = Label(panel, title, 0, 30);
            heading.fontSize = 22;
            heading.fontStyle = FontStyle.Bold;
            return panel;
        }

        /// <summary>A horizontal row inside the panel.</summary>
        public static RectTransform Row(RectTransform parent)
        {
            var row = NewRect("Row", parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childAlignment = TextAnchor.MiddleLeft;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = k_RowHeight;
            return row;
        }

        /// <summary>A text label. Width 0 stretches; height 0 is one row.</summary>
        public static Text Label(RectTransform parent, string text, float width = 0, float height = 0)
        {
            var rect = NewRect("Label", parent);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = Font;
            label.fontSize = k_FontSize;
            label.color = k_Text;
            label.supportRichText = true;
            label.alignment = TextAnchor.MiddleLeft;
            label.text = text;
            Size(rect, width, height > 0 ? height : k_RowHeight);
            return label;
        }

        /// <summary>A flat button. Width 0 stretches.</summary>
        public static Button Button(RectTransform parent, string text, UnityAction onClick, float width = 0)
        {
            var rect = NewRect("Button", parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = k_Button;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            Size(rect, width, k_RowHeight);

            var label = Label(rect, text);
            label.alignment = TextAnchor.MiddleCenter;
            Fill(label.rectTransform);
            return button;
        }

        /// <summary>A single-line text field.</summary>
        public static InputField InputField(RectTransform parent, string value)
        {
            var rect = NewRect("InputField", parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = k_Field;
            var field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = image;
            Size(rect, 0, k_RowHeight);

            var text = Label(rect, string.Empty);
            text.supportRichText = false;
            Fill(text.rectTransform, 10);
            field.textComponent = text;
            field.lineType = UnityEngine.UI.InputField.LineType.SingleLine;
            field.text = value;
            return field;
        }

        /// <summary>A horizontal slider.</summary>
        public static Slider Slider(RectTransform parent, float min, float max, float value)
        {
            var rect = NewRect("Slider", parent);
            Size(rect, 0, k_RowHeight);
            var slider = rect.gameObject.AddComponent<Slider>();

            var background = NewRect("Background", rect);
            background.anchorMin = new Vector2(0, 0.4f);
            background.anchorMax = new Vector2(1, 0.6f);
            background.offsetMin = background.offsetMax = Vector2.zero;
            background.gameObject.AddComponent<Image>().color = k_Field;

            var fillArea = NewRect("Fill Area", rect);
            fillArea.anchorMin = new Vector2(0, 0.4f);
            fillArea.anchorMax = new Vector2(1, 0.6f);
            fillArea.offsetMin = new Vector2(0, 0);
            fillArea.offsetMax = new Vector2(-10, 0);
            var fill = NewRect("Fill", fillArea);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fill.gameObject.AddComponent<Image>().color = k_Selected;

            var handleArea = NewRect("Handle Slide Area", rect);
            Fill(handleArea);
            handleArea.offsetMax = new Vector2(-10, 0);
            var handle = NewRect("Handle", handleArea);
            handle.sizeDelta = new Vector2(20, 0);
            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = k_Text;

            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.value = value;
            return slider;
        }

        /// <summary>Shows a button as the selected one of a group.</summary>
        public static void SetSelected(Button button, bool selected) =>
            ((Image)button.targetGraphic).color = selected ? k_Selected : k_Button;

        /// <summary>Changes a button's caption.</summary>
        public static void SetText(Button button, string text) => button.GetComponentInChildren<Text>().text = text;

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null)
                return;

            var go = new GameObject("EventSystem", typeof(EventSystem));
#if ONROBOT_SAMPLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Size(RectTransform rect, float width, float height)
        {
            var element = rect.gameObject.AddComponent<LayoutElement>();
            if (width > 0)
            {
                element.preferredWidth = width;
                element.flexibleWidth = 0;
            }
            else
            {
                element.flexibleWidth = 1;
            }

            element.preferredHeight = height;
            element.minHeight = height;
        }

        static void Fill(RectTransform rect, float inset = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, 0);
            rect.offsetMax = new Vector2(-inset, 0);
            var element = rect.GetComponent<LayoutElement>();
            if (element != null)
                element.ignoreLayout = true;
        }
    }
}
