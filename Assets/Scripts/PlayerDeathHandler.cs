using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Arbiter - placeholder death handling: freeze the player, wait, restart the scene.
/// The scene must be in File > Build Profiles (Add Open Scenes) or LoadScene will error.
/// </summary>
[RequireComponent(typeof(Health))]
public class PlayerDeathHandler : MonoBehaviour
{
    [SerializeField] private float restartDelay = 2f;

    private Health health;

    private void Awake() => health = GetComponent<Health>();
    private void OnEnable() => health.OnDied += HandleDied;
    private void OnDisable() => health.OnDied -= HandleDied;

    private void HandleDied()
    {
        var move = GetComponent<PlayerController>();
        var attack = GetComponent<PlayerAttack>();
        if (move != null) move.enabled = false;
        if (attack != null) attack.enabled = false;

        Invoke(nameof(Restart), restartDelay);
    }

    private void Restart()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
