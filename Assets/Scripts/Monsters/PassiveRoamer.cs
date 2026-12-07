using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A harmless ambient creature. Unlike <see cref="MonsterAI"/> it never chases the player,
/// never jumpscares and deals no damage — it simply wanders to random reachable spots on the
/// NavMesh, pauses, then picks another. Used by the "Mini Violin" and "Mini Bell" that roam
/// the backrooms.
///
/// The imported models have no walk cycle, so a small bob/sway is applied to the visual child
/// to keep the motion from looking like a slide.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class PassiveRoamer : MonoBehaviour
{
    [Header("Wander")]
    [Tooltip("How far (metres) from its current spot the creature may pick its next destination.")]
    public float wanderRadius = 22f;

    [Tooltip("How far to search for a NavMesh point around a random target before giving up.")]
    public float sampleRadius = 5f;

    [Tooltip("Walking speed.")]
    public float moveSpeed = 1.1f;

    [Tooltip("Seconds it rests in place between walks.")]
    public float minIdleTime = 1.5f;
    public float maxIdleTime = 5f;

    [Header("Alive motion (model has no walk animation)")]
    [Tooltip("Visual child that is bobbed up and down. Falls back to the first child.")]
    public Transform visual;
    public float bobAmplitude = 0.04f;
    public float bobFrequency = 2.2f;
    public float swayDegrees = 7f;

    NavMeshAgent agent;
    float idleTimer;
    bool waiting;

    Vector3 baseLocalPosition;
    Quaternion baseLocalRotation;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.speed = moveSpeed;
        agent.stoppingDistance = 0.2f;
        agent.updateRotation = true;
        agent.autoBraking = true;

        if (visual == null && transform.childCount > 0)
            visual = transform.GetChild(0);

        if (visual != null)
        {
            baseLocalPosition = visual.localPosition;
            baseLocalRotation = visual.localRotation;
        }
    }

    void Start()
    {
        PickDestination();
    }

    void Update()
    {
        if (waiting)
        {
            idleTimer -= Time.deltaTime;
            if (idleTimer <= 0f) PickDestination();
        }
        else if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f)
        {
            // Arrived: rest a moment before wandering off again.
            waiting = true;
            idleTimer = Random.Range(minIdleTime, maxIdleTime);
        }

        Animate();
    }

    void PickDestination()
    {
        Vector3 here = transform.position;
        for (int i = 0; i < 12; i++)
        {
            Vector2 disc = Random.insideUnitCircle * wanderRadius;
            Vector3 target = here + new Vector3(disc.x, 0f, disc.y);

            NavMeshHit hit;
            if (NavMesh.SamplePosition(target, out hit, sampleRadius, NavMesh.AllAreas))
            {
                agent.SetDestination(hit.position);
                waiting = false;
                return;
            }
        }

        // Could not find a spot this frame; try again shortly.
        waiting = true;
        idleTimer = 1f;
    }

    void Animate()
    {
        if (visual == null) return;

        float moving = Mathf.Clamp01(agent.velocity.magnitude / Mathf.Max(0.01f, moveSpeed));
        float t = Time.time;

        float bob = Mathf.Abs(Mathf.Sin(t * bobFrequency)) * bobAmplitude * moving;
        visual.localPosition = baseLocalPosition + new Vector3(0f, bob, 0f);

        float sway = Mathf.Sin(t * bobFrequency * 0.5f) * swayDegrees * moving;
        visual.localRotation = baseLocalRotation * Quaternion.Euler(0f, sway, 0f);
    }
}
