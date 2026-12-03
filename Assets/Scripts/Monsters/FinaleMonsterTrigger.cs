using System.Collections;
using UnityEngine;

/// <summary>
/// Watches the instruments the player has found (grabbed via InstrumentPickup).
/// The moment the LAST one is collected, every MonsterZoneTrigger in the scene spawns
/// its monster at once and they all hunt the player.
/// Put one of these anywhere in the scene.
/// </summary>
public class FinaleMonsterTrigger : MonoBehaviour
{
    [Tooltip("The instruments that must all be found. Leave empty to use every slot of the WheelInventory.")]
    public ItemData[] requiredItems;

    [Tooltip("Pause after the last pickup before the monsters appear.")]
    public float delay = 1.5f;

    [Tooltip("Finale monsters move this much faster (stalk, sprint and flee speed). 1 = normal.")]
    public float monsterSpeedMultiplier = 1.2f;

    [Tooltip("Optional sound played (2D, at the player) when the finale starts.")]
    public AudioClip finaleStinger;

    bool armed;
    bool started;
    WheelInventory inventory;

    IEnumerator Start()
    {
        // Wait one frame so WheelInventory/zones are set up.
        yield return null;

        // Already complete when the scene loads (e.g. coming back later): don't fire.
        armed = !AllFound();
    }

    void Update()
    {
        if (!armed || started) return;
        if (!AllFound()) return;

        started = true;
        StartCoroutine(BeginFinale());
    }

    IEnumerator BeginFinale()
    {
        if (finaleStinger != null && Camera.main != null)
            AudioSource.PlayClipAtPoint(finaleStinger, Camera.main.transform.position, 1f);

        if (delay > 0f) yield return new WaitForSeconds(delay);

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            Debug.LogWarning("[FinaleMonsterTrigger] No active object tagged 'Player'.");
            yield break;
        }

        if (MonsterZoneTrigger.AllZones.Count == 0)
            Debug.LogWarning("[FinaleMonsterTrigger] No MonsterZoneTrigger in the scene.");

        MonsterZoneTrigger.StartFinale(player.transform, monsterSpeedMultiplier);
    }

    bool AllFound()
    {
        ItemData[] required = requiredItems;
        if (required == null || required.Length == 0)
        {
            if (inventory == null) inventory = FindFirstObjectByType<WheelInventory>();
            required = inventory != null ? inventory.items : null;
        }
        if (required == null || required.Length == 0) return false;

        foreach (var item in required)
            if (item != null && !GameSession.UnlockedItems.Contains(item)) return false;
        return true;
    }
}
