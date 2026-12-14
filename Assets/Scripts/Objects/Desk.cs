using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A TableA desk: a hiding spot with HP.
//   - The player can hide under it. Cats are too tall to follow: a carving NavMeshObstacle keeps
//     the NavMesh (and so every cat) out from under it.
//   - Cats break it to get at the player: regular cats scratch it (Damage) until its HP runs out,
//     the boss slams it (Break) in one hit after a warning.
//   - Damage is permanent and shows as cracks on the top and underside, plus a darker tint.
//   - A broken desk is gone for the rest of the run, together with the props on top of it.
// Desk.Under(position) tells the cats whether the player is hiding under a desk.
public class Desk : MonoBehaviour
{
	[Header("HP")]
	[SerializeField] private float maxHP = 100f;

	[Header("Hiding")]
	[Tooltip("The player counts as hidden when their feet are at least this far inside the desk's edge.")]
	[SerializeField] private float hideInset = 0.1f;
	[Tooltip("Margin around the desk carved out of the NavMesh, so cats stay out from under it.")]
	[SerializeField] private float carveMargin = 0.05f;
	[Tooltip("When the desk breaks, a player this far outside its edge is still under it (part of the mouse is under the top).")]
	[SerializeField] private float crushMargin = 0.25f;

	[Header("Damage feedback")]
	[Tooltip("Material for the crack overlay (unlit, transparent, e.g. Sprites/Default). Empty = no cracks.")]
	[SerializeField] private Material crackMaterial;
	[SerializeField] private Color crackColor = new Color(0.08f, 0.05f, 0.03f, 0.95f);
	[Tooltip("Crack stages: a few new cracks appear each time the desk loses this fraction of its HP (1 / stages).")]
	[SerializeField, Min(1)] private int crackStages = 5;
	[SerializeField, Min(1)] private int cracksPerStage = 3;
	[Tooltip("How much darker the desk is just before it breaks.")]
	[SerializeField, Range(0f, 1f)] private float damageDarken = 0.35f;
	[Tooltip("Optional authored damage art, switched on one by one as HP drops.")]
	[SerializeField] private GameObject[] damageStages;
	[Tooltip("Seconds the desk shakes when it takes a hit.")]
	[SerializeField] private float hitShakeTime = 0.15f;
	[SerializeField] private float hitShakeAmount = 0.015f;
	[Tooltip("Camera shake (degrees) for a player hiding under the desk when it takes a hit.")]
	[SerializeField] private float hitCameraShake = 0.6f;
	[SerializeField] private AudioClip hitClip;
	[SerializeField] private AudioClip breakClip;

	[Header("Break")]
	[Tooltip("Optional effect spawned where the desk was. Empty = built-in splinters and dust.")]
	[SerializeField] private GameObject breakEffectPrefab;
	[SerializeField, Min(0)] private int splinterCount = 12;
	[SerializeField] private float splinterLifetime = 3f;

	[Header("Debug")]
	[SerializeField] private bool drawGizmos = true;

	private static readonly List<Desk> all = new List<Desk>();
	public static IReadOnlyList<Desk> All => all;

	public float HP { get; private set; }
	public float MaxHP => maxHP;
	public float Health01 => maxHP > 0f ? Mathf.Clamp01(HP / maxHP) : 0f;
	public bool IsBroken { get; private set; }
	// Set when the desk breaks: was the player (any part of them) under it? Cats attacking the desk
	// catch the player when this is true, whoever broke it. Still readable after the desk is destroyed.
	public bool BrokeOnPlayer { get; private set; }

	// Footprint: a box in a yaw-only frame at the desk's pivot (local y = world height offset).
	private bool ready;
	private Vector3 origin;
	private Quaternion frame = Quaternion.identity;
	private Quaternion inverseFrame = Quaternion.identity;
	private Vector3 min, max;
	private float undersideY;

