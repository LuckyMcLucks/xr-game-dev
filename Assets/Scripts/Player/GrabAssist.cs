using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

/// <summary>
/// Makes picking things up easier by tuning every Near-Far Interactor (both hands) in the scene:
///   * bigger near-grab sphere around the hand,
///   * near grab also detects trigger colliders (the violin bow only has a trigger collider),
///   * wider far-grab "laser" cone so thin objects are easier to point at.
///
/// Works automatically in every scene (no setup needed). To change the values, add this
/// component to any object in a scene and edit it there; that copy is used instead.
/// </summary>
public class GrabAssist : MonoBehaviour
{
    [Tooltip("Radius (m) of the sphere around the hand that grabs nearby objects. XRI default 0.1.")]
    public float nearGrabRadius = 0.16f;

    [Tooltip("Let the near grab see trigger colliders (needed for the violin bow).")]
    public bool nearGrabTriggers = true;

    [Tooltip("Width (degrees) of the far-grab cone. XRI default 3.")]
    public float farConeAngle = 9f;

    [Tooltip("Turn the far-grab laser on for both hands.")]
    public bool farGrabBothHands = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        ApplyDefaultsIfNeeded();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyDefaultsIfNeeded();

    static void ApplyDefaultsIfNeeded()
    {
        if (FindFirstObjectByType<GrabAssist>() != null) return;   // a scene copy handles it
        var go = new GameObject("GrabAssist (auto)");
        go.AddComponent<GrabAssist>();
    }

    void Start()
    {
        Apply();
    }

    [ContextMenu("Apply Now")]
    public void Apply()
    {
        var interactors = FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (var nf in interactors)
        {
            if (nf.nearInteractionCaster is SphereInteractionCaster near)
            {
                near.castRadius = Mathf.Max(near.castRadius, nearGrabRadius);
                if (nearGrabTriggers) near.physicsTriggerInteraction = QueryTriggerInteraction.Collide;
            }

            if (nf.farInteractionCaster is CurveInteractionCaster far)
                far.coneCastAngle = Mathf.Max(far.coneCastAngle, farConeAngle);

            if (farGrabBothHands) nf.enableFarCasting = true;
        }

        if (interactors.Length == 0)
            Debug.Log("[GrabAssist] No Near-Far Interactors found in this scene.");
    }
}
