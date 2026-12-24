using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Gives the boss model bones. CatBoss_001_SM.fbx is a plain T-pose mesh, so this computes skin
// weights from where each vertex sits, saves the skinned copy as CatBoss_001_Rigged.asset, and
// puts it with its bones into the Boss prefab.
//
// Run it again (Tools > Cats > Rebuild Boss Rig) after re-exporting the boss model. If its
// proportions changed, move the joints below first. An authored rig can replace all of this:
// with Mixamo bone names, BossCatAnimator works on it unchanged.
public static class BossRigBuilder
{
	const string ModelPath = "Assets/Model/CatBoss_001_SM.fbx";
	const string MeshPath = "Assets/Model/CatBoss_001_Rigged.asset";
	const string PrefabPath = "Assets/Prefab/Boss.prefab";
	const string RigName = "CatBoss_Rig";

	enum Bone
	{
		Hips, Spine, Spine2, Head,
		LeftArm, LeftForeArm, LeftHand,
		RightArm, RightForeArm, RightHand,
		LeftUpLeg, LeftLeg, LeftFoot,
		RightUpLeg, RightLeg, RightFoot,
		Tail1, Tail2, Tail3, Tail4
	}

	// Joint positions in model space (metres). Left is -X; the right side is mirrored.
	static readonly (Bone bone, Bone parent, Vector3 position)[] Joints =
	{
		(Bone.Hips, Bone.Hips, new Vector3(0f, 0.62f, 0f)),
		(Bone.Spine, Bone.Hips, new Vector3(0f, 0.82f, 0f)),
		(Bone.Spine2, Bone.Spine, new Vector3(0f, 1.15f, 0f)),
		(Bone.Head, Bone.Spine2, new Vector3(0f, 1.2f, 0.66f)),
		(Bone.LeftArm, Bone.Spine2, new Vector3(-0.86f, 1.36f, 0f)),
		(Bone.LeftForeArm, Bone.LeftArm, new Vector3(-1.35f, 1.23f, 0.03f)),
		(Bone.LeftHand, Bone.LeftForeArm, new Vector3(-1.83f, 1.08f, 0.06f)),
		(Bone.RightArm, Bone.Spine2, new Vector3(0.86f, 1.36f, 0f)),
		(Bone.RightForeArm, Bone.RightArm, new Vector3(1.35f, 1.23f, 0.03f)),
		(Bone.RightHand, Bone.RightForeArm, new Vector3(1.83f, 1.08f, 0.06f)),
		(Bone.LeftUpLeg, Bone.Hips, new Vector3(-0.5f, 0.58f, 0f)),
		(Bone.LeftLeg, Bone.LeftUpLeg, new Vector3(-0.52f, 0.32f, 0.06f)),
		(Bone.LeftFoot, Bone.LeftLeg, new Vector3(-0.53f, 0.08f, 0f)),
		(Bone.RightUpLeg, Bone.Hips, new Vector3(0.5f, 0.58f, 0f)),
		(Bone.RightLeg, Bone.RightUpLeg, new Vector3(0.52f, 0.32f, 0.06f)),
		(Bone.RightFoot, Bone.RightLeg, new Vector3(0.53f, 0.08f, 0f)),
		(Bone.Tail1, Bone.Hips, new Vector3(0f, 0.5f, -0.58f)),
		(Bone.Tail2, Bone.Tail1, new Vector3(0f, 0.42f, -0.76f)),
		(Bone.Tail3, Bone.Tail2, new Vector3(0f, 0.32f, -0.93f)),
		(Bone.Tail4, Bone.Tail3, new Vector3(0f, 0.27f, -1.1f)),
	};

