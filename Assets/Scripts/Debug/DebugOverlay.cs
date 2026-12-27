using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Runtime debug tools. Created automatically in the Editor and in development builds
// (never in release builds), survives scene loads, and needs nothing placed in a scene.
//
//   F1 or `  debug panel: game state, cheats, phase/flow controls, teleports, cats, time scale
//   F2       free camera (see DebugFreeCamera for its controls)
//   F3       world overlay: cat vision cones, states, NavMesh paths, scent trail, key objects
//
// While the panel or the free camera is open, the player's movement and look are blocked.
public class DebugOverlay : MonoBehaviour
{
	static DebugOverlay instance;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	static void Bootstrap()
	{
		if (!Debug.isDebugBuild || instance != null)
			return;

		var go = new GameObject("[DebugOverlay]");
		DontDestroyOnLoad(go);
		instance = go.AddComponent<DebugOverlay>();
	}

	// ---------------- UI state ----------------
	bool panelOpen;
	bool showWorld;
	bool showLabels = true;
	bool showVision = true;
	bool showPaths = true;
	bool showScent = true;
	bool showMarkers = true;
	bool freezeAI;
	bool frozenApplied;

	bool foldStatus = true, foldCheats = true, foldFlow = true, foldTeleport = false,
		foldCats = true, foldDesks = true, foldTime = true, foldView = false;

	Rect windowRect = new Rect(12f, 12f, 360f, 600f);
	Vector2 scroll;
	float guiScale = 1f;

	DebugFreeCamera freeCam;

	// ---------------- scene references (refreshed periodically) ----------------
	PlayerController player;
	PlayerLives lives;
	PlayerInventory inventory;
	PlayerMask mask;
	ScentTrail scent;
	MaskMeterController maskMeter;
	EscapePhase escape;
	BossSpawner bossSpawner;
	PlayerSpawnManager spawnManager;
	LevelGenerator levelGenerator;
	BossCatAI boss;
	BigCheese bigCheese;
	ExtractionPoint exit;
	readonly List<RegularCatAI> cats = new List<RegularCatAI>();
	float refreshTimer;

	// ---------------- input / cursor ownership ----------------
	PlayerController lockedPlayer;
	bool cursorOwned;
	bool savedCursorVisible;
	CursorLockMode savedCursorLock;

	// ---------------- stats ----------------
	float fpsSmoothed;

	// ---------------- drawing ----------------
	Material lineMaterial;
	GUIStyle labelStyle, headerStyle, smallStyle;
	readonly StringBuilder sb = new StringBuilder(256);
	static readonly float[] TimeScales = { 0f, 0.1f, 0.25f, 0.5f, 1f, 2f, 4f };

	void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
	void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

	void OnSceneLoaded(Scene scene, LoadSceneMode mode)
	{
		// The free camera lived in the old scene and is gone with it.
		freeCam = null;
		lockedPlayer = null;
		RefreshReferences();
	}

	// ================= UPDATE =================
	void Update()
	{
		var keyboard = Keyboard.current;
		if (keyboard != null)
		{
			if (keyboard.f1Key.wasPressedThisFrame || keyboard.backquoteKey.wasPressedThisFrame)
				panelOpen = !panelOpen;
			if (keyboard.f2Key.wasPressedThisFrame)
				ToggleFreeCam();
			if (keyboard.f3Key.wasPressedThisFrame)
				showWorld = !showWorld;
		}

		float dt = Time.unscaledDeltaTime;
		if (dt > 0f)
			fpsSmoothed = Mathf.Lerp(fpsSmoothed, 1f / dt, 0.1f);

		bool active = panelOpen || showWorld || freeCam != null || freezeAI || frozenApplied;
		refreshTimer -= dt;
		if (active && refreshTimer <= 0f)
		{
			refreshTimer = 0.5f;
			RefreshReferences();
			ApplyFreeze();
		}

		if (freeCam != null)
			freeCam.PanelOpen = panelOpen;

		UpdateControlLock();
		UpdateCursor();
	}

	void RefreshReferences()
	{
		player = FindAnyObjectByType<PlayerController>();
		lives = player != null ? player.GetComponent<PlayerLives>() : null;
		inventory = player != null ? player.GetComponent<PlayerInventory>() : null;
		mask = player != null ? player.GetComponent<PlayerMask>() : null;
		scent = player != null ? player.GetComponent<ScentTrail>() : null;
		maskMeter = FindAnyObjectByType<MaskMeterController>();
		escape = FindAnyObjectByType<EscapePhase>();
		bossSpawner = FindAnyObjectByType<BossSpawner>();
		spawnManager = FindAnyObjectByType<PlayerSpawnManager>();
		levelGenerator = FindAnyObjectByType<LevelGenerator>();
		boss = FindAnyObjectByType<BossCatAI>();
		bigCheese = FindAnyObjectByType<BigCheese>();
		exit = FindAnyObjectByType<ExtractionPoint>();

		cats.Clear();
		cats.AddRange(FindObjectsByType<RegularCatAI>(FindObjectsInactive.Exclude));
	}

	// Blocks the player's movement/look while the panel or free camera is open.
	// Re-applied every frame because a catch re-enables control when the player respawns.
	// Only adds or lifts the overlay's own block, so it never re-enables control that a catch,
	// the game over or a menu switched off.
	void UpdateControlLock()
	{
		if (lockedPlayer != player)
		{
			if (lockedPlayer != null)
				lockedPlayer.SetControlBlocked(this, false);
			lockedPlayer = player;
		}
		if (player != null)
			player.SetControlBlocked(this, panelOpen || freeCam != null);
	}

