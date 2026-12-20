using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Arbiter - minimal player HUD: health bar, white damage trail and red hit flash.
/// Drives Fill and Trail widths via anchorMax.x. No text or numbers.
/// Put this on the HUD object and assign Fill, Trail and Flash.
/// </summary>
public class PlayerHUD : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Health health;
    [SerializeField] private RectTransform fill;
    [SerializeField] private RectTransform trail;
    [SerializeField] private Image flash;

    [Header("Damage trail")]
    [SerializeField] private float trailDelay = 0.4f;
    [SerializeField] private float trailSpeed = 0.8f;   // fraction per second

    [Header("Hit flash")]
    [SerializeField] private float flashAlpha = 0.35f;
    [SerializeField] private float flashFadeSeconds = 0.25f;

    private float fillAmount;
    private float trailAmount;
    private float trailHoldTimer;
    private float flashValue;

    private void Awake()
    {
        if (health == null)
        {
            var player = FindAnyObjectByType<PlayerController>();
            if (player != null) health = player.GetComponent<Health>();
        }

        if (health == null)
        {
            Debug.LogWarning($"{name}: PlayerHUD found no Health (no PlayerController in the scene).", this);
            enabled = false;
            return;
        }

        if (fill == null || trail == null || flash == null)
        {
            Debug.LogWarning($"{name}: PlayerHUD needs Fill, Trail and Flash assigned.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (health == null) return;
        health.OnHealthChanged += HandleHealthChanged;
        health.OnDamaged += HandleDamaged;
    }

    private void OnDisable()
    {
        if (health == null) return;
        health.OnHealthChanged -= HandleHealthChanged;
        health.OnDamaged -= HandleDamaged;
    }

    private void Start()
    {
        if (health == null || fill == null || trail == null || flash == null) return;

        fillAmount = trailAmount = Fraction(health.Current, health.Max);
        trailHoldTimer = 0f;
        flashValue = 0f;
        ApplyVisuals();
    }

    private void HandleHealthChanged(float current, float max)
    {
        if (max <= 0f) return;

        fillAmount = Mathf.Clamp01(current / max);
        if (fillAmount > trailAmount)
        {
            trailAmount = fillAmount;
            trailHoldTimer = 0f;
        }
        else
        {
            trailHoldTimer = trailDelay;
        }
    }

    private void HandleDamaged(float amount, Vector3 sourcePosition)
    {
        flashValue = flashAlpha;
    }

    private void Update()
    {
        if (fill == null || trail == null || flash == null) return;

        float dt = Time.deltaTime;

        if (trailHoldTimer > 0f)
        {
            trailHoldTimer -= dt;
        }
        else
        {
            trailAmount = Mathf.MoveTowards(trailAmount, fillAmount, trailSpeed * dt);
        }

        float fade = Mathf.Max(flashFadeSeconds, 0.0001f);
        flashValue = Mathf.MoveTowards(flashValue, 0f, (flashAlpha / fade) * dt);

        ApplyVisuals();
    }

    private void ApplyVisuals()
    {
        fill.anchorMax = new Vector2(fillAmount, 1f);
        trail.anchorMax = new Vector2(trailAmount, 1f);

        Color c = flash.color;
        c.a = flashValue;
        flash.color = c;
    }

    private static float Fraction(float current, float max)
    {
        return max > 0f ? Mathf.Clamp01(current / max) : 0f;
    }
}