	[MenuItem("Tools/Cats/Rebuild Boss Rig")]
	public static void Build()
	{
		var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
		var filter = source != null ? source.GetComponentInChildren<MeshFilter>() : null;
		if (filter == null)
		{
			Debug.LogError($"[BossRigBuilder] No mesh found in {ModelPath}.");
			return;
		}

		// The mesh as it stands in the model (the FBX may carry its own rotation or scale).
		Matrix4x4 toModel = source.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
		Mesh mesh = SaveMesh(BuildMesh(filter.sharedMesh, toModel));
		UpdatePrefab(mesh, filter.GetComponent<MeshRenderer>().sharedMaterials);
		Debug.Log($"[BossRigBuilder] Rigged {ModelPath}: {mesh.vertexCount} vertices, {Joints.Length} bones.");
	}

	// ================= MESH =================
	static Mesh BuildMesh(Mesh source, Matrix4x4 toModel)
	{
		var mesh = new Mesh { name = "CatBoss_001_Rigged", indexFormat = source.indexFormat };

		// The FBX isn't imported as readable; MeshData still gives the editor access.
		using (var array = MeshUtility.AcquireReadOnlyMeshData(source))
		{
			Mesh.MeshData data = array[0];
			var vertices = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
			var normals = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
			data.GetVertices(vertices);
			data.GetNormals(normals);

			var positions = vertices.Select(v => toModel.MultiplyPoint3x4(v)).ToArray();
			mesh.SetVertices(positions);
			mesh.SetNormals(normals.Select(n => toModel.MultiplyVector(n).normalized).ToArray());

			if (data.HasVertexAttribute(VertexAttribute.TexCoord0))
			{
				var uv = new NativeArray<Vector2>(data.vertexCount, Allocator.Temp);
				data.GetUVs(0, uv);
				mesh.SetUVs(0, uv);
			}

			mesh.subMeshCount = data.subMeshCount;
			for (int s = 0; s < data.subMeshCount; s++)
			{
				var indices = new NativeArray<int>(data.GetSubMesh(s).indexCount, Allocator.Temp);
				data.GetIndices(indices, s);
				mesh.SetIndices(indices, MeshTopology.Triangles, s);
			}

			mesh.boneWeights = ComputeWeights(positions, mesh.triangles);
		}

		mesh.bindposes = Joints.Select(j => Matrix4x4.Translate(-j.position)).ToArray();
		mesh.RecalculateTangents();

		// Room for raised arms and the jump, so the boss isn't culled while still partly in view.
		mesh.RecalculateBounds();
		Bounds bounds = mesh.bounds;
		bounds.Expand(new Vector3(0.3f, 2f, 1.6f));
		mesh.bounds = bounds;
		return mesh;
	}

	static Mesh SaveMesh(Mesh mesh)
	{
		var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
		if (existing == null)
		{
			AssetDatabase.CreateAsset(mesh, MeshPath);
			return mesh;
		}

		// Overwrite in place, so the prefab's reference stays valid.
		EditorUtility.CopySerialized(mesh, existing);
		AssetDatabase.SaveAssetIfDirty(existing);
		return existing;
	}

	// ================= WEIGHTS =================
	static BoneWeight[] ComputeWeights(Vector3[] v, int[] triangles)
	{
		int[] part = FindParts(v, triangles);
		var partBounds = new Dictionary<int, Bounds>();
		var partSize = new Dictionary<int, int>();
		for (int i = 0; i < v.Length; i++)
		{
			if (!partBounds.TryGetValue(part[i], out Bounds b))
				b = new Bounds(v[i], Vector3.zero);
			b.Encapsulate(v[i]);
			partBounds[part[i]] = b;
			partSize[part[i]] = partSize.TryGetValue(part[i], out int n) ? n + 1 : 1;
		}
		int bodyPart = partSize.OrderByDescending(p => p.Value).First().Key;

		var weights = new BoneWeight[v.Length];
		var w = new float[Joints.Length];
		for (int i = 0; i < v.Length; i++)
		{
			System.Array.Clear(w, 0, w.Length);
			if (part[i] == bodyPart)
				WeighBody(v[i], w);
			else
				WeighAccessory(v[i], partBounds[part[i]], w);
			weights[i] = Pack(w);
		}
		return weights;
	}

