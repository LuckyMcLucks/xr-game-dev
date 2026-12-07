using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

/// <summary>
/// Drives the first visit to the concert hall:
///   1. music starts; the player keeps full free movement (no head-tilt or position lock),
///   2. the "Welcome" word expands in front of them and slowly fades out (within ~5 s),
///   3. a rules board appears; the player signs it and briefly sees their own ink,
///   4. the board is hidden, everything flashes white,
///   5. while the screen is white both the boss and the player are moved onto the hall-centre marker
///      and the player catches a split-second glimpse of the boss (a jumpscare),
///   6. then the game moves on to the backrooms.
/// </summary>
[DisallowMultipleComponent]
public class ConcertHallIntro : MonoBehaviour
{
    [Header("References")]
    public GameFlowManager flow;

    [Tooltip("Headset camera used to place the boards in front of the player's view. Auto-found when empty.")]
    public Transform head;

    [Tooltip("Optional. Timeline that carries the background music. Restarted if it is not already playing.")]
    public PlayableDirector musicDirector;

    [Header("Welcome word")]
    public GameObject welcomeRoot;
    public CanvasGroup welcomeGroup;
    public RectTransform welcomePanel;

    [Tooltip("Seconds the word takes to grow to full size.")]
    public float welcomeGrowTime = 1.4f;
    [Tooltip("Fraction of the final size the word starts at while it fades in.")]
    [Range(0.1f, 0.95f)] public float welcomeStartScale = 0.55f;
    [Tooltip("Seconds the full word is held before fading.")]
    public float welcomeHoldTime = 0.8f;
    [Tooltip("Seconds the word takes to fade out.")]
    public float welcomeFadeTime = 2.4f;

    [Header("Rules + signature")]
    public SignaturePanel signaturePanel;

    [Tooltip("Seconds the finished signature stays on screen so the player can see what they drew.")]
    public float signatureHoldTime = 1.5f;

    [Header("White flash")]
    public WhiteFlash flash;

    [Header("Boss reveal")]
    [Tooltip("The boss conductor object that is switched on for the reveal.")]
    public GameObject bossObject;
    [Tooltip("World marker for the reveal spot. Both the boss and the player are moved onto its floor position. Falls back to the boss's authored position when left empty.")]
    public Transform hallCentre;
    [Tooltip("Metres the player stands from the centre, on the side they arrived from. Kept small so the boss is right up close for the jumpscare.")]
    public float playerStandoffDistance = 2.5f;
    [Tooltip("Split-second the boss is held in view before the game moves on.")]
    public float bossWatchSeconds = 0.8f;
    [Tooltip("10-second boss-reveal Timeline. If left empty only the watch delay is used.")]
    public PlayableDirector bossReveal;

    [Header("Next scene")]
    public string nextScene = "backrooms";

    Vector3 welcomeTargetScale = Vector3.one;

    void Awake()
    {
        ResolveHead();
        if (welcomePanel != null) welcomeTargetScale = welcomePanel.localScale;
        HideAll();
    }

    void ResolveHead()
    {
        if (head != null) return;
        var origin = FindAnyObjectByType<XROrigin>();
        if (origin != null && origin.Camera != null) head = origin.Camera.transform;
        else if (Camera.main != null) head = Camera.main.transform;
    }

    /// <summary>Switch everything this intro owns off (used for the second-visit combat flow).</summary>
    public void HideAll()
    {
        if (welcomeRoot != null) welcomeRoot.SetActive(false);
        if (signaturePanel != null && signaturePanel.panelRoot != null) signaturePanel.panelRoot.SetActive(false);
        if (bossObject != null) bossObject.SetActive(false);
    }

    public void Begin()
    {
        StopAllCoroutines();
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        // Music starts immediately. The player keeps full free movement for the whole intro:
        // no head-tilt or position lock is applied.
        if (musicDirector != null && musicDirector.state != PlayState.Playing)
        {
            musicDirector.time = 0;
            musicDirector.Play();
        }

        // Wait one frame so the headset driver has written the current head pose. The boards are
        // placed directly in front of where the player is actually looking, and that pose is only
        // valid once the tracked pose has been applied for the frame.
        yield return null;

        // Welcome word: expand + fade in, hold, fade out — comfortably inside 5 seconds.
        // The grow starts from a small non-zero scale instead of zero: scaling up from zero
        // makes TextMeshPro rewrite its SDF scale on nearly every frame, which is what made
        // the word look jittery while it appeared.
        if (welcomeRoot != null && welcomeGroup != null && welcomePanel != null)
        {
            PinInFrontOfPlayer(welcomeRoot.transform);
            welcomeRoot.SetActive(true);
            welcomeGroup.alpha = 0f;
            welcomePanel.localScale = welcomeTargetScale * welcomeStartScale;

            yield return GrowRoutine(welcomePanel, welcomeTargetScale, welcomeGroup, welcomeGrowTime);
            if (welcomeHoldTime > 0f) yield return new WaitForSeconds(welcomeHoldTime);
            yield return AlphaRoutine(welcomeGroup, 0f, welcomeFadeTime);

            welcomeRoot.SetActive(false);
        }

        // Rules board, then wait for the player's signature.
        if (signaturePanel != null)
        {
            if (signaturePanel.panelRoot != null)
            {
                PinInFrontOfPlayer(signaturePanel.panelRoot.transform);
                signaturePanel.panelRoot.SetActive(true);
            }
            signaturePanel.ResetInk();
            while (!signaturePanel.Signed) yield return null;

            // Let the player see the ink they just drew before the board disappears.
            if (signatureHoldTime > 0f) yield return new WaitForSeconds(signatureHoldTime);
            if (signaturePanel.panelRoot != null) signaturePanel.panelRoot.SetActive(false);
        }

        // Everything shines bright white. While the screen is covered we move both the boss and the
        // player to the centre of the hall, so the jump is never visible.
        if (flash != null)
            yield return flash.PlayRoutine(PlaceBossAndPlayer);
        else
            PlaceBossAndPlayer();

        // Boss reveal: the boss is already switched on above and is only held in view for a split
        // second, so that seeing it lands as a jumpscare. The reveal Timeline is authored to run for
        // 10 s, so it is stopped early instead of being waited out in full.
        float watchEnd = Time.time + bossWatchSeconds;
        if (bossReveal != null)
        {
            bossReveal.time = 0;
            bossReveal.Play();
            while (bossReveal.state == PlayState.Playing && Time.time < watchEnd) yield return null;
            bossReveal.Stop();
            // Whatever the Timeline's post-playback state is, keep the boss on screen for the fade.
            if (bossObject != null) bossObject.SetActive(true);
        }
        while (Time.time < watchEnd) yield return null;

        // On to the backrooms.
        GameSession.ContractSigned = true;
        if (flow != null) flow.Advance();
        else SceneManager.LoadScene(nextScene);
    }

