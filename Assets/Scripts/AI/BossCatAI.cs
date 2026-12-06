using UnityEngine;
using UnityEngine.Serialization;

// Boss cat brain for the escape phase. BossSpawner spawns it when the Big Cheese is picked up.
// Movement goes through CatPatrol (NavMeshAgent); CatPatrol's own patrol stays switched off.
//
//   Roar --> Chase (at first it hunts the player's real position, seen or not)
//   Chase --lost sight--> walks to the last seen spot --> Sniff --> Patrol (breather) --> Track
//   Track: follows the Big Cheese scent trail (ScentTrail) toward the player's current position
//   Track --reached the player's position without seeing them--> Sniff
//   Sniff / Patrol / Track --seen (mask rules)--> Chase
//   Chase --reached the player--> Catch: game over (no lives against the boss)
//   Chase / Track --the player is under a desk and the boss reached it--> desk slam:
//     DeskGrowl (sniffs hard, "!" icon, growl: the cue to get out) --> DeskWindUp (rears up, jumps)
//     --> DeskSlam (destroys the desk whatever its HP; player still under it = Catch) --> Sniff
//
// Mask rules: seen unmasked = instant chase. Putting the mask on in view = instant chase.
// Masked in view = the boss stops and stares while suspicion builds (slower if the player is frozen);
// at maxSuspicion it chases.
[RequireComponent(typeof(CatPatrol))]
public class BossCatAI : MonoBehaviour
{
	public enum BossState
	{
		Roar,
		Chase,
		Sniff,
		Patrol,
		Track,
		Catch,
		Stopped,
		DeskGrowl,
		DeskWindUp,
		DeskSlam
	}

	[Header("Detection")]
	public VisionSensor vision;
	public float suspicionIncreaseRate = 1.2f;
	public float suspicionDecreaseRate = 0.6f;
	public float maxSuspicion = 3f;
	[Tooltip("Suspicion build-up multiplier while the masked player is frozen (standing still).")]
	public float frozenSuspicionMultiplier = 0.35f;
	public float turnSpeed = 6f;

	[Header("Roar (on spawn)")]
	public float roarDuration = 1.5f;
	[Tooltip("Seconds after the roar during which the boss runs at the player's real position, seen or not.")]
	public float huntDuration = 4f;

	[Header("Chase")]
	[Tooltip("Faster than the player can sprint with the Big Cheese: break line of sight to escape.")]
	public float chaseSpeed = 2.6f;
	[Tooltip("How often (seconds) chase and track paths are recalculated.")]
	public float repathInterval = 0.2f;
	[Tooltip("Seconds the boss keeps following the player's real position after losing sight, so it follows around corners.")]
	public float trackAfterLostSight = 0.5f;
	[Tooltip("Max seconds spent walking to the last seen spot before sniffing anyway.")]
	public float maxTimeToLastSeen = 5f;
	[Tooltip("Seconds the boss waits at the closest point when it can't reach a seen player (e.g. under furniture).")]
	public float unreachableGiveUpTime = 3f;

	[Header("Catch")]
	[Tooltip("Horizontal distance at which the boss catches the player.")]
	public float catchRange = 1.3f;
	public float lungeSpeed = 4f;
	public float lungeTime = 0.25f;

	[Header("Sniff")]
	public float sniffDuration = 2.5f;

	[Header("Patrol (the player's breather)")]
	public float patrolDuration = 8f;
	public float patrolSpeed = 1.4f;
	[Tooltip("Wanders to random spots within this radius of where it sniffed.")]
	public float patrolRadius = 6f;
	public float patrolPauseTime = 1f;

	[Header("Track (scent trail)")]
	[Tooltip("Keep this below the player's walk speed with the Big Cheese (walkSpeed x bigCheeseSpeedMultiplier).")]
	public float trackSpeed = 1.2f;
	[Tooltip("Skips ahead to the freshest scent point within this radius, so the player can't loop it around furniture.")]
	public float scentSkipRadius = 3f;
	[Tooltip("Distance to the player's position that counts as 'reached it' while tracking.")]
	public float reachPlayerDistance = 1.2f;

