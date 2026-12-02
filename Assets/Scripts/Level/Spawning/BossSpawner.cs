using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Spawns the boss when the escape phase starts (EscapePhase calls Spawn). The spot is:
//   - inside a band of WALKING distance (NavMesh path length) from the player,
//   - somewhere the player can't see,
//   - not near the extraction point.
// Candidates are PatrolNetwork waypoints plus random points on the NavMesh. If no spot passes every
// rule, the rules are relaxed in this order: distance band, then exit distance, then visibility.
public class BossSpawner : MonoBehaviour
{
	public GameObject bossPrefab;
	[Tooltip("Parent for the spawned boss (optional).")]
	[SerializeField] private Transform spawnParent;

	[Header("Spawn Rules")]
	[Tooltip("Minimum walking distance (m) from the player.")]
	[SerializeField] private float minSpawnPathDistance = 12f;
	[Tooltip("Maximum walking distance (m) from the player.")]
	[SerializeField] private float maxSpawnPathDistance = 25f;
	[Tooltip("Never spawn closer than this (straight-line m) to the extraction point.")]
	[SerializeField] private float minExitDistance = 10f;
	[Tooltip("Height used when checking whether the player could see the boss at a spot.")]
	[SerializeField] private float bossHeight = 1.9f;
	[Tooltip("What blocks the player's view (walls, furniture).")]
	[SerializeField] private LayerMask sightBlockers = PlayerSight.DefaultBlockers;
	[Tooltip("Random NavMesh points tested in addition to the patrol waypoints.")]
	[SerializeField] private int randomCandidates = 120;

	[Header("Debug")]
	[SerializeField] private bool drawGizmos = true;

	private Vector3? lastSpawn;

	public BossCatAI Spawn(PlayerController player)
	{
		if (bossPrefab == null)
		{
			Debug.LogError("[BossSpawner] bossPrefab is not assigned!", this);
			return null;
		}

		if (!TryFindSpawnPoint(player, out Vector3 position, out Quaternion rotation))
		{
			Debug.LogError("[BossSpawner] No NavMesh spot found for the boss.", this);
			return null;
		}

		lastSpawn = position;
		var boss = Instantiate(bossPrefab, position, rotation, spawnParent);
		boss.name = "Boss";
		return boss.GetComponent<BossCatAI>();
	}

	bool TryFindSpawnPoint(PlayerController player, out Vector3 position, out Quaternion rotation)
	{
		position = default;
		rotation = Quaternion.identity;

		var agent = bossPrefab.GetComponent<NavMeshAgent>();
		var filter = new NavMeshQueryFilter
		{
			agentTypeID = agent != null ? agent.agentTypeID : 0,
			areaMask = NavMesh.AllAreas
		};

		if (!NavMesh.SamplePosition(player.transform.position, out NavMeshHit start, 3f, filter))
		{
			Debug.LogWarning("[BossSpawner] The player isn't near the NavMesh; spawn distances can't be measured.", this);
			return false;
		}

		Camera cam = player.playerCamera;
		var exit = FindAnyObjectByType<ExtractionPoint>();
		var path = new NavMeshPath();

		float bestPenalty = float.MaxValue;
		var best = new List<Vector3>();

		foreach (Vector3 candidate in GatherCandidates())
		{
			if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, filter))
				continue;
			Vector3 p = hit.position;

			if (!NavMesh.CalculatePath(start.position, p, filter, path) || path.status != NavMeshPathStatus.PathComplete)
				continue;

			float distance = PatrolNetwork.PathLength(path);
			float bandError = distance < minSpawnPathDistance ? minSpawnPathDistance - distance
				: distance > maxSpawnPathDistance ? distance - maxSpawnPathDistance
				: 0f;

			bool visible = PlayerSight.CanSeeColumn(cam, p, bossHeight, sightBlockers);
			bool nearExit = exit != null && FlatDistance(p, exit.transform.position) < minExitDistance;

			// Visibility matters most, then the exit, then the distance band.
			float penalty = (visible ? 100000f : 0f) + (nearExit ? 10000f : 0f) + bandError;

			if (penalty < bestPenalty - 0.01f)
			{
				bestPenalty = penalty;
				best.Clear();
				best.Add(p);
			}
			else if (penalty <= bestPenalty + 0.01f)
			{
				best.Add(p);
			}
		}

		if (best.Count == 0)
			return false;

		position = best[Random.Range(0, best.Count)];

		// Face along the way to the player.
		Vector3 facing = player.transform.position - position;
		if (NavMesh.CalculatePath(position, start.position, filter, path) && path.corners.Length >= 2)
			facing = path.corners[1] - path.corners[0];
		facing.y = 0f;
		if (facing.sqrMagnitude > 0.0001f)
			rotation = Quaternion.LookRotation(facing);

		if (bestPenalty > 0f)
			Debug.LogWarning($"[BossSpawner] No spot met every rule (penalty {bestPenalty:0.0}); used the closest match.", this);

		return true;
	}

	List<Vector3> GatherCandidates()
	{
		var candidates = new List<Vector3>();

		var network = FindAnyObjectByType<PatrolNetwork>();
		if (network != null)
			foreach (var waypoint in network.Waypoints)
				candidates.Add(waypoint.transform.position);

		var triangulation = NavMesh.CalculateTriangulation();
		int triangleCount = triangulation.indices.Length / 3;
		for (int i = 0; i < randomCandidates && triangleCount > 0; i++)
		{
			int t = Random.Range(0, triangleCount) * 3;
			Vector3 a = triangulation.vertices[triangulation.indices[t]];
			Vector3 b = triangulation.vertices[triangulation.indices[t + 1]];
			Vector3 c = triangulation.vertices[triangulation.indices[t + 2]];

			float r1 = Random.value;
			float r2 = Random.value;
			if (r1 + r2 > 1f)
			{
				r1 = 1f - r1;
				r2 = 1f - r2;
			}
			candidates.Add(a + r1 * (b - a) + r2 * (c - a));
		}

		return candidates;
	}

	static float FlatDistance(Vector3 a, Vector3 b)
	{
		a.y = 0f;
		b.y = 0f;
		return Vector3.Distance(a, b);
	}

	void OnDrawGizmosSelected()
	{
		if (!drawGizmos || lastSpawn == null)
			return;

		Gizmos.color = new Color(0.6f, 0f, 0.8f);
		Gizmos.DrawWireSphere(lastSpawn.Value + Vector3.up * 0.9f, 0.9f);
	}
}
