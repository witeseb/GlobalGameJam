using UnityEngine;

// The numbers that tell a designer how one layout plays. Distances are walking distances, in metres.
public struct LayoutStats
{
	public int rooms;
	public int extraLinks;     // room links beyond the minimum that joins every room; each adds a possible loop
	public int unreachable;
	public float startToCheese;
	public float cheeseToExit;
	public float usedFraction; // share of the grid that is room or hallway

	public float Route => startToCheese + cheeseToExit;

	public static LayoutStats Measure(LevelLayout layout, KeyRooms keys)
	{
		var stats = new LayoutStats
		{
			rooms = layout.Rooms.Count,
			extraLinks = Mathf.Max(0, layout.Connections.Count - (layout.Rooms.Count - 1)),
		};

		int used = 0;
		for (int x = 0; x < layout.width; x++)
			for (int y = 0; y < layout.height; y++)
				if (layout[x, y] != LevelLayout.CellType.Empty)
					used++;
		stats.usedFraction = used / (float)(layout.width * layout.height);

		if (keys != null)
		{
			stats.unreachable = keys.UnreachableRooms;
			var fromCheese = layout.WalkDistances(keys.Cheese.Center);
			stats.startToCheese = Metres(fromCheese, keys.Start, layout.cellSize);
			stats.cheeseToExit = Metres(fromCheese, keys.Exit, layout.cellSize);
		}
		return stats;
	}

	static float Metres(int[,] distances, LevelLayout.Room to, float cellSize) =>
		Mathf.Max(0, distances[to.Center.x, to.Center.y]) * cellSize;
}
