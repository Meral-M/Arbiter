using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Arbiter - basic melee enemy: Idle -> Chase -> Windup -> Recover.
/// Kept as a simple state machine on purpose; in G4 this gets replaced/driven by the
/// Behaviour Tree + Utility AI, so the movement/attack helpers are reusable.
///
/// Setup: NavMeshAgent + Health (+ HitFlash) on the same object, enemy on the "Enemy" layer.
/// The windup scales the enemy up as a telegraph, giving the player time to dodge-roll.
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

    private State state = State.Idle;
    private float stateTimer;
    private float cooldownTimer;
    private float repathTimer;
    private Vector3 baseScale;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<Health>();
        baseScale = transform.localScale;
        agent.speed = moveSpeed;
        agent.stoppingDistance = attackRange * 0.7f;
    }

    private void Start()
    {
        var player = FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            target = player.transform;
            targetHealth = player.GetComponent<Health>();
        }
    }

    private void OnEnable() => health.OnDied += HandleDied;
    private void OnDisable() => health.OnDied -= HandleDied;

    private void Update()
    {
        if (state == State.Dead) return;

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
                if (dist <= detectionRange) state = State.Chase;
                break;

            case State.Chase:
                if (dist > loseRange) { EnterIdle(); break; }
                if (dist <= attackRange && cooldownTimer <= 0f) { BeginWindup(); break; }

                repathTimer -= Time.deltaTime;
                if (repathTimer <= 0f)
                {
                    repathTimer = 0.15f;
                    agent.SetDestination(target.position);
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

    private void EnterIdle()
    {
        state = State.Idle;
        if (agent.enabled && agent.isOnNavMesh) agent.ResetPath();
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
        Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = Color.red;    Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}
