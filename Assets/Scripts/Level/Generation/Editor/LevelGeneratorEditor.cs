using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

// Inspector for LevelGenerator, laid out for tuning the level: a live map of the current seed, the grid and
// room settings with their real sizes, checks for settings that can't work, and a test over many seeds.
// The same preview is drawn in the Scene view (LevelSceneOverlay).
[CustomEditor(typeof(LevelGenerator))]
public class LevelGeneratorEditor : Editor
{
	const string OverlayPref = "LevelGenerator.ShowInScene";
	const int TestSeeds = 100;

	LevelPreview preview;

	LevelMapElement map;
	Label mapInfo, gridInfo, testResult;
	IntegerField seedField;
	Toggle lockToggle;
	LevelScaleElement scale;
	HelpBox tileWarning, roomWarning, builtNotice;
	VisualElement testSeedButtons;

	LevelSeedTest test, previousTest;
	int testedKey;

	static bool ShowInScene
	{
		get => EditorPrefs.GetBool(OverlayPref, true);
		set => EditorPrefs.SetBool(OverlayPref, value);
	}

	// ================= LAYOUT =================
	public override VisualElement CreateInspectorGUI()
	{
		preview = new LevelPreview(serializedObject);

		var root = new VisualElement();
		string script = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
		root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.ChangeExtension(script, ".uss")));

		AddMap(root);
		AddSeedControls(root);
		AddGridSettings(root);
		AddLayoutSettings(root);
		AddSeedTest(root);
		AddRemainingSettings(root);

		preview.Changed += ShowPreview;
		root.TrackSerializedObjectValue(serializedObject, _ => preview.Refresh());
		// Catches what isn't a setting: play mode, the generated level, the object being moved.
		root.schedule.Execute(() => { preview.Refresh(); ShowNotices(); }).Every(500);
		ShowPreview();
		return root;
	}

	void AddMap(VisualElement root)
	{
		map = new LevelMapElement(preview);
		mapInfo = new Label();
		mapInfo.AddToClassList("level-map-info");
		map.CellHovered += cell => mapInfo.text = cell.HasValue ? preview.Describe(cell.Value) : Summary();
		root.Add(map);
		root.Add(mapInfo);

		roomWarning = new HelpBox("", HelpBoxMessageType.Warning);
		root.Add(roomWarning);
	}

	void AddSeedControls(VisualElement root)
	{
		seedField = new IntegerField("Seed shown") { isDelayed = true };
		seedField.RegisterValueChangedCallback(e => preview.SetSeed(e.newValue));
		root.Add(Row(seedField,
			new Button(() => preview.SetSeed(preview.Seed - 1)) { text = "<", tooltip = "Previous seed" },
			new Button(() => preview.SetSeed(preview.Seed + 1)) { text = ">", tooltip = "Next seed" },
			new Button(() => preview.SetSeed(Random.Range(1, 1000000))) { text = "Random" }));

		lockToggle = new Toggle("Always play this seed")
		{
			tooltip = "On: the game always builds the layout shown here. Off: a new random layout every run.",
		};
		lockToggle.RegisterValueChangedCallback(e => preview.SetSeedLocked(e.newValue));
		root.Add(lockToggle);
		root.Add(new PropertyField(serializedObject.FindProperty("generateOnAwake")));

		var overlayToggle = new Toggle("Show in Scene view") { value = ShowInScene, tooltip = "Draws this layout at real size while the generator is selected. Drag the white cubes to resize the grid." };
		overlayToggle.RegisterValueChangedCallback(e => { ShowInScene = e.newValue; SceneView.RepaintAll(); });
		root.Add(overlayToggle);

		root.Add(Row(
			new Button(() => LevelSceneOverlay.Frame(preview)) { text = "Look at it from above" },
			new Button(() => { preview.generator.Generate(preview.Seed); ShowNotices(); }) { text = "Build in scene", tooltip = "Builds the layout shown here, with walls and furniture." },
			new Button(() => { preview.generator.Clear(); ShowNotices(); }) { text = "Clear" }));
		builtNotice = new HelpBox("A built level is in the scene. Clear it before you save, or it is saved into the scene file. The game builds its own level when it starts.", HelpBoxMessageType.Info);
		root.Add(builtNotice);
	}

	void AddGridSettings(VisualElement root)
	{
		AddFields(root, "gridWidth", "gridHeight", "cellSize");
		gridInfo = Text(root);

		tileWarning = new HelpBox("", HelpBoxMessageType.Warning);
		tileWarning.Add(new Button(() => preview.SetCellSize(RoundedTileSize())) { text = "Match the tiles" });
		root.Add(tileWarning);

		scale = new LevelScaleElement();
		root.Add(scale);
	}

	void AddLayoutSettings(VisualElement root)
	{
		var property = serializedObject.FindProperty("layoutSettings");
		var end = property.GetEndProperty();
		property.NextVisible(true);
		while (!SerializedProperty.EqualContents(property, end))
		{
			root.Add(new PropertyField(property.Copy()));
			if (!property.NextVisible(false))
				break;
		}
	}

	void AddSeedTest(VisualElement root)
	{
		var title = new Label("Test these settings");
		title.AddToClassList("level-section");
		root.Add(title);
		root.Add(new Button(RunTest) { text = $"Try {TestSeeds} seeds", tooltip = "Plans many layouts (nothing is built) to show what these settings give in general." });
		testResult = Text(root);
		testSeedButtons = Row(
			new Button(() => preview.SetSeed(test.fewestRoomsSeed)) { text = "See fewest rooms" },
			new Button(() => preview.SetSeed(test.shortestSeed)) { text = "See shortest route" },
			new Button(() => preview.SetSeed(test.longestSeed)) { text = "See longest route" });
		root.Add(testSeedButtons);
	}

	// Everything not shown above, so settings added to the generator later still appear.
	void AddRemainingSettings(VisualElement root)
	{
		var foldout = new Foldout { text = "Prefabs, spawns and furniture", value = false, viewDataKey = "level-generator-rest" };
		foldout.AddToClassList("level-section");
		var property = serializedObject.GetIterator();
		property.NextVisible(true);
		do
		{
			switch (property.name)
			{
				case "m_Script":
				case "seed":
				case "generateOnAwake":
				case "gridWidth":
				case "gridHeight":
				case "cellSize":
				case "layoutSettings":
					break;
				default:
					foldout.Add(new PropertyField(property.Copy()));
					break;
			}
		} while (property.NextVisible(false));
		root.Add(foldout);
	}

	// ================= UPDATES =================
	void ShowPreview()
	{
		float cell = preview.Layout.cellSize;
		map.Redraw(); // also resets mapInfo to the summary
		seedField.SetValueWithoutNotify(preview.Seed);
		lockToggle.SetValueWithoutNotify(preview.SeedLocked);
		gridInfo.text = "Level area: " + LevelPreview.SizeText(new Vector2Int(preview.Layout.width, preview.Layout.height), cell);
		scale.Show(preview.MinRoom, preview.MaxRoom, cell);

		string problem = RoomProblem();
		roomWarning.text = problem;
		SetVisible(roomWarning, problem != "");

		float tile = RoundedTileSize();
		tileWarning.text = $"Cells are {cell:0.##} m but the floor tile is {tile:0.##} m, so tiles and walls will " +
			(cell > tile ? "leave gaps" : "overlap") + ". To resize the level, change the grid or the room sizes.";
		SetVisible(tileWarning, tile > 0f && Mathf.Abs(tile - cell) > 0.02f);

		ShowTest();
		ShowNotices();
	}

	void ShowNotices()
	{
		SetVisible(builtNotice, !Application.isPlaying && preview.generator.HasGeneratedLevel);
		bool editable = !Application.isPlaying;
		seedField.SetEnabled(editable);
		lockToggle.SetEnabled(editable);
	}

	string Summary()
	{
		var s = preview.Stats;
		return $"{s.rooms} of {preview.WantedRooms} rooms. Start to cheese {s.startToCheese:0} m, cheese to exit {s.cheeseToExit:0} m.";
	}

	string RoomProblem()
	{
		var layout = preview.Layout;
		var max = preview.MaxRoom;
		// The planner keeps a one-cell border around the grid.
		if (max.x > layout.width - 2 || max.y > layout.height - 2)
			return $"The largest room ({max.x} x {max.y} cells) doesn't fit this grid. The most it can hold is {layout.width - 2} x {layout.height - 2}.";
		if (preview.Stats.rooms < preview.WantedRooms)
			return $"Only {preview.Stats.rooms} of {preview.WantedRooms} rooms fit with this seed. Make the grid bigger, or the rooms fewer, smaller or closer together.";
		if (preview.Stats.unreachable > 0)
			return $"{preview.Stats.unreachable} room(s) can't be reached from the start.";
		return "";
	}

	// ================= SEED TEST =================
	void RunTest()
	{
		int key = preview.SettingsKey;
		if (test != null && key != testedKey)
			previousTest = test; // keep the old numbers to compare against
		test = LevelSeedTest.Run(preview.generator, preview.WantedRooms, TestSeeds);
		testedKey = key;
		ShowTest();
	}

	void ShowTest()
	{
		bool current = test != null && testedKey == preview.SettingsKey;
		SetVisible(testSeedButtons, current);
		if (test == null)
		{
			testResult.text = "Shows how often every room fits, and how long the player's route is.";
			return;
		}

		var t = test;
		var old = previousTest;
		string Before(string value) => old != null ? $"  (before: {value})" : "";
		testResult.text = (current ? "" : "Settings changed since this test. Run it again to compare.\n") +
			$"All {t.wantedRooms} rooms fit: {t.complete} of {t.seeds} seeds{Before(old != null ? $"{old.complete} of {old.seeds}" : "")}\n" +
			$"Rooms: {t.averageRooms:0.0} on average, {t.fewestRooms} at worst{Before($"{old?.averageRooms:0.0}")}\n" +
			$"Start to cheese to exit: {t.averageRoute:0} m on average, from {t.shortestRoute:0} to {t.longestRoute:0} m{Before($"{old?.averageRoute:0} m")}\n" +
			$"Extra links (possible loops): {t.averageExtraLinks:0.0} on average{Before($"{old?.averageExtraLinks:0.0}")}\n" +
			$"Grid used by rooms and hallways: {t.averageUsed * 100f:0}%{Before($"{old?.averageUsed * 100f:0}%")}";
	}

	// ================= SCENE VIEW =================
	void OnSceneGUI()
	{
		if (preview == null || !ShowInScene)
			return;
		preview.Refresh();
		LevelSceneOverlay.Draw(preview);
	}

	// ================= HELPERS =================
	float RoundedTileSize() => Mathf.Round(preview.MeasureTileSize() * 100f) / 100f;

	void AddFields(VisualElement root, params string[] names)
	{
		foreach (var name in names)
			root.Add(new PropertyField(serializedObject.FindProperty(name)));
	}

	static Label Text(VisualElement root)
	{
		var label = new Label();
		label.AddToClassList("level-text");
		root.Add(label);
		return label;
	}

	static VisualElement Row(params VisualElement[] children)
	{
		var row = new VisualElement();
		row.AddToClassList("level-row");
		foreach (var child in children)
			row.Add(child);
		return row;
	}

	static void SetVisible(VisualElement element, bool visible) => element.EnableInClassList("level-hidden", !visible);
}
