using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

// One thing on display in the showcase scene: the object itself (content), plus an optional
// label and plinth. ShowcaseSceneBuilder creates these; ShowcaseController lists them.
//
// Gameplay scripts that need a running level (cat AI, patrol, NavMeshAgent) are switched off,
// and cats play their motions through CatAnimator's preview mode instead.
public class ShowcaseExhibit : MonoBehaviour
{
	public const string LabelName = "Label";
	public const string PlinthName = "Plinth";

	public string displayName;
	public string category;
	[Tooltip("Asset path the exhibit was made from (for the info panel).")]
	public string source;
	[Tooltip("The displayed object itself (not the label or plinth). Bounds and stats come from here.")]
	public Transform content;
	[Tooltip("Prefab to rebuild the content from (Reset). Empty for exhibits that aren't prefabs.")]
	public GameObject prefab;
	[Tooltip("Where the content sits under this exhibit, for Reset.")]
	public Vector3 contentLocalPosition;
	public Quaternion contentLocalRotation = Quaternion.identity;

	public CatAnimator Cat => content != null ? content.GetComponentInChildren<CatAnimator>() : null;
	public Desk Desk => content != null ? content.GetComponentInChildren<Desk>() : null;
	public Transform Label => transform.Find(LabelName);
	public bool CanReset => prefab != null;

	// Where the cat stood before a walk-in-circle preview moved it.
	public Vector3 HomePosition { get; private set; }

	void Awake()
	{
		MakeInert(content, runtime: true);
		if (content != null)
			HomePosition = content.position;
	}

	// Switches off what needs a running level, so the exhibit only shows itself.
	public static void MakeInert(Transform root, bool runtime)
	{
		if (root == null)
			return;

		foreach (var ai in root.GetComponentsInChildren<RegularCatAI>(true)) ai.enabled = false;
		foreach (var ai in root.GetComponentsInChildren<BossCatAI>(true)) ai.enabled = false;
		foreach (var patrol in root.GetComponentsInChildren<CatPatrol>(true)) patrol.enabled = false;
		foreach (var agent in root.GetComponentsInChildren<NavMeshAgent>(true)) agent.enabled = false;
		foreach (var vision in root.GetComponentsInChildren<VisionSensor>(true)) vision.enabled = false;

		if (!runtime)
			return;
		foreach (var cat in root.GetComponentsInChildren<CatAnimator>(true))
			cat.PreviewMode = true;
		// The AI shows these by state; with it off, ShowcaseAnimation does.
		foreach (var ai in root.GetComponentsInChildren<RegularCatAI>(true))
			SetActive(false, ai.questionMarkIcon, ai.chaseIcon);
		foreach (var ai in root.GetComponentsInChildren<BossCatAI>(true))
			SetActive(false, ai.chaseIcon, ai.noseIcon, ai.suspicionIcon);
	}

	public static void SetActive(bool active, params GameObject[] objects)
	{
		foreach (var go in objects)
			if (go != null && go.activeSelf != active)
				go.SetActive(active);
	}

	// Rebuilds the content from its prefab (e.g. after a desk was broken).
	public void ResetContent()
	{
		if (prefab == null)
			return;

		// Everything but the label and plinth: the content and anything it spawned next to itself
		// (a desk's FX sibling, for one).
		for (int i = transform.childCount - 1; i >= 0; i--)
		{
			Transform child = transform.GetChild(i);
			if (child.name != LabelName && child.name != PlinthName)
				Destroy(child.gameObject);
		}

		var instance = Instantiate(prefab, transform);
		instance.name = prefab.name;
		instance.transform.SetLocalPositionAndRotation(contentLocalPosition, contentLocalRotation);
		content = instance.transform;
		MakeInert(content, runtime: true);
		HomePosition = content.position;
		stats = null;
	}

	public Bounds GetBounds()
	{
		Transform root = content != null ? content : transform;
		var bounds = new Bounds(root.position, Vector3.one * 0.5f);
		bool any = false;
		foreach (var r in root.GetComponentsInChildren<Renderer>())
		{
			if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
				continue;
			if (any) bounds.Encapsulate(r.bounds);
			else { bounds = r.bounds; any = true; }
		}
		return bounds;
	}

	string stats;

	// Text for the inspect panel.
	public string Describe()
	{
		var sb = new StringBuilder(512);
		sb.AppendLine($"<color=#9aa4b2>{category}</color>");
		if (!string.IsNullOrEmpty(source))
			sb.AppendLine($"<size=80%><color=#7d8794>{source}</color></size>");

		if (content == null)
		{
			sb.AppendLine("<color=#ff8080>Gone</color> (broken or removed). Use Reset to bring it back.");
			return sb.ToString();
		}

		Vector3 size = GetBounds().size;
		sb.AppendLine($"Size  {size.x:0.00} x {size.y:0.00} x {size.z:0.00} m");

		if (stats == null)
			stats = BuildStats();
		sb.Append(stats);

		var desk = Desk;
		if (desk != null)
			sb.AppendLine($"Desk HP  {desk.HP:0} of {desk.MaxHP:0}" + (desk.IsBroken ? "  (broken)" : ""));

		return sb.ToString().TrimEnd();
	}

	// The parts that don't change while the exhibit exists.
	string BuildStats()
	{
		var sb = new StringBuilder(256);
		int renderers = 0, triangles = 0, vertices = 0;
		var materials = new List<Material>();

		foreach (var r in content.GetComponentsInChildren<Renderer>(true))
		{
			Mesh mesh = null;
			if (r is SkinnedMeshRenderer skinned)
				mesh = skinned.sharedMesh;
			else if (r is MeshRenderer)
			{
				var filter = r.GetComponent<MeshFilter>();
				mesh = filter != null ? filter.sharedMesh : null;
			}
			if (mesh == null)
				continue;

			renderers++;
			vertices += mesh.vertexCount;
			for (int s = 0; s < mesh.subMeshCount; s++)
				if (mesh.GetTopology(s) == MeshTopology.Triangles)
					triangles += (int)(mesh.GetIndexCount(s) / 3);
			foreach (var m in r.sharedMaterials)
				if (m != null && !materials.Contains(m))
					materials.Add(m);
		}

		sb.AppendLine($"Meshes  {renderers}    Tris  {triangles:N0}    Verts  {vertices:N0}");

		if (materials.Count > 0)
		{
			sb.AppendLine($"Materials  {materials.Count}");
			for (int i = 0; i < materials.Count && i < 6; i++)
				sb.AppendLine($"  <color=#cfd6df>{materials[i].name}</color> <size=80%><color=#7d8794>{materials[i].shader.name}</color></size>");
			if (materials.Count > 6)
				sb.AppendLine($"  ... and {materials.Count - 6} more");
		}

		int lights = content.GetComponentsInChildren<Light>(true).Length;
		int colliders = content.GetComponentsInChildren<Collider>(true).Length;
		if (lights > 0 || colliders > 0)
			sb.AppendLine($"Lights  {lights}    Colliders  {colliders}");

		var scripts = new List<string>();
		foreach (var mb in content.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (mb == null)
				continue;
			string n = mb.GetType().Name;
			if (n.StartsWith("Universal") || scripts.Contains(n))
				continue;
			scripts.Add(n);
		}
		if (scripts.Count > 0)
			sb.AppendLine($"Scripts  <size=85%>{string.Join(", ", scripts)}</size>");

		return sb.ToString();
	}
}
