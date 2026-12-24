using UnityEngine;

public class VisionSensor : MonoBehaviour
{
	[Header("Vision Settings")]
	public float viewRadius = 10f;
	[Range(0f, 360f)]
	public float viewAngle = 120f;

	[Header("Close awareness (circle around the cat)")]
	[Tooltip("The cat also notices the player this close on its sides, outside the view cone (m). 0 = off.")]
	public float awarenessRadius = 0f;
	[Tooltip("Blind arc behind the cat, in degrees. Sneaking up from here is safe.")]
	[Range(0f, 360f)]
	public float awarenessBlindAngle = 120f;

	[Header("Layer Masks")]
	public LayerMask targetMask;     // Player
	public LayerMask obstacleMask;   // Walls, props

	[Header("Debug")]
	public bool drawGizmos = true;

	public Transform CurrentTarget { get; private set; }
	// The target noticed by the last CanSeeTarget() call is inside the awareness circle.
	public bool TargetIsClose { get; private set; }

	public bool CanSeeTarget()
	{
		TargetIsClose = false;

		if (DebugCheats.Invisible)
		{
			CurrentTarget = null;
			return false;
		}

		Collider[] targets = Physics.OverlapSphere(
			transform.position,
			Mathf.Max(viewRadius, awarenessRadius),
			targetMask
		);

		if (targets.Length == 0)
		{
			CurrentTarget = null;
			return false;
		}

		Transform target = targets[0].transform;
		Vector3 dirToTarget = (target.position - transform.position).normalized;

		float distance = Vector3.Distance(transform.position, target.position);
		float angle = Vector3.Angle(transform.forward, dirToTarget);
		bool inCone = angle <= viewAngle * 0.5f;
		bool isClose = IsInAwarenessCircle(target.position, distance);
		if (!inCone && !isClose)
		{
			CurrentTarget = null;
			return false;
		}

		if (Physics.Raycast(
			transform.position,
			dirToTarget,
			distance,
			obstacleMask))
		{
			CurrentTarget = null;
			return false;
		}

		CurrentTarget = target;
		TargetIsClose = isClose;
		return true;
	}

	// Close enough to be noticed on any side but the back. A player hiding under a desk isn't.
	private bool IsInAwarenessCircle(Vector3 position, float distance)
	{
		if (awarenessRadius <= 0f || distance > awarenessRadius)
			return false;

		// Flat angle: at this range a small height difference would skew the real one.
		Vector3 flat = Vector3.ProjectOnPlane(position - transform.position, Vector3.up);
		Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
		if (Vector3.Angle(forward, flat) > 180f - awarenessBlindAngle * 0.5f)
			return false;

		return Desk.Under(position) == null;
	}

	private void OnDrawGizmosSelected()
	{
		if (!drawGizmos) return;

		Gizmos.color = Color.yellow;
		Gizmos.DrawWireSphere(transform.position, viewRadius);

		Vector3 leftBoundary = DirFromAngle(-viewAngle / 2);
		Vector3 rightBoundary = DirFromAngle(viewAngle / 2);

		Gizmos.color = Color.blue;
		Gizmos.DrawLine(transform.position, transform.position + leftBoundary * viewRadius);
		Gizmos.DrawLine(transform.position, transform.position + rightBoundary * viewRadius);

		// Awareness circle, open at the back.
		if (awarenessRadius > 0f)
		{
			Gizmos.color = new Color(1f, 0.5f, 0f);
			float half = 180f - awarenessBlindAngle * 0.5f;
			const int segments = 24;
			Vector3 prev = transform.position + DirFromAngle(-half) * awarenessRadius;
			Gizmos.DrawLine(transform.position, prev);
			for (int i = 1; i <= segments; i++)
			{
				Vector3 next = transform.position + DirFromAngle(-half + 2f * half * i / segments) * awarenessRadius;
				Gizmos.DrawLine(prev, next);
				prev = next;
			}
			Gizmos.DrawLine(transform.position, prev);
		}

		if (CurrentTarget != null)
		{
			Gizmos.color = Color.red;
			Gizmos.DrawLine(transform.position, CurrentTarget.position);
		}
	}

	private Vector3 DirFromAngle(float angle)
	{
		float rad = (angle + transform.eulerAngles.y) * Mathf.Deg2Rad;
		return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
	}
}
