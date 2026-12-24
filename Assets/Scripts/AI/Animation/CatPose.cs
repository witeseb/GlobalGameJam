using UnityEngine;

// One full-body pose for a cat, as plain numbers, so poses can be computed in code and blended.
// CatRig turns it into bone rotations.
//
// Everything is in the cat's own space: x = right, y = up, z = forward. Lengths are in model units,
// angles in degrees. Positive pitch (x) leans forward / looks down, positive yaw (y) turns right,
// positive roll (z) tips to the cat's left.
//
// Arm directions are mirrored: x = outward (away from the body) for both arms, so the same
// values give a symmetric pose. They follow the chest when it leans.
public struct CatPose
{
	// Body
	public Vector3 hips;       // offset from the standing position
	public Vector3 hipsRot;
	public Vector3 spineRot;   // spread over the spine bones, on top of the hips
	public Vector3 head;       // offset (the boss's head sits on its chest and can poke out)
	public Vector3 headRot;    // on top of the chest
	public float squash;       // stretches the body: positive = taller and thinner, negative = flatter

	// Arms: directions of the upper arm and the forearm
	public Vector3 armL, foreL, handL;
	public Vector3 armR, foreR, handR;

	// Feet: offset from where they stand at rest, and pitch (positive = toes down).
	// They don't follow the hips: a planted foot stays planted.
	public Vector3 footL, footR;
	public float footPitchL, footPitchR;

	// Tail: x = lift, y = sideways swing at the base, z = sideways swing at the tip
	public Vector3 tail;

	// How much of the Animator's clip shows instead of this pose (the regular cat's walk clip).
	public float clipWeight;

	// Added on top of the result, clip included (looking at things, hunching while walking).
	public Vector3 addSpine;
	public Vector3 addHead;

	public void SetArms(Vector3 upper, Vector3 fore)
	{
		armL = armR = upper;
		foreL = foreR = fore;
	}

	public void LiftFeet(float height)
	{
		footL.y += height;
		footR.y += height;
	}

	public static CatPose Lerp(in CatPose a, in CatPose b, float t)
	{
		if (t <= 0f) return a;
		if (t >= 1f) return b;

		CatPose p;
		p.hips = Vector3.Lerp(a.hips, b.hips, t);
		p.hipsRot = Vector3.Lerp(a.hipsRot, b.hipsRot, t);
		p.spineRot = Vector3.Lerp(a.spineRot, b.spineRot, t);
		p.head = Vector3.Lerp(a.head, b.head, t);
		p.headRot = Vector3.Lerp(a.headRot, b.headRot, t);
		p.squash = Mathf.Lerp(a.squash, b.squash, t);
		p.armL = Vector3.Slerp(a.armL.normalized, b.armL.normalized, t);
		p.foreL = Vector3.Slerp(a.foreL.normalized, b.foreL.normalized, t);
		p.handL = Vector3.Lerp(a.handL, b.handL, t);
		p.armR = Vector3.Slerp(a.armR.normalized, b.armR.normalized, t);
		p.foreR = Vector3.Slerp(a.foreR.normalized, b.foreR.normalized, t);
		p.handR = Vector3.Lerp(a.handR, b.handR, t);
		p.footL = Vector3.Lerp(a.footL, b.footL, t);
		p.footR = Vector3.Lerp(a.footR, b.footR, t);
		p.footPitchL = Mathf.Lerp(a.footPitchL, b.footPitchL, t);
		p.footPitchR = Mathf.Lerp(a.footPitchR, b.footPitchR, t);
		p.tail = Vector3.Lerp(a.tail, b.tail, t);
		p.clipWeight = Mathf.Lerp(a.clipWeight, b.clipWeight, t);
		p.addSpine = Vector3.Lerp(a.addSpine, b.addSpine, t);
		p.addHead = Vector3.Lerp(a.addHead, b.addHead, t);
		return p;
	}
}
