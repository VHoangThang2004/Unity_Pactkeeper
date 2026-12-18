using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One status cell in UnitEffectStrip's wooden tray: icon, instants left, stacks. Click → effect details in the inspect panel.
/// Laid out in art pixels (the tray scales them up), so everything stays on the pixel grid.
/// </summary>
public class EffectIconUI : MonoBehaviour
{
    private const int IconSide = 19;  // art pixels from the cell's left edge to the space right of the icon
    private const int MaxPips = 5;    // Piercing Shot stacks the highest

    [SerializeField] private Image icon;
    [SerializeField] private PixelNumber remaining; // instants left, hidden for permanent effects
    [SerializeField] private Image pips;            // tiled, one 4-pixel tile per stack, hidden for a single stack
    [SerializeField] private Button button;

    public Button Button => button;

    private System.Action onClick;

    void Awake() => button.onClick.AddListener(() => onClick?.Invoke());

    public void Set(Sprite sprite, int remainingInstants, int stacks, System.Action onClick)
    {
        this.onClick = onClick;
        icon.sprite = sprite;
        icon.enabled = sprite != null;

        bool timed = remainingInstants >= 0, stacked = stacks > 1;
        string digits = timed ? Mathf.Min(remainingInstants, 99).ToString() : "";
        int pipWidth = stacked ? Mathf.Min(stacks, MaxPips) * 4 : 0;
        int side = Mathf.Max(timed ? digits.Length * 5 + 2 : 0, pipWidth); // room needed right of the icon

        ((RectTransform)transform).sizeDelta = new Vector2(side > 0 ? IconSide + 2 + side : 20, 18);
        icon.rectTransform.anchoredPosition = new Vector2(side > 0 ? 1 : 2, -1);

        remaining.gameObject.SetActive(timed);
        if (timed)
        {
            remaining.Show(digits, Color.white);
            ((RectTransform)remaining.transform).anchoredPosition = new Vector2(IconSide + side / 2, stacked ? -5 : -9);
        }

        pips.gameObject.SetActive(stacked);
        pips.rectTransform.sizeDelta = new Vector2(pipWidth, 3);
        pips.rectTransform.anchoredPosition = new Vector2(IconSide, timed ? -12 : -8);
    }
}