	[Header("Desk slam (player hiding under a desk)")]
	[Tooltip("Distance from the desk's edge at which the boss stops and starts the slam warning.")]
	public float slamRange = 1.5f;
	[Tooltip("Suspicion: the boss sniffs hard and growls at the desk. The player's cue to get out.")]
	public float slamWarningDuration = 1.5f;
	[Tooltip("Wind-up: it rears up and jumps. The last chance to slip out.")]
	public float slamWindUpDuration = 0.8f;
	[Tooltip("Seconds after the slam before the boss sniffs around for the scent.")]
	public float slamRecoverDuration = 0.8f;
	[Tooltip("Camera shake (degrees) for a player right next to the slam; it fades out over slamShakeRange.")]
	public float slamShakeStrength = 3f;
	public float slamShakeDuration = 0.5f;
	public float slamShakeRange = 15f;

	[Header("Icons (world space, use Billboard)")]
	public GameObject chaseIcon;
	[Tooltip("Shown while sniffing and tracking the scent.")]
	public GameObject noseIcon;
	[Tooltip("Shown while suspicion builds.")]
	[FormerlySerializedAs("suspicionMeterUI")]
	public GameObject suspicionIcon;

	[Header("Audio (optional)")]
	public AudioClip roarClip;
	[Tooltip("Played while sniffing, and repeatedly while tracking. 3D: louder as the boss gets closer.")]
	public AudioClip sniffClip;
	public AudioClip catchClip;
	[Tooltip("Low growl at the start of the desk slam warning.")]
	public AudioClip growlClip;
	[Tooltip("The slam itself (the desk's own break sound plays as well).")]
	public AudioClip slamClip;
	public float trackSniffInterval = 1.6f;
	public float sniffHearingDistance = 25f;

	[Header("Procedural motion (until the model is rigged)")]
	[Tooltip("Model child to tilt and bob. Leave empty to disable.")]
	public Transform model;

	private static readonly int RoarHash = Animator.StringToHash("Roar");
	private static readonly int SniffHash = Animator.StringToHash("Sniff");
	private static readonly int CatchHash = Animator.StringToHash("Catch");
	private static readonly int GrowlHash = Animator.StringToHash("Growl");
	private static readonly int SlamHash = Animator.StringToHash("Slam");

	private Transform player;
	private PlayerController playerController;
	private PlayerMask playerMask;
	private PlayerLives playerLives;
	private ScentTrail scent;
	private CatPatrol patrol;

	private BossState state;
	public BossState State => state;
	public float Suspicion => suspicion;
	public bool IsStaring => staring;

	private float stateTimer;
	private float repathTimer;
	private float suspicion;
	private bool playerWasMaskedLastFrame;
	private bool staring;

	// Chase
	private Vector3 lastSeenPosition;
	private float lostSightTimer;
	private float huntTimer;
	private bool headingToLastSeen;
	private float unreachableTimer;

	// Patrol
	private Vector3 patrolCenter;
	private float pauseTimer;

	// Track
	private float scentCursorTime;
	private float trackTargetTime;
	private bool trackTargetIsPlayer;
	private float sniffSoundTimer;

	// Catch
	private float lungeTimer;

	// Desk slam
	private Desk slamDesk;
	private Vector3 slamPoint;
	public Desk SlamDesk => slamDesk;

	// Audio
	private AudioSource voiceSource;
	private AudioSource sniffSource;

	// Procedural motion
	private Quaternion modelBaseRotation;
	private Vector3 modelBasePosition;
	private Vector3 modelEuler;
	private float modelLift;

	void Awake()
	{
		patrol = GetComponent<CatPatrol>();
		if (vision == null)
			vision = GetComponent<VisionSensor>();

		voiceSource = CreateAudioSource(0.5f, 40f);
		sniffSource = CreateAudioSource(1f, sniffHearingDistance);

		if (model != null)
		{
			modelBaseRotation = model.localRotation;
			modelBasePosition = model.localPosition;
		}
	}

