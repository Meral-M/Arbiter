using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Arbiter - fades in the death overlay and enables Replay when the fade is complete.
/// Put this on the HUD object and assign the overlay, Replay button and player death handler.
/// </summary>
public class DeathScreen : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Health health;
    [SerializeField] private CanvasGroup group;
    [SerializeField] private Button replayButton;
    [SerializeField] private PlayerDeathHandler deathHandler;

    [Header("Fade")]
    [SerializeField] private float fadeDelay = 0.25f;
    [SerializeField] private float fadeInSeconds = 0.8f;
    [SerializeField] private float targetAlpha = 1f;

    private bool started;
    private bool fading;
    private bool replayReady;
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
        ResetPresentation();
        if (health != null) health.OnDied += HandleDied;
        if (replayButton != null) replayButton.onClick.AddListener(HandleReplay);

        if (started && health != null && health.IsDead) HandleDied();
    }

    private void OnDisable()
    {
        if (health != null) health.OnDied -= HandleDied;
        if (replayButton != null) replayButton.onClick.RemoveListener(HandleReplay);
        ResetPresentation();
    }

    private void Start()
    {
        started = true;
        if (health != null && health.IsDead) HandleDied();
    }

    private void HandleDied()
    {
        fading = true;
        timer = 0f;
    }

    private void Update()
    {
        if (!fading || group == null) return;

        timer += Time.deltaTime;
        float fade = Mathf.Max(fadeInSeconds, 0.0001f);
        float progress = Mathf.Clamp01((timer - fadeDelay) / fade);
        group.alpha = progress * targetAlpha;
        if (progress < 1f) return;

        fading = false;
        EnableReplay();
    }

    private void EnableReplay()
    {
        if (replayButton == null || deathHandler == null)
        {
            Debug.LogWarning($"{name}: DeathScreen needs the Replay button and player death handler assigned.", this);
            return;
        }

        var eventSystem = EventSystem.current;
        if (eventSystem == null || eventSystem.currentInputModule is not InputSystemUIInputModule)
        {
            Debug.LogWarning($"{name}: Replay needs an active EventSystem with an Input System UI Input Module.", this);
            return;
        }

        SetReplayReady(true);
        eventSystem.SetSelectedGameObject(replayButton.gameObject);
    }

    private void HandleReplay()
    {
        if (!replayReady || !deathHandler.TryReplay()) return;

        SetReplayReady(false);
    }

    private void ResetPresentation()
    {
        fading = false;
        if (group != null) group.alpha = 0f;
        SetReplayReady(false);
    }

    private void SetReplayReady(bool ready)
    {
        replayReady = ready;
        if (group != null)
        {
            group.interactable = ready;
            group.blocksRaycasts = ready;
        }

        if (replayButton == null) return;
        replayButton.interactable = ready;

        var eventSystem = EventSystem.current;
        if (!ready && eventSystem != null && eventSystem.currentSelectedGameObject == replayButton.gameObject)
        {
            eventSystem.SetSelectedGameObject(null);
        }
    }
}
