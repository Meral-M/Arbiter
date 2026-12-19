using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Arbiter - PB1: 8-way player movement + dodge-roll for a 2.5D roguelike.
/// Movement happens on the XZ plane (Y is up). Input is camera-relative so it
/// works with an angled 2.5D camera.
///
/// Setup:
///  1. Add this script to the Player GameObject (it adds a CharacterController).
///  2. Assign the Main Camera to "Cam" (or leave empty to use Camera.main).
///  3. Needs the Input System package (Unity 6 default). Project Settings >
///     Player > Active Input Handling = "Input System Package (New)" or "Both".
///
/// Controls: WASD / left stick = move, Space / South button (A) = dodge-roll.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 6f;
    [SerializeField] private float acceleration = 50f;   // how fast we reach target speed
    [Tooltip("How fast we slow down. Set equal to Acceleration for the original feel.")]
    [SerializeField] private float deceleration = 50f;
    [SerializeField] private float turnSpeed = 18f;      // facing smoothing
    [SerializeField] private float gravity = -25f;

    [Header("Dodge Roll")]
    [SerializeField] private float rollSpeed = 14f;
    [SerializeField] private float rollDuration = 0.35f;
    [SerializeField] private float rollCooldown = 0.6f;
    [SerializeField] private bool invulnerableWhileRolling = true;
    [Tooltip("How early a roll press still counts once the roll becomes available. 0 = must press on the exact frame.")]
    [SerializeField] private float rollBufferTime = 0.15f;

    [Header("References")]
    [SerializeField] private Camera cam;

    /// <summary>True while the roll i-frames are active. Read this from damage code.</summary>
    public bool IsInvulnerable => invulnerableWhileRolling && isRolling;
    public bool IsRolling => isRolling;
    public Vector3 Velocity => horizontalVelocity;

    // Events other systems (e.g. the DifficultyDirector, animations) can subscribe to.
    public event System.Action OnRollStarted;
    public event System.Action OnRollEnded;

    private CharacterController controller;
    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private Vector3 lastMoveDir = Vector3.forward;

    private bool isRolling;
    private float rollTimer;
    private float cooldownTimer;
    private Vector3 rollDir;

    private float lastRollPressTime = -999f;   // timestamp of the last roll press (for the input buffer)
    private float moveSlowTimer;
    private float moveSlowMultiplier = 1f;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cam == null) cam = Camera.main;
    }

    private void Update()
    {
        Vector2 input = ReadMoveInput();
        Vector3 moveDir = CameraRelative(input);

        if (RollPressed()) lastRollPressTime = Time.time;
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;
        if (moveSlowTimer > 0f) moveSlowTimer -= Time.deltaTime;

        if (!isRolling && cooldownTimer <= 0f && (Time.time - lastRollPressTime) <= rollBufferTime)
        {
            StartRoll(moveDir);
            lastRollPressTime = -999f;   // one press gives one roll
        }

        if (isRolling) UpdateRoll();
        else UpdateWalk(moveDir);

        ApplyGravity();

        Vector3 motion = horizontalVelocity + Vector3.up * verticalVelocity;
        controller.Move(motion * Time.deltaTime);
    }

    // ---------------- Walking ----------------

    private void UpdateWalk(Vector3 moveDir)
    {
        float speed = moveSpeed * (moveSlowTimer > 0f ? moveSlowMultiplier : 1f);
        Vector3 targetVel = moveDir * speed;
        float rate = targetVel.sqrMagnitude < horizontalVelocity.sqrMagnitude ? deceleration : acceleration;
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVel, rate * Time.deltaTime);

        if (moveDir.sqrMagnitude > 0.001f)
        {
            lastMoveDir = moveDir;
            FaceDirection(moveDir);
        }
    }

    // ---------------- Dodge roll ----------------

    private void StartRoll(Vector3 moveDir)
    {
        // Roll where the player is steering; if idle, roll the way they're facing.
        rollDir = moveDir.sqrMagnitude > 0.001f ? moveDir : lastMoveDir;
        isRolling = true;
        rollTimer = rollDuration;
        moveSlowTimer = 0f;          // rolling cancels an attack movement slow
        moveSlowMultiplier = 1f;
        FaceDirection(rollDir, instant: true);
        OnRollStarted?.Invoke();
    }

    /// <summary>Scales walking speed (not the roll) for a short time, e.g. right after an attack swing.</summary>
    public void ApplyMoveSlow(float multiplier, float duration)
    {
        if (duration <= 0f) return;
        moveSlowMultiplier = multiplier;
        moveSlowTimer = duration;
    }

    private void UpdateRoll()
    {
        rollTimer -= Time.deltaTime;

        // Ease out so the roll feels weighty rather than a flat slide.
        float t = 1f - Mathf.Clamp01(rollTimer / rollDuration);
        float speed = Mathf.Lerp(rollSpeed, rollSpeed * 0.4f, t * t);
        horizontalVelocity = rollDir * speed;

        if (rollTimer <= 0f)
        {
            isRolling = false;
            cooldownTimer = rollCooldown;
            OnRollEnded?.Invoke();
        }
    }

    // ---------------- Helpers ----------------

    private void ApplyGravity()
    {
        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        else verticalVelocity += gravity * Time.deltaTime;
    }

    private Vector3 CameraRelative(Vector2 input)
    {
        if (input.sqrMagnitude < 0.0001f) return Vector3.zero;

        Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
        Vector3 right = cam != null ? cam.transform.right : Vector3.right;
        fwd.y = 0f; right.y = 0f;
        fwd.Normalize(); right.Normalize();

        Vector3 dir = fwd * input.y + right * input.x;
        return Vector3.ClampMagnitude(dir, 1f); // diagonals aren't faster
    }

    private void FaceDirection(Vector3 dir, bool instant = false)
    {
        Quaternion target = Quaternion.LookRotation(dir, Vector3.up);
        transform.rotation = instant
            ? target
            : Quaternion.Slerp(transform.rotation, target, turnSpeed * Time.deltaTime);
    }

    private static Vector2 ReadMoveInput()
    {
        Vector2 v = Vector2.zero;

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1f;
        }

        var pad = Gamepad.current;
        if (pad != null)
        {
            Vector2 stick = pad.leftStick.ReadValue();
            if (stick.sqrMagnitude > v.sqrMagnitude) v = stick;
        }

        return Vector2.ClampMagnitude(v, 1f);
    }

    private static bool RollPressed()
    {
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        return (kb != null && kb.spaceKey.wasPressedThisFrame)
            || (pad != null && pad.buttonSouth.wasPressedThisFrame);
    }
}