	private GameObject fxRoot;
	private Renderer[] deskRenderers;
	private Color[] baseColors;
	private MaterialPropertyBlock block;
	private PlayerController player;
	private Coroutine shakeRoutine;

	// Cracks
	private Texture2D crackTexture;
	private Color32[] crackPixels;
	private int crackWidth, crackHeight;
	private int crackStageShown;
	private System.Random crackRandom;

	private static Texture2D dustTexture;
	private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
	private static readonly int ColorId = Shader.PropertyToID("_Color");
	private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
	private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	static void ResetStatics() => all.Clear();

	void Awake()
	{
		HP = maxHP;
		block = new MaterialPropertyBlock();
	}

	void OnEnable()
	{
		if (!all.Contains(this))
			all.Add(this);
	}

	void OnDisable()
	{
		all.Remove(this);
	}

	// Start, not Awake: generated levels place the desk and bake the NavMesh first.
	void Start()
	{
		ComputeFootprint();
		CreateFx();
		CacheBaseColors();
	}

	void OnDestroy()
	{
		if (fxRoot != null)
			Destroy(fxRoot);
		if (crackTexture != null)
			Destroy(crackTexture);
	}

	// ================= QUERIES =================

	// The intact desk the position is hiding under, or null.
	public static Desk Under(Vector3 position)
	{
		for (int i = 0; i < all.Count; i++)
			if (all[i] != null && all[i].IsUnder(position))
				return all[i];
		return null;
	}

	// The closest intact desk within maxDistance (flat distance to its edge), or null.
	public static Desk Nearest(Vector3 position, float maxDistance = float.MaxValue)
	{
		Desk best = null;
		float bestDistance = maxDistance;
		foreach (var desk in all)
		{
			if (desk == null || !desk.ready || desk.IsBroken)
				continue;
			float d = desk.FlatDistanceTo(position);
			if (d <= bestDistance)
			{
				bestDistance = d;
				best = desk;
			}
		}
		return best;
	}

	// True when position (the player's feet) is under this desk.
	public bool IsUnder(Vector3 position)
	{
		if (!ready || IsBroken)
			return false;

		Vector3 l = ToLocal(position);
		return l.x > min.x + hideInset && l.x < max.x - hideInset
			&& l.z > min.z + hideInset && l.z < max.z - hideInset
			&& l.y < undersideY && l.y > min.y - 0.5f;
	}

	// Generous version of IsUnder, for when the desk comes down: any part of the player under the top.
	public bool Covers(Vector3 position)
	{
		if (!ready)
			return false;

		Vector3 l = ToLocal(position);
		return l.x > min.x - crushMargin && l.x < max.x + crushMargin
			&& l.z > min.z - crushMargin && l.z < max.z + crushMargin
			&& l.y < undersideY && l.y > min.y - 0.5f;
	}

