using System.Collections.Generic;
using UnityEngine;

// Furnishes one generated room at a time, following the layout patterns of the hand-built Level scene:
// - Every furniture model faces +Z at yaw 0. Wall pieces (fridge, cabinets) stand with their back to a
//   wall facing into the room, and often sit in a corner. A strip of floor in front of each stays free, so
//   no piece faces into another; each item can have a per-room limit (e.g. at most 2 fridges).
// - TableB (corner counter) sits in a corner: yaw 0 fills the (+X,+Z) corner, each +90 moves it clockwise.
// - TableA sits in the middle of medium/large rooms with chairs on both long sides facing it.
// - Cupboard is a kitchen island in large rooms.
// - Tables and the island are then dressed with ingredients (IngredientDecorator).
// Doorways and spawn points are kept clear, and a placement is undone if it would cut any doorway or
// spawn point off from the others (RoomOccupancy).
// It knows nothing about the level grid: LevelGenerator describes each room in a Request.
public class RoomFurnisher : MonoBehaviour
{
	[System.Serializable]
	public class WallItem
	{
		public GameObject prefab;
		[Min(0f)] public float weight = 1f;
		[Range(0f, 1f), Tooltip("Chance to push it into a corner instead of a random spot along the wall.")]
		public float cornerChance = 0.5f;
		[Min(0), Tooltip("Most of this item in one room. 0 = no limit.")]
		public int maxPerRoom = 0;
	}

	public struct Door
	{
		public Vector2 point;  // world XZ, middle of the doorway on the wall line
		public Vector2 inward; // unit normal pointing into the room
	}

	public class Request
	{
		public Rect floor;   // world XZ rect of the room floor (cell edges)
		public float floorY;
		public float doorWidth;
		public List<Door> doors = new List<Door>();
		public List<Vector2> keepClear = new List<Vector2>(); // spawn points (world XZ)
		public Transform parent;
		public System.Random rng;            // furniture placement
		public System.Random decorationRng;  // ingredients; separate so tuning them doesn't move furniture
	}

	[Header("Wall furniture (back against the wall)")]
	[SerializeField] private List<WallItem> wallItems = new List<WallItem>();
	[Tooltip("Wall pieces attempted per room-perimeter cell.")]
	[SerializeField, Min(0f)] private float wallItemsPerPerimeterCell = 0.35f;
	[Tooltip("Depth kept free in front of each wall piece, so its front (fridge door, cabinet doors) never faces into other furniture.")]
	[SerializeField, Min(0f)] private float wallItemFrontClearance = 0.9f;

	[Header("Corner counter")]
	[SerializeField] private GameObject cornerCounter;
	[SerializeField, Range(0f, 1f)] private float cornerCounterChance = 0.5f;

	[Header("Dining table set")]
	[SerializeField] private GameObject tablePrefab;
	[SerializeField] private GameObject chairPrefab;
	[Tooltip("Chair distance from the table's long centre line.")]
	[SerializeField] private float chairSideOffset = 1.62f;
	[SerializeField] private float chairSpacing = 1.75f;
	[SerializeField, Min(0)] private int chairsPerSide = 3;
	[SerializeField] private float headChairOffset = 3.22f;
	[SerializeField, Range(0f, 1f)] private float headChairChance = 0.3f;
	[Tooltip("Smallest room side (in cells) that gets a table set.")]
	[SerializeField, Min(1)] private int minCellsForTable = 3;

	[Header("Kitchen island")]
	[SerializeField] private GameObject islandPrefab;
	[Tooltip("Smallest room side (in cells) that can get an island instead of a table.")]
	[SerializeField, Min(1)] private int minCellsForIsland = 4;
	[SerializeField, Range(0f, 1f)] private float islandChance = 0.4f;

	[Header("Ingredients")]
	[SerializeField] private IngredientDecorator.Settings ingredientSettings = new IngredientDecorator.Settings();

	[Header("Spacing")]
	[Tooltip("Gap kept from the wall line (clears the corner and doorway columns).")]
	[SerializeField] private float wallInset = 0.16f;
	[Tooltip("Depth kept free inside each doorway.")]
	[SerializeField] private float doorClearDepth = 1.5f;
	[Tooltip("Radius kept free around spawn points.")]
	[SerializeField] private float spawnClearRadius = 1f;
	[Tooltip("Half-width a cat needs to walk between doorways.")]
	[SerializeField] private float walkClearance = 0.4f;
	[SerializeField] private float gridResolution = 0.25f;
	[Tooltip("Spacing of the free floor spots returned for pickups.")]
	[SerializeField] private float freeSpotSpacing = 1f;

