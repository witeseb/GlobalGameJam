using UnityEngine;

// Cheat flags set by DebugOverlay and read by the gameplay scripts.
// All off by default, and reset whenever play mode starts.
public static class DebugCheats
{
	// Cats can't catch the player (regular catch and boss catch).
	public static bool GodMode;
	// VisionSensor never sees the player. The boss can still smell the scent trail.
	public static bool Invisible;
	// MaskMeterController keeps the mask meter full.
	public static bool InfiniteMask;
	// PlayerController keeps stamina full.
	public static bool InfiniteStamina;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	static void ResetAll()
	{
		GodMode = false;
		Invisible = false;
		InfiniteMask = false;
		InfiniteStamina = false;
	}
}