	void UpdateCursor()
	{
		bool want = panelOpen || freeCam != null;
		if (want && !cursorOwned)
		{
			cursorOwned = true;
			savedCursorVisible = Cursor.visible;
			savedCursorLock = Cursor.lockState;
		}

		if (want)
		{
			bool flying = freeCam != null && !panelOpen;
			Cursor.lockState = flying ? CursorLockMode.Locked : CursorLockMode.None;
			Cursor.visible = !flying;
		}
		else if (cursorOwned)
		{
			cursorOwned = false;
			Cursor.lockState = savedCursorLock;
			Cursor.visible = savedCursorVisible;
		}
	}

	void ToggleFreeCam()
	{
		if (freeCam != null)
		{
			freeCam.Release();
			freeCam = null;
			return;
		}

		Camera source = player != null && player.playerCamera != null ? player.playerCamera : Camera.main;
		freeCam = DebugFreeCamera.Create(source);
	}

	// Freezing disables the cat brains and movers and stops their agents. Cats spawned while
	// frozen (e.g. the boss) are picked up on the next refresh.
	void ApplyFreeze()
	{
		if (!freezeAI && !frozenApplied)
			return;

		bool frozen = freezeAI;
		foreach (var cat in cats)
			if (cat != null)
				SetFrozen(cat, cat.gameObject, frozen);
		if (boss != null)
			SetFrozen(boss, boss.gameObject, frozen);

		frozenApplied = frozen;
	}

	static void SetFrozen(MonoBehaviour brain, GameObject go, bool frozen)
	{
		brain.enabled = !frozen;
		var patrol = go.GetComponent<CatPatrol>();
		if (patrol != null)
			patrol.enabled = !frozen;
		var agent = go.GetComponent<NavMeshAgent>();
		if (agent != null && agent.isOnNavMesh)
			agent.isStopped = frozen;
		foreach (var animator in go.GetComponentsInChildren<Animator>())
			animator.speed = frozen ? 0f : 1f;
		var catAnimator = go.GetComponent<CatAnimator>();
		if (catAnimator != null)
			catAnimator.Paused = frozen;
	}

	// ================= ACTIONS =================
	void GrabBigCheese()
	{
		if (inventory == null || inventory.HasBigCheese)
			return;
		inventory.CollectBigCheese();
		if (bigCheese != null)
			Destroy(bigCheese.gameObject);
	}

	void SpawnBossNow()
	{
		if (bossSpawner == null || player == null || FindAnyObjectByType<BossCatAI>() != null)
			return;
		boss = bossSpawner.Spawn(player);
	}

	void ForceWin()
	{
		if (inventory == null || exit == null)
			return;
		GrabBigCheese();
		// Moving the CharacterController into the trigger fires ExtractionPoint.OnTriggerEnter.
		TeleportPlayer(exit.transform.position);
	}

	// Moves the free camera if it's active (to look at the object), otherwise puts the player
	// beside the object (never inside it), facing it.
	void GoTo(Transform target)
	{
		if (target == null)
			return;

		Vector3 position = target.position;
		if (freeCam != null)
		{
			Vector3 eye = position + new Vector3(0f, 5f, -5f);
			freeCam.SetPose(eye, Quaternion.LookRotation(position - eye));
			return;
		}
		if (player != null && TeleportPlayerNear(player, position, target.gameObject))
			ClosePanelForPlay();
	}

	// After moving the player, close the panel so they can move right away
	// (the panel blocks the player's input while it's open).
	void ClosePanelForPlay()
	{
		panelOpen = false;
		UpdateControlLock();
		UpdateCursor();
	}

	// Used by "Win": lands as close to the exit as possible, so the player ends up in its trigger.
	void TeleportPlayer(Vector3 target)
	{
		if (player != null)
			TeleportPlayerNear(player, target);
	}

	// Straight onto the floor under the desk. (TeleportPlayerNear would land on the desk top:
	// the NavMesh is carved out under desks, so its floor search hits the top instead.)
	public static void HidePlayerUnder(PlayerController player, Desk desk)
	{
		Vector3 look = desk.ClosestEdgePoint(player.transform.position, 0f) - desk.FloorCenter;
		look.y = 0f;
		Quaternion rotation = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : player.transform.rotation;
		player.Teleport(desk.FloorCenter + Vector3.up * 0.05f, rotation);
	}

	void HidePlayerUnder(Desk desk)
	{
		if (player == null)
			return;
		HidePlayerUnder(player, desk);
		ClosePanelForPlay();
	}

	// Teleports the player onto open floor near target, facing it.
	// With avoid set (the object being gone to), the player always lands beside that object,
	// outside its bounds, never on or in it: starting the CharacterController inside a collider
	// (e.g. the Big Cheese's mesh collider) leaves the player stuck.
	// Returns false (and leaves the player where it is) if no free spot was found.
	public static bool TeleportPlayerNear(PlayerController player, Vector3 target, GameObject avoid = null)
	{
		Vector3 position = FindStandPosition(player, target, avoid, out bool found);
		if (!found)
		{
			Debug.LogWarning($"[Debug] No free spot found near {target}; the player wasn't moved.");
			return false;
		}

		Vector3 look = target - position;
		look.y = 0f;
		Quaternion rotation = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : player.transform.rotation;
		player.Teleport(position, rotation);
		return true;
	}

	const int SearchDirections = 16;
	const float SearchStep = 0.5f;
	const float SearchDistance = 6f;
	// Gap kept between the player's capsule and the object being gone to.
	const float AvoidGap = 0.3f;

