using UnityEngine;
using static CatMotion;

// The regular cat's motions: a small bodyguard in a suit and shades, with an earpiece on its left ear.
// Pure functions of time, so they can be previewed and tuned without playing the game.
// Its walk is the authored clip (CatKikiA_Walk_AN); these are all the motions that had none.
public static class RegularCatPoses
{
	// Model units: the cat is about 1.7 tall (the prefab scales it to 0.75).
	const float HipDrop = -0.03f;

	// Bodyguard stance: paws folded in front, weight shifting, now and then a check of the earpiece.
	public static CatPose Idle(float t)
	{
		float breath = Mathf.Sin(t * 1.9f);
		float shift = Mathf.Sin(t * 0.55f);

		var p = new CatPose();
		p.hips = new Vector3(0.022f * shift, HipDrop + 0.005f * breath, 0f);
		p.hipsRot = new Vector3(0f, 0f, 1.5f * shift);
		p.spineRot = new Vector3(1.5f + 1.5f * breath, 0f, -2.5f * shift);
		p.headRot = new Vector3(-1f - breath, 6f * Mathf.Sin(t * 0.37f), shift);
		p.SetArms(new Vector3(0.62f, -0.75f, 0.35f), new Vector3(-0.35f, -0.55f, 0.75f));

		// Earpiece check.
		float e = Hold(Mathf.Repeat(t, 9f), 5.5f, 0.35f, 8f, 0.4f);
		if (e > 0f)
		{
			p.armL = Vector3.Slerp(p.armL, new Vector3(1f, 0f, 0.05f), e);
			p.foreL = Vector3.Slerp(p.foreL, new Vector3(0.6f, 0.85f, 0.1f), e);
			p.headRot += new Vector3(5f, -8f, 9f) * e;
			p.spineRot += new Vector3(0f, 0f, 3f) * e;
		}
		return p;
	}

	// The authored clip, plus the odd glance to the side.
	public static CatPose Walk(float t)
	{
		CatPose p = Idle(t);
		p.clipWeight = 1f;
		p.addHead = new Vector3(0f, 14f * Mathf.Sin(t * 0.8f) * Mathf.Abs(Mathf.Sin(t * 0.31f)), 0f);
		return p;
	}

	// Same walk, hunched over and scanning for the player.
	public static CatPose SearchWalk(float t)
	{
		CatPose p = Walk(t);
		p.addSpine = new Vector3(14f, 0f, 0f);
		p.addHead = new Vector3(-6f, 32f * Mathf.Sin(t * 2.6f), 0f);
		return p;
	}

	// Standing and looking around: leaning in, head leading the body's turn. alert = searching.
	public static CatPose LookAround(float t, bool alert)
	{
		float scan = Mathf.Sin(t * (alert ? 4.2f : 2.6f));
		float lean = alert ? 13f : 5f;

		CatPose p = Idle(t);
		p.hips += new Vector3(0.02f * scan, alert ? -0.05f : 0f, 0f);
		p.spineRot = new Vector3(lean, 10f * scan, 0f);
		p.headRot = new Vector3(-lean * 0.6f, 30f * scan, -5f * scan);
		if (alert)
			p.SetArms(new Vector3(0.75f, -0.8f, 0.15f), new Vector3(0.25f, -0.35f, 0.9f));
		else
			p.SetArms(new Vector3(0.5f, -1f, 0.05f), new Vector3(0.2f, -1f, 0.35f));
		return p;
	}

