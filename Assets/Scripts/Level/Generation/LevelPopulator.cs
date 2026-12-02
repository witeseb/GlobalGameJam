using System.Collections.Generic;
using UnityEngine;

// Generation step 4 (after furnishing): fills the containers the gameplay scripts read.
// - Spawn points for PlayerSpawnManager / ExitSpawner / CheeseSpawner, on free reachable floor.
// - Patrol waypoints (spread over each room + every hallway junction) for the PatrolNetwork.
// - Cat spawn points for CatSpawner, in rooms far from the start and from each other.
public sealed class LevelPopulator
{
	[System.Serializable]
	public class Settings
	{
		[Header("Spawn Points (filled on generate)")]
		public Transform playerSpawnContainer;
		public Transform exitPointContainer;
		public Transform bigCheeseContainer;
		public Transform smallCheeseContainer;
		[Min(0)] public int smallCheesePoints = 10;
		public float playerSpawnHeight = 1f;
		[Tooltip("Pivot height of the exit hole. 0.5 puts Exit.prefab's flat bottom on the floor; its round lower edge sinks into the floor, leaving an arch (as in Level).")]
		public float exitHeight = 0.5f;
		[Tooltip("How far the exit hole sits in front of the wall line; its back half sinks into the wall.")]
		public float exitWallInset = 0.05f;
		[Tooltip("Floor kept free of furniture in front of the exit hole (depth into the room).")]
		public float exitClearDepth = 1f;
		public float cheeseHeight = 0f;

		[Header("Cats")]
		[Tooltip("Filled with PatrolWaypoints on generate: spots in each room + hallway junctions. Must be on its own GameObject.")]
		public PatrolNetwork patrolNetwork;
		[Tooltip("Filled with one point per cat; CatSpawner spawns the cats there.")]
		public Transform catSpawnContainer;
		[Min(1), Tooltip("Roughly one cat per this many rooms.")]
		public int roomsPerCat = 3;
		[Min(0)] public int minCats = 1;
		[Min(0)] public int maxCats = 5;
		[Min(0), Tooltip("Cats only spawn in rooms at least this many cells' walk from the start room (relaxed if no room qualifies).")]
		public int minCatSpawnDistance = 8;
		[Min(0), Tooltip("Waypoints per room on top of the one nearest its centre (small rooms get fewer).")]
		public int extraRoomWaypoints = 2;
	}

	readonly LevelLayout layout;
	readonly KeyRooms keys;
	readonly IReadOnlyDictionary<int, List<Vector3>> freeSpots;
	readonly Settings s;
	readonly System.Random rng;

	// freeSpots: per room id, free floor spots reachable from the doorways (from RoomFurnisher).
	// Rooms without an entry fall back to their cell centres.
	public static void Populate(LevelLayout layout, KeyRooms keys, IReadOnlyDictionary<int, List<Vector3>> freeSpots,
		Settings settings, System.Random rng, Transform generator)
	{
		if (keys == null)
			return;

		var populator = new LevelPopulator(layout, keys, freeSpots, settings, rng);
		populator.PlaceSpawnPoints();
		if (IsPatrolNetworkValid(settings, generator))
			populator.PlacePatrolWaypoints();
		populator.PlaceCatSpawnPoints();
	}

	public static void Clear(Settings settings, Transform generator)
	{
		GenerationUtils.ClearChildren(settings.playerSpawnContainer);
		GenerationUtils.ClearChildren(settings.exitPointContainer);
		GenerationUtils.ClearChildren(settings.bigCheeseContainer);
		GenerationUtils.ClearChildren(settings.smallCheeseContainer);
		GenerationUtils.ClearChildren(settings.catSpawnContainer);
		// Clearing the network deletes all its children, so it must not share the generator's object.
		if (IsPatrolNetworkValid(settings, generator))
			GenerationUtils.ClearChildren(settings.patrolNetwork.transform);
	}

	static bool IsPatrolNetworkValid(Settings settings, Transform generator)
	{
		if (settings.patrolNetwork == null)
			return false;
		if (settings.patrolNetwork.transform != generator)
			return true;
		Debug.LogError("[LevelGenerator] Put the PatrolNetwork on its own GameObject, not on the LevelGenerator.");
		return false;
	}