	// Returns the player's transform position for the best free spot near target:
	// pass 1 wants a clear line of sight to target, pass 2 takes any free spot.
	// Within a ring, directions toward the player's current position come first.
	static Vector3 FindStandPosition(PlayerController player, Vector3 target, GameObject avoid, out bool found)
	{
		var cc = player.GetComponent<CharacterController>();
		float scale = player.transform.lossyScale.y;
		float radius = cc != null ? cc.radius * scale : 0.3f;
		float height = cc != null ? Mathf.Max(cc.height * scale, radius * 2f) : 1f;
		Vector3 center = cc != null ? cc.center * scale : Vector3.up * height * 0.5f;
		float skin = cc != null ? cc.skinWidth : 0.02f;
		// Offset from the feet (bottom of the capsule) to the transform position.
		Vector3 feetToPivot = -(center - Vector3.up * height * 0.5f);

		// Keep-out zone: the object's footprint grown by the player's radius and a gap.
		bool hasAvoid = TryGetBounds(avoid, out Bounds avoidBounds);
		if (hasAvoid)
			avoidBounds.Expand(new Vector3(radius + AvoidGap, 0f, radius + AvoidGap) * 2f);
		Vector3 ringCenter = hasAvoid ? new Vector3(avoidBounds.center.x, target.y, avoidBounds.center.z) : target;
		float startRadius = hasAvoid
			? Mathf.Sqrt(avoidBounds.extents.x * avoidBounds.extents.x + avoidBounds.extents.z * avoidBounds.extents.z)
			: 0f;

		// Start the rings on the side the player is coming from.
		Vector3 fromPlayer = player.transform.position - ringCenter;
		float startAngle = fromPlayer.x * fromPlayer.x + fromPlayer.z * fromPlayer.z > 0.01f
			? Mathf.Atan2(fromPlayer.z, fromPlayer.x)
			: 0f;

		int blockers = Physics.DefaultRaycastLayers & ~(1 << player.gameObject.layer);

		for (int pass = 0; pass < 2; pass++)
		{
			bool needSight = pass == 0;
			for (float r = startRadius; r <= startRadius + SearchDistance; r += SearchStep)
			{
				int directions = r < 0.01f ? 1 : SearchDirections;
				for (int i = 0; i < directions; i++)
				{
					// 0, +1, -1, +2, -2 ... steps away from the player's side.
					int step = (i + 1) / 2 * (i % 2 == 0 ? 1 : -1);
					float angle = startAngle + step * Mathf.PI * 2f / directions;
					Vector3 candidate = ringCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;

					if (!TryFindFloor(candidate, player.transform, out Vector3 floor))
						continue;
					// The NavMesh may snap the spot back toward the object.
					if (hasAvoid && FlatContains(avoidBounds, floor))
						continue;

					Vector3 pivot = floor + feetToPivot + Vector3.up * (skin + 0.05f);
					Vector3 c = pivot + center;
					float half = Mathf.Max(height * 0.5f - radius, 0f);
					if (Physics.CheckCapsule(c + Vector3.up * half, c - Vector3.up * half, radius * 0.95f,
						blockers, QueryTriggerInteraction.Ignore))
						continue;
					if (!ColumnIsClear(floor, height + 0.3f, radius, player.transform))
						continue;
					if (needSight && !HasClearLine(c, target, player.transform, avoid))
						continue;

					found = true;
					return pivot;
				}
			}
		}

		found = false;
		return player.transform.position;
	}

	// Combined bounds of the object's colliders (renderers if it has none).
	static bool TryGetBounds(GameObject go, out Bounds bounds)
	{
		bounds = default;
		if (go == null)
			return false;

		bool any = false;
		foreach (var col in go.GetComponentsInChildren<Collider>())
		{
			if (!col.enabled)
				continue;
			if (any) bounds.Encapsulate(col.bounds);
			else { bounds = col.bounds; any = true; }
		}
		if (any)
			return true;

		foreach (var rend in go.GetComponentsInChildren<Renderer>())
		{
			if (any) bounds.Encapsulate(rend.bounds);
			else { bounds = rend.bounds; any = true; }
		}
		if (!any)
			bounds = new Bounds(go.transform.position, Vector3.zero);
		return true;
	}

	static bool FlatContains(Bounds b, Vector3 p) =>
		p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z;

