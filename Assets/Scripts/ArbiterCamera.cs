using UnityEngine;
using Unity.Cinemachine;

/// <summary>
/// Arbiter - fixed-angle 2.5D camera helper (Cinemachine 3.x).
/// Put this on the same GameObject as the CinemachineCamera.
///
/// Requires on the CinemachineCamera:
///  - CinemachineFollow (Binding Mode = World Space), Rotation Control = None
///  - CinemachineImpulseListener
/// And a CinemachineImpulseSource on the Player (assign it below).
///
/// Features:
///  - Small screen shake when the player rolls (hooks PlayerController.OnRollStarted)
///  - Public Shake() for hits/explosions/boss slams
///  - Public SetZoom() so rooms/boss arenas can pull the camera back smoothly
/// </summary>
[RequireComponent(typeof(CinemachineCamera))]
[RequireComponent(typeof(CinemachineFollow))]
public class ArbiterCamera : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerController player;
    [SerializeField] private CinemachineImpulseSource impulseSource;

    [Header("Shake")]
    [SerializeField] private float rollShakeForce = 0.15f;

    [Header("Zoom")]
    [SerializeField] private float zoomSmoothing = 4f;

    private CinemachineFollow follow;
    private Vector3 baseOffset;
    private float targetZoom = 1f;   // 1 = default distance, 1.5 = 50% further away
    private float currentZoom = 1f;

    private void Awake()
    {
        follow = GetComponent<CinemachineFollow>();
        baseOffset = follow.FollowOffset;
    }

    private void OnEnable()
    {
        if (player != null) player.OnRollStarted += HandleRollStarted;
    }

    private void OnDisable()
    {
        if (player != null) player.OnRollStarted -= HandleRollStarted;
    }

    private void LateUpdate()
    {
        // Scaling the offset keeps the same viewing angle, only the distance changes.
        currentZoom = Mathf.Lerp(currentZoom, targetZoom, 1f - Mathf.Exp(-zoomSmoothing * Time.deltaTime));
        follow.FollowOffset = baseOffset * currentZoom;
    }

    private void HandleRollStarted() => Shake(rollShakeForce);

    /// <summary>Trigger a camera shake. ~0.1 = light, ~0.5 = heavy.</summary>
    public void Shake(float force)
    {
        if (impulseSource != null) impulseSource.GenerateImpulseWithForce(force);
    }

    /// <summary>Smoothly change camera distance. 1 = default.</summary>
    public void SetZoom(float multiplier) => targetZoom = Mathf.Max(0.1f, multiplier);
}
