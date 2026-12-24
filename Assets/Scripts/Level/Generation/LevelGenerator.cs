using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

// Builds a random level on a grid. This component holds the settings and runs the steps in order;
// each step lives in its own class:
// 1. LayoutPlanner        - rooms, room links, hallways and doorways (data only, into a LevelLayout).
// 2. LevelGeometryBuilder - floors, walls, roofs, hallway pieces, columns and lights.
// 3. KeyRooms             - start / exit / big-cheese rooms, by walking distance.
// 4. RoomFurnisher        - furniture and ingredients in every room, keeping doorways and spawns clear.
// 5. LevelPopulator       - spawn points, patrol waypoints and cat spawn points.
// 6. NavMesh bake, then static batching.
// Runs before the spawn scripts' Awake, so their containers are already filled.
// Editor/LevelGeneratorEditor previews the layout in the Inspector and Scene view, from the same PlanLayout.
[DefaultExecutionOrder(-100)]
public class LevelGenerator : MonoBehaviour
{
	[Header("Generation")]
	[Tooltip("0 = new random layout every run.")]
	[SerializeField] private int seed = 0;
	[SerializeField] private bool generateOnAwake = true;

	[Header("Grid")]
	[SerializeField, Range(MinGridCells, MaxGridCells), Tooltip("Cells along X.")] private int gridWidth = 30;
	[SerializeField, Range(MinGridCells, MaxGridCells), Tooltip("Cells along Z.")] private int gridHeight = 30;
	[SerializeField, Min(0.5f), Tooltip("Metres per cell. One cell is one floor tile, so this must match the size of the tile and hallway prefabs. To resize the level, change the grid or the room sizes instead.")]
	private float cellSize = 2.5f;

	[SerializeField] private LayoutPlanner.Settings layoutSettings = new LayoutPlanner.Settings();
	[SerializeField] private LevelGeometryBuilder.Settings geometrySettings = new LevelGeometryBuilder.Settings();
	[SerializeField] private LevelPopulator.Settings populationSettings = new LevelPopulator.Settings();

	[Header("Furniture")]
	[Tooltip("Furnishes each room after it is built. Leave empty for bare rooms.")]
	[SerializeField] private RoomFurnisher furnisher;

	[Header("Navigation")]
	[Tooltip("Rebuilt after every Generate() so cats can path through the new layout. Set it to collect Physics Colliders from this object's children.")]
	[SerializeField] private NavMeshSurface navMeshSurface;

	public const int MinGridCells = 4;
	public const int MaxGridCells = 100;
	const string GeneratedRootName = "Generated";

	public LevelLayout Layout { get; private set; }
	public KeyRooms KeyRooms { get; private set; }
	public int LastSeed { get; private set; }
	public bool HasGeneratedLevel => transform.Find(GeneratedRootName) != null;

	void Awake()
	{
		if (generateOnAwake)
			Generate();
	}

	void OnValidate() => layoutSettings.Validate();

	// ================= GENERATE =================
	[ContextMenu("Generate")]
	public void Generate() => Generate(seed != 0 ? seed : System.Environment.TickCount);

	public void Generate(int withSeed)
	{
		Clear();

		LastSeed = withSeed;
		var rng = new System.Random(LastSeed);
		(Layout, KeyRooms) = PlanLayout(rng);

		var root = GenerationUtils.CreateChild(transform, GeneratedRootName);
		var built = LevelGeometryBuilder.Build(Layout, geometrySettings, root);

		var freeSpots = FurnishRooms(built, rng);
		LevelPopulator.Populate(Layout, KeyRooms, freeSpots, populationSettings, rng, transform);

		BakeNavMesh();

		if (Application.isPlaying)
			StaticBatchingUtility.Combine(root.gameObject);

		Debug.Log($"[LevelGenerator] seed {LastSeed}: {Layout.Rooms.Count}/{layoutSettings.roomCount} rooms, {Layout.Connections.Count} connections, {Layout.DoorwayCount} doorways");
		if (Layout.Rooms.Count < layoutSettings.roomCount)
			Debug.LogWarning($"[LevelGenerator] Only fit {Layout.Rooms.Count}/{layoutSettings.roomCount} rooms. Increase the grid size or reduce room size/spacing.");
		if (KeyRooms != null && KeyRooms.UnreachableRooms > 0)
			Debug.LogWarning($"[LevelGenerator] {KeyRooms.UnreachableRooms} room(s) are not reachable from the start room.");
	}

