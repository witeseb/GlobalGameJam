using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Runs the showcase scene (Assets/Scenes/Showcase.unity, built with Tools > Showcase > Build
// Showcase Scene): inspect every prefab, preview the cat motions, and test lighting, shadows,
// materials and render settings from the panel on the right.
//
//   H hide/show the panel   F focus the selection   O overview   Left / Right previous / next
// Camera: see ShowcaseCamera.
public class ShowcaseController : MonoBehaviour
{
	[Header("Scene (filled in by ShowcaseSceneBuilder)")]
	public ShowcaseCamera showcaseCamera;
	public Light sun;
	public Transform roof;
	public Transform ceilingLights;
	public Transform exhibitsRoot;
	public Transform zoneLabels;

	[Header("Panel")]
	public float panelWidth = 380f;

	enum Preset { Game, Studio, Night }

	static readonly int[] ShadowResolutions = { 512, 1024, 2048, 4096 };
	static readonly int[] MsaaSamples = { 1, 2, 4, 8 };
	static readonly string[] MaterialViewNames = { "Normal", "Clay", "UV checker", "Unlit" };

	readonly List<ShowcaseExhibit> exhibits = new List<ShowcaseExhibit>();
	readonly List<string> categories = new List<string>();
	readonly List<Light> ceilingLightList = new List<Light>();
	readonly Dictionary<CatAnimator, List<ShowcaseAnimation.Entry>> motionCache = new Dictionary<CatAnimator, List<ShowcaseAnimation.Entry>>();

	ShowcaseGraphics graphics;
	ShowcaseMaterialView materialView;
	ShowcaseAnimation animationPlayer;
	UniversalAdditionalCameraData cameraData;

	ShowcaseExhibit selected;
	CatAnimator animTarget;
	int categoryIndex;            // 0 = all
	int preset = (int)Preset.Studio;
	bool isolate;
	bool labelsVisible = true;
	bool paused;
	float timeScale = 1f;

	float sunElevation;
	float sunAzimuth;
	float ambientScale = 1f;
	Color baseSky, baseEquator, baseGround, baseFlat;
	float baseFogDensity;

	// UI
	RectTransform panel;
	GameObject showPanelButton;
	TMP_Text headerText, selectedTitle, selectedInfo, animTitle;
	RectTransform exhibitList, deskRow, characterRow, motionList;
	UnityEngine.UI.Button resetButton;
	readonly Dictionary<ShowcaseExhibit, UnityEngine.UI.Button> exhibitButtons = new Dictionary<ShowcaseExhibit, UnityEngine.UI.Button>();
	readonly List<System.Action> refreshers = new List<System.Action>();
	LineRenderer ring;
	float infoTimer;
	float fps;
	Renderer[] roofRenderers = new Renderer[0];
	float roofBottom = float.MaxValue;
	bool roofSeeThrough;

	// ================= SETUP =================

	void Start()
	{
		graphics = new ShowcaseGraphics();
		materialView = new ShowcaseMaterialView();
		animationPlayer = new ShowcaseAnimation { Camera = showcaseCamera != null ? showcaseCamera.transform : null };
		if (showcaseCamera != null)
		{
			cameraData = showcaseCamera.Cam.GetUniversalAdditionalCameraData();
			// The overview looks down through the ceiling; it must not push the camera under it.
			if (roof != null) showcaseCamera.ignoreColliders.Add(roof);
			if (ceilingLights != null) showcaseCamera.ignoreColliders.Add(ceilingLights);
		}
		if (roof != null)
		{
			roofRenderers = roof.GetComponentsInChildren<Renderer>(true);
			foreach (var r in roofRenderers)
				roofBottom = Mathf.Min(roofBottom, r.bounds.min.y);
		}

		var found = exhibitsRoot != null
			? exhibitsRoot.GetComponentsInChildren<ShowcaseExhibit>(true)
			: FindObjectsByType<ShowcaseExhibit>(FindObjectsInactive.Include);
		exhibits.AddRange(found);
		foreach (var e in exhibits)
			if (!categories.Contains(e.category))
				categories.Add(e.category);

		if (ceilingLights != null)
			ceilingLightList.AddRange(ceilingLights.GetComponentsInChildren<Light>(true));

		if (sun != null)
		{
			Vector3 euler = sun.transform.eulerAngles;
			sunElevation = euler.x > 180f ? euler.x - 360f : euler.x;
			sunAzimuth = euler.y;
		}
		baseSky = RenderSettings.ambientSkyColor;
		baseEquator = RenderSettings.ambientEquatorColor;
		baseGround = RenderSettings.ambientGroundColor;
		baseFlat = RenderSettings.ambientLight;
		baseFogDensity = RenderSettings.fogDensity > 0f ? RenderSettings.fogDensity : 0.03f;

		// Every cat starts idle; the first one is the animation panel's target.
		foreach (var e in exhibits)
		{
			var cat = e.Cat;
			if (cat == null)
				continue;
			animationPlayer.Play(cat, Motions(cat)[0]);
			if (animTarget == null)
				animTarget = cat;
		}

		CreateRing();
		BuildUI();
		ApplyPreset(Preset.Studio);

		if (exhibits.Count > 0)
			Select(exhibits[0], frame: false);
		Overview(instant: true);
	}

	void OnDestroy()
	{
		graphics?.Restore();
		materialView?.RestoreOriginals();
		Time.timeScale = 1f;
	}

	List<ShowcaseAnimation.Entry> Motions(CatAnimator cat)
	{
		if (!motionCache.TryGetValue(cat, out var list))
			motionCache[cat] = list = ShowcaseAnimation.MotionsFor(cat);
		return list;
	}

	// ================= UPDATE =================

	void Update()
	{
		var keyboard = Keyboard.current;
		if (keyboard != null)
		{
			if (keyboard.hKey.wasPressedThisFrame) SetPanelVisible(!panel.gameObject.activeSelf);
			if (keyboard.fKey.wasPressedThisFrame) Focus();
			if (keyboard.oKey.wasPressedThisFrame) Overview(false);
			if (keyboard.rightArrowKey.wasPressedThisFrame) StepSelection(1);
			if (keyboard.leftArrowKey.wasPressedThisFrame) StepSelection(-1);
		}

		float dt = Time.unscaledDeltaTime;
		if (dt > 0f)
			fps = Mathf.Lerp(fps, 1f / dt, 0.05f);

		animationPlayer.Tick(Time.deltaTime);

		infoTimer -= dt;
		if (infoTimer <= 0f)
		{
			infoTimer = 0.25f;
			headerText.text = $"<b>Showcase</b>   <color=#9aa4b2>{exhibits.Count} exhibits   {fps:0} FPS</color>";
			UpdateSelectionInfo();
		}

		UpdateRing();
	}

	void LateUpdate()
	{
		// From above, the roof would hide the room: draw only its shadow, so the lighting stays the same.
		bool above = showcaseCamera != null && showcaseCamera.transform.position.y > roofBottom - 0.2f;
		if (above == roofSeeThrough)
			return;
		roofSeeThrough = above;
		foreach (var r in roofRenderers)
			if (r != null)
				r.shadowCastingMode = above ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
	}

	// ================= SELECTION =================

	List<ShowcaseExhibit> Filtered()
	{
		if (categoryIndex == 0)
			return exhibits;
		string category = categories[categoryIndex - 1];
		return exhibits.FindAll(e => e.category == category);
	}

	void StepSelection(int direction)
	{
		var list = Filtered();
		if (list.Count == 0)
			return;
		int index = list.IndexOf(selected);
		index = index < 0 ? 0 : (index + direction + list.Count) % list.Count;
		Select(list[index], frame: true);
	}

	void Select(ShowcaseExhibit exhibit, bool frame)
	{
		if (exhibit == null)
			return;

		if (selected != null)
			SetLabelColor(selected, ShowcaseUI.TextColor);
		selected = exhibit;
		SetLabelColor(selected, ShowcaseUI.AccentColor);

		foreach (var pair in exhibitButtons)
			if (pair.Value != null)
				ShowcaseUI.SetButtonColors(pair.Value, pair.Key == selected);

		if (isolate)
			ApplyIsolate();

		var cat = exhibit.Cat;
		if (cat != null && cat != animTarget)
		{
			animTarget = cat;
			RebuildAnimation();
		}

		UpdateSelectionInfo();
		if (frame)
			Focus();
	}

	void UpdateSelectionInfo()
	{
		if (selected == null)
		{
			selectedTitle.text = "Nothing selected";
			selectedInfo.text = "";
			return;
		}
		selectedTitle.text = selected.displayName;
		selectedInfo.text = selected.Describe();
		resetButton.interactable = selected.CanReset;
		bool desk = selected.Desk != null;
		if (deskRow.gameObject.activeSelf != desk)
			deskRow.gameObject.SetActive(desk);
	}

	static void SetLabelColor(ShowcaseExhibit exhibit, Color color)
	{
		var label = exhibit != null ? exhibit.Label : null;
		var text = label != null ? label.GetComponent<TMP_Text>() : null;
		if (text != null)
			text.color = color;
	}

	void Focus()
	{
		if (selected == null || showcaseCamera == null)
			return;
		// Coming from the top-down overview: drop to near eye level. A user-chosen angle is kept.
		if (showcaseCamera.pitch > 35f)
			showcaseCamera.SetAngles(showcaseCamera.yaw, 18f);
		showcaseCamera.FocusRoot = selected.transform;
		showcaseCamera.Frame(selected.GetBounds());
	}

	void Overview(bool instant)
	{
		if (showcaseCamera == null || exhibits.Count == 0)
			return;
		Bounds all = exhibits[0].GetBounds();
		foreach (var e in exhibits)
			if (e.gameObject.activeInHierarchy)
				all.Encapsulate(e.GetBounds());
		showcaseCamera.FocusRoot = null;
		showcaseCamera.SetAngles(0f, 50f);
		showcaseCamera.Frame(all, instant);
	}

	void ApplyIsolate()
	{
		foreach (var e in exhibits)
			e.gameObject.SetActive(!isolate || e == selected);
		if (zoneLabels != null)
			zoneLabels.gameObject.SetActive(labelsVisible && !isolate);
	}

	void ApplyLabels()
	{
		foreach (var e in exhibits)
		{
			var label = e.Label;
			if (label != null)
				label.gameObject.SetActive(labelsVisible);
		}
		if (zoneLabels != null)
			zoneLabels.gameObject.SetActive(labelsVisible && !isolate);
	}

	void ResetSelected()
	{
		if (selected == null || !selected.CanReset)
			return;

		bool wasTarget = selected.Cat != null && selected.Cat == animTarget;
		selected.ResetContent();

		var cat = selected.Cat;
		if (cat != null)
		{
			animationPlayer.Play(cat, Motions(cat)[0]);
			if (wasTarget || animTarget == null)
			{
				animTarget = cat;
				RebuildAnimation();
			}
		}
		if (materialView.Current != ShowcaseMaterialView.Mode.Normal)
			materialView.Reapply();
		SetLabelColor(selected, ShowcaseUI.AccentColor);
		UpdateSelectionInfo();
	}

	// ================= LIGHTING =================

	void ApplyPreset(Preset p)
	{
		preset = (int)p;
		switch (p)
		{
			case Preset.Game:
				SetRoof(true); SetSun(false); SetCeilingLights(true);
				RenderSettings.fog = true;
				RenderSettings.fogDensity = baseFogDensity;
				ambientScale = 1f;
				break;
			case Preset.Studio:
				SetRoof(false); SetSun(true); SetCeilingLights(false);
				RenderSettings.fog = false;
				ambientScale = 1f;
				break;
			case Preset.Night:
				SetRoof(true); SetSun(false); SetCeilingLights(true);
				RenderSettings.fog = false;
				ambientScale = 0.25f;
				break;
		}
		ApplyAmbient();
		RefreshAll();
	}

	// Any manual lighting change leaves the preset.
	void Custom() => preset = -1;

	void SetRoof(bool on) { if (roof != null) roof.gameObject.SetActive(on); }
	bool RoofOn => roof != null && roof.gameObject.activeSelf;

	void SetSun(bool on) { if (sun != null) sun.enabled = on; }
	bool SunOn => sun != null && sun.enabled;

	void SetCeilingLights(bool on)
	{
		foreach (var l in ceilingLightList)
			if (l != null)
				l.enabled = on;
	}
	bool CeilingLightsOn => ceilingLightList.Count > 0 && ceilingLightList[0] != null && ceilingLightList[0].enabled;

	bool CeilingShadows
	{
		get => ceilingLightList.Count > 0 && ceilingLightList[0] != null && ceilingLightList[0].shadows != LightShadows.None;
		set
		{
			foreach (var l in ceilingLightList)
				if (l != null)
					l.shadows = value ? LightShadows.Soft : LightShadows.None;
		}
	}

	void ApplySunAngles()
	{
		if (sun != null)
			sun.transform.rotation = Quaternion.Euler(sunElevation, sunAzimuth, 0f);
	}

	void ApplyAmbient()
	{
		switch (RenderSettings.ambientMode)
		{
			case UnityEngine.Rendering.AmbientMode.Trilight:
				RenderSettings.ambientSkyColor = baseSky * ambientScale;
				RenderSettings.ambientEquatorColor = baseEquator * ambientScale;
				RenderSettings.ambientGroundColor = baseGround * ambientScale;
				break;
			case UnityEngine.Rendering.AmbientMode.Flat:
				RenderSettings.ambientLight = baseFlat * ambientScale;
				break;
			default:
				RenderSettings.ambientIntensity = ambientScale;
				break;
		}
	}

	// ================= UI =================

	void BuildUI()
	{
		var canvas = ShowcaseUI.CreateCanvas("Showcase UI");
		ShowcaseUI.EnsureEventSystem();

		panel = ShowcaseUI.CreateSidePanel(canvas.transform, panelWidth, 12f);

		var header = ShowcaseUI.Row(panel, 34f);
		headerText = ShowcaseUI.Label(header, "<b>Showcase</b>", 16f);
		headerText.alignment = TextAlignmentOptions.MidlineLeft;
		headerText.textWrappingMode = TextWrappingModes.NoWrap;
		headerText.overflowMode = TextOverflowModes.Ellipsis;
		ShowcaseUI.Fixed(ShowcaseUI.Button(header, "Hide (H)", () => SetPanelVisible(false), 13f).gameObject, 84f);

		// Small button to bring the panel back.
		var show = ShowcaseUI.Button(canvas.transform, "Show panel (H)", () => SetPanelVisible(true), 13f);
		var showRect = (RectTransform)show.transform;
		showRect.anchorMin = showRect.anchorMax = showRect.pivot = new Vector2(1f, 1f);
		showRect.sizeDelta = new Vector2(130f, 30f);
		showRect.anchoredPosition = new Vector2(-12f, -12f);
		showPanelButton = show.gameObject;
		showPanelButton.SetActive(false);

		var content = ShowcaseUI.CreateScrollArea(panel);
		BuildInspect(ShowcaseUI.Section(content, "Inspect", true));
		BuildAnimation(ShowcaseUI.Section(content, "Animation", true));
		BuildLighting(ShowcaseUI.Section(content, "Lighting & shadows", true));
		BuildRendering(ShowcaseUI.Section(content, "Rendering & materials", false));
		BuildScene(ShowcaseUI.Section(content, "Scene & help", false));
	}

	void SetPanelVisible(bool visible)
	{
		panel.gameObject.SetActive(visible);
		showPanelButton.SetActive(!visible);
	}

	void RefreshAll()
	{
		foreach (var refresh in refreshers)
			refresh();
	}

	void AddToggle(Transform row, string label, System.Func<bool> getter, System.Action<bool> setter)
	{
		var toggle = new ShowcaseUI.ToggleButton(row, label, getter, setter);
		refreshers.Add(toggle.Refresh);
	}

	void AddChoice(Transform parent, string title, IList<string> labels, System.Func<int> getter, System.Action<int> setter, int perRow = 4)
	{
		if (!string.IsNullOrEmpty(title))
			ShowcaseUI.Label(parent, title, 12f, ShowcaseUI.DimText);
		var choice = new ShowcaseUI.Choice(parent, labels, getter, setter, perRow);
		refreshers.Add(choice.Refresh);
	}

	void AddSlider(Transform parent, string label, float min, float max, System.Func<float> getter, System.Action<float> setter,
		System.Func<float, string> format = null, bool whole = false)
	{
		var slider = new ShowcaseUI.SliderRow(parent, label, min, max, getter, setter, format, whole);
		refreshers.Add(slider.Refresh);
	}

	// ---------------- Inspect ----------------

	void BuildInspect(Transform body)
	{
		var nav = ShowcaseUI.Row(body);
		ShowcaseUI.Button(nav, "< Prev", () => StepSelection(-1));
		ShowcaseUI.Button(nav, "Next >", () => StepSelection(1));

		selectedTitle = ShowcaseUI.Label(body, "", 19f, ShowcaseUI.AccentColor, FontStyles.Bold);
		selectedInfo = ShowcaseUI.Label(body, "", 13f);

		var view = ShowcaseUI.Row(body);
		ShowcaseUI.Button(view, "Focus (F)", Focus, 13f);
		ShowcaseUI.Button(view, "Overview (O)", () => Overview(false), 13f);
		AddToggle(view, "Auto-orbit", () => showcaseCamera != null && showcaseCamera.AutoOrbit,
			v => { if (showcaseCamera != null) showcaseCamera.AutoOrbit = v; });

		var show = ShowcaseUI.Row(body);
		AddToggle(show, "Isolate", () => isolate, v => { isolate = v; ApplyIsolate(); });
		AddToggle(show, "Labels", () => labelsVisible, v => { labelsVisible = v; ApplyLabels(); });
		resetButton = ShowcaseUI.Button(show, "Reset", ResetSelected, 13f);

		deskRow = ShowcaseUI.Row(body);
		ShowcaseUI.Button(deskRow, "Damage desk 25%", () =>
		{
			var desk = selected != null ? selected.Desk : null;
			if (desk != null)
				desk.Damage(desk.MaxHP * 0.25f);
		}, 13f);
		ShowcaseUI.Button(deskRow, "Break desk", () =>
		{
			var desk = selected != null ? selected.Desk : null;
			if (desk != null)
				desk.Break();
		}, 13f);
		deskRow.gameObject.SetActive(false);

		var names = new List<string> { "All" };
		names.AddRange(categories);
		AddChoice(body, "Browse", names, () => categoryIndex, i => { categoryIndex = i; RebuildExhibitList(); }, 3);
		exhibitList = ShowcaseUI.Column(body, "Exhibits", 3f);
		RebuildExhibitList();
	}

	void RebuildExhibitList()
	{
		ShowcaseUI.Clear(exhibitList);
		exhibitButtons.Clear();

		RectTransform row = null;
		var list = Filtered();
		for (int i = 0; i < list.Count; i++)
		{
			if (i % 2 == 0)
				row = ShowcaseUI.Row(exhibitList, 26f);
			var exhibit = list[i];
			var button = ShowcaseUI.Button(row, exhibit.displayName, () => Select(exhibit, frame: true), 12f);
			ShowcaseUI.SetButtonColors(button, exhibit == selected);
			exhibitButtons[exhibit] = button;
		}
		if (list.Count % 2 == 1 && row != null)
			ShowcaseUI.Spacer(row);
	}

	// ---------------- Animation ----------------

	void BuildAnimation(Transform body)
	{
		animTitle = ShowcaseUI.Label(body, "", 14f);
		characterRow = ShowcaseUI.Row(body);
		motionList = ShowcaseUI.Column(body, "Motions", 3f);

		var options = ShowcaseUI.Row(body);
		AddToggle(options, "Walk in circle", () => animationPlayer.WalkInCircle, v => animationPlayer.WalkInCircle = v);
		AddToggle(options, "Face camera", () => animationPlayer.LookAtCamera, v => animationPlayer.LookAtCamera = v);
		ShowcaseUI.Button(options, "Replay", () => animationPlayer.Replay(animTarget), 13f);

		ShowcaseUI.Label(body, "Moving motions step on the spot unless Walk in circle is on. One-shots (catch, roar, slam) replay on their own. " +
			"For slow motion, use Time scale under Scene & help.", 12f, ShowcaseUI.DimText);
		RebuildAnimation();
	}

	void RebuildAnimation()
	{
		if (animTitle == null)
			return;

		ShowcaseUI.Clear(characterRow);
		ShowcaseUI.Clear(motionList);

		foreach (var e in exhibits)
		{
			var cat = e.Cat;
			if (cat == null)
				continue;
			var exhibit = e;
			var button = ShowcaseUI.Button(characterRow, e.displayName, () => Select(exhibit, frame: true), 13f);
			ShowcaseUI.SetButtonColors(button, cat == animTarget);
		}

		if (animTarget == null)
		{
			animTitle.text = "<color=#9aa4b2>No cats in this scene.</color>";
			return;
		}
		animTitle.text = $"Motions for <b>{animTarget.name}</b>";

		var entries = Motions(animTarget);
		var buttons = new List<(UnityEngine.UI.Button, ShowcaseAnimation.Entry)>();
		RectTransform row = null;
		for (int i = 0; i < entries.Count; i++)
		{
			if (i % 2 == 0)
				row = ShowcaseUI.Row(motionList, 28f);
			var entry = entries[i];
			var button = ShowcaseUI.Button(row, entry.label, null, 13f);
			buttons.Add((button, entry));
			button.onClick.AddListener(() =>
			{
				animationPlayer.Play(animTarget, entry);
				foreach (var (b, en) in buttons)
					ShowcaseUI.SetButtonColors(b, en == entry);
			});
		}
		if (entries.Count % 2 == 1 && row != null)
			ShowcaseUI.Spacer(row);

		var current = animationPlayer.Current(animTarget);
		foreach (var (b, en) in buttons)
			ShowcaseUI.SetButtonColors(b, en == current);
	}

	// ---------------- Lighting & shadows ----------------

	void BuildLighting(Transform body)
	{
		AddChoice(body, "Preset", new[] { "Game look", "Studio", "Night" }, () => preset, i => ApplyPreset((Preset)i), 3);

		var row1 = ShowcaseUI.Row(body);
		AddToggle(row1, "Sun", () => SunOn, v => { Custom(); SetSun(v); RefreshAll(); });
		AddToggle(row1, "Ceiling lights", () => CeilingLightsOn, v => { Custom(); SetCeilingLights(v); RefreshAll(); });
		var row2 = ShowcaseUI.Row(body);
		AddToggle(row2, "Roof", () => RoofOn, v => { Custom(); SetRoof(v); RefreshAll(); });
		AddToggle(row2, "Fog", () => RenderSettings.fog, v => { Custom(); RenderSettings.fog = v; RefreshAll(); });

		AddSlider(body, "Sun height", 0f, 90f, () => sunElevation, v => { sunElevation = v; ApplySunAngles(); }, v => $"{v:0}°");
		AddSlider(body, "Sun direction", 0f, 360f, () => sunAzimuth, v => { sunAzimuth = v; ApplySunAngles(); }, v => $"{v:0}°");
		AddSlider(body, "Sun intensity", 0f, 5f, () => sun != null ? sun.intensity : 0f, v => { if (sun != null) sun.intensity = v; });
		AddSlider(body, "Ambient", 0f, 2f, () => ambientScale, v => { Custom(); ambientScale = v; ApplyAmbient(); RefreshAll(); });
		AddSlider(body, "Fog density", 0f, 0.1f, () => RenderSettings.fogDensity, v => RenderSettings.fogDensity = v, v => v.ToString("0.000"));

		AddChoice(body, "Sun shadows", new[] { "Off", "Hard", "Soft" },
			() => sun != null ? (int)sun.shadows : 0, i => { if (sun != null) sun.shadows = (LightShadows)i; }, 3);
		var row3 = ShowcaseUI.Row(body);
		AddToggle(row3, "Ceiling light shadows", () => CeilingShadows, v => CeilingShadows = v);

		if (graphics.HasAsset)
		{
			AddSlider(body, "Shadow distance", 5f, 150f, () => graphics.ShadowDistance, v => graphics.ShadowDistance = v, v => $"{v:0} m");
			AddChoice(body, "Shadow cascades", new[] { "1", "2", "3", "4" }, () => graphics.ShadowCascades - 1, i => graphics.ShadowCascades = i + 1);
			AddChoice(body, "Shadow map size", new[] { "512", "1024", "2048", "4096" },
				() => System.Array.IndexOf(ShadowResolutions, graphics.ShadowResolution), i => graphics.ShadowResolution = ShadowResolutions[i]);
		}
	}

	// ---------------- Rendering & materials ----------------

	void BuildRendering(Transform body)
	{
		var row = ShowcaseUI.Row(body);
		AddToggle(row, "Post-processing", () => cameraData != null && cameraData.renderPostProcessing,
			v => { if (cameraData != null) cameraData.renderPostProcessing = v; });
		if (graphics.HasAsset)
			AddToggle(row, "HDR", () => graphics.Hdr, v => graphics.Hdr = v);

		if (cameraData != null)
			AddChoice(body, "Anti-aliasing", new[] { "None", "FXAA", "SMAA", "TAA" },
				() => (int)cameraData.antialiasing, i => cameraData.antialiasing = (AntialiasingMode)i);

		if (graphics.HasAsset)
		{
			AddChoice(body, "MSAA", new[] { "Off", "2x", "4x", "8x" },
				() => System.Array.IndexOf(MsaaSamples, graphics.Msaa), i => graphics.Msaa = MsaaSamples[i]);
			AddSlider(body, "Render scale", 0.25f, 2f, () => graphics.RenderScale, v => graphics.RenderScale = v, v => $"{v:0.00}x");
		}

		AddChoice(body, "Quality level", QualitySettings.names, () => graphics.QualityLevel,
			i => { graphics.QualityLevel = i; RefreshAll(); }, 3);

		AddChoice(body, "Material view", MaterialViewNames, () => (int)materialView.Current,
			i => materialView.Apply((ShowcaseMaterialView.Mode)i), 4);

		var debug = ShowcaseUI.Row(body);
		AddToggle(debug, "Rendering Debugger", () => graphics.DebuggerOpen, v => graphics.DebuggerOpen = v);
		ShowcaseUI.Label(body, "The Rendering Debugger (URP) adds albedo, normals, overdraw and lighting-only views. " +
			"Every setting here goes back to normal when you leave the scene.", 12f, ShowcaseUI.DimText);
	}

	// ---------------- Scene & help ----------------

	void BuildScene(Transform body)
	{
		AddSlider(body, "Time scale", 0f, 2f, () => timeScale, v =>
		{
			timeScale = v;
			if (!paused)
				Time.timeScale = v;
		}, v => $"x{v:0.00}");

		var row = ShowcaseUI.Row(body);
		AddToggle(row, "Pause", () => paused, v =>
		{
			paused = v;
			Time.timeScale = paused ? 0f : timeScale;
		});
		ShowcaseUI.Button(row, "Reset scene", () =>
		{
			Time.timeScale = 1f;
			PlayerLives.ReloadScene();
		}, 13f);

		ShowcaseUI.Label(body,
			"<b>Camera</b>\n" +
			"Left drag  orbit\n" +
			"Right drag  look, WASD / QE fly (Shift fast)\n" +
			"Middle drag  pan      Wheel  zoom\n\n" +
			"<b>Keys</b>\n" +
			"H  hide panel      F  focus      O  overview\n" +
			"Left / Right  previous / next exhibit\n" +
			"F1  debug overlay      F2  free camera",
			13f, ShowcaseUI.TextColor);
	}

	// ================= SELECTION RING =================

	void CreateRing()
	{
		var go = new GameObject("Selection Ring");
		go.transform.SetParent(transform, false);
		ring = go.AddComponent<LineRenderer>();
		ring.useWorldSpace = true;
		ring.loop = true;
		ring.positionCount = 64;
		ring.widthMultiplier = 0.05f;
		ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		ring.receiveShadows = false;
		ring.material = new Material(Shader.Find("Sprites/Default"));
		ring.startColor = ring.endColor = ShowcaseUI.AccentColor;
	}

	void UpdateRing()
	{
		bool show = selected != null && selected.content != null && selected.gameObject.activeInHierarchy;
		ring.enabled = show;
		if (!show)
			return;

		Bounds b = selected.GetBounds();
		float radius = Mathf.Max(b.extents.x, b.extents.z) + 0.3f;
		Vector3 center = new Vector3(b.center.x, selected.transform.position.y + 0.03f, b.center.z);
		for (int i = 0; i < ring.positionCount; i++)
		{
			float a = i * Mathf.PI * 2f / ring.positionCount;
			ring.SetPosition(i, center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
		}
	}
}