	// Nothing solid over the spot, up to the top of the player's capsule. CheckCapsule alone misses
	// a capsule that sits fully inside a non-convex mesh collider, so this ray also counts back faces.
	static bool ColumnIsClear(Vector3 floor, float height, float radius, Transform ignore)
	{
		bool backfaces = Physics.queriesHitBackfaces;
		Physics.queriesHitBackfaces = true;
		try
		{
			// Stop just above the floor so the floor itself doesn't count.
			const float floorClearance = 0.08f;
			Vector3 top = floor + Vector3.up * height;

			var rayHits = Physics.RaycastAll(top, Vector3.down, height - floorClearance,
				Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
			foreach (var hit in rayHits)
				if (!hit.transform.IsChildOf(ignore))
					return false;

			float sphere = radius * 0.5f;
			float length = height - sphere - floorClearance;
			if (length > 0f)
			{
				var sphereHits = Physics.SphereCastAll(top, sphere, Vector3.down, length,
					Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
				foreach (var hit in sphereHits)
					if (!hit.transform.IsChildOf(ignore))
						return false;
			}
			return true;
		}
		finally
		{
			Physics.queriesHitBackfaces = backfaces;
		}
	}

	// Line from the player's eye spot to the target that only the target itself may block.
	static bool HasClearLine(Vector3 from, Vector3 to, Transform player, GameObject target)
	{
		Vector3 delta = to - from;
		float distance = delta.magnitude;
		if (distance < 0.01f)
			return true;

		var hits = Physics.RaycastAll(from, delta / distance, distance,
			Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
		foreach (var hit in hits)
		{
			if (hit.transform.IsChildOf(player))
				continue;
			if (target != null && hit.transform.IsChildOf(target.transform))
				continue;
			return false;
		}
		return true;
	}

	// Floor under (or near) point: the NavMesh first, then a raycast down.
	static bool TryFindFloor(Vector3 point, Transform ignore, out Vector3 floor)
	{
		if (NavMesh.SamplePosition(point, out NavMeshHit navHit, 1.5f, NavMesh.AllAreas)
			&& Mathf.Abs(navHit.position.y - point.y) < 2f)
		{
			floor = navHit.position;
			return true;
		}

		var hits = Physics.RaycastAll(point + Vector3.up * 1.5f, Vector3.down, 4f,
			Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
		float best = float.MaxValue;
		floor = point;
		foreach (var hit in hits)
		{
			if (hit.transform.IsChildOf(ignore) || hit.normal.y < 0.7f || hit.distance >= best)
				continue;
			best = hit.distance;
			floor = hit.point;
		}
		return best < float.MaxValue;
	}

	static void LoadBuildScene(int buildIndex)
	{
		Time.timeScale = 1f;
		SceneManager.LoadScene(buildIndex);
	}

	// ================= GUI =================
	void EnsureStyles()
	{
		if (labelStyle != null)
			return;

		var bg = new Texture2D(1, 1);
		bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.65f));
		bg.Apply();

		labelStyle = new GUIStyle(GUI.skin.label)
		{
			alignment = TextAnchor.LowerCenter,
			fontSize = 12,
			richText = true,
			padding = new RectOffset(4, 4, 2, 2),
		};
		labelStyle.normal.background = bg;
		labelStyle.normal.textColor = Color.white;

		headerStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
		smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, richText = true, wordWrap = true };

		lineMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
		lineMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
		lineMaterial.SetFloat("_ZWrite", 0f);
		lineMaterial.SetFloat("_Cull", 0f);
	}

	void OnGUI()
	{
		if (!panelOpen && !showWorld && freeCam == null)
			return;

		EnsureStyles();
		GUI.depth = -1000;

		// World overlay first, in raw screen pixels, so the panel draws on top of it.
		GUI.matrix = Matrix4x4.identity;
		if (showWorld)
			DrawWorldOverlay();

		guiScale = Mathf.Max(1f, Screen.height / 1080f);
		GUI.matrix = Matrix4x4.Scale(new Vector3(guiScale, guiScale, 1f));

		if (freeCam != null && !panelOpen)
		{
			GUI.Label(new Rect(10f, 10f, 700f, 22f),
				$"FREE CAM  speed {freeCam.baseSpeed:0.#}   WASD/QE move | Shift fast | Alt slow | Scroll speed | T teleport player | F2 exit | F1 panel",
				labelStyle);
		}

		if (panelOpen)
		{
			float maxHeight = Screen.height / guiScale - 24f;
			windowRect.height = Mathf.Min(windowRect.height, maxHeight);
			windowRect = GUILayout.Window(0x6D6F7573, windowRect, DrawWindow, "Debug  (F1 close)",
				GUILayout.Width(windowRect.width), GUILayout.MaxHeight(maxHeight));
		}
	}

	void DrawWindow(int id)
	{
		scroll = GUILayout.BeginScrollView(scroll);

		DrawHeader();
		if (Section("Status", ref foldStatus)) DrawStatus();
		if (Section("Cheats", ref foldCheats)) DrawCheats();
		if (Section("Game flow", ref foldFlow)) DrawFlow();
		if (Section("Go to" + (freeCam != null ? " (moves free cam)" : " (moves player)"), ref foldTeleport)) DrawTeleport();
		if (Section("Cats", ref foldCats)) DrawCats();
		if (Section("Desks", ref foldDesks)) DrawDesks();
		if (Section("Time", ref foldTime)) DrawTime();
		if (Section("View", ref foldView)) DrawView();

		GUILayout.EndScrollView();
		GUI.DragWindow(new Rect(0f, 0f, 10000f, 20f));
	}

	bool Section(string title, ref bool open)
	{
		GUILayout.Space(4f);
		if (GUILayout.Button((open ? "- " : "+ ") + title, headerStyle))
			open = !open;
		return open;
	}

	void DrawHeader()
	{
		Scene scene = SceneManager.GetActiveScene();
		sb.Clear();
		sb.Append($"<b>{scene.name}</b>   FPS {fpsSmoothed:0}   time x{Time.timeScale:0.##}");
		GUILayout.Label(sb.ToString(), smallStyle);

		if (levelGenerator != null)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label($"Level seed: {levelGenerator.LastSeed}", smallStyle);
			if (GUILayout.Button("Copy", GUILayout.Width(50f)))
				GUIUtility.systemCopyBuffer = levelGenerator.LastSeed.ToString();
			GUILayout.EndHorizontal();
		}
	}

