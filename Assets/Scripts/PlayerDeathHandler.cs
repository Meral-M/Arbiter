using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Arbiter - freezes the player on death and reloads the scene when Replay is requested.
/// The active scene must be enabled in the build profile.
/// </summary>
[RequireComponent(typeof(Health))]
public class PlayerDeathHandler : MonoBehaviour
{
    private Health health;
    private bool replayRequested;

    private void Awake() => health = GetComponent<Health>();
    private void OnEnable() => health.OnDied += HandleDied;
    private void OnDisable() => health.OnDied -= HandleDied;

    private void HandleDied()
    {
        var move = GetComponent<PlayerController>();
        var attack = GetComponent<PlayerAttack>();
        if (move != null) move.enabled = false;
        if (attack != null) attack.enabled = false;
    }

    public bool TryReplay()
    {
        if (!isActiveAndEnabled || !health.IsDead || replayRequested) return false;

        int buildIndex = SceneManager.GetActiveScene().buildIndex;
        if (buildIndex < 0 || buildIndex >= SceneManager.sceneCountInBuildSettings)
        {
            Debug.LogWarning($"{name}: Replay needs the active scene enabled in the build profile.", this);
            return false;
        }

        replayRequested = true;
        SceneManager.LoadScene(buildIndex);
        return true;
    }
}