	// Flat distance from position to the desk's footprint (0 inside it).
	public float FlatDistanceTo(Vector3 position)
	{
		if (!ready)
			return Vector3.Distance(Flat(position), Flat(transform.position));

		Vector3 l = ToLocal(position);
		float dx = Mathf.Max(min.x - l.x, 0f, l.x - max.x);
		float dz = Mathf.Max(min.z - l.z, 0f, l.z - max.z);
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	// A floor point just outside the desk's edge, on the side closest to `toward`.
	public Vector3 ClosestEdgePoint(Vector3 toward, float outside)
	{
		if (!ready)
			return transform.position;

		Vector3 l = ToLocal(toward);
		float x = Mathf.Clamp(l.x, min.x, max.x);
		float z = Mathf.Clamp(l.z, min.z, max.z);
		Vector2 normal;

		if (Mathf.Approximately(x, l.x) && Mathf.Approximately(z, l.z))
		{
			// Inside the footprint: out through the nearest side.
			float left = x - min.x, right = max.x - x, back = z - min.z, front = max.z - z;
			float smallest = Mathf.Min(Mathf.Min(left, right), Mathf.Min(back, front));
			if (smallest == left) { x = min.x; normal = Vector2.left; }
			else if (smallest == right) { x = max.x; normal = Vector2.right; }
			else if (smallest == back) { z = min.z; normal = Vector2.down; }
			else { z = max.z; normal = Vector2.up; }
		}
		else
		{
			normal = new Vector2(l.x - x, l.z - z).normalized;
		}

		return ToWorld(new Vector3(x + normal.x * outside, min.y, z + normal.y * outside));
	}

	// The middle of the desk at floor level.
	public Vector3 FloorCenter => ready
		? ToWorld(new Vector3((min.x + max.x) * 0.5f, min.y, (min.z + max.z) * 0.5f))
		: transform.position;

	// The footprint's four corners at floor level (for debug drawing).
	public void GetFootprintCorners(Vector3[] corners)
	{
		corners[0] = ToWorld(new Vector3(min.x, min.y, min.z));
		corners[1] = ToWorld(new Vector3(max.x, min.y, min.z));
		corners[2] = ToWorld(new Vector3(max.x, min.y, max.z));
		corners[3] = ToWorld(new Vector3(min.x, min.y, max.z));
	}

	// ================= DAMAGE =================

	public void Damage(float amount)
	{
		if (IsBroken || amount <= 0f)
			return;

		HP = Mathf.Max(HP - amount, 0f);
		if (HP <= 0f)
		{
			Break();
			return;
		}

		if (hitClip != null)
			AudioSource.PlayClipAtPoint(hitClip, FloorCenter + Vector3.up);

		UpdateDamageVisuals();

		if (shakeRoutine != null)
			StopCoroutine(shakeRoutine);
		shakeRoutine = StartCoroutine(HitShake());

		var p = FindPlayer();
		if (p != null && IsUnder(p.transform.position))
			p.ShakeCamera(hitCameraShake, hitShakeTime * 2f);
	}

	// Destroys the desk for good, with whatever sits on top of it.
	public void Break()
	{
		if (IsBroken)
			return;

		var p = FindPlayer();
		BrokeOnPlayer = p != null && Covers(p.transform.position);

		IsBroken = true;
		HP = 0f;
		all.Remove(this);
		Debug.Log($"[Desk] {name} broke" + (BrokeOnPlayer ? " with the player under it." : " (nobody under it)."), this);

		if (breakClip != null)
			AudioSource.PlayClipAtPoint(breakClip, FloorCenter + Vector3.up);

		if (ready)
		{
			RemovePropsOnTop();
			SpawnBreakEffect();
		}

		if (fxRoot != null)
			Destroy(fxRoot);
		Destroy(gameObject);
	}

	// ================= SETUP =================

	void ComputeFootprint()
	{
		// The model is imported rotated (-90 on X), so take the yaw from whichever local axis is level.
		Vector3 axis = Mathf.Abs(transform.right.y) < 0.7f ? transform.right : transform.forward;
		axis.y = 0f;
		if (axis.sqrMagnitude < 0.0001f)
			axis = Vector3.right;
		axis.Normalize();

		origin = transform.position;
		frame = Quaternion.LookRotation(Vector3.Cross(axis, Vector3.up), Vector3.up);
		inverseFrame = Quaternion.Inverse(frame);

		min = Vector3.positiveInfinity;
		max = Vector3.negativeInfinity;
		var pieces = new List<(Vector3 min, Vector3 max)>();
		var corners = new Vector3[8];

		foreach (var col in GetComponentsInChildren<Collider>())
		{
			if (col.isTrigger)
				continue;

			GetWorldCorners(col, corners);
			Vector3 pMin = Vector3.positiveInfinity, pMax = Vector3.negativeInfinity;
			foreach (var c in corners)
			{
				Vector3 l = ToLocal(c);
				pMin = Vector3.Min(pMin, l);
				pMax = Vector3.Max(pMax, l);
			}
			pieces.Add((pMin, pMax));
			min = Vector3.Min(min, pMin);
			max = Vector3.Max(max, pMax);
		}

		if (pieces.Count == 0)
		{
			Debug.LogWarning($"[Desk] {name} has no colliders; it can't be hidden under.", this);
			return;
		}

		// The underside of the top: the lowest bottom among the pieces that cover most of the footprint.
		float area = (max.x - min.x) * (max.z - min.z);
		undersideY = float.PositiveInfinity;
		foreach (var piece in pieces)
		{
			float pieceArea = (piece.max.x - piece.min.x) * (piece.max.z - piece.min.z);
			if (pieceArea >= area * 0.5f)
				undersideY = Mathf.Min(undersideY, piece.min.y);
		}
		if (float.IsInfinity(undersideY))
			undersideY = min.y + (max.y - min.y) * 0.9f;

		ready = true;
	}

	static void GetWorldCorners(Collider col, Vector3[] corners)
	{
		if (col is BoxCollider box)
		{
			Vector3 e = box.size * 0.5f;
			int i = 0;
			for (int x = -1; x <= 1; x += 2)
				for (int y = -1; y <= 1; y += 2)
					for (int z = -1; z <= 1; z += 2)
						corners[i++] = box.transform.TransformPoint(box.center + Vector3.Scale(e, new Vector3(x, y, z)));
			return;
		}

		Bounds b = col.bounds;
		int k = 0;
		for (int x = 0; x <= 1; x++)
			for (int y = 0; y <= 1; y++)
				for (int z = 0; z <= 1; z++)
					corners[k++] = new Vector3(x == 0 ? b.min.x : b.max.x, y == 0 ? b.min.y : b.max.y, z == 0 ? b.min.z : b.max.z);
	}

	// The NavMesh blocker and crack overlay live on an unscaled sibling: the desk itself is scaled x100.
	void CreateFx()
	{
		if (!ready)
			return;

		fxRoot = new GameObject(name + " (Desk FX)");
		fxRoot.transform.SetParent(transform.parent, false);
		fxRoot.transform.SetPositionAndRotation(origin, frame);

		Vector3 size = max - min;
		Vector3 center = (min + max) * 0.5f;

		var obstacle = fxRoot.AddComponent<NavMeshObstacle>();
		obstacle.shape = NavMeshObstacleShape.Box;
		obstacle.center = center;
		obstacle.size = new Vector3(size.x + carveMargin * 2f, size.y, size.z + carveMargin * 2f);
		obstacle.carving = true;
		obstacle.carveOnlyStationary = true;

		CreateCrackOverlay(center, size);
	}

	void CacheBaseColors()
	{
		var renderers = new List<Renderer>();
		foreach (var r in GetComponentsInChildren<Renderer>())
			if (r is MeshRenderer || r is SkinnedMeshRenderer)
				renderers.Add(r);

		deskRenderers = renderers.ToArray();
		baseColors = new Color[deskRenderers.Length];
		for (int i = 0; i < deskRenderers.Length; i++)
		{
			Material m = deskRenderers[i].sharedMaterial;
			baseColors[i] = m == null ? Color.white
				: m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId)
				: m.HasProperty(ColorId) ? m.GetColor(ColorId)
				: Color.white;
		}
	}

