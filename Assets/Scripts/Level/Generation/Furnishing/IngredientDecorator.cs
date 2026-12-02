using System.Collections.Generic;
using UnityEngine;

// Dresses furniture surfaces with ingredients, following the Level scene:
// - Tables (TableA, TableB) carry a scatter of boxes, crates, veg and wine at random 15-degree yaws.
// - The island (Cupboard) is stocked on its lower shelf with stacked rice bags and boxes, and only has a
//   bottle or two on top.
// Surfaces are found by raycasting the host's own colliders, so L-shaped tops (TableB) and the island's
// lower shelf need no hard-coded shapes. Ingredients have no colliders: they don't affect the NavMesh.
public sealed class IngredientDecorator
{
	public enum Surface { Table, CornerCounter, Island }

	[System.Serializable]
	public class Ingredient
	{
		public GameObject prefab;
		[Min(0f), Tooltip("How often it is picked for a table top. 0 = never.")]
		public float onTableWeight = 1f;
		[Min(0f), Tooltip("How often it is picked for the shelf under the island. 0 = never.")]
		public float underIslandWeight = 0f;
		[Min(1), Tooltip("Under the island it can be stacked up to this many high.")]
		public int maxStack = 1;
		[Tooltip("Height of each stacked copy as a fraction of the item's height (soft bags squash, < 1).")]
		public float stackStep = 1f;
		[Min(1), Tooltip("On tables it can come in a small group of this many (wine bottles).")]
		public int maxCluster = 1;
		[Tooltip("A crate: may get a tomato or cabbage inside it.")]
		public bool isCrate;
	}

	[System.Serializable]
	public class Settings
	{
		public List<Ingredient> ingredients = new List<Ingredient>();
		[Tooltip("Placed inside crates.")]
		public List<GameObject> crateFillers = new List<GameObject>();
		[Range(0f, 1f)] public float crateFillChance = 0.6f;
		public Vector2Int ingredientsOnTable = new Vector2Int(5, 10);
		public Vector2Int ingredientsOnCornerCounter = new Vector2Int(6, 12);
		public Vector2Int ingredientsOnIsland = new Vector2Int(0, 2);
		public Vector2Int ingredientsUnderIsland = new Vector2Int(10, 16);
		[Tooltip("Ingredients stay this far from table edges.")]
		public float tableEdgeMargin = 0.3f;
		public float ingredientGap = 0.04f;
	}

	readonly Settings s;
	readonly PrefabFootprints footprints;
	readonly List<Rect> placed = new List<Rect>();
	readonly Vector2[] samples = new Vector2[5];

	System.Random rng;
	Transform parent;

	public IngredientDecorator(Settings settings, PrefabFootprints footprints)
	{
		s = settings;
		this.footprints = footprints;
	}

	public struct Host
	{
		public GameObject gameObject;
		public Surface surface;
		public float yaw;
	}

	// Dresses every host of one room. Physics is synced once so the hosts' colliders can be raycast.
	public void Decorate(List<Host> hosts, System.Random random, Transform spawnParent)
	{
		if (s.ingredients.Count == 0 || hosts.Count == 0)
			return;

		rng = random;
		parent = spawnParent;
		Physics.SyncTransforms();
		foreach (var host in hosts)
			Decorate(host.gameObject, host.surface, host.yaw);
	}

	void Decorate(GameObject host, Surface surface, float hostYaw)
	{
		var colliders = host.GetComponentsInChildren<Collider>();
		var renderers = host.GetComponentsInChildren<Renderer>();
		if (colliders.Length == 0 || renderers.Length == 0)
			return;
		var bounds = renderers[0].bounds;
		foreach (var r in renderers)
			bounds.Encapsulate(r.bounds);

		switch (surface)
		{
			case Surface.Table:
				Scatter(colliders, bounds, hostYaw, false, s.ingredientsOnTable);
				break;
			case Surface.CornerCounter:
				Scatter(colliders, bounds, hostYaw, false, s.ingredientsOnCornerCounter);
				break;
			case Surface.Island:
				Scatter(colliders, bounds, hostYaw, false, s.ingredientsOnIsland);
				Scatter(colliders, bounds, hostYaw, true, s.ingredientsUnderIsland);
				break;
		}
	}

	void Scatter(Collider[] colliders, Bounds host, float hostYaw, bool under, Vector2Int countRange)
	{
		int target = rng.Next(Mathf.Min(countRange.x, countRange.y), Mathf.Max(countRange.x, countRange.y) + 1);
		if (target <= 0)
			return;

		// Rays for a top start above the host; rays for the shelf start just under the top slab.
		float rayStart = under ? host.max.y - 0.25f : host.max.y + 0.5f;
		float margin = under ? 0.05f : s.tableEdgeMargin;
		var region = new Rect(host.min.x + margin, host.min.z + margin, host.size.x - margin * 2f, host.size.z - margin * 2f);
		placed.Clear();

		int count = 0;
		for (int attempt = 0; attempt < target * 10 && count < target; attempt++)
		{
			var item = Pick(under);
			if (item == null)
				return;

			// Tables: any 15-degree yaw. Shelf: lined up with the island, nudged a little (as in Level).
			float yaw = under
				? hostYaw + rng.Next(2) * 180f + (rng.Next(5) - 2) * 5f
				: rng.Next(24) * 15f;

			if (!TryPlace(item.prefab, yaw, RandomPointIn(region, item.prefab, yaw), colliders, rayStart, under, out float surfaceY, out var rect))
				continue;
			count++;

			var fp = footprints.Get(item.prefab, yaw);
			if (under && item.maxStack > 1)
				Stack(item, fp, yaw, rect, surfaceY, colliders);

			if (item.isCrate && s.crateFillers.Count > 0 && rng.Chance(s.crateFillChance))
			{
				var filler = s.crateFillers[rng.Next(s.crateFillers.Count)];
				if (filler != null)
					PrefabFootprints.Spawn(filler, new Vector3(rect.center.x, surfaceY + 0.03f, rect.center.y), rng.Next(24) * 15f, parent);
			}

			if (!under && item.maxCluster > 1)
				Cluster(item, fp, rect, colliders, rayStart);
		}
	}