	// "Wait... was that a mouse?": jolts back, then tilts its head left and right, scratching its cheek.
	public static CatPose Confused(float t)
	{
		float jolt = Impact(t, 0f, 7f);
		float settle = Ease(t, 0.15f, 0.5f);
		float tilt = Mathf.Clamp(Mathf.Sin((t - 0.2f) * 3.4f) * 2.2f, -1f, 1f) * settle;
		float scratch = Mathf.Sin(t * 24f) * Mathf.Clamp01(Mathf.Sin(t * 5f) + 0.6f);

		CatPose p = Idle(0f);
		p.hips = new Vector3(0.02f * tilt, HipDrop + 0.03f * jolt, -0.04f * settle);
		p.hipsRot = new Vector3(-5f * jolt, 0f, 0f);
		p.spineRot = new Vector3(-12f * jolt + 5f * settle, 5f * tilt, -4f * tilt);
		p.headRot = new Vector3(-8f * jolt + 3f, 6f * tilt, 16f * tilt);

		// Right paw at the cheek, left paw turned out in a shrug.
		p.armR = Vector3.Slerp(new Vector3(1f, -0.1f, 0.3f), new Vector3(0.95f, -0.15f, 0.55f), settle);
		p.foreR = Vector3.Slerp(new Vector3(0.6f, 0.4f, 0.6f), new Vector3(0.1f + 0.1f * scratch, 1f, 0.15f), settle);
		p.handR = new Vector3(0f, 0f, 14f * scratch);
		p.armL = new Vector3(0.8f, -0.7f, 0.2f);
		p.foreL = new Vector3(0.8f, 0.05f + 0.1f * tilt, 0.6f);
		return p;
	}

	// Sprint. chase: leaning in with both paws grabbing at the player. Otherwise it runs for its life,
	// paws flailing and looking back over its shoulder. strideLength in model units per cycle.
	public static CatPose Run(float t, float cycle, float strideLength, bool chase)
	{
		float a = cycle * Tau;
		float swing = Mathf.Cos(a);         // 1 = left foot in front
		float bounce = -Mathf.Cos(2f * a - 0.35f * Tau);

		var p = new CatPose();
		Steps(ref p, cycle, strideLength, 0.34f, 0.24f);

		p.hips = new Vector3(0.015f * Mathf.Sin(a), -0.09f + 0.035f * bounce, 0f);
		p.squash = 0.03f * bounce;

		if (chase)
		{
			p.hipsRot = new Vector3(12f, 9f * swing, 0f);
			p.spineRot = new Vector3(18f, -16f * swing, 3f * Mathf.Sin(a));
			p.headRot = new Vector3(-24f, 8f * swing, 0f);

			// Paws out in front, clawing one after the other.
			float claw = Mathf.Sin(a);
			p.armL = new Vector3(0.55f, 0.05f + 0.35f * claw, 1f);
			p.foreL = new Vector3(0.1f, 0.35f + 0.55f * claw, 1f);
			p.armR = new Vector3(0.55f, 0.05f - 0.35f * claw, 1f);
			p.foreR = new Vector3(0.1f, 0.35f - 0.55f * claw, 1f);
		}
		else
		{
			float glance = Mathf.Clamp01(Mathf.Sin(t * 2.4f) * 2f - 0.6f);
			p.hipsRot = new Vector3(6f, 9f * swing, 0f);
			p.spineRot = new Vector3(4f, -12f * swing + 14f * glance, 5f * Mathf.Sin(a));
			p.headRot = new Vector3(-10f, 55f * glance, 6f * Mathf.Sin(a));

			float flap = Mathf.Sin(t * 26f);
			p.armL = new Vector3(1f, 0.45f + 0.3f * flap, 0.3f);
			p.foreL = new Vector3(0.75f, 0.8f - 0.5f * flap, 0.2f);
			p.armR = new Vector3(1f, 0.45f - 0.3f * flap, 0.3f);
			p.foreR = new Vector3(0.75f, 0.8f + 0.5f * flap, 0.2f);
		}
		return p;
	}

	// Chasing but standing still (it can't get any closer): crouched, paws ready, bouncing.
	public static CatPose Ready(float t)
	{
		float bob = Mathf.Sin(t * 9f);

		var p = new CatPose();
		p.hips = new Vector3(0.02f * Mathf.Sin(t * 4.5f), -0.1f + 0.018f * bob, -0.03f);
		p.hipsRot = new Vector3(8f, 0f, 0f);
		p.spineRot = new Vector3(14f + 2f * bob, 6f * Mathf.Sin(t * 4.5f), 0f);
		p.headRot = new Vector3(-20f, 0f, 0f);
		p.SetArms(new Vector3(0.8f, -0.2f, 0.75f), new Vector3(0.1f, 0.5f + 0.15f * bob, 1f));
		p.footL = new Vector3(-0.04f, 0f, 0.06f);
		p.footR = new Vector3(0.04f, 0f, -0.06f);
		return p;
	}