	void Start()
	{
		playerController = FindAnyObjectByType<PlayerController>();
		if (playerController == null)
		{
			Debug.LogError("[BossCatAI] No PlayerController in the scene.", this);
			enabled = false;
			return;
		}

		player = playerController.transform;
		playerMask = playerController.GetComponent<PlayerMask>();
		playerLives = playerController.GetComponent<PlayerLives>();

		scent = playerController.GetComponent<ScentTrail>();
		if (scent == null)
			scent = playerController.gameObject.AddComponent<ScentTrail>();

		if (playerLives != null)
			playerLives.OnGameOver += HandleGameOver;
		else
			Debug.LogWarning("[BossCatAI] No PlayerLives on the player: a catch can't end the game.");

		patrol.StopPatrol();
		playerWasMaskedLastFrame = playerMask != null && playerMask.IsMasked;
		EnterRoar();
	}

	void OnDestroy()
	{
		if (playerLives != null)
			playerLives.OnGameOver -= HandleGameOver;
	}

	void Update()
	{
		switch (state)
		{
			case BossState.Roar:
				HandleRoar();
				break;

			case BossState.Chase:
				HandleChase();
				break;

			case BossState.Sniff:
				if (!HandleDetection())
					HandleSniff();
				break;

			case BossState.Patrol:
				if (!HandleDetection())
					HandlePatrol();
				break;

			case BossState.Track:
				if (!HandleDetection())
					HandleTrack();
				break;

			case BossState.Catch:
				HandleCatch();
				break;

			case BossState.DeskGrowl:
				HandleDeskGrowl();
				break;

			case BossState.DeskWindUp:
				HandleDeskWindUp();
				break;

			case BossState.DeskSlam:
				HandleDeskSlam();
				break;
		}

		playerWasMaskedLastFrame = PlayerMasked;
		UpdateIcons();
	}

	void LateUpdate()
	{
		AnimateModel();
	}

	bool PlayerMasked => playerMask != null && playerMask.IsMasked;

	// ================= DETECTION (mask rules) =================
	// Returns true when the player took the boss's attention this frame (it started chasing or is staring).
	bool HandleDetection()
	{
		if (!vision.CanSeeTarget())
		{
			DecreaseSuspicion();
			if (staring)
			{
				staring = false;
				repathTimer = 0f; // resume what it was doing
			}
			return false;
		}

		// Seen unmasked, or put the mask on in view -> instant chase.
		if (!PlayerMasked || !playerWasMaskedLastFrame)
		{
			EnterChase(hunt: false);
			return true;
		}

		// Masked and lingering -> stop, stare and grow suspicious.
		float rate = playerController.IsFrozen ? frozenSuspicionMultiplier : 1f;
		suspicion = Mathf.Min(suspicion + Time.deltaTime * suspicionIncreaseRate * rate, maxSuspicion);
		if (suspicion >= maxSuspicion)
		{
			EnterChase(hunt: false);
			return true;
		}

		if (!staring)
		{
			staring = true;
			patrol.Stop();
		}
		patrol.FaceDirection(player.position - transform.position, turnSpeed);
		return true;
	}

	void DecreaseSuspicion()
	{
		suspicion = Mathf.Max(suspicion - Time.deltaTime * suspicionDecreaseRate, 0f);
	}

	// ================= ROAR =================
	void EnterRoar()
	{
		SetState(BossState.Roar);
		stateTimer = roarDuration;
		patrol.Stop();
		PlayVoice(roarClip);
		TriggerAnimation(RoarHash);
	}

	void HandleRoar()
	{
		patrol.FaceDirection(player.position - transform.position, turnSpeed * 0.5f);

		stateTimer -= Time.deltaTime;
		if (stateTimer <= 0f)
			EnterChase(hunt: true);
	}

	// ================= CHASE =================
	void EnterChase(bool hunt)
	{
		SetState(BossState.Chase);
		suspicion = 0f;
		lostSightTimer = 0f;
		repathTimer = 0f;
		unreachableTimer = 0f;
		headingToLastSeen = false;
		huntTimer = hunt ? huntDuration : 0f;
		lastSeenPosition = player.position;

		Debug.Log(hunt ? "[BossCatAI] Hunting the player!" : "[BossCatAI] CHASE!");
	}

