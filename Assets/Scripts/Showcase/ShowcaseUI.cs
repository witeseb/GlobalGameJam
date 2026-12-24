using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

// Builds the showcase side panel in uGUI at runtime: a canvas, a scrolling panel docked on the
// right, collapsible sections, and rows of buttons, toggle buttons, choices and sliders.
// Flat colours only, so it needs no sprites.
public static class ShowcaseUI
{
	public static readonly Color PanelColor = new Color32(16, 19, 24, 235);
	public static readonly Color SectionColor = new Color32(36, 41, 52, 255);
	public static readonly Color ButtonColor = new Color32(50, 57, 70, 255);
	public static readonly Color ButtonHover = new Color32(68, 77, 94, 255);
	public static readonly Color ButtonPressed = new Color32(34, 39, 48, 255);
	public static readonly Color AccentColor = new Color32(242, 179, 61, 255);
	public static readonly Color AccentHover = new Color32(255, 198, 92, 255);
	public static readonly Color TextColor = new Color32(232, 234, 238, 255);
	public static readonly Color DarkText = new Color32(24, 24, 24, 255);
	public static readonly Color DimText = new Color32(154, 164, 178, 255);
	public const float RowHeight = 30f;
	public const float FontSize = 15f;

	// ---------------- canvas and panel ----------------

	public static Canvas CreateCanvas(string name)
	{
		var go = new GameObject(name, typeof(RectTransform));
		var canvas = go.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 10;

		var scaler = go.AddComponent<UnityEngine.UI.CanvasScaler>();
		scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
		return canvas;
	}

