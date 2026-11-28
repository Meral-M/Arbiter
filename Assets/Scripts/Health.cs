using System;
using UnityEngine;

/// <summary>
/// Arbiter - reusable health for the player, enemies and dummies.
/// Respects the player's dodge-roll i-frames automatically (PlayerController.IsInvulnerable).
///
/// Events are what other systems hook into:
///  - HitFlash / camera shake / audio  -> OnDamaged
///  - HUD health bar                   -> OnHealthChanged
///  - DifficultyDirector (later)       -> OnDamaged on the player, OnDied on enemies
/// </summary>
public class Health : MonoBehaviour
{
    [SerializeField] private float maxHealth = 100f;

    [Tooltip("Seconds after death before refilling to full. 0 = stay dead. Use for training dummies.")]
    [SerializeField] private float refillDelay = 0f;

    public float Current { get; private set; }
    public float Max => maxHealth;
    public bool IsDead => Current <= 0f;

    /// <summary>(current, max)</summary>
    public event Action<float, float> OnHealthChanged;
    /// <summary>(amount dealt, world position of the attacker)</summary>
    public event Action<float, Vector3> OnDamaged;
    public event Action OnDied;

    private PlayerController player;

    private void Awake()
    {
        Current = maxHealth;
        player = GetComponent<PlayerController>(); // null on enemies, that's fine
    }

    /// <summary>Returns true if damage was actually applied.</summary>
    public bool TakeDamage(float amount, Vector3 sourcePosition)
    {
        if (IsDead || amount <= 0f) return false;
        if (player != null && player.IsInvulnerable) return false;

        Current = Mathf.Max(0f, Current - amount);
        OnDamaged?.Invoke(amount, sourcePosition);
        OnHealthChanged?.Invoke(Current, maxHealth);

        if (IsDead)
        {
            OnDied?.Invoke();
            if (refillDelay > 0f) Invoke(nameof(Refill), refillDelay);
        }
        return true;
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Current = Mathf.Min(maxHealth, Current + amount);
        OnHealthChanged?.Invoke(Current, maxHealth);
    }

    public void Refill()
    {
        Current = maxHealth;
        OnHealthChanged?.Invoke(Current, maxHealth);
    }
}
