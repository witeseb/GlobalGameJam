using UnityEngine;

// Base for the code-driven cat animation (RegularCatAnimator, BossCatAnimator).
// Each frame, after the AI and the Animator ran, the subclass picks the pose for the AI's current
// state and this class blends into it and puts it on the bones. Purely visual: it only reads the AI.
//
// The poses themselves are static functions of time (RegularCatPoses, BossCatPoses).
[DefaultExecutionOrder(50)]
[RequireComponent(typeof(CatPatrol))]
public abstract class CatAnimator : MonoBehaviour
{
	[Header("Rig")]
	[Tooltip("Root of the rigged model (the parent of the Hips bone).")]
	public Transform model;

	[Header("Blending")]
	[Tooltip("Seconds to blend from one state's pose into the next.")]
	public float blendTime = 0.2f;
	[Tooltip("Seconds to blend between standing and moving.")]
	public float moveBlendTime = 0.2f;

	// Holds the pose completely still (the debug overlay's freeze).
	public bool Paused { get; set; }

	// Preview (the showcase scene): play a chosen motion without the AI. The subclass's preview
	// motion replaces the AI state, and PreviewSpeed replaces the agent's ground speed, so the AI,
	// CatPatrol and NavMeshAgent can all stay disabled. PreviewLookTarget is what the head watches.
	public bool PreviewMode { get; set; }
	public float PreviewSpeed { get; set; }
	public Transform PreviewLookTarget { get; set; }

	protected CatPatrol patrol;
	protected Animator animator;
	protected Transform player;

	protected float time;        // offset per cat, so a group doesn't breathe in sync
	protected float stateTime;   // seconds since the pose state changed
	protected float speed;       // smoothed ground speed, m/s
	protected float moveWeight;  // 0 = standing, 1 = moving
	protected float cycle;       // step cycle, counts up by 1 per two steps

	private CatRig rig;
	private CatPose current;
	private CatPose blendFrom;
	private float blendDuration;
	private int poseState = int.MinValue;
	private float lastYaw;
	private float turnRate;
	private Vector2 gaze;

	// Metres covered per step cycle at the current speed.
	protected abstract float StrideLength { get; }

	// A number that changes whenever a new motion should start (state plus any sub-phase).
	protected abstract int GetPoseState();
	protected abstract CatPose GetPose();
	protected virtual float GetBlendTime(int from, int to) => blendTime;
	protected virtual void OnPoseStateChanged(int from, int to) { }
	protected virtual void OnTick(float dt) { }

	protected virtual void Awake()
	{
		patrol = GetComponent<CatPatrol>();
		animator = GetComponentInChildren<Animator>();

		if (model != null)
			rig = new CatRig(model);
		if (rig == null || !rig.IsValid)
		{
			Debug.LogError($"[CatAnimator] {name}: 'model' has no Hips bone, the cat won't be animated.", this);
			enabled = false;
			return;
		}

		time = Random.Range(0f, 60f);
		lastYaw = transform.eulerAngles.y;
	}

	protected virtual void Start()
	{
		var controller = FindAnyObjectByType<PlayerController>();
		if (controller != null)
			player = controller.transform;
	}

	void LateUpdate()
	{
		// While the game is paused the last pose is simply put back on the bones.
		float dt = Paused ? 0f : Time.deltaTime;
		if (dt > 0f)
		{
			if (animator != null)
				rig.CaptureClip();
			Tick(dt);
		}

		// Every frame, seen or not: the Animator has just overwritten the bones with its own pose.
		rig.Apply(current);
	}

	void Tick(float dt)
	{
		time += dt;
		stateTime += dt;

		float groundSpeed = PreviewMode ? PreviewSpeed : patrol.Agent.velocity.magnitude;
		speed = Mathf.Lerp(speed, groundSpeed, 1f - Mathf.Exp(-12f * dt));
		bool moving = speed > patrol.walkAnimThreshold;
		moveWeight = Mathf.MoveTowards(moveWeight, moving ? 1f : 0f, dt / Mathf.Max(moveBlendTime, 0.01f));

		float yaw = transform.eulerAngles.y;
		turnRate = Mathf.Lerp(turnRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, 1f - Mathf.Exp(-10f * dt));
		lastYaw = yaw;

		// Steps follow the distance covered, so feet don't slide; turning on the spot takes small steps.
		cycle += speed * dt / Mathf.Max(StrideLength, 0.01f);
		cycle += (1f - moveWeight) * TurnStep * 2f * dt;

		OnTick(dt);

		int next = GetPoseState();
		if (next != poseState)
		{
			bool first = poseState == int.MinValue;
			blendDuration = first ? 0f : GetBlendTime(poseState, next);
			blendFrom = current;
			OnPoseStateChanged(poseState, next);
			poseState = next;
			stateTime = 0f;
		}

		CatPose pose = GetPose();
		AddTurnSteps(ref pose);

		current = blendDuration > 0f && stateTime < blendDuration
			? CatPose.Lerp(blendFrom, pose, Mathf.SmoothStep(0f, 1f, stateTime / blendDuration))
			: pose;
	}

	// Starts the current motion over (replays one-shot motions such as a catch or a roar).
	public void RestartMotion()
	{
		if (poseState == int.MinValue)
			return;
		blendFrom = current;
		blendDuration = GetBlendTime(poseState, poseState);
		OnPoseStateChanged(poseState, poseState);
		stateTime = 0f;
	}

	// 0..1: how much the cat is turning on the spot.
	float TurnStep => Mathf.Clamp01((Mathf.Abs(turnRate) - 20f) / 100f);

	void AddTurnSteps(ref CatPose pose)
	{
		float amount = (1f - moveWeight) * TurnStep;
		if (amount <= 0.01f)
			return;

		float step = Mathf.Sin(cycle * Mathf.PI * 2f);
		pose.footL.y += Mathf.Max(step, 0f) * TurnStepHeight * amount;
		pose.footR.y += Mathf.Max(-step, 0f) * TurnStepHeight * amount;
	}

	protected virtual float TurnStepHeight => 0.08f;

	// Smoothed yaw/pitch (degrees) that turn the head toward a world position; pass weight 0 to
	// look straight ahead again. Things behind the cat are ignored.
	protected Vector3 LookAt(Vector3 worldPosition, float weight, float maxYaw, float eyeHeight, float dt)
	{
		Vector2 target = Vector2.zero;
		Vector3 local = transform.InverseTransformPoint(worldPosition) - Vector3.up * eyeHeight;
		float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
		if (weight > 0f && Mathf.Abs(yaw) < 110f)
		{
			float flat = new Vector2(local.x, local.z).magnitude;
			float pitch = -Mathf.Atan2(local.y, Mathf.Max(flat, 0.3f)) * Mathf.Rad2Deg;
			target = new Vector2(Mathf.Clamp(pitch, -20f, 25f), Mathf.Clamp(yaw, -maxYaw, maxYaw)) * weight;
		}
		gaze = Vector2.Lerp(gaze, target, 1f - Mathf.Exp(-8f * dt));
		return new Vector3(gaze.x, gaze.y, 0f);
	}
}
