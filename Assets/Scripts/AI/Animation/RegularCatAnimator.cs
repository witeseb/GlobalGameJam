using UnityEngine;

// Picks the regular cat's motion from what RegularCatAI and CatPatrol are doing.
[RequireComponent(typeof(RegularCatAI))]
public class RegularCatAnimator : CatAnimator
{
	public enum Motion
	{
		Patrol,
		LookAround,
		Confused,
		Chase,
		Search,
		SearchLook,
		Catch,
		Scratch,
		Startled,
		Flee
	}

	[Header("Walk clip")]
	[Tooltip("Ground speed (m/s) the walk clip was made for. The clip is sped up or slowed down to match the real speed.")]
	public float walkClipSpeed = 1.1f;
	public float maxWalkClipRate = 2.3f;

	[Header("Run")]
	[Tooltip("Metres per run cycle (two steps). Shorter = faster little steps.")]
	public float runStride = 1.45f;

	static readonly int WalkSpeedHash = Animator.StringToHash("WalkSpeed");
	static readonly int IsWalkingHash = Animator.StringToHash("IsWalking");

	// Preview mode (see CatAnimator.PreviewMode): the motion to play instead of the AI's.
	public Motion PreviewMotion { get; set; }

	RegularCatAI ai;
	Vector3 look;
	int swipes;
	float lastScratchProgress;
	bool hasIsWalking;

	protected override float StrideLength => runStride;
	Motion Current => (Motion)GetPoseState();

	protected override void Awake()
	{
		base.Awake();
		ai = GetComponent<RegularCatAI>();

		if (animator != null)
			foreach (var parameter in animator.parameters)
				if (parameter.nameHash == IsWalkingHash)
					hasIsWalking = true;
	}

	protected override int GetPoseState()
	{
		if (PreviewMode)
			return (int)PreviewMotion;

		switch (ai.State)
		{
			case RegularCatAI.RegularCatState.Confused: return (int)Motion.Confused;
			case RegularCatAI.RegularCatState.Chasing: return (int)Motion.Chase;
			case RegularCatAI.RegularCatState.Searching: return (int)(ai.IsLookingAround ? Motion.SearchLook : Motion.Search);
			case RegularCatAI.RegularCatState.Catching: return (int)Motion.Catch;
			case RegularCatAI.RegularCatState.Fleeing: return (int)Motion.Flee;
			case RegularCatAI.RegularCatState.AttackingDesk:
				if (ai.IsStartled) return (int)Motion.Startled;
				return (int)(ai.IsScratching ? Motion.Scratch : Motion.Chase);
			default: return (int)(patrol.IsLookingAround ? Motion.LookAround : Motion.Patrol);
		}
	}

	protected override float GetBlendTime(int from, int to)
	{
		switch ((Motion)to)
		{
			case Motion.Catch: return 0.06f;
			case Motion.Startled: return 0.06f;
			case Motion.Confused: return 0.1f;
			case Motion.LookAround:
			case Motion.Patrol: return 0.3f;
			default: return blendTime;
		}
	}

	protected override void OnPoseStateChanged(int from, int to)
	{
		swipes = 0;
		lastScratchProgress = 0f;
	}

	protected override void OnTick(float dt)
	{
		if (animator != null)
		{
			animator.SetFloat(WalkSpeedHash, Mathf.Clamp(speed / Mathf.Max(walkClipSpeed, 0.01f), 0.5f, maxWalkClipRate));
			// CatPatrol normally drives IsWalking, but it's off in preview.
			if (PreviewMode && hasIsWalking)
				animator.SetBool(IsWalkingHash, speed > patrol.walkAnimThreshold);
		}

		// The AI's progress drops back to 0 each time a scratch lands.
		if (ai.ScratchProgress < lastScratchProgress)
			swipes++;
		lastScratchProgress = ai.ScratchProgress;

		Motion motion = Current;
		bool watching = motion == Motion.Confused || motion == Motion.Chase || motion == Motion.Scratch || motion == Motion.Startled;
		if (PreviewMode)
		{
			bool hasTarget = PreviewLookTarget != null;
			look = LookAt(hasTarget ? PreviewLookTarget.position : transform.position, watching && hasTarget ? 1f : 0f, 45f, 0.9f, dt);
			return;
		}
		Vector3 target = motion == Motion.Chase || player == null ? ai.LastKnownPosition : player.position;
		look = LookAt(target, watching ? 1f : 0f, 45f, 0.9f, dt);
	}

	protected override CatPose GetPose()
	{
		CatPose p = GetMotion();
		p.addHead += look;
		return p;
	}

	CatPose GetMotion()
	{
		float stride = runStride / model.lossyScale.x;

		switch (Current)
		{
			case Motion.LookAround:
				return Moving(RegularCatPoses.LookAround(stateTime, alert: false), RegularCatPoses.Walk(time));
			case Motion.SearchLook:
				return Moving(RegularCatPoses.LookAround(stateTime, alert: true), RegularCatPoses.SearchWalk(time));
			case Motion.Search:
				return Moving(RegularCatPoses.LookAround(stateTime, alert: true), RegularCatPoses.SearchWalk(time));
			case Motion.Confused:
				return RegularCatPoses.Confused(stateTime);
			case Motion.Chase:
				return Moving(RegularCatPoses.Ready(time), RegularCatPoses.Run(time, cycle, stride, chase: true));
			case Motion.Flee:
				return Moving(RegularCatPoses.Startled(1f + time), RegularCatPoses.Run(time, cycle, stride, chase: false));
			case Motion.Catch:
				return RegularCatPoses.Catch(stateTime, ai.lungeTime);
			case Motion.Scratch:
				// In preview there's no AI timer: a swipe lands every scratchInterval.
				float scratches = PreviewMode ? stateTime / Mathf.Max(ai.scratchInterval, 0.01f) : swipes + ai.ScratchProgress;
				return RegularCatPoses.Scratch(time, scratches);
			case Motion.Startled:
				return RegularCatPoses.Startled(stateTime);
			default:
				return Moving(RegularCatPoses.Idle(time), RegularCatPoses.Walk(time));
		}
	}

	CatPose Moving(in CatPose standing, in CatPose moving) =>
		CatPose.Lerp(standing, moving, Mathf.SmoothStep(0f, 1f, moveWeight));
}
