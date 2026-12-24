using System;
using System.Collections.Generic;
using UnityEngine;

// Plays cat motions in the showcase through CatAnimator's preview mode (no AI needed).
// Each entry is one or more steps: a looping motion is one step that never ends, a one-shot
// (catch, roar) is one step that restarts after a pause, and the boss's desk slam chains
// growl -> wind-up -> slam. Durations come from the cat's own AI settings, so the preview
// matches the game.
public class ShowcaseAnimation
{
	public class Step
	{
		public Action<CatAnimator> apply;
		public float speed;     // simulated ground speed, m/s (0 = standing)
		public float duration;  // seconds before the next step; 0 = stays until another motion is picked
		public bool rampSuspicion;
	}

	public class Entry
	{
		public string label;
		public readonly List<Step> steps = new List<Step>();
	}

	class Player
	{
		public CatAnimator cat;
		public Entry entry;
		public int step;
		public float timer;
		public Vector3 home;
		public Quaternion homeRotation;
		public float angle;
	}

	public bool WalkInCircle { get; set; }
	public bool LookAtCamera { get; set; } = true;
	public Transform Camera { get; set; }

	readonly Dictionary<CatAnimator, Player> players = new Dictionary<CatAnimator, Player>();

	// ---------------- motion lists ----------------

	public static List<Entry> MotionsFor(CatAnimator cat)
	{
		var list = new List<Entry>();
		if (cat is RegularCatAnimator)
		{
			var ai = cat.GetComponent<RegularCatAI>();
			var patrol = cat.GetComponent<CatPatrol>();
			float walk = patrol != null ? patrol.moveSpeed : 2f;

			list.Add(Loop("Idle", Regular(RegularCatAnimator.Motion.Patrol), 0f));
			list.Add(Loop("Walk", Regular(RegularCatAnimator.Motion.Patrol), walk));
			list.Add(Loop("Look around", Regular(RegularCatAnimator.Motion.LookAround), 0f));
			list.Add(OneShot("Confused", Regular(RegularCatAnimator.Motion.Confused), ai.confusedDuration + 1f));
			list.Add(Loop("Search walk", Regular(RegularCatAnimator.Motion.Search), ai.searchSpeed));
			list.Add(Loop("Search look", Regular(RegularCatAnimator.Motion.SearchLook), 0f));
			list.Add(Loop("Ready (chase)", Regular(RegularCatAnimator.Motion.Chase), 0f));
			list.Add(Loop("Run (chase)", Regular(RegularCatAnimator.Motion.Chase), ai.chaseSpeed));
			list.Add(OneShot("Catch", Regular(RegularCatAnimator.Motion.Catch), ai.catchDuration + 1f));
			list.Add(Loop("Scratch desk", Regular(RegularCatAnimator.Motion.Scratch), 0f));
			list.Add(OneShot("Startled", Regular(RegularCatAnimator.Motion.Startled), ai.breakRecoverTime + 1f));
			list.Add(Loop("Flee", Regular(RegularCatAnimator.Motion.Flee), 5f));
		}
		else if (cat is BossCatAnimator)
		{
			var ai = cat.GetComponent<BossCatAI>();

			list.Add(Loop("Idle", Boss(BossCatAI.BossState.Stopped), 0f));
			list.Add(OneShot("Roar", Boss(BossCatAI.BossState.Roar), ai.roarDuration + 1f));
			list.Add(Loop("Menace (chase)", Boss(BossCatAI.BossState.Chase), 0f));
			list.Add(Loop("Run (chase)", Boss(BossCatAI.BossState.Chase), ai.chaseSpeed));
			list.Add(OneShot("Sniff", Boss(BossCatAI.BossState.Sniff), ai.sniffDuration));
			list.Add(Loop("Look around", Boss(BossCatAI.BossState.Patrol), 0f));
			list.Add(Loop("Patrol walk", Boss(BossCatAI.BossState.Patrol), ai.patrolSpeed));
			list.Add(Loop("Track scent", Boss(BossCatAI.BossState.Track), ai.trackSpeed));

			var stare = new Entry { label = "Stare (suspicion)" };
			stare.steps.Add(new Step { apply = c => SetBoss(c, BossCatAI.BossState.Stopped, staring: true), duration = 3f, rampSuspicion = true });
			list.Add(stare);

			var slam = new Entry { label = "Desk slam" };
			slam.steps.Add(new Step { apply = Boss(BossCatAI.BossState.DeskGrowl), duration = ai.slamWarningDuration });
			slam.steps.Add(new Step { apply = Boss(BossCatAI.BossState.DeskWindUp), duration = ai.slamWindUpDuration });
			slam.steps.Add(new Step { apply = Boss(BossCatAI.BossState.DeskSlam), duration = ai.slamRecoverDuration + 1.2f });
			list.Add(slam);

			list.Add(OneShot("Catch", Boss(BossCatAI.BossState.Catch), 2.2f));
		}
		return list;
	}

	static Entry Loop(string label, Action<CatAnimator> apply, float speed)
	{
		var e = new Entry { label = label };
		e.steps.Add(new Step { apply = apply, speed = speed });
		return e;
	}

	static Entry OneShot(string label, Action<CatAnimator> apply, float replayAfter)
	{
		var e = new Entry { label = label };
		e.steps.Add(new Step { apply = apply, duration = Mathf.Max(replayAfter, 0.5f) });
		return e;
	}

	static Action<CatAnimator> Regular(RegularCatAnimator.Motion motion) =>
		c => { if (c is RegularCatAnimator r) r.PreviewMotion = motion; };

