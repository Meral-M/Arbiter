using UnityEngine;

/// <summary>
/// Arbiter - 2.5D follow camera. Keeps a fixed angled offset from the target,
/// follows smoothly, and gets a small look-ahead in the direction the player moves.
///
/// Setup:
///  1. Add this script to the Main Camera.
///  2. Drag the Player into "Target".
///  3. Tune Offset / Angle in the Inspector (defaults give a Hades-style angled view).
///
/// The camera's rotation is fixed (not parented to the player), so the
/// camera-relative movement in PlayerController stays consistent.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform target;
    [SerializeField] private PlayerController player;   // optional: enables look-ahead

    [Header("Framing")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 12f, -9f);
    [SerializeField] private float pitch = 50f;          // downward tilt
    [SerializeField] private float yaw = 0f;             // rotate the whole view if wanted

    [Header("Smoothing")]
    [SerializeField] private float smoothTime = 0.15f;
    [SerializeField] private float lookAheadDistance = 2f;
    [SerializeField] private float lookAheadSmoothing = 6f;

    [Header("Shake")]
    [SerializeField] private float shakeDecay = 6f;

    private Vector3 velocity;
    private Vector3 currentLookAhead;
    private float shakeAmount;

    private void Awake()
    {
        if (player == null && target != null)
            player = target.GetComponent<PlayerController>();
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // Look ahead of the player's velocity so they can see where they're heading.
        Vector3 desiredAhead = Vector3.zero;
        if (player != null)
            desiredAhead = Vector3.ClampMagnitude(player.Velocity, 1f * 14f) / 14f * lookAheadDistance;
        currentLookAhead = Vector3.Lerp(currentLookAhead, desiredAhead, lookAheadSmoothing * Time.deltaTime);

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 desired = target.position + currentLookAhead + rot * (Quaternion.Inverse(Quaternion.Euler(pitch, 0f, 0f)) * offset);

        Vector3 pos = Vector3.SmoothDamp(transform.position, desired, ref velocity, smoothTime);

        if (shakeAmount > 0.001f)
        {
            pos += Random.insideUnitSphere * shakeAmount;
            shakeAmount = Mathf.Lerp(shakeAmount, 0f, shakeDecay * Time.deltaTime);
        }

        transform.position = pos;
        transform.rotation = rot;
    }

    /// <summary>Call from combat code, e.g. when the player is hit.</summary>
    public void Shake(float strength = 0.25f) => shakeAmount = Mathf.Max(shakeAmount, strength);
}