	// ================= DAMAGE VISUALS =================

	void UpdateDamageVisuals()
	{
		float damage = 1f - Health01;

		// Darker as it takes damage.
		if (deskRenderers != null)
		{
			float k = 1f - damageDarken * damage;
			for (int i = 0; i < deskRenderers.Length; i++)
			{
				if (deskRenderers[i] == null)
					continue;
				Color c = baseColors[i] * k;
				c.a = baseColors[i].a;
				deskRenderers[i].GetPropertyBlock(block);
				block.SetColor(BaseColorId, c);
				block.SetColor(ColorId, c);
				deskRenderers[i].SetPropertyBlock(block);
			}
		}

		// New cracks each stage (the first hit already shows some).
		int stage = Mathf.Clamp(Mathf.CeilToInt(damage * crackStages - 0.0001f), 0, crackStages);
		if (crackTexture != null && stage > crackStageShown)
		{
			for (int s = crackStageShown; s < stage; s++)
				AddCracks(cracksPerStage);
			crackStageShown = stage;
			crackTexture.SetPixels32(crackPixels);
			crackTexture.Apply(false);
		}

		// Authored damage art.
		if (damageStages != null)
			for (int i = 0; i < damageStages.Length; i++)
				if (damageStages[i] != null)
					damageStages[i].SetActive(damage >= (i + 1f) / (damageStages.Length + 1f));
	}

