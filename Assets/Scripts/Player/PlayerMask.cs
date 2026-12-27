using UnityEngine;

// The disguise. Holding the mask button pulls it on over wearTime; it only fools cats once it is
// fully on. Letting go (or an empty meter) ends the disguise at once, then it slides off.
public class PlayerMask : MonoBehaviour
{
	// True only while the mask is fully on.
	public bool IsMasked { get; private set; }
	// The mask is on, or on its way on.
	public bool IsWanted { get; private set; }
	// 0 = off, 1 = fully on. Drives the sack on screen (MaskFilter).
	public float WearProgress { get; private set; }

	[Header("Timing")]
	[Tooltip("Seconds the button must be held before the mask is on. The wearing animation takes exactly this long.")]
	[SerializeField, Min(0f)] private float wearTime = 0.4f;
	[Tooltip("Seconds the mask takes to slide off the screen. The disguise itself ends at once.")]
	[SerializeField, Min(0f)] private float removeTime = 0.25f;

	[Header("Visuals")]
	public GameObject unmaskedModel;
	public GameObject maskedModel;

	[Header("Debug")]
	[Tooltip("Log every mask change to the console.")]
	[SerializeField] private bool logMaskChanges = false;

	void Update()
	{
		float duration = IsWanted ? wearTime : removeTime;
		float step = duration > 0f ? Time.deltaTime / duration : 1f;
		WearProgress = Mathf.MoveTowards(WearProgress, IsWanted ? 1f : 0f, step);

		if (IsWanted && !IsMasked && WearProgress >= 1f)
			SetMask(true);
	}

	public void ToggleMask()
	{
		SetMaskActive(!IsWanted);
	}

	public void RemoveMask()
	{
		SetMaskActive(false);
	}

	// true starts putting the mask on, false takes it off.
	public void SetMaskActive(bool value)
	{
		IsWanted = value;
		if (!value && IsMasked)
			SetMask(false);
	}

	private void SetMask(bool value)
	{
		IsMasked = value;
		if (logMaskChanges)
			Debug.Log($"[PlayerMask] {gameObject.name} mask {(value ? "ON" : "OFF")}", this);

		unmaskedModel.SetActive(!IsMasked);
		maskedModel.SetActive(IsMasked);
	}
}
