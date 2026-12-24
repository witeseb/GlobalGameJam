using System;
using UnityEngine;
using UnityEngine.UIElements;

// Top-down map of the previewed layout for the Inspector (north / +Z is up). Reports the cell under the mouse.
public sealed class LevelMapElement : VisualElement
{
	readonly LevelPreview preview;
	Vector2Int? hovered;

	public event Action<Vector2Int?> CellHovered;

	public LevelMapElement(LevelPreview preview)
	{
		this.preview = preview;
		AddToClassList("level-map");
		generateVisualContent += Draw;
		RegisterCallback<PointerMoveEvent>(e => Hover(CellAt(e.localPosition)));
		RegisterCallback<PointerLeaveEvent>(e => Hover(null));
	}

	public void Redraw() => Hover(null, true);

	void Hover(Vector2Int? cell, bool force = false)
	{
		if (!force && cell == hovered)
			return;
		hovered = cell;
		CellHovered?.Invoke(cell);
		MarkDirtyRepaint();
	}

	// ================= GEOMETRY =================
	float CellPixels => Mathf.Min(contentRect.width / preview.Layout.width, contentRect.height / preview.Layout.height);

	// Pixel position of a point in grid units.
	Vector2 ToPixels(float x, float y)
	{
		float px = CellPixels;
		var layout = preview.Layout;
		return new Vector2(contentRect.center.x + (x - layout.width * 0.5f) * px, contentRect.center.y - (y - layout.height * 0.5f) * px);
	}

	Vector2Int? CellAt(Vector2 pixel)
	{
		float px = CellPixels;
		if (!(px > 0f))
			return null;
		var layout = preview.Layout;
		var cell = new Vector2Int(Mathf.FloorToInt((pixel.x - contentRect.center.x) / px + layout.width * 0.5f),
			Mathf.FloorToInt((contentRect.center.y - pixel.y) / px + layout.height * 0.5f));
		return layout.InBounds(cell) ? cell : (Vector2Int?)null;
	}

	// ================= DRAWING =================
	void Draw(MeshGenerationContext context)
	{
		var layout = preview.Layout;
		float px = CellPixels;
		if (!(px > 0f))
			return;
		var p = context.painter2D;

		FillRect(p, new Rect(0, 0, layout.width, layout.height), LevelPreview.Empty);
		for (int y = 0; y < layout.height; y++)
			for (int x = 0; x < layout.width; x++)
			{
				if (layout[x, y] != LevelLayout.CellType.Hallway)
					continue;
				int from = x; // draw each run of hallway cells as one rectangle
				while (x + 1 < layout.width && layout[x + 1, y] == LevelLayout.CellType.Hallway)
					x++;
				FillRect(p, new Rect(from, y, x - from + 1, 1), LevelPreview.Hallway);
			}
		foreach (var room in layout.Rooms)
			FillRect(p, new Rect(room.rect.x, room.rect.y, room.rect.width, room.rect.height), preview.ColorOf(room));

		DrawGrid(p, layout);

		// Doorways as white bars on the wall line, the exit hole as a green one.
		foreach (var (_, cell, outward) in layout.Doorways())
			DrawEdge(p, cell, outward, LevelPreview.Door, px);
		if (preview.Keys != null)
			DrawEdge(p, preview.Keys.ExitWall.cell, preview.Keys.ExitWall.outward, Color.green, px * 1.6f);

		if (hovered.HasValue)
		{
			p.strokeColor = Color.white;
			p.lineWidth = 2f;
			TraceRect(p, new Rect(hovered.Value.x, hovered.Value.y, 1, 1));
			p.Stroke();
		}

		foreach (var room in layout.Rooms)
		{
			string text = preview.NameOf(room);
			const float glyphWidth = 0.62f; // average, relative to the font size
			float font = Mathf.Clamp(room.rect.width * px * 0.9f / (text.Length * glyphWidth), 7f, 12f);
			Vector2 center = ToPixels(room.rect.center.x, room.rect.center.y);
			context.DrawText(text, center - new Vector2(text.Length * glyphWidth * 0.5f, 0.65f) * font, font, Color.white);
		}
	}

	void DrawGrid(Painter2D p, LevelLayout layout)
	{
		p.strokeColor = LevelPreview.GridLine;
		p.lineWidth = 1f;
		p.BeginPath();
		for (int x = 0; x <= layout.width; x++) { p.MoveTo(ToPixels(x, 0)); p.LineTo(ToPixels(x, layout.height)); }
		for (int y = 0; y <= layout.height; y++) { p.MoveTo(ToPixels(0, y)); p.LineTo(ToPixels(layout.width, y)); }
		p.Stroke();
	}

	void DrawEdge(Painter2D p, Vector2Int cell, Vector2Int side, Color color, float cellPixels)
	{
		Vector2 mid = new Vector2(cell.x + 0.5f + side.x * 0.5f, cell.y + 0.5f + side.y * 0.5f);
		Vector2 along = new Vector2(side.y, side.x) * 0.35f;
		p.strokeColor = color;
		p.lineWidth = Mathf.Max(2f, cellPixels * 0.2f);
		p.BeginPath();
		p.MoveTo(ToPixels(mid.x - along.x, mid.y - along.y));
		p.LineTo(ToPixels(mid.x + along.x, mid.y + along.y));
		p.Stroke();
	}

	void FillRect(Painter2D p, Rect r, Color color)
	{
		p.fillColor = color;
		TraceRect(p, r);
		p.Fill();
	}

	void TraceRect(Painter2D p, Rect r)
	{
		p.BeginPath();
		p.MoveTo(ToPixels(r.xMin, r.yMin));
		p.LineTo(ToPixels(r.xMax, r.yMin));
		p.LineTo(ToPixels(r.xMax, r.yMax));
		p.LineTo(ToPixels(r.xMin, r.yMax));
		p.ClosePath();
	}
}
