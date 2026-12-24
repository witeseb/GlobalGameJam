using System.Collections.Generic;
using UnityEngine;

// Generation step 1: decides the layout (no GameObjects).
// 1. Places rooms of random size on the grid, with spacing between them.
// 2. Links rooms: minimum spanning tree over room centres + a few extra links for loops.
// 3. Carves hallways with A* (prefers straight runs and reusing existing hallways); every step where a
//    path crosses between a room and a hallway becomes a doorway.
public sealed class LayoutPlanner
{
	[System.Serializable]
	public class Settings
	{
		[Header("Rooms")]
		[Min(1)] public int roomCount = 8;
		[Tooltip("Smallest room, in cells (X, Z).")]
		public Vector2Int minRoomSize = new Vector2Int(2, 2);
		[Tooltip("Largest room, in cells (X, Z).")]
		public Vector2Int maxRoomSize = new Vector2Int(6, 5);
		[Min(1), Tooltip("Empty cells kept between rooms, leaving space for hallways.")]
		public int roomSpacing = 2;
		[Min(1)] public int maxPlacementAttempts = 500;

		[Header("Hallways")]
		[Range(0f, 1f), Tooltip("Chance to add a non-essential link between nearby rooms (creates loops).")]
		public float extraConnectionChance = 0.25f;
		[Min(0f), Tooltip("Extra path cost for each turn. Higher = straighter hallways.")]
		public float turnCost = 2f;
		[Min(0.1f), Tooltip("Cost of walking through an existing hallway cell (lower = more merging).")]
		public float hallwayReuseCost = 0.5f;
		[Min(0f), Tooltip("Extra cost for a new hallway cell touching a room wall.")]
		public float roomAdjacentPenalty = 1.5f;
		[Min(0f), Tooltip("Extra cost for a new hallway cell running right next to an existing hallway.")]
		public float parallelHallwayPenalty = 1f;

		// Keeps the room size range usable while it is being edited.
		public void Validate()
		{
			minRoomSize = Vector2Int.Max(minRoomSize, Vector2Int.one);
			maxRoomSize = Vector2Int.Max(maxRoomSize, minRoomSize);
		}
	}

	const float EndpointRoomStep = 0.2f; // cheapest step (inside a connected room); keeps the A* heuristic admissible

	readonly Settings s;
	readonly LevelLayout layout;
	readonly System.Random rng;

	// A* buffers, allocated once and reused for every hallway.
	readonly float[] cost;
	readonly int[] prev;
	readonly MinHeap open = new MinHeap();

	public static void Plan(LevelLayout layout, Settings settings, System.Random rng)
	{
		var planner = new LayoutPlanner(layout, settings, rng);
		planner.PlaceRooms();
		planner.ConnectRooms();
		planner.CarveHallways();
	}

	LayoutPlanner(LevelLayout layout, Settings settings, System.Random rng)
	{
		this.layout = layout;
		s = settings;
		this.rng = rng;
		int states = layout.width * layout.height * 4;
		cost = new float[states];
		prev = new int[states];
	}

	// ================= ROOMS =================
	void PlaceRooms()
	{
		for (int attempt = 0; attempt < s.maxPlacementAttempts && layout.Rooms.Count < s.roomCount; attempt++)
		{
			int w = rng.Next(s.minRoomSize.x, s.maxRoomSize.x + 1);
			int h = rng.Next(s.minRoomSize.y, s.maxRoomSize.y + 1);

			// Keep a one-cell border around the grid so hallways can run along the edge.
			if (w > layout.width - 2 || h > layout.height - 2)
				continue;

			var rect = new RectInt(rng.Next(1, layout.width - w), rng.Next(1, layout.height - h), w, h);
			if (FitsWithSpacing(rect))
				layout.AddRoom(rect);
		}
	}

	bool FitsWithSpacing(RectInt rect)
	{
		foreach (var r in layout.Rooms)
		{
			var padded = new RectInt(r.rect.x - s.roomSpacing, r.rect.y - s.roomSpacing,
				r.rect.width + s.roomSpacing * 2, r.rect.height + s.roomSpacing * 2);
			if (padded.Overlaps(rect))
				return false;
		}
		return true;
	}

	// ================= CONNECTIONS =================
	// Prim's minimum spanning tree over room centres, then a few extra links between near neighbours.
	void ConnectRooms()
	{
		var rooms = layout.Rooms;
		int n = rooms.Count;
		if (n < 2)
			return;

		var inTree = new bool[n];
		var bestDist = new float[n];
		var bestFrom = new int[n];
		for (int i = 0; i < n; i++) { bestDist[i] = float.MaxValue; bestFrom[i] = -1; }
		bestDist[0] = 0f;

		for (int step = 0; step < n; step++)
		{
			int next = -1;
			for (int i = 0; i < n; i++)
				if (!inTree[i] && (next < 0 || bestDist[i] < bestDist[next]))
					next = i;

			inTree[next] = true;
			if (bestFrom[next] >= 0)
				layout.AddConnection(bestFrom[next], next);

			for (int i = 0; i < n; i++)
			{
				if (inTree[i])
					continue;
				float d = LevelLayout.RoomDistance(rooms[next], rooms[i]);
				if (d < bestDist[i]) { bestDist[i] = d; bestFrom[i] = next; }
			}
		}

		// Extra links: each room may also link to one of its two nearest neighbours.
		var nearest = new List<int>(n);
		for (int i = 0; i < n; i++)
		{
			nearest.Clear();
			for (int j = 0; j < n; j++)
				if (j != i)
					nearest.Add(j);
			nearest.Sort((a, b) => LevelLayout.RoomDistance(rooms[i], rooms[a]).CompareTo(LevelLayout.RoomDistance(rooms[i], rooms[b])));

			for (int k = 0; k < Mathf.Min(2, nearest.Count); k++)
			{
				int j = nearest[k];
				if (layout.HasConnection(i, j) || !rng.Chance(s.extraConnectionChance))
					continue;
				layout.AddConnection(i, j);
			}
		}

		// Carve short links first so longer ones can reuse their hallways.
		layout.SortConnectionsByLength();
	}