	LevelPopulator(LevelLayout layout, KeyRooms keys, IReadOnlyDictionary<int, List<Vector3>> freeSpots, Settings settings, System.Random rng)
	{
		this.layout = layout;
		this.keys = keys;
		this.freeSpots = freeSpots;
		s = settings;
		this.rng = rng;
	}

	// ================= SPAWN POINTS =================
	void PlaceSpawnPoints()
	{
		AddPoint(s.playerSpawnContainer, "PlayerSpawnPoint", layout.RoomCenterWorld(keys.Start, s.playerSpawnHeight));
		PlaceExitHole();
		AddPoint(s.bigCheeseContainer, "BigCheesePoint", layout.RoomCenterWorld(keys.Cheese, s.cheeseHeight));

		// Small cheese: random distinct reachable floor spots in rooms other than the start room,
		// at least 1 m from the big cheese.
		var bigCheese = layout.RoomCenterWorld(keys.Cheese, 0f);
		var spots = new List<Vector3>();
		foreach (var r in layout.Rooms)
		{
			if ((r == keys.Start && layout.Rooms.Count > 1) || !keys.IsReachable(r))
				continue;

			if (freeSpots.TryGetValue(r.id, out var free))
			{
				foreach (var p in free)
					if (r != keys.Cheese || GenerationUtils.FlatDistance(p, bigCheese) > 1f)
						spots.Add(p);
			}
			else
			{
				foreach (var c in r.rect.allPositionsWithin)
					if (c != keys.Cheese.Center)
						spots.Add(layout.CellToWorld(c));
			}
		}

		int count = Mathf.Min(s.smallCheesePoints, spots.Count);
		for (int i = 0; i < count; i++)
		{
			int index = rng.Next(spots.Count);
			AddPoint(s.smallCheeseContainer, "SmallCheesePoint", spots[index] + Vector3.up * s.cheeseHeight);
			spots.RemoveAt(index);
		}
	}

	// The exit is a hole set into the wall (like the hand-placed exits in Level): its flat face lies in
	// the wall plane, its bottom on the floor.
	void PlaceExitHole()
	{
		if (s.exitPointContainer == null)
			return;
		var wall = keys.ExitWall;
		Vector3 position = layout.EdgeToWorld(wall.cell, wall.outward) + wall.Inward * s.exitWallInset + Vector3.up * s.exitHeight;
		var point = GenerationUtils.CreateChild(s.exitPointContainer, "ExitPoint");
		point.SetPositionAndRotation(position, Quaternion.LookRotation(wall.Inward));
	}

	// Floor point in front of the exit hole that the furnisher keeps clear and reachable.
	public static Vector3 ExitApproach(LevelLayout layout, KeyRooms keys, Settings settings) =>
		layout.EdgeToWorld(keys.ExitWall.cell, keys.ExitWall.outward) + keys.ExitWall.Inward * settings.exitClearDepth;

	void AddPoint(Transform container, string pointName, Vector3 position)
	{
		if (container == null)
			return;
		var point = GenerationUtils.CreateChild(container, pointName);
		point.SetPositionAndRotation(position, Quaternion.Euler(0f, rng.Next(4) * 90f, 0f));
	}

	// ================= PATROL WAYPOINTS =================
	// Room waypoints spread over each room's free floor, plus one at every hallway junction (3+ exits).
	void PlacePatrolWaypoints()
	{
		foreach (var room in layout.Rooms)
		{
			if (!keys.IsReachable(room))
				continue;

			int count = Mathf.Clamp(room.Area / 4, 1, 1 + s.extraRoomWaypoints);
			foreach (var p in SpreadPick(RoomSpots(room), layout.RoomCenterWorld(room, 0f), count))
				AddWaypoint(p, PatrolWaypoint.Kind.Room);
		}

		for (int x = 0; x < layout.width; x++)
		{
			for (int y = 0; y < layout.height; y++)
			{
				var cell = new Vector2Int(x, y);
				if (layout[cell] != LevelLayout.CellType.Hallway || keys.DistFromStart[x, y] < 0)
					continue;
				if (CountBits(layout.OpenSides(cell)) >= 3)
					AddWaypoint(layout.CellToWorld(cell), PatrolWaypoint.Kind.Junction);
			}
		}

		s.patrolNetwork.Refresh();
	}