	static Action<CatAnimator> Boss(BossCatAI.BossState state) => c => SetBoss(c, state, staring: false);

	static void SetBoss(CatAnimator c, BossCatAI.BossState state, bool staring)
	{
		if (c is BossCatAnimator b)
		{
			b.PreviewState = state;
			b.PreviewStaring = staring;
		}
	}

	// ---------------- playback ----------------

	public Entry Current(CatAnimator cat) => cat != null && players.TryGetValue(cat, out var p) ? p.entry : null;

	public void Play(CatAnimator cat, Entry entry)
	{
		if (cat == null || entry == null || entry.steps.Count == 0)
			return;

		if (!players.TryGetValue(cat, out var p))
		{
			p = new Player { cat = cat, home = cat.transform.position, homeRotation = cat.transform.rotation };
			players[cat] = p;
		}
		p.entry = entry;
		StartStep(p, 0);
	}

	public void Replay(CatAnimator cat)
	{
		if (cat != null && players.TryGetValue(cat, out var p) && p.entry != null)
			StartStep(p, 0);
	}

	static void StartStep(Player p, int index)
	{
		p.step = index;
		p.timer = 0f;
		Step s = p.entry.steps[index];
		s.apply(p.cat);
		p.cat.PreviewSpeed = s.speed;
		if (p.cat is BossCatAnimator boss)
			boss.PreviewSuspicion = s.rampSuspicion ? 0f : boss.PreviewSuspicion;
		p.cat.RestartMotion();
	}

	// Scaled time, so the time scale slider slows the motions down too.
	public void Tick(float dt)
	{
		List<CatAnimator> gone = null;
		foreach (var pair in players)
		{
			Player p = pair.Value;
			if (p.cat == null)
			{
				(gone ??= new List<CatAnimator>()).Add(pair.Key);
				continue;
			}

			p.cat.PreviewLookTarget = LookAtCamera ? Camera : null;

			Step s = p.entry.steps[p.step];
			p.timer += dt;
			if (s.rampSuspicion && p.cat is BossCatAnimator boss)
				boss.PreviewSuspicion = Mathf.Clamp01(p.timer / Mathf.Max(s.duration, 0.01f));
			if (s.duration > 0f && p.timer >= s.duration)
				StartStep(p, (p.step + 1) % p.entry.steps.Count);

			MoveOnCircle(p, dt);
			UpdateIcons(p.cat);
		}

		if (gone != null)
			foreach (var cat in gone)
				players.Remove(cat);
	}

	// The icons the AI would show in this state (the AI itself is off).
	static void UpdateIcons(CatAnimator cat)
	{
		if (cat is RegularCatAnimator regular)
		{
			var ai = regular.GetComponent<RegularCatAI>();
			if (ai == null)
				return;
			var m = regular.PreviewMotion;
			bool chase = m == RegularCatAnimator.Motion.Chase || m == RegularCatAnimator.Motion.Catch || m == RegularCatAnimator.Motion.Scratch;
			bool question = m == RegularCatAnimator.Motion.Confused || m == RegularCatAnimator.Motion.Search || m == RegularCatAnimator.Motion.SearchLook;
			ShowcaseExhibit.SetActive(chase, ai.chaseIcon);
			ShowcaseExhibit.SetActive(question, ai.questionMarkIcon);
		}
		else if (cat is BossCatAnimator boss)
		{
			var ai = boss.GetComponent<BossCatAI>();
			if (ai == null)
				return;
			var st = boss.PreviewState;
			bool chase = st == BossCatAI.BossState.Roar || st == BossCatAI.BossState.Chase || st == BossCatAI.BossState.Catch
				|| st == BossCatAI.BossState.DeskGrowl || st == BossCatAI.BossState.DeskWindUp || st == BossCatAI.BossState.DeskSlam;
			bool suspicion = !chase && boss.PreviewStaring && boss.PreviewSuspicion > 0f;
			bool nose = !chase && !suspicion && (st == BossCatAI.BossState.Sniff || st == BossCatAI.BossState.Track);
			ShowcaseExhibit.SetActive(chase, ai.chaseIcon);
			ShowcaseExhibit.SetActive(suspicion, ai.suspicionIcon);
			ShowcaseExhibit.SetActive(nose, ai.noseIcon);
		}
	}

	// Walking motions either step on the spot (like a treadmill) or walk a circle around home.
	void MoveOnCircle(Player p, float dt)
	{
		Transform t = p.cat.transform;
		float speed = p.cat.PreviewSpeed;
		if (WalkInCircle && speed > 0.01f)
		{
			float radius = p.cat is BossCatAnimator ? 3f : 2f;
			p.angle += speed / radius * dt;
			Vector3 offset = new Vector3(Mathf.Sin(p.angle), 0f, Mathf.Cos(p.angle)) * radius;
			// The circle passes through home: angle 0 is home itself.
			Vector3 start = Vector3.forward * radius;
			Vector3 tangent = new Vector3(Mathf.Cos(p.angle), 0f, -Mathf.Sin(p.angle));
			t.SetPositionAndRotation(p.home - start + offset, Quaternion.LookRotation(tangent));
			return;
		}

		// Back home, facing the front again.
		float k = 1f - Mathf.Exp(-6f * dt);
		t.SetPositionAndRotation(Vector3.Lerp(t.position, p.home, k), Quaternion.Slerp(t.rotation, p.homeRotation, k));
		if ((t.position - p.home).sqrMagnitude < 0.0001f)
			p.angle = 0f;
	}
}