	void HandleChase()
	{
		bool seen = vision.CanSeeTarget();
		lostSightTimer = seen ? 0f : lostSightTimer + Time.deltaTime;
		huntTimer -= Time.deltaTime;

		bool knowsWhere = seen || lostSightTimer < trackAfterLostSight || huntTimer > 0f;

		if (knowsWhere)
		{
			headingToLastSeen = false;
			lastSeenPosition = player.position;

			// Hiding under a desk: go to the desk and slam it.
			Desk desk = Desk.Under(player.position);
			if (TryStartDeskSlam(desk))
				return;

			repathTimer -= Time.deltaTime;
			if (repathTimer <= 0f)
			{
				repathTimer = repathInterval;
				Vector3 target = desk != null ? desk.ClosestEdgePoint(transform.position, 0.6f) : lastSeenPosition;
				patrol.MoveTo(target, chaseSpeed);
			}
		}
		else
		{
			// Lost the player: go to where it last saw them, then sniff there.
			if (!headingToLastSeen)
			{
				headingToLastSeen = true;
				stateTimer = maxTimeToLastSeen;
				if (!patrol.MoveTo(lastSeenPosition, chaseSpeed))
				{
					EnterSniff();
					return;
				}
			}

			stateTimer -= Time.deltaTime;
			if (patrol.HasArrived || stateTimer <= 0f)
			{
				EnterSniff();
				return;
			}
		}

		if (TryCatchPlayer())
			return;

		// The player is somewhere the boss can't path to (e.g. under furniture):
		// glare at them from the closest point, then give up and sniff around.
		if (seen && patrol.PathIsPartial && patrol.HasArrived)
		{
			patrol.FaceDirection(player.position - transform.position, turnSpeed);
			unreachableTimer += Time.deltaTime;
			if (unreachableTimer >= unreachableGiveUpTime)
				EnterSniff();
		}
		else
		{
			unreachableTimer = 0f;
		}
	}

	// ================= CATCH =================
	bool TryCatchPlayer()
	{
		Vector3 toPlayer = player.position - transform.position;
		float vertical = Mathf.Abs(toPlayer.y);
		toPlayer.y = 0f;

		if (toPlayer.magnitude > catchRange || vertical > 2f)
			return false;

		// Under a desk the player is safe until the boss slams it.
		if (Desk.Under(player.position) != null)
			return false;

		// No catching through walls.
		Vector3 from = transform.position + Vector3.up * 0.5f;
		Vector3 to = player.position + Vector3.up * 0.1f;
		if (Physics.Linecast(from, to, vision.obstacleMask, QueryTriggerInteraction.Ignore))
			return false;

		if (DebugCheats.GodMode)
			return false;

		EnterCatch();
		return true;
	}

	void EnterCatch()
	{
		// State first: TryCatchFatal raises OnGameOver, and HandleGameOver must see we're catching.
		SetState(BossState.Catch);
		lungeTimer = lungeTime;
		patrol.Stop();
		transform.rotation = Quaternion.LookRotation(Flat(player.position - transform.position));

		PlayVoice(catchClip);
		TriggerAnimation(CatchHash);

		Debug.Log("[BossCatAI] The boss caught the player: GAME OVER");

		if (playerLives != null)
			playerLives.TryCatchFatal();
	}

	void HandleCatch()
	{
		if (lungeTimer > 0f)
		{
			lungeTimer -= Time.deltaTime;
			patrol.Agent.Move(transform.forward * lungeSpeed * Time.deltaTime);
		}
	}

	// ================= SNIFF =================
	void EnterSniff()
	{
		SetState(BossState.Sniff);
		stateTimer = sniffDuration;
		patrol.Stop();
		PlaySniff();
		TriggerAnimation(SniffHash);
	}

	void HandleSniff()
	{
		stateTimer -= Time.deltaTime;
		if (stateTimer <= 0f)
			EnterPatrol();
	}

	// ================= PATROL =================
	void EnterPatrol()
	{
		SetState(BossState.Patrol);
		stateTimer = patrolDuration;
		patrolCenter = transform.position;
		pauseTimer = 0f;
		PickPatrolPoint();
	}