	// The catch: a pounce (as long as the AI's lunge), paws clapping shut on the player, a landing,
	// then it straightens up and pumps a fist. Job done.
	public static CatPose Catch(float t, float lungeTime)
	{
		float air = Mathf.Max(lungeTime, 0.12f);
		float leap = Arc(t, 0f, air);
		float grab = Strike(t, 0f, air);
		float land = Impact(t, air, 6f);
		float rise = Ease(t, air + 0.3f, air + 0.55f);
		float pump = rise * Mathf.Abs(Mathf.Sin((t - air) * 9f));

		var p = new CatPose();
		p.hips = new Vector3(0f, 0.22f * leap - 0.2f * land * (1f - rise) - 0.08f * (1f - rise) + HipDrop * rise + 0.03f * pump, 0f);
		p.hipsRot = new Vector3(Mathf.Lerp(18f, 0f, rise), 0f, 0f);
		p.spineRot = new Vector3(Mathf.Lerp(30f * grab + 4f, -8f, rise), 0f, 0f);
		p.headRot = new Vector3(Mathf.Lerp(-22f, -4f, rise), 0f, 6f * pump);
		p.squash = 0.06f * leap - 0.1f * land;

		Vector3 upper = Vector3.Slerp(new Vector3(1f, 0.5f, 0.5f), new Vector3(0.4f, -0.45f, 1f), grab);
		Vector3 fore = Vector3.Slerp(new Vector3(0.7f, 0.7f, 0.5f), new Vector3(-0.35f, -0.5f, 1f), grab);
		p.SetArms(Vector3.Slerp(upper, new Vector3(0.6f, -0.9f, -0.1f), rise), Vector3.Slerp(fore, new Vector3(-0.1f, -0.4f, 0.9f), rise));
		p.armR = Vector3.Slerp(p.armR, new Vector3(1f, -0.1f + 0.25f * pump, 0.35f), rise);
		p.foreR = Vector3.Slerp(p.foreR, new Vector3(0.25f, 1f, 0.2f), rise);

		p.LiftFeet(0.24f * leap);
		p.footL.z = -0.12f * leap + 0.1f * land;
		p.footR.z = -0.16f * leap - 0.08f * land;
		p.footPitchL = p.footPitchR = 40f * leap;
		return p;
	}

	// Clawing at a desk with alternating paws. 'swipes' counts up by 1 per scratch: at every whole
	// number a paw lands, which is when the AI damages the desk.
	public static CatPose Scratch(float t, float swipes)
	{
		float u = Mathf.Repeat(swipes, 1f);
		float side = Mathf.Repeat(Mathf.Floor(swipes), 2f) < 0.5f ? 1f : -1f; // the paw that just hit: 1 right
		float hit = Impact(u, 0f, 7f);
		float windUp = Ease(u, 0.45f, 0.85f) * (1f - Strike(u, 0.88f, 1f));

		var p = new CatPose();
		p.hips = new Vector3(0f, -0.08f - 0.025f * hit + 0.03f * windUp, 0.03f * hit - 0.04f * windUp);
		p.hipsRot = new Vector3(10f, -4f * side * hit, 0f);

		// Twists back with the paw that's about to hit (the other side), and through as it lands.
		float twist = (-22f * hit + -16f * windUp) * side;
		p.spineRot = new Vector3(14f + 8f * hit - 6f * windUp, twist, 0f);
		p.headRot = new Vector3(-16f + 5f * hit, -twist * 0.7f, 3f * Mathf.Sin(t * 20f) * hit);

		Swipe(side > 0f ? u : u + 1f, out p.armR, out p.foreR, out p.handR);
		Swipe(side > 0f ? u + 1f : u, out p.armL, out p.foreL, out p.handL);

		p.footL = new Vector3(-0.05f, 0f, 0.05f);
		p.footR = new Vector3(0.05f, 0f, -0.08f);
		return p;
	}

