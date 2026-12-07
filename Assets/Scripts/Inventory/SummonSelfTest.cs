using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Automatic test of the wheel inventory, no headset needed.
/// Start it from the menu: Tests > Run Summon Self-Test (it enters Play mode by itself).
/// For every wheel slot it: unlocks the instrument (as if grabbed in the world), empties the
/// right hand, summons the slot, waits for the flight, and checks the instrument ended up held.
/// Results go to the Console / Editor.log as lines starting with [SummonSelfTest].
/// </summary>
public class SummonSelfTest : MonoBehaviour
{
#if UNITY_EDITOR
    public const string RequestKey = "SummonSelfTest.Requested";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoStart()
    {
        if (!UnityEditor.SessionState.GetBool(RequestKey, false)) return;
        UnityEditor.SessionState.SetBool(RequestKey, false);
        new GameObject("SummonSelfTest").AddComponent<SummonSelfTest>();
    }
#endif

    readonly StringBuilder report = new StringBuilder();
    int passed, failed;

    IEnumerator Start()
    {
        // Let every Start() run first (wheel resolves its references there).
        yield return new WaitForSeconds(1f);

        Line("=== Summon self-test started ===");

        var wheel = WheelInventory.Find();
        if (wheel == null) { Fail("No active WheelInventory in the scene."); yield return Finish(); yield break; }

        // Run the wheel's own lookup (as a summon would), then switch the hands on:
        // without a headset the controllers aren't tracked, so the rig keeps them inactive.
        if (wheel.rightInteractor == null) wheel.ResolveReferences();
        ForceActive(wheel.rightInteractor);
        ForceActive(wheel.leftInteractor);
        yield return null;

        Line($"Wheel: '{wheel.name}' | right hand: '{Name(wheel.rightInteractor)}' | left hand: '{Name(wheel.leftInteractor)}' | manager: '{Name(wheel.interactionManager)}'");
        if (wheel.rightInteractor == null) Fail("Wheel has no right-hand interactor.");
        if (wheel.interactionManager == null) Fail("Wheel has no XR Interaction Manager.");
        if (wheel.rightInteractor == null || wheel.interactionManager == null) { yield return Finish(); yield break; }

        // Pictures of the wheel, so its look can be checked without a headset.
        yield return WheelPictures(wheel);

        var pickups = FindObjectsByType<InstrumentPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int slot = 0; slot < wheel.items.Length; slot++)
        {
            ItemData item = wheel.items[slot];
            if (item == null) continue;

            // 1. Unlock exactly like a first grab in the world does.
            InstrumentPickup pickup = null;
            foreach (var p in pickups) if (p.item == item) { pickup = p; break; }

            if (pickup != null) wheel.Unlock(item, pickup.gameObject, pickup.secondObject);
            else
            {
                Line($"  (no InstrumentPickup for '{item.name}' in this scene: a new copy will be spawned)");
                wheel.Unlock(item);
            }

            // 2. Empty both hands.
            ReleaseAll(wheel, wheel.rightInteractor);
            ReleaseAll(wheel, wheel.leftInteractor);
            yield return new WaitForSeconds(0.2f);

            // 3. Summon, as if picked on the wheel.
            wheel.SummonSlot(slot);
            yield return new WaitForSeconds(wheel.flyDuration + 0.6f);

            // 4. Check.
            bool rightOk = wheel.rightInteractor.hasSelection;
            string heldRight = rightOk ? wheel.rightInteractor.interactablesSelected[0].transform.name : "nothing";

            bool needsLeft = item.secondPrefab != null;
            bool leftOk = !needsLeft || (wheel.leftInteractor != null && wheel.leftInteractor.hasSelection);
            string heldLeft = wheel.leftInteractor != null && wheel.leftInteractor.hasSelection
                ? wheel.leftInteractor.interactablesSelected[0].transform.name : "nothing";

            string expected = pickup != null ? pickup.gameObject.name : item.prefab.name;
            bool sameObject = !rightOk || pickup == null ||
                              wheel.rightInteractor.interactablesSelected[0].transform == pickup.transform;

            string detail = $"slot {slot} '{item.name}': right hand holds '{heldRight}'" +
                            (needsLeft ? $", left hand holds '{heldLeft}'" : "");

            if (rightOk && leftOk && sameObject) Pass(detail);
            else if (rightOk && leftOk) Fail(detail + $" (expected the world object '{expected}', got another one)");
            else Fail(detail);

            // Holding a drum stick should bring the snare in front of the player.
            if (rightOk && wheel.rightInteractor.interactablesSelected[0].transform.GetComponentInChildren<DrumStick>() != null)
            {
                yield return new WaitForSeconds(0.3f);
                var pad = FindFirstObjectByType<DrumPad>(FindObjectsInactive.Include);
                Camera cam = Camera.main;
                if (pad == null) Fail("drum: no snare (DrumPad) in the scene.");
                else if (!pad.gameObject.activeInHierarchy) Fail($"drum: '{pad.name}' is hidden while a stick is held.");
                else if (cam != null)
                {
                    Vector3 d = pad.transform.position - cam.transform.position;
                    float flat = new Vector2(d.x, d.z).magnitude;
                    float inFront = Vector3.Dot(new Vector3(d.x, 0f, d.z).normalized,
                                                Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized);
                    string where = $"{flat:0.00} m away, {(inFront > 0.7f ? "in front" : "NOT in front")} of the player";
                    if (flat < 1.5f && inFront > 0.7f) Pass($"drum: '{pad.name}' placed {where}");
                    else Fail($"drum: '{pad.name}' is {where}");
                }
            }

            // Pressing the grip (as the player would) must drop what the wheel put in each hand.
            if (needsLeft && leftOk) yield return CheckDrop(wheel.leftInteractor, "left", item.name);
            if (rightOk) yield return CheckDrop(wheel.rightInteractor, "right", item.name);
        }

