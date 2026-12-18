using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A small number drawn with pixel-art digits, so it sits on the same pixel grid as the art around it
/// (text fonts look smooth and thin next to it). One local unit = one art pixel.
/// </summary>
public class PixelNumber : MonoBehaviour
{
    [Tooltip("0-9, then +, then -")]
    [SerializeField] private Sprite[] glyphs;
    [Tooltip("Distance between digits, in art pixels")]
    [SerializeField] private int advance = 5;
    [SerializeField] private Image[] slots; // left to right; their count is the longest number this can show

    private string shown;

    /// <summary>`color` multiplies the glyph art (white = as drawn).</summary>
    public void Show(string number, Color color)
    {
        foreach (var slot in slots) slot.color = color;
        if (number == shown) return;
        shown = number;
        int length = Mathf.Min(number.Length, slots.Length);
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].enabled = i < length;
            if (i >= length) continue;
            slots[i].sprite = glyphs[number[i] == '+' ? 10 : number[i] == '-' ? 11 : number[i] - '0'];
            // Centred, rounded to a whole pixel so digits never fall between the surrounding art's pixels
            slots[i].rectTransform.anchoredPosition = new Vector2(Mathf.Floor((i - (length - 1) * 0.5f) * advance), 0f);
        }
    }
}