	IEnumerator HitShake()
	{
		Vector3 home = transform.position;
		for (float t = 0f; t < hitShakeTime; t += Time.deltaTime)
		{
			float fade = 1f - t / hitShakeTime;
			Vector2 r = Random.insideUnitCircle * hitShakeAmount * fade;
			transform.position = home + new Vector3(r.x, 0f, r.y);
			yield return null;
		}
		transform.position = home;
		shakeRoutine = null;
	}

	void CreateCrackOverlay(Vector3 center, Vector3 size)
	{
		if (crackMaterial == null)
			return;

		crackWidth = 256;
		crackHeight = Mathf.Clamp(Mathf.RoundToInt(256f * size.z / Mathf.Max(size.x, 0.01f)), 32, 512);
		crackPixels = new Color32[crackWidth * crackHeight];
		crackTexture = new Texture2D(crackWidth, crackHeight, TextureFormat.RGBA32, false)
		{
			name = name + " cracks",
			wrapMode = TextureWrapMode.Clamp,
			filterMode = FilterMode.Bilinear
		};
		crackTexture.SetPixels32(crackPixels);
		crackTexture.Apply(false);

		Vector3 p = transform.position;
		crackRandom = new System.Random(Mathf.RoundToInt(p.x * 73f) ^ Mathf.RoundToInt(p.z * 151f) ^ Random.Range(0, int.MaxValue));

		var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
		var quadScale = new Vector3(size.x * 0.97f, size.z * 0.97f, 1f);
		// Quads face -Z: +90 on X faces up (top), -90 faces down (underside, seen by a hiding player).
		CreateCrackQuad("Cracks (top)", quad, new Vector3(center.x, max.y + 0.006f, center.z), Quaternion.Euler(90f, 0f, 0f), quadScale);
		CreateCrackQuad("Cracks (underside)", quad, new Vector3(center.x, undersideY - 0.006f, center.z), Quaternion.Euler(-90f, 0f, 0f), quadScale);
	}

	void CreateCrackQuad(string quadName, Mesh mesh, Vector3 localPosition, Quaternion localRotation, Vector3 scale)
	{
		var go = new GameObject(quadName);
		go.transform.SetParent(fxRoot.transform, false);
		go.transform.localPosition = localPosition;
		go.transform.localRotation = localRotation;
		go.transform.localScale = scale;

		go.AddComponent<MeshFilter>().sharedMesh = mesh;
		var r = go.AddComponent<MeshRenderer>();
		r.sharedMaterial = crackMaterial;
		r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		r.receiveShadows = false;

		var mpb = new MaterialPropertyBlock();
		mpb.SetTexture(MainTexId, crackTexture);
		mpb.SetTexture(BaseMapId, crackTexture);
		r.SetPropertyBlock(mpb);
	}

