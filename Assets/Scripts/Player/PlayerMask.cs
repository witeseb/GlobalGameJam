using UnityEngine;

public class PlayerMask : MonoBehaviour
{
	public bool IsMasked { get; private set; }

	[Header("Visuals")]
	public GameObject unmaskedModel;
	public GameObject maskedModel;

	[Header("Debug")]
	[Tooltip("Log every mask change to the console.")]
	[SerializeField] private bool logMaskChanges = false;

	public void ToggleMask()
	{
		SetMaskActive(!IsMasked);
	}

	private void SetMask(bool value)
	{
		IsMasked = value;
		if (logMaskChanges)
			Debug.Log($"[PlayerMask] {gameObject.name} mask {(value ? "ON" : "OFF")}", this);

		unmaskedModel.SetActive(!IsMasked);
		maskedModel.SetActive(IsMasked);
	}
    public void RemoveMask()
    {
        SetMaskActive(false);
    }

    public void SetMaskActive(bool value)
    {
        if (IsMasked == value) return;
        SetMask(value);
    }
}
