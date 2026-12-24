using UnityEngine;

// Small building blocks shared by the cat poses.
public static class CatMotion
{
	public const float Tau = Mathf.PI * 2f;

	// 0 -> 1 between start and end, eased at both ends.
	public static float Ease(float t, float start, float end) =>
		Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

	// 0 -> 1 between start and end, starting slow and ending at full speed (hits, falls).
	public static float Strike(float t, float start, float end)
	{
		float k = Mathf.InverseLerp(start, end, t);
		return k * k * k;
	}

	// Rises from 0 to 1 over fadeIn, holds, and falls back to 0 over fadeOut, ending at end.
	public static float Hold(float t, float start, float fadeIn, float end, float fadeOut) =>
		Ease(t, start, start + fadeIn) * (1f - Ease(t, end - fadeOut, end));

	// A jump: 0 at start and end, 1 in the middle.
	public static float Arc(float t, float start, float end)
	{
		float k = Mathf.InverseLerp(start, end, t);
		return 4f * k * (1f - k);
	}

	// A knock that dies out quickly after 'at' (landing, impact).
	public static float Impact(float t, float at, float decay = 9f) =>
		t < at ? 0f : Mathf.Exp(-(t - at) * decay);

	// One foot through a step cycle. On the ground it moves straight back at walking speed (no
	// sliding), then it lifts and swings forward. stride is how far it travels on the ground.
	public static void Step(float cycle, float ground, float stride, float lift, out Vector3 foot, out float pitch)
	{
		float p = Mathf.Repeat(cycle, 1f);
		if (p < ground)
		{
			foot = new Vector3(0f, 0f, Mathf.Lerp(0.5f, -0.5f, p / ground) * stride);
			pitch = 0f;
			return;
		}

		float k = (p - ground) / (1f - ground);
		foot = new Vector3(0f, Mathf.Sin(k * Mathf.PI) * lift, Mathf.Lerp(-0.5f, 0.5f, Mathf.SmoothStep(0f, 1f, k)) * stride);
		pitch = Mathf.Sin(k * Mathf.PI) * Mathf.Lerp(45f, -15f, k);
	}

	// Both feet of a step cycle, half a cycle apart. strideLength is the ground covered per cycle.
	public static void Steps(ref CatPose pose, float cycle, float strideLength, float ground, float lift)
	{
		float stride = strideLength * ground;
		Step(cycle, ground, stride, lift, out pose.footL, out pose.footPitchL);
		Step(cycle + 0.5f, ground, stride, lift, out pose.footR, out pose.footPitchR);
	}
}
