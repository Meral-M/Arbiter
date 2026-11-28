using System.Collections;
using UnityEngine;

/// <summary>
/// Arbiter - flashes the object's renderers when it takes damage.
/// Works with URP and built-in shaders (uses Material.color).
/// Put it next to a Health component.
/// </summary>
[RequireComponent(typeof(Health))]
public class HitFlash : MonoBehaviour
{
    [SerializeField] private Color flashColor = Color.white;
    [SerializeField] private float flashDuration = 0.08f;

    private Health health;
    private Renderer[] renderers;
    private Color[] originalColors;
    private Coroutine routine;

    private void Awake()
    {
        health = GetComponent<Health>();
        renderers = GetComponentsInChildren<Renderer>();
        originalColors = new Color[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
            originalColors[i] = renderers[i].material.color;
    }

    private void OnEnable() => health.OnDamaged += HandleDamaged;
    private void OnDisable() => health.OnDamaged -= HandleDamaged;

    private void HandleDamaged(float amount, Vector3 source)
    {
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Flash());
    }

    private IEnumerator Flash()
    {
        foreach (var r in renderers) r.material.color = flashColor;
        yield return new WaitForSeconds(flashDuration);
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].material.color = originalColors[i];
        routine = null;
    }
}
