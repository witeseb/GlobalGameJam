using System.Collections.Generic;
using UnityEngine;

// Small helpers shared by the level generation steps.
public static class GenerationUtils
{
	public static float Range(this System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

	public static bool Chance(this System.Random rng, float probability) => rng.NextDouble() < probability;

	public static void Shuffle<T>(this System.Random rng, List<T> list)
	{
		for (int i = list.Count - 1; i > 0; i--)
		{
			int j = rng.Next(i + 1);
			(list[i], list[j]) = (list[j], list[i]);
		}
	}

	public static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

	public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent) =>
		prefab != null ? Object.Instantiate(prefab, position, rotation, parent) : null;

	public static Transform CreateChild(Transform parent, string name)
	{
		var t = new GameObject(name).transform;
		t.SetParent(parent, false);
		return t;
	}

	public static void ClearChildren(Transform container)
	{
		if (container == null)
			return;
		for (int i = container.childCount - 1; i >= 0; i--)
			Destroy(container.GetChild(i).gameObject);
	}

	// Works in edit mode and play mode. In play mode the object is detached first so childCount
	// updates immediately (the spawn scripts read it in their Awake, right after generation).
	public static void Destroy(GameObject go)
	{
		if (Application.isPlaying)
		{
			go.transform.SetParent(null);
			Object.Destroy(go);
		}
		else
		{
			Object.DestroyImmediate(go);
		}
	}
}
