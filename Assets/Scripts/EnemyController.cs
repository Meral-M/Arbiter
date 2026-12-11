using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Arbiter - basic melee enemy: Idle -> Chase -> Windup -> Recover.
/// Kept as a simple state machine on purpose; in G4 this gets replaced/driven by the
/// Behaviour Tree + Utility AI, so the movement/attack helpers are reusable.
///
/// Setup: NavMeshAgent + Health (+ HitFlash) on the same object, enemy on the "Enemy" layer.
/// The windup scales the enemy up as a telegraph, giving the player time to dodge-roll.
///
/// Stealth: if a DetectionSensor is on the same object, it replaces the plain radius check.
/// IdleSweep (optional) turns the enemy while Idle; DetectionIndicator (optional) shows awareness.
/// Without a DetectionSensor the old radius detection still works.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Health))]
public class EnemyController : MonoBehaviour
{
    private enum State { Idle, Chase, Windup, Recover, Dead }

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 3.5f;
    [SerializeField] private float turnSpeed = 12f;

    [Header("Detection")]
    [Tooltip("Only used when there is no DetectionSensor on this object.")]
    [SerializeField] private float detectionRange = 10f;
    [SerializeField] private float loseRange = 16f;

    [Header("Attack")]
    [SerializeField] private float attackRange = 1.8f;
    [SerializeField] private float damage = 10f;
    [SerializeField] private float windupTime = 0.5f;
    [SerializeField] private float recoverTime = 0.6f;
    [SerializeField] private float attackCooldown = 1f;
    [SerializeField, Range(10f, 180f)] private float strikeAngle = 70f;

    [Header("Feedback")]
    [SerializeField] private float windupScale = 1.2f;
    [SerializeField] private float destroyDelay = 1.5f;

    private NavMeshAgent agent;
    private Health health;
    private Transform target;
    private Health targetHealth;

    // Optional stealth components (found automatically on this object)
    private DetectionSensor sensor;
    private IdleSweep idleSweep;
    private DetectionIndicator indicator;

    private State state = State.Idle;
    private float stateTimer;
    private float cooldownTimer;
    private float repathTimer;
    private float lastHealth;
    private Vector3 baseScale;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<Health>();
        sensor = GetComponent<DetectionSensor>();
        idleSweep = GetComponent<IdleSweep>();
        indicator = GetComponent<DetectionIndicator>();
        baseScale = transform.localScale;
        agent.speed = moveSpeed;
        agent.stoppingDistance = attackRange * 0.7f;
    }

    private void Start()
    {
        var player = FindAnyObjectByType<PlayerController>();
        if (player != null)
        {
            target = player.transform;
            targetHealth = player.GetComponent<Health>();
        }
        lastHealth = health.Current;
    }

    private void OnEnable() => health.OnDied += HandleDied;
    private void OnDisable() => health.OnDied -= HandleDied;

    private void Update()
    {
        if (state == State.Dead) return;

        // Getting hit makes the enemy aware of the player, even from behind or out of the cone.
        if (health.Current < lastHealth && sensor != null && target != null)
            sensor.Alert(target.position);
        lastHealth = health.Current;

        if (target == null || (targetHealth != null && targetHealth.IsDead))
        {
            if (state != State.Idle) EnterIdle();
            return;
        }

        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;
        float dist = FlatDistanceToTarget();

        switch (state)
        {
            case State.Idle:
                if (HasNoticedTarget(dist)) BeginChase();
                break;

            case State.Chase:
                if (dist > loseRange || (sensor != null && !sensor.IsAlerted)) { EnterIdle(); break; }
                if (dist <= attackRange && cooldownTimer <= 0f) { BeginWindup(); break; }

                repathTimer -= Time.deltaTime;
                if (repathTimer <= 0f)
                {
                    repathTimer = 0.15f;
                    // Hiding behind cover works: if the player is not visible, go to where they were last seen.
                    Vector3 dest = (sensor != null && !sensor.CanSeeTarget) ? sensor.LastKnownPosition : target.position;
                    agent.SetDestination(dest);
                }
                break;

            case State.Windup:
                FaceTarget();
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f) Strike();
                break;

            case State.Recover:
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f)
                {
                    agent.isStopped = false;
                    state = State.Chase;
                }
                break;
        }
    }

    // ---------------- States ----------------

    private bool HasNoticedTarget(float dist)
    {
        if (sensor != null) return sensor.IsAlerted;
        return dist <= detectionRange; // fallback: old radius detection
    }

    private void BeginChase()
    {
        state = State.Chase;
        SetSweep(false);
    }

    private void EnterIdle()
    {
        state = State.Idle;
        if (agent.enabled && agent.isOnNavMesh) agent.ResetPath();
        if (sensor != null) sensor.ResetSensor();   // otherwise a still-alerted sensor would flip straight back to Chase
        SetSweep(true);
    }

    private void SetSweep(bool on)
    {
        if (idleSweep != null) idleSweep.enabled = on;
    }

    private void BeginWindup()
    {
        state = State.Windup;
        stateTimer = windupTime;
        agent.isStopped = true;
        transform.localScale = baseScale * windupScale; // telegraph
    }

    private void Strike()
    {
        transform.localScale = baseScale;
        cooldownTimer = attackCooldown;
        state = State.Recover;
        stateTimer = recoverTime;

        // Hit only if the player is still in front of us and in range when the windup ends.
        // Rolling away (or through, with i-frames) makes the attack miss.
        Vector3 to = target.position - transform.position;
        to.y = 0f;
        bool inRange = to.magnitude <= attackRange + 0.4f;
        bool inFront = Vector3.Angle(transform.forward, to) <= strikeAngle * 0.5f;

        if (inRange && inFront && targetHealth != null)
            targetHealth.TakeDamage(damage, transform.position);
    }

    private void HandleDied()
    {
        state = State.Dead;
        transform.localScale = baseScale;
        if (agent.enabled) agent.enabled = false;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

        if (sensor != null) sensor.enabled = false;
        if (indicator != null) indicator.enabled = false;   // hides the bar
        SetSweep(false);

        Destroy(gameObject, destroyDelay);
    }

    // ---------------- Helpers ----------------

    private float FlatDistanceToTarget()
    {
        Vector3 d = target.position - transform.position;
        d.y = 0f;
        return d.magnitude;
    }

    private void FaceTarget()
    {
        Vector3 d = target.position - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude < 0.0001f) return;
        Quaternion look = Quaternion.LookRotation(d, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, turnSpeed * Time.deltaTime);
    }

    private void OnDrawGizmosSelected()
    {
        if (GetComponent<DetectionSensor>() == null)
        {
            Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(transform.position, detectionRange);
        }
        Gizmos.color = Color.red; Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}
