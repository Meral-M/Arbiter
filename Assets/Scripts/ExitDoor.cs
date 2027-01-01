using UnityEngine;

/// <summary>Opens the authored door and hides its markings when the floor clears.</summary>
public class ExitDoor : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private FloorClearCondition clearCondition;

    private FloorClearCondition source;
    private BoxCollider blocker;
    private MeshRenderer panel;
    private SpriteRenderer[] markings;
    private bool started;
    private bool isOpen;

    private void Awake()
    {
        if (clearCondition == null || clearCondition.gameObject.scene != gameObject.scene)
        {
            Debug.LogWarning($"ExitDoor on {name}: Assign a FloorClearCondition from this scene.", this);
            return;
        }

        blocker = GetComponent<BoxCollider>();
        panel = GetComponent<MeshRenderer>();
        if (blocker == null || !blocker.enabled || blocker.isTrigger || panel == null || !panel.enabled)
        {
            Debug.LogWarning($"ExitDoor on {name}: Enable a non-trigger BoxCollider and MeshRenderer on the door.", this);
            return;
        }

        markings = GetComponentsInChildren<SpriteRenderer>(true);
        source = clearCondition;
    }

    private void OnEnable()
    {
        if (source == null) return;
        source.FloorCleared += Open;
        if (started && source.IsCleared) Open();
    }

    private void OnDisable()
    {
        if (!ReferenceEquals(source, null)) source.FloorCleared -= Open;
    }

    private void Start()
    {
        started = true;
        if (source != null && source.IsCleared) Open();
    }

    private void Open()
    {
        if (isOpen) return;
        isOpen = true;
        blocker.enabled = false;
        panel.enabled = false;
        foreach (SpriteRenderer marking in markings) marking.enabled = false;
    }
}
