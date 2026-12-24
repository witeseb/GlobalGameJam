using UnityEditor;
using UnityEngine;

// Draws the previewed layout at real size in the Scene view while the LevelGenerator is selected, with
// handles on the east and north edges that resize the grid in whole cells.
public static class LevelSceneOverlay
{
	const float FloorOffset = 0.03f; // above the floor tiles

	static GUIStyle labelStyle;
	static readonly Vector3[] corners = new Vector3[4];

	public static void Draw(LevelPreview preview)
	{
		var layout = preview.Layout;
		if (Event.current.type == EventType.Repaint)
		{
			DrawCells(preview, layout);
			DrawLabels(preview, layout);
		}
		if (!Application.isPlaying)
			ResizeHandles(preview, layout);
	}

	// Looks straight down at the whole grid.
	public static void Frame(LevelPreview preview)
	{
		var view = SceneView.lastActiveSceneView;
		if (view == null)
			return;
		var layout = preview.Layout;
		var size = new Vector3(layout.width, 0f, layout.height) * layout.cellSize;
		view.LookAt(layout.origin + size * 0.5f, Quaternion.Euler(90f, 0f, 0f), Mathf.Max(size.x, size.z) * 0.6f, true);
	}

	// ================= DRAWING =================
	static void DrawCells(LevelPreview preview, LevelLayout layout)
	{
		FillRect(layout, new Rect(0, 0, layout.width, layout.height), WithAlpha(LevelPreview.Empty, 0.6f), Color.white);
		for (int x = 0; x < layout.width; x++)
			for (int y = 0; y < layout.height; y++)
				if (layout[x, y] == LevelLayout.CellType.Hallway)
					FillRect(layout, new Rect(x, y, 1, 1), WithAlpha(LevelPreview.Hallway, 0.7f), Color.clear);
		foreach (var room in layout.Rooms)
			FillRect(layout, new Rect(room.rect.x, room.rect.y, room.rect.width, room.rect.height), WithAlpha(preview.ColorOf(room), 0.7f), preview.ColorOf(room));

		Handles.color = WithAlpha(Color.white, 0.18f);
		for (int x = 1; x < layout.width; x++)
			Handles.DrawLine(Point(layout, x, 0), Point(layout, x, layout.height));
		for (int y = 1; y < layout.height; y++)
			Handles.DrawLine(Point(layout, 0, y), Point(layout, layout.width, y));

		foreach (var (_, cell, outward) in layout.Doorways())
			DrawEdge(layout, cell, outward, LevelPreview.Door);
		if (preview.Keys != null)
			DrawEdge(layout, preview.Keys.ExitWall.cell, preview.Keys.ExitWall.outward, Color.green);

		// Which rooms the planner linked.
		Handles.color = WithAlpha(Color.magenta, 0.7f);
		foreach (var link in layout.Connections)
		{
			Vector2 a = layout.Rooms[link.x].rect.center, b = layout.Rooms[link.y].rect.center;
			Handles.DrawDottedLine(Point(layout, a.x, a.y), Point(layout, b.x, b.y), 4f);
		}

		// One cell, to give the scale.
		FillRect(layout, new Rect(0, 0, 1, 1), WithAlpha(Color.white, 0.35f), Color.white);
	}

	static void DrawLabels(LevelPreview preview, LevelLayout layout)
	{
		labelStyle ??= new GUIStyle(EditorStyles.whiteBoldLabel) { alignment = TextAnchor.MiddleCenter };
		foreach (var room in layout.Rooms)
			Handles.Label(Point(layout, room.rect.center.x, room.rect.center.y),
				$"{preview.NameOf(room)}\n{room.rect.width} x {room.rect.height}", labelStyle);
		Handles.Label(Point(layout, 0.5f, -0.6f), $"1 cell = {layout.cellSize:0.##} m", labelStyle);
	}

	static void DrawEdge(LevelLayout layout, Vector2Int cell, Vector2Int side, Color color)
	{
		Vector3 mid = layout.EdgeToWorld(cell, side) + Vector3.up * FloorOffset;
		Vector3 along = new Vector3(side.y, 0f, side.x) * (layout.cellSize * 0.35f);
		Handles.color = color;
		Handles.DrawLine(mid - along, mid + along, 5f);
	}

	static void FillRect(LevelLayout layout, Rect r, Color face, Color outline)
	{
		corners[0] = Point(layout, r.xMin, r.yMin);
		corners[1] = Point(layout, r.xMin, r.yMax);
		corners[2] = Point(layout, r.xMax, r.yMax);
		corners[3] = Point(layout, r.xMax, r.yMin);
		Handles.color = Color.white; // the colours below are multiplied by this
		Handles.DrawSolidRectangleWithOutline(corners, face, outline);
	}

	// ================= RESIZING =================
	static void ResizeHandles(LevelPreview preview, LevelLayout layout)
	{
		int width = ResizeHandle(layout, Point(layout, layout.width, layout.height * 0.5f), Vector3.right, layout.width);
		int height = ResizeHandle(layout, Point(layout, layout.width * 0.5f, layout.height), Vector3.forward, layout.height);
		if (width != layout.width || height != layout.height)
			preview.SetGridSize(width, height);
	}

	static int ResizeHandle(LevelLayout layout, Vector3 position, Vector3 direction, int cells)
	{
		labelStyle ??= new GUIStyle(EditorStyles.whiteBoldLabel) { alignment = TextAnchor.MiddleCenter };
		Handles.color = Color.white;
		float size = HandleUtility.GetHandleSize(position);
		Handles.Label(position + direction * (size * 0.6f), $"{cells} cells\n{cells * layout.cellSize:0.#} m", labelStyle);

		EditorGUI.BeginChangeCheck();
		Vector3 moved = Handles.Slider(position, direction, size * 0.12f, Handles.CubeHandleCap, 0f);
		if (!EditorGUI.EndChangeCheck())
			return cells;
		return Mathf.RoundToInt(Vector3.Dot(moved - layout.origin, direction) / layout.cellSize);
	}

	static Vector3 Point(LevelLayout layout, float x, float y) =>
		layout.origin + new Vector3(x * layout.cellSize, FloorOffset, y * layout.cellSize);

	static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);
}
