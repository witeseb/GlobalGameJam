using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// Fly-through camera for DebugOverlay. While it's active the player's camera is switched off
// and this camera takes the MainCamera tag, so Camera.main users (billboards) follow it.
// Movement uses unscaled time, so it still flies while the game is paused.
//
//   WASD move   Q / E down / up   Shift fast   Alt slow   Scroll base speed
//   Mouse look (hold right mouse while the debug panel is open)
//   T  teleport the player to the spot you're looking at
public class DebugFreeCamera : MonoBehaviour
{
	public float baseSpeed = 8f;
	public float fastMultiplier = 4f;
	public float slowMultiplier = 0.25f;
	public float lookSensitivity = 0.1f;
	public float teleportRange = 200f;

	public Camera Cam { get; private set; }
	// Set by DebugOverlay: while the panel is open the mouse only looks with right mouse held.
	public bool PanelOpen { get; set; }

	private Camera sourceCamera;
	private string sourceTag;
	private float yaw;
	private float pitch;

	public static DebugFreeCamera Create(Camera source)
	{
		var go = new GameObject("DebugFreeCamera");
		var free = go.AddComponent<DebugFreeCamera>();
		free.Init(source);
		return free;
	}

	void Init(Camera source)
	{
		sourceCamera = source;

		Cam = gameObject.AddComponent<Camera>();
		if (source != null)
		{
			Cam.CopyFrom(source);
			transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);

			var srcData = source.GetUniversalAdditionalCameraData();
			var data = Cam.GetUniversalAdditionalCameraData();
			data.renderPostProcessing = srcData.renderPostProcessing;
			data.antialiasing = srcData.antialiasing;

			sourceTag = source.tag;
			source.enabled = false;
			// Only one MainCamera-tagged camera should be live, or Camera.main may pick the wrong one.
			source.tag = "Untagged";
		}
		Cam.cullingMask = ~0;
		Cam.nearClipPlane = 0.02f;
		gameObject.tag = "MainCamera";

		SetPose(transform.position, transform.rotation);
	}

	public void SetPose(Vector3 position, Quaternion rotation)
	{
		Vector3 euler = rotation.eulerAngles;
		yaw = euler.y;
		pitch = Mathf.Clamp(euler.x > 180f ? euler.x - 360f : euler.x, -89f, 89f);
		transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0f));
	}

	// Gives the view back to the player's camera and removes this camera.
	public void Release()
	{
		if (sourceCamera != null)
		{
			sourceCamera.tag = string.IsNullOrEmpty(sourceTag) ? "MainCamera" : sourceTag;
			sourceCamera.enabled = true;
		}
		Destroy(gameObject);
	}

	void Update()
	{
		var keyboard = Keyboard.current;
		var mouse = Mouse.current;
		if (keyboard == null || mouse == null)
			return;

		float dt = Time.unscaledDeltaTime;

		bool look = !PanelOpen || mouse.rightButton.isPressed;
		if (look)
		{
			Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
			yaw += delta.x;
			pitch = Mathf.Clamp(pitch - delta.y, -89f, 89f);
			transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
		}

		float scroll = mouse.scroll.ReadValue().y;
		if (Mathf.Abs(scroll) > 0.01f)
			baseSpeed = Mathf.Clamp(baseSpeed * (scroll > 0f ? 1.2f : 1f / 1.2f), 0.5f, 100f);

		// Ignore movement keys while the panel has keyboard focus (e.g. typing in a field).
		if (PanelOpen && GUIUtility.keyboardControl != 0)
			return;

		Vector3 move = Vector3.zero;
		if (keyboard.wKey.isPressed) move += transform.forward;
		if (keyboard.sKey.isPressed) move -= transform.forward;
		if (keyboard.dKey.isPressed) move += transform.right;
		if (keyboard.aKey.isPressed) move -= transform.right;
		if (keyboard.eKey.isPressed) move += Vector3.up;
		if (keyboard.qKey.isPressed) move -= Vector3.up;

		float speed = baseSpeed;
		if (keyboard.shiftKey.isPressed) speed *= fastMultiplier;
		if (keyboard.altKey.isPressed) speed *= slowMultiplier;

		transform.position += Vector3.ClampMagnitude(move, 1f) * speed * dt;

		if (keyboard.tKey.wasPressedThisFrame)
			TeleportPlayerToAim();
	}

	void TeleportPlayerToAim()
	{
		var player = FindAnyObjectByType<PlayerController>();
		if (player == null)
			return;

		Vector3 target = transform.position;
		if (Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, teleportRange,
			Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
		{
			// Ignore hits on the player itself.
			if (!hit.transform.IsChildOf(player.transform))
				target = hit.point + hit.normal * 0.3f;
		}

		DebugOverlay.TeleportPlayerNear(player, target);
		Debug.Log($"[Debug] Teleported the player near {target}");
	}
}
