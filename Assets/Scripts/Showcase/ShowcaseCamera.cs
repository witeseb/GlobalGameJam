using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Orbit / fly camera for the showcase scene. Runs on unscaled time, so it still moves while
// the scene is paused. Mouse input that starts over the UI panel is ignored.
//
//   Left drag    orbit around the focus point
//   Right drag   look around; WASD / QE fly while it's held (Shift fast)
//   Middle drag  pan
//   Wheel        zoom
[RequireComponent(typeof(Camera))]
public class ShowcaseCamera : MonoBehaviour
{
	public float orbitSpeed = 0.25f;
	public float lookSpeed = 0.15f;
	public float panSpeed = 1f;
	[Tooltip("Fraction of the distance each wheel notch zooms.")]
	public float zoomStep = 0.12f;
	public float flySpeed = 6f;
	public float minDistance = 0.4f;
	public float maxDistance = 150f;
	public float smoothTime = 0.25f;
	public float autoOrbitSpeed = 12f;
	[Tooltip("Pull the orbit camera in front of anything between it and the focus point.")]
	public bool avoidObstacles = true;
	public float collisionRadius = 0.25f;
	[Tooltip("Colliders under these never block the camera (the roof, so the overview can look down through it).")]
	public List<Transform> ignoreColliders = new List<Transform>();

	[Header("View")]
	public Vector3 pivot;
	public float yaw = 20f;
	public float pitch = 25f;
	public float distance = 12f;

	public Camera Cam { get; private set; }
	// The object being looked at. Its own colliders (a table top, a room's walls) never block the view.
	public Transform FocusRoot { get; set; }
	public bool AutoOrbit { get; set; }

	enum Drag { None, Orbit, Look, Pan }

	Drag drag;
	Vector3 targetPivot;
	float targetDistance;
	Vector3 pivotVelocity;
	float distanceVelocity;
	float shownDistance = -1f;   // distance after obstacle avoidance
	readonly RaycastHit[] hits = new RaycastHit[32];

	void Awake()
	{
		Cam = GetComponent<Camera>();
		targetPivot = pivot;
		targetDistance = distance;
		Apply();
	}

	// Moves the view so the bounds fill the screen. Keeps the current angle.
	public void Frame(Bounds bounds, bool instant = false)
	{
		float radius = Mathf.Max(bounds.extents.magnitude, 0.25f);
		float halfV = Cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
		float halfH = Mathf.Atan(Mathf.Tan(halfV) * Cam.aspect);
		// The UI panel covers the right side of the screen: fit to the narrower half-angle.
		float half = Mathf.Min(halfV, halfH * 0.8f);

		targetPivot = bounds.center;
		targetDistance = Mathf.Clamp(radius / Mathf.Sin(half) * 1.05f, minDistance, maxDistance);
		if (instant)
		{
			pivot = targetPivot;
			distance = targetDistance;
			pivotVelocity = Vector3.zero;
			distanceVelocity = 0f;
			Apply();
		}
	}

	public void SetAngles(float newYaw, float newPitch)
	{
		yaw = newYaw;
		pitch = Mathf.Clamp(newPitch, -80f, 89f);
	}

	void LateUpdate()
	{
		var mouse = Mouse.current;
		var keyboard = Keyboard.current;
		float dt = Time.unscaledDeltaTime;
		if (mouse == null)
			return;

		bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

		if (drag == Drag.None && !overUI)
		{
			if (mouse.leftButton.wasPressedThisFrame) drag = Drag.Orbit;
			else if (mouse.rightButton.wasPressedThisFrame) drag = Drag.Look;
			else if (mouse.middleButton.wasPressedThisFrame) drag = Drag.Pan;
		}
		if ((drag == Drag.Orbit && !mouse.leftButton.isPressed)
			|| (drag == Drag.Look && !mouse.rightButton.isPressed)
			|| (drag == Drag.Pan && !mouse.middleButton.isPressed))
			drag = Drag.None;

		Vector2 delta = mouse.delta.ReadValue();
		Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);

