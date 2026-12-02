using System.Collections.Generic;
using UnityEngine;

// Generation step 2: turns the layout into GameObjects.
// - Room cells: floor + roof tiles, and a wall on every edge that isn't connected. A room owns the wall
//   between itself and an unconnected hallway, so the hallway side doesn't add a second one.
// - Hallway cells: one Hall_* piece picked from the cell's open sides (or tiles if the pieces are missing).
// - Columns: one per grid vertex where walls turn or end (corners, junctions, doorway sides). They all
//   come from one pass, so they never overlap.
// - Ceiling lights in rooms and along hallways.
public sealed class LevelGeometryBuilder
{
	[System.Serializable]
	public class Settings
	{
		[Header("Dimensions")]
		public float ceilingHeight = 2.5f;
		[Tooltip("How far the wall mesh sits outside its cell edge (matches Tile_Wall).")]
		public float wallOutset = 0.1f;

		[Header("Room Tiles")]
		public GameObject floorPrefab;
		public GameObject roofPrefab;
		public GameObject wallPrefab;
		public GameObject columnPrefab;

		[Header("Hallway Pieces (fallback: built from tiles)")]
		public GameObject hallStraight;
		public GameObject hallCorner;
		public GameObject hallT;
		public GameObject hallCross;
		public GameObject hallDeadEnd;

		[Header("Lights")]
		public GameObject ceilingLightPrefab;
		[Min(1), Tooltip("Roughly one room light per this many cells along each axis.")]
		public int lightSpacing = 4;
		[Min(1), Tooltip("Minimum distance (cells) between hallway lights.")]
		public int hallwayLightSpacing = 6;

		public bool HasHallPieces => hallStraight && hallCorner && hallT && hallCross && hallDeadEnd;
	}

	// The parents the builder created, so later steps can add to the right room.
	public sealed class Result
	{
		public readonly Dictionary<int, Transform> rooms = new Dictionary<int, Transform>();
		public Transform hallways;
	}

	// Tile_Wall is authored on the SOUTH edge; yaw that puts it on N / E / S / W (Compass order).
	static readonly float[] WallYaw = { 180f, 270f, 0f, 90f };
	static readonly string[] SideNames = { "N", "E", "S", "W" };

	struct VertexWalls
	{
		public int horizontal; // walls running along X (south/north edges)
		public int vertical;   // walls running along Z (west/east edges)
		public int normalX;    // summed outward normals; 0 when walls face opposite ways
		public int normalZ;
	}

	readonly LevelLayout layout;
	readonly Settings s;
	readonly Transform root;
	readonly Result result = new Result();
	readonly Dictionary<Vector2Int, VertexWalls> vertices = new Dictionary<Vector2Int, VertexWalls>();

	public static Result Build(LevelLayout layout, Settings settings, Transform root)
	{
		var builder = new LevelGeometryBuilder(layout, settings, root);
		builder.BuildCells();
		builder.BuildColumns();
		builder.BuildLights();
		return builder.result;
	}

	LevelGeometryBuilder(LevelLayout layout, Settings settings, Transform root)
	{
		this.layout = layout;
		s = settings;
		this.root = root;
		foreach (var room in layout.Rooms)
			result.rooms[room.id] = GenerationUtils.CreateChild(root, $"Room_{room.id}");
		result.hallways = GenerationUtils.CreateChild(root, "Hallways");
	}

	// ================= CELLS =================
	void BuildCells()
	{
		bool pieces = s.HasHallPieces;
		for (int x = 0; x < layout.width; x++)
		{
			for (int y = 0; y < layout.height; y++)
			{
				var type = layout[x, y];
				if (type == LevelLayout.CellType.Empty)
					continue;

				var cell = new Vector2Int(x, y);
				Transform parent = type == LevelLayout.CellType.Room ? result.rooms[layout.RoomIdAt(cell)] : result.hallways;
				Vector3 center = layout.CellToWorld(cell);

				if (type == LevelLayout.CellType.Hallway && pieces)
				{
					BuildHallPiece(cell, center, parent);
					continue;
				}

				GenerationUtils.Spawn(s.floorPrefab, center, Quaternion.identity, parent);
				GenerationUtils.Spawn(s.roofPrefab, center, Quaternion.identity, parent);

				for (int d = 0; d < 4; d++)
				{
					var neighbour = cell + LevelLayout.Compass[d];
					if (layout.IsConnected(cell, neighbour))
						continue;
					// Hallway tiles leave the shared edge to the room's wall.
					if (type == LevelLayout.CellType.Hallway && layout.InBounds(neighbour) && layout[neighbour] == LevelLayout.CellType.Room)
						continue;

					GenerationUtils.Spawn(s.wallPrefab, center, Quaternion.Euler(0f, WallYaw[d], 0f), parent);
					RegisterWall(cell, LevelLayout.Compass[d]);
				}
			}
		}
	}

