using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Arbiter - player health bar, percentage, white damage trail and red hit flash.
/// Put this on the HUD object and assign Fill, Trail, Flash and the optional percentage label.
/// </summary>
public class PlayerHUD : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Health health;
    [SerializeField] private RectTransform fill;
    [SerializeField] private RectTransform trail;
    [SerializeField] private Image flash;
    [SerializeField] private Text percentageLabel;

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
    private bool started;
    private int displayedPercentage = -1;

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

        if (started) SyncHealthVisuals();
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

        started = true;
        SyncHealthVisuals();
    }

    private void SyncHealthVisuals()
    {
        fillAmount = trailAmount = Fraction(health.Current, health.Max);
        trailHoldTimer = 0f;
        flashValue = 0f;
        ApplyVisuals();
        UpdatePercentage();
    }

    private void HandleHealthChanged(float current, float max)
    {
        fillAmount = Fraction(current, max);
        UpdatePercentage();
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

    private void UpdatePercentage()
    {
        if (percentageLabel == null) return;

        int percentage = Mathf.RoundToInt(fillAmount * 100f);
        if (fillAmount > 0f && fillAmount < 1f)
        {
            percentage = Mathf.Clamp(percentage, 1, 99);
        }

        if (percentage == displayedPercentage) return;

        displayedPercentage = percentage;
        percentageLabel.text = $"{percentage}%";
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
        return max > 0f && !float.IsInfinity(max) ? Mathf.Clamp01(current / max) : 0f;
    }
}
