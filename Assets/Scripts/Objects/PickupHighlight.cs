using UnityEngine;

// Makes a pickup easy to spot: it spins, floats up and down, and glows (pulsing emission,
// a soft halo that always faces the camera, and a small warm light).
//
// The whole pickup moves, collider included, so the interaction raycast hits what the player sees.
// The motion is applied on top of the current position each frame, so anything else that moves the
// pickup (a spawner, a desk dropping it to the floor) still works.
[DisallowMultipleComponent]
public class PickupHighlight : MonoBehaviour
{
	[Header("Spin")]
	[Tooltip("Degrees per second around the vertical axis.")]
	public float spinSpeed = 70f;

	[Header("Float")]
	[Tooltip("How high above where it was placed it hovers (m).")]
	public float hoverHeight = 0.08f;
	[Tooltip("Up and down distance around the hover height (m).")]
	public float bobHeight = 0.05f;
	[Tooltip("Up-down cycles per second.")]
	public float bobFrequency = 0.5f;

	[Header("Glow")]
	public Color glowColor = new Color(1f, 0.78f, 0.25f);
	[Tooltip("Renderers whose emission pulses. Their material needs Emission turned on (SmallCheese_Glow does). Empty = every mesh renderer under this object.")]
	public Renderer[] glowRenderers;
	[Tooltip("Emission strength at the dim and bright ends of the pulse.")]
	public float emissionMin = 0.25f;
	public float emissionMax = 0.75f;
	[Tooltip("Glow pulses per second.")]
	public float pulseFrequency = 0.7f;

	[Header("Halo")]
	[Tooltip("Additive material for the soft halo around the pickup. Empty = no halo.")]
	public Material haloMaterial;
	[Tooltip("Width of the halo (m).")]
	public float haloSize = 1f;
	[Tooltip("Halo opacity at the dim and bright ends of the pulse.")]
	public float haloAlphaMin = 0.35f;
	public float haloAlphaMax = 0.6f;

	[Header("Light")]
	public bool addLight = true;
	public float lightRange = 1.6f;
	[Tooltip("Light intensity at the dim and bright ends of the pulse.")]
	public float lightIntensityMin = 0.5f;
	public float lightIntensityMax = 1f;

	static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
	static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
	static Mesh quadMesh;

	Vector3 appliedOffset;
	float phase;
	Vector3 localCenter;
	MaterialPropertyBlock block;
	Transform halo;
	Renderer haloRenderer;
	Light glowLight;

	void Awake()
	{
		// A moving collider should sit on a (kinematic) rigidbody.
		if (GetComponent<Collider>() != null && GetComponent<Rigidbody>() == null)
		{
			var body = gameObject.AddComponent<Rigidbody>();
			body.isKinematic = true;
			body.useGravity = false;
		}
	}

	void Start()
	{
		phase = Random.value * 10f;
		block = new MaterialPropertyBlock();

		if (glowRenderers == null || glowRenderers.Length == 0)
			glowRenderers = GetComponentsInChildren<MeshRenderer>();

		// Centre of the visible model, before the first offset is applied.
		Bounds bounds = new Bounds(transform.position, Vector3.zero);
		bool any = false;
		foreach (var r in glowRenderers)
		{
			if (r == null || !r.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
				continue;
			if (any) bounds.Encapsulate(r.bounds);
			else { bounds = r.bounds; any = true; }
		}
		localCenter = transform.InverseTransformPoint(bounds.center);

		CreateHalo();
		CreateLight();
	}

	void Update()
	{
		float t = Time.time + phase;

		// Float: undo last frame's offset, apply this frame's.
		Vector3 offset = Vector3.up * (hoverHeight + Mathf.Sin(t * bobFrequency * 2f * Mathf.PI) * bobHeight);
		transform.position += offset - appliedOffset;
		appliedOffset = offset;

		// Spin around world up.
		transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);

		// Glow pulse, 0..1.
		float pulse = 0.5f + 0.5f * Mathf.Sin(t * pulseFrequency * 2f * Mathf.PI);

		Color emission = glowColor * Mathf.Lerp(emissionMin, emissionMax, pulse);
		foreach (var r in glowRenderers)
		{
			if (r == null)
				continue;
			r.GetPropertyBlock(block);
			block.SetColor(EmissionColorId, emission);
			r.SetPropertyBlock(block);
		}

		if (haloRenderer != null)
		{
			Color c = glowColor;
			c.a = Mathf.Lerp(haloAlphaMin, haloAlphaMax, pulse);
			haloRenderer.GetPropertyBlock(block);
			block.SetColor(BaseColorId, c);
			haloRenderer.SetPropertyBlock(block);
		}

		if (glowLight != null)
			glowLight.intensity = Mathf.Lerp(lightIntensityMin, lightIntensityMax, pulse);
	}

	void LateUpdate()
	{
		// Halo faces the camera, sitting just behind the model so the model stays crisp in front of it.
		Camera cam = Camera.main;
		if (halo == null || cam == null)
			return;
		Vector3 center = transform.TransformPoint(localCenter);
		halo.SetPositionAndRotation(center + cam.transform.forward * 0.12f, cam.transform.rotation);
	}

	void OnDisable()
	{
		// Leave the object where it really is (without the float offset).
		ClearOffset();
	}

	// Removes the float offset right now (the next frame puts it back). Desk uses this before
	// dropping a pickup to the floor, so the drop measures the pickup's real resting position.
	public void ClearOffset()
	{
		transform.position -= appliedOffset;
		appliedOffset = Vector3.zero;
	}

	void CreateHalo()
	{
		if (haloMaterial == null)
			return;

		var go = new GameObject("Glow Halo");
		go.layer = gameObject.layer;
		halo = go.transform;
		halo.SetParent(transform, false);
		halo.localScale = Vector3.one * haloSize / Mathf.Max(0.0001f, transform.lossyScale.x);

		go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
		var mr = go.AddComponent<MeshRenderer>();
		mr.sharedMaterial = haloMaterial;
		mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		mr.receiveShadows = false;
		mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
		mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
		haloRenderer = mr;
	}

	void CreateLight()
	{
		if (!addLight)
			return;
		var go = new GameObject("Glow Light");
		go.transform.SetParent(transform, false);
		go.transform.localPosition = localCenter;
		glowLight = go.AddComponent<Light>();
		glowLight.type = LightType.Point;
		glowLight.color = glowColor;
		glowLight.range = lightRange;
		glowLight.intensity = lightIntensityMin;
		glowLight.shadows = LightShadows.None;
	}

	// A unit quad facing -Z (towards a camera whose rotation it copies).
	static Mesh QuadMesh()
	{
		if (quadMesh != null)
			return quadMesh;
		quadMesh = new Mesh { name = "Pickup Halo Quad" };
		quadMesh.vertices = new[]
		{
			new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
			new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
		};
		quadMesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
		quadMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white }; // particle shaders multiply by vertex color
		quadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
		quadMesh.RecalculateNormals();
		quadMesh.RecalculateBounds();
		return quadMesh;
	}
}
