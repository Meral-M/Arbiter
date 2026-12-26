using UnityEngine;

/// <summary>
/// Arbiter - basic melee enemy: Idle -> Chase -> Windup -> Recover.
/// Kept as a simple state machine on purpose; in G4 this gets replaced/driven by the
/// Behaviour Tree + Utility AI, so the movement/attack helpers are reusable.
///
/// Setup: Health (+ HitFlash) on the same object, enemy on the "Enemy" layer, and a Path Grid assigned.
/// The windup scales the enemy up as a telegraph, giving the player time to dodge-roll.
///
/// Stealth: if a DetectionSensor is on the same object, it replaces the plain radius check.
/// IdleSweep (optional) turns the enemy while Idle; DetectionIndicator (optional) shows awareness.
/// Without a DetectionSensor the old radius detection still works.
/// </summary>
[RequireComponent(typeof(Health))]
public class EnemyController : MonoBehaviour
{
    private enum State { Idle, Chase, Windup, Recover, Dead }

    private const float MinimumRepathInterval = 0.15f;
    private const float WaypointTolerance = 0.0001f;

    [Header("Movement")]
    [SerializeField] private AStarPathGrid pathGrid;
    [SerializeField] private float moveSpeed = 3.5f;
    [SerializeField] private float moveAcceleration = 8f;
    [SerializeField] private float chaseTurnSpeed = 120f;
    [SerializeField] private float repathInterval = MinimumRepathInterval;
    [SerializeField] private float failedPathRetryInterval = 0.75f;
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
    private float lastHealth;
    private Vector3 baseScale;

    private Vector3[] waypoints;
    private int waypointCount;
    private int waypointIndex;
    private float moveSpeedCurrent;
    private float remainingDistance;
    private double nextSearchTime;
    private double failedPathRetryTime;
    private Vector3 previousDestination;
    private int previousDestinationCell;
    private bool previousDestinationIsLive;
    private bool needsPath;
    private AStarPathGrid.PathResult pathResult;

    private void Awake()
    {
        health = GetComponent<Health>();
        sensor = GetComponent<DetectionSensor>();
        idleSweep = GetComponent<IdleSweep>();
        indicator = GetComponent<DetectionIndicator>();
        baseScale = transform.localScale;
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
        if (pathGrid == null)
            Debug.LogWarning($"EnemyController on {name} needs a Path Grid assignment to chase or attack.", this);
    }

    private void OnEnable() => health.OnDied += HandleDied;
    private void OnDisable()
    {
        health.OnDied -= HandleDied;
        StopFollowing();
        needsPath = true;
    }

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
                if (dist <= attackRange && cooldownTimer <= 0f && CanReachTargetWithStrike()) { BeginWindup(); break; }

                RequestPathIfNeeded();
                FollowPath();
                break;

