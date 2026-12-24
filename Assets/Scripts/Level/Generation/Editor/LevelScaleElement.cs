using UnityEngine;
using UnityEngine.UIElements;

// Shows what a cell is worth: one cell, the smallest room and the largest room, side by side at the same scale.
public sealed class LevelScaleElement : VisualElement
{
	const float MaxPixels = 90f;
	const float MaxCellPixels = 18f;

	readonly CellGrid cell = new CellGrid("1 cell", LevelPreview.Hallway);
	readonly CellGrid smallest = new CellGrid("Smallest room", LevelPreview.Room);
	readonly CellGrid largest = new CellGrid("Largest room", LevelPreview.Room);

	public LevelScaleElement()
	{
		AddToClassList("level-scale");
		Add(cell);
		Add(smallest);
		Add(largest);
	}

	public void Show(Vector2Int minRoom, Vector2Int maxRoom, float cellSize)
	{
		float px = Mathf.Min(MaxCellPixels, MaxPixels / Mathf.Max(1, maxRoom.x, maxRoom.y));
		cell.Show(Vector2Int.one, px, cellSize);
		smallest.Show(minRoom, px, cellSize);
		largest.Show(maxRoom, px, cellSize);
	}

	sealed class CellGrid : VisualElement
	{
		readonly string title;
		readonly VisualElement canvas = new VisualElement();
		readonly Label label = new Label();
		Vector2Int size = Vector2Int.one;

		public CellGrid(string title, Color color)
		{
			this.title = title;
			AddToClassList("level-scale__item");
			canvas.style.backgroundColor = color;
			canvas.generateVisualContent += DrawLines;
			label.AddToClassList("level-scale__label");
			Add(canvas);
			Add(label);
		}

		public void Show(Vector2Int cells, float cellPixels, float cellSize)
		{
			size = cells;
			canvas.style.width = cells.x * cellPixels;
			canvas.style.height = cells.y * cellPixels;
			canvas.MarkDirtyRepaint();
			string inCells = cells == Vector2Int.one ? "" : $"{cells.x} x {cells.y} cells\n";
			label.text = $"{title}\n{inCells}{cells.x * cellSize:0.##} x {cells.y * cellSize:0.##} m";
		}

		void DrawLines(MeshGenerationContext context)
		{
			var r = canvas.contentRect;
			var p = context.painter2D;
			p.strokeColor = new Color(0f, 0f, 0f, 0.45f);
			p.lineWidth = 1f;
			p.BeginPath();
			for (int x = 0; x <= size.x; x++) { float at = r.width * x / size.x; p.MoveTo(new Vector2(at, 0f)); p.LineTo(new Vector2(at, r.height)); }
			for (int y = 0; y <= size.y; y++) { float at = r.height * y / size.y; p.MoveTo(new Vector2(0f, at)); p.LineTo(new Vector2(r.width, at)); }
			p.Stroke();
		}
	}
}
