using System;
using UnityEngine;

/// <summary>
/// Ray-fan vision + proximity sense for one enemy.
/// Visibility = rays whose FIRST hit is the player / total rays.
/// Awareness rises with visibility, decays when unseen. Alerted at 1, lost at lostThreshold.
/// Put blocking geometry (cover, walls) on the obstacle layer or it will not block sight.
/// </summary>
public class DetectionSensor : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] Transform target;              // auto-found (PlayerController) if empty
    [SerializeField] LayerMask targetMask;          // layer of the Player
    [SerializeField] LayerMask obstacleMask;        // Cover layer (anything that blocks sight)

    [Header("Vision cone")]
    [SerializeField, Range(10f, 360f)] float viewAngle = 100f;
    [SerializeField] float viewDistance = 12f;
    [SerializeField, Range(3, 41)] int rayCount = 17;
    [SerializeField] float eyeHeight = 1f;          // rays are cast horizontally at this height above the enemy's feet
    [SerializeField] float scanRate = 10f;          // scans per second (Director can lower this for crowds)
    [Tooltip("Guarantee ray: if the player is inside the cone and not blocked, visibility is at least this, so the player cannot slip between fan rays at long range.")]
    [SerializeField, Range(0f, 1f)] float minVisibleFraction = 0.15f;

    [Header("Proximity sense")]
    [SerializeField] float proximityRadius = 2.5f;  // inside this (and not blocked) = fully visible, any direction

    [Header("Awareness")]
    [SerializeField] float gainPerSecond = 1.5f;    // at visibility 1 -> alerted in 1/1.5 = 0.67 s
    [SerializeField] float decayPerSecond = 0.4f;
    [SerializeField, Range(0f, 1f)] float lostThreshold = 0.25f;

    [Header("Distance scaling")]
    [Tooltip("Awareness gain multiplier at or inside the proximity radius. 1 = no scaling.")]
    [SerializeField] float nearGainMultiplier = 2f;
    [Tooltip("Awareness gain multiplier at the view distance. 1 = no scaling.")]
    [SerializeField] float farGainMultiplier = 0.6f;

    public float Awareness { get; private set; }            // 0..1
    public float Visibility { get; private set; }           // 0..1, from last scan
    public float DistanceGainFactor => distanceFactor;      // 1 = old behaviour
    public bool CanSeeTarget => Visibility > 0f;
    public bool IsAlerted { get; private set; }
    public Vector3 LastKnownPosition { get; private set; }
    public Transform Target => target;

    public event Action OnAlerted;
    public event Action OnLostTarget;

    float scanTimer;
    float distanceFactor = 1f;   // awareness gain multiplier for the last scanned distance
    Vector3[] rayEnds;
    byte[] rayState;   // 0 = nothing hit, 1 = blocked, 2 = hit player

    Collider body;

    void Awake()
    {
        body = GetComponent<Collider>();
        AllocDebug();
    }

    void Start()
    {
        if (target == null)
        {
            var p = FindAnyObjectByType<PlayerController>();
            if (p != null) target = p.transform;
        }
        if (target == null)
        {
            Debug.LogWarning($"{name}: DetectionSensor found no target (no PlayerController in the scene).", this);
            return;
        }
        // Leave Target Mask empty by default to "whatever layer the target is on", so a freshly
        // added sensor works without the project defining a Player layer first.
        if (targetMask.value == 0)
            targetMask = 1 << target.gameObject.layer;
        if ((targetMask.value & (1 << target.gameObject.layer)) == 0)
            Debug.LogWarning($"{name}: DetectionSensor Target Mask does not include the target's layer ({LayerMask.LayerToName(target.gameObject.layer)}), it will never see the player.", this);
    }

    void OnEnable()
    {
        ResetSensor();
        scanTimer = UnityEngine.Random.value / Mathf.Max(1f, scanRate); // stagger scans across enemies
    }

    void Update()
    {
        if (target == null) return;

        scanTimer -= Time.deltaTime;
        if (scanTimer <= 0f)
        {
            scanTimer = 1f / Mathf.Max(1f, scanRate);
            Scan();
        }
        UpdateAwareness(Time.deltaTime);
    }

    /// <summary>Force awareness (e.g. enemy was damaged, or heard something).</summary>
    public void Alert(Vector3 worldPos)
    {
        LastKnownPosition = worldPos;
        Awareness = 1f;
        if (!IsAlerted) { IsAlerted = true; OnAlerted?.Invoke(); }
    }

    /// <summary>Clear state (called on enable, use when reusing pooled enemies).</summary>
    public void ResetSensor()
    {
        Awareness = 0f;
        Visibility = 0f;
        IsAlerted = false;
    }

    void UpdateAwareness(float dt)
    {
        if (Visibility > 0f) Awareness += Visibility * gainPerSecond * distanceFactor * dt;
        else Awareness -= decayPerSecond * dt;
        Awareness = Mathf.Clamp01(Awareness);

        if (!IsAlerted && Awareness >= 1f)
        {
            IsAlerted = true;
            OnAlerted?.Invoke();
        }
        else if (IsAlerted && Awareness <= lostThreshold)
        {
            IsAlerted = false;
            OnLostTarget?.Invoke();
        }
    }

    void Scan()
    {
        if (rayEnds == null || rayEnds.Length != rayCount) AllocDebug();

        Vector3 eye = EyePosition();
        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();

        int mask = targetMask.value | obstacleMask.value;
        float half = viewAngle * 0.5f;
        int hits = 0;

        // Physics.Raycast with a single result does not allocate; the closest hit wins,
        // so a ray only counts if nothing on the obstacle mask is in front of the player.
        for (int i = 0; i < rayCount; i++)
        {
            float t = rayCount > 1 ? i / (float)(rayCount - 1) : 0.5f;
            Vector3 dir = Quaternion.AngleAxis(Mathf.Lerp(-half, half, t), Vector3.up) * fwd;

            if (Physics.Raycast(eye, dir, out RaycastHit hit, viewDistance, mask, QueryTriggerInteraction.Ignore))
            {
                bool isTarget = IsTarget(hit.collider);
                rayEnds[i] = hit.point;
                rayState[i] = isTarget ? (byte)2 : (byte)1;
                if (isTarget) hits++;
            }
            else
            {
                rayEnds[i] = eye + dir * viewDistance;
                rayState[i] = 0;
            }
        }

        float vis = (float)hits / rayCount;

        // Guarantee ray + proximity: one direct raycast at the player, aimed level with the eye
        // (the target's pivot may be at its feet or at its centre, so don't reuse eyeHeight on it).
        Vector3 aim = new Vector3(target.position.x, eye.y, target.position.z);
        Vector3 to = aim - eye;
        float dist = to.magnitude;
        float factorT = Mathf.InverseLerp(proximityRadius, viewDistance, dist);
        distanceFactor = Mathf.Lerp(nearGainMultiplier, farGainMultiplier, factorT);
        if (dist > 0.01f && dist <= Mathf.Max(viewDistance, proximityRadius)
            && Physics.Raycast(eye, to / dist, out RaycastHit direct, dist + 0.1f, mask, QueryTriggerInteraction.Ignore)
            && IsTarget(direct.collider))
        {
            if (dist <= proximityRadius)
            {
                vis = 1f;
            }
            else
            {
                Vector3 flat = to; flat.y = 0f;
                if (Vector3.Angle(fwd, flat) <= half) vis = Mathf.Max(vis, minVisibleFraction);
            }
        }

        Visibility = vis;
        if (vis > 0f) LastKnownPosition = target.position;
    }

    bool IsTarget(Collider c) => c.transform == target || c.transform.IsChildOf(target);

    /// <summary>Eye position at eyeHeight above the enemy's feet (collider bounds), not above its pivot.</summary>
    Vector3 EyePosition()
    {
        if (body == null) return transform.position + Vector3.up * eyeHeight;
        Vector3 p = transform.position;
        p.y = body.bounds.min.y + eyeHeight;
        return p;
    }

    void AllocDebug()
    {
        rayEnds = new Vector3[rayCount];
        rayState = new byte[rayCount];
    }

    // ---- Gizmos: select the enemy in Play mode. Green = hit player, red = blocked, grey = nothing ----
    void OnDrawGizmosSelected()
    {
        Collider col = Application.isPlaying ? body : GetComponent<Collider>();
        Vector3 eye = col != null
            ? new Vector3(transform.position.x, col.bounds.min.y + eyeHeight, transform.position.z)
            : transform.position + Vector3.up * eyeHeight;
        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();
        float half = viewAngle * 0.5f;

        Gizmos.color = new Color(1f, 0.92f, 0.2f, 0.9f);
        Gizmos.DrawLine(eye, eye + Quaternion.AngleAxis(-half, Vector3.up) * fwd * viewDistance);
        Gizmos.DrawLine(eye, eye + Quaternion.AngleAxis(half, Vector3.up) * fwd * viewDistance);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, proximityRadius);

        if (!Application.isPlaying || rayEnds == null) return;
        for (int i = 0; i < rayEnds.Length; i++)
        {
            Gizmos.color = rayState[i] == 2 ? Color.green : rayState[i] == 1 ? Color.red : Color.gray;
            Gizmos.DrawLine(eye, rayEnds[i]);
        }
    }
}