	// Stack straight up while there is headroom below the island's top slab.
	void Stack(Ingredient item, PrefabFootprints.Footprint fp, float yaw, Rect rect, float surfaceY, Collider[] colliders)
	{
		float ceiling = HitY(colliders, new Vector3(rect.center.x, surfaceY + 0.02f, rect.center.y), Vector3.up, 2f, out float up)
			? up - 0.03f
			: surfaceY + 1f;
		int stack = rng.Next(1, item.maxStack + 1);
		for (int i = 1; i < stack; i++)
		{
			float y = surfaceY + i * fp.size.y * item.stackStep;
			if (y + fp.size.y > ceiling)
				break;
			PrefabFootprints.Spawn(item.prefab, new Vector3(rect.center.x - fp.offset.x, y, rect.center.y - fp.offset.z), yaw + (rng.Next(5) - 2) * 3f, parent);
		}
	}

	// Small groups next to the first one (wine bottles stand 0.2-0.3 m apart in Level).
	void Cluster(Ingredient item, PrefabFootprints.Footprint fp, Rect first, Collider[] colliders, float rayStart)
	{
		int extra = rng.Next(item.maxCluster);
		for (int i = 0; i < extra; i++)
		{
			float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
			float dist = Mathf.Max(fp.size.x, fp.size.z) + s.ingredientGap;
			var pos = first.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * dist;
			TryPlace(item.prefab, rng.Next(24) * 15f, pos, colliders, rayStart, false, out _, out _);
		}
	}

	bool TryPlace(GameObject prefab, float yaw, Vector2 center, Collider[] colliders, float rayStart, bool under,
		out float surfaceY, out Rect rect)
	{
		var fp = footprints.Get(prefab, yaw);
		rect = new Rect(center.x - fp.size.x * 0.5f, center.y - fp.size.z * 0.5f, fp.size.x, fp.size.z);
		surfaceY = 0f;

		float gap = s.ingredientGap;
		var padded = new Rect(rect.xMin - gap, rect.yMin - gap, rect.width + gap * 2f, rect.height + gap * 2f);
		foreach (var other in placed)
			if (padded.Overlaps(other))
				return false;

		// Fully supported: the centre and all four corners must land on the same surface.
		float hx = rect.width * 0.45f, hz = rect.height * 0.45f;
		samples[0] = center;
		samples[1] = center + new Vector2(hx, hz);
		samples[2] = center + new Vector2(-hx, hz);
		samples[3] = center + new Vector2(hx, -hz);
		samples[4] = center + new Vector2(-hx, -hz);
		for (int i = 0; i < samples.Length; i++)
		{
			if (!HitY(colliders, new Vector3(samples[i].x, rayStart, samples[i].y), Vector3.down, 3f, out float y))
				return false;
			if (i == 0) surfaceY = y;
			else if (Mathf.Abs(y - surfaceY) > 0.03f) return false;
		}
		if (under && surfaceY >= rayStart - 0.05f)
			return false;

		placed.Add(rect);
		PrefabFootprints.Spawn(prefab, new Vector3(center.x - fp.offset.x, surfaceY, center.y - fp.offset.z), yaw, parent);
		return true;
	}

	Vector2 RandomPointIn(Rect region, GameObject prefab, float yaw)
	{
		var fp = footprints.Get(prefab, yaw);
		float hx = fp.size.x * 0.5f, hz = fp.size.z * 0.5f;
		return new Vector2(rng.Range(region.xMin + hx, Mathf.Max(region.xMin + hx, region.xMax - hx)),
			rng.Range(region.yMin + hz, Mathf.Max(region.yMin + hz, region.yMax - hz)));
	}

	Ingredient Pick(bool under)
	{
		float total = 0f;
		foreach (var i in s.ingredients)
			if (i.prefab != null) total += under ? i.underIslandWeight : i.onTableWeight;
		if (total <= 0f)
			return null;

		float r = (float)rng.NextDouble() * total;
		foreach (var i in s.ingredients)
		{
			if (i.prefab == null) continue;
			float w = under ? i.underIslandWeight : i.onTableWeight;
			if (w > 0f && (r -= w) <= 0f) return i;
		}
		return null;
	}

	// Nearest hit on the host's colliders along the ray.
	static bool HitY(Collider[] colliders, Vector3 origin, Vector3 dir, float distance, out float y)
	{
		y = 0f;
		float best = float.MaxValue;
		var ray = new Ray(origin, dir);
		foreach (var c in colliders)
		{
			if (c.Raycast(ray, out var hit, distance) && hit.distance < best)
			{
				best = hit.distance;
				y = hit.point.y;
			}
		}
		return best < float.MaxValue;
	}
}