	// ================= HALLWAYS =================
	void CarveHallways()
	{
		foreach (var c in layout.Connections)
		{
			var path = FindPath(layout.Rooms[c.x], layout.Rooms[c.y]);
			if (path == null)
				continue; // KeyRooms.UnreachableRooms reports rooms this cuts off

			foreach (var cell in path)
				layout.MarkHallway(cell);

			// A doorway is every step of the path that crosses between a room and a hallway.
			for (int i = 1; i < path.Count; i++)
			{
				var a = path[i - 1];
				var b = path[i];
				if ((layout[a] == LevelLayout.CellType.Room) != (layout[b] == LevelLayout.CellType.Room))
					layout.AddDoorway(a, b);
			}
		}
	}

	// A* over (cell, arrival direction) so turns can be penalised.
	// Rooms other than the two being connected are impassable.
	List<Vector2Int> FindPath(LevelLayout.Room from, LevelLayout.Room to)
	{
		System.Array.Fill(cost, float.MaxValue);
		System.Array.Fill(prev, -1);
		open.Clear();

		Vector2Int start = from.Center;
		Vector2Int goal = to.Center;
		for (int d = 0; d < 4; d++)
		{
			int st = StateIndex(start, d);
			cost[st] = 0f;
			open.Push(Heuristic(start, goal), st);
		}

		int goalState = -1;
		while (open.Count > 0)
		{
			open.Pop(out float f, out int state);
			int cellIndex = state / 4;
			int dir = state % 4;
			var cell = new Vector2Int(cellIndex % layout.width, cellIndex / layout.width);
			float g = cost[state];

			if (f > g + Heuristic(cell, goal) + 0.0001f)
				continue; // stale entry

			if (cell == goal) { goalState = state; break; }

			bool insideEndpoint = IsEndpointRoom(cell, from, to);
			for (int nd = 0; nd < 4; nd++)
			{
				var next = cell + LevelLayout.Compass[nd];
				if (!layout.InBounds(next))
					continue;

				float step = StepCost(next, from, to);
				if (step < 0f)
					continue;
				if (nd != dir && !insideEndpoint)
					step += s.turnCost;

				int ns = StateIndex(next, nd);
				float ng = g + step;
				if (ng < cost[ns])
				{
					cost[ns] = ng;
					prev[ns] = state;
					open.Push(ng + Heuristic(next, goal), ns);
				}
			}
		}

		if (goalState < 0)
			return null;

		var path = new List<Vector2Int>();
		for (int st = goalState; st >= 0; st = prev[st])
		{
			int ci = st / 4;
			var c = new Vector2Int(ci % layout.width, ci / layout.width);
			if (path.Count == 0 || path[path.Count - 1] != c)
				path.Add(c);
		}
		path.Reverse();
		return path;
	}

	// Negative = impassable.
	float StepCost(Vector2Int c, LevelLayout.Room from, LevelLayout.Room to)
	{
		switch (layout[c])
		{
			case LevelLayout.CellType.Room:
				return IsEndpointRoom(c, from, to) ? EndpointRoomStep : -1f;
			case LevelLayout.CellType.Hallway:
				return s.hallwayReuseCost;
			default:
				float stepCost = 1f;
				bool nearRoom = false, nearHall = false;
				foreach (var d in LevelLayout.Compass)
				{
					var n = c + d;
					if (!layout.InBounds(n))
						continue;
					if (layout[n] == LevelLayout.CellType.Room) nearRoom = true;
					else if (layout[n] == LevelLayout.CellType.Hallway) nearHall = true;
				}
				if (nearRoom) stepCost += s.roomAdjacentPenalty;
				if (nearHall) stepCost += s.parallelHallwayPenalty;
				return stepCost;
		}
	}

	bool IsEndpointRoom(Vector2Int c, LevelLayout.Room from, LevelLayout.Room to)
	{
		int id = layout.RoomIdAt(c);
		return id >= 0 && (id == from.id || id == to.id);
	}

	int StateIndex(Vector2Int c, int dir) => (c.y * layout.width + c.x) * 4 + dir;

	static float Heuristic(Vector2Int a, Vector2Int b) =>
		(Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y)) * EndpointRoomStep;

	// Small binary min-heap for A* (Unity's .NET profile has no PriorityQueue).
	sealed class MinHeap
	{
		readonly List<(float priority, int value)> items = new List<(float, int)>();

		public int Count => items.Count;

		public void Clear() => items.Clear();

		public void Push(float priority, int value)
		{
			items.Add((priority, value));
			int i = items.Count - 1;
			while (i > 0)
			{
				int parent = (i - 1) / 2;
				if (items[parent].priority <= items[i].priority)
					break;
				(items[parent], items[i]) = (items[i], items[parent]);
				i = parent;
			}
		}

		public void Pop(out float priority, out int value)
		{
			(priority, value) = items[0];
			int last = items.Count - 1;
			items[0] = items[last];
			items.RemoveAt(last);

			int i = 0;
			while (true)
			{
				int left = i * 2 + 1, right = left + 1, smallest = i;
				if (left < items.Count && items[left].priority < items[smallest].priority) smallest = left;
				if (right < items.Count && items[right].priority < items[smallest].priority) smallest = right;
				if (smallest == i)
					break;
				(items[smallest], items[i]) = (items[i], items[smallest]);
				i = smallest;
			}
		}
	}
}