	void DrawStatus()
	{
		if (player == null)
		{
			GUILayout.Label("No player in this scene.", smallStyle);
			return;
		}

		bool escaping = escape != null && escape.IsActive;
		sb.Clear();
		sb.AppendLine(escaping ? "Phase: <color=#ff6060><b>ESCAPE</b></color>" : "Phase: <b>Heist</b>");
		if (lives != null)
			sb.AppendLine($"Lives: {lives.CurrentLives}/{lives.MaxLives}" + (lives.IsGameOver ? "  <color=#ff6060>GAME OVER</color>" : "")
				+ (DebugCheats.GodMode ? "  (god)" : ""));
		if (inventory != null)
			sb.AppendLine($"Small cheese: {inventory.smallCheeseCount}   Big Cheese: {(inventory.HasBigCheese ? "<color=#ffd040>YES</color>" : "no")}");
		if (mask != null)
			sb.Append($"Mask: {(mask.IsMasked ? "<color=#80c0ff>ON</color>" : mask.IsWanted ? $"putting on {mask.WearProgress * 100f:0}%" : "off")}");
		if (maskMeter != null)
			sb.Append($"  {maskMeter.GetMaskDurabilityNormalized() * 100f:0}%");
		sb.AppendLine();
		sb.AppendLine($"Stamina: {player.CurrentStamina:0}/{player.maxStamina:0}   {(player.IsFrozen ? "frozen (still)" : player.IsSprinting ? "sprinting" : "")}");
		Vector3 p = player.transform.position;
		sb.AppendLine($"Position: {p.x:0.0}, {p.y:0.0}, {p.z:0.0}");
		if (scent != null && scent.IsActive)
			sb.AppendLine($"Scent points: {scent.Points.Count}");
		Desk hidingUnder = Desk.Under(p);
		if (hidingUnder != null)
			sb.AppendLine($"<color=#80ff80>Hiding under a desk</color> (HP {hidingUnder.HP:0}/{hidingUnder.MaxHP:0})");
		GUILayout.Label(sb.ToString().TrimEnd(), smallStyle);
	}

	void DrawCheats()
	{
		GUILayout.BeginHorizontal();
		DebugCheats.GodMode = GUILayout.Toggle(DebugCheats.GodMode, "God mode");
		DebugCheats.Invisible = GUILayout.Toggle(DebugCheats.Invisible, "Invisible to cats");
		GUILayout.EndHorizontal();
		GUILayout.BeginHorizontal();
		DebugCheats.InfiniteMask = GUILayout.Toggle(DebugCheats.InfiniteMask, "Infinite mask");
		DebugCheats.InfiniteStamina = GUILayout.Toggle(DebugCheats.InfiniteStamina, "Infinite stamina");
		GUILayout.EndHorizontal();

		GUILayout.BeginHorizontal();
		GUI.enabled = lives != null;
		if (GUILayout.Button("Life -")) lives.DebugSetLives(lives.CurrentLives - 1);
		if (GUILayout.Button("Life +")) lives.DebugSetLives(lives.CurrentLives + 1);
		if (GUILayout.Button("Full lives")) lives.DebugSetLives(lives.MaxLives);
		GUI.enabled = maskMeter != null;
		if (GUILayout.Button("Refill mask")) maskMeter.Refill();
		GUI.enabled = mask != null;
		if (GUILayout.Button("Mask on/off")) mask.ToggleMask();
		GUI.enabled = true;
		GUILayout.EndHorizontal();
	}

	void DrawFlow()
	{
		bool hasPlayer = player != null;

		GUILayout.BeginHorizontal();
		GUI.enabled = inventory != null;
		if (GUILayout.Button("+ Small cheese")) inventory.AddSmallCheese();
		GUI.enabled = inventory != null && !inventory.HasBigCheese;
		if (GUILayout.Button("Grab Big Cheese (escape)")) GrabBigCheese();
		GUILayout.EndHorizontal();

		GUILayout.BeginHorizontal();
		GUI.enabled = hasPlayer && bossSpawner != null && boss == null;
		if (GUILayout.Button("Spawn boss now")) SpawnBossNow();
		GUI.enabled = hasPlayer && spawnManager != null;
		if (GUILayout.Button("Respawn player")) spawnManager.RespawnPlayer();
		GUILayout.EndHorizontal();

		GUILayout.BeginHorizontal();
		GUI.enabled = inventory != null && exit != null;
		if (GUILayout.Button("Win (go to exit)")) ForceWin();
		GUI.enabled = lives != null && !lives.IsGameOver;
		if (GUILayout.Button("Lose (game over)")) lives.TryCatchFatal();
		GUI.enabled = true;
		GUILayout.EndHorizontal();

		// The menu screens on their own (no win / loss happens).
		var menus = GameMenuController.Instance;
		GUILayout.BeginHorizontal();
		GUILayout.Label("Screens:", GUILayout.Width(52f));
		GUI.enabled = menus != null && menus.Current == GameMenuController.MenuScreenType.None;
		if (GUILayout.Button("Pause")) menus.Pause();
		GUI.enabled = menus != null && !menus.IsEndScreen;
		if (GUILayout.Button("Win")) menus.ShowWin();
		if (GUILayout.Button("Game over")) menus.ShowGameOver();
		GUI.enabled = true;
		GUILayout.EndHorizontal();

		GUILayout.BeginHorizontal();
		if (GUILayout.Button("Reload scene"))
		{
			Time.timeScale = 1f;
			PlayerLives.ReloadScene();
		}
		GUILayout.EndHorizontal();

		int count = SceneManager.sceneCountInBuildSettings;
		if (count > 0)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label("Load:", GUILayout.Width(36f));
			for (int i = 0; i < count; i++)
			{
				string name = System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
				if (GUILayout.Button(name))
					LoadBuildScene(i);
			}
			GUILayout.EndHorizontal();
		}
	}

	void DrawTeleport()
	{
		GUILayout.BeginHorizontal();
		GUI.enabled = bigCheese != null;
		if (GUILayout.Button("Big Cheese")) GoTo(bigCheese.transform);
		GUI.enabled = exit != null;
		if (GUILayout.Button("Exit")) GoTo(exit.transform);
		GUI.enabled = boss != null;
		if (GUILayout.Button("Boss")) GoTo(boss.transform);
		GUI.enabled = player != null && freeCam != null;
		if (GUILayout.Button("Player")) GoTo(player.transform);
		GUI.enabled = true;
		GUILayout.EndHorizontal();

		if (cats.Count > 0)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label("Cat:", GUILayout.Width(30f));
			for (int i = 0; i < cats.Count && i < 8; i++)
				if (cats[i] != null && GUILayout.Button((i + 1).ToString()))
					GoTo(cats[i].transform);
			GUILayout.EndHorizontal();
		}
	}