		switch (drag)
		{
			case Drag.Orbit:
				SetAngles(yaw + delta.x * orbitSpeed, pitch - delta.y * orbitSpeed);
				break;

			case Drag.Look:
			{
				// Turn in place: the camera stays put and the focus point swings around it.
				// Adopt the shown (obstacle-shortened) distance so the eye doesn't jump.
				Vector3 eye = transform.position;
				distance = targetDistance = Mathf.Max(Vector3.Distance(eye, pivot), minDistance);
				distanceVelocity = 0f;
				SetAngles(yaw + delta.x * lookSpeed, pitch - delta.y * lookSpeed);
				rotation = Quaternion.Euler(pitch, yaw, 0f);
				pivot = targetPivot = eye + rotation * Vector3.forward * distance;

				if (keyboard != null)
				{
					Vector3 move = Vector3.zero;
					if (keyboard.wKey.isPressed) move += Vector3.forward;
					if (keyboard.sKey.isPressed) move += Vector3.back;
					if (keyboard.dKey.isPressed) move += Vector3.right;
					if (keyboard.aKey.isPressed) move += Vector3.left;
					if (keyboard.eKey.isPressed) move += Vector3.up;
					if (keyboard.qKey.isPressed) move += Vector3.down;
					float speed = flySpeed * (keyboard.shiftKey.isPressed ? 3f : 1f);
					Vector3 step = rotation * Vector3.ClampMagnitude(move, 1f) * speed * dt;
					pivot += step;
					targetPivot += step;
				}
				break;
			}

			case Drag.Pan:
			{
				float scale = distance * 0.0015f * panSpeed;
				Vector3 step = (rotation * Vector3.left * delta.x + rotation * Vector3.down * delta.y) * scale;
				pivot += step;
				targetPivot += step;
				break;
			}

			default:
				if (AutoOrbit)
					yaw += autoOrbitSpeed * dt;
				break;
		}

		float scroll = mouse.scroll.ReadValue().y;
		if (!overUI && Mathf.Abs(scroll) > 0.01f)
			targetDistance = Mathf.Clamp(targetDistance * (1f - Mathf.Sign(scroll) * zoomStep), minDistance, maxDistance);

		pivot = Vector3.SmoothDamp(pivot, targetPivot, ref pivotVelocity, smoothTime, Mathf.Infinity, dt);
		distance = Mathf.SmoothDamp(distance, targetDistance, ref distanceVelocity, smoothTime, Mathf.Infinity, dt);
		Apply(drag != Drag.Look, dt);
	}

	void Apply(bool collide = true, float dt = 0f)
	{
		Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
		Vector3 back = rotation * Vector3.back;

		float wanted = distance;
		if (collide && avoidObstacles)
			wanted = Mathf.Max(ClearDistance(back), minDistance);

		// Snap in front of an obstacle at once; ease back out once it's gone.
		if (shownDistance < 0f || dt <= 0f || wanted < shownDistance)
			shownDistance = wanted;
		else
			shownDistance = Mathf.Lerp(shownDistance, wanted, 1f - Mathf.Exp(-6f * dt));

		transform.SetPositionAndRotation(pivot + back * shownDistance, rotation);
	}

	// How far the camera can back away from the pivot before something is in the way.
	float ClearDistance(Vector3 back)
	{
		int count = Physics.SphereCastNonAlloc(pivot, collisionRadius, back, hits, distance,
			Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
		float clear = distance;
		for (int i = 0; i < count; i++)
		{
			var hit = hits[i];
			// distance 0 = the sphere started inside it (the focused object itself).
			if (hit.distance <= 0f || hit.distance >= clear || IsIgnored(hit.collider.transform))
				continue;
			clear = hit.distance;
		}
		return clear;
	}

	bool IsIgnored(Transform t)
	{
		if (FocusRoot != null && t.IsChildOf(FocusRoot))
			return true;
		foreach (var root in ignoreColliders)
			if (root != null && t.IsChildOf(root))
				return true;
		return false;
	}
}
