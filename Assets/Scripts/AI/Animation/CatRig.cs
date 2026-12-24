using System.Collections.Generic;
using UnityEngine;

// The bones of one cat, and the code that puts a CatPose on them.
// Bones are found by their Mixamo names. The boss's generated rig (BossRigBuilder) uses the same
// names, and so would an authored Mixamo rig, so either can be dropped in without code changes.
// Missing bones are skipped.
public class CatRig
{
	class Arm
	{
		public Transform upper, fore, hand;
		public Quaternion upperRest, foreRest, handRest; // in model space
		public Vector3 upperDir, foreDir;                // rest directions, in model space
		public float side;                               // -1 left, 1 right
	}

	class Leg
	{
		public Transform upper, lower, foot;
		public Vector3 footRest;        // in model space
		public Quaternion footRestRot;
	}

	readonly Transform root;
	readonly Vector3 rootScale;

	readonly Transform[] bones;
	readonly Quaternion[] restRot;
	readonly Quaternion[] clipRot;

	readonly Transform hips;
	readonly Vector3 hipsRest;
	Vector3 hipsClip;

	readonly Transform head;
	readonly Vector3 headRest;

	readonly List<Transform> spine = new List<Transform>();
	readonly List<Transform> tail = new List<Transform>();
	readonly Transform chest;
	readonly Quaternion chestRest;

	readonly Arm armL, armR;
	readonly Leg legL, legR;

	public bool IsValid => hips != null;

	// Create it while the model is in its rest pose (Awake, before the Animator runs).
	public CatRig(Transform modelRoot)
	{
		root = modelRoot;
		rootScale = root.localScale;

		hips = Find("Hips");
		if (hips == null)
			return;

		bones = hips.GetComponentsInChildren<Transform>(true);
		restRot = new Quaternion[bones.Length];
		clipRot = new Quaternion[bones.Length];
		for (int i = 0; i < bones.Length; i++)
			restRot[i] = clipRot[i] = bones[i].localRotation;
		hipsRest = hipsClip = hips.localPosition;

		foreach (string name in new[] { "Spine", "Spine1", "Spine2" })
			AddIfFound(spine, name);
		for (int i = 1; i <= 6; i++)
			AddIfFound(tail, "Tail" + i);

		chest = spine.Count > 0 ? spine[spine.Count - 1] : hips;
		chestRest = ModelRotation(chest);

		head = Find("Head");
		if (head != null)
			headRest = head.localPosition;

		armL = FindArm("Left", -1f);
		armR = FindArm("Right", 1f);
		legL = FindLeg("Left");
		legR = FindLeg("Right");
	}

	// Remembers what the Animator wrote this frame, for CatPose.clipWeight.
	public void CaptureClip()
	{
		for (int i = 0; i < bones.Length; i++)
			clipRot[i] = bones[i].localRotation;
		hipsClip = hips.localPosition;
	}

	// Always starts from the rest pose, so nothing builds up from frame to frame.
	public void Apply(in CatPose pose)
	{
		root.localScale = rootScale;

		if (pose.clipWeight < 0.999f)
			ApplyProcedural(pose);
		if (pose.clipWeight > 0.001f)
			BlendClip(pose.clipWeight);

		if (head != null)
			head.localPosition = headRest + ToParentSpace(head, pose.head);

		Spread(spine, pose.addSpine);
		if (head != null)
			RotateInModel(head, Quaternion.Euler(pose.addHead));

		root.localScale = Vector3.Scale(rootScale,
			new Vector3(1f - pose.squash * 0.5f, 1f + pose.squash, 1f - pose.squash * 0.5f));
	}

	void ApplyProcedural(in CatPose pose)
	{
		for (int i = 0; i < bones.Length; i++)
			bones[i].localRotation = restRot[i];

		hips.localPosition = hipsRest + pose.hips;
		RotateInModel(hips, Quaternion.Euler(pose.hipsRot));
		Spread(spine, pose.spineRot);

		// How far the chest has turned from its rest pose: the arms and the head go along with it.
		Quaternion chestTurn = ModelRotation(chest) * Quaternion.Inverse(chestRest);

		if (head != null)
			RotateInModel(head, chestTurn * Quaternion.Euler(pose.headRot) * Quaternion.Inverse(chestTurn));

		PoseArm(armL, chestTurn, pose.armL, pose.foreL, pose.handL);
		PoseArm(armR, chestTurn, pose.armR, pose.foreR, pose.handR);
		PoseLeg(legL, pose.footL, pose.footPitchL);
		PoseLeg(legR, pose.footR, pose.footPitchR);

		// Each tail bone adds a bit, easing from the base's swing to the tip's.
		for (int i = 0; i < tail.Count; i++)
		{
			float k = tail.Count > 1 ? i / (tail.Count - 1f) : 0f;
			float sway = Mathf.Lerp(pose.tail.y, pose.tail.z, k);
			RotateInModel(tail[i], Quaternion.Euler(pose.tail.x / tail.Count, sway / tail.Count, 0f));
		}
	}