	void DrawCats()
	{
		bool newFreeze = GUILayout.Toggle(freezeAI, "Freeze all cat AI");
		if (newFreeze != freezeAI)
		{
			freezeAI = newFreeze;
			ApplyFreeze();
		}

		// Regular cats summary
		int idle = 0, confused = 0, chasing = 0, searching = 0, scratching = 0, other = 0;
		foreach (var cat in cats)
		{
			if (cat == null) continue;
			switch (cat.State)
			{
				case RegularCatAI.RegularCatState.Idle: idle++; break;
				case RegularCatAI.RegularCatState.Confused: confused++; break;
				case RegularCatAI.RegularCatState.Chasing: chasing++; break;
				case RegularCatAI.RegularCatState.Searching: searching++; break;
				case RegularCatAI.RegularCatState.AttackingDesk: scratching++; break;
				default: other++; break;
			}
		}
		GUILayout.Label($"Regular cats: {cats.Count}  (idle {idle}, confused {confused}, chasing {chasing}, searching {searching}, at a desk {scratching}, other {other})", smallStyle);

		GUILayout.BeginHorizontal();
		GUI.enabled = cats.Count > 0;
		if (GUILayout.Button("All chase"))
			foreach (var cat in cats) if (cat != null) cat.DebugForceChase();
		if (GUILayout.Button("Send away"))
			foreach (var cat in cats) if (cat != null) cat.LeaveLevel(5f, 8f, 0.25f, PlayerSight.DefaultBlockers);
		if (GUILayout.Button("Remove all"))
		{
			foreach (var cat in cats) if (cat != null) Destroy(cat.gameObject);
			cats.Clear();
		}
		GUI.enabled = true;
		GUILayout.EndHorizontal();

		// Boss
		if (boss == null)
		{
			GUILayout.Label("Boss: not spawned", smallStyle);
			return;
		}

		float dist = player != null ? Vector3.Distance(boss.transform.position, player.transform.position) : 0f;
		GUILayout.Label($"Boss: <b>{boss.State}</b>{(boss.IsStaring ? " (staring)" : "")}   suspicion {boss.Suspicion:0.0}/{boss.maxSuspicion:0.#}   dist {dist:0.0} m", smallStyle);

		GUILayout.BeginHorizontal();
		BossButton("Roar", BossCatAI.BossState.Roar);
		BossButton("Chase", BossCatAI.BossState.Chase);
		BossButton("Sniff", BossCatAI.BossState.Sniff);
		GUILayout.EndHorizontal();
		GUILayout.BeginHorizontal();
		BossButton("Patrol", BossCatAI.BossState.Patrol);
		BossButton("Track", BossCatAI.BossState.Track);
		BossButton("Stop", BossCatAI.BossState.Stopped);
		if (GUILayout.Button("Remove"))
		{
			Destroy(boss.gameObject);
			boss = null;
		}
		GUILayout.EndHorizontal();
	}

	void BossButton(string label, BossCatAI.BossState state)
	{
		if (GUILayout.Button(label))
			boss.DebugForceState(state);
	}

	// The desk the player is under, else the one nearest the player (or the free camera's spot).
	Desk FocusDesk()
	{
		Vector3 from = freeCam != null ? freeCam.transform.position : player != null ? player.transform.position : Vector3.zero;
		Desk under = player != null ? Desk.Under(player.transform.position) : null;
		return under != null ? under : Desk.Nearest(from);
	}

	void DrawDesks()
	{
		int intact = 0;
		foreach (var d in Desk.All)
			if (d != null && !d.IsBroken)
				intact++;

		Desk desk = FocusDesk();
		if (desk == null)
		{
			GUILayout.Label($"Desks: {intact} intact. None nearby.", smallStyle);
			return;
		}

		bool under = player != null && desk.IsUnder(player.transform.position);
		GUILayout.Label($"Desks: {intact} intact.  {(under ? "Under" : "Nearest")}: <b>{desk.name}</b>  HP {desk.HP:0}/{desk.MaxHP:0}", smallStyle);

		GUILayout.BeginHorizontal();
		GUI.enabled = player != null;
		if (GUILayout.Button("Hide under it")) HidePlayerUnder(desk);
		GUI.enabled = true;
		if (GUILayout.Button("Damage -25")) desk.Damage(25f);
		if (GUILayout.Button("Break")) desk.Break();
		GUILayout.EndHorizontal();

		GUILayout.BeginHorizontal();
		RegularCatAI nearestCat = null;
		float best = float.MaxValue;
		foreach (var cat in cats)
		{
			if (cat == null) continue;
			float d = Vector3.Distance(cat.transform.position, desk.FloorCenter);
			if (d < best) { best = d; nearestCat = cat; }
		}
		GUI.enabled = nearestCat != null;
		if (GUILayout.Button("Nearest cat scratches it")) nearestCat.DebugAttackDesk(desk);
		GUI.enabled = boss != null;
		if (GUILayout.Button("Boss slams it")) boss.DebugSlamDesk(desk);
		GUI.enabled = true;
		GUILayout.EndHorizontal();
	}

