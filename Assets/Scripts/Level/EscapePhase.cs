using System;
using System.Collections;
using UnityEngine;

// Phase 2: Escape. Picking up the Big Cheese:
//   - alarm moment: stinger, screen shake, music change
//   - regular cats leave: the ones the player can see run away, the rest vanish
//   - the lives HUD is swapped for a boss warning (lives don't apply to the boss)
//   - BossSpawner spawns the boss near the player; it roars and starts hunting
public class EscapePhase : MonoBehaviour
{
	[SerializeField] private PlayerInventory playerInventory;
	[SerializeField] private BossSpawner bossSpawner;
	[Tooltip("Seconds between the alarm and the boss appearing.")]
	[SerializeField] private float bossSpawnDelay = 1f;

	[Header("Alarm")]
	[SerializeField] private AudioClip alarmStinger;
	[SerializeField, Range(0f, 1f)] private float stingerVolume = 1f;
	[Tooltip("Screen shake strength in degrees.")]
	[SerializeField] private float shakeStrength = 1.5f;
	[SerializeField] private float shakeDuration = 0.6f;

	[Header("Music (optional)")]
	[SerializeField] private AudioSource musicSource;
	[SerializeField] private AudioClip escapeMusic;
	[SerializeField] private float musicFadeTime = 0.5f;

	[Header("Regular cats leave")]
	[SerializeField] private float catFleeSpeed = 5f;
	[Tooltip("Seconds out of the player's sight before a fleeing cat is removed.")]
	[SerializeField] private float catUnseenDespawnDelay = 0.25f;
	[Tooltip("Fail-safe: a fleeing cat is removed after this long even if the player still sees it.")]
	[SerializeField] private float catMaxFleeTime = 8f;
	[SerializeField] private LayerMask sightBlockers = PlayerSight.DefaultBlockers;

	[Header("HUD (optional)")]
	[SerializeField] private GameObject livesHud;
	[SerializeField] private GameObject bossWarningHud;

	public bool IsActive { get; private set; }
	public BossCatAI Boss { get; private set; }
	public event Action OnEscapeStarted;

	private PlayerController player;
	private AudioSource stingerSource;

	void Start()
	{
		if (playerInventory == null)
			playerInventory = FindAnyObjectByType<PlayerInventory>();
		if (bossSpawner == null)
			bossSpawner = FindAnyObjectByType<BossSpawner>();

		if (playerInventory == null)
		{
			Debug.LogError("[EscapePhase] No PlayerInventory found; the escape phase can't start.", this);
			return;
		}

		player = playerInventory.GetComponent<PlayerController>();
		playerInventory.OnInventoryChanged += HandleInventoryChanged;

		if (bossWarningHud != null)
			bossWarningHud.SetActive(false);
	}

	void OnDestroy()
	{
		if (playerInventory != null)
			playerInventory.OnInventoryChanged -= HandleInventoryChanged;
	}

	void HandleInventoryChanged(int smallCount, bool hasBigCheese)
	{
		if (hasBigCheese && !IsActive)
			StartEscape();
	}

	public void StartEscape()
	{
		if (IsActive)
			return;

		IsActive = true;
		Debug.Log("[EscapePhase] The Big Cheese is gone: ESCAPE!");

		PlayAlarm();
		SendRegularCatsAway();

		if (livesHud != null)
			livesHud.SetActive(false);
		if (bossWarningHud != null)
			bossWarningHud.SetActive(true);

		OnEscapeStarted?.Invoke();
		StartCoroutine(SpawnBossAfterDelay());
	}

	void PlayAlarm()
	{
		if (alarmStinger != null)
		{
			if (stingerSource == null)
			{
				stingerSource = gameObject.AddComponent<AudioSource>();
				stingerSource.playOnAwake = false;
				stingerSource.spatialBlend = 0f;
			}
			stingerSource.PlayOneShot(alarmStinger, stingerVolume);
		}

		if (player != null)
			player.ShakeCamera(shakeStrength, shakeDuration);

		if (musicSource != null && escapeMusic != null)
			StartCoroutine(SwapMusic());
	}

	IEnumerator SwapMusic()
	{
		float startVolume = musicSource.volume;

		for (float t = 0f; t < musicFadeTime; t += Time.deltaTime)
		{
			musicSource.volume = Mathf.Lerp(startVolume, 0f, t / musicFadeTime);
			yield return null;
		}

		musicSource.clip = escapeMusic;
		musicSource.loop = true;
		musicSource.Play();

		for (float t = 0f; t < musicFadeTime; t += Time.deltaTime)
		{
			musicSource.volume = Mathf.Lerp(0f, startVolume, t / musicFadeTime);
			yield return null;
		}
		musicSource.volume = startVolume;
	}

	void SendRegularCatsAway()
	{
		var cats = FindObjectsByType<RegularCatAI>(FindObjectsInactive.Exclude);
		foreach (var cat in cats)
			cat.LeaveLevel(catFleeSpeed, catMaxFleeTime, catUnseenDespawnDelay, sightBlockers);
	}

	IEnumerator SpawnBossAfterDelay()
	{
		if (bossSpawnDelay > 0f)
			yield return new WaitForSeconds(bossSpawnDelay);

		if (bossSpawner == null)
		{
			Debug.LogError("[EscapePhase] No BossSpawner in the scene: the boss can't spawn.", this);
			yield break;
		}

		if (player == null)
		{
			Debug.LogError("[EscapePhase] The PlayerInventory has no PlayerController: the boss can't spawn.", this);
			yield break;
		}

		var lives = player.GetComponent<PlayerLives>();
		if (lives != null && lives.IsGameOver)
			yield break;

		Boss = bossSpawner.Spawn(player);
	}
}
