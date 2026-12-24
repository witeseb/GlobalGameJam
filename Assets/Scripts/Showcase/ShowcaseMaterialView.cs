using System.Collections.Generic;
using UnityEngine;

// Swaps every opaque mesh's materials for a test view, and back:
//   Clay       plain white lit material (judge shape, shading and shadows on their own)
//   UVChecker  lit checker texture (UV stretching, seams, texel density)
//   Unlit      each material's own colour and texture without lighting (albedo check)
// Transparent materials (glows, halos, desk cracks) and text are left alone.
public class ShowcaseMaterialView
{
	public enum Mode { Normal, Clay, UVChecker, Unlit }

	public Mode Current { get; private set; }

	readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
	readonly Dictionary<Material, Material> unlitCopies = new Dictionary<Material, Material>();
	Material clay;
	Material checker;

	public void Apply(Mode mode)
	{
		RestoreOriginals();
		Current = mode;
		if (mode == Mode.Normal)
			return;

		foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
		{
			if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))
				continue;
			if (r.GetComponent<TMPro.TMP_Text>() != null)
				continue;

			Material[] mats = r.sharedMaterials;
			if (mats.Length == 0 || !AllOpaque(mats))
				continue;

			originals[r] = mats;
			var swapped = new Material[mats.Length];
			for (int i = 0; i < mats.Length; i++)
				swapped[i] = ViewMaterial(mode, mats[i]);
			r.sharedMaterials = swapped;
		}
	}

	// Renderers created after Apply (e.g. an exhibit that was reset) get the current view too.
	public void Reapply() => Apply(Current);

	public void RestoreOriginals()
	{
		foreach (var pair in originals)
			if (pair.Key != null)
				pair.Key.sharedMaterials = pair.Value;
		originals.Clear();
	}

	static bool AllOpaque(Material[] mats)
	{
		foreach (var m in mats)
			if (m == null || m.renderQueue >= 2450)
				return false;
		return true;
	}

	Material ViewMaterial(Mode mode, Material original)
	{
		switch (mode)
		{
			case Mode.Clay:
				if (clay == null)
				{
					clay = NewLit("Showcase Clay");
					clay.SetColor("_BaseColor", new Color(0.82f, 0.8f, 0.77f));
					clay.SetFloat("_Smoothness", 0.25f);
				}
				return clay;

			case Mode.UVChecker:
				if (checker == null)
				{
					checker = NewLit("Showcase UV Checker");
					checker.SetTexture("_BaseMap", CheckerTexture());
					checker.SetFloat("_Smoothness", 0.2f);
				}
				return checker;

			case Mode.Unlit:
				if (!unlitCopies.TryGetValue(original, out var unlit))
				{
					unlit = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = original.name + " (Unlit)" };
					Texture tex = original.HasProperty("_BaseMap") ? original.GetTexture("_BaseMap")
						: original.HasProperty("_MainTex") ? original.GetTexture("_MainTex") : null;
					Color color = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor")
						: original.HasProperty("_Color") ? original.GetColor("_Color") : Color.white;
					unlit.SetTexture("_BaseMap", tex);
					unlit.SetColor("_BaseColor", color);
					if (tex != null && original.HasProperty("_BaseMap"))
					{
						unlit.SetTextureScale("_BaseMap", original.GetTextureScale("_BaseMap"));
						unlit.SetTextureOffset("_BaseMap", original.GetTextureOffset("_BaseMap"));
					}
					unlitCopies[original] = unlit;
				}
				return unlit;

			default:
				return original;
		}
	}

	static Material NewLit(string name) =>
		new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };

	// 8 x 8 squares, hue changing along U and brightness along V, so flipped or rotated UVs stand out.
	static Texture2D CheckerTexture()
	{
		const int size = 256, cells = 8;
		var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Showcase Checker", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
		var pixels = new Color32[size * size];
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				int cx = x * cells / size, cy = y * cells / size;
				bool dark = ((cx + cy) & 1) == 0;
				// Hue runs along U, brightness along V, so orientation is readable.
				Color tint = Color.HSVToRGB(cx / (float)cells, 0.55f, 1f) * Mathf.Lerp(0.65f, 1f, cy / (float)(cells - 1));
				Color c = dark ? tint * 0.35f : tint;
				// Thin lines on the cell borders.
				if (x % (size / cells) == 0 || y % (size / cells) == 0)
					c = Color.white;
				c.a = 1f;
				pixels[y * size + x] = c;
			}
		}
		tex.SetPixels32(pixels);
		tex.Apply(true);
		return tex;
	}
}
