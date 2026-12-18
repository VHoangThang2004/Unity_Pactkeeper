using UnityEngine;

/// <summary>"+2 (clock)" floating up from a unit when a decision costs it steps, "-5" when Triage takes them away (UnitCanvas prefab).</summary>
[RequireComponent(typeof(CanvasGroup))]
public class StepPopup : MonoBehaviour
{
    [SerializeField] private PixelNumber number;
    [SerializeField] private RectTransform icon;
    [SerializeField] private float duration = 1.1f;
    [Tooltip("How far it floats up, in canvas units (a tile is 1.25)")]
    [SerializeField] private float rise = 0.2f;

    private CanvasGroup group;
    private RectTransform rect;
    private Vector2 basePos;
    private Vector3 baseScale;
    private float t = 1f; // 0..1, 1 = finished

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        rect = (RectTransform)transform;
        basePos = rect.anchoredPosition;
        baseScale = rect.localScale;
        group.alpha = 0f;
    }

    public void Play(int steps)
    {
        string label = steps > 0 ? "+" + steps : steps.ToString();
        number.Show(label, Color.white); // the digits carry their own gold + outline
        // Number and icon side by side, centred together (digits are 5 art pixels apart, the icon is 10 wide)
        ((RectTransform)number.transform).anchoredPosition = new Vector2(-5f, 0f);
        icon.anchoredPosition = new Vector2(Mathf.Floor(label.Length * 2.5f), 0f);
        t = 0f;
    }

    void Update()
    {
        if (t >= 1f) return;
        t = Mathf.Min(1f, t + Time.deltaTime * UnitAnimationSpeed.Multiplier / duration);

        float eased = 1f - (1f - t) * (1f - t);
        rect.anchoredPosition = basePos + Vector2.up * (rise * eased);
        rect.localScale = baseScale * Mathf.Lerp(1.5f, 1f, t / 0.15f);  // quick pop in
        group.alpha = 1f - Mathf.Clamp01((t - 0.7f) / 0.3f);            // readable first, then fades
    }
}