        ReleaseAll(wheel, wheel.rightInteractor);
        ReleaseAll(wheel, wheel.leftInteractor);
        yield return Finish();
    }

    // ------------------------------------------------------------------ wheel pictures

    IEnumerator WheelPictures(WheelInventory wheel)
    {
        Camera cam = Camera.main;
        if (cam == null || wheel.wheelRoot == null)
        {
            Line("  (no camera or wheel UI: skipping wheel pictures)");
            yield break;
        }

        string folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Logs/WheelShots"));
        System.IO.Directory.CreateDirectory(folder);

        // Without a headset the controllers sit at the head, so their laser lines and models end up
        // right in front of the camera. Hide them for the pictures (in VR they are in your hands).
        // (Their line scripts switch the line back on every frame, so the objects are switched off.)
        var hidden = new System.Collections.Generic.List<GameObject>();
        foreach (var hand in new[] { wheel.rightInteractor, wheel.leftInteractor })
        {
            if (hand == null) continue;
            Transform controller = hand.transform.parent != null ? hand.transform.parent : hand.transform;
            foreach (var rd in controller.GetComponentsInChildren<Renderer>())
            {
                GameObject go = rd.gameObject;
                if (hand.transform.IsChildOf(go.transform)) continue;   // never switch off the hand itself
                if (go.activeSelf) { go.SetActive(false); hidden.Add(go); }
            }
        }

        var before = new System.Collections.Generic.HashSet<ItemData>(GameSession.UnlockedItems);
        Line($"  Wheel pictures -> {folder}  (Locked Until Found = {wheel.lockedUntilFound})");

        // 1. only the first instrument found (the wheel can't open with nothing found)
        ItemData first = System.Array.Find(wheel.items, i => i != null);
        GameSession.UnlockedItems.Clear();
        if (first != null) GameSession.UnlockedItems.Add(first);
        wheel.forceOpenForTest = true;
        yield return null;
        yield return null;
        if (!wheel.IsOpen) Line("    ! the wheel did not open");
        wheel.SetHoverForTest(-1);
        yield return Shot(cam, folder, "1_one_unlocked.png");

        // 2. that instrument highlighted
        wheel.SetHoverForTest(System.Array.IndexOf(wheel.items, first));
        yield return Shot(cam, folder, "2_one_unlocked_hovered.png");

        // 3. everything found, another slot highlighted
        foreach (var i in wheel.items) if (i != null) GameSession.UnlockedItems.Add(i);
        wheel.SetHoverForTest(2);
        yield return Shot(cam, folder, "3_all_unlocked_slot2_hovered.png");
        ListWhatIsDrawnAroundTheWheel(cam, wheel);
        CheckStickDirections(wheel, cam);   // while the wheel is open in front of the eyes

        wheel.SetHoverForTest(-1);
        wheel.forceOpenForTest = false;
        yield return null;

        GameSession.UnlockedItems.Clear();
        GameSession.UnlockedItems.UnionWith(before);
        foreach (var go in hidden) if (go != null) go.SetActive(true);
    }

    // Presses and lets go of the hand's grab button through XRI's manual input, then checks the hand is empty.
    // The hand's real button is switched back afterwards.
    IEnumerator CheckDrop(XRBaseInteractor hand, string handName, string itemName)
    {
        var input = hand as XRBaseInputInteractor;
        if (input == null) { Line($"  (drop {handName}: '{hand.name}' has no grab button to press)"); yield break; }

        string held = hand.interactablesSelected.Count > 0 ? hand.interactablesSelected[0].transform.name : "nothing";
        var reader = input.selectInput;
        var oldMode = reader.inputSourceMode;
        Line($"    {handName} hand grab mode: {input.selectActionTrigger}");

        reader.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;

        // press (counted on the next frame, when the hand reads its input)
        reader.manualValue = 1f;
        reader.manualPerformed = true;
        reader.manualFramePerformed = Time.frameCount + 1;
        yield return null;
        yield return null;

        // let go
        reader.manualValue = 0f;
        reader.manualPerformed = false;
        reader.manualFrameCompleted = Time.frameCount + 1;
        yield return null;
        yield return null;

        bool stillHolding = hand.hasSelection;

        // Some modes drop on letting go instead: one more full press if still held.
        if (stillHolding)
        {
            reader.manualValue = 1f; reader.manualPerformed = true; reader.manualFramePerformed = Time.frameCount + 1;
            yield return null; yield return null;
            reader.manualValue = 0f; reader.manualPerformed = false; reader.manualFrameCompleted = Time.frameCount + 1;
            yield return null; yield return null;
        }

        string detail = $"drop {handName}: '{held}' ({itemName})";
        if (!hand.hasSelection) Pass(detail + (stillHolding ? " dropped after a SECOND press" : " dropped on grip press"));
        else
        {
            string why = "";
            var sel = hand.interactablesSelected[0];
            if (sel is XRGrabInteractable g) why = $" [interactable selected by {g.interactorsSelecting.Count} hand(s)]";
            Fail(detail + " is still held after two grip presses" + why);
        }

        reader.inputSourceMode = oldMode;
        // Make sure the hand is empty for the next step either way.
        ReleaseAll(WheelInventory.Find(), hand);
    }

    // Pushing the stick toward a picture on the wheel must pick that picture's slot.
    void CheckStickDirections(WheelInventory wheel, Camera cam)
    {
        if (wheel.wheelRoot == null || wheel.slotImages == null) return;

        // Where each picture is on the rendered screen, relative to the middle of all pictures.
        var screen = new System.Collections.Generic.Dictionary<int, Vector2>();
        Vector2 mid = Vector2.zero;
        for (int i = 0; i < wheel.slotImages.Length && i < wheel.items.Length; i++)
        {
            if (wheel.slotImages[i] == null || wheel.items[i] == null) continue;
            Vector3 v = cam.WorldToViewportPoint(wheel.slotImages[i].transform.position);
            screen[i] = new Vector2(v.x * cam.pixelWidth, v.y * cam.pixelHeight);
            mid += screen[i];
        }
        if (screen.Count == 0) return;
        mid /= screen.Count;

        var dirs = new (string name, Vector2 v)[] { ("up", Vector2.up), ("right", Vector2.right), ("down", Vector2.down), ("left", Vector2.left) };
        foreach (var (dirName, v) in dirs)
        {
            int slot = wheel.SlotForStick(v);
            string got = slot >= 0 && wheel.items[slot] != null ? wheel.items[slot].name : "nothing";

            string expected = "nothing"; float best = float.MaxValue;
            foreach (var kv in screen)
            {
                float a = Vector2.Angle(v, kv.Value - mid);
                if (a < best) { best = a; expected = wheel.items[kv.Key].name; }
            }

            string detail = $"stick {dirName} -> '{got}' (on screen, the picture {dirName} is '{expected}')";
            if (slot >= 0 && got == expected) Pass(detail); else Fail(detail);
        }
    }

    // Names every visible UI picture and 3D object that lands on the wheel's area of the screen.
    void ListWhatIsDrawnAroundTheWheel(Camera cam, WheelInventory wheel)
    {
        Vector3 c = cam.WorldToViewportPoint(wheel.wheelRoot.transform.position);
        Line($"    wheel centre on screen: ({c.x:0.00}, {c.y:0.00}), {c.z:0.00} m from the eyes");
        var center = new Vector2(c.x, c.y);
        const float r = 0.2f;   // part of the screen around the wheel to check

        foreach (var g in FindObjectsByType<UnityEngine.UI.Graphic>(FindObjectsSortMode.None))
        {
            if (!g.isActiveAndEnabled || g.canvas == null) continue;
            Vector3 v = cam.WorldToViewportPoint(g.transform.position);
            if (v.z <= 0 || Vector2.Distance(new Vector2(v.x, v.y), center) > r) continue;
            string pic = g is UnityEngine.UI.Image im ? (im.sprite ? im.sprite.name : "no sprite") :
                         g is UnityEngine.UI.RawImage ri ? (ri.texture ? ri.texture.name : "no texture") : g.GetType().Name;
            Line($"    UI   '{Path(g.transform)}' picture='{pic}' color={g.color} alpha(canvas)={g.canvasRenderer.GetInheritedAlpha():0.00} size={g.rectTransform.rect.size} worldScale={g.transform.lossyScale.x:0.0000}");
        }
        foreach (var rd in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!rd.enabled || !rd.gameObject.activeInHierarchy || rd is ParticleSystemRenderer) continue;
            Vector3 v = cam.WorldToViewportPoint(rd.bounds.center);
            if (v.z <= 0 || v.z > 3f || Vector2.Distance(new Vector2(v.x, v.y), center) > r) continue;
            string mat = rd.sharedMaterial ? rd.sharedMaterial.name : "no material";
            Line($"    3D   '{Path(rd.transform)}' ({rd.GetType().Name}, material '{mat}') {v.z:0.00} m away, size {rd.bounds.size}");
        }
    }

    static string Path(Transform t)
    {
        string p = t.name;
        for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }

    IEnumerator Shot(Camera cam, string folder, string file)
    {
        yield return null;                 // let the wheel follow the head and the UI rebuild
        yield return null;
        Canvas.ForceUpdateCanvases();

        const int w = 960, h = 720;
        var rt = new RenderTexture(w, h, 24);
        var prevTarget = cam.targetTexture;
        var prevActive = RenderTexture.active;

        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();

        cam.targetTexture = prevTarget;
        RenderTexture.active = prevActive;

        string path = System.IO.Path.Combine(folder, file);
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Destroy(tex);
        rt.Release();
        Destroy(rt);
        Line("    saved " + file);
    }

    void ForceActive(XRBaseInteractor hand)
    {
        if (hand == null) return;
        for (Transform t = hand.transform; t != null; t = t.parent)
            if (!t.gameObject.activeSelf)
            {
                Line($"  (test only: activating '{t.name}', which the rig keeps off while the controller isn't tracked)");
                t.gameObject.SetActive(true);
            }
        hand.enabled = true;
    }

    static void ReleaseAll(WheelInventory wheel, XRBaseInteractor hand)
    {
        if (hand == null) return;
        for (int i = hand.interactablesSelected.Count - 1; i >= 0; i--)
            wheel.interactionManager.SelectExit(hand, hand.interactablesSelected[i]);
    }

    IEnumerator Finish()
    {
        Line($"=== Summon self-test finished: {passed} passed, {failed} failed ===");
        Debug.Log(report.ToString());
        yield return new WaitForSeconds(0.5f);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    void Pass(string msg) { passed++; Line("  PASS " + msg); }
    void Fail(string msg) { failed++; Line("  FAIL " + msg); }
    void Line(string msg) { report.AppendLine("[SummonSelfTest] " + msg); }

    static string Name(Object o) => o != null ? o.name : "NONE";
}
