using UnityEngine;

public class ExtractionPoint : MonoBehaviour
{
	private void OnTriggerEnter(Collider other)
	{
		var inventory = other.GetComponent<PlayerInventory>();
		if (!inventory)
			return;

		if (inventory.HasBigCheese)
		{
			Debug.Log("YOU ESCAPED WITH THE BIG CHEESE!");

			// The run is won: the boss mustn't catch the player afterwards.
			var boss = FindAnyObjectByType<BossCatAI>();
			if (boss != null)
				boss.StopHunting();

			// TODO: Win Screen
		}
		else
		{
			Debug.Log("You need the BIG CHEESE first!");
		}
	}
}