	void AddCracks(int count)
	{
		for (int i = 0; i < count; i++)
		{
			// Cracks start near an edge or anywhere on the top, and wander inward.
			float x = Rand() * crackWidth;
			float y = Rand() * crackHeight;
			if (Rand() < 0.5f)
			{
				if (Rand() < 0.5f) x = Rand() < 0.5f ? 2f : crackWidth - 3f;
				else y = Rand() < 0.5f ? 2f : crackHeight - 3f;
			}
			float angle = Mathf.Atan2(crackHeight * 0.5f - y, crackWidth * 0.5f - x) + (Rand() - 0.5f) * 2f;
			DrawCrack(x, y, angle, 7 + (int)(Rand() * 8f), 2.4f, 0);
		}
	}

	void DrawCrack(float x, float y, float angle, int segments, float width, int depth)
	{
		float step = crackWidth * (0.025f + Rand() * 0.025f);
		for (int s = 0; s < segments; s++)
		{
			angle += (Rand() - 0.5f) * 1.1f;
			float nx = x + Mathf.Cos(angle) * step;
			float ny = y + Mathf.Sin(angle) * step;
			DrawLine(x, y, nx, ny, width);

			if (depth < 2 && Rand() < 0.3f)
				DrawCrack(nx, ny, angle + (Rand() < 0.5f ? -1f : 1f) * (0.5f + Rand() * 0.6f), segments / 2, width * 0.6f, depth + 1);

			x = nx;
			y = ny;
			width = Mathf.Max(width * 0.92f, 0.8f);
			if (x < 0f || y < 0f || x >= crackWidth || y >= crackHeight)
				return;
		}
	}

	void DrawLine(float x0, float y0, float x1, float y1, float radius)
	{
		float length = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
		int steps = Mathf.Max(1, Mathf.CeilToInt(length * 2f));
		for (int i = 0; i <= steps; i++)
		{
			float t = (float)i / steps;
			Stamp(Mathf.Lerp(x0, x1, t), Mathf.Lerp(y0, y1, t), radius);
		}
	}

	void Stamp(float cx, float cy, float radius)
	{
		int r = Mathf.CeilToInt(radius + 1f);
		int x0 = Mathf.Max(0, (int)cx - r), x1 = Mathf.Min(crackWidth - 1, (int)cx + r);
		int y0 = Mathf.Max(0, (int)cy - r), y1 = Mathf.Min(crackHeight - 1, (int)cy + r);
		byte cr = (byte)(crackColor.r * 255f), cg = (byte)(crackColor.g * 255f), cb = (byte)(crackColor.b * 255f);

		for (int y = y0; y <= y1; y++)
		{
			for (int x = x0; x <= x1; x++)
			{
				float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
				float a = Mathf.Clamp01(radius * 0.5f - d + 0.5f) * crackColor.a;
				if (a <= 0f)
					continue;
				int i = y * crackWidth + x;
				byte alpha = (byte)(a * 255f);
				if (alpha > crackPixels[i].a)
					crackPixels[i] = new Color32(cr, cg, cb, alpha);
			}
		}
	}

	float Rand() => (float)crackRandom.NextDouble();

	// ================= BREAK =================

	// Removes whatever rests on the desk top. Pickups (cheese) aren't destroyed: they drop to the floor.
	void RemovePropsOnTop()
	{
		float topY = origin.y + max.y;
		float floorY = origin.y + min.y;
		var toRemove = new HashSet<Transform>();
		var toDrop = new HashSet<Transform>();

		foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
		{
			if (r == null || r.transform.IsChildOf(transform) || (fxRoot != null && r.transform.IsChildOf(fxRoot.transform)))
				continue;
			if (!RestsOnTop(r.bounds, topY) || IsProtected(r.transform))
				continue;

			var interactable = r.GetComponentInParent<IInteractable>();
			if (interactable != null)
			{
				toDrop.Add(((Component)interactable).transform);
				continue;
			}

			// Climb to the biggest parent that still sits entirely on this desk (one prop, not its container).
			Transform root = r.transform;
			while (root.parent != null && root.parent != transform.parent && AllOnTop(root.parent, topY))
				root = root.parent;
			toRemove.Add(root);
		}

		foreach (var t in toRemove)
			if (t != null)
				Destroy(t.gameObject);

		foreach (var t in toDrop)
			if (t != null)
				DropToFloor(t, floorY);
	}