	void HandlePatrol()
	{
		stateTimer -= Time.deltaTime;
		if (stateTimer <= 0f)
		{
			EnterTrack();
			return;
		}

		if (pauseTimer > 0f)
		{
			pauseTimer -= Time.deltaTime;
			if (pauseTimer <= 0f)
				PickPatrolPoint();
			return;
		}

		if (patrol.HasArrived)
		{
			patrol.Stop();
			pauseTimer = patrolPauseTime;
		}
	}

	void PickPatrolPoint()
	{
		for (int attempt = 0; attempt < 8; attempt++)
		{
			Vector2 offset = Random.insideUnitCircle * patrolRadius;
			if (offset.magnitude < 1.5f)
				continue;

			if (patrol.MoveTo(patrolCenter + new Vector3(offset.x, 0f, offset.y), patrolSpeed))
				return;
		}
		// Nothing found: HandlePatrol pauses and tries again.
	}

	// ================= TRACK =================
	void EnterTrack()
	{
		SetState(BossState.Track);
		repathTimer = 0f;
		scentCursorTime = float.NegativeInfinity;
		sniffSoundTimer = 0f;
		Debug.Log("[BossCatAI] Tracking the scent...");
	}

	void HandleTrack()
	{
		sniffSoundTimer -= Time.deltaTime;
		if (sniffSoundTimer <= 0f)
		{
			sniffSoundTimer = trackSniffInterval;
			PlaySniff();
		}

		repathTimer -= Time.deltaTime;
		if (repathTimer <= 0f)
		{
			repathTimer = repathInterval;
			var target = scent.GetNextTarget(transform.position, scentSkipRadius, scentCursorTime, out trackTargetIsPlayer);
			trackTargetTime = target.time;
			patrol.MoveTo(target.position, trackSpeed);
		}

		// The smell led it to a desk the player is hiding under: slam it.
		if (TryStartDeskSlam(Desk.Under(player.position)))
			return;

		// Reached the player's position without seeing them: sniff around here.
		if (FlatDistance(transform.position, player.position) <= reachPlayerDistance)
		{
			EnterSniff();
			return;
		}

		if (patrol.HasArrived)
		{
			if (trackTargetIsPlayer)
			{
				// As close as it can get to the player (e.g. they're somewhere it can't walk).
				EnterSniff();
				return;
			}

			// Reached this scent point: only fresher ones count from now on.
			scentCursorTime = trackTargetTime;
			repathTimer = 0f;
		}
	}

	// ================= DESK SLAM =================
	// The boss destroys a desk in one slam, whatever its HP, but always warns first.
	// Once started it commits: if the player slips out during the warning, it still slams.
	bool TryStartDeskSlam(Desk desk)
	{
		if (desk == null || desk.FlatDistanceTo(transform.position) > slamRange)
			return false;

		EnterDeskGrowl(desk);
		return true;
	}

	// 1. Suspicion: stops at the desk, sniffs hard, "!" icon, low growl.
	void EnterDeskGrowl(Desk desk)
	{
		SetState(BossState.DeskGrowl);
		slamDesk = desk;
		suspicion = 0f;
		stateTimer = slamWarningDuration;
		sniffSoundTimer = 0f;
		patrol.Stop();

		PlayVoice(growlClip);
		TriggerAnimation(GrowlHash);
		Debug.Log("[BossCatAI] Smells the player under a desk...");
	}

	void HandleDeskGrowl()
	{
		if (!SlamDeskIntact())
			return;

		patrol.FaceDirection(slamDesk.FloorCenter - transform.position, turnSpeed);

		sniffSoundTimer -= Time.deltaTime;
		if (sniffSoundTimer <= 0f)
		{
			sniffSoundTimer = 0.5f;
			PlaySniff();
		}

		stateTimer -= Time.deltaTime;
		if (stateTimer <= 0f)
			EnterDeskWindUp();
	}

	// 2. Wind-up: rears up and jumps. The last chance to slip out.
	void EnterDeskWindUp()
	{
		SetState(BossState.DeskWindUp);
		stateTimer = slamWindUpDuration;
		TriggerAnimation(SlamHash);
	}