	// The rooms, hallways and key rooms a seed gives with the current settings. Data only, no GameObjects:
	// Generate() builds exactly this layout, and the editor preview draws it.
	public (LevelLayout layout, KeyRooms keyRooms) PlanLayout(int withSeed) => PlanLayout(new System.Random(withSeed));

	(LevelLayout, KeyRooms) PlanLayout(System.Random rng)
	{
		var layout = new LevelLayout(gridWidth, gridHeight, cellSize, transform.position);
		LayoutPlanner.Plan(layout, layoutSettings, rng);
		return (layout, KeyRooms.Choose(layout, rng));
	}

	[ContextMenu("Clear")]
	public void Clear()
	{
		Layout = null;
		KeyRooms = null;

		if (navMeshSurface != null)
		{
			navMeshSurface.RemoveData();
			navMeshSurface.navMeshData = null;
		}

		var existing = transform.Find(GeneratedRootName);
		if (existing != null)
			GenerationUtils.Destroy(existing.gameObject);

		LevelPopulator.Clear(populationSettings, transform);
	}

	// ================= FURNITURE =================
	// Describes each room to the furnisher (floor, doorways, spawn spots to keep clear).
	// Returns the free, reachable floor spots per room id for the populator.
	Dictionary<int, List<Vector3>> FurnishRooms(LevelGeometryBuilder.Result built, System.Random rng)
	{
		var freeSpots = new Dictionary<int, List<Vector3>>();
		if (furnisher == null)
			return freeSpots;

		// Ingredients use their own stream (derived from the seed), so changing ingredient settings
		// never moves furniture, spawn points or cats.
		var decorationRng = new System.Random(unchecked(LastSeed * 486187739 + 17));

		var doorsByRoom = new Dictionary<int, List<RoomFurnisher.Door>>();
		foreach (var (roomId, cell, outward) in Layout.Doorways())
		{
			Vector3 edge = Layout.EdgeToWorld(cell, outward);
			if (!doorsByRoom.TryGetValue(roomId, out var list))
				doorsByRoom[roomId] = list = new List<RoomFurnisher.Door>();
			list.Add(new RoomFurnisher.Door { point = new Vector2(edge.x, edge.z), inward = new Vector2(-outward.x, -outward.y) });
		}

		foreach (var room in Layout.Rooms)
		{
			var request = new RoomFurnisher.Request
			{
				floor = Layout.RoomFloorRect(room),
				floorY = Layout.origin.y,
				doorWidth = cellSize,
				parent = GenerationUtils.CreateChild(built.rooms[room.id], "Furniture"),
				rng = rng,
				decorationRng = decorationRng,
			};
			if (doorsByRoom.TryGetValue(room.id, out var doors))
				request.doors.AddRange(doors);
			// Player and big cheese spawn in the room centre; the exit hole needs the floor in front of it.
			if (KeyRooms != null)
			{
				if (room == KeyRooms.Start || room == KeyRooms.Cheese)
					request.keepClear.Add(Flat(Layout.RoomCenterWorld(room, 0f)));
				if (room == KeyRooms.Exit)
					request.keepClear.Add(Flat(LevelPopulator.ExitApproach(Layout, KeyRooms, populationSettings)));
			}

			freeSpots[room.id] = furnisher.Furnish(request);
		}
		return freeSpots;
	}

	static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);

	// ================= NAVIGATION =================
	// Bake before static batching (the surface reads colliders, not the combined meshes).
	void BakeNavMesh()
	{
		if (navMeshSurface == null)
		{
			Debug.LogWarning("[LevelGenerator] No NavMeshSurface assigned: cats will have no NavMesh to walk on.");
			return;
		}

		navMeshSurface.BuildNavMesh();
		// Never save the generated NavMesh into the scene: embedded NavMeshData forces the whole scene
		// file to binary. It is rebuilt on every Generate() anyway.
		if (navMeshSurface.navMeshData != null)
			navMeshSurface.navMeshData.hideFlags = HideFlags.DontSave;
	}
}