	// Separate pieces: the cleaver, the chef's hat, the apron and its bow.
	static void WeighAccessory(Vector3 v, Bounds bounds, float[] w)
	{
		if (Mathf.Abs(bounds.center.x) > 1.6f)
			Add(w, bounds.center.x < 0f ? Bone.LeftHand : Bone.RightHand, 1f);
		else if (bounds.min.z > 0.6f && bounds.min.y > 1f)
			Add(w, Bone.Head, 1f);
		else if (bounds.size.x > 1f)
		{
			// The apron hangs from the waist: its lower edge gives way to the thighs a little.
			float thigh = 0.35f * Ramp(v.y, 0.5f, 0.3f);
			float right = Ramp(v.x, -0.4f, 0.4f);
			Add(w, Bone.Hips, 1f - thigh);
			Add(w, Bone.LeftUpLeg, thigh * (1f - right));
			Add(w, Bone.RightUpLeg, thigh * right);
		}
		else
			Add(w, Bone.Hips, 1f);
	}

	static void WeighBody(Vector3 v, float[] w)
	{
		float side = Mathf.Abs(v.x);
		bool right = v.x > 0f;
		float rest = 1f;

		// Arms: along the arm, fading into the chest over the shoulder.
		float arm = v.y > 0.7f ? Ramp(side, 0.78f, 1.02f) : 0f;
		if (arm > 0f)
		{
			float fore = Ramp(side, 1.22f, 1.48f);
			float hand = Ramp(side, 1.78f, 1.88f);
			Add(w, right ? Bone.RightArm : Bone.LeftArm, rest * arm * (1f - fore));
			Add(w, right ? Bone.RightForeArm : Bone.LeftForeArm, rest * arm * fore * (1f - hand));
			Add(w, right ? Bone.RightHand : Bone.LeftHand, rest * arm * fore * hand);
			rest *= 1f - arm;
		}

		// Head: everything that sticks out of the front of the chest.
		float head = side < 0.32f && v.y > 0.98f && v.y < 1.6f ? Ramp(v.z, 0.68f, 0.74f) : 0f;
		Add(w, Bone.Head, rest * head);
		rest *= 1f - head;

		// Tail: behind the body, below the waist.
		float tail = v.y < 0.64f && side < 0.25f ? Ramp(v.z, -0.52f, -0.66f) : 0f;
		if (tail > 0f)
		{
			float s = Mathf.InverseLerp(-0.6f, -1.15f, v.z) * 3f; // 0..3 along the four bones
			int first = Mathf.Min((int)s, 2);
			Add(w, Bone.Tail1 + first, rest * tail * (1f - (s - first)));
			Add(w, Bone.Tail1 + first + 1, rest * tail * (s - first));
			rest *= 1f - tail;
		}

		// Legs: fading into the hips toward the waist and toward the middle.
		float leg = Ramp(v.y, 0.62f, 0.34f) * Ramp(side, 0.08f, 0.3f);
		if (leg > 0f)
		{
			float shin = Ramp(v.y, 0.4f, 0.24f);
			float foot = Ramp(v.y, 0.16f, 0.09f);
			Add(w, right ? Bone.RightUpLeg : Bone.LeftUpLeg, rest * leg * (1f - shin));
			Add(w, right ? Bone.RightLeg : Bone.LeftLeg, rest * leg * shin * (1f - foot));
			Add(w, right ? Bone.RightFoot : Bone.LeftFoot, rest * leg * shin * foot);
			rest *= 1f - leg;
		}

		// Torso.
		float spine = Ramp(v.y, 0.66f, 0.98f);
		float chest = Ramp(v.y, 0.95f, 1.35f);
		Add(w, Bone.Hips, rest * (1f - spine));
		Add(w, Bone.Spine, rest * spine * (1f - chest));
		Add(w, Bone.Spine2, rest * spine * chest);
	}

	static void Add(float[] w, Bone bone, float amount) => w[(int)bone] += amount;

