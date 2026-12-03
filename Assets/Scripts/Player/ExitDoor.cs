using System.Collections;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Exit zone. When the player walks into the box collider:
///   * all required instruments found (grabbed via InstrumentPickup) -> load the next scene,
///   * otherwise -> show a message in front of the player's eyes for a few seconds.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class ExitDoor : MonoBehaviour
{
    [Header("Requirement")]
    [Tooltip("The instruments the player must have found. Leave empty to use every slot of the WheelInventory.")]
    public ItemData[] requiredItems;

    [Header("Next Scene")]
    [Tooltip("Optional: fades to black and loads its Next Scene.")]
    public GameFlowManager flow;
    [Tooltip("Used when no GameFlowManager is assigned. Must be in the Build Profiles scene list.")]
    public string nextScene;

    [Header("Message")]
    [Tooltip("{0} = instruments found, {1} = instruments required.")]
    public string lockedMessage = "Find all the instruments before leaving.\n{0} / {1} found";
    public float messageDuration = 3f;
    [Tooltip("Optional: your own world-space TextMeshPro. One is created automatically when empty.")]
    public TextMeshPro messageText;
    public float messageDistance = 1.5f;

    bool leaving;
    Coroutine hideRoutine;

    void Reset()
    {
        GetComponent<BoxCollider>().isTrigger = true;
    }

    void Awake()
    {
        GetComponent<BoxCollider>().isTrigger = true;
        if (messageText != null) messageText.gameObject.SetActive(false);
    }

    void OnTriggerEnter(Collider other)
    {
        if (leaving || !IsPlayer(other)) return;

        ItemData[] required = GetRequired();
        int found = CountFound(required);

        if (found >= required.Length)
        {
            leaving = true;
            if (flow != null) flow.Advance();
            else if (!string.IsNullOrEmpty(nextScene)) SceneManager.LoadScene(nextScene);
            else Debug.LogWarning("[ExitDoor] No GameFlowManager or Next Scene assigned.");
        }
        else
        {
            ShowMessage(string.Format(lockedMessage, found, required.Length));
        }
    }

    // ---------------------------------------------------------------- checks

    static bool IsPlayer(Collider other)
    {
        if (other.GetComponentInParent<XROrigin>() != null) return true;
        return other.transform.root.CompareTag("Player");
    }

    ItemData[] GetRequired()
    {
        if (requiredItems != null && requiredItems.Length > 0) return requiredItems;

        var inventory = FindFirstObjectByType<WheelInventory>();
        if (inventory != null && inventory.items != null) return inventory.items;

        Debug.LogWarning("[ExitDoor] No Required Items set and no WheelInventory found.");
        return new ItemData[0];
    }

    static int CountFound(ItemData[] required)
    {
        int found = 0;
        foreach (var item in required)
            if (item == null || GameSession.UnlockedItems.Contains(item)) found++;
        return found;
    }

    // ---------------------------------------------------------------- message

    void ShowMessage(string text)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        if (messageText == null) messageText = CreateText();

        // Place it in front of the eyes, facing the player.
        Transform head = cam.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f) forward = head.forward;
        forward.Normalize();

        messageText.transform.SetParent(head, true);
        messageText.transform.position = head.position + forward * messageDistance;
        messageText.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

        messageText.text = text;
        messageText.gameObject.SetActive(true);

        if (hideRoutine != null) StopCoroutine(hideRoutine);
        hideRoutine = StartCoroutine(HideAfter(messageDuration));
    }

    IEnumerator HideAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (messageText != null) messageText.gameObject.SetActive(false);
        hideRoutine = null;
    }

    static TextMeshPro CreateText()
    {
        var go = new GameObject("ExitDoor Message");
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.fontSize = 1.2f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = Color.black;
        tmp.rectTransform.sizeDelta = new Vector2(2f, 0.6f);
        go.SetActive(false);
        return tmp;
    }
}
