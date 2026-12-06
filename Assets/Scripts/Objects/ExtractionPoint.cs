using System;
using UnityEngine;

public class ExtractionPoint : MonoBehaviour
{
	// Raised once when the player reaches the exit with the Big Cheese (GameMenuController shows the win screen).
	public static event Action OnEscaped;

	private bool escaped;

	private void OnTriggerEnter(Collider other)
	{
		var inventory = other.GetComponent<PlayerInventory>();
		if (!inventory)
			return;

		if (inventory.HasBigCheese)
		{
			if (escaped)
				return;
			escaped = true;
			Debug.Log("YOU ESCAPED WITH THE BIG CHEESE!");

			// The run is won: the boss mustn't catch the player afterwards.
			var boss = FindAnyObjectByType<BossCatAI>();
			if (boss != null)
				boss.StopHunting();

			OnEscaped?.Invoke();
		}
		else
		{
			Debug.Log("You need the BIG CHEESE first!");
		}
	}
}