            case State.Windup:
                FaceTarget();
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f) Strike();
                break;

            case State.Recover:
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f) BeginChase();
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
        needsPath = true;
        RequestPathIfNeeded();
    }

    private void EnterIdle()
    {
        state = State.Idle;
        StopFollowing();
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
        StopFollowing();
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

        if (inRange && inFront && targetHealth != null && CanReachTargetWithStrike())
            targetHealth.TakeDamage(damage, transform.position);
    }

    private void HandleDied()
    {
        state = State.Dead;
        transform.localScale = baseScale;
        StopFollowing();
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

        if (sensor != null) sensor.enabled = false;
        if (indicator != null) indicator.enabled = false;   // hides the bar
        SetSweep(false);

        Destroy(gameObject, destroyDelay);
    }

    // ---------------- Chase movement ----------------

    private void RequestPathIfNeeded()
    {
        if (pathGrid == null || !pathGrid.IsReady)
        {
            StopFollowing();
            return;
        }

        double now = Time.timeAsDouble;
        if (now < nextSearchTime) return;

        bool destinationIsLive = sensor == null || sensor.CanSeeTarget;
        Vector3 destination = destinationIsLive ? target.position : sensor.LastKnownPosition;
        int destinationCell = pathGrid.GetCellIndex(destination);
        float halfCell = pathGrid.CellSize * 0.5f;
        bool destinationChanged = destinationIsLive != previousDestinationIsLive
            || destinationCell != previousDestinationCell
            || FlatOffset(previousDestination, destination).sqrMagnitude >= halfCell * halfCell;
        bool retryFailedPath = pathResult == AStarPathGrid.PathResult.Failed && now >= failedPathRetryTime;
        if (!needsPath && !destinationChanged && !retryFailedPath) return;

        needsPath = false;
        nextSearchTime = now + Mathf.Max(repathInterval, MinimumRepathInterval);
        previousDestination = destination;
        previousDestinationCell = destinationCell;
        previousDestinationIsLive = destinationIsLive;

        if (waypoints == null || waypoints.Length < pathGrid.WaypointCapacity)
            waypoints = new Vector3[pathGrid.WaypointCapacity];

        Vector3 start = transform.position;
        pathResult = pathGrid.TryFindPath(start, destination, waypoints, out waypointCount);
        if (pathResult == AStarPathGrid.PathResult.Failed)
        {
            InterruptPath();
            return;
        }

        waypointIndex = 0;
        remainingDistance = 0f;
        for (int index = 0; index < waypointCount; index++)
        {
            remainingDistance += FlatOffset(start, waypoints[index]).magnitude;
            start = waypoints[index];
        }
    }

    private void FollowPath()
    {
        if (waypointIndex >= waypointCount) return;

        // Exact goals use the old for-melee stopping distance along the route.
        float stopDistance = pathResult == AStarPathGrid.PathResult.Complete ? attackRange * 0.7f : 0f;
        float available = remainingDistance - stopDistance;
        if (available <= WaypointTolerance)
        {
            StopFollowing();
            return;
        }

        Vector3 position = transform.position;
        Vector3 offset = FlatOffset(position, waypoints[waypointIndex]);
        while (offset.sqrMagnitude <= WaypointTolerance * WaypointTolerance)
        {
            remainingDistance -= offset.magnitude;
            waypointIndex++;
            if (waypointIndex == waypointCount)
            {
                StopFollowing();
                return;
            }
            offset = FlatOffset(position, waypoints[waypointIndex]);
        }
        available = remainingDistance - stopDistance;
        if (available <= WaypointTolerance)
        {
            StopFollowing();
            return;
        }

        float deltaTime = Time.deltaTime;
        float brakingSpeed = Mathf.Sqrt(2f * moveAcceleration * available);
        moveSpeedCurrent = Mathf.MoveTowards(moveSpeedCurrent, Mathf.Min(moveSpeed, brakingSpeed), moveAcceleration * deltaTime);

        float segmentLength = offset.magnitude;
        float travel = Mathf.Min(Mathf.Min(moveSpeedCurrent * deltaTime, available), segmentLength);
        if (travel <= 0f) return;

        Vector3 direction = offset / segmentLength;
        Vector3 proposed = position + direction * travel;
        if (!pathGrid.CanMove(position, proposed))
        {
            InterruptPath();
            return;
        }

        transform.position = proposed;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(direction, Vector3.up), chaseTurnSpeed * deltaTime);
        remainingDistance -= travel;
        if (travel == segmentLength) waypointIndex++;
        if (waypointIndex == waypointCount || remainingDistance - stopDistance <= WaypointTolerance)
            StopFollowing();
    }

    private void StopFollowing()
    {
        waypointCount = 0;
        waypointIndex = 0;
        moveSpeedCurrent = 0f;
        remainingDistance = 0f;
    }

    private void InterruptPath()
    {
        StopFollowing();
        pathResult = AStarPathGrid.PathResult.Failed;
        failedPathRetryTime = Time.timeAsDouble + failedPathRetryInterval;
    }

    private bool CanReachTargetWithStrike()
    {
        return pathGrid != null && pathGrid.IsSolidSegmentClear(transform.position, target.position);
    }

    // ---------------- Helpers ----------------

    private static Vector3 FlatOffset(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        offset.y = 0f;
        return offset;
    }

    private float FlatDistanceToTarget()
    {
        return FlatOffset(transform.position, target.position).magnitude;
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

        Gizmos.color = Color.cyan;
        Vector3 previous = transform.position;
        for (int index = waypointIndex; index < waypointCount; index++)
        {
            Vector3 next = waypoints[index];
            next.y = previous.y;
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }
}
