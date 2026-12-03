using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Keeps a world-space UI (e.g. the stamina bar Canvas) at a fixed spot beside the player's view,
/// instead of on a hand. Put it on the Canvas. The offset is in head space:
/// x = right(+)/left(-), y = up/down, z = forward distance.
/// </summary>
public class HeadAttachedUI : MonoBehaviour
{
    [Tooltip("Headset camera. Auto-found (XR Origin camera / Main Camera) when empty.")]
    public Transform head;

    [Tooltip("Position relative to the head. Default: lower-left edge of the view.")]
    public Vector3 offset = new Vector3(-0.22f, -0.12f, 0.5f);

    [Tooltip("ON: also follows looking up/down. OFF: only follows turning left/right (steadier).")]
    public bool followPitch = true;

    [Tooltip("0 = locked to the head. Higher = lags behind a little, which is more comfortable.")]
    [Range(0f, 30f)] public float smoothing = 12f;

    void Start()
    {
        if (head == null)
        {
            var origin = FindFirstObjectByType<XROrigin>();
            if (origin != null && origin.Camera != null) head = origin.Camera.transform;
            else if (Camera.main != null) head = Camera.main.transform;
        }

        // Detach from the hand; stay under the rig so locomotion/turning carry it along.
        if (head != null) transform.SetParent(head.parent, true);

        Snap();
        Application.onBeforeRender += OnBeforeRender;
    }

    void OnDestroy()
    {
        Application.onBeforeRender -= OnBeforeRender;
    }

    // Runs after the headset pose is updated for the frame, so the UI never jitters.
    void OnBeforeRender()
    {
        if (head == null) return;

        GetTarget(out Vector3 pos, out Quaternion rot);

        if (smoothing <= 0f)
        {
            transform.SetPositionAndRotation(pos, rot);
            return;
        }

        float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        transform.SetPositionAndRotation(
            Vector3.Lerp(transform.position, pos, k),
            Quaternion.Slerp(transform.rotation, rot, k));
    }

    void Snap()
    {
        if (head == null) return;
        GetTarget(out Vector3 pos, out Quaternion rot);
        transform.SetPositionAndRotation(pos, rot);
    }

    void GetTarget(out Vector3 pos, out Quaternion rot)
    {
        Quaternion basis = head.rotation;
        if (!followPitch)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.001f) fwd = head.up;
            basis = Quaternion.LookRotation(fwd.normalized, Vector3.up);
        }

        pos = head.position + basis * offset;

        // A world-space canvas is readable when its forward points away from the viewer.
        Vector3 away = pos - head.position;
        rot = away.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(away, basis * Vector3.up) : basis;
    }
}
