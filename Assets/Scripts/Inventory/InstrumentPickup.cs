using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Put this on an instrument placed somewhere on the map (the object must have an XRGrabInteractable).
/// The first time the player grabs it, its slot in the WheelInventory is unlocked, and this very
/// object becomes the slot's item (so summoning it later brings THIS object back, no duplicate).
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class InstrumentPickup : MonoBehaviour
{
    [Tooltip("The ItemData of the wheel slot this instrument unlocks.")]
    public ItemData item;

    [Tooltip("Optional. The world object matching the ItemData's Second Prefab (e.g. the bow next to the violin). " +
             "It becomes the slot's second item.")]
    public GameObject secondObject;

    [Tooltip("Optional. Found automatically if left empty.")]
    public WheelInventory inventory;

    XRGrabInteractable grab;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();

        if (!TryGetComponent<ItemInstance>(out var instance))
            instance = gameObject.AddComponent<ItemInstance>();
        instance.data = item;
    }

    void OnEnable()  => grab.selectEntered.AddListener(OnGrabbed);
    void OnDisable() => grab.selectEntered.RemoveListener(OnGrabbed);

    void OnGrabbed(SelectEnterEventArgs args)
    {
        if (item == null) return;

        if (inventory == null || !inventory.isActiveAndEnabled) inventory = WheelInventory.Find();
        if (inventory == null)
        {
            Debug.LogWarning("[InstrumentPickup] No WheelInventory in the scene.");
            return;
        }

        inventory.Unlock(item, gameObject, secondObject);

        // Only the first grab matters.
        grab.selectEntered.RemoveListener(OnGrabbed);
        enabled = false;
    }
}
