using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using Unity.XR.CoreUtils;

/// <summary>
/// The orchestra rules board. After the welcome fades, this board appears in front of the
/// player. To accept the contract the player scribbles inside the bottom-right signature box.
///
/// Input is handled in two ways depending on whether a headset is active:
/// - In a headset (or when <see cref="drawAction"/> is bound): the right controller tip is the
///   pen and the bound action / controller trigger or grip is the draw button.
/// - In the Editor with the XR Device Simulator (no headset active): the mouse cursor draws
///   directly on the board surface while holding Space and the left mouse button.
///
/// The ink is drawn on <see cref="board"/> with a LineRenderer in board-local space, and the
/// hit test is done against <see cref="signatureBox"/> so only strokes inside the box count.
/// </summary>
[DisallowMultipleComponent]
public class SignaturePanel : MonoBehaviour
{
    [Header("Panel")]
    [Tooltip("Root object that is switched on when the rules are shown.")]
    public GameObject panelRoot;

    [Tooltip("Visible board surface. The ink LineRenderer must be a child of this RectTransform.")]
    public RectTransform board;

    [Tooltip("Bottom-right area the player must scribble inside.")]
    public RectTransform signatureBox;

    [Header("Hand")]
    [Tooltip("Right controller transform. Auto-found on the XR Origin when left empty.")]
    public Transform rightHand;

    [Tooltip("Hold to draw, e.g. <XRController>{RightHand}/gripPressed. When left unbound the " +
             "controller trigger/grip is used in a headset and Space + left mouse in the Editor.")]
    public InputActionProperty drawAction;

    [Tooltip("How close (metres) the tip must be to the box plane to leave ink.")]
    public float contactTolerance = 0.06f;

    [Tooltip("Extra reach in front of the controller origin used as the pen tip.")]
    public float tipForwardOffset = 0.05f;

    [Header("Ink")]
    public LineRenderer ink;

    [Tooltip("Minimum distance (metres, board space) between two recorded ink points.")]
    public float pointSpacing = 0.008f;

    [Tooltip("Total scribble length (metres, board space) needed to accept the signature.")]
    public float requiredLength = 0.15f;

    public UnityEvent onSigned;

    public bool Signed { get; private set; }

    readonly List<Vector3> points = new List<Vector3>();
    Vector3 lastPoint;
    bool hasLast;
    float drawnLength;

    void Awake()
    {
        if (rightHand == null) rightHand = FindRightHand();

        if (ink != null)
        {
            ink.useWorldSpace = false;
            ink.positionCount = 0;
        }
    }

    void OnEnable()
    {
        drawAction.action?.Enable();
        ResetInk();
    }

    void OnDisable()
    {
        drawAction.action?.Disable();
    }

    void Update()
    {
        if (Signed || board == null || signatureBox == null) return;
        if (panelRoot != null && !panelRoot.activeInHierarchy) return;

        if (!DrawPressed())
        {
            hasLast = false;
            return;
        }

        Vector3 tip;
        if (!TryGetTip(out tip))
        {
            hasLast = false;
            return;
        }

        Vector3 boxLocal = signatureBox.InverseTransformPoint(tip);
        bool onPlane = Mathf.Abs(boxLocal.z) <= contactTolerance;
        bool inBox = signatureBox.rect.Contains(new Vector2(boxLocal.x, boxLocal.y));
        if (!onPlane || !inBox)
        {
            hasLast = false;
            return;
        }

        AppendPoint(board.InverseTransformPoint(tip));

        if (drawnLength >= requiredLength)
        {
            Signed = true;
            onSigned?.Invoke();
        }
    }

    /// <summary>Is the draw button held? Bound action wins, otherwise a per-platform default.</summary>
    bool DrawPressed()
    {
        InputAction action = drawAction.action;
        if (action != null && action.bindings.Count > 0)
            return action.IsPressed();

        if (UnityEngine.XR.XRSettings.isDeviceActive)
        {
            // Real headset with no bound action: right controller trigger or grip.
            var hand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
            if (hand.isValid)
            {
                if (hand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out var trigger) && trigger) return true;
                if (hand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out var grip) && grip) return true;
            }
            return false;
        }

#if UNITY_EDITOR
        // Editor / XR Device Simulator: hold Space while clicking the left mouse button.
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        return keyboard != null && mouse != null &&
               keyboard.spaceKey.isPressed && mouse.leftButton.isPressed;
#else
        return false;
#endif
    }

    /// <summary>World-space pen tip: the controller in a headset, the mouse cursor in the Editor.</summary>
    bool TryGetTip(out Vector3 tip)
    {
        InputAction action = drawAction.action;
        bool bound = action != null && action.bindings.Count > 0;

        if (bound || UnityEngine.XR.XRSettings.isDeviceActive)
        {
            if (rightHand == null) rightHand = FindRightHand();
            if (rightHand != null)
            {
                tip = rightHand.position + rightHand.forward * tipForwardOffset;
                return true;
            }
        }

#if UNITY_EDITOR
        return TryGetPointerTip(out tip);
#else
        tip = default(Vector3);
        return false;
#endif
    }

#if UNITY_EDITOR
    bool TryGetPointerTip(out Vector3 tip)
    {
        tip = default(Vector3);

        var mouse = Mouse.current;
        var cam = Camera.main;
        if (mouse == null || cam == null) return false;

        Vector2 screen = mouse.position.ReadValue();
        Rect rect = cam.pixelRect;

        // Only draw while the cursor is over the game view. Calling ScreenPointToRay with a
        // position outside the camera rect makes Unity log "Screen position out of view frustum",
        // which is exactly the error this guard avoids.
        if (!rect.Contains(screen)) return false;
        screen.x = Mathf.Clamp(screen.x, rect.xMin, rect.xMax - 1f);
        screen.y = Mathf.Clamp(screen.y, rect.yMin, rect.yMax - 1f);

        Ray ray = cam.ScreenPointToRay(screen);

        var plane = new Plane(board.forward, board.position);
        float distance;
        if (!plane.Raycast(ray, out distance))
        {
            plane = new Plane(-board.forward, board.position);
            if (!plane.Raycast(ray, out distance)) return false;
        }

        tip = ray.GetPoint(distance);
        return true;
    }
#endif

    /// <summary>Clear any previous scribble (called when the panel is shown).</summary>
    public void ResetInk()
    {
        Signed = false;
        hasLast = false;
        drawnLength = 0f;
        points.Clear();

        if (ink != null)
        {
            ink.positionCount = 0;
            ink.gameObject.SetActive(true);
        }
    }

    void AppendPoint(Vector3 p)
    {
        if (hasLast && Vector3.Distance(p, lastPoint) < pointSpacing) return;
        if (hasLast) drawnLength += Vector3.Distance(p, lastPoint);

        lastPoint = p;
        hasLast = true;
        points.Add(p);

        if (ink != null)
        {
            ink.positionCount = points.Count;
            ink.SetPosition(points.Count - 1, p);
        }
    }

    static Transform FindRightHand()
    {
        var origin = FindAnyObjectByType<XROrigin>();
        if (origin != null)
        {
            Transform fallback = null;
            foreach (Transform t in origin.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Right Controller") return t;
                if (fallback == null && t.name.StartsWith("Right Controller")) fallback = t;
            }
            if (fallback != null) return fallback;
        }

        var go = GameObject.Find("Right Controller");
        return go != null ? go.transform : null;
    }
}
