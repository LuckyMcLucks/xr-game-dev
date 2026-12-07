using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Menu: Tests > Set Up Open Scene Like Backrooms
/// Gives the open scene the same player setup as the backrooms:
///   * a working InstrumentWheel (wheel UI + WheelInventory); an unlinked old "Wheel root" UI is switched off,
///   * InstrumentPickup on every instrument lying in the scene (so grabbing unlocks it and summoning brings it back),
///   * a PlayerSprint object.
/// Safe to run more than once: things that already exist are left alone. Saves the scene at the end.
/// </summary>
public static class PlayerSceneSetup
{
    const string WheelPrefabPath = "Assets/Prefabs/UI/InstrumentWheel.prefab";
    const string ItemDataFolder = "Assets/Prefabs/Instruments/ItemData";

    [MenuItem("Tests/Set Up Open Scene Like Backrooms")]
    static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[PlayerSceneSetup] Stop Play mode first."); return; }

        var scene = EditorSceneManager.GetActiveScene();
        var log = new StringBuilder($"[PlayerSceneSetup] Setting up '{scene.name}':\n");

        bool lockedUntilFound = SetUpWheel(log);
        SetUpPickups(log);
        SetUpSprint(log);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.Append($"  Saved. (Wheel 'Locked Until Found' = {lockedUntilFound})");
        Debug.Log(log.ToString());
    }

    // ------------------------------------------------------------------ wheel

    static bool SetUpWheel(StringBuilder log)
    {
        var wheels = Object.FindObjectsByType<WheelInventory>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        // Keep the scene's choice of locking (the conductor turned it off on the rig's wheel).
        bool locked = wheels.Length == 0 || wheels.All(w => w.lockedUntilFound);

        var working = wheels.FirstOrDefault(w => w.wheelRoot != null);
        if (working == null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WheelPrefabPath);
            if (prefab == null) { log.AppendLine($"  ! {WheelPrefabPath} not found."); return locked; }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, "Add InstrumentWheel");
            working = go.GetComponentInChildren<WheelInventory>(true);
            log.AppendLine("  + Added InstrumentWheel (wheel UI + inventory).");
        }
        else log.AppendLine($"  = Wheel already set up on '{working.name}'.");

        if (working != null && working.lockedUntilFound != locked)
        {
            Undo.RecordObject(working, "Wheel lock");
            working.lockedUntilFound = locked;
            PrefabUtility.RecordPrefabInstancePropertyModifications(working);
        }

        // Old stand-alone wheel UI that no WheelInventory uses: switch it off so it can't show up.
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name != "Wheel root" || !t.gameObject.activeSelf) continue;
            bool used = wheels.Any(w => w.wheelRoot == t.gameObject) ||
                        (working != null && working.wheelRoot == t.gameObject);
            if (used || t.GetComponentInParent<WheelInventory>(true) != null) continue;

            Undo.RecordObject(t.gameObject, "Disable old wheel UI");
            t.gameObject.SetActive(false);
            log.AppendLine("  - Switched off the unlinked 'Wheel root' UI (not deleted).");
        }

        return locked;
    }

    // ------------------------------------------------------------------ pickups

    static void SetUpPickups(StringBuilder log)
    {
        var items = AssetDatabase.FindAssets("t:ItemData", new[] { ItemDataFolder })
            .Select(g => AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(i => i != null && i.prefab != null)
            .ToArray();

        var grabbables = Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (var item in items)
        {
            GameObject main = FindInstanceOf(grabbables, item.prefab);
            if (main == null) { log.AppendLine($"  ? No '{item.prefab.name}' in the scene for '{item.name}' (it will be spawned when summoned)."); continue; }

            GameObject second = item.secondPrefab != null ? FindInstanceOf(grabbables, item.secondPrefab) : null;

            var pickup = main.GetComponent<InstrumentPickup>();
            if (pickup == null)
            {
                pickup = Undo.AddComponent<InstrumentPickup>(main);
                log.AppendLine($"  + InstrumentPickup on '{main.name}' -> {item.name}" + (second ? $" (second: '{second.name}')" : ""));
            }
            else log.AppendLine($"  = '{main.name}' already has an InstrumentPickup.");

            Undo.RecordObject(pickup, "Set up pickup");
            pickup.item = item;
            pickup.secondObject = second;
            PrefabUtility.RecordPrefabInstancePropertyModifications(pickup);
        }
    }

    static GameObject FindInstanceOf(XRGrabInteractable[] grabbables, GameObject prefab)
    {
        string prefabPath = AssetDatabase.GetAssetPath(prefab);
        foreach (var g in grabbables)
        {
            // Match the nearest prefab the object comes from (e.g. violin_bow.prefab), not the
            // model it is built on (the bow's .glb), which is what "original source" would return.
            var root = PrefabUtility.GetNearestPrefabInstanceRoot(g.gameObject);
            if (root == null) continue;
            if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) == prefabPath)
                return g.gameObject;
        }
        return null;
    }

    // ------------------------------------------------------------------ sprint

    static void SetUpSprint(StringBuilder log)
    {
        if (Object.FindFirstObjectByType<PlayerSprint>(FindObjectsInactive.Include) != null)
        {
            log.AppendLine("  = PlayerSprint already in the scene.");
            return;
        }
        var go = new GameObject("PlayerSprint");
        Undo.RegisterCreatedObjectUndo(go, "Add PlayerSprint");
        go.AddComponent<PlayerSprint>();
        log.AppendLine("  + Added PlayerSprint.");
    }
}
