using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Awareness bar above the enemy's head (white -> yellow -> red).
/// Builds its own world-space Canvas at runtime using the default UI material (works in URP,
/// no Sprites/Default). The bar lives at scene root so the enemy's telegraph scale does not stretch it.
/// Needs a camera tagged MainCamera. Disable this component when the enemy dies.
/// </summary>
[RequireComponent(typeof(DetectionSensor))]
public class DetectionIndicator : MonoBehaviour
{
    [SerializeField] Vector3 offset = new Vector3(0f, 2.4f, 0f);
    [SerializeField] Vector2 size = new Vector2(1f, 0.12f);   // world units (width, height)
    [SerializeField] Color backColor = new Color(0f, 0f, 0f, 0.6f);

    DetectionSensor sensor;
    GameObject rootGO;
    RectTransform fill;
    Image fillImage;
    Camera cam;
    bool visible;

    void Awake()
    {
        sensor = GetComponent<DetectionSensor>();
        Build();
    }

    void Build()
    {
        const float pxWidth = 100f;
        float pxHeight = pxWidth * size.y / size.x;

        rootGO = new GameObject(name + "_DetectionBar", typeof(Canvas));
        rootGO.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)rootGO.transform;
        rt.sizeDelta = new Vector2(pxWidth, pxHeight);
        rt.localScale = Vector3.one * (size.x / pxWidth);

        MakeImage("Back", rt, backColor);
        fillImage = MakeImage("Fill", rt, Color.white);
        fill = (RectTransform)fillImage.transform;
        fill.anchorMax = new Vector2(0f, 1f);   // width is driven by awareness

        rootGO.SetActive(false);
    }

    static Image MakeImage(string n, Transform parent, Color c)
    {
        var g = new GameObject(n, typeof(RectTransform), typeof(Image));
        g.transform.SetParent(parent, false);
        var img = g.GetComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        var r = (RectTransform)g.transform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        return img;
    }

    void OnDisable()
    {
        if (rootGO != null) rootGO.SetActive(false);
        visible = false;
    }

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;

        float a = sensor.Awareness;
        bool show = a > 0.01f && cam != null;
        if (show != visible)
        {
            visible = show;
            rootGO.SetActive(show);
        }
        if (!show) return;

        var t = rootGO.transform;
        t.position = transform.position + offset;
        t.rotation = cam.transform.rotation;     // billboard

        fill.anchorMax = new Vector2(a, 1f);
        fillImage.color = a < 0.5f
            ? Color.Lerp(Color.white, Color.yellow, a / 0.5f)
            : Color.Lerp(Color.yellow, Color.red, (a - 0.5f) / 0.5f);
    }

    void OnDestroy()
    {
        if (rootGO != null) Destroy(rootGO);
    }
}
