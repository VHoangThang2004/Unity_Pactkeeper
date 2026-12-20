using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The skill point row under a unit's HP (UnitCanvas prefab): one block per SP. The SP that is recovering is a wider block
/// with "3/5" on it, so it always fits the number; the other blocks share what is left. What gets spent or lost falls apart
/// pixel by pixel before the row settles.
/// Painted pixel by pixel into one tiny texture, one pixel = one art pixel.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class SkillPointBar : MonoBehaviour
{
    const int Height = 5, NumberWidth = 11;
    [Tooltip("In art pixels")]
    [SerializeField] private int width = 29;
    const float PulseTime = 0.7f, PulseEvery = 3f, PulseEverySoon = 1.4f, GainFlash = 0.5f; // seconds
    const float VanishTime = 0.65f;

    static readonly Color32 Full = new(0xFF, 0xE0, 0x1A, 255), FullTop = new(0xFF, 0xF7, 0xA0, 255), FullBottom = new(0xC7, 0x9A, 0x00, 255);
    static readonly Color32 Empty = new(0x2A, 0x25, 0x31, 255), White = new(255, 255, 255, 255);
    static readonly Color32 Lost = new(0xFF, 0x46, 0x3C, 255); // same red as the skill bar's missing SP
    static readonly Color32 Calm = new(0x6B, 0x47, 0x00, 255), Peak = new(0xC2, 0x7F, 0x10, 255);
    static readonly Color32 CalmSoon = new(0x8A, 0x5C, 0x00, 255), PeakSoon = new(0xD9, 0x8E, 0x14, 255); // the SP comes next instant

    internal static readonly string[] Digits = // 3x5 each, rows from the top (TurnClock uses them too)
    {
        "####.##.##.####", ".#.##..#..#.###", "###..#####..###", "###..#.##..####", "#.##.####..#..#",
        "####..###..####", "####..####.####", "###..#..#..#..#", "####.#####.####", "####.####..####",
    };
    const string Slash = "..#..#.#.#..#..";

    Texture2D texture;
    Color32[] pixels;
    (int points, int max, int progress, int needed)? shown; // null = nothing yet, so the first value never flashes
    int? preview;
    int gainedFrom;
    float gainedAt = -1f;
    (int points, int max, int progress, int needed) vanishFrom; // the row as it was, shown until everything lost is gone
    float vanishAt = -1f;
    (float pulse, float gain, float vanish) painted;

    /// <param name="progress">Instants recovered so far; -1 = nothing is recovering (full, or it acted this instant).</param>
    public void Show(int points, int max, int progress, int needed)
    {
        var now = (points, max, progress, needed);
        if (shown == now) return;
        if (shown is { } before && before.max == max)
        {
            if (points > before.points) (gainedFrom, gainedAt) = (before.points, Time.time);
            else if (points < before.points || progress < before.progress) (vanishFrom, vanishAt) = (before, Time.time);
        }
        shown = now;
        Paint();
    }

    /// <summary>The next values belong to another unit: no effects for the difference.</summary>
    public void Forget()
    {
        shown = null;
        preview = null;
        vanishAt = gainedAt = -1f;
    }

    /// <summary>While a cost preview blinks: the points this unit would have after acting. Acting also breaks its recovery.</summary>
    public void Preview(int? pointsAfter)
    {
        if (preview == pointsAfter) return;
        preview = pointsAfter;
        if (shown.HasValue) Paint();
    }

    void Update()
    {
        if (shown.HasValue && painted != Glow()) Paint(); // still between two pulses, so usually nothing to do
    }

    (float pulse, float gain, float vanish) Glow()
    {
        float vanish = vanishAt < 0f ? -1f : (Time.time - vanishAt) * UnitAnimationSpeed.Multiplier;
        if (vanish >= 0f && vanish < VanishTime) return (0f, 0f, vanish);

        var (_, _, progress, needed) = shown.Value;
        float time = Time.time % (progress == needed - 1 ? PulseEverySoon : PulseEvery);
        return (progress > 0 && time < PulseTime ? Mathf.Sin(time / PulseTime * Mathf.PI) : 0f,
            gainedAt < 0f ? 0f : Mathf.Clamp01(1f - (Time.time - gainedAt) / GainFlash), -1f);
    }

    void Paint()
    {
        painted = Glow();
        bool vanishing = painted.vanish >= 0f;
        var (points, max, progress, needed) = vanishing ? vanishFrom : shown.Value;
        int kept = vanishing ? shown.Value.points : points, filled = vanishing ? points : preview ?? points;
        pixels ??= new Color32[width * Height];
        System.Array.Clear(pixels, 0, pixels.Length);

        bool recovering = progress >= 0 && points < max;
        int others = recovering ? max - 1 : max;
        int room = width - (max - 1) - (recovering ? NumberWidth : 0); // without the 1 pixel gaps
        for (int i = 0, x = 0, other = 0; i < max; i++)
        {
            bool number = recovering && i == points;
            int blockWidth = number ? NumberWidth : Mathf.Max(1, room / others + (other++ < room % others ? 1 : 0));
            if (i < filled)
            {
                float white = i >= gainedFrom ? painted.gain : 0f;
                Block(x, blockWidth, Color32.Lerp(Full, White, white));
                Row(x, blockWidth, 0, Color32.Lerp(FullTop, White, white));
                Row(x, blockWidth, Height - 1, Color32.Lerp(FullBottom, White, white));
                if (i >= kept) Dissolve(x, blockWidth);
            }
            else
            {
                Block(x, blockWidth, Empty);
                if (number) Recovery(x, progress, needed);
            }
            x += blockWidth + 1;
        }

        if (texture == null)
        {
            texture = new Texture2D(width, Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            GetComponent<RawImage>().texture = texture;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false);
    }

    void Recovery(int x, int progress, int needed)
    {
        bool vanishing = painted.vanish >= 0f, lost = !vanishing && preview.HasValue && progress > 0, soon = progress == needed - 1;
        if (!lost) Block(x, NumberWidth * progress / needed, Color32.Lerp(soon ? CalmSoon : Calm, soon ? PeakSoon : Peak, painted.pulse));
        if (vanishing) // quieter than a spent point: no flash
            for (int i = 0; i < NumberWidth * Height; i++)
                if (painted.vanish > 0.05f + 0.35f * EffectTags.Noise(x + i % NumberWidth, i / NumberWidth, 5)) Row(x + i % NumberWidth, 1, i / NumberWidth, Empty);
        Color32 color = lost ? Lost : vanishing ? Color32.Lerp(White, Empty, painted.vanish / 0.4f) : White;
        Glyph(x, Digits[lost ? 0 : progress % 10], color);
        Glyph(x + 4, Slash, color);
        Glyph(x + 8, Digits[needed % 10], color); // ponytail: one digit each, the rule is x/5
    }

    // A white flash, then each pixel goes at its own moment, with a last white blink
    void Dissolve(int x, int blockWidth)
    {
        for (int i = 0; i < blockWidth * Height; i++)
        {
            int px = x + i % blockWidth, y = i / blockWidth;
            float gone = 0.12f + 0.45f * EffectTags.Noise(px, y, 1);
            if (painted.vanish >= gone) Row(px, 1, y, Empty);
            else if (painted.vanish < 0.1f || painted.vanish > gone - 0.1f) Row(px, 1, y, White);
        }
    }

    void Block(int x, int blockWidth, Color32 color)
    {
        for (int y = 0; y < Height; y++) Row(x, blockWidth, y, color);
    }

    void Row(int x, int length, int y, Color32 color)
    {
        for (int i = x; i < x + length && i < width; i++) pixels[(Height - 1 - y) * width + i] = color;
    }

    void Glyph(int x, string glyph, Color32 color)
    {
        for (int i = 0; i < glyph.Length; i++)
            if (glyph[i] == '#') Row(x + i % 3, 1, i / 3, color);
    }

    void OnDestroy() => Destroy(texture);
}