	struct Piece
	{
		public GameObject prefab;
		public float yaw;
		public Vector3 pivot;
		public IngredientDecorator.Surface? surface; // set for pieces that get ingredients
	}

	readonly PrefabFootprints footprints = new PrefabFootprints();
	readonly List<Rect> pieceRects = new List<Rect>();
	readonly List<IngredientDecorator.Host> decorHosts = new List<IngredientDecorator.Host>();
	IngredientDecorator decorator;

	// Per-room state while furnishing.
	Request req;
	RoomOccupancy occ;
	readonly List<Vector2> mustConnect = new List<Vector2>();
	readonly List<int> wallItemCounts = new List<int>(); // per wallItems index, this room
	int clearanceCells;

	// Places furniture in one room. Returns free floor spots (world) that are reachable from the doorways.
	public List<Vector3> Furnish(Request request)
	{
		req = request;
		decorator = new IngredientDecorator(ingredientSettings, footprints);
		var area = new Rect(req.floor.xMin + wallInset, req.floor.yMin + wallInset,
			req.floor.width - wallInset * 2f, req.floor.height - wallInset * 2f);
		occ = new RoomOccupancy(area, gridResolution);
		clearanceCells = Mathf.CeilToInt(walkClearance / gridResolution);
		decorHosts.Clear();

		ReserveDoorsAndSpawns();

		int cellsX = Mathf.RoundToInt(req.floor.width / req.doorWidth);
		int cellsZ = Mathf.RoundToInt(req.floor.height / req.doorWidth);

		PlaceCenterpiece(Mathf.Min(cellsX, cellsZ), req.floor.width >= req.floor.height);

		if (cornerCounter != null && req.rng.Chance(cornerCounterChance))
			PlaceCornerCounter();

		wallItemCounts.Clear();
		foreach (var _ in wallItems)
			wallItemCounts.Add(0);
		int target = Mathf.RoundToInt((cellsX + cellsZ) * 2 * wallItemsPerPerimeterCell);
		int placed = 0;
		for (int attempt = 0; attempt < target * 6 && placed < target; attempt++)
		{
			int index = PickWallItem();
			if (index < 0)
				break; // every item is at its room limit
			if (TryPlaceWallItem(wallItems[index]))
			{
				wallItemCounts[index]++;
				placed++;
			}
		}

		// Ingredients go on last, once all of this room's furniture is in.
		decorator.Decorate(decorHosts, req.decorationRng ?? req.rng, req.parent);

		var spots = new List<Vector3>();
		foreach (var p in occ.ReachableSpots(mustConnect, 1, Mathf.Max(1, Mathf.RoundToInt(freeSpotSpacing / gridResolution))))
			spots.Add(new Vector3(p.x, req.floorY, p.y));
		return spots;
	}

	public void ClearCache() => footprints.Clear();

	// Doorways get a free strip inside them, spawn points a free square; all of them must stay connected.
	void ReserveDoorsAndSpawns()
	{
		mustConnect.Clear();
		foreach (var door in req.doors)
		{
			Vector2 along = new Vector2(door.inward.y, -door.inward.x);
			Vector2 center = door.point + door.inward * (doorClearDepth * 0.5f);
			Vector2 size = new Vector2(Mathf.Abs(along.x) * req.doorWidth + Mathf.Abs(door.inward.x) * doorClearDepth,
				Mathf.Abs(along.y) * req.doorWidth + Mathf.Abs(door.inward.y) * doorClearDepth);
			occ.Reserve(new Rect(center - size * 0.5f, size));
			mustConnect.Add(door.point + door.inward * (wallInset + gridResolution));
		}
		foreach (var p in req.keepClear)
		{
			occ.Reserve(new Rect(p - Vector2.one * spawnClearRadius, Vector2.one * spawnClearRadius * 2f));
			mustConnect.Add(p);
		}
	}

