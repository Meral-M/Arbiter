using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Arbiter - PB1: basic melee attack. Hits everything in a cone in front of the player.
///
/// Setup:
///  1. Add to the Player (next to PlayerController and Health).
///  2. Set "Target Layers" to the layer your enemies/dummies are on.
///  3. (Optional) assign ArbiterCamera for a small shake on hit.
///
/// Controls: Left mouse / West button (X on Xbox, Square on PlayStation).
/// The attack goes in the direction the player is facing.
/// </summary>
public class PlayerAttack : MonoBehaviour
{
    [Header("Attack")]
    [SerializeField] private float damage = 10f;
    [SerializeField] private float range = 2.2f;
    [SerializeField, Range(10f, 360f)] private float arcDegrees = 120f;
    [SerializeField] private float cooldown = 0.35f;
    [SerializeField] private float originHeight = 1f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Movement")]
    [Tooltip("Walking speed multiplier right after a swing. 1 = no slow.")]
    [SerializeField] private float attackMoveMultiplier = 0.5f;
    [SerializeField] private float attackSlowDuration = 0.25f;

    [Header("Feedback")]
    [SerializeField] private ArbiterCamera arbiterCamera;
    [SerializeField] private float hitShakeForce = 0.1f;

    /// <summary>Fired each swing. Hook animations/SFX here.</summary>
    public event Action OnAttackStarted;
    /// <summary>Fired per enemy hit. (target, damage dealt)</summary>
    public event Action<Health, float> OnHit;

    private PlayerController controller;
    private float cooldownTimer;
    private readonly HashSet<Health> hitThisSwing = new HashSet<Health>();

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
    }

    private void Update()
    {
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;

        if (cooldownTimer <= 0f && !controller.IsRolling && AttackPressed())
            Swing();
    }

    private void Swing()
    {
        cooldownTimer = cooldown;
        controller.ApplyMoveSlow(attackMoveMultiplier, attackSlowDuration);
        OnAttackStarted?.Invoke();
        hitThisSwing.Clear();

        Vector3 origin = transform.position + Vector3.up * originHeight;
        Vector3 forward = transform.forward;
        forward.y = 0f;
        forward.Normalize();

        DrawDebugArc(origin, forward);

        Collider[] cols = Physics.OverlapSphere(origin, range, targetLayers, QueryTriggerInteraction.Ignore);
        foreach (var col in cols)
        {
            Health h = col.GetComponentInParent<Health>();
            if (h == null || h.gameObject == gameObject || hitThisSwing.Contains(h)) continue;

            Vector3 toTarget = col.bounds.center - origin;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.0001f && Vector3.Angle(forward, toTarget) > arcDegrees * 0.5f)
                continue;

            hitThisSwing.Add(h);
            if (h.TakeDamage(damage, transform.position))
            {
                OnHit?.Invoke(h, damage);
                if (arbiterCamera != null) arbiterCamera.Shake(hitShakeForce);
            }
        }
    }

    private static bool AttackPressed()
    {
        var mouse = Mouse.current;
        var pad = Gamepad.current;
        return (mouse != null && mouse.leftButton.wasPressedThisFrame)
            || (pad != null && pad.buttonWest.wasPressedThisFrame);
    }

    // Visible in the Scene view (and Game view with Gizmos on) so you can see the swing.
    private void DrawDebugArc(Vector3 origin, Vector3 forward)
    {
        float half = arcDegrees * 0.5f;
        Vector3 left = Quaternion.Euler(0f, -half, 0f) * forward * range;
        Vector3 right = Quaternion.Euler(0f, half, 0f) * forward * range;
        Debug.DrawRay(origin, left, Color.red, 0.15f);
        Debug.DrawRay(origin, right, Color.red, 0.15f);
        Debug.DrawLine(origin + left, origin + right, Color.red, 0.15f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0f, 0f, 0.6f);
        Vector3 origin = transform.position + Vector3.up * originHeight;
        Gizmos.DrawWireSphere(origin, range);
    }
}
