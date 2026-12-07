using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Radial (wheel) "summon" inventory.
/// Hold openAction (left hand) -> wheel appears in front of the eyes.
/// Right thumbstick            -> highlights a slot.
/// Release on a slot           -> that slot's item is spawned (first time) or teleported
///                                to the right hand from wherever it is, then grabbed.
///                                If the ItemData has a Second Prefab, it is summoned too
///                                and goes to the left hand.
/// Slots never empty: each slot owns persistent objects (one, or two).
/// Turn/move providers listed in disableWhileOpen are disabled while the wheel is open.
/// Also exposes PullWorldObject() to fly any scene object into the right hand.
/// </summary>
public class WheelInventory : MonoBehaviour
{
    [Header("Inventory Slots")]
    [Tooltip("One entry per slot. Empty (None) = unused slot. Use each ItemData in only one slot.")]
    public ItemData[] items;

    [Header("Unlocking")]
    [Tooltip("ON: a slot stays locked until its instrument is found and grabbed in the world " +
             "(InstrumentPickup). The wheel won't open while every slot is locked.")]
    public bool lockedUntilFound = true;
    [Tooltip("Optional icon for locked slots. Empty = blank slot.")]
    public Sprite lockedIcon;

    [Header("Input")]
    [Tooltip("Hold to open the wheel, e.g. <XRController>{LeftHand}/primaryButton")]
    public InputActionProperty openAction;
    [Tooltip("Thumbstick used to choose a slot, e.g. <XRController>{RightHand}/thumbstick. " +
             "Use your own action, not the XRI default Turn/Move actions (OnDisable disables this action).")]
    public InputActionProperty selectStickAction;

    [Header("References")]
    public Transform leftHand;
    public XRInteractionManager interactionManager;
    public XRBaseInteractor rightInteractor;
    [Tooltip("Needed only for items with a Second Prefab. Receives the second object.")]
    public XRBaseInteractor leftInteractor;
    public GameObject wheelRoot;
    public Image[] slotImages;
    public GameObject[] selectedHighlights;   // one "Selected" object per slot
    [Tooltip("The picture each slot shows (same order as Slot Images). Empty entries use the item's Icon.")]
    public Sprite[] slotArtwork;

    [Header("Look")]
    public Color normalColor = Color.white;
    public Color highlightColor = new Color(1f, 0.85f, 0.2f, 1f);
    public Color emptySlotColor = new Color(0.2f, 0.2f, 0.2f, 0.4f);
    public float deadZone = 0.4f;
    public Vector3 offsetFromHand = new Vector3(0f, 0.1f, 0.15f);

    [Header("Placement")]
    [Tooltip("How far in front of the eyes the wheel is shown (metres).")]
    public float viewDistance = 0.45f;

    [Header("Summon Animation")]
    public float flyDuration = 0.2f;

    [Header("Spawn Origin")]
    [Tooltip("ON: first-time spawn comes out of the wheel. OFF: out of the left hand.")]
    public bool spawnFromWheel = true;

    [Header("Debug")]
    [Tooltip("Print to the Console why a summon did or didn't happen.")]
    public bool debugLogs = true;

    [Header("Locomotion Lock")]
    [Tooltip("Drag turn/move providers here. They are disabled while the wheel is open.")]
    public Behaviour[] disableWhileOpen;

    /// <summary>True while the wheel is open.</summary>
    public bool IsOpen => open;

    int hovered = -1;
    bool open;
    Camera cam;

    GameObject[] spawned;    // live copy of the main prefab, per slot
    GameObject[] spawned2;   // live copy of the second prefab, per slot
    int[] pending;           // flights still running per slot (blocks double-triggers)

    // ---------------------------------------------------------------- lifecycle

    void OnEnable()
    {
        openAction.action?.Enable();
        selectStickAction.action?.Enable();
    }

    void OnDisable()
    {
        openAction.action?.Disable();
        selectStickAction.action?.Disable();
        SetLocomotionBlocked(false);   // never leave the player unable to turn/move
    }

