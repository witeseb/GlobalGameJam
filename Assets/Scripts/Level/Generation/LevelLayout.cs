using System.Collections.Generic;
using UnityEngine;

// The generated map as plain data: a grid of Empty / Room / Hallway cells, the rooms, which rooms are linked,
// and the doorways where hallways enter rooms. No GameObjects here: every generation step reads this,
// and only LayoutPlanner writes it.
public sealed class LevelLayout
{
	public enum CellType { Empty, Room, Hallway }

	public sealed class Room
	{
		public readonly int id;
		public readonly RectInt rect;

		public Room(int id, RectInt rect)
		{
			this.id = id;
			this.rect = rect;
		}

		public Vector2Int Center => new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);
		public int Area => rect.width * rect.height;
	}

	// Compass order N, E, S, W. Bit i of an open-sides mask = open towards Compass[i].
	public static readonly Vector2Int[] Compass = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

	public readonly int width;
	public readonly int height;
	public readonly float cellSize;
	public readonly Vector3 origin; // world position of the grid's (0,0) corner, at floor height

	readonly CellType[,] cells;
	readonly int[,] roomIds;
	readonly List<Room> rooms = new List<Room>();
	readonly List<Vector2Int> connections = new List<Vector2Int>(); // pairs of room ids
	readonly HashSet<(Vector2Int, Vector2Int)> doorways = new HashSet<(Vector2Int, Vector2Int)>();

	public LevelLayout(int width, int height, float cellSize, Vector3 origin)
	{
		this.width = width;
		this.height = height;
		this.cellSize = cellSize;
		this.origin = origin;
		cells = new CellType[width, height];
		roomIds = new int[width, height];
		for (int x = 0; x < width; x++)
			for (int y = 0; y < height; y++)
				roomIds[x, y] = -1;
	}

	public IReadOnlyList<Room> Rooms => rooms;
	public IReadOnlyList<Vector2Int> Connections => connections;
	public int DoorwayCount => doorways.Count;

	public CellType this[int x, int y] => cells[x, y];
	public CellType this[Vector2Int c] => cells[c.x, c.y];
	public int RoomIdAt(Vector2Int c) => roomIds[c.x, c.y];
	public bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < width && c.y < height;

	// ================= EDITING (LayoutPlanner) =================
	public Room AddRoom(RectInt rect)
	{
		var room = new Room(rooms.Count, rect);
		rooms.Add(room);
		foreach (var c in rect.allPositionsWithin)
		{
			cells[c.x, c.y] = CellType.Room;
			roomIds[c.x, c.y] = room.id;
		}
		return room;
	}

	public void MarkHallway(Vector2Int c)
	{
		if (cells[c.x, c.y] == CellType.Empty)
			cells[c.x, c.y] = CellType.Hallway;
	}

	public void AddConnection(int a, int b) => connections.Add(new Vector2Int(a, b));

	public bool HasConnection(int a, int b)
	{
		foreach (var c in connections)
			if ((c.x == a && c.y == b) || (c.x == b && c.y == a))
				return true;
		return false;
	}

	public void SortConnectionsByLength() =>
		connections.Sort((a, b) => RoomDistance(rooms[a.x], rooms[a.y]).CompareTo(RoomDistance(rooms[b.x], rooms[b.y])));

	public void AddDoorway(Vector2Int a, Vector2Int b) => doorways.Add(EdgeKey(a, b));

	// ================= QUERIES =================
	public bool IsConnected(Vector2Int a, Vector2Int b)
	{
		if (!InBounds(a) || !InBounds(b))
			return false;

		var ta = cells[a.x, a.y];
		var tb = cells[b.x, b.y];
		if (ta == CellType.Empty || tb == CellType.Empty)
			return false;

		if (ta == CellType.Room && tb == CellType.Room)
			return roomIds[a.x, a.y] == roomIds[b.x, b.y];

		if (ta == CellType.Hallway && tb == CellType.Hallway)
			return true;

		return doorways.Contains(EdgeKey(a, b));
	}

	// Bit i set = the cell is connected towards Compass[i].
	public int OpenSides(Vector2Int cell)
	{
		int mask = 0;
		for (int i = 0; i < 4; i++)
			if (IsConnected(cell, cell + Compass[i]))
				mask |= 1 << i;
		return mask;
	}

	// Every doorway as (room id, room cell, direction out of the room).
	public List<(int roomId, Vector2Int cell, Vector2Int outward)> Doorways()
	{
		var list = new List<(int, Vector2Int, Vector2Int)>();
		foreach (var (a, b) in doorways)
		{
			AddDoorway(list, a, b);
			AddDoorway(list, b, a);
		}
		return list;
	}

	void AddDoorway(List<(int, Vector2Int, Vector2Int)> list, Vector2Int roomCell, Vector2Int hallCell)
	{
		if (cells[roomCell.x, roomCell.y] == CellType.Room && cells[hallCell.x, hallCell.y] == CellType.Hallway)
			list.Add((roomIds[roomCell.x, roomCell.y], roomCell, hallCell - roomCell));
	}

	// BFS step distance over connected cells; -1 = unreachable.
	public int[,] WalkDistances(Vector2Int start)
	{
		var dist = new int[width, height];
		for (int x = 0; x < width; x++)
			for (int y = 0; y < height; y++)
				dist[x, y] = -1;

		var queue = new Queue<Vector2Int>();
		dist[start.x, start.y] = 0;
		queue.Enqueue(start);
		while (queue.Count > 0)
		{
			var c = queue.Dequeue();
			foreach (var d in Compass)
			{
				var n = c + d;
				if (!IsConnected(c, n) || dist[n.x, n.y] >= 0)
					continue;
				dist[n.x, n.y] = dist[c.x, c.y] + 1;
				queue.Enqueue(n);
			}
		}
		return dist;
	}

	// ================= WORLD SPACE =================
	public Vector3 CellToWorld(Vector2Int c) => origin + new Vector3((c.x + 0.5f) * cellSize, 0f, (c.y + 0.5f) * cellSize);
	public Vector3 VertexToWorld(Vector2Int v) => origin + new Vector3(v.x * cellSize, 0f, v.y * cellSize);

	// Middle of the cell edge on the given side (the wall line), at floor height.
	public Vector3 EdgeToWorld(Vector2Int cell, Vector2Int side) =>
		CellToWorld(cell) + new Vector3(side.x, 0f, side.y) * (cellSize * 0.5f);

	public Vector3 RoomCenterWorld(Room room, float heightAboveFloor)
	{
		Vector2 c = room.rect.center;
		return origin + new Vector3(c.x * cellSize, heightAboveFloor, c.y * cellSize);
	}

	// World XZ rect of the room's floor (cell edges).
	public Rect RoomFloorRect(Room room) =>
		new Rect(origin.x + room.rect.x * cellSize, origin.z + room.rect.y * cellSize, room.rect.width * cellSize, room.rect.height * cellSize);

	public static float RoomDistance(Room a, Room b) => Vector2Int.Distance(a.Center, b.Center);

	static (Vector2Int, Vector2Int) EdgeKey(Vector2Int a, Vector2Int b) =>
		(a.x < b.x || (a.x == b.x && a.y < b.y)) ? (a, b) : (b, a);
}