	bool RestsOnTop(Bounds b, float topY)
	{
		if (b.min.y < topY - 0.15f || b.min.y > topY + 0.5f)
			return false;
		Vector3 l = ToLocal(b.center);
		return l.x >= min.x && l.x <= max.x && l.z >= min.z && l.z <= max.z;
	}

	bool AllOnTop(Transform t, float topY)
	{
		if (IsProtected(t))
			return false;
		var renderers = t.GetComponentsInChildren<Renderer>();
		if (renderers.Length == 0)
			return false;
		foreach (var r in renderers)
			if (!RestsOnTop(r.bounds, topY))
				return false;
		return true;
	}

	static bool IsProtected(Transform t)
	{
		return t.GetComponentInParent<PlayerController>() != null
			|| t.GetComponentInParent<NavMeshAgent>() != null
			|| t.GetComponentInParent<ExtractionPoint>() != null
			|| t.GetComponentInChildren<PlayerController>() != null
			|| t.GetComponentInChildren<NavMeshAgent>() != null;
	}

	static void DropToFloor(Transform t, float floorY)
	{
		// A floating pickup: measure where it really rests, not where it bobs to.
		if (t.TryGetComponent(out PickupHighlight highlight))
		{
			highlight.ClearOffset();
			Physics.SyncTransforms(); // collider bounds lag behind a moved transform until physics syncs
		}

		// Colliders give the physical shape; renderers can include effects (e.g. a glow halo).
		Bounds b;
		if (!TryGetBounds(t.GetComponentsInChildren<Collider>(), out b)
			&& !TryGetBounds(t.GetComponentsInChildren<Renderer>(), out b))
			return;
		t.position += Vector3.up * (floorY - b.min.y);
	}

	static bool TryGetBounds(Collider[] colliders, out Bounds bounds)
	{
		bounds = default;
		bool any = false;
		foreach (var c in colliders)
		{
			if (c == null || !c.enabled)
				continue;
			if (any) bounds.Encapsulate(c.bounds);
			else { bounds = c.bounds; any = true; }
		}
		return any;
	}

	static bool TryGetBounds(Renderer[] renderers, out Bounds bounds)
	{
		bounds = default;
		bool any = false;
		foreach (var r in renderers)
		{
			if (r == null)
				continue;
			if (any) bounds.Encapsulate(r.bounds);
			else { bounds = r.bounds; any = true; }
		}
		return any;
	}

	void SpawnBreakEffect()
	{
		Vector3 center = FloorCenter;
		Vector3 size = max - min;

		if (breakEffectPrefab != null)
		{
			Instantiate(breakEffectPrefab, center, frame);
			return;
		}

		SpawnSplinters(size);
		SpawnDust(center, size);
	}

	void SpawnSplinters(Vector3 size)
	{
		Material material = deskRenderers != null && deskRenderers.Length > 0 && deskRenderers[0] != null
			? deskRenderers[0].sharedMaterial : null;
		var playerCollider = FindPlayer() != null ? FindPlayer().GetComponent<CharacterController>() : null;
		float topY = undersideY + (max.y - undersideY) * 0.5f;

		for (int i = 0; i < splinterCount; i++)
		{
			var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
			go.name = "Desk splinter";
			go.layer = 2; // Ignore Raycast: never blocks vision or interaction
			go.transform.position = ToWorld(new Vector3(
				Random.Range(min.x, max.x), Random.Range(topY - 0.05f, topY + 0.05f), Random.Range(min.z, max.z)));
			go.transform.rotation = frame * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
			go.transform.localScale = new Vector3(Random.Range(0.2f, 0.6f), Random.Range(0.04f, 0.09f), Random.Range(0.06f, 0.18f)) * Mathf.Clamp(size.x / 5f, 0.5f, 1.5f);

			var r = go.GetComponent<MeshRenderer>();
			if (material != null)
				r.sharedMaterial = material;
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

			var col = go.GetComponent<Collider>();
			if (playerCollider != null)
				Physics.IgnoreCollision(col, playerCollider);

			var body = go.AddComponent<Rigidbody>();
			body.mass = 0.3f;
			Vector3 outward = go.transform.position - FloorCenter;
			outward.y = 0f;
			body.linearVelocity = outward.normalized * Random.Range(1f, 3f) + Vector3.up * Random.Range(1.5f, 3.5f);
			body.angularVelocity = Random.insideUnitSphere * 10f;

			Destroy(go, splinterLifetime * Random.Range(0.8f, 1.2f));
		}
	}