	// ================= CENTERPIECE =================
	void PlaceCenterpiece(int minCells, bool longAlongX)
	{
		bool canTable = tablePrefab != null && minCells >= minCellsForTable;
		bool canIsland = islandPrefab != null && minCells >= minCellsForIsland;
		if (!canTable && !canIsland)
			return;

		bool island = canIsland && (!canTable || req.rng.Chance(islandChance));
		float baseYaw = longAlongX ? 0f : 90f;
		Vector2 roomCenter = req.floor.center;

		for (int attempt = 0; attempt < 10; attempt++)
		{
			float yaw = baseYaw + (req.rng.Next(2) == 0 ? 0f : 180f);
			Vector2 jitter = attempt == 0 ? Vector2.zero
				: new Vector2(req.rng.Range(-1.5f, 1.5f), req.rng.Range(-1.5f, 1.5f));
			Vector2 center = Snap(roomCenter + jitter);

			var pieces = island ? IslandPieces(center, yaw) : TablePieces(center, yaw);
			if (TryPlace(pieces))
				return;
		}
	}

	List<Piece> TablePieces(Vector2 center, float yaw)
	{
		var table = PieceAtBoundsCenter(tablePrefab, yaw, center);
		table.surface = IngredientDecorator.Surface.Table;
		var pieces = new List<Piece> { table };
		if (chairPrefab == null)
			return pieces;

		var rot = Quaternion.Euler(0f, yaw, 0f);
		float first = -(chairsPerSide - 1) * 0.5f * chairSpacing;
		for (int i = 0; i < chairsPerSide; i++)
		{
			float x = first + i * chairSpacing;
			pieces.Add(ChairPiece(center, rot, new Vector3(x, 0f, chairSideOffset), yaw + 180f)); // faces -Z
			pieces.Add(ChairPiece(center, rot, new Vector3(x, 0f, -chairSideOffset), yaw));      // faces +Z
		}

		if (req.rng.Chance(headChairChance))
		{
			bool west = req.rng.Next(2) == 0;
			pieces.Add(ChairPiece(center, rot, new Vector3(west ? -headChairOffset : headChairOffset, 0f, 0f), yaw + (west ? 90f : 270f)));
		}
		return pieces;
	}

	Piece ChairPiece(Vector2 tableCenter, Quaternion tableRot, Vector3 localOffset, float yaw)
	{
		Vector3 o = tableRot * localOffset;
		return new Piece { prefab = chairPrefab, yaw = Mathf.Repeat(yaw, 360f), pivot = new Vector3(tableCenter.x + o.x, req.floorY, tableCenter.y + o.z) };
	}

	List<Piece> IslandPieces(Vector2 center, float yaw)
	{
		var island = PieceAtBoundsCenter(islandPrefab, yaw, center);
		island.surface = IngredientDecorator.Surface.Island;
		return new List<Piece> { island };
	}

	// ================= CORNER COUNTER =================
	void PlaceCornerCounter()
	{
		// Corners in random order; yaw that fills each corner (measured from the Level scene).
		var corners = new List<(int sx, int sz, float yaw)> { (1, 1, 0f), (1, -1, 90f), (-1, -1, 180f), (-1, 1, 270f) };
		req.rng.Shuffle(corners);
		foreach (var c in corners)
		{
			var fp = footprints.Get(cornerCounter, c.yaw);
			var area = occ.area;
			float cx = c.sx > 0 ? area.xMax - fp.size.x * 0.5f : area.xMin + fp.size.x * 0.5f;
			float cz = c.sz > 0 ? area.yMax - fp.size.z * 0.5f : area.yMin + fp.size.z * 0.5f;
			var counter = PieceAtBoundsCenter(cornerCounter, c.yaw, new Vector2(cx, cz));
			counter.surface = IngredientDecorator.Surface.CornerCounter;
			if (TryPlace(new List<Piece> { counter }))
				return;
		}
	}