	// 0 at from, 1 at to (either way round), eased.
	static float Ramp(float x, float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, x));

	static BoneWeight Pack(float[] w)
	{
		int[] top = Enumerable.Range(0, w.Length).OrderByDescending(i => w[i]).Take(4).ToArray();
		float sum = top.Sum(i => w[i]);
		return new BoneWeight
		{
			boneIndex0 = top[0], weight0 = w[top[0]] / sum,
			boneIndex1 = top[1], weight1 = w[top[1]] / sum,
			boneIndex2 = top[2], weight2 = w[top[2]] / sum,
			boneIndex3 = top[3], weight3 = w[top[3]] / sum
		};
	}

	// Labels each vertex with the connected piece it belongs to (seams are joined by position).
	static int[] FindParts(Vector3[] v, int[] triangles)
	{
		int[] parent = Enumerable.Range(0, v.Length).ToArray();
		int Find(int a)
		{
			while (parent[a] != a)
				a = parent[a] = parent[parent[a]];
			return a;
		}

		var seen = new Dictionary<Vector3Int, int>();
		for (int i = 0; i < v.Length; i++)
		{
			Vector3Int key = Vector3Int.RoundToInt(v[i] * 10000f);
			if (seen.TryGetValue(key, out int other))
				parent[Find(i)] = Find(other);
			else
				seen[key] = i;
		}
		for (int i = 0; i < triangles.Length; i += 3)
		{
			parent[Find(triangles[i])] = Find(triangles[i + 1]);
			parent[Find(triangles[i + 1])] = Find(triangles[i + 2]);
		}
		return Enumerable.Range(0, v.Length).Select(Find).ToArray();
	}

	// ================= PREFAB =================
	static void UpdatePrefab(Mesh mesh, Material[] materials)
	{
		GameObject prefab = PrefabUtility.LoadPrefabContents(PrefabPath);
		try
		{
			// The rig replaces the plain model (and any earlier rig), keeping its place and materials.
			Transform old = prefab.transform.Find(RigName);
			if (old == null)
				old = prefab.transform.Find(Path.GetFileNameWithoutExtension(ModelPath));

			var rig = new GameObject(RigName).transform;
			rig.SetParent(prefab.transform, false);
			if (old != null)
			{
				rig.SetLocalPositionAndRotation(old.localPosition, old.localRotation);
				rig.localScale = old.localScale;
				rig.gameObject.layer = old.gameObject.layer;
				rig.SetSiblingIndex(old.GetSiblingIndex());
				var oldRenderer = old.GetComponentInChildren<Renderer>();
				if (oldRenderer != null)
					materials = oldRenderer.sharedMaterials;
				Object.DestroyImmediate(old.gameObject);
			}

			var bones = new Transform[Joints.Length];
			foreach (var joint in Joints)
			{
				var bone = new GameObject("mixamorig:" + joint.bone).transform;
				bones[(int)joint.bone] = bone;
				bool isRoot = joint.bone == joint.parent;
				bone.SetParent(isRoot ? rig : bones[(int)joint.parent], false);
				bone.localPosition = isRoot ? joint.position : joint.position - Position(joint.parent);
				bone.gameObject.layer = rig.gameObject.layer;
			}

			var body = new GameObject("CatBoss_Body");
			body.layer = rig.gameObject.layer;
			body.transform.SetParent(rig, false);
			var renderer = body.AddComponent<SkinnedMeshRenderer>();
			renderer.sharedMesh = mesh;
			renderer.bones = bones;
			renderer.sharedMaterials = materials;
			renderer.localBounds = mesh.bounds;

			var animator = prefab.GetComponent<BossCatAnimator>();
			if (animator == null)
				animator = prefab.AddComponent<BossCatAnimator>();
			animator.model = rig;

			PrefabUtility.SaveAsPrefabAsset(prefab, PrefabPath);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(prefab);
		}
	}

	static Vector3 Position(Bone bone) => Joints.First(j => j.bone == bone).position;
}