	void SpawnDust(Vector3 center, Vector3 size)
	{
		if (crackMaterial == null)
			return;

		var go = new GameObject("Desk dust");
		go.transform.SetPositionAndRotation(center + Vector3.up * 0.2f, frame);

		var ps = go.AddComponent<ParticleSystem>();
		ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

		var main = ps.main;
		main.duration = 1f;
		main.loop = false;
		main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
		main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.6f);
		main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
		main.startColor = new Color(0.72f, 0.66f, 0.58f, 0.55f);
		main.gravityModifier = -0.03f;
		main.simulationSpace = ParticleSystemSimulationSpace.World;
		main.maxParticles = 60;

		var emission = ps.emission;
		emission.rateOverTime = 0f;
		emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 40) });

		var shape = ps.shape;
		shape.shapeType = ParticleSystemShapeType.Box;
		shape.scale = new Vector3(size.x, 0.3f, size.z);

		var colorOverLifetime = ps.colorOverLifetime;
		colorOverLifetime.enabled = true;
		var gradient = new Gradient();
		gradient.SetKeys(
			new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
			new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
		colorOverLifetime.color = gradient;

		var sizeOverLifetime = ps.sizeOverLifetime;
		sizeOverLifetime.enabled = true;
		sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));

		var psRenderer = go.GetComponent<ParticleSystemRenderer>();
		var dustMaterial = new Material(crackMaterial) { mainTexture = DustTexture() };
		psRenderer.sharedMaterial = dustMaterial;
		psRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

		ps.Play();
		Destroy(go, 3f);
		Destroy(dustMaterial, 3f);
	}

	static Texture2D DustTexture()
	{
		if (dustTexture != null)
			return dustTexture;

		const int size = 32;
		dustTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Desk dust", wrapMode = TextureWrapMode.Clamp };
		var pixels = new Color32[size * size];
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
				float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
				pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
			}
		}
		dustTexture.SetPixels32(pixels);
		dustTexture.Apply(false);
		return dustTexture;
	}

	// ================= HELPERS =================

	PlayerController FindPlayer()
	{
		if (player == null)
			player = FindAnyObjectByType<PlayerController>();
		return player;
	}

	Vector3 ToLocal(Vector3 world) => inverseFrame * (world - origin);
	Vector3 ToWorld(Vector3 local) => origin + frame * local;

	static Vector3 Flat(Vector3 v)
	{
		v.y = 0f;
		return v;
	}

	void OnDrawGizmosSelected()
	{
		if (!drawGizmos || !ready)
			return;

		Gizmos.matrix = Matrix4x4.TRS(origin, frame, Vector3.one);
		Gizmos.color = new Color(1f, 0.6f, 0.1f);
		Vector3 underMin = new Vector3(min.x + hideInset, min.y, min.z + hideInset);
		Vector3 underMax = new Vector3(max.x - hideInset, undersideY, max.z - hideInset);
		Gizmos.DrawWireCube((underMin + underMax) * 0.5f, underMax - underMin);
	}
}
