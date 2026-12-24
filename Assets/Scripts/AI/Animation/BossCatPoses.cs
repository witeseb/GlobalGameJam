using UnityEngine;
using static CatMotion;

// The boss's motions: a huge chef with stubby legs, a head set into its chest and a cleaver in its
// right paw. Pure functions of time, like RegularCatPoses. Model units are metres.
public static class BossCatPoses
{
	static readonly Vector3 HangUpper = new Vector3(0.62f, -1f, 0.1f);
	static readonly Vector3 HangFore = new Vector3(0.3f, -1f, 0.35f);
	static readonly Vector3 RaisedUpper = new Vector3(0.75f, 0.75f, 0.1f);
	static readonly Vector3 RaisedFore = new Vector3(0.1f, 1f, -0.45f);

	// Wrist turn that keeps the cleaver level when the body is bent over.
	static readonly Vector3 LevelCleaver = new Vector3(0f, -45f, 0f);

	// Heavy breathing, belly going in and out, tail swinging.
	public static CatPose Idle(float t)
	{
		float breath = Mathf.Sin(t * 1.5f);
		float shift = Mathf.Sin(t * 0.6f);

		var p = new CatPose();
		p.hips = new Vector3(0.03f * shift, 0.01f * breath, 0f);
		p.hipsRot = new Vector3(0f, 0f, 1.5f * shift);
		p.spineRot = new Vector3(1.5f * breath, 0f, -2f * shift);
		p.headRot = new Vector3(-2f * breath, 6f * Mathf.Sin(t * 0.45f), 0f);
		p.squash = 0.012f * breath;
		p.SetArms(HangUpper + new Vector3(0.05f * breath, 0f, 0f), HangFore);
		p.tail = new Vector3(-8f, 25f * Mathf.Sin(t * 1.3f), 45f * Mathf.Sin(t * 1.3f - 0.9f));
		return p;
	}

	// Stopped between patrol spots: the head and shoulders turn left and right.
	public static CatPose LookAround(float t)
	{
		float scan = Mathf.Sin(t * 2.2f);
		CatPose p = Idle(t);
		p.spineRot += new Vector3(4f, 14f * scan, 0f);
		p.headRot += new Vector3(0f, 16f * scan, 0f);
		p.head = new Vector3(0f, 0f, 0.05f);
		return p;
	}

	// Slow waddle: the body rolls onto whichever foot is on the ground.
	public static CatPose Walk(float t, float cycle, float strideLength)
	{
		float a = cycle * Tau;
		float swing = Mathf.Cos(a);                // 1 = left foot in front
		float roll = Mathf.Sin(a);                 // 1 = left foot carries the weight

		var p = new CatPose();
		Steps(ref p, cycle, strideLength, 0.55f, 0.13f);
		p.hips = new Vector3(-0.07f * roll, 0.03f * Mathf.Abs(roll) - 0.03f, 0f);
		p.hipsRot = new Vector3(2f, 7f * swing, 6f * roll);
		p.spineRot = new Vector3(3f, -10f * swing, -7f * roll);
		p.headRot = new Vector3(-3f, 4f * swing, -2f * roll);
		p.squash = 0.015f * Mathf.Cos(2f * a);
		p.SetArms(HangUpper, HangFore);
		p.armL.z += -0.4f * swing;
		p.foreL.z += -0.4f * swing;
		p.armR.z += 0.4f * swing;
		p.foreR.z += 0.4f * swing;
		p.tail = new Vector3(-10f, 22f * roll, -40f * roll);
		return p;
	}

	// The hunt: cleaver raised, left paw reaching, frantic little legs under a huge body.
	public static CatPose Chase(float t, float cycle, float strideLength)
	{
		float a = cycle * Tau;
		float swing = Mathf.Cos(a);
		float roll = Mathf.Sin(a);
		float bounce = Mathf.Abs(roll);

		var p = new CatPose();
		Steps(ref p, cycle, strideLength, 0.42f, 0.17f);
		p.hips = new Vector3(-0.05f * roll, 0.06f * bounce - 0.03f, 0f);
		p.hipsRot = new Vector3(7f, 9f * swing, 6f * roll);
		p.spineRot = new Vector3(8f, -11f * swing, -4f * roll);
		p.head = new Vector3(0f, 0f, 0.08f);
		p.headRot = new Vector3(-12f, 0f, 5f * roll);
		p.squash = 0.03f * (bounce - 0.5f);

		// Shakes the cleaver over its shoulder.
		float shake = Mathf.Sin(t * 13f);
		p.armR = RaisedUpper + new Vector3(0f, 0.12f * shake, 0.05f);
		p.foreR = RaisedFore + new Vector3(0f, 0f, 0.3f * shake);
		p.armL = new Vector3(0.5f, -0.1f + 0.18f * swing, 1f);
		p.foreL = new Vector3(0f, 0.2f + 0.25f * swing, 1f);
		p.tail = new Vector3(20f, 20f * roll, -35f * roll);
		return p;
	}

