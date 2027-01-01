using System;
using UnityEngine;

/// <summary>Clears this floor once every configured boss has reported its death.</summary>
public class FloorClearCondition : MonoBehaviour
{
    [Header("Bosses")]
    [SerializeField] private Health[] bosses = Array.Empty<Health>();

    public event Action FloorCleared;
    public bool IsCleared { get; private set; }

    private sealed class BossSlot
    {
        public Health Health;
        public Action OnDied;
        public bool Attached;
        public bool Defeated;
    }

    private BossSlot[] roster;
    private int remaining;
    private bool invalid;
    private bool started;

    private void OnEnable()
    {
        if (invalid || IsCleared) return;
        if (roster == null) CaptureRoster();
        if (invalid) return;
        if (started) CheckPendingBosses();
        if (invalid) return;

        foreach (BossSlot slot in roster)
        {
            if (slot.Defeated || slot.Attached) continue;
            slot.Health.OnDied += slot.OnDied;
            slot.Attached = true;
        }
    }

    private void CaptureRoster()
    {
        if (bosses == null || bosses.Length == 0)
        {
            Invalidate("Assign at least one Health in Bosses.");
            return;
        }

        var slots = new BossSlot[bosses.Length];
        for (int i = 0; i < bosses.Length; i++)
        {
            Health boss = bosses[i];
            if (boss == null || boss.gameObject.scene != gameObject.scene)
            {
                Invalidate($"Assign a Health from this scene to Bosses[{i}].");
                return;
            }

            for (int j = 0; j < i; j++)
            {
                if (boss != slots[j].Health) continue;
                Invalidate($"Bosses[{i}] duplicates Bosses[{j}]. Assign each boss only once.");
                return;
            }

            // Health.OnDied has no sender. Keep each callback paired with its original publisher.
            var slot = new BossSlot { Health = boss };
            slot.OnDied = () => RecordDeath(slot);
            slots[i] = slot;
        }

        roster = slots;
        remaining = roster.Length;
    }

    private void OnDisable()
    {
        if (roster == null) return;
        foreach (BossSlot slot in roster)
        {
            if (!slot.Attached) continue;
            // A destroyed Unity object can still hold a managed event.
            if (!ReferenceEquals(slot.Health, null)) slot.Health.OnDied -= slot.OnDied;
            slot.Attached = false;
        }
    }

    private void RecordDeath(BossSlot slot)
    {
        if (invalid || !slot.Attached || slot.Defeated) return;
        slot.Defeated = true;
        remaining--;
    }

    private void Start()
    {
        if (invalid) return;
        CheckPendingBosses();
        started = true;
    }

    private void CheckPendingBosses()
    {
        for (int i = 0; i < roster.Length; i++)
        {
            if (roster[i].Defeated) continue;
            Health boss = roster[i].Health;
            if (boss != null && boss.isActiveAndEnabled && boss.Current > 0f) continue;

            Invalidate($"Bosses[{i}] is missing, disabled or dead without an observed OnDied. Keep each boss active until its death.");
            return;
        }
    }

    private void Invalidate(string reason)
    {
        invalid = true;
        Debug.LogWarning($"FloorClearCondition on {name}: {reason} The exit will stay closed.", this);
    }

    private void LateUpdate()
    {
        // Let the path grid finish Start with the solid door, even for deaths during startup.
        if (!started || invalid || IsCleared) return;
        CheckPendingBosses();
        if (invalid || remaining != 0) return;

        IsCleared = true;
        Debug.Log("FloorCleared", this);
        FloorCleared?.Invoke();
    }
}