    /// <summary>
    /// Puts the boss on the hall-centre marker and moves the player <see cref="playerStandoffDistance"/>
    /// metres in front of it, facing the boss. Only the marker's X/Z is used to pick the spot; the
    /// height is taken from the floor directly beneath the marker so both actors always stand on
    /// solid ground wherever the marker has been dragged. Called while the screen is fully white so
    /// the teleport is invisible.
    /// </summary>
    void PlaceBossAndPlayer()
    {
        // The reveal happens at the draggable hall-centre marker, falling back to the boss's
        // authored spot when no marker has been assigned.
        Vector3 marker = hallCentre != null
            ? hallCentre.position
            : (bossObject != null ? bossObject.transform.position : Vector3.zero);

        // Stand both actors on the surface below the marker rather than at the marker's own height,
        // so a marker dragged to any height still lands the reveal on the floor.
        Vector3 centre = marker;
        RaycastHit floorHit;
        if (Physics.Raycast(marker + Vector3.up * 0.5f, Vector3.down, out floorHit, 50f, ~0, QueryTriggerInteraction.Ignore))
            centre = floorHit.point;

        var origin = FindAnyObjectByType<XROrigin>();

        // Keep the player on the side of the hall they came from so the boss ends up in front.
        Vector3 facing = Vector3.forward;
        if (origin != null)
        {
            facing = Vector3.ProjectOnPlane(origin.transform.position - centre, Vector3.up);
            if (facing.sqrMagnitude <= 0.0001f) facing = Vector3.forward;
            else facing.Normalize();
        }

        if (bossObject != null)
        {
            bossObject.SetActive(true);
            bossObject.transform.position = centre;
        }

        if (origin == null) return;

        Vector3 place = centre + facing * playerStandoffDistance;
        origin.transform.SetPositionAndRotation(place, Quaternion.LookRotation(-facing, Vector3.up));
    }

    /// <summary>
    /// Detaches a board from the headset and re-places it directly in front of the player's current
    /// view, keeping the distance it was authored at. Anything parented to the camera is transformed
    /// before the XR render pose is committed, so it visibly swims/jitters as the player moves their
    /// head; once pinned to the world (keeping its pose) it sits perfectly still. The board is
    /// oriented so its front faces the player, matching the authored setup, and because the player is
    /// rooted here it stays right in front of them.
    /// </summary>
    void PinInFrontOfPlayer(Transform board)
    {
        if (board == null) return;

        ResolveHead();

        // Distance the board was authored at (its camera-relative z), kept as the framing.
        float distance = Mathf.Abs(board.localPosition.z);
        if (distance < 0.05f) distance = 1f;

        board.SetParent(null, true);

        if (head == null) return;

        // Forward points away from the viewer so the world-space canvas reads the right way up.
        Quaternion rotation = Quaternion.LookRotation(head.forward, Vector3.up);
        board.SetPositionAndRotation(head.position + rotation * Vector3.forward * distance, rotation);
    }

    /// <summary>Grows the panel to <paramref name="to"/> while fading its CanvasGroup in.</summary>
    static IEnumerator GrowRoutine(RectTransform target, Vector3 to, CanvasGroup group, float duration)
    {
        if (target == null) yield break;
        Vector3 from = target.localScale;
        float alphaFrom = group != null ? group.alpha : 1f;
        if (duration <= 0f)
        {
            target.localScale = to;
            if (group != null) group.alpha = 1f;
            yield break;
        }

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
            target.localScale = Vector3.LerpUnclamped(from, to, k);
            if (group != null) group.alpha = Mathf.Lerp(alphaFrom, 1f, k);
            yield return null;
        }
        target.localScale = to;
        if (group != null) group.alpha = 1f;
    }

    static IEnumerator AlphaRoutine(CanvasGroup group, float to, float duration)
    {
        if (group == null) yield break;
        float from = group.alpha;
        if (duration <= 0f)
        {
            group.alpha = to;
            yield break;
        }

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            group.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        group.alpha = to;
    }
}