	void HandleDeskWindUp()
	{
		if (!SlamDeskIntact())
			return;

		patrol.FaceDirection(slamDesk.FloorCenter - transform.position, turnSpeed * 2f);

		stateTimer -= Time.deltaTime;
		if (stateTimer <= 0f)
			EnterDeskSlam();
	}

	// 3. Slam: camera shake, crack, dust; the desk is gone. Player still under it = caught.
	void EnterDeskSlam()
	{
		slamPoint = slamDesk.FloorCenter;

		SetState(BossState.DeskSlam);
		stateTimer = slamRecoverDuration;
		lungeTimer = lungeTime;

		slamDesk.Break();
		bool caught = slamDesk.BrokeOnPlayer && !DebugCheats.GodMode;
		slamDesk = null;
		PlayVoice(slamClip);

		float distance = Vector3.Distance(player.position, slamPoint);
		float strength = slamShakeStrength * Mathf.Clamp01(1f - distance / Mathf.Max(slamShakeRange, 0.01f));
		if (strength > 0.05f)
			playerController.ShakeCamera(strength, slamShakeDuration);

		Debug.Log(caught ? "[BossCatAI] SLAM! The player was still under the desk." : "[BossCatAI] SLAM! The desk was empty.");

		if (caught)
			EnterCatch();
	}

	void HandleDeskSlam()
	{
		// Lands where the desk was.
		if (lungeTimer > 0f)
		{
			lungeTimer -= Time.deltaTime;
			Vector3 toDesk = Flat(slamPoint - transform.position);
			if (FlatDistance(slamPoint, transform.position) > 0.3f)
				patrol.Agent.Move(toDesk.normalized * lungeSpeed * Time.deltaTime);
		}

		stateTimer -= Time.deltaTime;
		if (stateTimer <= 0f)
			EnterSniff();
	}

	// The desk disappeared before the slam (debug tools): just sniff around.
	bool SlamDeskIntact()
	{
		if (slamDesk != null && !slamDesk.IsBroken)
			return true;

		slamDesk = null;
		EnterSniff();
		return false;
	}

	// Debug overlay: jump next to a desk and start the slam warning.
	public void DebugSlamDesk(Desk desk)
	{
		if (player == null || desk == null || desk.IsBroken || state == BossState.Catch)
			return;

		if (patrol.TrySampleNavMesh(desk.ClosestEdgePoint(transform.position, 0.6f), out Vector3 spot))
			patrol.Agent.Warp(spot);
		EnterDeskGrowl(desk);
	}

	// ================= EVENTS =================
	void HandleGameOver()
	{
		if (state == BossState.Catch)
			return;

		SetState(BossState.Stopped);
		patrol.Stop();
	}

	// Stops the boss for good (e.g. the player escaped).
	public void StopHunting()
	{
		SetState(BossState.Stopped);
		patrol.Stop();
	}

	// Debug overlay: jump straight into a state.
	public void DebugForceState(BossState next)
	{
		if (player == null)
			return;

		switch (next)
		{
			case BossState.Roar: EnterRoar(); break;
			case BossState.Chase: EnterChase(hunt: true); break;
			case BossState.Sniff: EnterSniff(); break;
			case BossState.Patrol: EnterPatrol(); break;
			case BossState.Track: EnterTrack(); break;
			case BossState.Stopped: StopHunting(); break;
			// Catch isn't forced: it ends the run (use the overlay's game over button instead).
		}
	}

	// ================= HELPERS =================
	void SetState(BossState next)
	{
		state = next;
		staring = false;
	}

	void UpdateIcons()
	{
		bool alert = state == BossState.Roar || state == BossState.Chase || state == BossState.Catch
			|| state == BossState.DeskGrowl || state == BossState.DeskWindUp || state == BossState.DeskSlam;
		bool suspicious = !alert && state != BossState.Stopped && suspicion > 0f;
		bool sniffing = !suspicious && (state == BossState.Sniff || state == BossState.Track);

		SetActive(chaseIcon, alert);
		SetActive(suspicionIcon, suspicious);
		SetActive(noseIcon, sniffing);
	}

