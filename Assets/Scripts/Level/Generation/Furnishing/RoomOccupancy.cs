using System.Collections.Generic;
using UnityEngine;

// Floor occupancy of one room on a fine grid. Stops furniture overlapping, keeps doorways and spawn spots
// reserved, and checks that every doorway can still reach the others. Buffers are reused between checks
// because the connectivity test runs once per placement attempt.
public sealed class RoomOccupancy
{
	public readonly Rect area;
	readonly float res;
	readonly int w, h;
	readonly bool[] occupied;
	readonly bool[] reserved;
	readonly bool[] backup;

	// Scratch buffers for the connectivity checks.
	readonly bool[] rows;
	readonly bool[] walkable;
	readonly bool[] seen;
	readonly Queue<int> queue = new Queue<int>();

	public RoomOccupancy(Rect area, float res)
	{
		this.area = area;
		this.res = res;
		// Round up so the last row/column reaches the far walls (room sizes aren't multiples of res).
		w = Mathf.Max(1, Mathf.CeilToInt(area.width / res - 0.001f));
		h = Mathf.Max(1, Mathf.CeilToInt(area.height / res - 0.001f));
		int n = w * h;
		occupied = new bool[n];
		reserved = new bool[n];
		backup = new bool[n];
		rows = new bool[n];
		walkable = new bool[n];
		seen = new bool[n];
	}

	public bool CanPlace(Rect r)
	{
		if (!Range(r, false, out int x0, out int y0, out int x1, out int y1))
			return false;
		for (int y = y0; y <= y1; y++)
			for (int x = x0; x <= x1; x++)
				if (occupied[y * w + x] || reserved[y * w + x])
					return false;
		return true;
	}

	// True if no furniture covers any part of r (reserved cells don't count; r is clamped to the area).
	public bool IsFree(Rect r)
	{
		if (!Range(r, true, out int x0, out int y0, out int x1, out int y1))
			return true;
		for (int y = y0; y <= y1; y++)
			for (int x = x0; x <= x1; x++)
				if (occupied[y * w + x])
					return false;
		return true;
	}

	public void Mark(Rect r) => Fill(occupied, r);
	public void Reserve(Rect r) => Fill(reserved, r);

	// Save the occupied cells before a tentative placement, and roll back if it fails.
	public void Save() => System.Array.Copy(occupied, backup, occupied.Length);
	public void Rollback() => System.Array.Copy(backup, occupied, occupied.Length);

	// True if all points can reach each other through cells at least k cells away from anything placed.
	public bool AllConnected(List<Vector2> points, int k)
	{
		if (points.Count == 0)
			return true;
		ComputeWalkable(k);
		System.Array.Clear(seen, 0, seen.Length);
		Flood(CellOf(points[0]));
		foreach (var p in points)
			if (!seen[CellOf(p)])
				return false;
		return true;
	}

	// Free cells reachable from any of the given points, sampled every `step` cells.
	public List<Vector2> ReachableSpots(List<Vector2> from, int k, int step)
	{
		ComputeWalkable(k);
		System.Array.Clear(seen, 0, seen.Length);
		foreach (var p in from)
			Flood(CellOf(p)); // floods accumulate into `seen`

		var spots = new List<Vector2>();
		for (int y = step / 2; y < h; y += step)
			for (int x = step / 2; x < w; x += step)
				if (seen[y * w + x])
					spots.Add(new Vector2(area.xMin + (x + 0.5f) * res, area.yMin + (y + 0.5f) * res));
		return spots;
	}

	// ================= INTERNALS =================
	bool Range(Rect r, bool clamp, out int x0, out int y0, out int x1, out int y1)
	{
		x0 = Mathf.FloorToInt((r.xMin - area.xMin) / res + 0.001f);
		y0 = Mathf.FloorToInt((r.yMin - area.yMin) / res + 0.001f);
		x1 = Mathf.CeilToInt((r.xMax - area.xMin) / res - 0.001f) - 1;
		y1 = Mathf.CeilToInt((r.yMax - area.yMin) / res - 0.001f) - 1;
		// Placements must stay inside the area (a hair of float error allowed); fills are just clamped.
		if (!clamp && (r.xMin < area.xMin - 0.01f || r.yMin < area.yMin - 0.01f || r.xMax > area.xMax + 0.01f || r.yMax > area.yMax + 0.01f))
			return false;
		x0 = Mathf.Max(x0, 0); y0 = Mathf.Max(y0, 0);
		x1 = Mathf.Min(x1, w - 1); y1 = Mathf.Min(y1, h - 1);
		return x0 <= x1 && y0 <= y1;
	}

	void Fill(bool[] cells, Rect r)
	{
		if (!Range(r, true, out int x0, out int y0, out int x1, out int y1))
			return;
		for (int y = y0; y <= y1; y++)
			for (int x = x0; x <= x1; x++)
				cells[y * w + x] = true;
	}

	// Walkable = no occupied cell within k cells (square distance), done as two 1D passes.
	void ComputeWalkable(int k)
	{
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				bool any = false;
				for (int dx = Mathf.Max(0, x - k); dx <= Mathf.Min(w - 1, x + k) && !any; dx++)
					any = occupied[y * w + dx];
				rows[y * w + x] = any;
			}

		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				bool any = false;
				for (int dy = Mathf.Max(0, y - k); dy <= Mathf.Min(h - 1, y + k) && !any; dy++)
					any = rows[dy * w + x];
				walkable[y * w + x] = !any;
			}
	}

	int CellOf(Vector2 p)
	{
		int x = Mathf.Clamp(Mathf.FloorToInt((p.x - area.xMin) / res), 0, w - 1);
		int y = Mathf.Clamp(Mathf.FloorToInt((p.y - area.yMin) / res), 0, h - 1);
		return y * w + x;
	}

	void Flood(int start)
	{
		if (!walkable[start] || seen[start])
			return;
		queue.Clear();
		queue.Enqueue(start);
		seen[start] = true;
		while (queue.Count > 0)
		{
			int c = queue.Dequeue();
			int cx = c % w, cy = c / w;
			Visit(cx + 1, cy);
			Visit(cx - 1, cy);
			Visit(cx, cy + 1);
			Visit(cx, cy - 1);
		}
	}

	void Visit(int x, int y)
	{
		if (x < 0 || y < 0 || x >= w || y >= h)
			return;
		int n = y * w + x;
		if (seen[n] || !walkable[n])
			return;
		seen[n] = true;
		queue.Enqueue(n);
	}
}
