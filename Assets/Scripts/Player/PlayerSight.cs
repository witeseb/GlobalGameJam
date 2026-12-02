using UnityEngine;

// "Can the player see this?" checks from the player's camera: the point is inside the view
// and nothing solid is in between. Used to decide whether a cat may simply vanish and
// where the boss may spawn without being seen.
public static class PlayerSight
{
	// Default | Obstacle: walls, furniture and props.
	public const int DefaultBlockers = (1 << 0) | (1 << 7);

	private static readonly RaycastHit[] hits = new RaycastHit[16];

	public static bool CanSeePoint(Camera cam, Vector3 point, LayerMask blockers, Transform target = null)
	{
		if (cam == null)
			return false;

		Vector3 vp = cam.WorldToViewportPoint(point);
		if (vp.z <= cam.nearClipPlane || vp.z >= cam.farClipPlane || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f)
			return false;

		Vector3 from = cam.transform.position;
		Vector3 delta = point - from;
		float distance = delta.magnitude;
		if (distance < 0.001f)
			return true;

		// The player's own colliders and the target's own colliders don't block the view.
		var viewerController = cam.GetComponentInParent<PlayerController>();
		Transform viewer = viewerController != null ? viewerController.transform : cam.transform;

		int count = Physics.RaycastNonAlloc(from, delta / distance, hits, distance, blockers, QueryTriggerInteraction.Ignore);
		for (int i = 0; i < count; i++)
		{
			Transform hit = hits[i].transform;
			if (hit.IsChildOf(viewer))
				continue;
			if (target != null && hit.IsChildOf(target))
				continue;
			return false;
		}
		return true;
	}

	// Checks a vertical column (feet, middle, head) standing at basePosition.
	public static bool CanSeeColumn(Camera cam, Vector3 basePosition, float height, LayerMask blockers, Transform target = null)
	{
		return CanSeePoint(cam, basePosition + Vector3.up * 0.2f, blockers, target)
			|| CanSeePoint(cam, basePosition + Vector3.up * (height * 0.5f), blockers, target)
			|| CanSeePoint(cam, basePosition + Vector3.up * (height * 0.95f), blockers, target);
	}

	// Checks the centre, top and bottom of everything rendered under target.
	public static bool CanSeeObject(Camera cam, Transform target, LayerMask blockers)
	{
		if (!TryGetRenderBounds(target, out Bounds bounds))
			return CanSeePoint(cam, target.position, blockers, target);

		Vector3 c = bounds.center;
		float h = bounds.extents.y * 0.8f;
		return CanSeePoint(cam, c, blockers, target)
			|| CanSeePoint(cam, c + Vector3.up * h, blockers, target)
			|| CanSeePoint(cam, c - Vector3.up * h, blockers, target);
	}

	private static bool TryGetRenderBounds(Transform target, out Bounds bounds)
	{
		bounds = default;
		bool found = false;
		foreach (var r in target.GetComponentsInChildren<Renderer>())
		{
			if (!r.enabled)
				continue;
			if (!found)
			{
				bounds = r.bounds;
				found = true;
			}
			else
			{
				bounds.Encapsulate(r.bounds);
			}
		}
		return found;
	}
}