	static void SetActive(GameObject go, bool value)
	{
		if (go != null && go.activeSelf != value)
			go.SetActive(value);
	}

	AudioSource CreateAudioSource(float spatialBlend, float maxDistance)
	{
		var source = gameObject.AddComponent<AudioSource>();
		source.playOnAwake = false;
		source.spatialBlend = spatialBlend;
		source.rolloffMode = AudioRolloffMode.Linear;
		source.minDistance = 1f;
		source.maxDistance = maxDistance;
		source.dopplerLevel = 0f;
		return source;
	}

	void PlayVoice(AudioClip clip)
	{
		if (clip != null)
			voiceSource.PlayOneShot(clip);
	}

	void PlaySniff()
	{
		if (sniffClip != null)
			sniffSource.PlayOneShot(sniffClip);
	}

	void TriggerAnimation(int hash)
	{
		Animator animator = patrol.Animator;
		if (animator == null)
			return;

		foreach (var p in animator.parameters)
		{
			if (p.nameHash == hash)
			{
				animator.SetTrigger(hash);
				return;
			}
		}
	}

	// Placeholder motion for the static model: waddle while walking, rear up to roar,
	// nose down while sniffing/tracking, head tilt while suspicious, pounce on a catch.
	void AnimateModel()
	{
		if (model == null)
			return;

		float t = Time.time;
		float walk = Mathf.Clamp01(patrol.Agent.velocity.magnitude / Mathf.Max(chaseSpeed, 0.01f));
		float stepRate = 5f + 5f * walk;

		float pitch = 0f;
		float roll = Mathf.Sin(t * stepRate) * 4f * walk;
		float lift = Mathf.Abs(Mathf.Sin(t * stepRate)) * 0.05f * walk;

		switch (state)
		{
			case BossState.Roar:
				float k = Mathf.Sin(Mathf.Clamp01(1f - stateTimer / Mathf.Max(roarDuration, 0.01f)) * Mathf.PI);
				pitch -= 14f * k;
				lift += 0.15f * k;
				break;
			case BossState.Sniff:
				pitch += 7f + Mathf.Sin(t * 18f) * 3f;
				break;
			case BossState.Track:
				pitch += 4f + Mathf.Sin(t * 14f) * 1.5f;
				break;
			case BossState.Catch:
				pitch += 18f;
				break;
			case BossState.DeskGrowl:
				// Nose down at the desk, trembling with the growl.
				pitch += 10f + Mathf.Sin(t * 22f) * 3f;
				roll += Mathf.Sin(t * 31f) * 2f;
				break;
			case BossState.DeskWindUp:
				// Rear up for the first 60%, then leap.
				float w = Mathf.Clamp01(1f - stateTimer / Mathf.Max(slamWindUpDuration, 0.01f));
				float rear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(w / 0.6f));
				float leap = w > 0.6f ? Mathf.Sin((w - 0.6f) / 0.4f * Mathf.PI * 0.5f) : 0f;
				pitch -= 24f * rear - 10f * leap;
				lift += 0.25f * rear + 0.6f * leap;
				break;
			case BossState.DeskSlam:
				pitch += 22f;
				break;
		}

		if (staring)
			roll += 8f;

		// The slam lands hard: snap down instead of easing.
		float blendRate = state == BossState.DeskSlam ? 30f : 12f;
		float blend = 1f - Mathf.Exp(-blendRate * Time.deltaTime);
		modelEuler = Vector3.Lerp(modelEuler, new Vector3(pitch, 0f, roll), blend);
		modelLift = Mathf.Lerp(modelLift, lift, blend);

		model.localRotation = modelBaseRotation * Quaternion.Euler(modelEuler);
		model.localPosition = modelBasePosition + Vector3.up * modelLift;
	}

	static Vector3 Flat(Vector3 v)
	{
		v.y = 0f;
		return v.sqrMagnitude > 0.0001f ? v : Vector3.forward;
	}

	static float FlatDistance(Vector3 a, Vector3 b)
	{
		a.y = 0f;
		b.y = 0f;
		return Vector3.Distance(a, b);
	}
}