	void BlendClip(float weight)
	{
		for (int i = 0; i < bones.Length; i++)
			bones[i].localRotation = weight > 0.999f
				? clipRot[i]
				: Quaternion.Slerp(bones[i].localRotation, clipRot[i], weight);
		hips.localPosition = Vector3.Lerp(hips.localPosition, hipsClip, weight > 0.999f ? 1f : weight);
	}

	// ================= LIMBS =================
	void PoseArm(Arm arm, Quaternion chestTurn, Vector3 upperDir, Vector3 foreDir, Vector3 handEuler)
	{
		if (arm == null)
			return;

		upperDir.x *= arm.side;
		foreDir.x *= arm.side;

		SetModelRotation(arm.upper, chestTurn * Quaternion.FromToRotation(arm.upperDir, upperDir) * arm.upperRest);

		Quaternion foreTurn = chestTurn * Quaternion.FromToRotation(arm.foreDir, foreDir);
		SetModelRotation(arm.fore, foreTurn * arm.foreRest);

		if (arm.hand != null)
		{
			// Mirrored like the directions: yaw and roll flip for the left hand.
			Quaternion hand = Quaternion.Euler(handEuler.x, handEuler.y * arm.side, handEuler.z * arm.side);
			SetModelRotation(arm.hand, foreTurn * hand * arm.handRest);
		}
	}

	// Two-bone IK: bends the knee forward so the foot reaches its target.
	void PoseLeg(Leg leg, Vector3 footOffset, float footPitch)
	{
		if (leg == null)
			return;

		Vector3 hip = leg.upper.position;
		Vector3 knee = leg.lower.position;
		Vector3 foot = leg.foot.position;
		Vector3 target = root.TransformPoint(leg.footRest + footOffset);

		float upperLength = Vector3.Distance(hip, knee);
		float lowerLength = Vector3.Distance(knee, foot);

		Vector3 toTarget = target - hip;
		float distance = Mathf.Clamp(toTarget.magnitude,
			Mathf.Abs(upperLength - lowerLength) + 0.001f, upperLength + lowerLength - 0.001f);
		Vector3 dir = toTarget.normalized;

		float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
		float outward = Mathf.Sqrt(Mathf.Max(upperLength * upperLength - along * along, 0f));
		Vector3 bend = Vector3.ProjectOnPlane(hips.parent.forward, dir).normalized;
		Vector3 kneeTarget = hip + dir * along + bend * outward;

		leg.upper.rotation = Quaternion.FromToRotation(knee - hip, kneeTarget - hip) * leg.upper.rotation;
		leg.lower.rotation = Quaternion.FromToRotation(
			leg.foot.position - leg.lower.position, hip + dir * distance - leg.lower.position) * leg.lower.rotation;

		SetModelRotation(leg.foot, Quaternion.Euler(footPitch, 0f, 0f) * leg.footRestRot);
	}

	// ================= HELPERS =================
	void Spread(List<Transform> chain, Vector3 euler)
	{
		if (chain.Count == 0 || euler == Vector3.zero)
			return;

		Quaternion step = Quaternion.Euler(euler / chain.Count);
		foreach (Transform bone in chain)
			RotateInModel(bone, step);
	}

	Quaternion ModelRotation(Transform bone) => Quaternion.Inverse(root.rotation) * bone.rotation;

	void SetModelRotation(Transform bone, Quaternion rotation) => bone.rotation = root.rotation * rotation;

	// Rotates a bone (and everything below it) around the model's axes.
	void RotateInModel(Transform bone, Quaternion rotation) =>
		bone.rotation = root.rotation * rotation * Quaternion.Inverse(root.rotation) * bone.rotation;

	Vector3 ToParentSpace(Transform bone, Vector3 modelOffset) =>
		bone.parent.InverseTransformVector(root.TransformVector(modelOffset));

	Arm FindArm(string side, float sign)
	{
		var arm = new Arm
		{
			side = sign,
			upper = Find(side + "Arm"),
			fore = Find(side + "ForeArm"),
			hand = Find(side + "Hand")
		};
		if (arm.upper == null || arm.fore == null || arm.hand == null)
			return null;

		arm.upperRest = ModelRotation(arm.upper);
		arm.foreRest = ModelRotation(arm.fore);
		arm.handRest = ModelRotation(arm.hand);
		arm.upperDir = root.InverseTransformVector(arm.fore.position - arm.upper.position).normalized;
		arm.foreDir = root.InverseTransformVector(arm.hand.position - arm.fore.position).normalized;
		return arm;
	}

	Leg FindLeg(string side)
	{
		var leg = new Leg
		{
			upper = Find(side + "UpLeg"),
			lower = Find(side + "Leg"),
			foot = Find(side + "Foot")
		};
		if (leg.upper == null || leg.lower == null || leg.foot == null)
			return null;

		leg.footRest = root.InverseTransformPoint(leg.foot.position);
		leg.footRestRot = ModelRotation(leg.foot);
		return leg;
	}

	void AddIfFound(List<Transform> list, string name)
	{
		Transform bone = Find(name);
		if (bone != null)
			list.Add(bone);
	}

	Transform Find(string name)
	{
		foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
			if (t.name == "mixamorig:" + name)
				return t;
		return null;
	}
}