	void DrawTime()
	{
		GUILayout.BeginHorizontal();
		foreach (float scale in TimeScales)
		{
			bool current = Mathf.Approximately(Time.timeScale, scale);
			string label = scale == 0f ? "Pause" : $"x{scale:0.##}";
			if (GUILayout.Toggle(current, label, GUI.skin.button) && !current)
				Time.timeScale = scale;
		}
		GUILayout.EndHorizontal();
	}

	void DrawView()
	{
		GUILayout.BeginHorizontal();
		if (GUILayout.Button(freeCam != null ? "Exit free cam (F2)" : "Free cam (F2)"))
			ToggleFreeCam();
		showWorld = GUILayout.Toggle(showWorld, "World overlay (F3)", GUI.skin.button);
		GUILayout.EndHorizontal();

		GUILayout.BeginHorizontal();
		showLabels = GUILayout.Toggle(showLabels, "Labels");
		showVision = GUILayout.Toggle(showVision, "Vision");
		showPaths = GUILayout.Toggle(showPaths, "Paths");
		showScent = GUILayout.Toggle(showScent, "Scent");
		showMarkers = GUILayout.Toggle(showMarkers, "Objects");
		GUILayout.EndHorizontal();

		GUILayout.Label("Free cam: WASD/QE move, Shift fast, Alt slow, scroll = speed, " +
			"hold right mouse to look while this panel is open, T teleports the player to where you look.", smallStyle);
	}

	// ================= WORLD OVERLAY =================
	struct Label
	{
		public Vector3 world;
		public string text;
	}

	readonly List<Label> labels = new List<Label>();
	Camera drawCam;

	void DrawWorldOverlay()
	{
		drawCam = Camera.main;
		if (drawCam == null)
			return;

		labels.Clear();

		if (Event.current.type == EventType.Repaint)
		{
			lineMaterial.SetPass(0);
			GL.PushMatrix();
			GL.LoadPixelMatrix();
			GL.Begin(GL.LINES);

			foreach (var cat in cats)
				if (cat != null)
					DrawCat(cat.transform, cat.vision, cat.GetComponent<NavMeshAgent>(), RegularCatColor(cat.State),
						$"{cat.State}  {cat.currentStrikes}/{cat.maxStrikes}");

			if (boss != null)
				DrawCat(boss.transform, boss.vision, boss.GetComponent<NavMeshAgent>(), BossColor(boss.State),
					$"<b>BOSS</b> {boss.State}" + (boss.Suspicion > 0f ? $"  ?{boss.Suspicion:0.0}" : ""));

			if (showScent && scent != null)
				DrawScent();

			if (showMarkers)
			{
				if (bigCheese != null) DrawMarker(bigCheese.transform.position, new Color(1f, 0.85f, 0.1f), "Big Cheese");
				if (exit != null) DrawMarker(exit.transform.position, new Color(0.2f, 1f, 0.3f), "Exit");
				if (player != null && freeCam != null) DrawMarker(player.transform.position, new Color(0.3f, 0.8f, 1f), "Player");
				DrawDesksOverlay();
			}

			GL.End();
			GL.PopMatrix();
		}

		// Labels can only be drawn in OnGUI's label pass, so gather them above and draw them here.
		// (They are only collected on Repaint, which is also the only event where they're visible.)
		if (showLabels)
		{
			foreach (var label in labels)
			{
				Vector3 sp = drawCam.WorldToScreenPoint(label.world);
				if (sp.z <= 0f)
					continue;
				var content = new GUIContent(label.text);
				Vector2 size = labelStyle.CalcSize(content);
				GUI.Label(new Rect(sp.x - size.x * 0.5f, Screen.height - sp.y - size.y, size.x, size.y), content, labelStyle);
			}
		}
	}

	void DrawCat(Transform cat, VisionSensor vision, NavMeshAgent agent, Color color, string text)
	{
		if (showVision && vision != null)
		{
			Vector3 origin = vision.transform.position;
			float yaw = vision.transform.eulerAngles.y;
			DrawSector(origin, yaw, vision.viewAngle, vision.viewRadius, color);
			// Close awareness circle, open at the back.
			if (vision.awarenessRadius > 0f)
				DrawSector(origin, yaw, 360f - vision.awarenessBlindAngle, vision.awarenessRadius, new Color(1f, 0.5f, 0f));

			if (vision.CurrentTarget != null)
				Line(origin, vision.CurrentTarget.position, Color.red);
		}

		if (showPaths && agent != null && agent.isOnNavMesh && agent.hasPath)
		{
			Vector3[] corners = agent.path.corners;
			Color pathColor = new Color(0.3f, 0.9f, 1f, 0.9f);
			for (int i = 1; i < corners.Length; i++)
				Line(corners[i - 1] + Vector3.up * 0.05f, corners[i] + Vector3.up * 0.05f, pathColor);
		}

		labels.Add(new Label { world = cat.position + Vector3.up * 1.6f, text = text });
	}