	// Places a Hall_* piece, then hands its corners to the shared column pass: the piece's own columns
	// are removed, and so is any wall facing a room (the room already has a wall on that edge).
	void BuildHallPiece(Vector2Int cell, Vector3 center, Transform parent)
	{
		int mask = layout.OpenSides(cell);
		if (!PickHallPiece(mask, out var prefab, out float yaw))
			return;

		var piece = GenerationUtils.Spawn(prefab, center, Quaternion.Euler(0f, yaw, 0f), parent);
		if (piece == null)
			return;

		for (int i = piece.transform.childCount - 1; i >= 0; i--)
		{
			var child = piece.transform.GetChild(i);
			if (child.name.StartsWith("Column"))
				Object.DestroyImmediate(child.gameObject);
		}

		int rotationSteps = Mathf.RoundToInt(yaw / 90f) & 3;
		for (int d = 0; d < 4; d++)
		{
			if ((mask & (1 << d)) != 0)
				continue; // open side, no wall

			var neighbour = cell + LevelLayout.Compass[d];
			if (layout.InBounds(neighbour) && layout[neighbour] == LevelLayout.CellType.Room)
			{
				// The piece was rotated, so world side d is the piece's local side (d - rotation).
				var wall = piece.transform.Find("Wall_" + SideNames[(d - rotationSteps + 4) & 3]);
				if (wall != null)
					Object.DestroyImmediate(wall.gameObject);
				continue;
			}

			RegisterWall(cell, LevelLayout.Compass[d]);
		}
	}

	// Each piece is authored with fixed openings (bit 0 = N, 1 = E, 2 = S, 3 = W).
	// Rotating the piece by +90 degrees shifts every opening one step clockwise.
	bool PickHallPiece(int mask, out GameObject prefab, out float yaw)
	{
		var pieces = new (GameObject prefab, int openings)[]
		{
			(s.hallDeadEnd, 0b0001),  // N
			(s.hallStraight, 0b0101), // N, S
			(s.hallCorner, 0b0011),   // N, E
			(s.hallT, 0b1011),        // N, E, W
			(s.hallCross, 0b1111),
		};

		foreach (var p in pieces)
		{
			for (int k = 0; k < 4; k++)
			{
				int rotated = ((p.openings << k) | (p.openings >> (4 - k))) & 0b1111;
				if (rotated == mask)
				{
					prefab = p.prefab;
					yaw = k * 90f;
					return true;
				}
			}
		}

		prefab = null;
		yaw = 0f;
		return false;
	}

	// ================= COLUMNS =================
	void RegisterWall(Vector2Int cell, Vector2Int dir)
	{
		// Cell (x,y) spans vertices (x..x+1, y..y+1).
		Vector2Int a, b;
		if (dir == Vector2Int.down) { a = new Vector2Int(cell.x, cell.y); b = new Vector2Int(cell.x + 1, cell.y); }
		else if (dir == Vector2Int.up) { a = new Vector2Int(cell.x, cell.y + 1); b = new Vector2Int(cell.x + 1, cell.y + 1); }
		else if (dir == Vector2Int.left) { a = new Vector2Int(cell.x, cell.y); b = new Vector2Int(cell.x, cell.y + 1); }
		else { a = new Vector2Int(cell.x + 1, cell.y); b = new Vector2Int(cell.x + 1, cell.y + 1); }

		AddToVertex(a, dir);
		AddToVertex(b, dir);
	}

	void AddToVertex(Vector2Int vertex, Vector2Int dir)
	{
		vertices.TryGetValue(vertex, out var v);
		if (dir.y != 0) { v.horizontal++; v.normalZ += dir.y; }
		else { v.vertical++; v.normalX += dir.x; }
		vertices[vertex] = v;
	}

	void BuildColumns()
	{
		var parent = GenerationUtils.CreateChild(root, "Columns");
		foreach (var kv in vertices)
		{
			var v = kv.Value;
			bool straightRun = (v.horizontal == 2 && v.vertical == 0 && v.normalZ != 0)
				|| (v.vertical == 2 && v.horizontal == 0 && v.normalX != 0);
			if (straightRun)
				continue;

			Vector3 pos = layout.VertexToWorld(kv.Key)
				+ new Vector3(System.Math.Sign(v.normalX) * s.wallOutset, 0f, System.Math.Sign(v.normalZ) * s.wallOutset);
			GenerationUtils.Spawn(s.columnPrefab, pos, Quaternion.identity, parent);
		}
	}

	// ================= LIGHTS =================
	void BuildLights()
	{
		if (s.ceilingLightPrefab == null)
			return;

		foreach (var room in layout.Rooms)
		{
			int nx = Mathf.Max(1, Mathf.RoundToInt(room.rect.width / (float)s.lightSpacing));
			int nz = Mathf.Max(1, Mathf.RoundToInt(room.rect.height / (float)s.lightSpacing));
			for (int i = 0; i < nx; i++)
			{
				for (int j = 0; j < nz; j++)
				{
					float gx = room.rect.x + room.rect.width * (i + 0.5f) / nx;
					float gz = room.rect.y + room.rect.height * (j + 0.5f) / nz;
					Vector3 pos = layout.origin + new Vector3(gx * layout.cellSize, s.ceilingHeight, gz * layout.cellSize);
					GenerationUtils.Spawn(s.ceilingLightPrefab, pos, Quaternion.identity, result.rooms[room.id]);
				}
			}
		}

		var placed = new List<Vector2Int>();
		for (int x = 0; x < layout.width; x++)
		{
			for (int y = 0; y < layout.height; y++)
			{
				if (layout[x, y] != LevelLayout.CellType.Hallway)
					continue;

				var c = new Vector2Int(x, y);
				bool tooClose = false;
				foreach (var p in placed)
				{
					if (Mathf.Max(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) < s.hallwayLightSpacing)
					{
						tooClose = true;
						break;
					}
				}
				if (tooClose)
					continue;

				placed.Add(c);
				GenerationUtils.Spawn(s.ceilingLightPrefab, layout.CellToWorld(c) + Vector3.up * s.ceilingHeight, Quaternion.identity, result.hallways);
			}
		}
	}
}