	// Chasing but it can't get closer: stands there fuming, cleaver up.
	public static CatPose Menace(float t)
	{
		float heave = Mathf.Sin(t * 6f);
		CatPose p = Chase(t, 0.25f, 0f);
		p.footL = p.footR = Vector3.zero;
		p.footPitchL = p.footPitchR = 0f;
		p.hips = new Vector3(0f, -0.03f + 0.02f * heave, 0f);
		p.hipsRot = new Vector3(5f, 0f, 0f);
		p.spineRot = new Vector3(8f + 2f * heave, 0f, 0f);
		p.headRot = new Vector3(-10f, 0f, 0f);
		p.squash = 0.02f * heave;
		p.tail = new Vector3(15f, 30f * Mathf.Sin(t * 5f), -50f * Mathf.Sin(t * 5f));
		return p;
	}

	// Entrance: a deep breath in, then the roar bursts out, arms wide, body shaking, and dies down.
	public static CatPose Roar(float t, float duration)
	{
		float n = t / Mathf.Max(duration, 0.01f);
		float inhale = Ease(n, 0f, 0.28f) * (1f - Ease(n, 0.28f, 0.36f));
		float roar = Ease(n, 0.28f, 0.36f) * (1f - Ease(n, 0.85f, 1f));
		float shake = Mathf.Sin(t * 45f) * roar;

		CatPose p = Idle(0f);
		p.hips = new Vector3(0.012f * shake, -0.06f * inhale + 0.02f * roar, -0.08f * inhale + 0.05f * roar);
		p.hipsRot = new Vector3(-6f * inhale - 4f * roar, 0f, 0f);
		p.spineRot = new Vector3(-9f * inhale - 10f * roar, 1.5f * shake, 0f);
		p.head = new Vector3(0f, 0f, -0.06f * inhale + 0.16f * roar);
		p.headRot = new Vector3(10f * inhale - 12f * roar, 0f, 4f * shake);
		p.squash = 0.05f * inhale + 0.03f * roar;

		Vector3 upper = Vector3.Slerp(HangUpper, new Vector3(0.5f, -0.8f, 0.6f), inhale);
		Vector3 fore = Vector3.Slerp(HangFore, new Vector3(-0.3f, 0.2f, 1f), inhale);
		p.SetArms(Vector3.Slerp(upper, new Vector3(1f, 0.55f + 0.05f * shake, 0.05f), roar),
			Vector3.Slerp(fore, new Vector3(0.6f, 1f, 0.15f), roar));

		p.footL.x = -0.06f * roar;
		p.footR.x = 0.06f * roar;
		p.tail = new Vector3(-10f + 45f * roar, 6f * shake, 14f * shake);
		return p;
	}

	// Nose to the floor, sweeping from side to side, with quick sniffs.
	public static CatPose Sniff(float t)
	{
		float sweep = Mathf.Sin(t * 2.4f);
		float sniff = SniffPulse(t);

		CatPose p = Idle(t);
		p.hips = new Vector3(0.05f * sweep, -0.07f, -0.1f);
		p.hipsRot = new Vector3(14f, 4f * sweep, 0f);
		p.spineRot = new Vector3(17f - 2f * sniff, 15f * sweep, 0f);
		p.head = new Vector3(0f, 0.02f * sniff, 0.1f + 0.05f * sniff);
		p.headRot = new Vector3(6f - 9f * sniff, 14f * sweep, 0f);
		p.squash = 0.015f * sniff;
		p.SetArms(new Vector3(0.85f, -0.75f, -0.1f), new Vector3(0.3f, -0.9f, 0.3f));
		p.handR = LevelCleaver;
		p.tail = new Vector3(25f, 25f * Mathf.Sin(t * 3f), 45f * Mathf.Sin(t * 3f - 0.8f));
		return p;
	}

