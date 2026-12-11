using UnityEngine;

/// <summary>
/// Sweeps the enemy left and right around its starting facing so the vision cone moves.
/// Enable it only while the enemy is Idle; disable it for Chase/Windup/Recover/Dead.
/// </summary>
public class IdleSweep : MonoBehaviour
{
    [SerializeField] float sweepAngle = 60f;     // degrees each side of the starting facing
    [SerializeField] float cyclesPerSecond = 0.2f; // 0.2 = one full left-right-left every 5 s

    float baseYaw, phase, dir;

    void OnEnable()
    {
        baseYaw = transform.eulerAngles.y;
        phase = 0f;
        dir = UnityEngine.Random.value < 0.5f ? -1f : 1f;   // each enemy starts turning a random way
    }

    void Update()
    {
        phase += cyclesPerSecond * 2f * Mathf.PI * Time.deltaTime;
        transform.rotation = Quaternion.Euler(0f, baseYaw + dir * Mathf.Sin(phase) * sweepAngle, 0f);
    }
}