	// Buttons need exactly one EventSystem, with the Input System module (the old Input Manager is off).
	public static void EnsureEventSystem()
	{
		if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null)
			return;
		var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
		go.transform.SetAsLastSibling();
	}

	// A panel docked to the right edge, full height. Returns the panel; its children stack vertically.
	public static RectTransform CreateSidePanel(Transform canvas, float width, float margin)
	{
		var panel = NewRect("Panel", canvas);
		panel.anchorMin = new Vector2(1f, 0f);
		panel.anchorMax = new Vector2(1f, 1f);
		panel.pivot = new Vector2(1f, 0.5f);
		panel.sizeDelta = new Vector2(width, -2f * margin);
		panel.anchoredPosition = new Vector2(-margin, 0f);

		var image = panel.gameObject.AddComponent<UnityEngine.UI.Image>();
		image.color = PanelColor;

		var layout = panel.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
		layout.padding = new RectOffset(10, 10, 10, 10);
		layout.spacing = 6f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		return panel;
	}

	// ScrollView > Viewport (Image + Mask) > Content (VerticalLayoutGroup + ContentSizeFitter),
	// filling the rest of the panel. Returns Content.
	public static RectTransform CreateScrollArea(RectTransform panel)
	{
		var scrollRoot = NewRect("ScrollView", panel);
		var element = scrollRoot.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
		element.flexibleHeight = 1f;
		element.minHeight = 100f;

		var scroll = scrollRoot.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
		scroll.horizontal = false;
		scroll.vertical = true;
		scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
		scroll.scrollSensitivity = 35f;

		var viewport = NewRect("Viewport", scrollRoot);
		Stretch(viewport);
		viewport.offsetMax = new Vector2(-10f, 0f); // room for the scrollbar
		var viewportImage = viewport.gameObject.AddComponent<UnityEngine.UI.Image>();
		viewportImage.color = Color.white;
		viewport.gameObject.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic = false;

		var content = NewRect("Content", viewport);
		content.anchorMin = new Vector2(0f, 1f);
		content.anchorMax = new Vector2(1f, 1f);
		content.pivot = new Vector2(0.5f, 1f);
		content.sizeDelta = Vector2.zero;
		var layout = content.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.padding = new RectOffset(0, 4, 0, 6);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		var fitter = content.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
		fitter.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

		// Thin vertical scrollbar on the right.
		var bar = NewRect("Scrollbar", scrollRoot);
		bar.anchorMin = new Vector2(1f, 0f);
		bar.anchorMax = new Vector2(1f, 1f);
		bar.pivot = new Vector2(1f, 0.5f);
		bar.sizeDelta = new Vector2(6f, 0f);
		bar.anchoredPosition = Vector2.zero;
		bar.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color(1f, 1f, 1f, 0.05f);
		var slidingArea = NewRect("Sliding Area", bar);
		Stretch(slidingArea);
		var handle = NewRect("Handle", slidingArea);
		Stretch(handle);
		var handleImage = handle.gameObject.AddComponent<UnityEngine.UI.Image>();
		handleImage.color = new Color(1f, 1f, 1f, 0.25f);
		var scrollbar = bar.gameObject.AddComponent<UnityEngine.UI.Scrollbar>();
		scrollbar.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
		scrollbar.handleRect = handle;
		scrollbar.targetGraphic = handleImage;

		scroll.viewport = viewport;
		scroll.content = content;
		scroll.verticalScrollbar = scrollbar;
		scroll.verticalScrollbarVisibility = UnityEngine.UI.ScrollRect.ScrollbarVisibility.Permanent;
		return content;
	}

	// ---------------- building blocks ----------------

	public static TMP_Text Label(Transform parent, string text, float size = FontSize, Color? color = null,
		FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Left)
	{
		var rect = NewRect("Text", parent);
		var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
		tmp.text = text;
		tmp.fontSize = size;
		tmp.color = color ?? TextColor;
		tmp.fontStyle = style;
		tmp.alignment = align;
		tmp.textWrappingMode = TextWrappingModes.Normal;
		tmp.richText = true;
		tmp.raycastTarget = false;
		return tmp;
	}

	// A horizontal row whose children share the width equally.
	public static RectTransform Row(Transform parent, float height = RowHeight)
	{
		var row = NewRect("Row", parent);
		var layout = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
		layout.spacing = 4f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = true;
		var element = row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
		element.preferredHeight = height;
		element.minHeight = height;
		element.flexibleHeight = 0f; // never take the panel's spare height (that goes to the scroll area)
		return row;
	}

	// A vertical group (section bodies, dynamic lists).
	public static RectTransform Column(Transform parent, string name = "Column", float spacing = 4f)
	{
		var column = NewRect(name, parent);
		var layout = column.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
		layout.spacing = spacing;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		return column;
	}

	public static UnityEngine.UI.Button Button(Transform parent, string label, Action onClick, float fontSize = 14f)
	{
		var rect = NewRect(label + " Button", parent);
		var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
		image.color = Color.white;
		var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
		button.targetGraphic = image;
		SetButtonColors(button, false);
		if (onClick != null)
			button.onClick.AddListener(() => onClick());

		var text = Label(rect, label, fontSize, TextColor, FontStyles.Normal, TextAlignmentOptions.Center);
		text.textWrappingMode = TextWrappingModes.NoWrap;
		text.overflowMode = TextOverflowModes.Ellipsis;
		var textRect = (RectTransform)text.transform;
		Stretch(textRect);
		textRect.offsetMin = new Vector2(4f, 0f);
		textRect.offsetMax = new Vector2(-4f, 0f);
		return button;
	}

	// Colours a button as on (accent) or off.
	public static void SetButtonColors(UnityEngine.UI.Button button, bool on)
	{
		var colors = button.colors;
		colors.normalColor = on ? AccentColor : ButtonColor;
		colors.highlightedColor = on ? AccentHover : ButtonHover;
		colors.pressedColor = on ? AccentColor * 0.85f : ButtonPressed;
		colors.selectedColor = colors.normalColor;
		colors.disabledColor = new Color32(40, 44, 52, 160);
		colors.colorMultiplier = 1f;
		colors.fadeDuration = 0.06f;
		button.colors = colors;

		var text = button.GetComponentInChildren<TMP_Text>();
		if (text != null)
		{
			text.color = on ? DarkText : TextColor;
			text.fontStyle = on ? FontStyles.Bold : FontStyles.Normal; // thin dark text washes out on the accent
		}
	}

	public static void SetButtonText(UnityEngine.UI.Button button, string label)
	{
		var text = button.GetComponentInChildren<TMP_Text>();
		if (text != null)
			text.text = label;
	}

	// A button that shows an on/off state. getter is read back by Refresh().
	public class ToggleButton
	{
		public readonly UnityEngine.UI.Button button;
		readonly Func<bool> getter;

		public ToggleButton(Transform parent, string label, Func<bool> getter, Action<bool> setter)
		{
			this.getter = getter;
			button = Button(parent, label, null);
			button.onClick.AddListener(() =>
			{
				setter(!getter());
				Refresh();
			});
			Refresh();
		}

		public void Refresh() => SetButtonColors(button, getter());
	}

	// One-of-many buttons in a row (or several rows of perRow buttons).
	public class Choice
	{
		readonly List<UnityEngine.UI.Button> buttons = new List<UnityEngine.UI.Button>();
		readonly Func<int> getter;

		public Choice(Transform parent, IList<string> labels, Func<int> getter, Action<int> setter, int perRow = 4)
		{
			this.getter = getter;
			RectTransform row = null;
			for (int i = 0; i < labels.Count; i++)
			{
				if (i % perRow == 0)
					row = Row(parent);
				int index = i;
				buttons.Add(Button(row, labels[i], () =>
				{
					setter(index);
					Refresh();
				}, 13f));
			}
			// Keep the last row's buttons the same width as the others.
			int missing = labels.Count % perRow == 0 ? 0 : perRow - labels.Count % perRow;
			for (int i = 0; i < missing && row != null; i++)
				Spacer(row);
			Refresh();
		}

		public void Refresh()
		{
			int selected = getter();
			for (int i = 0; i < buttons.Count; i++)
				SetButtonColors(buttons[i], i == selected);
		}
	}

	// "Label  [-----o----]  value" with a live value readout.
	public class SliderRow
	{
		public readonly UnityEngine.UI.Slider slider;
		readonly TMP_Text value;
		readonly Func<float> getter;
		readonly Func<float, string> format;

		public SliderRow(Transform parent, string label, float min, float max, Func<float> getter, Action<float> setter,
			Func<float, string> format = null, bool wholeNumbers = false)
		{
			this.getter = getter;
			this.format = format ?? (v => v.ToString("0.00"));

			var row = Row(parent, 26f);
			// Only the slider stretches: the label and value keep their fixed widths.
			row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
			var labelText = Label(row, label, 13f, DimText);
			labelText.textWrappingMode = TextWrappingModes.NoWrap;
			labelText.alignment = TextAlignmentOptions.MidlineLeft;
			Fixed(labelText.gameObject, 112f);

			slider = CreateSlider(row);
			slider.minValue = min;
			slider.maxValue = max;
			slider.wholeNumbers = wholeNumbers;

			value = Label(row, "", 13f, TextColor, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
			value.textWrappingMode = TextWrappingModes.NoWrap;
			Fixed(value.gameObject, 52f);

			slider.onValueChanged.AddListener(v =>
			{
				setter(v);
				value.text = this.format(v);
			});
			Refresh();
		}

		public void Refresh()
		{
			float v = getter();
			slider.SetValueWithoutNotify(v);
			value.text = format(v);
		}
	}

	static UnityEngine.UI.Slider CreateSlider(Transform parent)
	{
		var root = NewRect("Slider", parent);
		var element = root.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
		element.flexibleWidth = 1f;

		var background = NewRect("Background", root);
		background.anchorMin = new Vector2(0f, 0.4f);
		background.anchorMax = new Vector2(1f, 0.6f);
		background.offsetMin = background.offsetMax = Vector2.zero;
		background.gameObject.AddComponent<UnityEngine.UI.Image>().color = ButtonColor;

		var fillArea = NewRect("Fill Area", root);
		fillArea.anchorMin = new Vector2(0f, 0.4f);
		fillArea.anchorMax = new Vector2(1f, 0.6f);
		fillArea.offsetMin = new Vector2(5f, 0f);
		fillArea.offsetMax = new Vector2(-5f, 0f);
		var fill = NewRect("Fill", fillArea);
		fill.sizeDelta = new Vector2(10f, 0f);
		var fillImage = fill.gameObject.AddComponent<UnityEngine.UI.Image>();
		fillImage.color = AccentColor * new Color(1f, 1f, 1f, 0.8f);
		fillImage.raycastTarget = false;

		var handleArea = NewRect("Handle Slide Area", root);
		Stretch(handleArea);
		handleArea.offsetMin = new Vector2(5f, 0f);
		handleArea.offsetMax = new Vector2(-5f, 0f);
		var handle = NewRect("Handle", handleArea);
		handle.sizeDelta = new Vector2(10f, 0f);
		var handleImage = handle.gameObject.AddComponent<UnityEngine.UI.Image>();
		handleImage.color = TextColor;

		var slider = root.gameObject.AddComponent<UnityEngine.UI.Slider>();
		slider.fillRect = fill;
		slider.handleRect = handle;
		slider.targetGraphic = handleImage;
		slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
		var colors = slider.colors;
		colors.highlightedColor = AccentHover;
		colors.pressedColor = AccentColor;
		slider.colors = colors;
		return slider;
	}

	// A section with a header that folds its body. Returns the body to fill.
	public static RectTransform Section(Transform parent, string title, bool open)
	{
		var section = Column(parent, title + " Section", 4f);
		var header = Button(section, "", null, 15f);
		header.GetComponent<UnityEngine.UI.Image>().color = Color.white;
		var colors = header.colors;
		colors.normalColor = colors.selectedColor = SectionColor;
		colors.highlightedColor = ButtonHover;
		header.colors = colors;
		var headerText = header.GetComponentInChildren<TMP_Text>();
		headerText.alignment = TextAlignmentOptions.MidlineLeft;
		headerText.fontStyle = FontStyles.Bold;
		Fixed(header.gameObject, -1f, 32f);

		var body = Column(section, "Body", 4f);
		((UnityEngine.UI.VerticalLayoutGroup)body.GetComponent<UnityEngine.UI.LayoutGroup>()).padding = new RectOffset(4, 4, 2, 8);

		void SetOpen(bool value)
		{
			body.gameObject.SetActive(value);
			headerText.text = (value ? "-  " : "+  ") + title;
		}
		header.onClick.AddListener(() => SetOpen(!body.gameObject.activeSelf));
		SetOpen(open);
		return body;
	}

	public static void Spacer(Transform parent)
	{
		var rect = NewRect("Spacer", parent);
		rect.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
	}

	// Fixes an element's width (and optionally height) inside a layout group. Negative = leave as is.
	public static void Fixed(GameObject go, float width, float height = -1f)
	{
		// Not "??": a missing component is a Unity fake-null in the Editor.
		var element = go.GetComponent<UnityEngine.UI.LayoutElement>();
		if (element == null)
			element = go.AddComponent<UnityEngine.UI.LayoutElement>();
		if (width >= 0f)
		{
			element.preferredWidth = width;
			element.minWidth = width;
			element.flexibleWidth = 0f;
		}
		if (height >= 0f)
		{
			element.preferredHeight = height;
			element.minHeight = height;
		}
	}

	public static void Clear(Transform parent)
	{
		for (int i = parent.childCount - 1; i >= 0; i--)
		{
			var child = parent.GetChild(i).gameObject;
			child.SetActive(false);
			UnityEngine.Object.Destroy(child);
		}
	}

	public static RectTransform NewRect(string name, Transform parent)
	{
		var go = new GameObject(name, typeof(RectTransform));
		var rect = (RectTransform)go.transform;
		rect.SetParent(parent, false);
		return rect;
	}

	public static void Stretch(RectTransform rect)
	{
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
	}
}
