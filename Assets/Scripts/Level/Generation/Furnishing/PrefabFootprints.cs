using System.Collections.Generic;
using UnityEngine;

// Measures a prefab's world bounds at a given yaw once and caches it, so furniture and ingredients can be
// placed by their real footprint instead of their (often off-centre) FBX pivots.
public sealed class PrefabFootprints
{
	public struct Footprint
	{
		public Vector3 offset; // from the pivot to the bounds centre
		public Vector3 size;
	}

	readonly Dictionary<(GameObject, int), Footprint> cache = new Dictionary<(GameObject, int), Footprint>();

	public Footprint Get(GameObject prefab, float yaw)
	{
		int key = Mathf.RoundToInt(Mathf.Repeat(yaw, 360f));
		if (cache.TryGetValue((prefab, key), out var cached))
			return cached;

		var probe = Object.Instantiate(prefab, new Vector3(0f, -1000f, 0f), Rotation(prefab, key));
		var renderers = probe.GetComponentsInChildren<Renderer>();
		var fp = new Footprint();
		if (renderers.Length > 0)
		{
			var b = renderers[0].bounds;
			foreach (var r in renderers)
				b.Encapsulate(r.bounds);
			fp.offset = b.center - probe.transform.position;
			fp.size = b.size;
		}
		Object.DestroyImmediate(probe);

		cache[(prefab, key)] = fp;
		return fp;
	}

	public void Clear() => cache.Clear();

	// Keeps the prefab's own X/Z tilt (the FBX furniture is authored with X = 270) and sets the yaw.
	public static Quaternion Rotation(GameObject prefab, float yaw)
	{
		var e = prefab.transform.rotation.eulerAngles;
		return Quaternion.Euler(e.x, yaw, e.z);
	}

	public static GameObject Spawn(GameObject prefab, Vector3 pivot, float yaw, Transform parent) =>
		Object.Instantiate(prefab, pivot, Rotation(prefab, yaw), parent);
}