    /// <summary>
    /// The wheel the game should use: an enabled one that has its wheel UI.
    /// Use this instead of FindFirstObjectByType, in case a scene holds a second, half-set-up copy.
    /// </summary>
    public static WheelInventory Find()
    {
        WheelInventory fallback = null;
        foreach (var w in FindObjectsByType<WheelInventory>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!w.isActiveAndEnabled) continue;
            if (w.wheelRoot != null) return w;
            if (fallback == null) fallback = w;
        }
        return fallback;
    }

    void Awake()
    {
        CacheAuthoredSlotSprites();

        // A copy without wheel UI is useless next to one that has it: switch it off so only one
        // wheel reacts to the button (otherwise both would try to summon).
        if (wheelRoot == null)
        {
            foreach (var other in FindObjectsByType<WheelInventory>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (other != this && other.wheelRoot != null)
                {
                    Debug.Log($"[WheelInventory] '{name}' has no Wheel Root; using '{other.name}' instead and disabling this copy.");
                    if (lockedUntilFound != other.lockedUntilFound)
                        Debug.LogWarning($"[WheelInventory] 'Locked Until Found' is {(lockedUntilFound ? "on" : "off")} on '{name}', " +
                                         $"but this copy is not used. Change it on '{other.name}' instead (it is {(other.lockedUntilFound ? "on" : "off")}).", other);
                    enabled = false;
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Fills in any missing references from the scene's XR rig, so the wheel keeps working
    /// after the XR Origin is replaced (links to the old rig get cleared).
    /// </summary>
    public void ResolveReferences()
    {
        if (interactionManager == null)
            interactionManager = FindFirstObjectByType<XRInteractionManager>();

        if (rightInteractor == null || leftInteractor == null)
        {
            // Include inactive objects: the XR Input Modality Manager keeps the controller objects
            // switched off until the controllers are tracked, so at Start they are often inactive.
            foreach (var interactor in FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                // Prefer the hand's main (near-far / direct) interactor over teleport/poke/UI ones.
                string typeName = interactor.GetType().Name;
                bool preferred = typeName.Contains("NearFar") || typeName.Contains("Direct");

                if (interactor.handedness == InteractorHandedness.Right &&
                    (rightInteractor == null || (preferred && !IsPreferred(rightInteractor))))
                    rightInteractor = interactor;
                else if (interactor.handedness == InteractorHandedness.Left &&
                    (leftInteractor == null || (preferred && !IsPreferred(leftInteractor))))
                    leftInteractor = interactor;
            }
        }

        if (leftHand == null && leftInteractor != null) leftHand = leftInteractor.transform;

        // Turn/move providers to freeze while the wheel is open: whatever is assigned in the
        // Inspector PLUS every turn/move provider in the scene (the right stick selects slots,
        // so it must never also turn the camera).
        var list = new System.Collections.Generic.List<Behaviour>();
        if (disableWhileOpen != null)
            foreach (var b in disableWhileOpen) if (b != null && !list.Contains(b)) list.Add(b);

        foreach (var b in FindObjectsByType<Behaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string n = b.GetType().Name;
            if ((n.Contains("TurnProvider") || n.Contains("MoveProvider")) && !list.Contains(b))
                list.Add(b);
        }
        disableWhileOpen = list.ToArray();

        Log($"Using right hand '{(rightInteractor ? rightInteractor.name : "NONE")}', " +
            $"left hand '{(leftInteractor ? leftInteractor.name : "NONE")}', " +
            $"manager '{(interactionManager ? interactionManager.name : "NONE")}', " +
            $"{disableWhileOpen.Length} locomotion provider(s) frozen while open.");

        if (rightInteractor == null)
            Debug.LogWarning("[WheelInventory] No right-hand interactor found: summoning won't work.");
        if (interactionManager == null)
            Debug.LogWarning("[WheelInventory] No XR Interaction Manager found: summoned items can't be grabbed.");
    }

    static bool IsPreferred(XRBaseInteractor i)
    {
        string n = i.GetType().Name;
        return n.Contains("NearFar") || n.Contains("Direct");
    }

    void Start()
    {
        cam = Camera.main;
        ResolveReferences();

        int count = items != null ? items.Length : 0;
        spawned = new GameObject[count];
        spawned2 = new GameObject[count];
        pending = new int[count];

        // Instruments already lying in this scene become their slot's item right away, so
        // summoning brings THAT object (no duplicate), even before it's been grabbed.
        foreach (var pickup in FindObjectsByType<InstrumentPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            int slot = (pickup.item != null && items != null) ? System.Array.IndexOf(items, pickup.item) : -1;
            if (slot < 0) continue;
            if (spawned[slot] == null) spawned[slot] = pickup.gameObject;
            if (spawned2[slot] == null && pickup.secondObject != null) spawned2[slot] = pickup.secondObject;
        }

        if (wheelRoot) wheelRoot.SetActive(false);
        RefreshAllSlotsUI();
    }

    void Update()
    {
        bool pressed = forceOpenForTest || (openAction.action != null && openAction.action.IsPressed());
        if (pressed && !open && AnyUnlocked()) OpenWheel();
        else if (!pressed && open) CloseWheel();

        if (open) UpdateHover();
    }

    // ---------------------------------------------------------------- wheel

    void OpenWheel()
    {
        open = true;
        hovered = -1;

        if (wheelRoot == null)
        {
            Debug.LogWarning("[WheelInventory] 'Wheel Root' is not assigned, nothing to show.");
            return;
        }

        SetLocomotionBlocked(true);

        // Show the wheel FIRST, then refresh the icons: a UI refresh must never be
        // able to stop the wheel from appearing.
        PlaceWheel();
        wheelRoot.SetActive(true);
        RefreshAllSlotsUI();
    }

    void CloseWheel()
    {
        open = false;
        SetLocomotionBlocked(false);

        if (wheelRoot != null) wheelRoot.SetActive(false);

        if (hovered >= 0 && items != null && hovered < items.Length)
            HandleSlotAction(hovered);
        else if (debugLogs)
            Debug.Log("[WheelInventory] Wheel closed with no slot selected (tilt the right stick toward a slot first).");

        hovered = -1;
    }

    bool[] locomotionWasEnabled;
    bool locomotionBlocked;

    void SetLocomotionBlocked(bool blocked)
    {
        if (disableWhileOpen == null || blocked == locomotionBlocked) return;
        locomotionBlocked = blocked;

        if (blocked)
        {
            // Remember each provider's state so closing the wheel restores it exactly
            // (e.g. a snap-turn provider that was switched off on purpose stays off).
            locomotionWasEnabled = new bool[disableWhileOpen.Length];
            for (int i = 0; i < disableWhileOpen.Length; i++)
            {
                var b = disableWhileOpen[i];
                if (b == null) continue;
                locomotionWasEnabled[i] = b.enabled;
                b.enabled = false;
            }
        }
        else
        {
            for (int i = 0; i < disableWhileOpen.Length; i++)
            {
                var b = disableWhileOpen[i];
                if (b == null) continue;
                b.enabled = locomotionWasEnabled == null || i >= locomotionWasEnabled.Length || locomotionWasEnabled[i];
            }
        }
    }

    void UpdateHover()
    {
        if (cam == null) cam = Camera.main;
        if (wheelRoot == null) return;

        PlaceWheel();

        Vector2 stick = selectStickAction.action != null
            ? selectStickAction.action.ReadValue<Vector2>()
            : Vector2.zero;

        int slotCount = items != null ? items.Length : 0;

        // Stick back in the centre: KEEP the last chosen slot, so letting go of the stick
        // before the open button still summons it.
        if (stick.magnitude <= deadZone || slotCount == 0) return;

        int newHover = SlotForStick(stick);
        if (newHover < 0 || newHover == hovered) return;
        hovered = newHover;
        RefreshAllSlotsUI();
    }

    /// <summary>
    /// The slot whose picture lies in the stick's direction on the wheel.
    /// Uses where each slot's picture actually sits (so the trumpet drawn on the left is
    /// chosen by pushing left), and skips empty slots in the item list.
    /// </summary>
    /// <summary>
    /// Where a picture sits around the wheel's centre AS THE PLAYER SEES IT (x = right, y = up),
    /// measured with the head's own right/up, so any rotation inside the wheel object doesn't matter.
    /// </summary>
    public Vector2 ScreenDirectionOf(Transform picture)
    {
        Vector3 centre = slotImages != null && wheelRoot != null ? WheelCentre() : picture.position;
        Vector3 d = picture.position - centre;
        Transform view = cam != null ? cam.transform : (Camera.main != null ? Camera.main.transform : null);
        if (view == null)
        {
            Vector3 local = wheelRoot.transform.InverseTransformPoint(picture.position);
            return new Vector2(local.x, local.y);
        }
        return new Vector2(Vector3.Dot(d, view.right), Vector3.Dot(d, view.up));
    }

    // Centre of the wheel = middle of the slot pictures (robust even if the root's pivot is off-centre).
    Vector3 WheelCentre()
    {
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var img in slotImages) if (img != null) { sum += img.transform.position; n++; }
        return n > 0 ? sum / n : wheelRoot.transform.position;
    }

    public int SlotForStick(Vector2 stick)
    {
        int best = -1;
        float bestAngle = float.MaxValue;
        Vector2 dir = stick.normalized;

        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] == null) continue;

            Vector2 slotDir;
            if (slotImages != null && i < slotImages.Length && slotImages[i] != null)
            {
                slotDir = ScreenDirectionOf(slotImages[i].transform);
            }
            else
            {
                // No picture: fall back to even spacing, 0 = up, clockwise.
                int filled = 0;
                foreach (var it in items) if (it != null) filled++;
                float a = (360f / Mathf.Max(1, filled)) * i * Mathf.Deg2Rad;
                slotDir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            }
            if (slotDir.sqrMagnitude < 1e-8f) continue;

            float diff = Vector2.Angle(dir, slotDir);
            if (diff < bestAngle) { bestAngle = diff; best = i; }
        }
        return best;
    }

    /// <summary>
    /// Keeps the wheel directly in front of the player's eyes so it is always visible
    /// while the open button is held. Falls back to the left hand when there is no camera.
    /// </summary>
    void PlaceWheel()
    {
        if (wheelRoot == null) return;

        if (cam == null)
        {
            if (leftHand == null) return;
            wheelRoot.transform.SetPositionAndRotation(
                leftHand.TransformPoint(offsetFromHand), leftHand.rotation);
            return;
        }

        Transform head = cam.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f) forward = head.forward;
        else forward.Normalize();

        float distance = viewDistance > 0.05f ? viewDistance : 0.45f;
        Vector3 position = head.position + forward * distance;

        wheelRoot.transform.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(position - head.position, Vector3.up));
    }

    // ---------------------------------------------------------------- unlocking

    public bool IsUnlocked(int slot)
    {
        if (items == null || slot < 0 || slot >= items.Length || items[slot] == null) return false;
        return !lockedUntilFound || GameSession.UnlockedItems.Contains(items[slot]);
    }

    bool AnyUnlocked()
    {
        if (items == null) return false;
        for (int i = 0; i < items.Length; i++)
            if (IsUnlocked(i)) return true;
        return false;
    }

    /// <summary>
    /// Called by InstrumentPickup the first time a world instrument is grabbed.
    /// Unlocks the slot and adopts the world object(s) as the slot's persistent item,
    /// so summoning later brings back that same object instead of spawning a copy.
    /// </summary>
    public void Unlock(ItemData data, GameObject worldObject = null, GameObject secondWorldObject = null)
    {
        if (data == null) return;
        GameSession.UnlockedItems.Add(data);

        int slot = items != null ? System.Array.IndexOf(items, data) : -1;
        if (slot < 0)
        {
            Debug.LogWarning($"[WheelInventory] '{data.name}' was unlocked but is not in any slot.");
            return;
        }

        if (spawned != null && slot < spawned.Length)
        {
            if (spawned[slot] == null && worldObject != null) spawned[slot] = worldObject;
            if (spawned2[slot] == null && secondWorldObject != null) spawned2[slot] = secondWorldObject;
        }

        RefreshAllSlotsUI();
    }

    // ---------------------------------------------------------------- summon

    void HandleSlotAction(int slot)
    {
        string itemName = items[slot] != null ? items[slot].name : "(empty)";

        if (items[slot] == null || items[slot].prefab == null)
        {
            Log($"Slot {slot} is empty or its item has no Prefab.");
            return;
        }
        if (!IsUnlocked(slot))
        {
            Log($"'{itemName}' is still locked: grab it in the world first.");
            return;
        }
        if (rightInteractor == null || interactionManager == null) ResolveReferences();   // try again
        if (rightInteractor == null || interactionManager == null)
        {
            Debug.LogWarning("[WheelInventory] Can't summon: Right Interactor or Interaction Manager is missing.");
            return;
        }
        if (!rightInteractor.isActiveAndEnabled)
        {
            Log($"Can't summon '{itemName}': the right hand ('{rightInteractor.name}') isn't active (controller not tracked?).");
            return;
        }
        if (rightInteractor.hasSelection)
        {
            Log($"Can't summon '{itemName}': the right hand ('{rightInteractor.name}') is already holding " +
                $"'{rightInteractor.interactablesSelected[0].transform.name}'.");
            return;
        }
        if (pending != null && slot < pending.Length && pending[slot] > 0)
        {
            Log($"'{itemName}' is still flying in.");
            return;
        }

        Log($"Summoning '{itemName}' to '{rightInteractor.name}'.");
        SummonItem(slot);
    }

    /// <summary>Self-test only: keeps the wheel open as if the button were held.</summary>
    [System.NonSerialized] public bool forceOpenForTest;

    /// <summary>Self-test only: highlight a slot as if the stick pointed at it (-1 = none).</summary>
    public void SetHoverForTest(int slot)
    {
        hovered = slot;
        RefreshAllSlotsUI();
    }

    /// <summary>Same as choosing this slot on the wheel and releasing the button (used by the self-test).</summary>
    public void SummonSlot(int slot)
    {
        if (items != null && slot >= 0 && slot < items.Length) HandleSlotAction(slot);
    }

    void Log(string message)
    {
        if (debugLogs) Debug.Log("[WheelInventory] " + message);
    }

    void SummonItem(int slot)
    {
        if (spawned == null || slot >= spawned.Length) return;
        if (pending[slot] > 0) return;   // still flying from the last summon

        ItemData data = items[slot];

        // Main item -> right hand.
        spawned[slot] = GetOrSpawn(spawned[slot], data.prefab, data);
        StartCoroutine(FlyRoutine(slot, spawned[slot], rightInteractor));

        // Optional second item -> left hand.
        if (data.secondPrefab != null)
        {
            if (leftInteractor == null)
            {
                Debug.LogWarning("[WheelInventory] Item has a Second Prefab but 'Left Interactor' is not assigned.");
                return;
            }

            spawned2[slot] = GetOrSpawn(spawned2[slot], data.secondPrefab, data);
            StartCoroutine(FlyRoutine(slot, spawned2[slot], leftInteractor));
        }
    }

    /// <summary>Returns the existing copy, or spawns a new one if it doesn't exist (yet).</summary>
    GameObject GetOrSpawn(GameObject existing, GameObject prefab, ItemData data)
    {
        if (existing != null) return existing;

        Vector3 startPos = (spawnFromWheel && wheelRoot != null)
            ? wheelRoot.transform.position
            : leftHand.TransformPoint(offsetFromHand);

        var obj = Instantiate(prefab, startPos, rightInteractor.transform.rotation);

        if (!obj.TryGetComponent<ItemInstance>(out var instance))
            instance = obj.AddComponent<ItemInstance>();
        instance.data = data;

        return obj;
    }

    IEnumerator FlyRoutine(int slot, GameObject obj, XRBaseInteractor hand)
    {
        pending[slot]++;
        yield return FlyToHandAndGrab(obj, hand);
        pending[slot]--;
    }

    /// <summary>Fly any scene object (with an XRGrabInteractable) into the right hand.</summary>
    public void PullWorldObject(GameObject obj)
    {
        if (obj == null || rightInteractor == null || interactionManager == null || rightInteractor.hasSelection) return;
        StartCoroutine(FlyToHandAndGrab(obj, rightInteractor));
    }

    // ---------------------------------------------------------------- flight

    IEnumerator FlyToHandAndGrab(GameObject obj, XRBaseInteractor interactor)
    {
        Transform hand = interactor.attachTransform != null
            ? interactor.attachTransform
            : interactor.transform;

        obj.TryGetComponent<XRGrabInteractable>(out var grab);
        obj.TryGetComponent<Rigidbody>(out var rb);

        // The object may already be held by something else: let go first.
        if (grab && grab.isSelected)
            interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);

        // Freeze during flight.
        bool wasKinematic = false;
        if (rb)
        {
            wasKinematic = rb.isKinematic;
            rb.linearVelocity = Vector3.zero;   // use rb.velocity on older Unity versions
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        if (grab) grab.enabled = false;

        // Grip pose relative to the object, so the grip (not the origin) lands on the hand.
        Transform grip = (grab && grab.attachTransform) ? grab.attachTransform : obj.transform;
        Vector3 gripLocalPos = obj.transform.InverseTransformPoint(grip.position);
        Quaternion gripLocalRot = Quaternion.Inverse(obj.transform.rotation) * grip.rotation;
        Vector3 scale = obj.transform.lossyScale;

        Vector3 fromPos = obj.transform.position;
        Quaternion fromRot = obj.transform.rotation;

        float t = 0f;
        while (t < 1f)
        {
            if (obj == null) yield break;

            t += Time.deltaTime / Mathf.Max(0.01f, flyDuration);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

            // The hand keeps moving, so recompute the target every frame.
            Quaternion targetRot = hand.rotation * Quaternion.Inverse(gripLocalRot);
            Vector3 targetPos = hand.position - targetRot * Vector3.Scale(gripLocalPos, scale);

            obj.transform.SetPositionAndRotation(
                Vector3.Lerp(fromPos, targetPos, k),
                Quaternion.Slerp(fromRot, targetRot, k));

            yield return null;
        }

        if (obj == null) yield break;

        // Hand got filled during the flight: leave the item where it is.
        if (interactor.hasSelection)
        {
            if (rb) rb.isKinematic = wasKinematic;
            if (grab) grab.enabled = true;
            yield break;
        }

        if (grab)
        {
            grab.useDynamicAttach = false;
            grab.enabled = true;
        }

        yield return null;   // one frame for the interactable to register
        if (obj == null) yield break;

        if (rb) rb.isKinematic = wasKinematic;

        if (!interactor.hasSelection &&
            obj.TryGetComponent<IXRSelectInteractable>(out var interactable))
        {
            interactionManager.SelectEnter((IXRSelectInteractor)interactor, interactable);

            if (!interactable.isSelected)
                Debug.LogWarning($"[WheelInventory] '{obj.name}' reached '{interactor.name}' but the hand " +
                                 "didn't take it. Check both use the same Interaction Layer.");
        }
        else if (!obj.TryGetComponent<IXRSelectInteractable>(out _))
        {
            Debug.LogWarning($"[WheelInventory] '{obj.name}' has no XR Grab Interactable, so it can't be held.");
        }
    }

    // ---------------------------------------------------------------- UI

    Sprite[] authoredSlotSprites;

    /// <summary>Remembers the pictures the wheel prefab was built with, before the code ever changes them.</summary>
    void CacheAuthoredSlotSprites()
    {
        if (authoredSlotSprites != null || slotImages == null) return;
        authoredSlotSprites = new Sprite[slotImages.Length];
        for (int i = 0; i < slotImages.Length; i++)
            authoredSlotSprites[i] = slotImages[i] != null ? slotImages[i].sprite : null;
    }

    void RefreshAllSlotsUI()
    {
        if (slotImages == null) return;
        for (int i = 0; i < slotImages.Length; i++)
            UpdateSlotUI(i);
    }

    void UpdateSlotUI(int index)
    {
        if (slotImages == null || index >= slotImages.Length) return;

        var img = slotImages[index];
        if (img == null) return;

        bool filled = items != null && index < items.Length && items[index] != null;

        if (filled && items[index].prefab == null)
            Debug.LogWarning($"[WheelInventory] Slot {index} points at '{items[index].name}', which has no prefab assigned.");

        bool unlocked = filled && IsUnlocked(index);

        CacheAuthoredSlotSprites();

        // The wheel's own slot artwork wins; the item's Icon is only used for slots without artwork.
        Sprite authored = slotArtwork != null && index < slotArtwork.Length && slotArtwork[index] != null
            ? slotArtwork[index]
            : (index < authoredSlotSprites.Length ? authoredSlotSprites[index] : null);
        Sprite picture = authored != null ? authored : (filled ? items[index].icon : null);

        if (!unlocked && lockedIcon != null) picture = lockedIcon;   // optional lock symbol

        img.sprite = picture;
        if (authored == null)
            img.preserveAspect = true;   // item icons (e.g. a long flute) aren't stretched
        // Locked slots keep their picture but are dimmed (emptySlotColor) instead of turning into a square.
        img.enabled = picture != null || !filled;

        if (unlocked && picture == null)
            Debug.LogWarning($"[WheelInventory] Slot {index} ('{items[index].name}') has no artwork and no Icon, so it looks blank.");

        Color tint = (index == hovered && unlocked) ? highlightColor : (unlocked ? normalColor : emptySlotColor);
        img.color = tint;
        // Extra pictures inside the slot (e.g. the sticks on the drum) follow the same tint.
        foreach (var extra in img.GetComponentsInChildren<Image>(true))
            if (extra != img) extra.color = tint;

        // Show the "Selected" object only for the hovered slot.
        // If the highlight entry is the slot's own picture (or holds it), never switch it off:
        // that would hide the instrument until it is pointed at. The colour change marks the hover instead.
        if (selectedHighlights != null && index < selectedHighlights.Length && selectedHighlights[index] != null)
        {
            GameObject hl = selectedHighlights[index];
            bool holdsPicture = img.transform == hl.transform || img.transform.IsChildOf(hl.transform);
            if (holdsPicture) { if (!hl.activeSelf) hl.SetActive(true); }
            else hl.SetActive(index == hovered && unlocked);
        }
    }
}