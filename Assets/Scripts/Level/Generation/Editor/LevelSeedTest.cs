using System.Diagnostics;
using UnityEngine;

// Plans many seeds with the current settings, to show what they give in general and not just for one lucky seed.
// Layouts only: nothing is built in the scene.
public sealed class LevelSeedTest
{
	const float MaxSeconds = 5f; // big grids stop early instead of freezing the Editor

	public int seeds;
	public int complete; // seeds where every requested room fit
	public int wantedRooms;
	public float averageRooms, averageRoute, averageExtraLinks, averageUsed;
	public float shortestRoute = float.MaxValue, longestRoute = float.MinValue;
	public int fewestRooms = int.MaxValue;
	public int fewestRoomsSeed, shortestSeed, longestSeed;

	public static LevelSeedTest Run(LevelGenerator generator, int wantedRooms, int count)
	{
		var test = new LevelSeedTest { wantedRooms = wantedRooms };
		var clock = Stopwatch.StartNew();
		for (int seed = 1; seed <= count && clock.Elapsed.TotalSeconds < MaxSeconds; seed++)
		{
			var (layout, keys) = generator.PlanLayout(seed);
			test.Add(seed, LayoutStats.Measure(layout, keys));
		}
		test.averageRooms /= test.seeds;
		test.averageRoute /= test.seeds;
		test.averageExtraLinks /= test.seeds;
		test.averageUsed /= test.seeds;
		return test;
	}

	void Add(int seed, LayoutStats s)
	{
		seeds++;
		if (s.rooms >= wantedRooms) complete++;
		averageRooms += s.rooms;
		averageRoute += s.Route;
		averageExtraLinks += s.extraLinks;
		averageUsed += s.usedFraction;
		if (s.rooms < fewestRooms) { fewestRooms = s.rooms; fewestRoomsSeed = seed; }
		if (s.Route < shortestRoute) { shortestRoute = s.Route; shortestSeed = seed; }
		if (s.Route > longestRoute) { longestRoute = s.Route; longestSeed = seed; }
	}
}