	// Following the scent: the waddle, bent low with the nose working.
	public static CatPose TrackWalk(float t, float cycle, float strideLength)
	{
		float sniff = SniffPulse(t);
		float sweep = Mathf.Sin(t * 1.7f);

		CatPose p = Walk(t, cycle, strideLength);
		p.hips += new Vector3(0f, -0.04f, -0.06f);
		p.hipsRot.x += 9f;
		p.spineRot += new Vector3(13f - 2f * sniff, 7f * sweep, 0f);
		p.head = new Vector3(0f, 0.02f * sniff, 0.09f + 0.05f * sniff);
		p.headRot += new Vector3(2f - 9f * sniff, 12f * sweep, 0f);
		p.armR = new Vector3(0.75f, -0.8f, 0.35f);   // cleaver carried low, ready
		p.foreR = new Vector3(0.1f, -0.35f, 1f);
		p.tail.x = 20f;
		return p;
	}

	// Suspicious of the masked player: stops and leans in, head cocked, the cleaver slowly coming up.
	// level 0..1 is how suspicious it is.
	public static CatPose Stare(float t, float level)
	{
		float twitch = Mathf.Sin(t * 27f) * level * level;

		CatPose p = Idle(t);
		p.hips = new Vector3(0f, -0.02f, 0.06f * level);
		p.hipsRot = new Vector3(4f + 5f * level, 0f, 0f);
		p.spineRot = new Vector3(4f + 9f * level, 0f, 3f * Mathf.Sin(t * 1.4f));
		p.head = new Vector3(0f, 0f, 0.06f + 0.12f * level);
		p.headRot = new Vector3(-6f, 0f, 14f * Mathf.Sin(t * 1.4f) + 2f * twitch);
		p.armR = Vector3.Slerp(HangUpper, new Vector3(0.9f, 0.2f, 0.35f), level);
		p.foreR = Vector3.Slerp(HangFore, new Vector3(0.25f, 1f, 0.3f + 0.08f * twitch), level);
		p.tail = new Vector3(10f * level, 10f * Mathf.Sin(t * 2f), 60f * Mathf.Sin(t * (2f + 5f * level)));
		return p;
	}

	// Smells the player under the desk: bends down to it, sniffing hard, growling. progress 0..1.
	public static CatPose DeskGrowl(float t, float progress)
	{
		float tremble = Mathf.Sin(t * 40f) * Mathf.Lerp(0.3f, 1f, progress);
		float sniff = Mathf.Max(Mathf.Sin(t * 20f), 0f) * (1f - Ease(progress, 0.5f, 0.7f));

		CatPose p = Idle(t);
		p.hips = new Vector3(0.008f * tremble, -0.09f, -0.12f);
		p.hipsRot = new Vector3(17f, 0f, 0f);
		p.spineRot = new Vector3(19f - 2f * sniff, 8f * Mathf.Sin(t * 3f) * (1f - progress), 1.2f * tremble);
		p.head = new Vector3(0f, 0.02f * sniff, 0.14f + 0.05f * sniff);
		p.headRot = new Vector3(-4f - 8f * sniff, 0f, 3f * tremble);
		p.SetArms(new Vector3(0.95f, -0.6f, 0.1f), new Vector3(0.1f, -0.9f, 0.6f));
		p.handR = LevelCleaver;
		p.tail = new Vector3(40f, 8f * tremble, 25f * Mathf.Sin(t * 9f));
		return p;
	}

	// Rears up with both paws over its head, leaps, and comes down. progress 1 is the moment the
	// desk breaks, so DeskSlam starts with the hit.
	public static CatPose DeskWindUp(float t, float progress)
	{
		float rear = Ease(progress, 0f, 0.45f);
		float leap = Arc(progress, 0.48f, 1f); // back on the ground exactly when the desk breaks
		float fall = Strike(progress, 0.8f, 1f);
		float tremble = Mathf.Sin(t * 45f) * rear * (1f - fall);

		CatPose p = Idle(0f);
		p.hips = new Vector3(0.006f * tremble, -0.08f * rear * (1f - Ease(progress, 0.45f, 0.6f)) + 0.55f * leap, -0.12f * rear + 0.2f * fall);
		p.hipsRot = new Vector3(Mathf.Lerp(-10f * rear, 16f, fall), 0f, 0f);
		p.spineRot = new Vector3(Mathf.Lerp(-18f * rear, 26f, fall), 0f, tremble);
		p.head = new Vector3(0f, 0f, 0.1f * rear);
		p.headRot = new Vector3(Mathf.Lerp(8f * rear, -14f, fall), 0f, 0f);
		p.squash = -0.05f * rear * (1f - leap) + 0.07f * leap;

		Vector3 upper = Vector3.Slerp(HangUpper, new Vector3(0.55f, 1f, 0f), rear);
		Vector3 fore = Vector3.Slerp(HangFore, new Vector3(-0.15f, 1f, -0.25f), rear);
		p.SetArms(Vector3.Slerp(upper, SlamUpper, fall), Vector3.Slerp(fore, SlamFore, fall));
		p.handR = LevelCleaver * fall;

		p.LiftFeet(0.5f * leap);
		p.footPitchL = p.footPitchR = 30f * leap;
		p.tail = new Vector3(-15f + 55f * rear, 0f, 10f * tremble);
		return p;
	}

