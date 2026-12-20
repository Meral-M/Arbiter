using UnityEngine;

/// <summary>
/// Arbiter - fades a dark overlay with "YOU DIED" and "Restarting..." when the player dies.
/// Does not restart the scene; PlayerDeathHandler keeps doing that.
/// Put this on the HUD object and assign the CanvasGroup on the DeathScreen panel.
/// </summary>
public class DeathScreen : MonoBehaviour
{
    [SerializeField] private Health health;
    [SerializeField] private CanvasGroup group;
    [SerializeField] private float fadeDelay = 0.25f;
    [SerializeField] private float fadeInSeconds = 0.8f;
    [SerializeField] private float targetAlpha = 1f;

    private bool dead;
    private float timer;

    private void Awake()
    {
        if (health == null)
        {
            var player = FindAnyObjectByType<PlayerController>();
            if (player != null) health = player.GetComponent<Health>();
        }

        if (health == null)
        {
            Debug.LogWarning($"{name}: DeathScreen found no Health (no PlayerController in the scene).", this);
            enabled = false;
            return;
        }

        if (group == null)
        {
            Debug.LogWarning($"{name}: DeathScreen has no CanvasGroup assigned.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (health != null) health.OnDied += HandleDied;
    }

    private void OnDisable()
    {
        if (health != null) health.OnDied -= HandleDied;
    }

    private void Start()
    {
        if (group == null) return;

        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        if (health != null && health.IsDead) HandleDied();
    }

    private void HandleDied()
    {
        dead = true;
        timer = 0f;
    }

    private void Update()
    {
        if (!dead || group == null) return;

        timer += Time.deltaTime;
        float fade = Mathf.Max(fadeInSeconds, 0.0001f);
        group.alpha = Mathf.Clamp01((timer - fadeDelay) / fade) * targetAlpha;
    }
}
