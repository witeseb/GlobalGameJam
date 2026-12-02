using System.Collections.Generic;
using UnityEngine;

// The Big Cheese stinks. While the player carries it, they drop scent points along their path.
// Points fade after `lifetime` seconds, but the player's current position always smells fresh,
// so standing still never shakes the boss. The mask does not hide scent.
// Only the boss reads this (BossCatAI's Track state).
public class ScentTrail : MonoBehaviour
{
	public struct ScentPoint
	{
		public Vector3 position;
		public float time;

		public ScentPoint(Vector3 position, float time)
		{
			this.position = position;
			this.time = time;
		}
	}

	[Tooltip("A new scent point is dropped every time the player moves this far.")]
	[SerializeField] private float dropDistance = 1f;
	[Tooltip("Seconds before a scent point fades away.")]
	[SerializeField] private float lifetime = 25f;
	[Tooltip("Hard cap on stored points (oldest are dropped first).")]
	[SerializeField] private int maxPoints = 512;

	[Header("Debug")]
	[SerializeField] private bool drawGizmos = true;

	// Oldest first.
	private readonly List<ScentPoint> points = new List<ScentPoint>();
	private PlayerInventory inventory;

	public bool IsActive => inventory != null && inventory.HasBigCheese;
	public float Lifetime => lifetime;
	public IReadOnlyList<ScentPoint> Points => points;

	// The player's current position: always the freshest scent.
	public Vector3 Head => transform.position;

	void Awake()
	{
		inventory = GetComponent<PlayerInventory>();
	}

	void Update()
	{
		if (!IsActive)
			return;

		Prune();

		Vector3 position = transform.position;
		if (points.Count == 0 || FlatDistance(points[points.Count - 1].position, position) >= dropDistance)
		{
			if (points.Count >= maxPoints)
				points.RemoveAt(0);
			points.Add(new ScentPoint(position, Time.time));
		}
	}

	void Prune()
	{
		float expiry = Time.time - lifetime;
		int expired = 0;
		while (expired < points.Count && points[expired].time < expiry)
			expired++;
		if (expired > 0)
			points.RemoveRange(0, expired);
	}

	// Where a tracker standing at `from` should walk next.
	// Only points dropped after `afterTime` (the ones it hasn't reached yet) count, plus the player's position.
	//  - If any of them is within skipRadius, aim one step past the freshest: this follows the player's path
	//    and skips ahead when the path loops back near itself (e.g. around furniture).
	//  - Otherwise aim at the nearest one, to get onto the trail.
	public ScentPoint GetNextTarget(Vector3 from, float skipRadius, float afterTime, out bool isPlayer)
	{
		Prune();

		int count = points.Count; // index `count` stands for the player's position
		int first = 0;
		while (first < count && points[first].time <= afterTime)
			first++;

		int target = -1;

		for (int i = count; i >= first; i--)
		{
			if (IsNear(from, PositionAt(i), skipRadius))
			{
				target = Mathf.Min(i + 1, count);
				break;
			}
		}

		if (target < 0)
		{
			float best = float.MaxValue;
			for (int i = first; i <= count; i++)
			{
				float d = FlatDistance(from, PositionAt(i));
				if (d < best)
				{
					best = d;
					target = i;
				}
			}
		}

		isPlayer = target == count;
		return isPlayer ? new ScentPoint(Head, Time.time) : points[target];
	}

	public void Clear()
	{
		points.Clear();
	}

	Vector3 PositionAt(int index) => index == points.Count ? Head : points[index].position;

	static bool IsNear(Vector3 a, Vector3 b, float radius) =>
		Mathf.Abs(a.y - b.y) < 2f && FlatDistance(a, b) <= radius;

	static float FlatDistance(Vector3 a, Vector3 b)
	{
		a.y = 0f;
		b.y = 0f;
		return Vector3.Distance(a, b);
	}

	void OnDrawGizmos()
	{
		if (!drawGizmos || points.Count == 0)
			return;

		for (int i = 0; i < points.Count; i++)
		{
			float freshness = Mathf.Clamp01(1f - (Time.time - points[i].time) / lifetime);
			Gizmos.color = new Color(0.6f, 0.9f, 0.2f, 0.2f + 0.8f * freshness);
			Gizmos.DrawSphere(points[i].position + Vector3.up * 0.05f, 0.08f + 0.07f * freshness);
		}
	}
}