	void DrawSector(Vector3 origin, float yaw, float angle, float radius, Color color)
	{
		const int segments = 20;
		Vector3 prev = origin + DirFromYaw(yaw - angle * 0.5f) * radius;
		Line(origin, prev, color);
		for (int i = 1; i <= segments; i++)
		{
			Vector3 next = origin + DirFromYaw(yaw - angle * 0.5f + angle * i / segments) * radius;
			Line(prev, next, color);
			prev = next;
		}
		Line(origin, prev, color);
	}

	void DrawScent()
	{
		var points = scent.Points;
		float lifetime = Mathf.Max(scent.Lifetime, 0.01f);
		Vector3 prev = Vector3.zero;
		for (int i = 0; i < points.Count; i++)
		{
			float freshness = 1f - Mathf.Clamp01((Time.time - points[i].time) / lifetime);
			var c = new Color(1f, 0.55f, 0.1f, 0.25f + 0.75f * freshness);
			Vector3 p = points[i].position + Vector3.up * 0.05f;
			Line(p + Vector3.left * 0.15f, p + Vector3.right * 0.15f, c);
			Line(p + Vector3.back * 0.15f, p + Vector3.forward * 0.15f, c);
			if (i > 0)
				Line(prev, p, c);
			prev = p;
		}
		if (points.Count > 0 && scent.IsActive)
			Line(prev, scent.Head + Vector3.up * 0.05f, new Color(1f, 0.55f, 0.1f, 1f));
	}

	readonly Vector3[] deskCorners = new Vector3[4];

	// Desk footprints (green = full HP, red = about to break) with their HP.
	void DrawDesksOverlay()
	{
		Vector3 playerPos = player != null ? player.transform.position : Vector3.positiveInfinity;
		foreach (var desk in Desk.All)
		{
			if (desk == null || desk.IsBroken)
				continue;

			desk.GetFootprintCorners(deskCorners);
			Color c = Color.Lerp(new Color(1f, 0.2f, 0.2f), new Color(0.3f, 1f, 0.4f), desk.Health01);
			for (int i = 0; i < 4; i++)
				Line(deskCorners[i] + Vector3.up * 0.05f, deskCorners[(i + 1) % 4] + Vector3.up * 0.05f, c);

			string text = $"Desk {desk.HP:0}/{desk.MaxHP:0}" + (desk.IsUnder(playerPos) ? "  <color=#80ff80>player under</color>" : "");
			labels.Add(new Label { world = desk.FloorCenter + Vector3.up * 1.6f, text = text });
		}
	}

	void DrawMarker(Vector3 position, Color color, string text)
	{
		Line(position, position + Vector3.up * 3f, color);
		Line(position + Vector3.left * 0.5f, position + Vector3.right * 0.5f, color);
		Line(position + Vector3.back * 0.5f, position + Vector3.forward * 0.5f, color);
		labels.Add(new Label { world = position + Vector3.up * 3.2f, text = text });
	}

	// Draws a world-space line in screen space, clipped against the camera's near plane.
	void Line(Vector3 a, Vector3 b, Color color)
	{
		Transform ct = drawCam.transform;
		float near = drawCam.nearClipPlane + 0.01f;
		float da = Vector3.Dot(a - ct.position, ct.forward);
		float db = Vector3.Dot(b - ct.position, ct.forward);
		if (da < near && db < near)
			return;
		if (da < near)
			a = Vector3.Lerp(a, b, (near - da) / (db - da));
		else if (db < near)
			b = Vector3.Lerp(b, a, (near - db) / (da - db));

		Vector3 sa = drawCam.WorldToScreenPoint(a);
		Vector3 sbp = drawCam.WorldToScreenPoint(b);
		GL.Color(color);
		GL.Vertex3(sa.x, sa.y, 0f);
		GL.Vertex3(sbp.x, sbp.y, 0f);
	}

	static Vector3 DirFromYaw(float yawDegrees)
	{
		float rad = yawDegrees * Mathf.Deg2Rad;
		return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
	}

	static Color RegularCatColor(RegularCatAI.RegularCatState state)
	{
		switch (state)
		{
			case RegularCatAI.RegularCatState.Idle: return new Color(0.4f, 1f, 0.4f, 0.8f);
			case RegularCatAI.RegularCatState.Confused: return new Color(1f, 0.9f, 0.2f, 0.9f);
			case RegularCatAI.RegularCatState.Chasing:
			case RegularCatAI.RegularCatState.Catching: return new Color(1f, 0.2f, 0.2f, 1f);
			case RegularCatAI.RegularCatState.Searching: return new Color(1f, 0.55f, 0.1f, 0.9f);
			case RegularCatAI.RegularCatState.AttackingDesk: return new Color(1f, 0.35f, 0.05f, 1f);
			default: return new Color(0.7f, 0.7f, 0.7f, 0.6f);
		}
	}

	static Color BossColor(BossCatAI.BossState state)
	{
		switch (state)
		{
			case BossCatAI.BossState.Roar:
			case BossCatAI.BossState.Chase:
			case BossCatAI.BossState.Catch:
			case BossCatAI.BossState.DeskGrowl:
			case BossCatAI.BossState.DeskWindUp:
			case BossCatAI.BossState.DeskSlam: return new Color(1f, 0.1f, 0.4f, 1f);
			case BossCatAI.BossState.Sniff:
			case BossCatAI.BossState.Track: return new Color(0.9f, 0.4f, 1f, 1f);
			case BossCatAI.BossState.Patrol: return new Color(0.6f, 0.6f, 1f, 0.9f);
			default: return new Color(0.7f, 0.7f, 0.7f, 0.6f);
		}
	}
}
