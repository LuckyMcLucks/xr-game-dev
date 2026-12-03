using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// Hold the sprint button to move faster. Sprinting drains the shared InstrumentStamina,
/// so running and playing instruments come from the same pool.
/// Stamina is only spent while the player is actually moving.
/// When stamina runs out the player drops back to walking until it recovers.
/// </summary>
public class PlayerSprint : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Hold to sprint. Leave empty to use left thumbstick click (+ Left Shift for testing).")]
    public InputActionProperty sprintAction;

    [Header("Sprint")]
    public float speedMultiplier = 1.5f;
    [Tooltip("Stamina spent per second while sprinting and moving.")]
    public float staminaPerSecond = 15f;
    [Tooltip("Below this horizontal speed (m/s) the player counts as standing still: no stamina is spent.")]
    public float movingThreshold = 0.2f;

    [Header("References (auto-found when empty)")]
    public ContinuousMoveProvider moveProvider;
    public XROrigin xrOrigin;

    /// <summary>True while the player is sprinting.</summary>
    public bool IsSprinting { get; private set; }

    float baseSpeed;
    Vector3 lastPosition;
    bool ownsAction;

    void Awake()
    {
        if (moveProvider == null) moveProvider = FindFirstObjectByType<ContinuousMoveProvider>();
        if (xrOrigin == null) xrOrigin = FindFirstObjectByType<XROrigin>();

        if (moveProvider == null)
            Debug.LogWarning("[PlayerSprint] No Continuous Move Provider found in the scene.");

        // Default bindings when nothing is assigned in the Inspector.
        if (sprintAction.reference == null &&
            (sprintAction.action == null || sprintAction.action.bindings.Count == 0))
        {
            var action = new InputAction("Sprint", InputActionType.Button);
            action.AddBinding("<XRController>{LeftHand}/{Primary2DAxisClick}");
            action.AddBinding("<Keyboard>/leftShift");
            sprintAction = new InputActionProperty(action);
            ownsAction = true;
        }
    }

    void OnEnable()
    {
        sprintAction.action?.Enable();
        if (moveProvider != null) baseSpeed = moveProvider.moveSpeed;
        if (xrOrigin != null) lastPosition = xrOrigin.transform.position;
    }

    void OnDisable()
    {
        if (ownsAction) sprintAction.action?.Disable();
        SetSprinting(false);
    }

    void Update()
    {
        if (moveProvider == null) return;

        bool held = sprintAction.action != null && sprintAction.action.IsPressed();
        bool moving = IsMoving();
        bool hasStamina = HasStamina();

        // Sprint only while held, moving, allowed to move, and stamina is left.
        bool sprint = held && moving && hasStamina && moveProvider.isActiveAndEnabled;
        SetSprinting(sprint);

        if (sprint) InstrumentStamina.Spend(staminaPerSecond * Time.deltaTime);
    }

    bool IsMoving()
    {
        if (xrOrigin == null) return true;   // can't tell: assume moving

        Vector3 pos = xrOrigin.transform.position;
        Vector3 delta = pos - lastPosition;
        lastPosition = pos;
        delta.y = 0f;

        return Time.deltaTime > 0f && delta.magnitude / Time.deltaTime > movingThreshold;
    }

    static bool HasStamina()
    {
        var s = InstrumentStamina.Instance;
        return s == null || (!s.Exhausted && s.Current > 0f);
    }

    void SetSprinting(bool sprint)
    {
        if (moveProvider == null) return;

        // Pick up speed changes made elsewhere (e.g. in the Inspector) while walking.
        if (!IsSprinting) baseSpeed = moveProvider.moveSpeed;

        IsSprinting = sprint;
        moveProvider.moveSpeed = sprint ? baseSpeed * speedMultiplier : baseSpeed;
    }
}