	// One paw over its two-scratch cycle: 0 = lands, 0-0.4 rakes down, then guard, 1.45-1.85 raise, 2 = lands again.
	static void Swipe(float u, out Vector3 upper, out Vector3 fore, out Vector3 hand)
	{
		var guardUpper = new Vector3(0.8f, -0.35f, 0.7f);
		var guardFore = new Vector3(0.05f, 0.55f, 0.9f);
		var raisedUpper = new Vector3(1f, 0.5f, 0.35f);
		var raisedFore = new Vector3(0.45f, 1f, 0.3f);
		var hitUpper = new Vector3(0.35f, 0f, 1f);
		var hitFore = new Vector3(-0.1f, 0.05f, 1f);
		var rakedUpper = new Vector3(0.35f, -0.75f, 0.8f);
		var rakedFore = new Vector3(-0.25f, -0.6f, 1f);

		if (u < 0.2f)
		{
			float k = Mathf.Sqrt(u / 0.2f);
			upper = Vector3.Slerp(hitUpper, rakedUpper, k);
			fore = Vector3.Slerp(hitFore, rakedFore, k);
		}
		else if (u < 1.45f)
		{
			float k = Ease(u, 0.25f, 0.6f);
			upper = Vector3.Slerp(rakedUpper, guardUpper, k);
			fore = Vector3.Slerp(rakedFore, guardFore, k);
		}
		else if (u < 1.88f)
		{
			float k = Ease(u, 1.45f, 1.8f);
			upper = Vector3.Slerp(guardUpper, raisedUpper, k);
			fore = Vector3.Slerp(guardFore, raisedFore, k);
		}
		else
		{
			float k = Strike(u, 1.88f, 2f);
			upper = Vector3.Slerp(raisedUpper, hitUpper, k);
			fore = Vector3.Slerp(raisedFore, hitFore, k);
		}
		hand = Vector3.zero;
	}

	// The desk just fell apart in its face: jumps, lands crouched, then stands there shaking.
	public static CatPose Startled(float t)
	{
		float jump = Arc(t, 0f, 0.34f);
		float fling = 1f - Ease(t, 0.3f, 0.65f);
		float land = Impact(t, 0.34f, 7f);
		float shake = Mathf.Sin(t * 38f) * (1f - Ease(t, 0.9f, 1.5f));

		var p = new CatPose();
		p.hips = new Vector3(0.006f * shake, 0.26f * jump - 0.09f * land - 0.05f, -0.05f);
		p.hipsRot = new Vector3(-6f * fling, 0f, 0f);
		p.spineRot = new Vector3(Mathf.Lerp(-4f, -16f, fling), 2f * shake, 0f);
		p.headRot = new Vector3(Mathf.Lerp(6f, -10f, fling), 5f * shake, 0f);
		p.squash = 0.08f * jump - 0.08f * land;

		// Arms fly out, then come up in front as a guard.
		float flail = Mathf.Sin(t * 30f) * fling;
		Vector3 upper = Vector3.Slerp(new Vector3(0.85f, -0.35f, 0.6f), new Vector3(1f, 0.45f + 0.2f * flail, 0.15f), fling);
		Vector3 fore = Vector3.Slerp(new Vector3(-0.1f, 0.75f, 0.7f), new Vector3(1f, 0.7f - 0.3f * flail, 0.1f), fling);
		p.SetArms(upper, fore);

		p.LiftFeet(0.24f * jump);
		p.footL.x = -0.1f * jump - 0.03f;
		p.footR.x = 0.1f * jump + 0.03f;
		p.footPitchL = p.footPitchR = 35f * jump;
		return p;
	}
}
