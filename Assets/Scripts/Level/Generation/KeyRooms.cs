using System.Collections.Generic;
using UnityEngine;

// The rooms that matter for gameplay, picked by walking distance through the layout:
// start (random), exit (farthest from the start), big cheese (farthest from both).
// The exit is a hole in one of the exit room's walls (ExitWall).
public sealed class KeyRooms
{
	// A wall segment: the room cell it belongs to and the side the wall is on.
	public struct WallSpot
	{
		public Vector2Int cell;
		public Vector2Int outward; // from the room towards the wall
		public Vector3 Inward => new Vector3(-outward.x, 0f, -outward.y);
	}

	public LevelLayout.Room Start { get; private set; }
	public LevelLayout.Room Exit { get; private set; }
	public LevelLayout.Room Cheese { get; private set; }
	public WallSpot ExitWall { get; private set; }
	public int UnreachableRooms { get; private set; }

	// Walking distance (in cells) from the start room's centre; -1 = unreachable.
	public int[,] DistFromStart { get; private set; }

	public bool IsKey(LevelLayout.Room room) => room == Start || room == Exit || room == Cheese;
	public bool IsReachable(LevelLayout.Room room) => DistFromStart[room.Center.x, room.Center.y] >= 0;
	public int DistanceFromStart(LevelLayout.Room room) => DistFromStart[room.Center.x, room.Center.y];

	// Returns null when the layout has no rooms.
	public static KeyRooms Choose(LevelLayout layout, System.Random rng)
	{
		var rooms = layout.Rooms;
		if (rooms.Count == 0)
			return null;

		var keys = new KeyRooms();
		keys.Start = rooms[rng.Next(rooms.Count)];
		var fromStart = layout.WalkDistances(keys.Start.Center);
		keys.DistFromStart = fromStart;

		// Exit goes in the reachable room farthest (by walking distance) from the start.
		keys.Exit = keys.Start;
		int best = -1;
		foreach (var r in rooms)
		{
			int d = fromStart[r.Center.x, r.Center.y];
			if (d < 0) { keys.UnreachableRooms++; continue; }
			if (d > best) { best = d; keys.Exit = r; }
		}

		// Big cheese goes in the room farthest from both start and exit.
		var fromExit = layout.WalkDistances(keys.Exit.Center);
		keys.Cheese = keys.Exit;
		best = -1;
		foreach (var r in rooms)
		{
			if (r == keys.Start || r == keys.Exit || fromStart[r.Center.x, r.Center.y] < 0)
				continue;
			int d = Mathf.Min(fromStart[r.Center.x, r.Center.y], fromExit[r.Center.x, r.Center.y]);
			if (d > best) { best = d; keys.Cheese = r; }
		}

		keys.ExitWall = PickExitWall(layout, keys.Exit);
		return keys;
	}

	// The wall segment of the room farthest from its doorways, so the player has to cross the room to
	// escape. Doorways themselves are never picked. Deterministic: uses no random numbers.
	static WallSpot PickExitWall(LevelLayout layout, LevelLayout.Room room)
	{
		var doors = new List<Vector2>();
		foreach (var (roomId, cell, outward) in layout.Doorways())
			if (roomId == room.id)
				doors.Add(EdgeMidpoint(cell, outward));

		var best = new WallSpot { cell = room.Center, outward = Vector2Int.down };
		float bestScore = -1f;
		foreach (var c in room.rect.allPositionsWithin)
		{
			foreach (var side in LevelLayout.Compass)
			{
				var n = c + side;
				if (layout.InBounds(n) && layout.RoomIdAt(n) == room.id)
					continue; // inside the room, not a wall
				if (layout.IsConnected(c, n))
					continue; // doorway

				Vector2 mid = EdgeMidpoint(c, side);
				float score = float.MaxValue;
				foreach (var door in doors)
					score = Mathf.Min(score, Vector2.Distance(mid, door));
				if (score > bestScore)
				{
					bestScore = score;
					best = new WallSpot { cell = c, outward = side };
				}
			}
		}
		return best;
	}

	// In cell units.
	static Vector2 EdgeMidpoint(Vector2Int cell, Vector2Int side) =>
		new Vector2(cell.x + 0.5f + side.x * 0.5f, cell.y + 0.5f + side.y * 0.5f);
}