	// ================= WALL ITEMS =================
	bool TryPlaceWallItem(WallItem item)
	{
		var area = occ.area;
		// Pick a wall weighted by its length. Inward normals: S(+Z), N(-Z), W(+X), E(-X).
		float total = (area.width + area.height) * 2f;
		float r = (float)req.rng.NextDouble() * total;
		Vector2 inward;
		if ((r -= area.width) < 0f) inward = Vector2.up;
		else if ((r -= area.width) < 0f) inward = Vector2.down;
		else if ((r -= area.height) < 0f) inward = Vector2.right;
		else inward = Vector2.left;

		float yaw = YawFacing(inward);
		var fp = footprints.Get(item.prefab, yaw);
		bool wallAlongX = inward.x == 0f;
		float along = wallAlongX ? fp.size.x : fp.size.z;
		float depth = wallAlongX ? fp.size.z : fp.size.x;
		float wallMin = wallAlongX ? area.xMin : area.yMin;
		float wallMax = wallAlongX ? area.xMax : area.yMax;
		if (along > wallMax - wallMin)
			return false;

		float start;
		if (req.rng.Chance(item.cornerChance))
			start = req.rng.Next(2) == 0 ? wallMin : wallMax - along;
		else
			start = wallMin + Mathf.Floor(req.rng.Range(0f, wallMax - wallMin - along) / gridResolution) * gridResolution;

		Vector2 center;
		float alongCenter = start + along * 0.5f;
		if (wallAlongX)
			center = new Vector2(alongCenter, inward.y > 0f ? area.yMin + depth * 0.5f : area.yMax - depth * 0.5f);
		else
			center = new Vector2(inward.x > 0f ? area.xMin + depth * 0.5f : area.xMax - depth * 0.5f, alongCenter);

		// Its front must face open floor, and that floor stays open for the pieces placed after it.
		Vector2 frontSize = wallAlongX ? new Vector2(along, wallItemFrontClearance) : new Vector2(wallItemFrontClearance, along);
		Vector2 frontCenter = center + inward * ((depth + wallItemFrontClearance) * 0.5f);
		var front = new Rect(frontCenter - frontSize * 0.5f, frontSize);
		if (!occ.IsFree(front))
			return false;

		if (!TryPlace(new List<Piece> { PieceAtBoundsCenter(item.prefab, yaw, center) }))
			return false;
		occ.Reserve(front);
		return true;
	}

	// Weighted pick among the items still under their per-room limit; -1 if none is left.
	int PickWallItem()
	{
		float total = 0f;
		for (int i = 0; i < wallItems.Count; i++)
			if (CanUseWallItem(i)) total += wallItems[i].weight;
		if (total <= 0f)
			return -1;

		float r = (float)req.rng.NextDouble() * total;
		int last = -1;
		for (int i = 0; i < wallItems.Count; i++)
		{
			if (!CanUseWallItem(i)) continue;
			last = i;
			if ((r -= wallItems[i].weight) <= 0f) return i;
		}
		return last; // float rounding
	}

	bool CanUseWallItem(int i)
	{
		var w = wallItems[i];
		return w.prefab != null && w.weight > 0f && (w.maxPerRoom <= 0 || wallItemCounts[i] < w.maxPerRoom);
	}

	// Furniture faces +Z at yaw 0; this yaw makes it face the given direction (back to the opposite wall).
	static float YawFacing(Vector2 dir)
	{
		if (dir.y > 0.5f) return 0f;
		if (dir.x > 0.5f) return 90f;
		if (dir.y < -0.5f) return 180f;
		return 270f;
	}

	// ================= PLACEMENT =================
	// All pieces go in together or not at all: they must fit, and every doorway / spawn spot must stay reachable.
	bool TryPlace(List<Piece> pieces)
	{
		pieceRects.Clear();
		foreach (var p in pieces)
		{
			if (p.prefab == null)
				continue;
			var fp = footprints.Get(p.prefab, p.yaw);
			Vector3 c = p.pivot + fp.offset;
			var rect = new Rect(c.x - fp.size.x * 0.5f, c.z - fp.size.z * 0.5f, fp.size.x, fp.size.z);
			if (fp.size.y > 0.05f && !occ.CanPlace(rect))
				return false;
			pieceRects.Add(rect);
		}

		occ.Save();
		foreach (var rect in pieceRects)
			occ.Mark(rect);

		if (!occ.AllConnected(mustConnect, clearanceCells))
		{
			occ.Rollback();
			return false;
		}

		foreach (var p in pieces)
		{
			if (p.prefab == null)
				continue;
			var go = PrefabFootprints.Spawn(p.prefab, p.pivot, p.yaw, req.parent);
			if (p.surface.HasValue)
				decorHosts.Add(new IngredientDecorator.Host { gameObject = go, surface = p.surface.Value, yaw = p.yaw });
		}
		return true;
	}

	Piece PieceAtBoundsCenter(GameObject prefab, float yaw, Vector2 boundsCenter)
	{
		var fp = footprints.Get(prefab, yaw);
		return new Piece
		{
			prefab = prefab,
			yaw = yaw,
			pivot = new Vector3(boundsCenter.x - fp.offset.x, req.floorY, boundsCenter.y - fp.offset.z),
		};
	}

	Vector2 Snap(Vector2 p) =>
		new Vector2(Mathf.Round(p.x / gridResolution) * gridResolution, Mathf.Round(p.y / gridResolution) * gridResolution);
}
