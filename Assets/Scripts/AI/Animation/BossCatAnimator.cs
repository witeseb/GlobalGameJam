using UnityEngine;

// Picks the boss's motion from BossCatAI's state. The bones come from BossRigBuilder
// (menu Tools > Cats > Rebuild Boss Rig), because the boss model has none of its own.
[RequireComponent(typeof(BossCatAI))]
public class BossCatAnimator : CatAnimator
{
	// Pose state for "stopped to stare at the masked player", which isn't an AI state.
	const int StaringState = 100;

	[Header("Steps")]
	[Tooltip("Metres per walk cycle (two steps).")]
	public float walkStride = 0.8f;
	[Tooltip("Metres per run cycle. Its legs are short: longer strides than about 1 m make the feet slide.")]
	public float runStride = 1f;

	// Preview mode (see CatAnimator.PreviewMode): what to play instead of the AI's state.
	public BossCatAI.BossState PreviewState { get; set; }
	public bool PreviewStaring { get; set; }
	// 0..1, how far the stare has built up.
	public float PreviewSuspicion { get; set; }

	BossCatAI ai;
	Vector3 look;

	BossCatAI.BossState State => PreviewMode ? PreviewState : ai.State;
	bool Staring => PreviewMode ? PreviewStaring : ai.IsStaring;
	float Suspicion01 => PreviewMode ? Mathf.Clamp01(PreviewSuspicion) : Mathf.Clamp01(ai.Suspicion / Mathf.Max(ai.maxSuspicion, 0.01f));

	protected override float StrideLength => State == BossCatAI.BossState.Chase ? runStride : walkStride;
	protected override float TurnStepHeight => 0.1f;

	protected override void Awake()
	{
		base.Awake();
		ai = GetComponent<BossCatAI>();
	}

	protected override int GetPoseState() => Staring ? StaringState : (int)State;

	protected override float GetBlendTime(int from, int to)
	{
		switch (to)
		{
			case (int)BossCatAI.BossState.DeskSlam: return 0.04f; // the wind-up already ends in the hit
			case (int)BossCatAI.BossState.Catch: return 0.05f;
			case (int)BossCatAI.BossState.DeskWindUp: return 0.12f;
			case (int)BossCatAI.BossState.Sniff:
			case (int)BossCatAI.BossState.Patrol: return 0.35f;
			default: return blendTime;
		}
	}

	protected override void OnTick(float dt)
	{
		bool watching = Staring || State == BossCatAI.BossState.Chase || State == BossCatAI.BossState.Roar;
		Transform target = PreviewMode ? PreviewLookTarget : player;
		// The head is set into the chest, so it can only turn a little.
		look = target != null ? LookAt(target.position, watching ? 1f : 0f, 18f, 1.2f, dt) : Vector3.zero;
	}

	protected override CatPose GetPose()
	{
		CatPose p = GetMotion();
		p.addHead += look;
		return p;
	}

	CatPose GetMotion()
	{
		float scale = model.lossyScale.x;
		float walk = walkStride / scale;

		if (Staring)
			return BossCatPoses.Stare(time, Suspicion01);

		switch (State)
		{
			case BossCatAI.BossState.Roar:
				return BossCatPoses.Roar(stateTime, ai.roarDuration);
			case BossCatAI.BossState.Chase:
				return Moving(BossCatPoses.Menace(time), BossCatPoses.Chase(time, cycle, runStride / scale));
			case BossCatAI.BossState.Sniff:
				return BossCatPoses.Sniff(stateTime);
			case BossCatAI.BossState.Patrol:
				return Moving(BossCatPoses.LookAround(time), BossCatPoses.Walk(time, cycle, walk));
			case BossCatAI.BossState.Track:
				return Moving(BossCatPoses.Sniff(time), BossCatPoses.TrackWalk(time, cycle, walk));
			case BossCatAI.BossState.DeskGrowl:
				return BossCatPoses.DeskGrowl(stateTime, stateTime / Mathf.Max(ai.slamWarningDuration, 0.01f));
			case BossCatAI.BossState.DeskWindUp:
				return BossCatPoses.DeskWindUp(stateTime, stateTime / Mathf.Max(ai.slamWindUpDuration, 0.01f));
			case BossCatAI.BossState.DeskSlam:
				return BossCatPoses.DeskSlam(stateTime);
			case BossCatAI.BossState.Catch:
				return BossCatPoses.Catch(stateTime);
			default:
				return BossCatPoses.Idle(time);
		}
	}

	CatPose Moving(in CatPose standing, in CatPose moving) =>
		CatPose.Lerp(standing, moving, Mathf.SmoothStep(0f, 1f, moveWeight));
}