	static readonly Vector3 SlamUpper = new Vector3(0.4f, -0.25f, 1f);
	static readonly Vector3 SlamFore = new Vector3(-0.15f, -0.4f, 1f);

	// Both paws have just gone through the desk: flattened by the landing, then pushes itself up.
	public static CatPose DeskSlam(float t)
	{
		float hit = Impact(t, 0f, 5f);
		float rise = Ease(t, 0.35f, 0.9f);
		float shudder = Mathf.Sin(t * 50f) * Impact(t, 0f, 8f);

		CatPose p = Idle(0f);
		p.hips = new Vector3(0.01f * shudder, Mathf.Lerp(-0.16f, -0.04f, rise) - 0.06f * hit, Mathf.Lerp(0.05f, -0.05f, rise));
		p.hipsRot = new Vector3(Mathf.Lerp(16f, 8f, rise), 0f, 0f);
		p.spineRot = new Vector3(Mathf.Lerp(26f, 10f, rise) + 6f * hit, 0f, 2f * shudder);
		p.head = new Vector3(0f, 0f, 0.1f);
		p.headRot = new Vector3(-14f + 14f * hit, 0f, 0f);
		p.squash = -0.14f * hit;
		p.SetArms(Vector3.Slerp(SlamUpper, new Vector3(0.7f, -0.8f, 0.3f), rise),
			Vector3.Slerp(SlamFore, new Vector3(0.1f, -1f, 0.5f), rise));
		p.handR = LevelCleaver;
		p.footL.x = -0.08f;
		p.footR.x = 0.08f;
		p.tail = new Vector3(40f - 60f * hit, 0f, 20f * Mathf.Sin(t * 8f));
		return p;
	}

	// Game over: the left paw grabs, the cleaver comes down, then it looms over its catch, chuckling.
	// Starts fast on purpose: the player is already within reach.
	public static CatPose Catch(float t)
	{
		float grab = Ease(t, 0f, 0.12f);
		float chop = Strike(t, 0.12f, 0.3f);
		float hit = Impact(t, 0.3f, 6f);
		float loom = Ease(t, 0.6f, 1.1f);
		float chuckle = loom * Mathf.Abs(Mathf.Sin(t * 8f));

		CatPose p = Idle(0f);
		p.hips = new Vector3(0f, -0.05f - 0.08f * hit + 0.02f * chuckle, 0.08f * grab);
		p.hipsRot = new Vector3(10f * grab, 0f, 0f);
		p.spineRot = new Vector3(Mathf.Lerp(-4f, 24f, chop) - 10f * loom + 3f * chuckle, Mathf.Lerp(16f * grab, -10f, chop) * (1f - loom), 0f);
		p.head = new Vector3(0f, 0.02f * chuckle, 0.12f);
		p.headRot = new Vector3(-10f, 0f, 8f * loom);
		p.squash = -0.08f * hit + 0.02f * chuckle;

		p.armL = Vector3.Slerp(new Vector3(0.8f, 0f, 0.8f), new Vector3(0.3f, -0.5f, 1f), grab);
		p.foreL = Vector3.Slerp(new Vector3(0.3f, 0.3f, 1f), new Vector3(-0.35f, -0.45f, 1f), grab);
		p.armR = Vector3.Slerp(RaisedUpper, SlamUpper, chop);
		p.foreR = Vector3.Slerp(RaisedFore, SlamFore, chop);
		p.armR = Vector3.Slerp(p.armR, new Vector3(0.85f, 0.1f, 0.5f), loom);
		p.foreR = Vector3.Slerp(p.foreR, new Vector3(0.1f, 1f, 0.1f), loom);
		p.handR = LevelCleaver * (chop * (1f - loom));
		p.tail = new Vector3(25f, 25f * Mathf.Sin(t * 5f), 50f * Mathf.Sin(t * 5f - 0.8f));
		return p;
	}

	// Two quick sniffs, a pause, repeat: 0..1.
	static float SniffPulse(float t)
	{
		float p = Mathf.Repeat(t, 0.8f);
		return p < 0.45f ? Mathf.Abs(Mathf.Sin(p / 0.225f * Mathf.PI)) : 0f;
	}
}