	void AddWaypoint(Vector3 position, PatrolWaypoint.Kind kind)
	{
		var go = new GameObject(kind == PatrolWaypoint.Kind.Room ? "Waypoint_Room" : "Waypoint_Junction");
		go.transform.SetParent(s.patrolNetwork.transform, false);
		go.transform.position = new Vector3(position.x, layout.origin.y, position.z);
		go.AddComponent<PatrolWaypoint>().kind = kind;
	}

	// ================= CAT SPAWNS =================
	// About one cat per roomsPerCat rooms, in rooms far from the start, spread out from each other.
	void PlaceCatSpawnPoints()
	{
		if (s.catSpawnContainer == null)
			return;

		var candidates = new List<LevelLayout.Room>();
		foreach (var r in layout.Rooms)
			if (r != keys.Start && keys.DistanceFromStart(r) >= s.minCatSpawnDistance)
				candidates.Add(r);

		// Small layouts: fall back to any reachable room except the start room.
		if (candidates.Count == 0)
			foreach (var r in layout.Rooms)
				if (r != keys.Start && keys.IsReachable(r))
					candidates.Add(r);

		int count = Mathf.Clamp(Mathf.RoundToInt(layout.Rooms.Count / (float)s.roomsPerCat), s.minCats, s.maxCats);
		count = Mathf.Min(count, candidates.Count);

		// Farthest-point picking: each cat goes in the candidate room farthest from the start and from the cats placed so far.
		var taken = new List<Vector3> { layout.RoomCenterWorld(keys.Start, 0f) };
		for (int i = 0; i < count; i++)
		{
			LevelLayout.Room best = null;
			float bestDist = -1f;
			foreach (var r in candidates)
			{
				Vector3 c = layout.RoomCenterWorld(r, 0f);
				float d = float.MaxValue;
				foreach (var t in taken)
					d = Mathf.Min(d, Vector3.Distance(c, t));
				if (d > bestDist) { bestDist = d; best = r; }
			}

			candidates.Remove(best);
			Vector3 center = layout.RoomCenterWorld(best, 0f);
			taken.Add(center);
			AddPoint(s.catSpawnContainer, "CatSpawnPoint", SpreadPick(RoomSpots(best), center, 1)[0]);
		}
	}

	// ================= HELPERS =================
	// Free floor spots of a room (from the furnisher), or its cell centres when unfurnished.
	List<Vector3> RoomSpots(LevelLayout.Room room)
	{
		if (freeSpots.TryGetValue(room.id, out var free) && free.Count > 0)
			return free;

		var spots = new List<Vector3>();
		foreach (var c in room.rect.allPositionsWithin)
			spots.Add(layout.CellToWorld(c));
		return spots;
	}

	// First the spot nearest the centre, then repeatedly the spot farthest from those already picked.
	static List<Vector3> SpreadPick(List<Vector3> spots, Vector3 center, int count)
	{
		var picked = new List<Vector3>();
		if (spots.Count == 0)
		{
			picked.Add(center);
			return picked;
		}

		Vector3 first = spots[0];
		foreach (var sp in spots)
			if (GenerationUtils.FlatDistance(sp, center) < GenerationUtils.FlatDistance(first, center))
				first = sp;
		picked.Add(first);

		while (picked.Count < count && picked.Count < spots.Count)
		{
			Vector3 best = spots[0];
			float bestDist = -1f;
			foreach (var sp in spots)
			{
				float d = float.MaxValue;
				foreach (var p in picked)
					d = Mathf.Min(d, GenerationUtils.FlatDistance(sp, p));
				if (d > bestDist) { bestDist = d; best = sp; }
			}
			if (bestDist <= 0.01f)
				break;
			picked.Add(best);
		}
		return picked;
	}

	static int CountBits(int mask)
	{
		int n = 0;
		for (; mask != 0; mask &= mask - 1)
			n++;
		return n;
	}
}
