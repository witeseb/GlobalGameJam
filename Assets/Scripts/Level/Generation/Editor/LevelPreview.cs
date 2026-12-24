using System;
using UnityEditor;
using UnityEngine;

// The layout shown by the Inspector map and the Scene view overlay. It asks LevelGenerator.PlanLayout for the
// real layout of one seed (data only, no GameObjects) and plans again when a setting that affects it changes.
// In play mode it shows the level that was actually generated.
public sealed class LevelPreview
{
	// Colours shared by the map and the Scene view.
	public static readonly Color Empty = new Color(0.13f, 0.14f, 0.16f);
	public static readonly Color GridLine = new Color(1f, 1f, 1f, 0.10f);
	public static readonly Color Room = new Color(0.36f, 0.50f, 0.62f);
	public static readonly Color Hallway = new Color(0.56f, 0.47f, 0.38f);
	public static readonly Color Door = Color.white;
	public static readonly Color Start = new Color(0.18f, 0.44f, 0.88f);
	public static readonly Color Cheese = new Color(0.76f, 0.54f, 0.08f);
	public static readonly Color Exit = new Color(0.16f, 0.56f, 0.30f);

	const string SeedKey = "LevelGenerator.PreviewSeed";

	public readonly LevelGenerator generator;
	readonly SerializedObject serialized;
	readonly SerializedProperty seed, gridWidth, gridHeight, cellSize, layoutSettings;
	int shownKey;

	public event Action Changed;

	public LevelLayout Layout { get; private set; }
	public KeyRooms Keys { get; private set; }
	public LayoutStats Stats { get; private set; }
	public int Seed { get; private set; }

	public LevelPreview(SerializedObject serialized)
	{
		this.serialized = serialized;
		generator = (LevelGenerator)serialized.targetObject;
		seed = serialized.FindProperty("seed");
		gridWidth = serialized.FindProperty("gridWidth");
		gridHeight = serialized.FindProperty("gridHeight");
		cellSize = serialized.FindProperty("cellSize");
		layoutSettings = serialized.FindProperty("layoutSettings");
		Refresh();
	}

	public bool ShowsPlayedLevel => Application.isPlaying && generator.Layout != null;

	// Locked: the game always builds this seed. Unlocked (saved as seed 0): a new layout every run.
	public bool SeedLocked => seed.intValue != 0;

	public int WantedRooms => layoutSettings.FindPropertyRelative("roomCount").intValue;
	public Vector2Int MinRoom => layoutSettings.FindPropertyRelative("minRoomSize").vector2IntValue;
	public Vector2Int MaxRoom => layoutSettings.FindPropertyRelative("maxRoomSize").vector2IntValue;

	// Changes whenever a setting that affects the layout changes (the seed is not included).
	public int SettingsKey => HashCode.Combine(layoutSettings.contentHash, gridWidth.intValue, gridHeight.intValue, cellSize.floatValue);

	// Cheap when nothing changed, so it can be called often.
	public void Refresh()
	{
		serialized.UpdateIfRequiredOrScript();
		int wantedSeed = ShowsPlayedLevel ? generator.LastSeed
			: SeedLocked ? seed.intValue
			: SessionState.GetInt(SeedKey, 1);
		int key = HashCode.Combine(SettingsKey, wantedSeed, generator.transform.position, ShowsPlayedLevel);
		if (Layout != null && key == shownKey)
			return;

		shownKey = key;
		Seed = wantedSeed;
		(Layout, Keys) = ShowsPlayedLevel ? (generator.Layout, generator.KeyRooms) : generator.PlanLayout(Seed);
		Stats = LayoutStats.Measure(Layout, Keys);
		Changed?.Invoke();
		SceneView.RepaintAll();
	}

	public void SetSeed(int value)
	{
		if (value == 0)
			value = 1; // 0 means "random" to the generator
		SessionState.SetInt(SeedKey, value);
		if (SeedLocked)
		{
			seed.intValue = value;
			serialized.ApplyModifiedProperties();
		}
		Refresh();
	}

	public void SetSeedLocked(bool locked)
	{
		SessionState.SetInt(SeedKey, Seed);
		seed.intValue = locked ? Seed : 0;
		serialized.ApplyModifiedProperties();
		Refresh();
	}

	public void SetGridSize(int width, int height)
	{
		gridWidth.intValue = Mathf.Clamp(width, LevelGenerator.MinGridCells, LevelGenerator.MaxGridCells);
		gridHeight.intValue = Mathf.Clamp(height, LevelGenerator.MinGridCells, LevelGenerator.MaxGridCells);
		serialized.ApplyModifiedProperties();
		Refresh();
	}

	public void SetCellSize(float value)
	{
		cellSize.floatValue = value;
		serialized.ApplyModifiedProperties();
		Refresh();
	}

	// Width of the floor tile in metres (what one cell should measure); 0 if no tile is assigned.
	public float MeasureTileSize()
	{
		var tile = serialized.FindProperty("geometrySettings").FindPropertyRelative("floorPrefab").objectReferenceValue as GameObject;
		if (tile == null)
			return 0f;
		float min = float.MaxValue, max = float.MinValue;
		foreach (var filter in tile.GetComponentsInChildren<MeshFilter>(true))
		{
			if (filter.sharedMesh == null)
				continue;
			var b = filter.sharedMesh.bounds;
			for (int i = 0; i < 8; i++)
			{
				var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
				float x = filter.transform.TransformPoint(corner).x;
				min = Mathf.Min(min, x);
				max = Mathf.Max(max, x);
			}
		}
		return max > min ? max - min : 0f;
	}

	public Color ColorOf(LevelLayout.Room room) =>
		Keys == null ? Room : room == Keys.Start ? Start : room == Keys.Cheese ? Cheese : room == Keys.Exit ? Exit : Room;

	// Key rooms by name, the others by number, so colour is never the only cue.
	public string NameOf(LevelLayout.Room room) =>
		Keys == null ? $"{room.id}" : room == Keys.Start ? "START" : room == Keys.Cheese ? "CHEESE" : room == Keys.Exit ? "EXIT" : $"{room.id}";

	public string Describe(Vector2Int cell)
	{
		var type = Layout[cell];
		string text = $"Cell {cell.x}, {cell.y}: ";
		if (type == LevelLayout.CellType.Empty)
			return text + "empty";

		if (type == LevelLayout.CellType.Room)
		{
			var room = Layout.Rooms[Layout.RoomIdAt(cell)];
			text += $"room {NameOf(room)}, {SizeText(room.rect.size, Layout.cellSize)}";
		}
		else
		{
			text += "hallway";
		}
		int walk = Keys != null ? Keys.DistFromStart[cell.x, cell.y] : -1;
		return text + (walk >= 0 ? $", {walk * Layout.cellSize:0.#} m walk from the start" : ", can't be reached from the start");
	}

	public static string SizeText(Vector2Int cells, float cellSize) =>
		$"{cells.x} x {cells.y} cells ({cells.x * cellSize:0.#} x {cells.y * cellSize:0.#} m)";
}
